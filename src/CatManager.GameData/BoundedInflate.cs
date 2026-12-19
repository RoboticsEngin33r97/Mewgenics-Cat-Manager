using System.IO.Compression;

namespace CatManager.GameData;

/// <summary>
/// zlib decompression with a ceiling on the output size. A few hundred bytes of zlib data can expand to gigabytes
/// (a "decompression bomb"); reading the game's art and PNG data through this class turns such data into an
/// <see cref="InvalidDataException"/>, which the callers already handle, instead of running out of memory.
/// </summary>
public static class BoundedInflate
{
    /// <summary>The largest output any game asset needs: far above the biggest SWF in resources.gpak.</summary>
    public const int DefaultMaxBytes = 256 << 20;

    /// <summary>Decompresses a zlib stream held in <paramref name="source"/> at the given range.</summary>
    /// <param name="source">Buffer holding the compressed bytes.</param>
    /// <param name="offset">Start of the zlib data in <paramref name="source"/>.</param>
    /// <param name="count">Length of the zlib data.</param>
    /// <param name="maxBytes">Largest decompressed size accepted.</param>
    /// <param name="what">Name of the data, for the error message.</param>
    /// <returns>The decompressed bytes.</returns>
    /// <exception cref="InvalidDataException">The data is not valid zlib or decompresses to more than <paramref name="maxBytes"/>.</exception>
    public static byte[] Zlib(byte[] source, int offset, int count, int maxBytes, string what)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (offset < 0 || count < 0 || offset > source.Length - count)
        {
            throw new InvalidDataException($"{what}: compressed data lies outside its buffer");
        }

        return Zlib(new MemoryStream(source, offset, count, writable: false), maxBytes, what);
    }

    /// <summary>Decompresses the zlib stream <paramref name="compressed"/> (read from its current position).</summary>
    /// <inheritdoc cref="Zlib(byte[], int, int, int, string)"/>
    public static byte[] Zlib(Stream compressed, int maxBytes, string what)
    {
        ArgumentNullException.ThrowIfNull(compressed);
        ArgumentOutOfRangeException.ThrowIfNegative(maxBytes);
        using var z = new ZLibStream(compressed, CompressionMode.Decompress);
        using var ms = new MemoryStream();
        var buffer = new byte[81920];
        int read;
        while ((read = z.Read(buffer, 0, buffer.Length)) > 0)
        {
            if (ms.Length + read > maxBytes)
            {
                throw new InvalidDataException($"{what}: decompresses to more than {maxBytes} bytes");
            }

            ms.Write(buffer, 0, read);
        }

        return ms.ToArray();
    }
}
