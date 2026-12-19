using System.Buffers.Binary;

namespace OpenWigi.Viewer;

/// <summary>Os pixels que o PC manda (RGB565, little-endian) para o BGRA que a tela desenha.</summary>
public static class Rgb565
{
    /// <summary>Converte <paramref name="source"/> (2 bytes por pixel) em <paramref name="destination"/> (4 bytes por pixel).</summary>
    public static void ToBgra(ReadOnlySpan<byte> source, Span<byte> destination)
    {
        var pixels = source.Length / 2;
        if (destination.Length < pixels * 4)
            throw new ArgumentException("Destino pequeno demais.", nameof(destination));
        for (int i = 0, j = 0; i < pixels; i++, j += 4)
        {
            int x = BinaryPrimitives.ReadUInt16LittleEndian(source[(i * 2)..]);
            // Como a página do navegador: os bits altos repetidos nos baixos, para o branco dar 255.
            destination[j] = (byte)(((x << 3) & 0xF8) | ((x >> 2) & 7));        // B
            destination[j + 1] = (byte)(((x >> 3) & 0xFC) | ((x >> 9) & 3));   // G
            destination[j + 2] = (byte)(((x >> 8) & 0xF8) | (x >> 13));        // R
            destination[j + 3] = 255;
        }
    }
}
