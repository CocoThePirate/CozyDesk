using System.Buffers.Binary;
using System.IO.Compression;

namespace CozyDesk.Core;

/// <summary>
/// A small PNG reader for custom packs: every color type at 8 bits, and palettes and greys below that. No interlacing.
/// It keeps the engine free of imaging libraries, and since packs come from strangers it checks every size before using it.
/// </summary>
public static class PngReader
{
    public const int MaxSide = 2048;

    /// <summary>Returns premultiplied BGRA pixels. Throws <see cref="InvalidDataException"/> with a readable reason.</summary>
    public static (uint[] Pixels, int Width, int Height) Read(byte[] file)
    {
        ReadOnlySpan<byte> signature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
        if (!file.AsSpan().StartsWith(signature)) throw new InvalidDataException("is not a PNG picture");

        int width = 0, height = 0, depth = 0, type = 0, at = 8;
        uint[] palette = [];
        byte[] fade = [];
        using var packed = new MemoryStream();
        while (at + 12 <= file.Length)
        {
            uint length = BinaryPrimitives.ReadUInt32BigEndian(file.AsSpan(at));
            if (length > file.Length - at - 12) throw new InvalidDataException("is cut short");
            var name = file.AsSpan(at + 4, 4);
            var data = file.AsSpan(at + 8, (int)length);
            if (name.SequenceEqual("IHDR"u8))
            {
                if (data.Length < 13) throw new InvalidDataException("has a damaged header");
                uint w = BinaryPrimitives.ReadUInt32BigEndian(data), h = BinaryPrimitives.ReadUInt32BigEndian(data[4..]);
                if (w is 0 or > MaxSide || h is 0 or > MaxSide) throw new InvalidDataException($"must be between 1 and {MaxSide} pixels on each side");
                (width, height, depth, type) = ((int)w, (int)h, data[8], data[9]);
                if (data[12] != 0) throw new InvalidDataException("is interlaced; save it without interlacing");
                bool known = depth == 8 ? type is 0 or 2 or 3 or 4 or 6 : depth is 1 or 2 or 4 && type is 0 or 3 && depth != 8 && depth < 8;
                if (!known) throw new InvalidDataException("uses a color format that isn't supported; save it as 8-bit RGBA");
            }
            else if (name.SequenceEqual("PLTE"u8))
            {
                palette = new uint[data.Length / 3];
                for (int i = 0; i < palette.Length; i++) palette[i] = 0xFF000000 | (uint)(data[i * 3] << 16 | data[i * 3 + 1] << 8 | data[i * 3 + 2]);
            }
            else if (name.SequenceEqual("tRNS"u8)) fade = data.ToArray();
            else if (name.SequenceEqual("IDAT"u8)) packed.Write(data);
            else if (name.SequenceEqual("IEND"u8)) break;
            at += 12 + (int)length;
        }
        if (width == 0 || packed.Length == 0) throw new InvalidDataException("has no picture in it");

        int channels = type switch { 2 => 3, 4 => 2, 6 => 4, _ => 1 };
        int stride = (width * channels * depth + 7) / 8, step = Math.Max(1, channels * depth / 8);
        var raw = new byte[(stride + 1) * height]; // known in advance, so a tiny file cannot unpack into gigabytes
        packed.Position = 0;
        try
        {
            using var unzip = new ZLibStream(packed, CompressionMode.Decompress);
            unzip.ReadExactly(raw);
        }
        catch (Exception e) when (e is IOException or InvalidDataException) { throw new InvalidDataException("is damaged"); }

        var pixels = new uint[width * height];
        for (int y = 0; y < height; y++)
        {
            var row = raw.AsSpan(y * (stride + 1) + 1, stride);
            var above = y > 0 ? raw.AsSpan((y - 1) * (stride + 1) + 1, stride) : default;
            Unfilter(raw[y * (stride + 1)], row, above, step);
            for (int x = 0; x < width; x++) pixels[y * width + x] = Premultiply(Pixel(row, x, type, depth, palette, fade));
        }
        return (pixels, width, height);
    }

    static uint Pixel(ReadOnlySpan<byte> row, int x, int type, int depth, uint[] palette, byte[] fade)
    {
        switch (type)
        {
            case 6: return Pack(row[x * 4], row[x * 4 + 1], row[x * 4 + 2], row[x * 4 + 3]);
            case 2: return Pack(row[x * 3], row[x * 3 + 1], row[x * 3 + 2], 255);
            case 4: return Pack(row[x * 2], row[x * 2], row[x * 2], row[x * 2 + 1]);
        }
        int value = depth == 8 ? row[x] : row[x * depth / 8] >> 8 - depth - x * depth % 8 & (1 << depth) - 1;
        if (type == 3) return value >= palette.Length ? 0 : value < fade.Length ? palette[value] & 0xFFFFFF | (uint)fade[value] << 24 : palette[value];
        byte grey = (byte)(value * 255 / ((1 << depth) - 1));
        return Pack(grey, grey, grey, 255);
        static uint Pack(byte r, byte g, byte b, byte a) => (uint)(a << 24 | r << 16 | g << 8 | b);
    }

    static uint Premultiply(uint c)
    {
        uint a = c >> 24;
        return a == 255 ? c : a << 24 | (c >> 16 & 255) * a / 255 << 16 | (c >> 8 & 255) * a / 255 << 8 | (c & 255) * a / 255;
    }

    static void Unfilter(byte filter, Span<byte> row, ReadOnlySpan<byte> above, int step)
    {
        for (int i = 0; i < row.Length; i++)
        {
            int left = i >= step ? row[i - step] : 0, up = above.IsEmpty ? 0 : above[i], corner = i >= step && !above.IsEmpty ? above[i - step] : 0;
            row[i] += filter switch
            {
                0 => 0,
                1 => (byte)left,
                2 => (byte)up,
                3 => (byte)((left + up) / 2),
                4 => Paeth(left, up, corner),
                _ => throw new InvalidDataException("is damaged"),
            };
        }
        static byte Paeth(int a, int b, int c)
        {
            int p = a + b - c, pa = Math.Abs(p - a), pb = Math.Abs(p - b), pc = Math.Abs(p - c);
            return (byte)(pa <= pb && pa <= pc ? a : pb <= pc ? b : c);
        }
    }
}
