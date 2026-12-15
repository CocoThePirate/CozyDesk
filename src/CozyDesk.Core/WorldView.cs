using System.Buffers.Binary;

namespace CozyDesk.Core;

/// <summary>A companion as seen from afar, in art pixels from the top-left of the friend's screen.</summary>
public readonly record struct SeenPet(CompanionKind Kind, int X, int Y, Pose Pose, bool Right, Side Side, float Size, bool Guest, bool Blanket);
public readonly record struct SeenVisitor(Animal Kind, int X, int Y, byte Frame, bool FacesLeft, byte Tint);
public readonly record struct SeenSnowman(int X, SnowmanState State, float Progress, byte Look, float Alpha);

/// <summary>
/// What a friend's desktop looks like, without any of their windows: the weather, the taskbar or Dock and its snow, the
/// companions and visitors, the snowmen and any fight. Measured in art pixels, about three screen points each, so it
/// travels in a few hundred bytes and draws at the companions' own scale.
/// </summary>
public sealed class WorldView
{
    public const int Columns = 64, MaxWidth = 720;

    public Weather Weather;
    public byte Density;
    public sbyte Wind;
    public bool Night, Falling = true, Dock;
    public int Width, Height, Ground, SpanLeft, SpanRight, Bottom;
    /// <summary>Snow depth along the ground and along the top of the Dock, in quarter art pixels.</summary>
    public readonly byte[] Pile = new byte[Columns], DockPile = new byte[Columns];
    public readonly List<SeenPet> Pets = [];
    public readonly List<SeenVisitor> Visitors = [];
    public readonly List<SeenSnowman> Snowmen = [];

    /// <summary>Screen pixels in one art pixel for a screen of this size: three points, unless the screen is very wide.</summary>
    public static float PixelsPerCell(float screenWidth, float scale) => Math.Max(3 * scale, screenWidth / MaxWidth);

    /// <summary>Describes this desktop. Everything given is in screen pixels.</summary>
    /// <param name="ground">Where the companions stand: the top of the taskbar or Dock.</param>
    /// <param name="bottom">Where snow lies outside the Dock: the bottom of the screen, or the taskbar again.</param>
    /// <param name="dock">The Dock's ends, when the companions live on one.</param>
    /// <param name="pile">Snow depth along the bottom, two pixels a column.</param>
    /// <param name="dockPile">Snow depth along the top of the Dock, two pixels a column, or empty.</param>
    public static WorldView Capture(Scene scene, bool falling, bool night, float width, float height, float ground, float bottom, (float Left, float Right)? dock,
        float scale, ReadOnlySpan<float> pile, ReadOnlySpan<float> dockPile, IEnumerable<(CompanionKind Kind, float X, float Y, Pose Pose, bool Right, Side Side, float Size, bool Guest, bool Blanket)> pets,
        ReadOnlySpan<Visitor> visitors, ReadOnlySpan<Snowman> snowmen)
    {
        float cell = PixelsPerCell(width, scale);
        var v = new WorldView
        {
            Weather = scene.Weather, Density = (byte)Math.Clamp(scene.Density, 0, 100), Wind = (sbyte)Math.Clamp(scene.Wind, -100, 100), Night = night, Falling = falling,
            Width = (int)(width / cell), Height = (int)(height / cell), Ground = (int)(ground / cell), Bottom = (int)(bottom / cell), Dock = dock is not null,
            SpanLeft = (int)((dock?.Left ?? 0) / cell), SpanRight = (int)((dock?.Right ?? width) / cell),
        };
        Sample(pile, v.Pile, width, cell);
        if (!dockPile.IsEmpty) Sample(dockPile, v.DockPile, width, cell);
        foreach (var p in pets)
            if (v.Pets.Count < 6) v.Pets.Add(new(p.Kind, (int)(p.X / cell), (int)(p.Y / cell), p.Pose, p.Right, p.Side, p.Size, p.Guest, p.Blanket));
        foreach (ref readonly var a in visitors)
            if (v.Visitors.Count < 14 && a.Pack is null) v.Visitors.Add(new(a.Kind, (int)(a.X / cell), (int)(a.Y / cell), (byte)a.Frame, a.FacesLeft, a.Tint));
        foreach (ref readonly var s in snowmen) v.Snowmen.Add(new((int)(s.X / cell), s.State, s.Progress, s.Look, s.Alpha));
        return v;
    }

    /// <summary>The deepest snow in each of <see cref="Columns"/> stretches, in quarter art pixels.</summary>
    static void Sample(ReadOnlySpan<float> pile, byte[] into, float width, float cell)
    {
        for (int c = 0; c < Columns; c++)
        {
            int from = (int)(c * width / Columns / ParticleField.PileColumnWidth), to = (int)((c + 1) * width / Columns / ParticleField.PileColumnWidth);
            float most = 0;
            for (int i = from; i < to && i < pile.Length; i++) most = Math.Max(most, pile[i]);
            into[c] = (byte)Math.Clamp(most / cell * 4, 0, 255);
        }
    }

    public byte[] Encode()
    {
        var b = new List<byte>(400) { 1, (byte)Weather, Density, (byte)Wind, (byte)((Night ? 1 : 0) | (Falling ? 2 : 0) | (Dock ? 4 : 0)) };
        foreach (int n in (ReadOnlySpan<int>)[Width, Height, Ground, Bottom, SpanLeft, SpanRight]) Short(b, n);
        b.AddRange(Pile);
        b.AddRange(DockPile);
        b.Add((byte)Pets.Count);
        foreach (var p in Pets)
        {
            Short(b, p.X); Short(b, p.Y);
            b.AddRange([(byte)p.Kind, (byte)p.Pose, (byte)p.Side, (byte)(p.Size * 20), (byte)((p.Right ? 1 : 0) | (p.Guest ? 2 : 0) | (p.Blanket ? 4 : 0))]);
        }
        b.Add((byte)Visitors.Count);
        foreach (var a in Visitors) { Short(b, a.X); Short(b, a.Y); b.AddRange([(byte)a.Kind, a.Frame, (byte)(a.FacesLeft ? 1 : 0), a.Tint]); }
        b.Add((byte)Snowmen.Count);
        foreach (var s in Snowmen) { Short(b, s.X); b.AddRange([(byte)s.State, (byte)(s.Progress * 255), s.Look, (byte)(Math.Clamp(s.Alpha, 0, 1) * 255)]); }
        return [.. b];
    }

    /// <summary>Null for anything that does not make sense, so a damaged or hostile letter draws nothing.</summary>
    public static WorldView? Decode(ReadOnlySpan<byte> b)
    {
        try
        {
            if (b.Length < 17 + 2 * Columns || b[0] != 1) return null;
            var v = new WorldView
            {
                Weather = Enum.IsDefined((Weather)b[1]) ? (Weather)b[1] : Weather.Snow, Density = Math.Min(b[2], (byte)100), Wind = (sbyte)b[3],
                Night = (b[4] & 1) != 0, Falling = (b[4] & 2) != 0, Dock = (b[4] & 4) != 0,
            };
            int i = 5;
            v.Width = Math.Clamp(Read(b, ref i), 40, MaxWidth);
            v.Height = Math.Clamp(Read(b, ref i), 30, MaxWidth);
            v.Ground = Math.Clamp(Read(b, ref i), 0, v.Height);
            v.Bottom = Math.Clamp(Read(b, ref i), 0, v.Height);
            v.SpanLeft = Math.Clamp(Read(b, ref i), 0, v.Width);
            v.SpanRight = Math.Clamp(Read(b, ref i), v.SpanLeft, v.Width);
            b.Slice(i, Columns).CopyTo(v.Pile); i += Columns;
            b.Slice(i, Columns).CopyTo(v.DockPile); i += Columns;
            for (int n = Math.Min(b[i++], (byte)6); n > 0; n--)
            {
                int x = Read(b, ref i), y = Read(b, ref i);
                var kind = Enum.IsDefined((CompanionKind)b[i]) ? (CompanionKind)b[i] : CompanionKind.Cat;
                v.Pets.Add(new(kind, x, y, (Pose)(b[i + 1] & 3), (b[i + 4] & 1) != 0, (Side)(b[i + 2] & 3), Math.Clamp(b[i + 3] / 20f, 1, 4), (b[i + 4] & 2) != 0, (b[i + 4] & 4) != 0));
                i += 5;
            }
            for (int n = Math.Min(b[i++], (byte)14); n > 0; n--)
            {
                int x = Read(b, ref i), y = Read(b, ref i);
                if (Enum.IsDefined((Animal)b[i])) v.Visitors.Add(new((Animal)b[i], x, y, (byte)(b[i + 1] % VisitorArt.Frames), b[i + 2] != 0, b[i + 3]));
                i += 4;
            }
            for (int n = Math.Min(b[i++], (byte)4); n > 0; n--)
            {
                int x = Read(b, ref i);
                v.Snowmen.Add(new(x, (SnowmanState)(b[i] % 5), b[i + 1] / 255f, b[i + 2], b[i + 3] / 255f));
                i += 4;
            }
            return v;
        }
        catch (ArgumentOutOfRangeException) { return null; }
        catch (IndexOutOfRangeException) { return null; }
    }

    static void Short(List<byte> b, int v)
    {
        short s = (short)Math.Clamp(v, short.MinValue, short.MaxValue);
        b.Add((byte)s);
        b.Add((byte)(s >> 8));
    }

    static int Read(ReadOnlySpan<byte> b, ref int i)
    {
        int v = BinaryPrimitives.ReadInt16LittleEndian(b[i..]);
        i += 2;
        return v;
    }
}

/// <summary>
/// Draws a friend's world in a window of its own: a plain sky in place of their desktop, the weather falling, their
/// taskbar or Dock, and everyone on it. The weather here is a little simulation of its own, so it moves smoothly
/// between the few views a second that arrive.
/// </summary>
public sealed class WorldPainter
{
    struct Speck { public float X, Y, V, Drift, Phase; }

    readonly List<Speck> _specks = [];
    readonly uint[] _pet = new uint[CompanionArt.Width * CompanionArt.Height], _scratch = new uint[CompanionArt.Width * CompanionArt.Height];
    readonly uint[] _animal = new uint[VisitorSprites.Width * VisitorSprites.Height], _piece = new uint[ObstacleArt.Width * ObstacleArt.Height];
    uint _rng = 0x2F6B1D3;
    uint[] _whole = [];
    /// <summary>The lower part of the friend's screen, where everything happens: at most this many art pixels tall.</summary>
    public const int Rows = 170;
    public uint[] Pixels { get; private set; } = [];
    public int Width { get; private set; }
    public int Height { get; private set; }
    /// <summary>How far down the friend's screen the picture starts, in art pixels.</summary>
    public int Top { get; private set; }

    /// <param name="title">Whose world this is, written in the top-left corner.</param>
    /// <param name="yours">The guest there is your own pet, so it gets a label.</param>
    /// <param name="fight">A fight on their screen, drawn over the top of their taskbar or Dock.</param>
    /// <param name="aim">The throw being lined up here, in art pixels, for the dotted arc.</param>
    public void Paint(WorldView v, float dt, double time, string title, bool yours, SnowFight? fight, float fightLeft, (string Left, string Right) names, (int Side, float Dx, float Dy)? aim)
    {
        if (v.Width * v.Height != _whole.Length) _whole = new uint[v.Width * v.Height];
        (Width, Height) = (v.Width, v.Height);
        var px = _whole.AsSpan();
        Sky(px, v);
        Weather(px, v, dt, time);
        Floor(px, v);

        foreach (var s in fight is null ? v.Snowmen : [])
        {
            ObstacleArt.Snowman(_piece, s.State == SnowmanState.Rolling, s.State is SnowmanState.Rolling or SnowmanState.Stacking ? s.Progress : 1, s.Look);
            PixelCanvas.Blit(px, Width, Height, _piece, ObstacleArt.Width, ObstacleArt.Height, s.X - ObstacleArt.Width / 2, v.Ground - ObstacleArt.Height, alpha: s.Alpha);
        }
        foreach (var a in v.Visitors)
        {
            VisitorSprites.Compose(_animal, a.Kind, a.Tint, a.Frame);
            int top = VisitorArt.Flies(a.Kind) ? a.Y - VisitorSprites.Height / 2 : a.Y - VisitorSprites.Height;
            PixelCanvas.Blit(px, Width, Height, _animal, VisitorSprites.Width, VisitorSprites.Height, a.X - VisitorSprites.Width / 2, top, mirror: a.FacesLeft);
        }
        if (fight is null)
            foreach (var p in v.Pets)
            {
                if (p.Side != Side.Floor) continue; // the gecko on a wall is left out rather than drawn wrongly
                var look = new PetLook(p.Kind, p.Pose, v.Weather, (float)Math.Floor(time * CompanionArt.TicksPerSecond), -1000)
                    { Night = v.Night, Blanket = p.Blanket, Stride = p.Pose is Pose.Walk ? (float)Math.Floor(time * 8) / 8 : 0, Postcard = p.Guest && p.Pose == Pose.Walk };
                PetPainter.Compose(_pet, _scratch, CompanionArt.Width, CompanionArt.Height, false, look);
                int zoom = Math.Max(1, (int)MathF.Round(p.Size));
                int x = p.X - CompanionArt.Width * zoom / 2, y = p.Y - CompanionArt.Height * zoom;
                bool facesRight = p.Pose is Pose.Sit or Pose.Sleep ? false : p.Right;
                PixelCanvas.Blit(px, Width, Height, _pet, CompanionArt.Width, CompanionArt.Height, x, y, mirror: facesRight, zoom: zoom);
                if (p.Guest && yours) Tag(px, "yours", p.X, y - 3);
            }
        else FightPainter.Paint(px, Width, Height, fight, (int)fightLeft, v.Ground, time, names, aim);

        // Keep the bottom of the screen, and the title in the corner of what is kept.
        Top = Math.Max(0, Height - Rows);
        int tw = PixelFont.Measure(title);
        PixelCanvas.Fill(px, Width, Height, 3, Top + 3, tw + 6, PixelFont.Height + 3, PixelCanvas.Colour(0xFF2A201C, 0.55f));
        PixelFont.Draw(px, Width, Height, 6, Top + 4, title, 0xFFFFF9F0);
        Height -= Top;
        if (Pixels.Length != Width * Height) Pixels = new uint[Width * Height];
        _whole.AsSpan(Top * Width, Width * Height).CopyTo(Pixels);
    }

    void Sky(Span<uint> px, WorldView v)
    {
        // A soft gradient where their desktop would be: day blue, or night navy.
        (uint top, uint bottom) = v.Night ? (0xFF141C33u, 0xFF2A3556u) : v.Weather == Core.Weather.Rain ? (0xFF5C6B7E, 0xFF8C99A8) : (0xFF7FA8D6, 0xFFC9DDF0);
        for (int y = 0; y < Height; y++)
        {
            float t = y / (float)Math.Max(1, Height - 1);
            uint c = 0xFF000000 | Mix(top >> 16 & 255, bottom >> 16 & 255, t) << 16 | Mix(top >> 8 & 255, bottom >> 8 & 255, t) << 8 | Mix(top & 255, bottom & 255, t);
            px.Slice(y * Width, Width).Fill(c);
        }
    }

    static uint Mix(uint a, uint b, float t) => (uint)(a + (b - (float)a) * t);

    void Floor(Span<uint> px, WorldView v)
    {
        if (v.Dock)
        {
            // The Dock: a frosted shelf in the middle, with snow on top and along the bottom either side.
            PixelCanvas.Fill(px, Width, Height, v.SpanLeft, v.Ground, v.SpanRight - v.SpanLeft, v.Bottom - v.Ground, PixelCanvas.Colour(0xFFE8EEF5, 0.55f));
            PixelCanvas.Fill(px, Width, Height, v.SpanLeft, v.Ground, v.SpanRight - v.SpanLeft, 1, PixelCanvas.Colour(0xFFFFFFFF, 0.8f));
            Drift(px, v.DockPile, v.Ground, v.SpanLeft, v.SpanRight);
            Drift(px, v.Pile, v.Bottom, 0, v.SpanLeft);
            Drift(px, v.Pile, v.Bottom, v.SpanRight, Width);
        }
        else
        {
            PixelCanvas.Fill(px, Width, Height, 0, v.Ground, Width, Height - v.Ground, 0xFF1F2430);
            PixelCanvas.Fill(px, Width, Height, 0, v.Ground, Width, 1, 0xFF3A4152);
            Drift(px, v.Pile, v.Ground, 0, Width);
        }
    }

    void Drift(Span<uint> px, byte[] pile, int ground, int from, int to)
    {
        if (!pile.AsSpan().ContainsAnyExcept((byte)0)) return;
        for (int x = Math.Max(0, from); x < Math.Min(Width, to); x++)
        {
            float depth = pile[Math.Min(WorldView.Columns - 1, x * WorldView.Columns / Math.Max(1, Width))] / 4f;
            for (int y = 0; y < (int)MathF.Round(depth); y++) PixelCanvas.Dot(px, Width, Height, x, ground - 1 - y, y == (int)depth - 1 ? 0xFFDDE8F6 : 0xFFFDFEFF);
        }
    }

    void Weather(Span<uint> px, WorldView v, float dt, double time)
    {
        int wanted = v.Falling ? (int)(v.Density / 100f * Width * Height / 260f) : 0;
        if (v.Weather == Core.Weather.Fireflies) wanted /= 3;
        while (_specks.Count < wanted) _specks.Add(new() { X = Next() * Width, Y = Next() * Height, V = 0.6f + Next() * 0.8f, Drift = Next() * 2 - 1, Phase = Next() * 6.3f });
        if (_specks.Count > wanted) _specks.RemoveRange(wanted, _specks.Count - wanted);
        float wind = v.Wind / 100f * 25;
        for (int i = 0; i < _specks.Count; i++)
        {
            var s = _specks[i];
            float fall = v.Weather switch { Core.Weather.Rain => 160, Core.Weather.Fireflies => 0, Core.Weather.Snow => 18, _ => 22 } * s.V;
            s.Phase += dt * 2;
            s.Y += fall * dt + (v.Weather == Core.Weather.Fireflies ? MathF.Sin(s.Phase) * 6 * dt : 0);
            s.X += (wind + s.Drift * (v.Weather == Core.Weather.Rain ? 2 : 8) + (v.Weather == Core.Weather.Fireflies ? MathF.Cos(s.Phase * 0.7f) * 8 : 0)) * dt;
            if (s.Y > v.Ground || s.X < -2 || s.X > Width + 2) (s.Y, s.X) = (-1, Next() * Width);
            if (s.Y < -2 && v.Weather == Core.Weather.Fireflies) s.Y = Next() * v.Ground;
            _specks[i] = s;
            int x = (int)s.X, y = (int)s.Y;
            switch (v.Weather)
            {
                case Core.Weather.Snow:
                    PixelCanvas.Dot(px, Width, Height, x, y, s.V > 1.1f ? 0xFFFFFFFF : 0xFFE2ECF8);
                    if (s.V > 1.2f) PixelCanvas.Dot(px, Width, Height, x + 1, y, 0xFFFFFFFF);
                    break;
                case Core.Weather.Rain:
                    for (int k = 0; k < 3; k++) PixelCanvas.Dot(px, Width, Height, x, y - k, PixelCanvas.Colour(0xFFB9D3F2, 0.8f - k * 0.2f));
                    break;
                case Core.Weather.Sakura:
                    PixelCanvas.Dot(px, Width, Height, x, y, 0xFFF6B7C8);
                    PixelCanvas.Dot(px, Width, Height, x + ((int)(s.Phase) & 1), y + 1, 0xFFE8708C);
                    break;
                case Core.Weather.Autumn:
                    uint leaf = s.Drift > 0.3f ? 0xFFE58A2E : s.Drift > -0.3f ? 0xFFC9502F : 0xFFF2C744;
                    PixelCanvas.Dot(px, Width, Height, x, y, leaf);
                    PixelCanvas.Dot(px, Width, Height, x + 1, y + ((int)s.Phase & 1), leaf);
                    break;
                default:
                    float glow = 0.5f + 0.5f * MathF.Sin(s.Phase * 2);
                    PixelCanvas.Dot(px, Width, Height, x, y, PixelCanvas.Colour(0xFFFFE27A, 0.3f + 0.7f * glow));
                    break;
            }
        }
    }

    void Tag(Span<uint> px, string text, int cx, int bottom)
    {
        int tw = PixelFont.Measure(text), x = cx - tw / 2 - 3, y = bottom - PixelFont.Height - 1;
        PixelCanvas.Fill(px, Width, Height, x, y, tw + 6, PixelFont.Height + 2, 0xFFFFF9F0);
        PixelFont.Draw(px, Width, Height, x + 3, y, text, 0xFFB0623A);
    }

    float Next()
    {
        _rng ^= _rng << 13;
        _rng ^= _rng >> 17;
        _rng ^= _rng << 5;
        return (_rng >> 8) * (1f / (1 << 24));
    }
}
