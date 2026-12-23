using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;

namespace CatManager.Sync;

/// <summary>A paired phone. Only a hash of its token is kept, so the computer's file cannot be used to pose as the phone.</summary>
public sealed record PairedPhone(string Id, string Name, string TokenHash, DateTimeOffset PairedUtc);

internal sealed record SyncIdentityData(byte[] Certificate, IReadOnlyList<PairedPhone> Phones);

/// <summary>
/// The computer's certificate and the phones it knows. Kept through <paramref name="save"/>, which should protect the
/// bytes (they hold the private key).
/// </summary>
public sealed class SyncIdentity : IDisposable
{
    private readonly Action<byte[]> _save;
    private readonly Lock _lock = new();
    private readonly byte[] _pfx;
    private List<PairedPhone> _phones;
    private (string Code, DateTimeOffset Expires)? _pairing;

    /// <summary>How long a QR code works.</summary>
    public static readonly TimeSpan PairingTime = TimeSpan.FromMinutes(5);

    /// <param name="stored">What <paramref name="save"/> was last given; null the first time.</param>
    /// <param name="save">Keeps the identity.</param>
    public SyncIdentity(byte[]? stored, Action<byte[]> save)
    {
        _save = save;
        var data = stored is null ? null : JsonSerializer.Deserialize(stored, SyncJson.Default.SyncIdentityData);
        _pfx = data?.Certificate ?? NewCertificate();
        _phones = [.. data?.Phones ?? []];

        // Windows' TLS needs the key in a key container, so no EphemeralKeySet here; it is removed again on Dispose.
        Certificate = X509CertificateLoader.LoadPkcs12(_pfx, null);
        Fingerprint = FingerprintOf(Certificate);
        if (data is null)
        {
            Keep();
        }
    }

    public X509Certificate2 Certificate { get; }

    /// <summary>SHA-256 of the certificate, in hex.</summary>
    public string Fingerprint { get; }

    public IReadOnlyList<PairedPhone> Phones
    {
        get
        {
            lock (_lock)
            {
                return [.. _phones];
            }
        }
    }

    public event EventHandler? PhonesChanged;

    public static string FingerprintOf(X509Certificate certificate)
    {
        ArgumentNullException.ThrowIfNull(certificate);
        return Convert.ToHexStringLower(SHA256.HashData(certificate.GetRawCertData()));
    }

    /// <summary>A new one-time code; an earlier unused one stops working.</summary>
    public string StartPairing(DateTimeOffset now)
    {
        lock (_lock)
        {
            var code = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16));
            _pairing = (code, now + PairingTime);
            return code;
        }
    }

    public void StopPairing()
    {
        lock (_lock)
        {
            _pairing = null;
        }
    }

    /// <summary>Trades the one-time code for a token; null when the code is wrong, used or too old.</summary>
    internal string? Pair(string? code, string? name, DateTimeOffset now)
    {
        string token;
        lock (_lock)
        {
            if (_pairing is not { } p || now > p.Expires || code is null
                || !CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(code), Encoding.UTF8.GetBytes(p.Code)))
            {
                return null;
            }

            _pairing = null;
            token = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));
            var label = new string([.. (name ?? "").Where(c => !char.IsControl(c)).Take(40)]).Trim();
            _phones = [.. _phones, new PairedPhone(Guid.NewGuid().ToString("N"), label.Length == 0 ? "Phone" : label, Hash(token), now)];
            Keep();
        }

        PhonesChanged?.Invoke(this, EventArgs.Empty);
        return token;
    }

    internal PairedPhone? Find(string? token)
    {
        if (token is null)
        {
            return null;
        }

        var hash = Hash(token);
        lock (_lock)
        {
            return _phones.FirstOrDefault(p => p.TokenHash == hash);
        }
    }

    /// <summary>Forgets a phone: its token stops working at once.</summary>
    public void Remove(string id)
    {
        lock (_lock)
        {
            _phones = [.. _phones.Where(p => p.Id != id)];
            Keep();
        }

        PhonesChanged?.Invoke(this, EventArgs.Empty);
    }

    private void Keep() => _save(JsonSerializer.SerializeToUtf8Bytes(new SyncIdentityData(_pfx, _phones), SyncJson.Default.SyncIdentityData));

    private static string Hash(string token) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    private static byte[] NewCertificate()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var request = new CertificateRequest("CN=Mewgenics Cat Manager", key, HashAlgorithmName.SHA256);
        using var cert = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddYears(30));
        return cert.Export(X509ContentType.Pfx);
    }

    public void Dispose() => Certificate.Dispose();

    /// <summary>True for addresses of a home network, this computer included. Anything from the internet is turned away.</summary>
    public static bool IsLocalNetwork(IPAddress address)
    {
        ArgumentNullException.ThrowIfNull(address);
        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }

        if (IPAddress.IsLoopback(address))
        {
            return true;
        }

        if (address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetworkV6)
        {
            return address.IsIPv6LinkLocal || address.IsIPv6UniqueLocal;
        }

        var b = address.GetAddressBytes();
        return b[0] == 10 || (b[0] == 172 && b[1] is >= 16 and <= 31) || (b[0] == 192 && b[1] == 168) || (b[0] == 169 && b[1] == 254);
    }
}
