namespace CozyDesk.Core;

public enum Sprite : byte { SnowSoft, SnowFlake, SnowStar, Petal, PetalSplit, Maple, Oak, Rain, Splash, Firefly,
    /// <summary>From a pack. Numbered to match its first cell in the sprite atlas.</summary>
    Custom = 13 }
public enum Motion : byte { Falling, Settled, Splash, Puff, Raked, Confetti }

public struct Particle
{
    public float X, Y, VY, Drift, Size;
    public float Rotation, Spin, Phase, PhaseSpeed;
    /// <summary>0 (far: small, slow, dim) to 1 (near).</summary>
    public float Depth;
    public float Age, Life, Alpha;
    public Sprite Sprite;
    public byte Tint;
    public Motion Motion;
    public bool Dying;
    /// <summary>Lying on a window or bar rather than the taskbar.</summary>
    public bool OnLedge;
}

/// <summary>
/// The simulation for one monitor. All storage is allocated up front and <see cref="Update"/> never allocates.
/// Live particles are always the first <see cref="Count"/> slots; removal swaps in the last one.
/// Coordinates are physical pixels relative to the monitor; y grows downwards.
/// </summary>
public sealed class ParticleField
{
    public const int Capacity = 3600;
    public const int MaxSettled = 700;
    public const int MaxSplashes = 160;
    public const int MaxFalling = Capacity - MaxSettled - MaxSplashes;
    public const float PileColumnWidth = 2f;
    public const int MaxLedges = 8;
    const float LitterBucket = 14f;
    const float FrostSeconds = 50, ThawSeconds = 12;
    const float FadeIn = 1.2f, FadeOut = 0.8f, MaxStep = 0.1f;

    readonly Particle[] _pool = new Particle[Capacity];
    float[] _pile = [], _pileScratch = [];
    int[] _litter = [];
    // Snow on ledges: one full row of columns per ledge, so a ledge can change length without moving its snow.
    readonly Ledge[] _ledges = new Ledge[MaxLedges], _oldLedges = new Ledge[MaxLedges];
    readonly int[] _ledgeLitter = new int[MaxLedges];
    float[] _ledgePile = [], _oldLedgePile = [];
    int _ledgeCount, _columns;
    uint _rng;
    float _time, _spawnDebt;
    int _falling, _settled, _splashes;
    Weather _weather;
    Pack? _pack;
    bool _autoMelt = true;
    float _carried, _sweepTime, _puffDebt;

    // A sweep does the taskbar first and then visits each ledge with something on it, lowest first.
    enum SweepStage : byte { Drive, Leave, Arrive }
    SweepStage _stage;
    bool _sweepOnLedge;
    Ledge _sweepLedge;
    readonly Ledge[] _swept = new Ledge[16];
    int _sweptCount;

    public ParticleField(uint seed = 0x9E3779B9) => _rng = seed == 0 ? 1 : seed;

    public int Count { get; private set; }
    /// <summary>How many have reached the ground or a window since the start, for the scrapbook's counts.</summary>
    public long Fallen { get; private set; }
    public int FallingCount => _falling;
    public int SettledCount => _settled;
    public ReadOnlySpan<Particle> Particles => _pool.AsSpan(0, Count);
    /// <summary>Snow depth in pixels for each column along the ground.</summary>
    public ReadOnlySpan<float> Pile => _pile;
    public bool HasPile { get; private set; }

    public float Width { get; private set; }
    public float Height { get; private set; }
    /// <summary>Top edge of the taskbar, or the bottom of the screen when there is none.</summary>
    public float Ground { get; private set; }
    public float Scale { get; private set; } = 1;
    public float MaxPile => 34 * Scale;
    /// <summary>Shallower than on the taskbar, so it never hides much of the app it lies on.</summary>
    public float MaxLedgePile => 12 * Scale;

    public ReadOnlySpan<Ledge> Ledges => _ledges.AsSpan(0, _ledgeCount);
    /// <summary>Snow depth on one ledge, indexed by the same columns as <see cref="Pile"/>.</summary>
    public ReadOnlySpan<float> LedgePile(int ledge) => _ledgePile.AsSpan(ledge * _columns, _columns);
    public bool HasLedgeSnow { get; private set; }

    /// <summary>Particles from a pack, shown instead of whatever the weather brings. Null for none.</summary>
    public Pack? Pack
    {
        get => _pack;
        set
        {
            if (_pack == value) return;
            _pack = value;
            for (int i = 0; i < Count;)
            {
                if (_pool[i].Sprite == Sprite.Custom) RemoveAt(i); // its picture is going away
                else _pool[i++].Dying = true;
            }
        }
    }

    (float X, float Y, float Radius) _hush;

    /// <summary>A clear space, normally around the mouse pointer. A radius of 0 means none.</summary>
    public void SetHush(float x, float y, float radius) => _hush = (x, y, radius);

    /// <summary>How visible something in the air may be at a point: nothing at all near the pointer, everything outside.</summary>
    public float HushAt(float x, float y)
    {
        if (_hush.Radius <= 0) return 1;
        float dx = x - _hush.X, dy = y - _hush.Y, far = MathF.Sqrt(dx * dx + dy * dy) / _hush.Radius;
        float t = Math.Clamp((far - 0.82f) / 0.3f, 0, 1);
        return t * t * (3 - 2 * t);
    }

    /// <summary>Takes a handful off the taskbar: snow if there is any, then leaves or petals, or else a ball of wool.</summary>
    public BallKind Scoop(float x)
    {
        float reach = 26 * Scale, depth = 0;
        int from = Column(x - reach), to = Column(x + reach);
        for (int i = from; i <= to; i++) depth = Math.Max(depth, _pile[i]);
        if (depth > 3 * Scale)
        {
            for (int i = from; i <= to; i++)
            {
                float d = (i * PileColumnWidth - x) / reach;
                _pile[i] *= Math.Clamp(0.1f + d * d, 0, 1);
            }
            return BallKind.Snow;
        }
        int found = 0;
        bool petals = false;
        for (int i = 0; i < Count; i++)
        {
            ref var p = ref _pool[i];
            if (p.Motion != Motion.Settled || p.OnLedge || p.Dying || MathF.Abs(p.X - x) > reach * 1.6f) continue;
            p.Dying = true;
            petals = p.Sprite is Sprite.Petal or Sprite.PetalSplit;
            found++;
        }
        return found > 1 ? petals ? BallKind.Petals : BallKind.Leaves : BallKind.Yarn;
    }

    /// <summary>The ball falls apart.</summary>
    public void Burst(float x, float y, BallKind kind)
    {
        if (kind == BallKind.Yarn) return;
        for (int i = 0; i < 18 && _splashes < MaxSplashes && Count < Capacity; i++)
        {
            AddClump(x + Range(-8, 8) * Scale, y, Range(-170, 170), -Range(60, 260), (kind == BallKind.Snow ? Range(5, 11) : Range(13, 22)) * Scale);
            if (kind != BallKind.Snow) Flutter(ref _pool[Count - 1], kind == BallKind.Petals ? Weather.Sakura : Weather.Autumn);
        }
    }

    /// <summary>A gust sent by a friend: an armful of their weather blown right across the screen.</summary>
    public void Gust(Weather weather, bool fromLeft)
    {
        for (int i = 0; i < 110 && _splashes < MaxSplashes && Count < Capacity; i++)
        {
            float way = fromLeft ? 1 : -1, x = fromLeft ? -Next() * Width * 0.35f : Width * (1 + Next() * 0.35f);
            AddClump(x, Range(0.15f, 0.95f) * Ground, way * Range(1300, 2500), -Range(20, 160), Range(12, 24) * Scale);
            Flutter(ref _pool[Count - 1], weather);
            _pool[Count - 1].Life = Range(3.2f, 5);
        }
    }

    /// <summary>Turns a clump into something light of the given season.</summary>
    void Flutter(ref Particle p, Weather weather)
    {
        p.Motion = Motion.Confetti;
        p.Life = Range(1.8f, 3.2f);
        (p.Phase, p.PhaseSpeed, p.Rotation, p.Spin) = (Next() * MathF.Tau, Range(2, 5), Next() * MathF.Tau, Range(-2, 2));
        switch (weather)
        {
            case Weather.Sakura: (p.Sprite, p.Tint) = (Next() < 0.6f ? Sprite.Petal : Sprite.PetalSplit, (byte)(Next() * 3)); break;
            case Weather.Autumn: (p.Sprite, p.Tint, p.Size) = (Next() < 0.6f ? Sprite.Maple : Sprite.Oak, (byte)(3 + Next() * 4), p.Size * 1.4f); break;
            case Weather.Fireflies: (p.Sprite, p.Size) = (Sprite.Firefly, p.Size * 1.6f); break;
            default: p.Sprite = Next() < 0.5f ? Sprite.SnowFlake : Next() < 0.5f ? Sprite.SnowStar : Sprite.SnowSoft; break; // rain would only look like scratches
        }
    }

    /// <summary>Throws a handful of petals into the air.</summary>
    public void Celebrate(float x, float y, int count = 46)
    {
        for (int i = 0; i < count && _splashes < MaxSplashes && Count < Capacity; i++)
        {
            AddClump(x + Range(-14, 14) * Scale, y, Range(-190, 190), -Range(150, 520), Range(11, 20) * Scale);
            ref var p = ref _pool[Count - 1];
            p.Motion = Motion.Confetti;
            p.Sprite = Next() < 0.6f ? Sprite.Petal : Sprite.PetalSplit;
            p.Tint = (byte)(Next() * 3);
            p.Life = Range(2.6f, 4.4f);
            (p.Phase, p.PhaseSpeed, p.Rotation, p.Spin) = (Next() * MathF.Tau, Range(2, 5), Next() * MathF.Tau, Range(-2, 2));
        }
    }

    /// <summary>Whether a blizzard frosts the screen corners.</summary>
    public bool FrostAllowed { get; set; }
    /// <summary>How far the ice has crept in, 0 to 1.</summary>
    public float Frost { get; private set; }
    /// <summary>Nothing is on screen, so there is nothing to animate.</summary>
    public bool IsEmpty => Count == 0 && !HasPile && !HasLedgeSnow && Frost <= 0 && !Sweeping;

    /// <summary>True while the tractor or the raker is crossing the screen.</summary>
    public bool Sweeping { get; private set; }
    public Sweeper Sweeper { get; private set; }
    /// <summary>Hanging from balloons on the way to or from a window, rather than working.</summary>
    public bool SweepFlying => Sweeping && _stage != SweepStage.Drive;
    /// <summary>What the sweeper stands on: the taskbar, a ledge, or thin air while flying.</summary>
    public float SweepY { get; private set; }
    /// <summary>Screen pixels per art pixel.</summary>
    public float SweepCell => Math.Max(1, MathF.Round(SweeperArt.PixelSize * Scale));
    /// <summary>Where the plow or rake touches the ground.</summary>
    public float SweepX { get; private set; }
    public int SweepFrame => (int)(_sweepTime * 12) % SweeperArt.Frames;
    /// <summary>Current horizontal air speed, px/s.</summary>
    public float WindSpeed { get; private set; }

    public void SetBounds(float width, float height, float ground, float scale)
    {
        bool resized = width != Width || height != Height || scale != Scale;
        Width = Math.Max(1, width);
        Height = Math.Max(1, height);
        Ground = Math.Clamp(ground, 1, Height);
        Scale = Math.Max(0.5f, scale);
        if (!resized) return;
        int columns = (int)MathF.Ceiling(Width / PileColumnWidth) + 1;
        _columns = columns;
        _ledgeCount = 0;
        _ledgePile = new float[columns * MaxLedges];
        _oldLedgePile = new float[columns * MaxLedges];
        _pile = new float[columns];
        _pileScratch = new float[columns];
        _litter = new int[(int)(Width / (LitterBucket * Scale)) + 2];
        Clear();
    }

    public void Clear()
    {
        Count = _falling = _settled = _splashes = 0;
        _spawnDebt = 0;
        Array.Clear(_pile);
        Array.Clear(_ledgePile);
        HasPile = HasLedgeSnow = false;
        Frost = 0;
        Sweeping = false;
    }

    /// <summary>How many particles a density setting means on a screen of this size.</summary>
    public static int TargetCount(Weather weather, double density, double width, double height, double scale)
    {
        double max = weather switch { Weather.Snow => 1100, Weather.Sakura => 320, Weather.Autumn => 200, Weather.Rain => 1200, _ => 220 };
        double min = weather == Weather.Rain ? 20 : 5;
        double area = width * height / (scale * scale) / (1920.0 * 1080.0);
        double n = (min + (max - min) * Math.Pow(Math.Clamp(density, 0, 100) / 100, 1.7)) * area;
        return (int)Math.Clamp(n, 1, MaxFalling);
    }

    /// <summary>Sends the tractor (snow) or the raker (leaves and petals) across. Ignored while one is already out.</summary>
    public void StartSweep()
    {
        if (Sweeping || _weather is Weather.Rain or Weather.Fireflies) return;
        Sweeper = _weather == Weather.Snow ? Sweeper.Tractor : Sweeper.Raker;
        Sweeping = true;
        SweepX = _carried = _sweepTime = _puffDebt = 0;
        SweepY = Ground;
        (_stage, _sweepOnLedge, _sweptCount) = (SweepStage.Drive, false, 0);
    }

    /// <summary>
    /// Replaces the ledges. Snow on a ledge that is still there stays; where one has moved or gone, it tumbles off.
    /// </summary>
    public void SetLedges(ReadOnlySpan<Ledge> ledges)
    {
        if (_columns == 0) return;
        ledges = ledges[..Math.Min(ledges.Length, MaxLedges)];
        if (ledges.SequenceEqual(Ledges)) return;

        int oldCount = _ledgeCount;
        Array.Copy(_ledges, _oldLedges, oldCount);
        (_ledgePile, _oldLedgePile) = (_oldLedgePile, _ledgePile);
        Array.Clear(_ledgePile);
        ledges.CopyTo(_ledges);
        _ledgeCount = ledges.Length;

        for (int n = 0; n < _ledgeCount; n++)
            for (int o = 0; o < oldCount; o++)
            {
                if (_oldLedges[o].Owner != _ledges[n].Owner || Math.Abs(_oldLedges[o].Y - _ledges[n].Y) > 3) continue;
                int from = Column(Math.Max(_ledges[n].Left, _oldLedges[o].Left)), to = Column(Math.Min(_ledges[n].Right, _oldLedges[o].Right));
                for (int c = from; c <= to; c++)
                    (_ledgePile[n * _columns + c], _oldLedgePile[o * _columns + c]) = (_oldLedgePile[o * _columns + c], 0);
            }
        for (int o = 0; o < oldCount; o++) Shed(_oldLedgePile, o, _oldLedges[o].Y, Column(_oldLedges[o].Left), Column(_oldLedges[o].Right));
    }

    /// <summary>Empties part of a ledge, turning its snow into tumbling clumps.</summary>
    void Shed(float[] piles, int ledge, float y, int from, int to)
    {
        int every = Math.Max(1, (int)(9 * Scale / PileColumnWidth));
        for (int c = from; c <= to; c++)
        {
            ref float depth = ref piles[ledge * _columns + c];
            if (c % every == 0 && depth > Scale && _splashes < MaxSplashes && Count < Capacity)
                AddClump(c * PileColumnWidth, y - depth * Next(), Range(-18, 18), Range(-30, 20), Math.Min(9, 3 + depth / Scale * 0.6f) * Scale);
            depth = 0;
        }
    }

    /// <summary>The ledge this point is lying on, or -1.</summary>
    int LedgeUnder(float x, float y)
    {
        for (int i = 0; i < _ledgeCount; i++)
            if (x >= _ledges[i].Left && x <= _ledges[i].Right && Math.Abs(y - _ledges[i].Y) < 16 * Scale) return i;
        return -1;
    }

    /// <summary>The first ledge something falling from y0 to y1 would hit, or -1.</summary>
    int LedgeHit(float x, float y0, float y1)
    {
        for (int i = 0; i < _ledgeCount; i++)
        {
            ref var l = ref _ledges[i];
            if (x >= l.Left && x <= l.Right && y0 <= l.Y && y1 >= l.Y - _ledgePile[i * _columns + Column(x)]) return i;
        }
        return -1;
    }

    /// <param name="autoMelt">False leaves piles in place until <see cref="StartSweep"/>.</param>
    public void Update(float dt, Scene scene, float intensity, bool autoMelt = true)
    {
        if (!(dt > 0) || _pile.Length == 0) return;
        dt = Math.Min(dt, MaxStep); // after a stall, resume smoothly instead of jumping
        _time += dt;
        _autoMelt = autoMelt;

        if (scene.Weather != _weather)
        {
            _weather = scene.Weather;
            for (int i = 0; i < Count; i++) _pool[i].Dying = true;
        }

        float gust = MathF.Sin(_time * 0.37f) * 0.5f + MathF.Sin(_time * 0.83f + 1.3f) * 0.3f + MathF.Sin(_time * 1.91f + 4.1f) * 0.2f;
        WindSpeed = ((float)scene.Wind * 1.6f + gust * (float)scene.Gust * 1.5f) * Scale;

        int target = (int)MathF.Round(TargetCount(_pack is null ? _weather : Weather.Sakura, scene.Density, Width, Height, Scale) * Math.Clamp(intensity, 0, 1));
        float speed = (float)scene.FallSpeed * (0.4f + 0.6f * intensity);
        float sizeScale = (float)scene.Size * Scale;

        // Fewer wanted than alive: fade the surplus out rather than popping it.
        int active = 0;
        Array.Clear(_litter);
        Array.Clear(_ledgeLitter);
        for (int i = 0; i < Count; i++)
        {
            ref var p = ref _pool[i];
            if (p.Dying) continue;
            if (p.Motion == Motion.Settled)
            {
                if (!p.OnLedge) _litter[Bucket(p.X)]++;
                else if (LedgeUnder(p.X, p.Y) is >= 0 and var ledge) _ledgeLitter[ledge]++;
                else
                {
                    // Whatever it was lying on has moved away: carry on falling.
                    p.Motion = Motion.Falling;
                    p.OnLedge = false;
                    _settled--;
                    _falling++;
                }
            }
            if (p.Motion != Motion.Falling) continue;
            if (active < target) active++;
            else p.Dying = true;
        }

        // Filling up: new particles fade in anywhere on screen, so the sky fills evenly.
        if (active < target)
        {
            _spawnDebt = Math.Min(_spawnDebt + Math.Max(target, 40) * 1.5f * dt, target - active);
            for (; _spawnDebt >= 1 && _falling < MaxFalling && Count < Capacity; _spawnDebt--) Spawn(sizeScale);
        }
        else _spawnDebt = 0;

        if (Sweeping) Sweep(dt, sizeScale);
        for (int i = 0; i < Count;)
        {
            if (Step(ref _pool[i], dt, speed, scene, sizeScale)) i++;
            else RemoveAt(i);
        }
        UpdatePile(dt, scene);
        UpdateLedges(dt, scene);
        bool freezing = FrostAllowed && scene.IsBlizzard && intensity > 0.5f;
        Frost = Math.Clamp(Frost + dt / (freezing ? FrostSeconds : -ThawSeconds), 0, 1);
    }

    /// <summary>Advances one particle. Returns false when it should be removed.</summary>
    bool Step(ref Particle p, float dt, float speed, Scene scene, float sizeScale)
    {
        p.Age += dt;
        if (p.Dying)
        {
            p.Alpha -= dt / FadeOut;
            if (p.Alpha <= 0) return false;
        }
        else if (p.Motion == Motion.Falling) p.Alpha = Math.Min(1, p.Alpha + dt / FadeIn);

        switch (p.Motion)
        {
            case Motion.Splash:
                p.Alpha = Math.Max(0, 1 - p.Age / p.Life);
                return p.Age < p.Life;
            case Motion.Settled:
                if ((_autoMelt && p.Age > p.Life) || !scene.Accumulate) p.Dying = true;
                else if (UnderRake(p)) Gather(ref p);
                return true;
            case Motion.Puff:
                p.VY += 520 * Scale * dt;
                p.X += p.Drift * dt;
                p.Y += p.VY * dt;
                p.Alpha = Math.Max(0, 1 - p.Age / p.Life);
                return p.Age < p.Life;
            case Motion.Confetti:
                // Up with a whoosh, then down as slowly as petals should.
                p.VY = Math.Min(p.VY + 620 * Scale * dt, 62 * Scale);
                p.Drift *= MathF.Exp(-1.3f * dt);
                p.Phase += p.PhaseSpeed * dt;
                p.Rotation += p.Spin * dt;
                p.X += (p.Drift + MathF.Sin(p.Phase) * 26 * Scale) * dt;
                p.Y += p.VY * dt;
                p.Alpha = Math.Clamp((p.Life - p.Age) * 1.4f, 0, 1);
                return p.Age < p.Life;
            case Motion.Raked:
                if (!Sweeping) return false;
                if (_stage != SweepStage.Drive)
                {
                    // Tipped over the end of the ledge.
                    p.Motion = Motion.Falling;
                    p.Dying = true;
                    _settled--;
                    _falling++;
                    return true;
                }
                // Ride along in a heap at the rake's teeth, tumbling a little.
                float heap = Math.Min(30, 5 + _carried * 0.12f) * Scale, lean = p.Drift / (44 * Scale);
                p.X = SweepX + p.Drift;
                p.Y = SweepY - p.VY * heap * (1 - lean * lean) - p.Size * 0.15f;
                p.Rotation += p.Spin * 2.5f * dt;
                return true;
        }

        p.Phase += p.PhaseSpeed * dt;
        if (p.Phase > MathF.Tau) p.Phase -= MathF.Tau;

        if (p.Sprite == Sprite.Firefly)
        {
            // Wander on a slowly turning heading, staying above the taskbar.
            p.Rotation += ((Next() - 0.5f) * 5f + p.Spin) * dt;
            p.X += (MathF.Cos(p.Rotation) * p.VY * speed + WindSpeed * 0.25f) * dt;
            p.Y += MathF.Sin(p.Rotation) * p.VY * speed * 0.7f * dt;
            float top = Ground * 0.15f, bottom = Ground - p.Size;
            if (p.Y < top) { p.Y = top; p.Rotation = -p.Rotation; }
            if (p.Y > bottom) { p.Y = bottom; p.Rotation = -p.Rotation; }
            WrapX(ref p);
            return true;
        }

        bool rain = p.Sprite == Sprite.Rain, snow = p.Sprite <= Sprite.SnowStar, custom = p.Sprite == Sprite.Custom && _pack is not null;
        float sway = rain ? 0 : MathF.Sin(p.Phase) * p.Drift;
        float vx = WindSpeed * (0.45f + 0.55f * p.Depth) * (rain ? 6 : 1) + sway + (custom ? _pack!.Drift * Scale * (0.7f + 0.3f * p.Depth) : 0);
        float before = p.Y;
        p.X += vx * dt;
        p.Y += p.VY * speed * dt;
        p.Rotation = rain || (custom && _pack!.PointsAlong) ? MathF.Atan2(-vx, p.VY * speed) : p.Rotation + p.Spin * dt;
        if (_hush.Radius > 0 && !p.Dying)
        {
            // Part gently around the pointer; whatever cannot get out of the way in time fades there instead.
            float dx = p.X - _hush.X, dy = p.Y - _hush.Y, near = _hush.Radius * 1.25f, far = MathF.Sqrt(dx * dx + dy * dy);
            if (far < near) p.X += (dx >= 0 ? 1 : -1) * (near - far) * (rain ? 5 : 2.2f) * dt;
        }
        WrapX(ref p);

        bool lands = rain || (scene.Accumulate && !(custom && !_pack!.Settles));
        // Only the nearer ones land on windows; the rest pass in front, or there would be a bare patch underneath.
        if (_ledgeCount > 0 && lands && !p.Dying && p.Depth > 0.5f && LedgeHit(p.X, before, p.Y) is >= 0 and var hit && LandOnLedge(p, hit, sizeScale))
        {
            Fallen++;
            Recycle(ref p, sizeScale);
            return true;
        }
        float surface = !lands ? Height + p.Size
            : snow ? Ground - _pile[Column(p.X)]
            : rain ? Ground
            : Ground - p.Size * 0.18f - Math.Min(_litter[Bucket(p.X)] * 1.5f, 15) * Scale;
        if (p.Y < surface) return true;
        if (p.Dying) return false;

        if (rain) { if (p.X >= 0 && p.X <= Width && _splashes < MaxSplashes && Count < Capacity) AddSplash(p.X, Ground, p.Depth, sizeScale); }
        else if (lands && snow) Deposit(p.X, p.Size);
        else if (lands && Count < Capacity)
        {
            if (_settled >= MaxSettled) RetireOldest();
            else Settle(p, surface, false);
        }

        Fallen++;
        Recycle(ref p, sizeScale);
        return true;
    }

    /// <summary>Reuses the slot for a new particle at the top, keeping the population steady.</summary>
    void Recycle(ref Particle p, float sizeScale)
    {
        Init(ref p, sizeScale);
        p.Y = -p.Size - Next() * Height * 0.08f;
        p.Alpha = 1;
    }

    bool LandOnLedge(in Particle p, int ledge, float sizeScale)
    {
        float y = _ledges[ledge].Y;
        if (p.Sprite == Sprite.Rain)
        {
            if (_splashes >= MaxSplashes || Count >= Capacity) return false;
            AddSplash(p.X, y, p.Depth, sizeScale);
        }
        else if (p.Sprite <= Sprite.SnowStar) DepositOnLedge(ledge, p.X, p.Size);
        else
        {
            if (_settled >= MaxSettled || Count >= Capacity || _ledgeLitter[ledge] > (_ledges[ledge].Right - _ledges[ledge].Left) / (16 * Scale)) return false;
            _ledgeLitter[ledge]++;
            Settle(p, y - p.Size * 0.18f, true);
        }
        return true;
    }

    void WrapX(ref Particle p)
    {
        float span = Width + 2 * p.Size;
        if (p.X < -p.Size) p.X += span;
        else if (p.X > Width + p.Size) p.X -= span;
    }

    void Spawn(float sizeScale)
    {
        ref var p = ref _pool[Count++];
        _falling++;
        Init(ref p, sizeScale);
        p.Y = Next() * Ground * 0.95f;
    }

    void Init(ref Particle p, float sizeScale)
    {
        p = default;
        p.X = Next() * Width;
        p.Depth = Next();
        p.Phase = Next() * MathF.Tau;
        p.Rotation = Next() * MathF.Tau;
        float near = 0.45f + 0.55f * p.Depth, side = Next() < 0.5f ? -1 : 1, pick = Next();
        if (_pack is { } pack)
        {
            p.Sprite = Sprite.Custom;
            p.Tint = (byte)(Next() * pack.Frames.Length);
            p.Size = pack.Size * Range(0.75f, 1.15f) * near * sizeScale;
            p.VY = pack.Fall * Range(0.8f, 1.2f) * near * Scale;
            p.Drift = pack.Sway * Range(0.6f, 1.3f) * Scale;
            p.PhaseSpeed = Range(0.7f, 1.8f);
            p.Spin = side * pack.Spin * Range(0.4f, 1.2f);
            if (pack.Spin == 0) p.Rotation = 0;
            return;
        }
        switch (_weather)
        {
            case Weather.Snow:
                p.Sprite = p.Depth < 0.6f ? Sprite.SnowSoft : pick < 0.5f ? Sprite.SnowFlake : Sprite.SnowStar;
                p.Size = (p.Sprite == Sprite.SnowSoft ? Range(5, 10) : Range(11, 19)) * sizeScale;
                p.VY = Range(48, 80) * near * Scale;
                p.Drift = Range(8, 26) * Scale;
                p.PhaseSpeed = Range(0.6f, 1.6f);
                p.Spin = side * Range(0.1f, 0.7f);
                break;
            case Weather.Sakura:
                p.Sprite = pick < 0.6f ? Sprite.Petal : Sprite.PetalSplit;
                p.Tint = (byte)(Next() * 3);
                p.Size = Range(13, 23) * near * sizeScale;
                p.VY = Range(45, 80) * near * Scale;
                p.Drift = Range(20, 48) * Scale;
                p.PhaseSpeed = Range(0.8f, 2);
                p.Spin = side * Range(0.3f, 1.3f);
                break;
            case Weather.Autumn:
                p.Sprite = pick < 0.6f ? Sprite.Maple : Sprite.Oak;
                p.Tint = (byte)(3 + Next() * 4);
                p.Size = Range(22, 36) * near * sizeScale;
                p.VY = Range(55, 100) * near * Scale;
                p.Drift = Range(28, 62) * Scale;
                p.PhaseSpeed = Range(0.7f, 1.7f);
                p.Spin = side * Range(0.3f, 1.4f);
                break;
            case Weather.Rain:
                p.Sprite = Sprite.Rain;
                p.Size = Range(22, 46) * near * sizeScale;
                p.VY = Range(800, 1150) * near * Scale;
                p.Rotation = 0;
                break;
            case Weather.Fireflies:
                p.Sprite = Sprite.Firefly;
                p.Size = Range(24, 46) * near * sizeScale;
                p.VY = Range(14, 34) * Scale;
                p.PhaseSpeed = Range(0.7f, 1.9f);
                p.Spin = side * Range(0, 0.4f);
                break;
        }
    }

    void AddSplash(float x, float y, float depth, float sizeScale)
    {
        ref var s = ref _pool[Count++];
        _splashes++;
        s = default;
        s.X = x;
        s.Y = y;
        s.Depth = depth;
        s.Alpha = 1;
        s.Size = Range(9, 17) * sizeScale;
        s.Life = Range(0.25f, 0.45f);
        s.Sprite = Sprite.Splash;
        s.Motion = Motion.Splash;
    }

    void Settle(Particle source, float y, bool onLedge)
    {
        ref var s = ref _pool[Count++];
        _settled++;
        s = source;
        s.Y = y - Next() * 5 * Scale;
        s.Motion = Motion.Settled;
        s.OnLedge = onLedge;
        s.Age = 0;
        s.Life = Range(18, 50);
        s.Alpha = 1;
    }

    int Bucket(float x) => Math.Clamp((int)(x / (LitterBucket * Scale)), 0, _litter.Length - 1);

    /// <summary>When the taskbar is completely full, the oldest leaf quietly makes room.</summary>
    void RetireOldest()
    {
        int oldest = -1;
        for (int i = 0; i < Count; i++)
            if (_pool[i].Motion == Motion.Settled && !_pool[i].Dying && (oldest < 0 || _pool[i].Age > _pool[oldest].Age)) oldest = i;
        if (oldest >= 0) _pool[oldest].Dying = true;
    }

    void Gather(ref Particle p)
    {
        p.Motion = Motion.Raked;
        p.OnLedge = false;
        p.Drift = Range(-8, 34) * Scale;
        p.VY = Next();
        _carried++;
    }

    bool UnderRake(in Particle p) =>
        Sweeping && _stage == SweepStage.Drive && p.X <= SweepX && p.OnLedge == _sweepOnLedge
        && (!_sweepOnLedge || (p.X >= _sweepLedge.Left - 4 && Math.Abs(p.Y - _sweepLedge.Y) < 16 * Scale));

    void Sweep(float dt, float sizeScale)
    {
        _sweepTime += dt;
        int ledge = _sweepOnLedge ? CurrentSweepLedge() : -1;
        switch (_stage)
        {
            case SweepStage.Leave:
                SweepY -= Math.Min(760, 160 + _sweepTime * 520) * Scale * dt;
                SweepX += 30 * Scale * dt;
                if (SweepY < -6 * Scale) VisitNextLedge();
                return;
            case SweepStage.Arrive:
                if (ledge < 0) { Leave(); return; } // the window went away
                SweepY += Math.Clamp((_sweepLedge.Y - SweepY) / Scale * 3.2f, 70, 900) * Scale * dt;
                if (SweepY < _sweepLedge.Y) return;
                SweepY = _sweepLedge.Y;
                _stage = SweepStage.Drive;
                Shed(_ledgePile, ledge, SweepY, Column(_sweepLedge.Left), Column(SweepX)); // whatever it landed on
                return;
        }
        if (_sweepOnLedge && ledge < 0) { Leave(); return; }

        bool tractor = Sweeper == Sweeper.Tractor;
        // The rake moves in strokes; the tractor just trundles.
        float speed = tractor ? 210 : 165 * (0.65f + 0.7f * MathF.Abs(MathF.Sin(_sweepTime * 4.2f)));
        float before = SweepX, end = _sweepOnLedge ? _sweepLedge.Right : Width;
        SweepX += speed * (_sweepOnLedge ? 1.25f : 1) * Scale * dt;

        if (tractor && (_sweepOnLedge ? HasLedgeSnow : HasPile))
        {
            var pile = _sweepOnLedge ? _ledgePile.AsSpan(ledge * _columns, _columns) : _pile.AsSpan();
            float start = _sweepOnLedge ? _sweepLedge.Left : 0, deepest = _sweepOnLedge ? MaxLedgePile : MaxPile;
            for (int i = Column(Math.Max(start, before - 30 * Scale)), last = Column(Math.Min(SweepX, end)); i <= last; i++)
            {
                if (i * PileColumnWidth >= before) _carried += pile[i] * PileColumnWidth / (Scale * Scale);
                pile[i] = 0;
            }
            if (SweepX < end)
            {
                // Snow mounds up ahead of the blade and travels with it.
                float heap = Math.Min(deepest, (6 + MathF.Sqrt(_carried) * 0.28f) * Scale), reach = 40 * Scale;
                for (int i = Column(SweepX) + 1, last = Column(Math.Min(end, SweepX + reach)); i <= last; i++)
                {
                    float along = (i * PileColumnWidth - SweepX) / reach;
                    pile[i] = Math.Max(pile[i], heap * (1 - along * along));
                }
                for (_puffDebt += 26 * dt; _puffDebt >= 1; _puffDebt--)
                    if (_splashes < MaxSplashes && Count < Capacity) AddPuff(sizeScale);
            }
        }
        if (_sweepOnLedge && SweepX >= end)
        {
            if (tractor) // over the edge it goes
                for (int i = 0; i < 16 && _splashes < MaxSplashes && Count < Capacity; i++)
                    AddClump(end + Range(-6, 10) * Scale, SweepY - Range(2, 14) * Scale, Range(20, 130), -Range(10, 110), Range(5, 10) * Scale);
            Leave();
        }
        // On the taskbar it is done once the machine itself has left the screen, taking its heap along.
        else if (!_sweepOnLedge && SweepX > Width + (SweeperArt.Blade + 2) * SweepCell) VisitNextLedge();
    }

    void Leave() => (_stage, _sweepTime, _carried) = (SweepStage.Leave, 0, 0);

    /// <summary>The ledge being swept, wherever it is in the list now, or -1 if its window moved away.</summary>
    int CurrentSweepLedge()
    {
        for (int i = 0; i < _ledgeCount; i++)
            if (SamePlace(_ledges[i], _sweepLedge))
            {
                _sweepLedge = _ledges[i];
                return i;
            }
        return -1;
    }

    static bool SamePlace(in Ledge a, in Ledge b) => a.Owner == b.Owner && Math.Abs(a.Y - b.Y) <= 4 && a.Left < b.Right && a.Right > b.Left;

    void VisitNextLedge()
    {
        int next = -1;
        for (int i = 0; i < _ledgeCount; i++)
        {
            if (!NeedsSweeping(i) || (next >= 0 && _ledges[i].Y <= _ledges[next].Y)) continue;
            bool done = false;
            for (int j = 0; j < _sweptCount && !done; j++) done = SamePlace(_swept[j], _ledges[i]);
            if (!done) next = i;
        }
        if (next < 0 || _sweptCount >= _swept.Length)
        {
            Sweeping = false;
            return;
        }
        (_stage, _sweepOnLedge, _sweepLedge, _carried) = (SweepStage.Arrive, true, _ledges[next], 0);
        _swept[_sweptCount++] = _sweepLedge;
        // Land with the back wheels at the near end, or as close as a short ledge allows.
        SweepX = _sweepLedge.Left + Math.Min(SweeperArt.Blade * SweepCell, (_sweepLedge.Right - _sweepLedge.Left) * 0.8f);
        SweepY = -6 * Scale;
    }

    bool NeedsSweeping(int ledge)
    {
        if (_ledgeLitter[ledge] > 0) return true;
        if (Sweeper != Sweeper.Tractor) return false;
        foreach (float depth in LedgePile(ledge)) if (depth > 1.5f * Scale) return true;
        return false;
    }

    void AddPuff(float sizeScale)
    {
        float x = SweepX + Range(-4, 14) * Scale, y = SweepY - Range(4, _sweepOnLedge ? 14 : 22) * Scale;
        AddClump(x, y, Range(40, 190), -Range(70, 210), Range(4, 9) * sizeScale);
    }

    void AddClump(float x, float y, float vx, float vy, float size)
    {
        ref var s = ref _pool[Count++];
        _splashes++;
        s = default;
        s.X = x;
        s.Y = y;
        s.Drift = vx * Scale;
        s.VY = vy * Scale;
        s.Depth = 1;
        s.Alpha = 1;
        s.Size = size;
        s.Life = Range(0.5f, 0.9f);
        s.Sprite = Sprite.SnowSoft;
        s.Motion = Motion.Puff;
    }

    void RemoveAt(int i)
    {
        switch (_pool[i].Motion)
        {
            case Motion.Falling: _falling--; break;
            case Motion.Settled or Motion.Raked: _settled--; break;
            default: _splashes--; break;
        }
        _pool[i] = _pool[--Count];
    }

    int Column(float x) => Math.Clamp((int)(x / PileColumnWidth), 0, _pile.Length - 1);

    void Deposit(float x, float size)
    {
        int c = Column(x), r = Math.Max(2, (int)(size * 0.9f / PileColumnWidth));
        for (int i = Math.Max(0, c - r); i <= Math.Min(_pile.Length - 1, c + r); i++)
        {
            float d = (i - c) / (float)r;
            float room = Math.Max(0, 1 - _pile[i] / DriftLimit(i));
            _pile[i] = Math.Min(MaxPile, _pile[i] + size * 0.16f * (1 - d * d) * room);
        }
        HasPile = true;
    }

    void DepositOnLedge(int ledge, float x, float size)
    {
        int c = Column(x), r = Math.Max(2, (int)(size * 0.9f / PileColumnWidth)), row = ledge * _columns;
        for (int i = Math.Max(0, c - r); i <= Math.Min(_columns - 1, c + r); i++)
        {
            float limit = LedgeLimit(ledge, i), d = (i - c) / (float)r;
            if (limit <= 0) continue;
            ref float depth = ref _ledgePile[row + i];
            depth = Math.Min(limit, depth + size * 0.16f * (1 - d * d) * Math.Max(0, 1 - depth / limit));
        }
        HasLedgeSnow = true;
    }

    /// <summary>Rounded off towards both ends, as snow on a wall is.</summary>
    float LedgeLimit(int ledge, int column)
    {
        float x = column * PileColumnWidth, end = Math.Min(x - _ledges[ledge].Left, _ledges[ledge].Right - x) / (18 * Scale);
        if (end <= 0) return 0;
        return MaxLedgePile * MathF.Sqrt(Math.Min(1, end)) * (0.72f + 0.2f * MathF.Sin(x / Scale * 0.027f + ledge) + 0.08f * MathF.Sin(x / Scale * 0.091f));
    }

    void UpdateLedges(float dt, Scene scene)
    {
        if (!HasLedgeSnow) return;
        bool growing = _weather == Weather.Snow && scene.Accumulate;
        float constant = (growing ? (_autoMelt ? 0.05f : 0) : 1.5f) * Scale * dt, share = (growing ? (_autoMelt ? 0.012f : 0) : 0.35f) * dt;
        float mix = Math.Min(0.25f, 1.2f * dt), deepest = 0;
        for (int l = 0; l < _ledgeCount; l++)
        {
            int row = l * _columns, first = Column(_ledges[l].Left), last = Column(_ledges[l].Right);
            float previous = 0;
            for (int i = first; i <= last; i++)
            {
                float h = _ledgePile[row + i], next = i < last ? _ledgePile[row + i + 1] : 0, around = (previous + next) * 0.5f;
                previous = h;
                h += (around - h) * mix;
                _ledgePile[row + i] = h = Math.Clamp(h - constant - h * share, 0, LedgeLimit(l, i));
                deepest = Math.Max(deepest, h);
            }
        }
        HasLedgeSnow = deepest > 0.01f;
    }

    /// <summary>Gently rolling ceiling, so even a blizzard leaves drifts rather than a flat slab.</summary>
    float DriftLimit(int column)
    {
        float x = column * PileColumnWidth / Scale;
        return (_autoMelt ? 20 : MaxPile / Scale) * Scale * (0.6f + 0.22f * MathF.Sin(x * 0.021f) + 0.12f * MathF.Sin(x * 0.053f + 1.7f) + 0.06f * MathF.Sin(x * 0.117f + 4));
    }

    void UpdatePile(float dt, Scene scene)
    {
        if (!HasPile) return;
        bool growing = _weather == Weather.Snow && scene.Accumulate;
        // Deep snow melts faster, so steady snowfall finds a natural balance.
        float constant = growing ? (_autoMelt ? 0.05f : 0) : 1.5f, share = growing ? (_autoMelt ? 0.012f : 0) : 0.35f;
        constant *= Scale * dt;
        share *= dt;
        float mix = Math.Min(0.25f, 1.2f * dt), deepest = 0;
        int last = _pile.Length - 1;
        for (int i = 0; i <= last; i++)
        {
            float around = (_pile[Math.Max(0, i - 1)] + _pile[Math.Min(last, i + 1)]) * 0.5f;
            float h = _pile[i] + (around - _pile[i]) * mix;
            h = Math.Max(0, h - constant - h * share);
            _pileScratch[i] = h;
            deepest = Math.Max(deepest, h);
        }
        (_pile, _pileScratch) = (_pileScratch, _pile);
        HasPile = deepest > 0;
    }

    // xorshift32: fast, allocation-free and repeatable in tests.
    float Next()
    {
        _rng ^= _rng << 13;
        _rng ^= _rng >> 17;
        _rng ^= _rng << 5;
        return (_rng >> 8) * (1f / (1 << 24));
    }

    float Range(float min, float max) => min + (max - min) * Next();
}
