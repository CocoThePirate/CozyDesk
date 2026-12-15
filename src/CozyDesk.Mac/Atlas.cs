using System.Runtime.InteropServices;
using System.Globalization;
using CozyDesk.Core;
using static CozyDesk.Mac.Mac;
using Sprite = CozyDesk.Core.Sprite;

namespace CozyDesk.Mac;

/// <summary>A cell of the atlas, in pixels.</summary>
readonly record struct Cell(int Left, int Top, int Right, int Bottom);

/// <summary>
/// The same vector art as the Windows atlas, drawn once with Core Graphics at the size it will be shown, so every
/// particle on a screen comes from one texture. Shapes live in a -50..50 box, with y pointing down.
/// </summary>
sealed unsafe class Atlas : IDisposable
{
    public const int Glow = 10, Bulb = 11, Pile = 12, CellCount = 13;
    public const int FirstCustom = (int)Sprite.Custom;

    const string PetalPath = "M0,46 C-40,20 -36,-26 -9,-44 L0,-31 L9,-44 C36,-26 40,20 0,46 Z";
    const string PetalFoldPath = "M0,46 C-34,24 -30,-20 -4,-42 C6,-22 10,14 0,46 Z";
    const string MaplePath = "M0,-48 L8,-31 L16,-35 L13,-11 L26,-25 L30,-16 L45,-19 L39,-6 L46,0 L24,17 L27,26 L3,22 L3,46 L-3,46 L-3,22 L-27,26 L-24,17 L-46,0 L-39,-6 L-45,-19 L-30,-16 L-26,-25 L-13,-11 L-16,-35 L-8,-31 Z";
    const string OakPath = "M0,-47 C15,-47 18,-34 10,-28 C27,-31 28,-13 14,-9 C33,-9 31,10 15,11 C28,16 22,30 3,29 L3,47 L-3,47 L-3,29 C-22,30 -28,16 -15,11 C-31,10 -33,-9 -14,-9 C-28,-13 -27,-31 -10,-28 C-18,-34 -15,-47 0,-47 Z";
    const string BulbPath = "M-9,-34 L9,-34 L9,-20 C26,-8 22,26 0,40 C-22,26 -26,-8 -9,-20 Z";

    readonly Cell[] _cells = new Cell[CellCount + PackLoader.MaxParticleFrames];

    public Texture Texture { get; }
    public float Scale { get; }
    public Pack? Pack { get; }
    public Cell this[int cell] => _cells[cell];

    public Atlas(Gpu gpu, float scale, Pack? pack)
    {
        (Scale, Pack) = (scale, pack);
        ReadOnlySpan<(int W, int H)> sizes =
        [
            (10, 10), (19, 19), (19, 19), (23, 23), (23, 23), (36, 36), (36, 36), (6, 46), (20, 10), (46, 46), // Sprite order
            (48, 48), (14, 14), (4, 32),
        ];
        int x = 2, height = 0;
        for (int i = 0; i < CellCount + (pack?.Frames.Length ?? 0); i++)
        {
            var (across, down) = i < CellCount ? sizes[i] : (pack!.Size * 1.15f, pack.Size * 1.15f * pack.Height / pack.Width);
            int w = Math.Max(4, (int)MathF.Ceiling(across * scale)), h = Math.Max(4, (int)MathF.Ceiling(down * scale));
            _cells[i] = new(x, 2, x + w, 2 + h);
            x += w + 4; // gutters stop neighbours bleeding in when filtering
            height = Math.Max(height, h);
        }
        int width = x;
        height += 4;

        var pixels = new uint[width * height];
        using (var art = new Canvas(pixels, width, height))
        {
            Draw(art);
            for (int i = 0; i < (pack?.Frames.Length ?? 0); i++) Canvas.Enlarge(pixels, width, pack!.Frames[i], pack.Width, pack.Height, _cells[CellCount + i]);
        }
        Texture = gpu.NewTexture(pixels, width, height);
    }

    void Draw(Canvas art)
    {
        Cell(Sprite.SnowSoft); // the cool rim keeps white flakes visible over white windows
        art.Radial(48, (0, 1, 1, 1, 1), (0.45f, 1, 1, 1, 0.95f), (0.72f, 0.72f, 0.83f, 0.96f, 0.5f), (1, 0.6f, 0.75f, 0.95f, 0));
        Cell(Sprite.SnowFlake);
        Arms(13, 0.55f, 0.70f, 0.92f, 0.5f, true);
        Arms(7, 1, 1, 1, 1, true);
        Cell(Sprite.SnowStar);
        Arms(16, 0.55f, 0.70f, 0.92f, 0.5f, false);
        Arms(9, 1, 1, 1, 1, false);

        Cell(Sprite.Petal);
        art.Path(PetalPath, (1, 0.97f, 0.98f), (0.93f, 0.72f, 0.80f));
        art.Line(0, 40, 0, -12, 2.5f, 0.86f, 0.55f, 0.66f, 0.5f);
        Cell(Sprite.PetalSplit);
        art.Path(PetalPath, (0.94f, 0.80f, 0.86f), (0.88f, 0.64f, 0.73f));
        art.Path(PetalFoldPath, (1, 0.98f, 0.99f), (0.97f, 0.82f, 0.88f));

        foreach (var leaf in (ReadOnlySpan<Sprite>)[Sprite.Maple, Sprite.Oak])
        {
            Cell(leaf);
            art.Path(leaf == Sprite.Maple ? MaplePath : OakPath, (1, 1, 0.96f), (0.80f, 0.72f, 0.68f));
            art.Line(0, 24, 0, -34, 3, 0.45f, 0.35f, 0.3f, 0.5f);
            foreach (int side in (ReadOnlySpan<int>)[-1, 1])
            {
                art.Line(0, 14, side * (leaf == Sprite.Maple ? 34 : 20), leaf == Sprite.Maple ? -8 : 2, 2.4f, 0.45f, 0.35f, 0.3f, 0.45f);
                art.Line(0, -4, side * 17, -20, 2.2f, 0.45f, 0.35f, 0.3f, 0.4f);
            }
        }

        Cell(Sprite.Rain);
        art.Fill(-17, -50, 34, 98, -50, 48, (0, 0.62f, 0.76f, 0.95f, 0), (0.6f, 0.62f, 0.76f, 0.95f, 0.55f), (1, 0.78f, 0.88f, 1, 0.95f));
        Cell(Sprite.Splash);
        art.Ring(0, 12, 44, 26, 7, 0.66f, 0.80f, 0.95f, 0.85f);
        art.Dot(-16, -30, 6, 0.75f, 0.87f, 1, 0.9f);
        art.Dot(20, -38, 5, 0.75f, 0.87f, 1, 0.8f);
        Cell(Sprite.Firefly);
        art.Radial(50, (0, 1, 1, 0.88f, 1), (0.12f, 1, 0.96f, 0.6f, 1), (0.22f, 1, 0.85f, 0.35f, 0.55f), (0.5f, 1, 0.78f, 0.22f, 0.18f), (1, 1, 0.7f, 0.15f, 0));

        Cell(Glow);
        art.Radial(50, (0, 1, 1, 1, 0.55f), (0.35f, 1, 1, 1, 0.2f), (1, 1, 1, 1, 0));
        Cell(Bulb);
        art.Path(BulbPath, (1, 1, 1), (0.82f, 0.82f, 0.82f));
        art.Box(-11, -48, 22, 16, 0.25f, 0.28f, 0.25f);
        art.Dot(-7, -2, 5, 1, 1, 1, 0.9f);
        Cell(Pile); // a thin vertical slice; the soft top edge hides the steps between neighbouring columns
        art.Fill(-50, -50, 100, 100, -50, 50, (0, 1, 1, 1, 0), (0.07f, 0.80f, 0.88f, 0.98f, 0.75f), (0.16f, 1, 1, 1, 1), (1, 0.84f, 0.91f, 0.99f, 1));

        void Cell(object id)
        {
            var r = _cells[id is Sprite s ? (int)s : (int)id];
            art.Place((r.Left + r.Right) / 2f, (r.Top + r.Bottom) / 2f, (r.Right - r.Left) / 100f, (r.Bottom - r.Top) / 100f);
        }

        void Arms(float width, float r, float g, float b, float a, bool ornate)
        {
            for (int i = 0; i < 6; i++)
            {
                var (sin, cos) = MathF.SinCos(i * MathF.PI / 3);
                Arm(0, 0, 0, -40);
                if (ornate) { Arm(0, -22, -13, -34); Arm(0, -22, 13, -34); }
                else Arm(-7, -28, 7, -28);

                void Arm(float x1, float y1, float x2, float y2) =>
                    art.Line(x1 * cos - y1 * sin, x1 * sin + y1 * cos, x2 * cos - y2 * sin, x2 * sin + y2 * cos, width, r, g, b, a);
            }
        }
    }

    public void Dispose() => Texture.Dispose();
}

/// <summary>Core Graphics drawing into pixels of our own, with y pointing down as on Windows.</summary>
sealed unsafe class Canvas : IDisposable
{
    readonly nint _c;
    readonly System.Runtime.InteropServices.GCHandle _pin;

    public Canvas(uint[] pixels, int width, int height)
    {
        _pin = System.Runtime.InteropServices.GCHandle.Alloc(pixels, System.Runtime.InteropServices.GCHandleType.Pinned);
        _c = CGBitmapContextCreate((void*)_pin.AddrOfPinnedObject(), (nuint)width, (nuint)height, 8, (nuint)width * 4, Rgb, Bgra);
        CGContextTranslateCTM(_c, 0, height);
        CGContextScaleCTM(_c, 1, -1);
        CGContextSaveGState(_c);
    }

    /// <summary>Puts the -50..50 box at a point, scaled.</summary>
    public void Place(float x, float y, float sx, float sy)
    {
        CGContextRestoreGState(_c);
        CGContextSaveGState(_c);
        CGContextTranslateCTM(_c, x, y);
        CGContextScaleCTM(_c, sx, sy);
    }

    public void Line(float x1, float y1, float x2, float y2, float width, float r, float g, float b, float a)
    {
        CGContextSetRGBStrokeColor(_c, r, g, b, a);
        CGContextSetLineWidth(_c, width);
        CGContextBeginPath(_c);
        CGContextMoveToPoint(_c, x1, y1);
        CGContextAddLineToPoint(_c, x2, y2);
        CGContextStrokePath(_c);
    }

    /// <summary>A smooth curve through a row of points, each a quarter and three quarters of the way across.</summary>
    public void Curve(ReadOnlySpan<(float X, float Y)> points, float width, float r, float g, float b, float a)
    {
        CGContextSetRGBStrokeColor(_c, r, g, b, a);
        CGContextSetLineWidth(_c, width);
        CGContextBeginPath(_c);
        CGContextMoveToPoint(_c, points[0].X, points[0].Y);
        for (int i = 1; i + 2 < points.Length; i += 3)
            CGContextAddCurveToPoint(_c, points[i].X, points[i].Y, points[i + 1].X, points[i + 1].Y, points[i + 2].X, points[i + 2].Y);
        CGContextStrokePath(_c);
    }

    public void Dot(float x, float y, float radius, float r, float g, float b, float a)
    {
        CGContextSetRGBFillColor(_c, r, g, b, a);
        CGContextFillEllipseInRect(_c, new Rect(x - radius, y - radius, radius * 2, radius * 2));
    }

    public void Ring(float x, float y, float rx, float ry, float width, float r, float g, float b, float a)
    {
        CGContextSetRGBStrokeColor(_c, r, g, b, a);
        CGContextSetLineWidth(_c, width);
        CGContextStrokeEllipseInRect(_c, new Rect(x - rx, y - ry, rx * 2, ry * 2));
    }

    public void Box(float x, float y, float w, float h, float r, float g, float b)
    {
        CGContextSetRGBFillColor(_c, r, g, b, 1);
        CGContextFillRect(_c, new Rect(x, y, w, h));
    }

    public void Radial(float radius, params ReadOnlySpan<(float At, float R, float G, float B, float A)> stops)
    {
        nint gradient = Gradient(stops);
        CGContextDrawRadialGradient(_c, gradient, new Dot(0, 0), 0, new Dot(0, 0), radius, 0);
        CGGradientRelease(gradient);
    }

    /// <summary>A rectangle filled with a gradient running from top to bottom.</summary>
    public void Fill(float x, float y, float w, float h, float top, float bottom, params ReadOnlySpan<(float At, float R, float G, float B, float A)> stops)
    {
        CGContextSaveGState(_c);
        CGContextClipToRect(_c, new Rect(x, y, w, h));
        Down(top, bottom, stops);
        CGContextRestoreGState(_c);
    }

    public void Path(string data, (float R, float G, float B) top, (float R, float G, float B) bottom)
    {
        CGContextSaveGState(_c);
        CGContextBeginPath(_c);
        Trace(data);
        CGContextEOClip(_c); // Direct2D's default fill rule
        Down(-50, 50, [(0, top.R, top.G, top.B, 1), (1, bottom.R, bottom.G, bottom.B, 1)]);
        CGContextRestoreGState(_c);
    }

    void Down(float top, float bottom, ReadOnlySpan<(float At, float R, float G, float B, float A)> stops)
    {
        nint gradient = Gradient(stops);
        CGContextDrawLinearGradient(_c, gradient, new Dot(0, top), new Dot(0, bottom), 3 /* carry on past both ends */);
        CGGradientRelease(gradient);
    }

    static nint Gradient(ReadOnlySpan<(float At, float R, float G, float B, float A)> stops)
    {
        var colours = stackalloc double[stops.Length * 4];
        var at = stackalloc double[stops.Length];
        for (int i = 0; i < stops.Length; i++)
        {
            at[i] = stops[i].At;
            (colours[i * 4], colours[i * 4 + 1], colours[i * 4 + 2], colours[i * 4 + 3]) = (stops[i].R, stops[i].G, stops[i].B, stops[i].A);
        }
        return CGGradientCreateWithColorComponents(Rgb, colours, at, (nuint)stops.Length);
    }

    // Absolute M, L, C and Z: all the art needs.
    void Trace(string data)
    {
        var tokens = data.Split(' ');
        for (int i = 0; i < tokens.Length; i++)
        {
            char op = tokens[i][0];
            if (op == 'Z') CGContextClosePath(_c);
            else if (op == 'M') { var p = Point(tokens[i][1..]); CGContextMoveToPoint(_c, p.X, p.Y); }
            else if (op == 'L') { var p = Point(tokens[i][1..]); CGContextAddLineToPoint(_c, p.X, p.Y); }
            else
            {
                var (a, b, c) = (Point(tokens[i][1..]), Point(tokens[++i]), Point(tokens[++i]));
                CGContextAddCurveToPoint(_c, a.X, a.Y, b.X, b.Y, c.X, c.Y);
            }
        }
    }

    static (float X, float Y) Point(string s)
    {
        int comma = s.IndexOf(',');
        return (float.Parse(s.AsSpan(0, comma), CultureInfo.InvariantCulture), float.Parse(s.AsSpan(comma + 1), CultureInfo.InvariantCulture));
    }

    /// <summary>Copies pixel art into a cell without smoothing, so it keeps its pixels.</summary>
    public static void Enlarge(uint[] into, int stride, uint[] art, int width, int height, Cell cell)
    {
        int w = cell.Right - cell.Left, h = cell.Bottom - cell.Top;
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                into[(cell.Top + y) * stride + cell.Left + x] = art[y * height / h * width + x * width / w];
    }

    public void Dispose()
    {
        CGContextRelease(_c);
        _pin.Free();
    }
}
