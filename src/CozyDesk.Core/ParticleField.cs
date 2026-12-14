namespace CozyDesk.Core;

public enum Sprite : byte { SnowSoft, SnowFlake, SnowStar, Petal, PetalSplit, Maple, Oak, Rain, Splash, Firefly }
public enum Motion : byte { Falling, Settled, Splash, Puff, Raked }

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
    const float LitterBucket = 14f;
    const float FadeIn = 1.2f, FadeOut = 0.8f, MaxStep = 0.1f;

    readonly Particle[] _pool = new Particle[Capacity];
    float[] _pile = [], _pileScratch = [];
    int[] _litter = [];
    uint _rng;
    float _time, _spawnDebt;
    int _falling, _settled, _splashes;
    Weather _weather;
    bool _autoMelt = true;
    float _carried, _sweepTime, _puffDebt;

    public ParticleField(uint seed = 0x9E3779B9) => _rng = seed == 0 ? 1 : seed;

    public int Count { get; private set; }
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

    /// <summary>True while the tractor or the raker is crossing the screen.</summary>
    public bool Sweeping { get; private set; }
    public Sweeper Sweeper { get; private set; }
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
        HasPile = false;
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
        SweepX = 0;
        _carried = _sweepTime = _puffDebt = 0;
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

        int target = (int)MathF.Round(TargetCount(_weather, scene.Density, Width, Height, Scale) * Math.Clamp(intensity, 0, 1));
        float speed = (float)scene.FallSpeed * (0.4f + 0.6f * intensity);
        float sizeScale = (float)scene.Size * Scale;

        // Fewer wanted than alive: fade the surplus out rather than popping it.
        int active = 0;
        Array.Clear(_litter);
        for (int i = 0; i < Count; i++)
        {
            ref var p = ref _pool[i];
            if (p.Dying) continue;
            if (p.Motion == Motion.Settled) _litter[Bucket(p.X)]++;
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
                else if (Sweeping && p.X <= SweepX) Gather(ref p);
                return true;
            case Motion.Puff:
                p.VY += 520 * Scale * dt;
                p.X += p.Drift * dt;
                p.Y += p.VY * dt;
                p.Alpha = Math.Max(0, 1 - p.Age / p.Life);
                return p.Age < p.Life;
            case Motion.Raked:
                if (!Sweeping) return false;
                // Ride along in a heap at the rake's teeth, tumbling a little.
                float heap = Math.Min(30, 5 + _carried * 0.12f) * Scale, lean = p.Drift / (44 * Scale);
                p.X = SweepX + p.Drift;
                p.Y = Ground - p.VY * heap * (1 - lean * lean) - p.Size * 0.15f;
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

        bool rain = p.Sprite == Sprite.Rain, snow = p.Sprite <= Sprite.SnowStar;
        float sway = rain ? 0 : MathF.Sin(p.Phase) * p.Drift;
        float vx = WindSpeed * (0.45f + 0.55f * p.Depth) * (rain ? 6 : 1) + sway;
        p.X += vx * dt;
        p.Y += p.VY * speed * dt;
        p.Rotation = rain ? MathF.Atan2(-vx, p.VY * speed) : p.Rotation + p.Spin * dt;
        WrapX(ref p);

        bool lands = rain || scene.Accumulate;
        float surface = !lands ? Height + p.Size
            : snow ? Ground - _pile[Column(p.X)]
            : rain ? Ground
            : Ground - p.Size * 0.18f - Math.Min(_litter[Bucket(p.X)] * 1.5f, 15) * Scale;
        if (p.Y < surface) return true;
        if (p.Dying) return false;

        if (rain) { if (p.X >= 0 && p.X <= Width && _splashes < MaxSplashes && Count < Capacity) AddSplash(p.X, p.Depth, sizeScale); }
        else if (lands && snow) Deposit(p.X, p.Size);
        else if (lands && Count < Capacity)
        {
            if (_settled >= MaxSettled) RetireOldest();
            else Settle(p, surface);
        }

        // Recycle the same slot at the top, keeping the population steady.
        Init(ref p, sizeScale);
        p.Y = -p.Size - Next() * Height * 0.08f;
        p.Alpha = 1;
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

    void AddSplash(float x, float depth, float sizeScale)
    {
        ref var s = ref _pool[Count++];
        _splashes++;
        s = default;
        s.X = x;
        s.Y = Ground;
        s.Depth = depth;
        s.Alpha = 1;
        s.Size = Range(9, 17) * sizeScale;
        s.Life = Range(0.25f, 0.45f);
        s.Sprite = Sprite.Splash;
        s.Motion = Motion.Splash;
    }

    void Settle(Particle source, float y)
    {
        ref var s = ref _pool[Count++];
        _settled++;
        s = source;
        s.Y = y - Next() * 5 * Scale;
        s.Motion = Motion.Settled;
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
        p.Drift = Range(-8, 34) * Scale;
        p.VY = Next();
        _carried++;
    }

    void Sweep(float dt, float sizeScale)
    {
        bool tractor = Sweeper == Sweeper.Tractor;
        _sweepTime += dt;
        // The rake moves in strokes; the tractor just trundles.
        float speed = tractor ? 210 : 165 * (0.65f + 0.7f * MathF.Abs(MathF.Sin(_sweepTime * 4.2f)));
        float before = SweepX;
        SweepX += speed * Scale * dt;

        if (tractor && HasPile)
        {
            for (int i = Column(before - 30 * Scale), last = Column(SweepX); i <= last; i++)
            {
                if (i * PileColumnWidth >= before) _carried += _pile[i] * PileColumnWidth / (Scale * Scale);
                _pile[i] = 0;
            }
            if (SweepX < Width)
            {
                // Snow mounds up ahead of the blade and travels with it.
                float heap = Math.Min(MaxPile, (6 + MathF.Sqrt(_carried) * 0.28f) * Scale), reach = 40 * Scale;
                for (int i = Column(SweepX) + 1, last = Column(SweepX + reach); i <= last; i++)
                {
                    float along = (i * PileColumnWidth - SweepX) / reach;
                    _pile[i] = Math.Max(_pile[i], heap * (1 - along * along));
                }
                for (_puffDebt += 26 * dt; _puffDebt >= 1; _puffDebt--)
                    if (_splashes < MaxSplashes && Count < Capacity) AddPuff(sizeScale);
            }
        }
        // Finished once the machine itself has left the screen, taking its heap along.
        if (SweepX > Width + (SweeperArt.Blade + 4) * SweeperArt.PixelSize * Scale) Sweeping = false;
    }

    void AddPuff(float sizeScale)
    {
        ref var s = ref _pool[Count++];
        _splashes++;
        s = default;
        s.X = SweepX + Range(-4, 14) * Scale;
        s.Y = Ground - Range(6, 22) * Scale;
        s.Drift = Range(40, 190) * Scale;
        s.VY = -Range(70, 210) * Scale;
        s.Depth = 1;
        s.Alpha = 1;
        s.Size = Range(4, 9) * sizeScale;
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
