using System.Globalization;
using System.Numerics;
using Vortice;
using Vortice.DCommon;
using Vortice.Direct2D1;
using Vortice.DXGI;
using Vortice.Mathematics;
using CozyDesk.Core;
using AlphaMode = Vortice.DCommon.AlphaMode;
using Sprite = CozyDesk.Core.Sprite;

namespace CozyDesk.Engine;

/// <summary>
/// Vector art rasterized once into a single texture at the size it will be shown, so thousands of
/// sprites draw in one call and stay crisp at any DPI. Shapes live in a -50..50 box.
/// </summary>
sealed class SpriteAtlas : IDisposable
{
    /// <summary>Extra cells after the particle sprites.</summary>
    public const int Glow = 10, Bulb = 11, Pile = 12, CellCount = 13;
    /// <summary>A particle pack's frames come last.</summary>
    public const int FirstCustom = (int)Sprite.Custom;

    const string PetalPath = "M0,46 C-40,20 -36,-26 -9,-44 L0,-31 L9,-44 C36,-26 40,20 0,46 Z";
    const string PetalFoldPath = "M0,46 C-34,24 -30,-20 -4,-42 C6,-22 10,14 0,46 Z";
    const string MaplePath = "M0,-48 L8,-31 L16,-35 L13,-11 L26,-25 L30,-16 L45,-19 L39,-6 L46,0 L24,17 L27,26 L3,22 L3,46 L-3,46 L-3,22 L-27,26 L-24,17 L-46,0 L-39,-6 L-45,-19 L-30,-16 L-26,-25 L-13,-11 L-16,-35 L-8,-31 Z";
    const string OakPath = "M0,-47 C15,-47 18,-34 10,-28 C27,-31 28,-13 14,-9 C33,-9 31,10 15,11 C28,16 22,30 3,29 L3,47 L-3,47 L-3,29 C-22,30 -28,16 -15,11 C-31,10 -33,-9 -14,-9 C-28,-13 -27,-31 -10,-28 C-18,-34 -15,-47 0,-47 Z";
    const string BulbPath = "M-9,-34 L9,-34 L9,-20 C26,-8 22,26 0,40 C-22,26 -26,-8 -9,-20 Z";

    readonly RawRect[] _cells = new RawRect[CellCount + PackLoader.MaxParticleFrames];

    public ID2D1Bitmap1 Bitmap { get; }
    public float Scale { get; }
    public Pack? Pack { get; }
    public RawRect this[int cell] => _cells[cell];

    /// <param name="scale">Physical pixels per design pixel: DPI scale times the particle size setting.</param>
    public SpriteAtlas(ID2D1Factory1 factory, ID2D1DeviceContext dc, float scale, Pack? pack)
    {
        (Scale, Pack) = (scale, pack);
        // Width and height of each cell at 100%: the largest size each sprite is drawn at.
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

        var format = new PixelFormat(Format.B8G8R8A8_UNorm, AlphaMode.Premultiplied);
        Bitmap = dc.CreateBitmap(new SizeI(x, height + 4), 0, 0, new BitmapProperties1(format, 96, 96, BitmapOptions.Target));
        dc.Target = Bitmap;
        dc.AntialiasMode = AntialiasMode.PerPrimitive;
        dc.BeginDraw();
        dc.Clear(new Color4(0, 0, 0, 0));
        var art = new Painter(factory, dc);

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
        art.Streak();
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
        Cell(Pile);
        art.Snowbank();

        dc.Transform = Matrix3x2.Identity;
        for (int i = 0; i < (pack?.Frames.Length ?? 0); i++) Picture(pack!.Frames[i], pack.Width, pack.Height, _cells[CellCount + i]);
        dc.EndDraw().CheckError();
        dc.Target = null;

        // Enlarged without smoothing, so pixel art keeps its pixels.
        unsafe void Picture(uint[] pixels, int width, int height, RawRect cell)
        {
            fixed (uint* p = pixels)
            {
                using var picture = dc.CreateBitmap(new SizeI(width, height), (nint)p, (uint)width * 4, new BitmapProperties1(format, 96, 96, BitmapOptions.None));
                dc.DrawBitmap(picture, new RawRectF(cell.Left, cell.Top, cell.Right, cell.Bottom), 1, Vortice.Direct2D1.InterpolationMode.NearestNeighbor, null, null);
                dc.Flush(out _, out _);
            }
        }

        void Cell(object id)
        {
            var r = _cells[id is Sprite s ? (int)s : (int)id];
            dc.Transform = Matrix3x2.CreateScale((r.Right - r.Left) / 100f, (r.Bottom - r.Top) / 100f)
                * Matrix3x2.CreateTranslation((r.Left + r.Right) / 2f, (r.Top + r.Bottom) / 2f);
        }

        void Arms(float width, float r, float g, float b, float a, bool ornate)
        {
            for (int i = 0; i < 6; i++)
            {
                float angle = i * MathF.PI / 3;
                var (sin, cos) = MathF.SinCos(angle);
                Arm(0, 0, 0, -40);
                if (ornate) { Arm(0, -22, -13, -34); Arm(0, -22, 13, -34); }
                else Arm(-7, -28, 7, -28);

                void Arm(float x1, float y1, float x2, float y2) =>
                    art.Line(x1 * cos - y1 * sin, x1 * sin + y1 * cos, x2 * cos - y2 * sin, x2 * sin + y2 * cos, width, r, g, b, a);
            }
        }
    }

    public void Dispose() => Bitmap.Dispose();

    /// <summary>One-off drawing helpers; every brush and geometry is released straight away.</summary>
    sealed class Painter(ID2D1Factory1 factory, ID2D1DeviceContext dc)
    {
        public void Line(float x1, float y1, float x2, float y2, float width, float r, float g, float b, float a)
        {
            using var brush = dc.CreateSolidColorBrush(new Color4(r, g, b, a), null);
            dc.DrawLine(new Vector2(x1, y1), new Vector2(x2, y2), brush, width, null);
        }

        public void Dot(float x, float y, float radius, float r, float g, float b, float a)
        {
            using var brush = dc.CreateSolidColorBrush(new Color4(r, g, b, a), null);
            dc.FillEllipse(new Ellipse(new Vector2(x, y), radius, radius), brush);
        }

        public void Ring(float x, float y, float rx, float ry, float width, float r, float g, float b, float a)
        {
            using var brush = dc.CreateSolidColorBrush(new Color4(r, g, b, a), null);
            dc.DrawEllipse(new Ellipse(new Vector2(x, y), rx, ry), brush, width, null);
        }

        public void Box(float x, float y, float w, float h, float r, float g, float b)
        {
            using var brush = dc.CreateSolidColorBrush(new Color4(r, g, b, 1), null);
            dc.FillRectangle(new RawRectF(x, y, x + w, y + h), brush);
        }

        public void Radial(float radius, params ReadOnlySpan<(float At, float R, float G, float B, float A)> stops)
        {
            using var collection = Stops(stops);
            using var brush = dc.CreateRadialGradientBrush(new RadialGradientBrushProperties(Vector2.Zero, Vector2.Zero, radius, radius), collection);
            dc.FillEllipse(new Ellipse(Vector2.Zero, radius, radius), brush);
        }

        public void Path(string data, (float R, float G, float B) top, (float R, float G, float B) bottom)
        {
            using var geometry = factory.CreatePathGeometry();
            using (var sink = geometry.Open()) Parse(data, sink);
            using var collection = Stops((0, top.R, top.G, top.B, 1), (1, bottom.R, bottom.G, bottom.B, 1));
            using var brush = Vertical(-50, 50, collection);
            dc.FillGeometry(geometry, brush, null);
        }

        public void Streak()
        {
            using var collection = Stops((0, 0.62f, 0.76f, 0.95f, 0), (0.6f, 0.62f, 0.76f, 0.95f, 0.55f), (1, 0.78f, 0.88f, 1, 0.95f));
            using var brush = Vertical(-50, 48, collection);
            dc.FillRectangle(new RawRectF(-17, -50, 17, 48), brush);
        }

        // A thin vertical slice; the soft top edge hides the steps between neighbouring columns.
        public void Snowbank()
        {
            using var collection = Stops((0, 1, 1, 1, 0), (0.07f, 0.80f, 0.88f, 0.98f, 0.75f), (0.16f, 1, 1, 1, 1), (1, 0.84f, 0.91f, 0.99f, 1));
            using var brush = Vertical(-50, 50, collection);
            dc.FillRectangle(new RawRectF(-50, -50, 50, 50), brush);
        }

        ID2D1LinearGradientBrush Vertical(float top, float bottom, ID2D1GradientStopCollection stops) =>
            dc.CreateLinearGradientBrush(new LinearGradientBrushProperties { StartPoint = new(0, top), EndPoint = new(0, bottom) }, stops);

        ID2D1GradientStopCollection Stops(params ReadOnlySpan<(float At, float R, float G, float B, float A)> stops)
        {
            var list = new GradientStop[stops.Length];
            for (int i = 0; i < list.Length; i++) list[i] = new(stops[i].At, new Color4(stops[i].R, stops[i].G, stops[i].B, stops[i].A));
            return dc.CreateGradientStopCollection(list);
        }

        // Absolute M, L, C and Z: all the art above needs.
        static void Parse(string data, ID2D1GeometrySink sink)
        {
            var tokens = data.Split(' ');
            for (int i = 0; i < tokens.Length; i++)
            {
                char op = tokens[i][0];
                if (op == 'Z') sink.EndFigure(FigureEnd.Closed);
                else if (op == 'M') sink.BeginFigure(Point(tokens[i][1..]), FigureBegin.Filled);
                else if (op == 'L') sink.AddLine(Point(tokens[i][1..]));
                else sink.AddBezier(new BezierSegment(Point(tokens[i][1..]), Point(tokens[++i]), Point(tokens[++i])));
            }
            sink.Close();
        }

        static Vector2 Point(string s)
        {
            int comma = s.IndexOf(',');
            return new(float.Parse(s.AsSpan(0, comma), CultureInfo.InvariantCulture), float.Parse(s.AsSpan(comma + 1), CultureInfo.InvariantCulture));
        }
    }
}
