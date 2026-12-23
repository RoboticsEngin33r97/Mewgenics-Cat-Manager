using Android.Security.Keystore;
using CatManager.Sync;
using Java.Security;
using Javax.Crypto;
using Javax.Crypto.Spec;

namespace CatManager.Phone;

/// <summary>
/// The key to the phone's encrypted files. It is random, and on disk only wrapped by a key that never leaves the Android
/// Keystore (the phone's security chip where there is one). A copy of the app's folder is therefore useless elsewhere.
/// </summary>
internal static class PhoneKey
{
    private const string Store = "AndroidKeyStore", Alias = "mewcats", Mode = "AES/GCM/NoPadding";
    private const int IvLength = 12;

    /// <summary>The key of the files in <paramref name="folder"/>, made the first time.</summary>
    public static byte[] Get(string folder)
    {
        var file = Path.Combine(folder, "k.bin");
        var store = KeyStore.GetInstance(Store)!;
        store.Load(null);
        if (File.Exists(file) && store.GetKey(Alias, null) is { } old)
        {
            try
            {
                var wrapped = File.ReadAllBytes(file);
                using var open = Cipher.GetInstance(Mode)!;
                open.Init(CipherMode.DecryptMode, old, new GCMParameterSpec(128, wrapped, 0, IvLength));
                return open.DoFinal(wrapped, IvLength, wrapped.Length - IvLength)!;
            }
            catch (Exception ex) when (ex is GeneralSecurityException or Java.Lang.IllegalArgumentException)
            {
                // The Keystore lost its key: what was encrypted cannot be read by anyone any more. Start afresh.
            }
        }

        var generator = KeyGenerator.GetInstance(KeyProperties.KeyAlgorithmAes, Store)!;
        generator.Init(new KeyGenParameterSpec.Builder(Alias, KeyStorePurpose.Encrypt | KeyStorePurpose.Decrypt)
            .SetBlockModes(KeyProperties.BlockModeGcm)!.SetEncryptionPaddings(KeyProperties.EncryptionPaddingNone)!.SetKeySize(256)!.Build());
        var key = SecurePack.NewKey();
        using var seal = Cipher.GetInstance(Mode)!;
        seal.Init(CipherMode.EncryptMode, generator.GenerateKey());
        var sealedKey = seal.DoFinal(key)!;
        Directory.CreateDirectory(folder);
        File.WriteAllBytes(file, [.. seal.GetIV()!, .. sealedKey]);
        return key;
    }
}
