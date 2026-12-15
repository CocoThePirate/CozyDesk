namespace CozyDesk.Core;

/// <summary>Drawing pixel art into pixel art: pictures copied, enlarged by whole pixels, mirrored and faded.</summary>
public static class PixelCanvas
{
    /// <summary>Puts <paramref name="src"/> with its top-left at (x, y), blending premultiplied pixels over what is there.</summary>
    public static void Blit(Span<uint> dst, int dw, int dh, ReadOnlySpan<uint> src, int sw, int sh, int x, int y, bool mirror = false, int zoom = 1, float alpha = 1)
    {
        if (alpha <= 0.01f) return;
        zoom = Math.Max(1, zoom);
        uint a256 = (uint)Math.Clamp(alpha * 256, 0, 256);
        for (int sy = 0; sy < sh; sy++)
            for (int sx = 0; sx < sw; sx++)
            {
                uint c = src[sy * sw + (mirror ? sw - 1 - sx : sx)];
                if (c >> 24 == 0) continue;
                if (a256 < 256) c = Scale(c, a256);
                for (int zy = 0; zy < zoom; zy++)
                {
                    int py = y + sy * zoom + zy;
                    if ((uint)py >= (uint)dh) continue;
                    for (int zx = 0; zx < zoom; zx++)
                    {
                        int px = x + sx * zoom + zx;
                        if ((uint)px < (uint)dw) dst[py * dw + px] = Over(c, dst[py * dw + px]);
                    }
                }
            }
    }

    public static void Fill(Span<uint> dst, int dw, int dh, int x, int y, int w, int h, uint colour)
    {
        for (int py = Math.Max(0, y); py < Math.Min(dh, y + h); py++)
            for (int px = Math.Max(0, x); px < Math.Min(dw, x + w); px++) dst[py * dw + px] = Over(colour, dst[py * dw + px]);
    }

    public static void Dot(Span<uint> dst, int dw, int dh, int x, int y, uint colour)
    {
        if ((uint)x < (uint)dw && (uint)y < (uint)dh) dst[y * dw + x] = Over(colour, dst[y * dw + x]);
    }

    /// <summary>A colour given as straight ARGB, faded and premultiplied.</summary>
    public static uint Colour(uint argb, float alpha = 1)
    {
        uint a = (uint)Math.Clamp((argb >> 24) * alpha, 0, 255);
        return a << 24 | ((argb >> 16 & 0xFF) * a / 255) << 16 | ((argb >> 8 & 0xFF) * a / 255) << 8 | (argb & 0xFF) * a / 255;
    }

    static uint Scale(uint c, uint a256) =>
        ((c >> 24) * a256 >> 8) << 24 | ((c >> 16 & 0xFF) * a256 >> 8) << 16 | ((c >> 8 & 0xFF) * a256 >> 8) << 8 | (c & 0xFF) * a256 >> 8;

    /// <summary>Premultiplied "over".</summary>
    public static uint Over(uint top, uint under)
    {
        uint a = top >> 24;
        if (a == 255 || under == 0) return top;
        if (a == 0) return under;
        uint keep = 255 - a;
        return Math.Min(255, a + ((under >> 24) * keep + 127) / 255) << 24
            | Math.Min(255, (top >> 16 & 0xFF) + ((under >> 16 & 0xFF) * keep + 127) / 255) << 16
            | Math.Min(255, (top >> 8 & 0xFF) + ((under >> 8 & 0xFF) * keep + 127) / 255) << 8
            | Math.Min(255, (top & 0xFF) + ((under & 0xFF) * keep + 127) / 255);
    }
}

/// <summary>A piece of pixel art to show on an overlay, in screen pixels. A new <see cref="Version"/> means the pixels changed.</summary>
public readonly record struct Picture(string Key, uint[] Pixels, int Width, int Height, int Version, float Left, float Top, float Cell, float Alpha = 1, bool Smooth = false);
