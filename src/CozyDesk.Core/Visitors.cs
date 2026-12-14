namespace CozyDesk.Core;

public struct Visitor
{
    public Animal Kind;
    /// <summary>Set when this one comes from a pack; the kind is then meaningless.</summary>
    public Pack? Pack;
    public byte Tint;
    public readonly bool Flies => Pack?.Flies ?? VisitorArt.Flies(Kind);
    /// <summary>Middle of the body for flyers, feet for walkers.</summary>
    public float X, Y;
    public bool FacesLeft;
    public int Frame;

    /// <summary>One of the user's flying companions, rather than a passer-by.</summary>
    public readonly bool IsFriend => Friend;

    internal float VX, VY, BaseY, Phase, Clock, Wait, GoalX, GoalY;
    internal bool Friend, Leaving, Greeted;
}

/// <summary>What the animals need to know about the screen they are on.</summary>
public readonly ref struct Habitat
{
    public float Width { get; init; }
    public float Ground { get; init; }
    public float Scale { get; init; }
    public Weather Weather { get; init; }
    /// <summary>The sky is dry and nothing is falling, so ordinary fair-weather animals come out.</summary>
    public bool Fair { get; init; }
    public bool Night { get; init; }
    /// <summary>Middle of the desk companion, or NaN when there is none.</summary>
    public float CompanionX { get; init; }
    /// <summary>The middle and radius of a space to keep out of, normally around the pointer. A radius of 0 means none.</summary>
    public (float X, float Y, float Radius) Hush { get; init; }
    /// <summary>Snow depth along the ground, to walk on top of.</summary>
    public ReadOnlySpan<float> Pile { get; init; }
}

/// <summary>
/// Seasonal animals that cross the screen now and then, and the flying companions, which keep to an area the user chose.
/// All storage is allocated up front. Scheduling uses the clock, so it carries on while nothing is being drawn.
/// </summary>
public sealed class Visitors(uint seed = 0x2545F491)
{
    public const int MaxGroup = 12, MaxFriends = 3;

    /// <summary>Visitor packs, which join in whenever their season comes round.</summary>
    public IReadOnlyList<Pack> Packs { get; set; } = [];

    readonly Visitor[] _all = new Visitor[MaxGroup + MaxFriends];
    uint _rng = seed == 0 ? 1 : seed;
    double _nextGroup = double.NaN;

    public int Count { get; private set; }
    /// <summary>Counts every group that has turned up.</summary>
    public int Arrivals { get; private set; }
    public ReadOnlySpan<Visitor> All => _all.AsSpan(0, Count);

    /// <summary>Whether there is anything to draw, or something is about to arrive.</summary>
    public bool Busy(double now)
    {
        return Count > 0 || now >= _nextGroup;
    }

    public void Clear() => Count = 0;

    /// <summary>Brings the next group right now.</summary>
    public void Summon() => _nextGroup = 0;

    static readonly Animal[] Friends = [Animal.Butterfly, Animal.Bee, Animal.Songbird];

    /// <summary>Fliers and walkers for each kind of weather.</summary>
    public static (Animal[] Fliers, Animal[] Walkers) Season(Weather weather, bool fair, bool night) => (fair, weather) switch
    {
        (true, _) => night ? ([Animal.Bat], [Animal.Hedgehog]) : ([Animal.Songbird, Animal.Butterfly], [Animal.Bunny, Animal.Duckling]),
        (_, Weather.Snow) => ([Animal.Songbird], [Animal.Penguin, Animal.Bunny]),
        (_, Weather.Sakura) => ([Animal.Butterfly, Animal.Songbird, Animal.Bee], [Animal.Bunny, Animal.Duckling]),
        (_, Weather.Autumn) => ([Animal.Goose, Animal.Songbird], [Animal.Squirrel, Animal.Hedgehog]),
        (_, Weather.Rain) => ([Animal.Dragonfly], [Animal.Froglet, Animal.Snail, Animal.Duckling]),
        _ => ([Animal.Bat], [Animal.Hedgehog]),
    };

    public void Update(double now, float dt, in Habitat h, SeasonalVisitors group, FlyingFriends friends, double friendSize)
    {
        if (double.IsNaN(_nextGroup)) _nextGroup = now + Range(30, 75); // not the moment the app opens
        if (!group.Enabled) RemoveWhere(friend: false);
        else if (now >= _nextGroup)
        {
            if (!HasGroup()) { Send(h, group); Arrivals++; }
            _nextGroup = now + group.Minutes * 60 * Range(0.6f, 1.4f);
        }

        for (int i = 0; i < MaxFriends; i++)
        {
            bool wanted = i switch { 0 => friends.Butterfly, 1 => friends.Bee, _ => friends.Bird };
            int here = FindFriend(Friends[i]);
            if (!wanted)
            {
                if (here >= 0) _all[here].Leaving = true;
            }
            else if (here >= 0) _all[here].Leaving = false;
            else if (Count < _all.Length) Invite(i, h, friends, friendSize);
        }

        for (int i = 0; i < Count;)
        {
            ref var v = ref _all[i];
            v.Clock += dt;
            bool stays = v.Friend ? Drift(ref v, dt, h, friends, friendSize) : v.Flies ? Fly(ref v, dt, h, group) : Walk(ref v, dt, h, group);
            if (stays) i++;
            else _all[i] = _all[--Count];
        }
    }

    /// <summary>The space an animal takes up, in screen pixels. Its pixels are as large as the companions'.</summary>
    public static (float W, float H) SizeOf(float scale, double size, Pack? pack = null) =>
        ((pack?.Width ?? VisitorSprites.Width) * 3 * scale * (float)size, (pack?.Height ?? VisitorSprites.Height) * 3 * scale * (float)size);

    // ---------------------------------------------------------------- groups

    bool HasGroup()
    {
        foreach (ref readonly var v in All) if (!v.Friend) return true;
        return false;
    }

    void RemoveWhere(bool friend)
    {
        for (int i = 0; i < Count;) if (_all[i].Friend == friend) _all[i] = _all[--Count]; else i++;
    }

    void Send(in Habitat h, SeasonalVisitors options)
    {
        var (fliers, walkers) = Season(h.Weather, h.Fair, h.Night);
        bool fly = Next() < 0.5f;
        var kinds = fly ? fliers : walkers;
        var season = h.Fair ? h.Night ? Weather.Fireflies : Weather.Sakura : h.Weather;
        int guests = 0;
        foreach (var k in Packs) if (Fits(k)) guests++;
        int choice = (int)(Next() * (kinds.Length + guests));
        Pack? pack = null;
        if (choice >= kinds.Length) foreach (var k in Packs) if (Fits(k) && choice-- == kinds.Length) { pack = k; break; }
        var kind = pack is null ? kinds[choice] : default;
        bool Fits(Pack k) => k.Flies == fly && (k.Seasons.Length == 0 || k.Seasons.Contains(season));
        // Anything from one up to the chosen size, leaning towards the larger end. Snails are not herd animals.
        int most = kind == Animal.Snail ? Math.Min(2, options.Group) : fly ? options.Group : Math.Min(options.Group, 7);
        int size = Math.Clamp((int)MathF.Ceiling(MathF.Sqrt(Next()) * most), 1, MaxGroup);
        bool left = Next() < 0.5f;
        var (w, height) = SizeOf(h.Scale, options.Size, pack);
        float speed = (pack?.Speed ?? Pace(kind)) * h.Scale * Range(0.9f, 1.15f), level = h.Ground * Range(0.12f, 0.45f);
        byte tint = (byte)(Next() * VisitorArt.Tints);
        bool mixed = kind is Animal.Butterfly or Animal.Bunny or Animal.Snail or Animal.Dragonfly;

        for (int i = 0; i < size && Count < _all.Length; i++)
        {
            ref var v = ref _all[Count++];
            v = default;
            v.Kind = kind;
            v.Pack = pack;
            v.Tint = mixed ? (byte)(Next() * VisitorArt.Tints) : kind == Animal.Songbird && h.Weather == Weather.Snow ? (byte)0 : tint;
            v.FacesLeft = left;
            v.VX = left ? -speed : speed;
            v.Phase = Next() * MathF.Tau;
            v.Clock = Next() * 2;
            float behind, aside = 0;
            if (!fly) behind = i * w * 0.78f;
            else if (pack is null && kind == Animal.Goose)
            {
                behind = (i + 1) / 2 * w * 0.95f; // a V, with a leader
                aside = (i % 2 == 0 ? 1 : -1) * ((i + 1) / 2) * height * 0.62f;
            }
            else
            {
                behind = i * w * 0.55f + Next() * w * 0.5f;
                aside = (Next() - 0.5f) * height * (1 + size * 0.45f);
            }
            v.X = left ? h.Width + w + behind : -w - behind;
            v.BaseY = fly ? Math.Clamp(level + aside, height * 0.6f, h.Ground - height) : h.Ground;
            v.Y = v.BaseY;
        }
    }

    /// <summary>Pixels a second at 100% scaling.</summary>
    static float Pace(Animal kind) => kind switch
    {
        Animal.Songbird => 130, Animal.Goose => 115, Animal.Butterfly => 62, Animal.Bee => 85, Animal.Dragonfly => 140, Animal.Bat => 120,
        Animal.Penguin => 42, Animal.Bunny => 78, Animal.Duckling => 46, Animal.Squirrel => 95, Animal.Hedgehog => 30, Animal.Snail => 11, _ => 60,
    };

    static bool Gone(in Visitor v, in Habitat h, float w) => v.VX < 0 ? v.X < -w : v.X > h.Width + w;

    bool Fly(ref Visitor v, float dt, in Habitat h, SeasonalVisitors options)
    {
        var (w, height) = SizeOf(h.Scale, options.Size, v.Pack);
        float t = v.Clock;
        if (v.Pack is { } pack)
        {
            v.X += v.VX * dt;
            v.Y = v.BaseY + MathF.Sin(t * 1.6f + v.Phase) * 0.22f * height;
            v.Frame = pack.Animation("walk").At(t);
            return !Gone(v, h, w);
        }
        v.X += v.VX * dt * (v.Kind == Animal.Dragonfly ? 0.4f + 1.2f * MathF.Max(0, MathF.Sin(t * 1.7f + v.Phase)) : 1);
        v.Y = v.BaseY + v.Kind switch
        {
            Animal.Butterfly or Animal.Bee => (MathF.Sin(t * 2.3f + v.Phase) * 0.34f + MathF.Sin(t * 5.1f + v.Phase * 2) * 0.16f) * height,
            Animal.Bat => (MathF.Sin(t * 2.9f + v.Phase) * 0.4f + MathF.Sin(t * 1.3f) * 0.5f) * height,
            Animal.Goose => MathF.Sin(t * 0.8f + v.Phase) * 0.08f * height,
            _ => MathF.Sin(t * 1.4f + v.Phase) * 0.22f * height,
        };
        v.Frame = WingFrame(v, t);
        return !Gone(v, h, w);
    }

    static int WingFrame(in Visitor v, float t)
    {
        float rate = v.Kind switch { Animal.Bee or Animal.Dragonfly => 22, Animal.Butterfly => 9, Animal.Goose => 8, Animal.Bat => 13, _ => 14 };
        // Songbirds flap in bursts and glide between them.
        if (v.Kind == Animal.Songbird && MathF.Sin(t * 1.9f + v.Phase) < -0.35f) return 1;
        return (int)(t * rate + v.Phase) & 3;
    }

    bool Walk(ref Visitor v, float dt, in Habitat h, SeasonalVisitors options)
    {
        var (w, _) = SizeOf(h.Scale, options.Size, v.Pack);
        bool hops = v.Pack is null && v.Kind is Animal.Bunny or Animal.Squirrel or Animal.Froglet;
        // Say hello to the companion on the way past. The snail has no time for that.
        if (!v.Greeted && !float.IsNaN(h.CompanionX) && (v.Pack is not null || v.Kind != Animal.Snail)
            && (v.VX > 0 ? v.X > h.CompanionX - w * 1.1f && v.X < h.CompanionX : v.X < h.CompanionX + w * 1.1f && v.X > h.CompanionX))
        {
            v.Greeted = true;
            v.Wait = Range(1.6f, 3.2f);
        }
        float cycle = hops ? 2.2f : 2.6f;
        if (v.Wait > 0)
        {
            v.Wait -= dt;
            v.Frame = v.Pack?.Animation("idle").At(v.Wait + 60) ?? 0;
            v.Clock -= dt; // carry on from the same step
        }
        else
        {
            float step = (v.Clock * cycle + v.Phase) % 1;
            // Hoppers cover ground only while in the air; frogs also sit and think.
            bool resting = hops && step > (v.Kind == Animal.Froglet ? 0.5f : 0.72f);
            v.Frame = v.Kind == Animal.Snail ? (int)(v.Clock * 2) & 3 : hops ? resting ? 0 : 1 + (int)(step / 0.72f * 3) % 3 : (int)(step * 4) & 3;
            if (v.Pack is { } pack) v.Frame = pack.Animation("walk").At(v.Clock);
            if (!resting) v.X += v.VX * dt * (hops ? 1.35f : 1);
        }
        float depth = 0;
        int column = (int)(v.X / ParticleField.PileColumnWidth);
        if ((uint)column < (uint)h.Pile.Length) depth = h.Pile[column];
        float surface = h.Ground - Math.Max(0, depth - 3 * h.Scale);
        v.Y += (surface - v.Y) * Math.Min(1, 8 * dt);
        return !Gone(v, h, w);
    }

    // ---------------------------------------------------------------- flying companions

    int FindFriend(Animal kind)
    {
        for (int i = 0; i < Count; i++) if (_all[i].Friend && _all[i].Kind == kind) return i;
        return -1;
    }

    void Invite(int which, in Habitat h, FlyingFriends options, double size)
    {
        ref var v = ref _all[Count++];
        v = default;
        v.Friend = true;
        v.Kind = Friends[which];
        v.Tint = (byte)(v.Kind == Animal.Songbird ? 1 : Next() * VisitorArt.Tints);
        v.Phase = Next() * MathF.Tau;
        var (w, _) = SizeOf(h.Scale, size);
        // In from whichever side is nearer.
        v.X = options.AreaX < 0.5 ? -w : h.Width + w;
        v.Y = h.Ground * (float)options.AreaY;
        PickGoal(ref v, h, options, size);
    }

    /// <summary>The chosen area in screen pixels: left, top, right, bottom.</summary>
    public static (float L, float T, float R, float B) Area(in Habitat h, FlyingFriends options)
    {
        float halfW = h.Width * (float)options.AreaSize / 2, halfH = h.Ground * (float)options.AreaSize / 2;
        float x = h.Width * (float)options.AreaX, y = h.Ground * (float)options.AreaY;
        return (Math.Max(0, x - halfW), Math.Max(0, y - halfH), Math.Min(h.Width, x + halfW), Math.Min(h.Ground, y + halfH));
    }

    void PickGoal(ref Visitor v, in Habitat h, FlyingFriends options, double size)
    {
        var (l, t, r, b) = Area(h, options);
        var (w, height) = SizeOf(h.Scale, size);
        (v.GoalX, v.GoalY) = (Inside(l + w / 2, r - w / 2), Inside(t + height / 2, b - height / 2));
        v.Wait = v.Kind switch { Animal.Bee => Range(1, 3), Animal.Butterfly => Range(1.5f, 4), _ => Range(2.5f, 6) };
        float Inside(float low, float high) => high <= low ? (low + high) / 2 : Range(low, high);
    }

    bool Drift(ref Visitor v, float dt, in Habitat h, FlyingFriends options, double size)
    {
        var (w, height) = SizeOf(h.Scale, size);
        float top = v.Kind switch { Animal.Butterfly => 70, Animal.Bee => 110, _ => 150 } * h.Scale;
        if (v.Leaving) (v.GoalX, v.GoalY, v.Wait) = (v.X < h.Width / 2 ? -3 * w : h.Width + 3 * w, v.Y, 1);
        else
        {
            var (l, t, r, b) = Area(h, options);
            bool outside = v.GoalX < l || v.GoalX > r || v.GoalY < t || v.GoalY > b; // the user moved the area
            if ((v.Wait -= dt) < 0 || outside) PickGoal(ref v, h, options, size);
        }

        // Steer towards the goal, slowing on arrival, so paths curve instead of zig-zagging.
        float dx = v.GoalX - v.X, dy = v.GoalY - v.Y, far = MathF.Sqrt(dx * dx + dy * dy) + 0.001f;
        float pace = Math.Min(top, far * 1.6f), turn = Math.Min(1, (v.Kind == Animal.Bee ? 3.2f : 1.7f) * dt);
        v.VX += (dx / far * pace - v.VX) * turn;
        v.VY += (dy / far * pace - v.VY) * turn;
        if (h.Hush.Radius > 0)
        {
            float ax = v.X - h.Hush.X, ay = v.Y - h.Hush.Y, near = h.Hush.Radius + w * 0.7f, away = MathF.Sqrt(ax * ax + ay * ay) + 0.001f;
            if (away < near)
            {
                float push = (near - away) / near * 900 * h.Scale * dt;
                (v.VX, v.VY) = (v.VX + ax / away * push, v.VY + ay / away * push);
            }
        }
        float flutter = v.Kind switch { Animal.Butterfly => 34, Animal.Bee => 20, _ => 9 } * h.Scale;
        float rate = v.Kind == Animal.Bee ? 6.5f : 3.4f, climb = v.VY + MathF.Cos(v.Clock * rate + v.Phase) * flutter;
        v.X += v.VX * dt;
        v.Y = Math.Clamp(v.Y + climb * dt, height / 2, h.Ground - height / 2);
        if (MathF.Abs(v.VX) > 9 * h.Scale) v.FacesLeft = v.VX < 0;
        // Small birds have to work to stay in one spot, so this one never glides.
        v.Frame = v.Kind == Animal.Songbird ? (int)(v.Clock * 13) & 3 : WingFrame(v, v.Clock);
        return !v.Leaving || (v.X > -2 * w && v.X < h.Width + 2 * w);
    }

    float Next()
    {
        _rng ^= _rng << 13;
        _rng ^= _rng >> 17;
        _rng ^= _rng << 5;
        return (_rng >> 8) * (1f / (1 << 24));
    }

    float Range(float min, float max) => min + (max - min) * Next();
}
