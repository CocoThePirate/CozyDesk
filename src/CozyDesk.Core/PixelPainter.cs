namespace CozyDesk.Core;

/// <summary>Four tones of one colour, from shadow to highlight.</summary>
public readonly record struct Tones(uint Shadow, uint Mid, uint Light, uint High)
{
    public static implicit operator Tones(uint flat) => new(flat, flat, flat, flat);
}

/// <summary>
/// Draws shapes straight onto a pixel grid with hard edges, a few flat tones and dark outlines, so the same drawing is
/// real pixel art at any resolution. Structural shapes carry a part number; markings are clipped to a part they sit on.
/// </summary>
public readonly ref struct PixelPainter(Span<uint> pixels, Span<byte> parts, int width, int height, float scale)
{
    readonly Span<uint> _px = pixels;
    readonly Span<byte> _part = parts;
    readonly int _width = width, _height = height;
    readonly float _scale = scale;

    void Paint(int x, int y, byte part, byte on, uint colour)
    {
        int i = y * _width + x;
        if (on != 0)
        {
            if (_part[i] == on) _px[i] = colour;
            return;
        }
        _px[i] = colour;
        _part[i] = part;
    }

    static uint Tone(in Tones t, float nx, float ny, int x, int y)
    {
        // Light from the upper left; a faint checkerboard softens the steps between tones.
        float light = -(0.5f * nx + 0.8f * ny) + (((x + y) & 1) == 0 ? 0.05f : -0.05f);
        return light < -0.5f ? t.Shadow : light < 0.3f ? t.Mid : light < 0.78f ? t.Light : t.High;
    }

    (int X0, int Y0, int X1, int Y1) Cells(float left, float top, float right, float bottom) =>
        (Math.Max(0, (int)(left * _scale) - 1), Math.Max(0, (int)(top * _scale) - 1),
         Math.Min(_width - 1, (int)(right * _scale) + 1), Math.Min(_height - 1, (int)(bottom * _scale) + 1));

    /// <param name="on">When set, paint only where this part is already showing.</param>
    public void Ellipse(byte part, in Tones tones, float cx, float cy, float rx, float ry, float angle = 0, byte on = 0)
    {
        var (sin, cos) = MathF.SinCos(angle);
        float reach = Math.Max(rx, ry);
        var b = Cells(cx - reach, cy - reach, cx + reach, cy + reach);
        for (int y = b.Y0; y <= b.Y1; y++)
            for (int x = b.X0; x <= b.X1; x++)
            {
                float dx = (x + 0.5f) / _scale - cx, dy = (y + 0.5f) / _scale - cy;
                float u = (dx * cos + dy * sin) / rx, v = (dy * cos - dx * sin) / ry;
                if (u * u + v * v > 1) continue;
                Paint(x, y, part, on, Tone(tones, u * cos - v * sin, u * sin + v * cos, x, y));
            }
    }

    /// <summary>A ring, for handles and rims.</summary>
    public void Ring(byte part, in Tones tones, float cx, float cy, float outer, float inner)
    {
        var b = Cells(cx - outer, cy - outer, cx + outer, cy + outer);
        for (int y = b.Y0; y <= b.Y1; y++)
            for (int x = b.X0; x <= b.X1; x++)
            {
                float dx = (x + 0.5f) / _scale - cx, dy = (y + 0.5f) / _scale - cy, d = MathF.Sqrt(dx * dx + dy * dy);
                if (d <= outer && d >= inner) Paint(x, y, part, 0, Tone(tones, dx / outer, dy / outer, x, y));
            }
    }

    /// <summary>A bent limb, tail or stroke: a curve whose thickness runs from r0 to r1.</summary>
    public void Curve(byte part, in Tones tones, float x0, float y0, float x1, float y1, float x2, float y2, float r0, float r1, byte on = 0)
    {
        const int Steps = 20;
        float thinnest = 0.5f / _scale, r = Math.Max(Math.Max(r0, r1), thinnest);
        var b = Cells(Math.Min(x0, Math.Min(x1, x2)) - r, Math.Min(y0, Math.Min(y1, y2)) - r, Math.Max(x0, Math.Max(x1, x2)) + r, Math.Max(y0, Math.Max(y1, y2)) + r);
        // The same for every pixel, so worked out once.
        Span<(float X, float Y, float Inverse)> dots = stackalloc (float, float, float)[Steps + 1];
        for (int i = 0; i <= Steps; i++)
        {
            float t = i / (float)Steps, m = 1 - t;
            dots[i] = (m * m * x0 + 2 * m * t * x1 + t * t * x2, m * m * y0 + 2 * m * t * y1 + t * t * y2, 1 / Math.Max(r0 + (r1 - r0) * t, thinnest));
        }
        for (int y = b.Y0; y <= b.Y1; y++)
            for (int x = b.X0; x <= b.X1; x++)
            {
                if (on != 0 && _part[y * _width + x] != on) continue;
                float px = (x + 0.5f) / _scale, py = (y + 0.5f) / _scale, best = 1, nx = 0, ny = 0;
                foreach (ref readonly var dot in dots)
                {
                    float dx = (px - dot.X) * dot.Inverse, dy = (py - dot.Y) * dot.Inverse;
                    float d = dx * dx + dy * dy;
                    if (d < best) (best, nx, ny) = (d, dx, dy);
                }
                if (best < 1) Paint(x, y, part, on, Tone(tones, nx, ny, x, y));
            }
    }

    public void Line(byte part, in Tones tones, float x0, float y0, float x1, float y1, float r, byte on = 0) =>
        Curve(part, tones, x0, y0, (x0 + x1) / 2, (y0 + y1) / 2, x1, y1, r, r, on);

    public void Triangle(byte part, in Tones tones, float ax, float ay, float bx, float by, float cx, float cy, byte on = 0)
    {
        var b = Cells(Math.Min(ax, Math.Min(bx, cx)), Math.Min(ay, Math.Min(by, cy)), Math.Max(ax, Math.Max(bx, cx)), Math.Max(ay, Math.Max(by, cy)));
        float middle = (ax + bx + cx) / 3;
        for (int y = b.Y0; y <= b.Y1; y++)
            for (int x = b.X0; x <= b.X1; x++)
            {
                float px = (x + 0.5f) / _scale, py = (y + 0.5f) / _scale;
                float d1 = (px - bx) * (ay - by) - (ax - bx) * (py - by), d2 = (px - cx) * (by - cy) - (bx - cx) * (py - cy), d3 = (px - ax) * (cy - ay) - (cx - ax) * (py - ay);
                if ((d1 < 0 || d2 < 0 || d3 < 0) && (d1 > 0 || d2 > 0 || d3 > 0)) continue;
                Paint(x, y, part, on, px < middle ? tones.Light : tones.Mid);
            }
    }

    /// <summary>A rounded box. <paramref name="round"/> shades it like a cylinder instead of a flat panel.</summary>
    public void Box(byte part, in Tones tones, float left, float top, float right, float bottom, float corner, bool round = false, byte on = 0)
    {
        var b = Cells(left, top, right, bottom);
        for (int y = b.Y0; y <= b.Y1; y++)
            for (int x = b.X0; x <= b.X1; x++)
            {
                float px = (x + 0.5f) / _scale, py = (y + 0.5f) / _scale;
                if (px < left || px > right || py < top || py > bottom) continue;
                float ox = Math.Max(0, Math.Max(left + corner - px, px - right + corner)), oy = Math.Max(0, Math.Max(top + corner - py, py - bottom + corner));
                if (ox * ox + oy * oy > corner * corner) continue;
                float u = (px - left) / (right - left) * 2 - 1, v = (py - top) / (bottom - top) * 2 - 1;
                Paint(x, y, part, on, round ? Tone(tones, u * 1.3f, v * 0.25f, x, y) : Tone(tones, u * 0.2f, v * 0.95f, x, y));
            }
    }

    bool Any(int x, int y, int above) =>
        (x > 0 && _part[y * _width + x - 1] > above) || (x < _width - 1 && _part[y * _width + x + 1] > above)
        || (y > 0 && _part[(y - 1) * _width + x] > above) || (y < _height - 1 && _part[(y + 1) * _width + x] > above);

    /// <summary>Darkens each part where a higher-numbered one overlaps it, separating legs from body and head from chest.</summary>
    public void SeparateParts()
    {
        for (int y = 0; y < _height; y++)
            for (int x = 0; x < _width; x++)
            {
                int i = y * _width + x;
                if (_part[i] != 0 && Any(x, y, _part[i])) _px[i] = Darken(_px[i]);
            }
    }

    public void Outline(uint colour)
    {
        for (int y = 0; y < _height; y++)
            for (int x = 0; x < _width; x++)
                if (_part[y * _width + x] == 0 && Any(x, y, 0)) _px[y * _width + x] = colour;
    }

    /// <summary>Translucent puff that never covers solid artwork.</summary>
    public void Mist(float cx, float cy, float radius, uint alpha)
    {
        var b = Cells(cx - radius, cy - radius, cx + radius, cy + radius);
        uint grey = alpha * 7 / 8, colour = alpha << 24 | grey << 16 | grey << 8 | alpha; // premultiplied
        for (int y = b.Y0; y <= b.Y1; y++)
            for (int x = b.X0; x <= b.X1; x++)
            {
                float dx = (x + 0.5f) / _scale - cx, dy = (y + 0.5f) / _scale - cy;
                int i = y * _width + x;
                if (dx * dx + dy * dy <= radius * radius && _px[i] >> 24 < alpha) _px[i] = colour;
            }
    }

    static uint Darken(uint c) => 0xFF000000 | (c >> 16 & 255) * 5 / 8 << 16 | (c >> 8 & 255) * 5 / 8 << 8 | (c & 255) * 5 / 8;
}
