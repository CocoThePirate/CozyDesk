namespace CozyDesk.Mac;

/// <summary>The snow from the Windows version, painted without Direct2D. Shapes live in a -50..50 box, as they do there.</summary>
static class SnowArt
{
    public const int Soft = 0, Flake = 1, Star = 2;

    public static uint[] Sprite(int kind, int size)
    {
        const int Fine = 4;
        var pixels = new uint[size * size];
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float a = 0, r = 0, g = 0, b = 0;
                for (int s = 0; s < Fine * Fine; s++)
                {
                    float px = (x + (s % Fine + 0.5f) / Fine) / size * 100 - 50, py = (y + (s / Fine + 0.5f) / Fine) / size * 100 - 50;
                    var c = kind == Soft ? Dot(MathF.Sqrt(px * px + py * py) / 48) : Arms(px, py, kind == Flake);
                    (a, r, g, b) = (a + c.A, r + c.R * c.A, g + c.G * c.A, b + c.B * c.A);
                }
                pixels[y * size + x] = Pack(a / (Fine * Fine), r / (Fine * Fine), g / (Fine * Fine), b / (Fine * Fine));
            }
        return pixels;
    }

    /// <summary>Snow lying on something: one column of <paramref name="pixels"/> for each depth given, in half points.</summary>
    public static void Bank(Span<uint> pixels, int columns, int rows, ReadOnlySpan<float> depths, float perPoint)
    {
        pixels.Clear();
        for (int x = 0; x < columns; x++)
        {
            float deep = depths[x] * perPoint;
            if (deep < 0.3f * perPoint) continue;
            float fade = Math.Min(1, depths[x] / 2);
            for (int y = Math.Max(0, (int)(rows - deep)); y < rows; y++)
            {
                float t = Math.Clamp((y + 0.5f - (rows - deep)) / deep, 0, 1);
                var c = Along(t, (0, 1, 1, 1, 0), (0.07f, 0.80f, 0.88f, 0.98f, 0.75f), (0.16f, 1, 1, 1, 1), (1, 0.84f, 0.91f, 0.99f, 1));
                float a = c.A * fade;
                pixels[y * columns + x] = Pack(a, c.R * a, c.G * a, c.B * a);
            }
        }
    }

    static (float R, float G, float B, float A) Dot(float far) => far >= 1 ? default
        : Along(far, (0, 1, 1, 1, 1), (0.45f, 1, 1, 1, 0.95f), (0.72f, 0.72f, 0.83f, 0.96f, 0.5f), (1, 0.6f, 0.75f, 0.95f, 0));

    static (float R, float G, float B, float A) Arms(float x, float y, bool ornate)
    {
        float near = 1000;
        for (int i = 0; i < 6; i++)
        {
            // Turn the point rather than the arm.
            var (sin, cos) = MathF.SinCos(i * MathF.PI / 3);
            float ax = x * cos + y * sin, ay = -x * sin + y * cos;
            near = Math.Min(near, Distance(ax, ay, 0, 0, 0, -40));
            near = ornate ? Math.Min(near, Math.Min(Distance(ax, ay, 0, -22, -13, -34), Distance(ax, ay, 0, -22, 13, -34)))
                : Math.Min(near, Distance(ax, ay, -7, -28, 7, -28));
        }
        float white = ornate ? 3.5f : 4.5f, rim = ornate ? 6.5f : 8;
        return near < white ? (1, 1, 1, 1) : near < rim ? (0.55f, 0.70f, 0.92f, 0.5f) : default;
    }

    static float Distance(float x, float y, float x1, float y1, float x2, float y2)
    {
        float dx = x2 - x1, dy = y2 - y1, t = Math.Clamp(((x - x1) * dx + (y - y1) * dy) / (dx * dx + dy * dy), 0, 1);
        (x, y) = (x - x1 - dx * t, y - y1 - dy * t);
        return MathF.Sqrt(x * x + y * y);
    }

    static (float R, float G, float B, float A) Along(float t, params ReadOnlySpan<(float At, float R, float G, float B, float A)> stops)
    {
        int i = 1;
        while (i < stops.Length - 1 && t > stops[i].At) i++;
        var (p, q) = (stops[i - 1], stops[i]);
        float f = Math.Clamp((t - p.At) / (q.At - p.At), 0, 1);
        return (p.R + (q.R - p.R) * f, p.G + (q.G - p.G) * f, p.B + (q.B - p.B) * f, p.A + (q.A - p.A) * f);
    }

    static uint Pack(float a, float r, float g, float b) => Byte(a) << 24 | Byte(r) << 16 | Byte(g) << 8 | Byte(b);
    static uint Byte(float v) => (uint)Math.Clamp(v * 255 + 0.5f, 0, 255);
}
