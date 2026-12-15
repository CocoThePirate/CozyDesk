using System.Runtime.InteropServices;
using System.Numerics;
using CozyDesk.Core;
using static CozyDesk.Mac.Mac;
using Sprite = CozyDesk.Core.Sprite;

namespace CozyDesk.Mac;

/// <summary>Textures shared by every screen, made when first needed.</summary>
sealed class Graphics(Gpu gpu) : IDisposable
{
    public Gpu Gpu { get; } = gpu;
    public Atlas Atlas { get; private set; } = null!;
    Texture? _sweepers, _frost;
    FrostArt? _frostArt;
    Task<FrostArt>? _frostDrawing;
    uint[] _frostPixels = [];
    int _frostStage;

    public void EnsureAtlas(float scale, Pack? pack)
    {
        scale = MathF.Round(Math.Clamp(scale, 0.5f, 6) * 4) / 4;
        if (Atlas?.Scale == scale && Atlas.Pack == pack) return;
        Atlas?.Dispose();
        Atlas = new(Gpu, scale, pack);
    }

    /// <summary>Every animation frame of the tractor (top row) and the raker, with the balloons below them.</summary>
    public Texture Sweepers => _sweepers ??= MakeSweepers();

    Texture MakeSweepers()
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
        return Gpu.NewTexture(sheet, stride, h * 3);
    }

    /// <summary>Ice for the top-left corner, drawn in the background the first time. Null until it is ready.</summary>
    public Texture? Frost(float growth, float scale)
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
            _frost = Gpu.NewTexture([], _frostArt.Width, _frostArt.Height);
            _frostStage = -1;
        }
        int stage = (int)(growth * stages);
        if (stage != _frostStage)
        {
            _frostStage = stage;
            _frostArt.Compose(_frostPixels, growth);
            _frost!.Update(_frostPixels);
        }
        return _frost;
    }

    public void DropFrost()
    {
        _frost?.Dispose();
        (_frost, _frostArt, _frostDrawing, _frostPixels) = (null, null, null, []);
    }

    readonly Dictionary<(Animal, int, int), Texture> _animals = [];
    readonly Dictionary<Pack, Texture> _packs = [];
    readonly Dictionary<(BallKind, int), Texture> _balls = [];

    /// <summary>The four frames of one animal, side by side.</summary>
    public Texture Animal(Animal kind, int tint, int width, int height)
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
        return _animals[(kind, tint, width)] = Gpu.NewTexture(sheet, width * VisitorArt.Frames, height);
    }

    /// <summary>Every frame of a visitor pack, side by side.</summary>
    public Texture Strip(Pack pack)
    {
        if (_packs.TryGetValue(pack, out var strip)) return strip;
        int count = pack.Frames.Length, across = pack.Width * count;
        var sheet = new uint[across * pack.Height];
        for (int f = 0; f < count; f++)
            for (int y = 0; y < pack.Height; y++) pack.Frames[f].AsSpan(y * pack.Width, pack.Width).CopyTo(sheet.AsSpan(y * across + f * pack.Width));
        return _packs[pack] = Gpu.NewTexture(sheet, across, pack.Height);
    }

    public Texture Ball(BallKind kind, int turn)
    {
        if (_balls.TryGetValue((kind, turn), out var picture)) return picture;
        var px = new uint[Core.Ball.Size * Core.Ball.Size];
        Core.Ball.Compose(px, kind, turn);
        return _balls[(kind, turn)] = Gpu.NewTexture(px, Core.Ball.Size, Core.Ball.Size);
    }

    readonly Dictionary<string, (Texture Texture, int Version)> _pictures = [];

    /// <summary>The GPU copy of a picture, updated only when its version changes.</summary>
    public Texture Picture(in Picture p)
    {
        if (_pictures.TryGetValue(p.Key, out var known) && known.Texture.Width == p.Width && known.Texture.Height == p.Height)
        {
            if (known.Version != p.Version)
            {
                known.Texture.Update(p.Pixels);
                _pictures[p.Key] = known with { Version = p.Version };
            }
            return known.Texture;
        }
        known.Texture?.Dispose();
        var texture = Gpu.NewTexture(p.Pixels, p.Width, p.Height);
        _pictures[p.Key] = (texture, p.Version);
        return texture;
    }

    public void DropAnimals()
    {
        foreach (var t in _animals.Values) t.Dispose();
        foreach (var t in _packs.Values) t.Dispose();
        foreach (var t in _balls.Values) t.Dispose();
        _animals.Clear();
        _packs.Clear();
        _balls.Clear();
    }

    public void Dispose()
    {
        Atlas?.Dispose();
        _sweepers?.Dispose();
        _frost?.Dispose();
        DropAnimals();
        foreach (var (t, _) in _pictures.Values) t.Dispose();
        Gpu.Dispose();
    }
}

/// <summary>
/// One click-through window covering one screen, drawn with Metal. Works in the screen's own pixels, top-left first,
/// so the simulation sees the same numbers as on Windows at the same display scale.
/// </summary>
sealed unsafe class Overlay : IDisposable
{
    const float BulbSpacing = 58;

    static readonly Vector3[] Tints =
    [
        new(1, 0.86f, 0.91f), new(1, 0.95f, 0.97f), new(0.99f, 0.76f, 0.85f),                            // sakura
        new(0.97f, 0.65f, 0.16f), new(0.78f, 0.33f, 0.13f), new(0.95f, 0.79f, 0.28f), new(0.74f, 0.21f, 0.15f), // autumn
    ];
    static readonly Vector3[] BulbColours =
        [new(1, 0.78f, 0.35f), new(1, 0.42f, 0.36f), new(0.45f, 0.85f, 0.5f), new(0.45f, 0.7f, 1), new(1, 0.55f, 0.8f)];

    readonly Graphics _g;
    readonly nint _window, _layer;
    nint _buffer, _sent;
    int _capacity, _count;
    readonly List<(Texture, bool, int, int)> _runs = [];
    readonly int _bulbs;
    readonly float _bulbStep;
    Texture? _wire;
    float _time;

    public Rect Frame { get; }
    public float Scale { get; }
    public int Width { get; }
    public int Height { get; }
    public ParticleField Field { get; }
    public bool Visible { get; private set; }
    public nint Window => _window;
    /// <summary>The Dock, in pixels: snow on the ground is kept off it, and what rests on top of it thins out at its rounded ends.</summary>
    public (float Left, float Right, float Top) Hidden { get; set; }
    /// <summary>Pixel art to draw on top: snowmen, a snowball fight, the glow at the screen's edges. Filled afresh each frame.</summary>
    public readonly List<Picture> Pictures = [];

    public Overlay(Graphics g, Rect frame, float scale, ParticleField field)
    {
        (_g, Frame, Scale, Field) = (g, frame, scale, field);
        (Width, Height) = ((int)Math.Round(frame.W * scale), (int)Math.Round(frame.H * scale));
        _window = Panes.Clear(frame, clickThrough: true);
        _layer = Keep(New("CAMetalLayer"));
        Send(_layer, Sel("setDevice:"), g.Gpu.Device);
        Send(_layer, Sel("setPixelFormat:"), 80);
        Send(_layer, Sel("setFramebufferOnly:"), 1);
        Send(_layer, Sel("setOpaque:"), 0);
        Send(_layer, Sel("setContentsScale:"), (double)scale);
        Send(_layer, Sel("setDrawableSize:"), new Dot(Width, Height));
        nint view = Send(_window, Sel("contentView"));
        Send(view, Sel("setLayer:"), _layer);
        Send(view, Sel("setWantsLayer:"), 1);

        _bulbs = Math.Max(2, (int)(Width / (BulbSpacing * scale)));
        _bulbStep = Width / (float)_bulbs;
        Reserve(ParticleField.Capacity + ((int)(Width / ParticleField.PileColumnWidth) + 2) * 3 + _bulbs * 2 + 64);
    }

    void Reserve(int quads)
    {
        if (quads <= _capacity) return;
        Gpu.Finish(ref _sent);
        Drop(_buffer);
        _capacity = quads;
        _buffer = _g.Gpu.NewBuffer(quads * sizeof(Quad));
    }

    float Sag(int i) => (13 + 7 * (i * 37 % 5) / 4f) * Scale;

    /// <summary>The string the fairy lights hang from, drawn once into a picture of its own.</summary>
    Texture Wire()
    {
        if (_wire is not null) return _wire;
        int high = (int)MathF.Ceiling(24 * Scale);
        var pixels = new uint[Width * high];
        using (var art = new Canvas(pixels, Width, high))
        {
            var points = new (float, float)[1 + _bulbs * 3];
            points[0] = (0, 0);
            for (int i = 0; i < _bulbs; i++)
            {
                float x = i * _bulbStep, sag = Sag(i);
                points[1 + i * 3] = (x + _bulbStep * 0.25f, sag);
                points[2 + i * 3] = (x + _bulbStep * 0.75f, sag);
                points[3 + i * 3] = (x + _bulbStep, 0);
            }
            art.Curve(points, 1.6f * Scale, 0.16f, 0.22f, 0.17f, 1);
        }
        return _wire = _g.Gpu.NewTexture(pixels, Width, high);
    }

    bool _secret;
    /// <summary>Asks macOS to leave this window out of screenshots and recordings. Not every recorder listens.</summary>
    public bool Secret
    {
        set
        {
            if (_secret == value) return;
            _secret = value;
            Send(_window, Sel("setSharingType:"), value ? 0 : 1);
        }
    }

    bool? _overFullscreen;
    /// <summary>Whether it also shows over apps in full screen, which live on a desktop of their own.</summary>
    public bool OverFullscreen
    {
        set
        {
            if (_overFullscreen == value) return;
            _overFullscreen = value;
            Panes.Join(_window, value);
        }
    }

    public void Show(bool visible)
    {
        if (visible == Visible) return;
        Visible = visible;
        Send(_window, visible ? Sel("orderFrontRegardless") : Sel("orderOut:"), 0);
    }

    /// <summary>On screen and not hidden behind an app in full screen or by the screen saver.</summary>
    public bool Seen => Visible && (Send(_window, Sel("occlusionState")) & 2) != 0;

    Quad* _quads;

    /// <summary>Draws the current state. Returns false if Metal had nothing to draw on.</summary>
    public bool Render(Scene scene, float intensity, float dt, Visitors? visitors, double visitorSize, double friendSize, bool detailed, float presence, Ball? ball)
    {
        _time += dt;
        Gpu.Finish(ref _sent); // the last frame has to be done with the buffer before it is written again
        _quads = (Quad*)SendPointer(_buffer, Sel("contents"));
        _count = 0;
        _runs.Clear();
        float opacity = (float)scene.Opacity / 100, fade = Math.Min(1, intensity * 2.5f) * presence;

        if (Field.Frost > 0 && _g.Frost(Field.Frost, Scale) is { } ice)
        {
            // Screens share one picture, made for the sharpest of them.
            float w = FrostArt.BaseWidth * Scale, h = FrostArt.BaseHeight * Scale;
            Picture(ice, false, new(0, 0, w, h), new(0, 0, ice.Width, ice.Height), opacity * fade, Matrix3x2.Identity);
            Picture(ice, false, new(0, 0, w, h), new(0, 0, ice.Width, ice.Height), opacity * fade, new Matrix3x2(-1, 0, 0, 1, Width, 0));
        }
        if (scene.FairyLights)
        {
            var wire = Wire();
            Picture(wire, false, new(0, 0, wire.Width, wire.Height), new(0, 0, wire.Width, wire.Height), 0.75f * opacity * fade, Matrix3x2.Identity);
        }

        var atlas = _g.Atlas;
        int first = _count;
        if (Field.HasPile) AddPile(Field.Pile, 0, Field.Pile.Length - 1, Field.Ground, opacity * fade, Thin.Ground, default);
        if (Field.HasLedgeSnow)
            for (int i = 0; i < Field.Ledges.Length; i++)
            {
                var ledge = Field.Ledges[i];
                int from = (int)(ledge.Left / ParticleField.PileColumnWidth), to = (int)(ledge.Right / ParticleField.PileColumnWidth);
                if (_count + to - from < _capacity - ParticleField.Capacity - _bulbs * 2) AddPile(Field.LedgePile(i), from, to, ledge.Y, opacity * fade, ledge.Owner == 1 ? Thin.Ends : Thin.None, ledge);
            }
        foreach (ref readonly var p in Field.Particles) AddParticle(in p, opacity * fade);
        if (scene.FairyLights) AddLights(opacity * fade);
        _runs.Add((atlas.Texture, false, first, _count - first));

        if (Field.Sweeping)
        {
            // Whole pixels keep the art crisp.
            float cell = Field.SweepCell, w = SweeperArt.Width, h = SweeperArt.Height;
            float left = MathF.Round(Field.SweepX - SweeperArt.Blade * cell), top = MathF.Round(Field.SweepY - (h - 0.5f) * cell);
            float sx = Field.SweepFrame * w, sy = (int)Field.Sweeper * h;
            Picture(_g.Sweepers, true, new(left, top, left + w * cell, top + h * cell), new(sx, sy, sx + w, sy + h), fade, Matrix3x2.Identity);
            if (Field.SweepFlying)
            {
                // Tied to the cab roof, or to the raker's hat.
                bool cab = Field.Sweeper == Sweeper.Tractor;
                float bx = left - (cab ? 10 : 5) * cell, by = top - (cab ? 29 : 32) * cell;
                Picture(_g.Sweepers, true, new(bx, by, bx + w * cell, by + h * cell), new(0, 2 * h, w, 3 * h), fade, Matrix3x2.Identity);
            }
        }
        if (ball is { State: not BallState.None })
        {
            float dot = Math.Max(1, MathF.Round(3 * Scale)), half = Ball.Size * dot / 2, x = MathF.Round(ball.X - half), y = MathF.Round(ball.Y - half);
            Picture(_g.Ball(ball.Kind, ball.Turn), true, new(x, y, x + 2 * half, y + 2 * half), new(0, 0, Ball.Size, Ball.Size), fade, Matrix3x2.Identity);
        }
        if (visitors is { Count: > 0 })
            foreach (ref readonly var v in visitors.All)
            {
                float seen = Math.Min(1, fade) * (v.Flies ? Field.HushAt(v.X, v.Y) : 1);
                if (seen < 0.01f) continue;
                // As for the companions: detailed art keeps the size of each pixel and adds more of them.
                float size = (float)(v.IsFriend ? friendSize : visitorSize);
                if (v.Pack is { } pack)
                {
                    float dot = Math.Max(1, MathF.Round(3 * Scale * size)), wide = pack.Width * dot / 2, high = pack.Height * dot, up = pack.Flies ? -high / 2 : -high;
                    Picture(_g.Strip(pack), true, new(-wide, up, wide, up + high), new(v.Frame * pack.Width, 0, (v.Frame + 1) * pack.Width, pack.Height), seen,
                        Matrix3x2.CreateScale(v.FacesLeft == pack.FacesRight ? -1 : 1, 1) * Matrix3x2.CreateTranslation(MathF.Round(v.X), MathF.Round(v.Y)));
                    continue;
                }
                bool fine = detailed && size >= CompanionArt.DetailedFrom;
                float cell = Math.Max(1, MathF.Round(3 * Scale * (fine ? 1 : size)));
                int columns = fine ? (int)MathF.Round(VisitorSprites.Width * size) : VisitorSprites.Width;
                int rows = fine ? columns * VisitorArt.Height / VisitorArt.Width : VisitorSprites.Height;
                float half = columns * cell / 2, tall = rows * cell, top = VisitorArt.Flies(v.Kind) ? -tall / 2 : -tall;
                Picture(_g.Animal(v.Kind, v.Tint, columns, rows), true, new(-half, top, half, top + tall), new(v.Frame * columns, 0, (v.Frame + 1) * columns, rows), seen,
                    Matrix3x2.CreateScale(v.FacesLeft ? -1 : 1, 1) * Matrix3x2.CreateTranslation(MathF.Round(v.X), MathF.Round(v.Y)));
            }

        foreach (var p in Pictures)
            Picture(_g.Picture(p), !p.Smooth, new(p.Left, p.Top, p.Left + p.Width * p.Cell, p.Top + p.Height * p.Cell), new(0, 0, p.Width, p.Height), p.Alpha * fade, Matrix3x2.Identity);
        _sent = _g.Gpu.Draw(_layer, _buffer, System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_runs), Width, Height);
        return _sent != 0;
    }

    /// <summary>A whole picture from a texture of its own, or a part of one: <paramref name="source"/> is in its pixels.</summary>
    void Picture(Texture texture, bool sharp, Vector4 box, Vector4 source, float alpha, Matrix3x2 transform)
    {
        if (_count >= _capacity) return;
        var (last, lastSharp, start, n) = _runs.Count > 0 ? _runs[^1] : default;
        if (_runs.Count > 0 && last == texture && lastSharp == sharp && start + n == _count) _runs[^1] = (last, sharp, start, n + 1);
        else _runs.Add((texture, sharp, _count, 1));
        _quads[_count++] = new()
        {
            Transform = transform, Box = box, Colour = new(1, 1, 1, alpha),
            Source = new(source.X / texture.Width, source.Y / texture.Height, source.Z / texture.Width, source.W / texture.Height),
        };
    }

    /// <summary>A sprite from the atlas, centred on the transform's origin.</summary>
    void Add(int cell, float w, float h, in Vector3 tint, float alpha, in Matrix3x2 transform)
    {
        if (_count >= _capacity) return;
        var c = _g.Atlas[cell];
        float tw = _g.Atlas.Texture.Width, th = _g.Atlas.Texture.Height;
        _quads[_count++] = new()
        {
            Transform = transform, Box = new(-w / 2, -h / 2, w / 2, h / 2), Colour = new(tint, alpha),
            Source = new(c.Left / tw, c.Top / th, c.Right / tw, c.Bottom / th),
        };
    }

    void AddParticle(in Particle p, float opacity)
    {
        float alpha = p.Alpha * opacity * (0.6f + 0.4f * p.Depth) * (p.Motion is Motion.Settled or Motion.Raked ? 1 : Field.HushAt(p.X, p.Y)), w = p.Size, h = p.Size;
        if (p.Motion == Motion.Settled && p.Y > Hidden.Top && Hidden.Right > Hidden.Left && p.X > Hidden.Left && p.X < Hidden.Right && !p.OnLedge) return; // behind the Dock
        if (alpha < 0.004f) return;
        Matrix3x2 m;
        var tint = Vector3.One;
        if (p.Sprite == Sprite.Custom)
        {
            if (_g.Atlas.Pack is not { } pack) return;
            // Named frames play as an animation; a plain sheet is a set of different pictures.
            int frame = pack.Animations["idle"].Frames.Length > 1 ? pack.Animations["idle"].At(p.Age + p.Phase) : p.Tint % pack.Frames.Length;
            Add(Atlas.FirstCustom + frame, w, w * pack.Height / pack.Width, tint, alpha, Rotated(p.Rotation, 1, 1, p.X, p.Y));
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

    enum Thin { None, Ground, Ends }

    /// <summary>A drift along the bottom would bury the Dock's icons, so it fades out on the way in. On top of the Dock
    /// it thins out towards the rounded ends.</summary>
    float Thinned(Thin thin, in Ledge ledge, float x) => thin switch
    {
        Thin.Ground when Hidden.Right > Hidden.Left => Math.Clamp(Math.Max(Hidden.Left - x, x - Hidden.Right) / (40 * Scale), 0, 1),
        Thin.Ends => Math.Clamp(Math.Min(x - ledge.Left, ledge.Right - x) / (10 * Scale), 0, 1),
        _ => 1,
    };

    void AddPile(ReadOnlySpan<float> pile, int first, int last, float ground, float opacity, Thin thin, in Ledge ledge)
    {
        for (int i = first; i <= last; i++)
        {
            float h = pile[i] * Thinned(thin, ledge, (i + 0.5f) * ParticleField.PileColumnWidth);
            if (h < 0.3f) continue;
            Add(Atlas.Pile, ParticleField.PileColumnWidth, h, Vector3.One, opacity * Math.Min(1, h / 2),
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
            Add(Atlas.Glow, 46 * Scale, 46 * Scale, tint, opacity * (0.25f + 0.75f * glow), Matrix3x2.CreateTranslation(x, y + 8 * Scale));
            Add(Atlas.Bulb, 13 * Scale, 13 * Scale, tint * (0.6f + 0.4f * glow), opacity, Matrix3x2.CreateTranslation(x, y + 6 * Scale));
        }
    }

    public void Dispose()
    {
        Gpu.Finish(ref _sent);
        Send(_window, Sel("orderOut:"), 0);
        Send(_window, Sel("close"));
        Drop(_window);
        Drop(_layer);
        Drop(_buffer);
        _wire?.Dispose();
    }
}
