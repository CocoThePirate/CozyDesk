using System.Numerics;
using System.Runtime.InteropServices;
using CozyDesk.Core;
using SharpGen.Runtime;
using Vortice;
using Vortice.Direct2D1;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DirectComposition;
using Vortice.DXGI;
using Vortice.Mathematics;
using static CozyDesk.Engine.Native;
using PixelFormat = Vortice.DCommon.PixelFormat;
using RectI = CozyDesk.Core.RectI;
using Sprite = CozyDesk.Core.Sprite;

namespace CozyDesk.Engine;

/// <summary>GPU objects and scratch arrays shared by every monitor's overlay.</summary>
sealed class Graphics : IDisposable
{
    readonly ID3D11Device _d3d;
    readonly ID2D1Factory1 _factory;
    readonly ID2D1Device _d2d;

    public IDXGIDevice DxgiDevice { get; }
    public IDXGIFactory2 DxgiFactory { get; }
    public IDCompositionDevice Composition { get; }
    public ID2D1DeviceContext3 Context { get; }
    public ID2D1SpriteBatch Batch { get; }
    public ID2D1SolidColorBrush WireBrush { get; }
    /// <summary>Every animation frame of the tractor (top row) and the raker, with the balloons below them.</summary>
    public ID2D1Bitmap1 Sweepers => _sweepers ??= CreateSweepers();
    ID2D1Bitmap1? _sweepers;
    FrostArt? _frostArt;
    Task<FrostArt>? _frostDrawing;
    ID2D1Bitmap1? _frost;
    uint[] _frostPixels = [];
    int _frostStage;
    public SpriteAtlas Atlas { get; private set; } = null!;

    // Grown when a monitor is added, never while animating.
    public RawRectF[] Targets = [];
    public RawRect[] Sources = [];
    public Color4[] Colours = [];
    public Matrix3x2[] Transforms = [];

    public Graphics()
    {
        DxgiFactory = DXGI.CreateDXGIFactory1<IDXGIFactory2>();
        // On laptops with two GPUs, stay on the integrated one so the discrete GPU can sleep.
        IDXGIAdapter? adapter = null;
        using (var factory6 = DxgiFactory.QueryInterfaceOrNull<IDXGIFactory6>())
            factory6?.EnumAdapterByGpuPreference(0, GpuPreference.MinimumPower, out adapter);
        ID3D11Device? device;
        var result = D3D11.D3D11CreateDevice(adapter, adapter is null ? DriverType.Hardware : DriverType.Unknown,
            DeviceCreationFlags.BgraSupport, null!, out device);
        if (result.Failure) // no usable GPU: the software rasterizer still works
            D3D11.D3D11CreateDevice(null, DriverType.Warp, DeviceCreationFlags.BgraSupport, null!, out device).CheckError();
        adapter?.Dispose();

        _d3d = device!;
        DxgiDevice = _d3d.QueryInterface<IDXGIDevice>();
        _factory = D2D1.D2D1CreateFactory<ID2D1Factory1>(FactoryType.SingleThreaded, DebugLevel.None);
        _d2d = _factory.CreateDevice(DxgiDevice);
        using var dc = _d2d.CreateDeviceContext(DeviceContextOptions.None);
        Context = dc.QueryInterface<ID2D1DeviceContext3>();
        Batch = Context.CreateSpriteBatch();
        WireBrush = Context.CreateSolidColorBrush(new Color4(0.16f, 0.22f, 0.17f, 1), null);
        DComp.DCompositionCreateDevice(DxgiDevice, out IDCompositionDevice? composition).CheckError();
        Composition = composition!;
    }

    unsafe ID2D1Bitmap1 CreateSweepers()
    {
        const int w = SweeperArt.Width, h = SweeperArt.Height, stride = w * SweeperArt.Frames;
        var sheet = new uint[stride * h * 3];
        var frame = new uint[w * h];
        for (int who = 0; who < 2; who++)
            for (int f = 0; f < SweeperArt.Frames; f++)
            {
                SweeperArt.Compose(frame, (Sweeper)who, f);
                for (int y = 0; y < h; y++) frame.AsSpan(y * w, w).CopyTo(sheet.AsSpan((who * h + y) * stride + f * w));
            }
        SweeperArt.ComposeBalloons(frame);
        for (int y = 0; y < h; y++) frame.AsSpan(y * w, w).CopyTo(sheet.AsSpan((2 * h + y) * stride));
        fixed (uint* p = sheet)
            return Context.CreateBitmap(new SizeI(stride, h * 3), (nint)p, stride * 4,
                new BitmapProperties1(new PixelFormat(Format.B8G8R8A8_UNorm, Vortice.DCommon.AlphaMode.Premultiplied), 96, 96, BitmapOptions.None));
    }

    /// <summary>Ice for the top-left corner. Null for a moment while it is first drawn, in the background
    /// so the snow does not stutter. Afterwards it is only updated when it has visibly grown.</summary>
    public unsafe ID2D1Bitmap1? Frost(float growth, float scale)
    {
        const int stages = 160;
        if (_frostArt is null || _frostArt.Width < (int)(FrostArt.BaseWidth * scale))
        {
            _frostDrawing ??= Task.Run(() => new FrostArt(scale));
            if (!_frostDrawing.IsCompleted) return null;
            _frost?.Dispose();
            _frostArt = _frostDrawing.Result;
            _frostDrawing = null;
            _frostPixels = new uint[_frostArt.Width * _frostArt.Height];
            _frost = Context.CreateBitmap(new SizeI(_frostArt.Width, _frostArt.Height), 0, 0,
                new BitmapProperties1(new PixelFormat(Format.B8G8R8A8_UNorm, Vortice.DCommon.AlphaMode.Premultiplied), 96, 96, BitmapOptions.None));
            _frostStage = -1;
        }
        int stage = (int)(growth * stages);
        if (stage != _frostStage)
        {
            _frostStage = stage;
            _frostArt.Compose(_frostPixels, growth);
            fixed (uint* p = _frostPixels) _frost!.CopyFromMemory((nint)p, (uint)_frostArt.Width * 4);
        }
        return _frost!;
    }

    /// <summary>Melted: hand the memory back.</summary>
    public void DropFrost()
    {
        _frost?.Dispose();
        (_frost, _frostArt, _frostDrawing, _frostPixels) = (null, null, null, []);
    }

    readonly Dictionary<(Animal, int, int), ID2D1Bitmap1> _animals = [];

    /// <summary>The four frames of one animal, side by side. Drawn the first time it is needed and kept while any are about.</summary>
    public unsafe ID2D1Bitmap1 Animal(Animal kind, int tint, int width, int height)
    {
        if (_animals.TryGetValue((kind, tint, width), out var strip)) return strip;
        var sheet = new uint[width * VisitorArt.Frames * height];
        var frame = new uint[width * height];
        for (int f = 0; f < VisitorArt.Frames; f++)
        {
            if (width == VisitorSprites.Width) VisitorSprites.Compose(frame, kind, tint, f);
            else VisitorArt.Compose(frame, width, height, width / (float)VisitorArt.Width, kind, tint, f);
            for (int y = 0; y < height; y++) frame.AsSpan(y * width, width).CopyTo(sheet.AsSpan(y * width * VisitorArt.Frames + f * width));
        }
        fixed (uint* p = sheet)
            strip = Context.CreateBitmap(new SizeI(width * VisitorArt.Frames, height), (nint)p, (uint)(width * VisitorArt.Frames * 4),
                new BitmapProperties1(new PixelFormat(Format.B8G8R8A8_UNorm, Vortice.DCommon.AlphaMode.Premultiplied), 96, 96, BitmapOptions.None));
        return _animals[(kind, tint, width)] = strip;
    }

    public void DropAnimals()
    {
        foreach (var strip in _animals.Values) strip.Dispose();
        _animals.Clear();
        foreach (var strip in _packs.Values) strip.Dispose();
        _packs.Clear();
        foreach (var ball in _balls.Values) ball.Dispose();
        _balls.Clear();
    }

    readonly Dictionary<Pack, ID2D1Bitmap1> _packs = [];

    /// <summary>Every frame of a visitor pack, side by side.</summary>
    public unsafe ID2D1Bitmap1 Strip(Pack pack)
    {
        if (_packs.TryGetValue(pack, out var strip)) return strip;
        int count = pack.Frames.Length, across = pack.Width * count;
        var sheet = new uint[across * pack.Height];
        for (int f = 0; f < count; f++)
            for (int y = 0; y < pack.Height; y++) pack.Frames[f].AsSpan(y * pack.Width, pack.Width).CopyTo(sheet.AsSpan(y * across + f * pack.Width));
        fixed (uint* p = sheet)
            strip = Context.CreateBitmap(new SizeI(across, pack.Height), (nint)p, (uint)across * 4,
                new BitmapProperties1(new PixelFormat(Format.B8G8R8A8_UNorm, Vortice.DCommon.AlphaMode.Premultiplied), 96, 96, BitmapOptions.None));
        return _packs[pack] = strip;
    }

    readonly Dictionary<(BallKind, int), ID2D1Bitmap1> _balls = [];

    public unsafe ID2D1Bitmap1 Ball(BallKind kind, int turn)
    {
        if (_balls.TryGetValue((kind, turn), out var picture)) return picture;
        var px = new uint[Core.Ball.Size * Core.Ball.Size];
        Core.Ball.Compose(px, kind, turn);
        fixed (uint* p = px)
            picture = Context.CreateBitmap(new SizeI(Core.Ball.Size, Core.Ball.Size), (nint)p, Core.Ball.Size * 4,
                new BitmapProperties1(new PixelFormat(Format.B8G8R8A8_UNorm, Vortice.DCommon.AlphaMode.Premultiplied), 96, 96, BitmapOptions.None));
        return _balls[(kind, turn)] = picture;
    }

    public void EnsureAtlas(float scale, Pack? pack)
    {
        scale = MathF.Round(Math.Clamp(scale, 0.5f, 6) * 4) / 4;
        if (Atlas?.Scale == scale && Atlas.Pack == pack) return;
        Atlas?.Dispose();
        Atlas = new(_factory, Context, scale, pack);
    }

    public ID2D1PathGeometry1 NewGeometry() => _factory.CreatePathGeometry();

    readonly Dictionary<string, (ID2D1Bitmap1 Bitmap, int Width, int Height, int Version)> _pictures = [];

    /// <summary>The GPU copy of a picture, made again only when its version or size changes.</summary>
    public unsafe ID2D1Bitmap1 Picture(Picture p)
    {
        if (_pictures.TryGetValue(p.Key, out var known) && known.Width == p.Width && known.Height == p.Height)
        {
            if (known.Version != p.Version)
            {
                fixed (uint* px = p.Pixels) known.Bitmap.CopyFromMemory((nint)px, (uint)p.Width * 4);
                _pictures[p.Key] = known with { Version = p.Version };
            }
            return known.Bitmap;
        }
        known.Bitmap?.Dispose();
        ID2D1Bitmap1 bitmap;
        fixed (uint* px = p.Pixels)
            bitmap = Context.CreateBitmap(new SizeI(p.Width, p.Height), (nint)px, (uint)p.Width * 4,
                new BitmapProperties1(new PixelFormat(Format.B8G8R8A8_UNorm, Vortice.DCommon.AlphaMode.Premultiplied), 96, 96, BitmapOptions.None));
        _pictures[p.Key] = (bitmap, p.Width, p.Height, p.Version);
        return bitmap;
    }

    /// <summary>Lets go of pictures that are no longer shown.</summary>
    public void DropPictures(Func<string, bool> stale)
    {
        foreach (var key in _pictures.Keys.Where(stale).ToArray())
        {
            _pictures[key].Bitmap.Dispose();
            _pictures.Remove(key);
        }
    }

    public void EnsureCapacity(int sprites)
    {
        if (Targets.Length >= sprites) return;
        Targets = new RawRectF[sprites];
        Sources = new RawRect[sprites];
        Colours = new Color4[sprites];
        Transforms = new Matrix3x2[sprites];
    }

    public void Dispose()
    {
        Atlas?.Dispose();
        _sweepers?.Dispose();
        _frost?.Dispose();
        DropAnimals();
        DropPictures(_ => true);
        WireBrush.Dispose();
        Batch.Dispose();
        Context.Dispose();
        _d2d.Dispose();
        _factory.Dispose();
        Composition.Dispose();
        DxgiDevice.Dispose();
        DxgiFactory.Dispose();
        _d3d.Dispose();
    }
}

/// <summary>One click-through window and swap chain covering one monitor.</summary>
sealed unsafe class Overlay : IDisposable
{
    const string ClassNameText = "CozyDesk.Overlay";
    const float BulbSpacing = 58;

    static readonly Vector3[] Tints =
    [
        new(1, 0.86f, 0.91f), new(1, 0.95f, 0.97f), new(0.99f, 0.76f, 0.85f),                            // sakura
        new(0.97f, 0.65f, 0.16f), new(0.78f, 0.33f, 0.13f), new(0.95f, 0.79f, 0.28f), new(0.74f, 0.21f, 0.15f), // autumn
    ];
    static readonly Vector3[] BulbColours =
        [new(1, 0.78f, 0.35f), new(1, 0.42f, 0.36f), new(0.45f, 0.85f, 0.5f), new(0.45f, 0.7f, 1), new(1, 0.55f, 0.8f)];

    readonly Graphics _g;
    readonly nint _hwnd;
    readonly IDXGISwapChain1 _swapChain;
    readonly ID2D1Bitmap1 _target;
    readonly IDCompositionTarget _compositionTarget;
    readonly IDCompositionVisual _visual;
    readonly ID2D1PathGeometry1 _wire;
    readonly int _bulbs, _pileSprites;
    readonly float _bulbStep;
    int _count;
    float _time;

    public RectI Bounds { get; }
    public float Scale { get; }
    public ParticleField Field { get; }
    public bool Visible { get; private set; }

    /// <summary>Pixel art to draw on top: snowmen, a snowball fight, the glow at the screen's edges. Filled afresh each frame.</summary>
    public readonly List<Picture> Pictures = [];

    public Overlay(Graphics g, RectI bounds, float scale, ParticleField field)
    {
        (_g, Bounds, Scale, Field) = (g, bounds, scale, field);
        _hwnd = CreateWindowExW(WS_EX_TRANSPARENT | WS_EX_LAYERED | WS_EX_TOOLWINDOW | WS_EX_TOPMOST | WS_EX_NOACTIVATE | WS_EX_NOREDIRECTIONBITMAP,
            ClassNameText, "CozyDesk overlay", WS_POPUP, bounds.Left, bounds.Top, bounds.Width, bounds.Height, 0, 0, GetModuleHandleW(0), 0);
        if (_hwnd == 0) throw new InvalidOperationException("Could not create the overlay window, error " + Marshal.GetLastPInvokeError());
        SetLayeredWindowAttributes(_hwnd, 0, 255, 2);

        _swapChain = g.DxgiFactory.CreateSwapChainForComposition(g.DxgiDevice, new SwapChainDescription1(
            (uint)bounds.Width, (uint)bounds.Height, Format.B8G8R8A8_UNorm, false, Usage.RenderTargetOutput, 2,
            Scaling.Stretch, SwapEffect.FlipSequential, AlphaMode.Premultiplied, SwapChainFlags.None), null);
        using (var surface = _swapChain.GetBuffer<IDXGISurface>(0))
            _target = g.Context.CreateBitmapFromDxgiSurface(surface, new BitmapProperties1(
                new PixelFormat(Format.B8G8R8A8_UNorm, Vortice.DCommon.AlphaMode.Premultiplied), 96, 96, BitmapOptions.Target | BitmapOptions.CannotDraw));

        g.Composition.CreateTargetForHwnd(_hwnd, true, out _compositionTarget).CheckError();
        _visual = g.Composition.CreateVisual();
        _visual.SetContent(_swapChain).CheckError();
        _compositionTarget.SetRoot(_visual).CheckError();
        g.Composition.Commit().CheckError();

        _bulbs = Math.Max(2, (int)(bounds.Width / (BulbSpacing * scale)));
        _bulbStep = bounds.Width / (float)_bulbs;
        _pileSprites = (int)(bounds.Width / ParticleField.PileColumnWidth) + 2;
        _wire = g.NewGeometry();
        using (var sink = _wire.Open())
        {
            sink.BeginFigure(new(0, 0), FigureBegin.Hollow);
            for (int i = 0; i < _bulbs; i++)
            {
                float x = i * _bulbStep, sag = Sag(i);
                sink.AddBezier(new BezierSegment(new(x + _bulbStep * 0.25f, sag), new(x + _bulbStep * 0.75f, sag), new(x + _bulbStep, 0)));
            }
            sink.EndFigure(FigureEnd.Open);
            sink.Close();
        }
        g.EnsureCapacity(ParticleField.Capacity + _pileSprites * 3 + _bulbs * 2);
    }

    public static void RegisterWindowClass() => RegisterClass(ClassNameText, &WndProc);

    [UnmanagedCallersOnly]
    static nint WndProc(nint h, uint m, nint w, nint l) => m == WM_NCHITTEST ? -1 /* HTTRANSPARENT */ : DefWindowProcW(h, m, w, l);

    bool _secret;
    /// <summary>Leaves this window out of screenshots, recordings and shared screens, while it stays visible here.</summary>
    public bool Secret
    {
        set
        {
            if (_secret == value) return;
            _secret = value;
            SetWindowDisplayAffinity(_hwnd, value ? WDA_EXCLUDEFROMCAPTURE : 0);
        }
    }

    float Sag(int i) => (13 + 7 * (i * 37 % 5) / 4f) * Scale;

    public void Show(bool visible)
    {
        if (visible == Visible) return;
        Visible = visible;
        ShowWindow(_hwnd, visible ? SW_SHOWNOACTIVATE : SW_HIDE);
        if (visible) SetWindowPos(_hwnd, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
    }

    /// <summary>Draws the current state. Returns false if the GPU device was lost and must be rebuilt.</summary>
    public bool Render(Scene scene, float intensity, float dt, Visitors? visitors, double visitorSize, double friendSize, bool detailed, float presence, Ball? ball)
    {
        _time += dt;
        _count = 0;
        float opacity = (float)scene.Opacity / 100, fade = Math.Min(1, intensity * 2.5f) * presence;
        if (Field.HasPile) AddPile(Field.Pile, 0, Field.Pile.Length - 1, Field.Ground, opacity * fade);
        if (Field.HasLedgeSnow)
            for (int i = 0; i < Field.Ledges.Length; i++)
            {
                var ledge = Field.Ledges[i];
                int first = (int)(ledge.Left / ParticleField.PileColumnWidth), last = (int)(ledge.Right / ParticleField.PileColumnWidth);
                if (_count + last - first < _pileSprites * 3) AddPile(Field.LedgePile(i), first, last, ledge.Y, opacity * fade);
            }
        foreach (ref readonly var p in Field.Particles) AddParticle(in p, opacity * fade);
        int beforeLights = _count;
        if (scene.FairyLights) AddLights(opacity * fade);

        var dc = _g.Context;
        dc.Target = _target;
        dc.BeginDraw();
        dc.Transform = Matrix3x2.Identity;
        dc.Clear(new Color4(0, 0, 0, 0));
        if (Field.Frost > 0 && _g.Frost(Field.Frost, Scale) is { } ice)
        {
            // Monitors share one picture, made for the sharpest of them.
            var corner = new RawRectF(0, 0, FrostArt.BaseWidth * Scale, FrostArt.BaseHeight * Scale);
            dc.DrawBitmap(ice, corner, opacity * fade, Vortice.Direct2D1.InterpolationMode.Linear, null, null);
            dc.Transform = new Matrix3x2(-1, 0, 0, 1, Bounds.Width, 0); // mirrored into the other corner
            dc.DrawBitmap(ice, corner, opacity * fade, Vortice.Direct2D1.InterpolationMode.Linear, null, null);
            dc.Transform = Matrix3x2.Identity;
        }
        if (_count > beforeLights)
        {
            dc.AntialiasMode = AntialiasMode.PerPrimitive;
            _g.WireBrush.Opacity = 0.75f * opacity * fade;
            dc.DrawGeometry(_wire, _g.WireBrush, 1.6f * Scale, null);
        }
        if (_count > 0)
        {
            dc.AntialiasMode = AntialiasMode.Aliased; // required by sprite batches; edges are soft in the atlas
            _g.Batch.Clear();
            _g.Batch.AddSprites((uint)_count, _g.Targets, _g.Sources, _g.Colours, _g.Transforms,
                (uint)sizeof(RawRectF), (uint)sizeof(RawRect), (uint)sizeof(Color4), (uint)sizeof(Matrix3x2));
            dc.DrawSpriteBatch(_g.Batch, 0, (uint)_count, _g.Atlas.Bitmap, Vortice.Direct2D1.BitmapInterpolationMode.Linear, SpriteOptions.ClampToSourceRectangle);
        }
        if (Field.Sweeping)
        {
            // Whole-number pixels keep the art crisp.
            float cell = Field.SweepCell, w = SweeperArt.Width, h = SweeperArt.Height;
            float left = MathF.Round(Field.SweepX - SweeperArt.Blade * cell), top = MathF.Round(Field.SweepY - (h - 0.5f) * cell);
            float sx = Field.SweepFrame * w, sy = (int)Field.Sweeper * h;
            dc.DrawBitmap(_g.Sweepers, new RawRectF(left, top, left + w * cell, top + h * cell), fade, Vortice.Direct2D1.InterpolationMode.NearestNeighbor,
                new RawRectF(sx, sy, sx + w, sy + h), null);
            if (Field.SweepFlying)
            {
                // Tied to the cab roof, or to the raker's hat.
                bool cab = Field.Sweeper == Sweeper.Tractor;
                float bx = left - (cab ? 10 : 5) * cell, by = top - (cab ? 29 : 32) * cell;
                dc.DrawBitmap(_g.Sweepers, new RawRectF(bx, by, bx + w * cell, by + h * cell), fade, Vortice.Direct2D1.InterpolationMode.NearestNeighbor,
                    new RawRectF(0, 2 * h, w, 3 * h), null);
            }
        }
        if (ball is { State: not BallState.None })
        {
            float dot = Math.Max(1, MathF.Round(3 * Scale)), half = Ball.Size * dot / 2;
            dc.DrawBitmap(_g.Ball(ball.Kind, ball.Turn), new RawRectF(MathF.Round(ball.X - half), MathF.Round(ball.Y - half), MathF.Round(ball.X - half) + 2 * half, MathF.Round(ball.Y - half) + 2 * half),
                fade, Vortice.Direct2D1.InterpolationMode.NearestNeighbor, null, null);
        }
        if (visitors is { Count: > 0 })
        {
            foreach (ref readonly var v in visitors.All)
            {
                float seen = Math.Min(1, fade) * (v.Flies ? Field.HushAt(v.X, v.Y) : 1);
                if (seen < 0.01f) continue;
                // As for the companion: detailed art keeps the size of each pixel and adds more of them.
                float size = (float)(v.IsFriend ? friendSize : visitorSize);
                if (v.Pack is { } pack)
                {
                    float dot = Math.Max(1, MathF.Round(3 * Scale * size)), wide = pack.Width * dot / 2, high = pack.Height * dot, up = pack.Flies ? -high / 2 : -high;
                    dc.Transform = Matrix3x2.CreateScale(v.FacesLeft == pack.FacesRight ? -1 : 1, 1) * Matrix3x2.CreateTranslation(MathF.Round(v.X), MathF.Round(v.Y));
                    dc.DrawBitmap(_g.Strip(pack), new RawRectF(-wide, up, wide, up + high), seen, Vortice.Direct2D1.InterpolationMode.NearestNeighbor,
                        new RawRectF(v.Frame * pack.Width, 0, (v.Frame + 1) * pack.Width, pack.Height), null);
                    continue;
                }
                bool fine = detailed && size >= CompanionArt.DetailedFrom;
                float cell = Math.Max(1, MathF.Round(3 * Scale * (fine ? 1 : size)));
                int columns = fine ? (int)MathF.Round(VisitorSprites.Width * size) : VisitorSprites.Width;
                int rows = fine ? columns * VisitorArt.Height / VisitorArt.Width : VisitorSprites.Height;
                var strip = _g.Animal(v.Kind, v.Tint, columns, rows);
                float half = columns * cell / 2, tall = rows * cell, top = VisitorArt.Flies(v.Kind) ? -tall / 2 : -tall;
                dc.Transform = Matrix3x2.CreateScale(v.FacesLeft ? -1 : 1, 1) * Matrix3x2.CreateTranslation(MathF.Round(v.X), MathF.Round(v.Y));
                dc.DrawBitmap(strip, new RawRectF(-half, top, half, top + tall), seen, Vortice.Direct2D1.InterpolationMode.NearestNeighbor,
                    new RawRectF(v.Frame * columns, 0, (v.Frame + 1) * columns, rows), null);
            }
            dc.Transform = Matrix3x2.Identity;
        }
        foreach (var p in Pictures)
        {
            var bitmap = _g.Picture(p);
            dc.DrawBitmap(bitmap, new RawRectF(p.Left, p.Top, p.Left + p.Width * p.Cell, p.Top + p.Height * p.Cell), p.Alpha * fade,
                p.Smooth ? Vortice.Direct2D1.InterpolationMode.Linear : Vortice.Direct2D1.InterpolationMode.NearestNeighbor, null, null);
        }
        var drawn = dc.EndDraw();
        dc.Target = null;
        return drawn.Success && _swapChain.Present(0, PresentFlags.None).Success;
    }

    void Add(int cell, float w, float h, in Vector3 tint, float alpha, in Matrix3x2 transform)
    {
        int i = _count++;
        _g.Targets[i] = new(-w / 2, -h / 2, w / 2, h / 2);
        _g.Sources[i] = _g.Atlas[cell];
        _g.Colours[i] = new(tint.X, tint.Y, tint.Z, alpha); // straight alpha; Direct2D premultiplies it
        _g.Transforms[i] = transform;
    }

    void AddParticle(in Particle p, float opacity)
    {
        float alpha = p.Alpha * opacity * (0.6f + 0.4f * p.Depth) * (p.Motion is Motion.Settled or Motion.Raked ? 1 : Field.HushAt(p.X, p.Y)), w = p.Size, h = p.Size;
        if (alpha < 0.004f) return;
        Matrix3x2 m;
        var tint = Vector3.One;
        if (p.Sprite == Sprite.Custom)
        {
            if (_g.Atlas.Pack is not { } pack) return;
            // Named frames play as an animation; a plain sheet is a set of different pictures.
            int frame = pack.Animations["idle"].Frames.Length > 1 ? pack.Animations["idle"].At(p.Age + p.Phase) : p.Tint % pack.Frames.Length;
            Add(SpriteAtlas.FirstCustom + frame, w, w * pack.Height / pack.Width, tint, alpha, Rotated(p.Rotation, 1, 1, p.X, p.Y));
            return;
        }
        switch (p.Sprite)
        {
            case Sprite.SnowSoft:
                m = Matrix3x2.CreateTranslation(p.X, p.Y);
                break;
            case Sprite.Rain:
                w = Math.Max(2.4f * Scale, p.Size * 0.1f);
                m = Rotated(p.Rotation, 1, 1, p.X, p.Y - h / 2);
                break;
            case Sprite.Splash:
                float grow = 0.35f + 0.65f * p.Age / p.Life;
                w *= grow;
                h = w * 0.5f;
                m = Matrix3x2.CreateTranslation(p.X, p.Y - h / 2);
                break;
            case Sprite.Firefly:
                float pulse = 0.5f + 0.5f * MathF.Sin(p.Phase);
                alpha *= 0.12f + 0.88f * pulse;
                m = Matrix3x2.CreateTranslation(p.X, p.Y);
                break;
            case Sprite.Petal or Sprite.PetalSplit or Sprite.Maple or Sprite.Oak:
                tint = Tints[p.Tint];
                // Narrowing as it turns reads as tumbling in 3D; once landed it lies flat instead.
                m = p.Motion == Motion.Settled
                    ? Rotated(p.Rotation, 1, 1, 0, 0) * Matrix3x2.CreateScale(1, 0.5f) * Matrix3x2.CreateTranslation(p.X, p.Y)
                    : Rotated(p.Rotation, 0.35f + 0.65f * MathF.Abs(MathF.Cos(p.Phase)), 1, p.X, p.Y);
                break;
            default:
                m = Rotated(p.Rotation, 1, 1, p.X, p.Y);
                break;
        }
        Add((int)p.Sprite, w, h, tint, alpha, m);
    }

    static Matrix3x2 Rotated(float angle, float sx, float sy, float x, float y)
    {
        var (sin, cos) = MathF.SinCos(angle);
        return new(cos * sx, sin * sx, -sin * sy, cos * sy, x, y);
    }

    void AddPile(ReadOnlySpan<float> pile, int first, int last, float ground, float opacity)
    {
        for (int i = first; i <= last; i++)
        {
            float h = pile[i];
            if (h < 0.3f) continue;
            Add(SpriteAtlas.Pile, ParticleField.PileColumnWidth, h, Vector3.One, opacity * Math.Min(1, h / 2),
                Matrix3x2.CreateTranslation((i + 0.5f) * ParticleField.PileColumnWidth, ground - h / 2));
        }
    }

    void AddLights(float opacity)
    {
        for (int i = 0; i < _bulbs; i++)
        {
            float x = (i + 0.5f) * _bulbStep, y = Sag(i) * 0.75f;
            float glow = 0.5f + 0.5f * MathF.Sin(_time * (0.7f + i * 13 % 7 * 0.13f) + i * 2.4f);
            var tint = BulbColours[i % BulbColours.Length];
            Add(SpriteAtlas.Glow, 46 * Scale, 46 * Scale, tint, opacity * (0.25f + 0.75f * glow), Matrix3x2.CreateTranslation(x, y + 8 * Scale));
            Add(SpriteAtlas.Bulb, 13 * Scale, 13 * Scale, tint * (0.6f + 0.4f * glow), opacity, Matrix3x2.CreateTranslation(x, y + 6 * Scale));
        }
    }

    public void Dispose()
    {
        ShowWindow(_hwnd, SW_HIDE);
        _wire.Dispose();
        _visual.Dispose();
        _compositionTarget.Dispose();
        _target.Dispose();
        _swapChain.Dispose();
        DestroyWindow(_hwnd);
    }
}
