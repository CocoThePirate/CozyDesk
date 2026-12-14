namespace CozyDesk.Core;

/// <summary>
/// Window frost for the top-left corner: feathery crystals growing in from both edges over a thin haze.
/// Each pixel knows when the ice reaches it, so one drawing covers every stage of creeping in and thawing.
/// </summary>
public sealed class FrostArt
{
    /// <summary>Size at 100% display scaling.</summary>
    public const int BaseWidth = 380, BaseHeight = 270;

    readonly byte[] _ice, _arrival;
    readonly float _scale;
    uint _rng = 0x51F0A7;

    public int Width { get; }
    public int Height { get; }

    public FrostArt(float scale)
    {
        _scale = scale;
        (Width, Height) = ((int)(BaseWidth * scale), (int)(BaseHeight * scale));
        _ice = new byte[Width * Height];
        _arrival = new byte[Width * Height];
        Haze();
        // Long feathers near the corner, shorter ones further along each edge.
        for (int i = 0; i < 24; i++)
        {
            float t = (i + Range(0.1f, 0.9f)) / 24, reach = (1 - t) * (1 - t);
            Feather(t * BaseWidth * 0.95f, 0, Range(0.55f, 1.9f), 22 + 165 * reach * Range(0.45f, 1), 0.95f, t * 0.6f, 0);
        }
        for (int i = 0; i < 17; i++)
        {
            float t = (i + Range(0.1f, 0.9f)) / 17, reach = (1 - t) * (1 - t);
            Feather(0, t * BaseHeight * 0.95f, Range(-0.3f, 1), 22 + 200 * reach * Range(0.45f, 1), 0.95f, t * 0.6f, 0);
        }
    }

    /// <summary>Draws the ice as it looks at <paramref name="growth"/> (0 to 1), premultiplied.</summary>
    public void Compose(Span<uint> pixels, float growth)
    {
        for (int i = 0; i < _ice.Length; i++)
        {
            float here = Math.Clamp((growth * 1.12f - _arrival[i] / 255f) * 9, 0, 1);
            uint a = (uint)(_ice[i] * here);
            pixels[i] = a << 24 | a * 232 / 255 << 16 | a * 244 / 255 << 8 | a;
        }
    }

    void Haze()
    {
        for (int y = 0; y < Height; y++)
            for (int x = 0; x < Width; x++)
            {
                float u = x / (float)Width, v = y / (float)Height;
                // Distance from the corner that also hugs the two edges.
                float far = MathF.Sqrt(u * v) * 1.5f + (u + v) * 0.55f + (Noise(x / (22 * _scale), y / (22 * _scale)) - 0.5f) * 0.22f;
                float a = Math.Clamp(1 - far, 0, 1);
                Lay(x, y, a * a * 0.7f * Edge(x, y), Math.Clamp(far, 0, 1));
            }
    }

    void Feather(float x, float y, float angle, float length, float thickness, float arrival, int depth)
    {
        var (sin, cos) = MathF.SinCos(angle);
        float spacing = depth == 0 ? 3.4f : 2.6f, next = spacing, curl = Range(-0.007f, 0.007f);
        for (float at = 0; at < length; at += 0.5f / _scale)
        {
            float t = at / length;
            angle += curl * 0.5f / _scale;
            (sin, cos) = MathF.SinCos(angle);
            x += cos * 0.5f / _scale;
            y += sin * 0.5f / _scale;
            float when = arrival + (1 - arrival) * t * (depth == 0 ? 0.9f : 0.35f);
            Dab(x, y, Math.Max(0.32f, thickness * (1 - t)), (0.85f - depth * 0.24f) * (1 - t * 0.6f), when);
            if (depth >= 2 || at < next) continue;
            next = at + spacing * Range(0.8f, 1.25f);
            float barb = length * (depth == 0 ? 0.34f : 0.36f) * MathF.Sqrt(1 - t) * (1 - t * 0.5f) * Range(0.65f, 1.1f);
            if (barb < 2.5f) continue;
            Feather(x, y, angle + 0.85f, barb, thickness * 0.6f, when, depth + 1);
            Feather(x, y, angle - 0.85f, barb * Range(0.8f, 1), thickness * 0.6f, when, depth + 1);
        }
    }

    void Dab(float cx, float cy, float radius, float alpha, float arrival)
    {
        cx *= _scale; cy *= _scale; radius *= _scale;
        for (int y = Math.Max(0, (int)(cy - radius - 1)); y <= Math.Min(Height - 1, (int)(cy + radius + 1)); y++)
            for (int x = Math.Max(0, (int)(cx - radius - 1)); x <= Math.Min(Width - 1, (int)(cx + radius + 1)); x++)
            {
                float dx = x + 0.5f - cx, dy = y + 0.5f - cy, cover = Math.Clamp(radius + 0.5f - MathF.Sqrt(dx * dx + dy * dy), 0, 1);
                if (cover > 0) Lay(x, y, cover * alpha * Edge(x, y), arrival);
            }
    }

    /// <summary>Fades at the far sides, so nothing is cut off by the picture's own border.</summary>
    float Edge(int x, int y) => Math.Min(1, Math.Min(Width - x, Height - y) / (70 * _scale));

    void Lay(int x, int y, float alpha, float arrival)
    {
        int i = y * Width + x;
        byte a = (byte)(Math.Clamp(alpha, 0, 1) * 235);
        if (a <= _ice[i]) return;
        byte when = (byte)(Math.Clamp(arrival, 0, 1) * 255);
        if (_ice[i] > 0) when = Math.Min(when, _arrival[i]); // a crystal never arrives later than the haze it grew from
        (_ice[i], _arrival[i]) = (a, when);
    }

    static float Noise(float x, float y)
    {
        int ix = (int)x, iy = (int)y;
        float fx = x - ix, fy = y - iy;
        fx = fx * fx * (3 - 2 * fx);
        fy = fy * fy * (3 - 2 * fy);
        float a = Hash(ix, iy), b = Hash(ix + 1, iy), c = Hash(ix, iy + 1), d = Hash(ix + 1, iy + 1);
        return a + (b - a) * fx + (c - a) * fy + (a - b - c + d) * fx * fy;
    }

    static float Hash(int x, int y)
    {
        uint h = (uint)(x * 374761393 + y * 668265263);
        h = (h ^ h >> 13) * 1274126177;
        return (h ^ h >> 16) / (float)uint.MaxValue;
    }

    float Range(float min, float max)
    {
        _rng ^= _rng << 13;
        _rng ^= _rng >> 17;
        _rng ^= _rng << 5;
        return min + (max - min) * (_rng >> 8) / (1 << 24);
    }
}
