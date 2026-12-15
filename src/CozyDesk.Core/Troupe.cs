namespace CozyDesk.Core;

public enum Pose : byte { Sit, Walk, Leap, Sleep }
/// <summary>The edge of the screen a pet's feet are on. Only climbers leave the floor, always in this order going forwards.</summary>
public enum Side : byte { Floor, RightWall, Ceiling, LeftWall }
public enum Company : byte { None, Nap, Tag, Huddle, Fetch }

/// <summary>What a companion is able to do.</summary>
public readonly record struct Talents(bool Walks, bool Leaps, bool ClimbsWalls, bool Plays, float Pace)
{
    public static Talents Of(CompanionKind kind) => kind switch
    {
        CompanionKind.Cat => new(true, true, false, true, 80),
        CompanionKind.Fox => new(true, true, false, true, 90),
        CompanionKind.RedPanda => new(true, true, false, true, 55),
        CompanionKind.Squirrel => new(true, true, false, true, 115),
        CompanionKind.Frog => new(true, true, false, true, 70),
        CompanionKind.Owl => new(true, true, false, false, 45),
        CompanionKind.Gecko => new(true, false, true, false, 60),
        CompanionKind.Capybara => new(true, false, false, false, 30),
        _ => default, // a mug stays where it is put
    };
}

/// <summary>The desktop as the pets see it, in pixels from the corner of their screen.</summary>
public readonly ref struct Stage
{
    public float Width { get; init; }
    public float Ground { get; init; }
    public float Scale { get; init; }
    /// <summary>Width and height of a companion at 1×.</summary>
    public float Body { get; init; }
    public float Tall { get; init; }
    public bool Raining { get; init; }
    /// <summary>They may wander, climb windows and play together.</summary>
    public bool Roam { get; init; }
    /// <summary>A focus session is on, so everyone sits still.</summary>
    public bool Focus { get; init; }
    /// <summary>The user has been away for a while: everyone beds down.</summary>
    public bool Sleepy { get; init; }
    /// <summary>The <see cref="Ledge.Owner"/> of the window the first companion likes to sit on, or 0.</summary>
    public long Favourite { get; init; }
    public ReadOnlySpan<Ledge> Ledges { get; init; }
}

/// <summary>Who takes part, where they live and how large they are.</summary>
public readonly record struct Role(string Id, Talents Can, double Home, float Size = 1)
{
    public static implicit operator Role((string Id, Talents Can, double Home) r) => new(r.Id, r.Can, r.Home);
}

/// <summary>One companion on the taskbar, a window or, for the gecko, a wall.</summary>
public sealed class Pet
{
    public string Id { get; internal set; } = "";
    public Talents Can { get; internal set; }
    /// <summary>The point its feet touch.</summary>
    public float X { get; internal set; }
    public float Y { get; internal set; }
    public Side Side { get; internal set; }
    public Pose Pose { get; internal set; }
    public bool FacesRight { get; internal set; }
    public bool Held { get; internal set; }
    /// <summary>Multiplier, 1 to 4, and the width and height that follow from it.</summary>
    public float Size { get; internal set; } = 1;
    public float Body { get; internal set; }
    public float Tall { get; internal set; }
    /// <summary>Tucked in, because nobody is at the computer.</summary>
    public bool Blanket { get; internal set; }
    /// <summary>On a visit to a friend's screen, so not on this one.</summary>
    public bool Away { get; internal set; }
    /// <summary>Visiting from a friend's screen.</summary>
    public bool Guest { get; internal set; }
    public bool Airborne { get; internal set; }
    /// <summary>Counts up while moving, for the legs.</summary>
    public float Stride { get; internal set; }
    public bool OnWindow => _perch.Owner != 0;
    /// <summary>Nothing is going on, so a yawn or a stretch is welcome.</summary>
    public bool AtEase => Pose == Pose.Sit && !Held && !Airborne && !_walking;
    public bool Moving => _walking || Airborne || Held;

    internal float _home, _vx, _vy, _goal, _pace, _rest, _along;
    internal bool _walking, _placed, _leaving;
    internal float _stay;
    /// <summary>Where a jump is meant to end. Anything else is passed by, or it would land back where it started.</summary>
    internal Ledge _aim;
    internal Ledge _perch, _target;
}

/// <summary>
/// Moves up to three companions about: strolls, leaps onto windows, falls when a window goes away, and games between them.
/// Plain simulation with no drawing and no Windows calls, so every habit can be tested.
/// </summary>
public sealed class Troupe(uint seed = 0x9D2C5680)
{
    public const int Max = 3;
    const float Gravity = 1700;
    /// <summary>Residents and one guest.</summary>
    public const int Seats = Max + 1;

    readonly List<Pet> _pets = [];
    uint _rng = seed == 0 ? 1 : seed;
    bool _wasRaining;
    float _companyLeft, _untilCompany = 45;
    int _chaser, _tags;

    public IReadOnlyList<Pet> Pets => _pets;
    public Company Company { get; private set; }
    public bool Moving
    {
        get
        {
            foreach (var p in _pets) if (p.Moving && !p.Away) return true;
            return false;
        }
    }

    /// <summary>Sets who lives here. Anyone who was already here stays exactly where they are, and so does a guest.</summary>
    public void Cast(ReadOnlySpan<Role> wanted)
    {
        wanted = wanted[..Math.Min(Max, wanted.Length)];
        int residents = 0;
        foreach (var p in _pets) if (!p.Guest) residents++;
        bool same = wanted.Length == residents;
        for (int i = 0; same && i < wanted.Length; i++) same = _pets[i].Id == wanted[i].Id;
        if (!same)
        {
            var old = _pets.ToArray();
            _pets.Clear();
            foreach (var w in wanted)
            {
                string id = w.Id;
                _pets.Add(Array.Find(old, p => p.Id == id && !p.Guest) ?? new Pet { Id = id, _rest = Range(5, 20) });
            }
            foreach (var p in old) if (p.Guest) _pets.Add(p);
            EndCompany();
        }
        for (int i = 0; i < wanted.Length; i++) (_pets[i].Can, _pets[i]._home, _pets[i].Size) = (wanted[i].Can, (float)wanted[i].Home, wanted[i].Size);
    }

    /// <summary>Puts a pet back at its own spot on the taskbar, as when the screen or its size changes.</summary>
    public void SendHome(Pet p) { if (!p.Away && !p.Guest && !p._leaving) p._placed = false; }

    static float HomeX(Pet p, in Stage s) => p.Body / 2 + p._home * Math.Max(1, s.Width - p.Body);
    /// <summary>The 0 to 1 position to remember for where a pet stands now.</summary>
    public static double HomeOf(Pet p, float width, float body) => Math.Clamp((p.X - body / 2) / Math.Max(1, width - body), 0, 1);

    // ---------------------------------------------------------------- hands

    public void Grab(Pet p)
    {
        EndCompany();
        Stop(p);
        (p.Held, p.Airborne, p._perch, p.Side, p.Pose, p._aim) = (true, false, default, Side.Floor, Pose.Sit, default);
    }

    /// <param name="x">Where its feet should be.</param>
    public void Carry(Pet p, float x, float y, in Stage s)
    {
        if (MathF.Abs(x - p.X) > 1) p.FacesRight = x > p.X;
        p.X = Math.Clamp(x, p.Body / 2, Math.Max(p.Body / 2, s.Width - p.Body / 2));
        p.Y = s.Roam ? Math.Clamp(y, p.Tall * 0.5f, s.Ground) : s.Ground;
    }

    public void Release(Pet p, in Stage s)
    {
        p.Held = false;
        p._rest = Range(20, 60);
        float near = p.Body * 0.9f;
        if (p.Can.ClimbsWalls && s.Roam && p.Y < s.Ground - near)
        {
            // Sticky feet: let go of near an edge, it hangs on.
            if (p.Y < near + p.Tall) { (p.Side, p.Y) = (Side.Ceiling, 0); return; }
            if (p.X < near) { (p.Side, p.X) = (Side.LeftWall, 0); return; }
            if (p.X > s.Width - near) { (p.Side, p.X) = (Side.RightWall, s.Width); return; }
        }
        if (p.Y < s.Ground - 1) (p.Airborne, p._vx, p._vy) = (true, 0, 0);
    }

    // ---------------------------------------------------------------- time

    public void Update(float dt, in Stage s)
    {
        dt = Math.Clamp(dt, 0, 0.25f);
        foreach (var p in _pets) (p.Body, p.Tall) = (s.Body * p.Size, s.Tall * p.Size);
        Move(dt, s);
        foreach (var p in _pets) if (p.Airborne) p.Pose = Pose.Leap;
    }

    void Move(float dt, in Stage s)
    {
        foreach (var p in _pets)
        {
            if (!p._placed)
            {
                (p.X, p.Y, p.Side, p._perch, p.Airborne, p._placed) = (HomeX(p, s), s.Ground, Side.Floor, default, false, true);
                Stop(p);
            }
            if (p.Held || p.Away) continue;
            if (p.Airborne) Fall(p, dt, s);
            else Stand(p, s);
            if (p._walking && !p.Airborne) Walk(p, dt, s);
        }
        if (s.Sleepy != _asleep) BedOrBreakfast(s.Sleepy);
        if (s.Sleepy && !s.Focus)
        {
            foreach (var p in _pets)
                if (!p.Held && !p.Airborne && !p._leaving && !p.Away) { Stop(p); (p.Pose, p.Blanket) = (Pose.Sleep, true); }
            _wasRaining = s.Raining;
            return;
        }
        bool following = !s.Focus && _pets.Count > 0 && Follow(_pets[0], dt, s);
        TendGuests(dt, s);
        if (s.Focus || !s.Roam)
        {
            if (Company == Company.Fetch && !s.Focus) { PlayFetch(dt, s); return; }
            if (Company != Company.None) EndCompany();
            for (int i = following ? 1 : 0; i < _pets.Count; i++) if (_pets[i] is { Held: false, Airborne: false, Away: false, Guest: false, _leaving: false } p) GoHome(p, s);
            _wasRaining = s.Raining;
            return;
        }
        KeepCompany(dt, s);
        if (Company == Company.None)
            foreach (var p in _pets)
                if (p.AtEase && !p.Away && !p.Guest && (p._rest -= dt) < 0)
                {
                    if (following && p == _pets[0]) Pace(p, s);
                    else Wander(p, s);
                }
    }

    bool _asleep;
    /// <summary>Counts up each time everyone wakes, so they can be given a stretch.</summary>
    public int Mornings { get; private set; }

    void BedOrBreakfast(bool sleepy)
    {
        _asleep = sleepy;
        EndCompany();
        if (sleepy) return;
        foreach (var p in _pets) p.Blanket = false;
        Mornings++;
    }

    float _followWait;

    /// <summary>Keeps one companion on top of the window the user is working in. False when there is no such place.</summary>
    bool Follow(Pet p, float dt, in Stage s)
    {
        if (s.Favourite == 0 || !p.Can.Leaps || p.Held || p.Away || p._leaving) return false;
        int at = -1;
        for (int i = 0; i < s.Ledges.Length; i++)
            if (s.Ledges[i].Owner == s.Favourite && Fits(p, s.Ledges[i]) && (at < 0 || s.Ledges[i].Right - s.Ledges[i].Left > s.Ledges[at].Right - s.Ledges[at].Left)) at = i;
        if (at < 0) return false;
        if (p.Airborne || p._perch.Owner == s.Favourite) { _followWait = 0.5f; return true; }
        if (Company is Company.Fetch) return true;
        if ((_followWait -= dt) > 0) return true; // the window may still be on the move
        var l = s.Ledges[at];
        float near = Math.Clamp(p.X, l.Left - 260 * s.Scale, l.Right + 260 * s.Scale);
        if (p._walking && p._target.Owner == l.Owner && MathF.Abs(p._goal - near) < 4) return true;
        if (Company != Company.None) EndCompany();
        p._target = l;
        GoTo(p, near, 190, s);
        if (!p._walking) Leap(p, s);
        return true;
    }

    /// <summary>A few steps along the window, and no further.</summary>
    void Pace(Pet p, in Stage s)
    {
        p._rest = Range(12, 40);
        if (p._perch.Owner != 0) GoTo(p, Range(p._perch.Left + p.Body * 0.5f, p._perch.Right - p.Body * 0.5f), p.Can.Pace, s);
    }

    /// <summary>Keeps feet on whatever they stand on, and notices when it has gone.</summary>
    void Stand(Pet p, in Stage s)
    {
        if (p.Side != Side.Floor)
        {
            (p.X, p.Y) = p.Side switch { Side.RightWall => (s.Width, p.Y), Side.LeftWall => (0, p.Y), _ => (p.X, 0f) };
            return;
        }
        if (p._perch.Owner == 0)
        {
            // The taskbar can move or hide; small steps are followed, big ones are a fall or a lift.
            if (p.Y < s.Ground - 2) (p.Airborne, p._vx, p._vy) = (true, 0, 0);
            else p.Y = s.Ground;
            return;
        }
        foreach (var l in s.Ledges)
            if (l.Owner == p._perch.Owner && MathF.Abs(l.Y - p._perch.Y) <= 3 && p.X > l.Left - 4 && p.X < l.Right + 4
                && (MathF.Abs(l.Left - p._perch.Left) <= 3 || MathF.Abs(l.Right - p._perch.Right) <= 3))
            {
                p._perch = l;
                p.Y = l.Y;
                return;
            }
        // Dragged, minimized or covered: scramble.
        Stop(p);
        p._perch = default;
        (p.Airborne, p._vy, p._vx) = (true, -330 * s.Scale, (p.FacesRight ? 60 : -60) * s.Scale);
    }

    void Fall(Pet p, float dt, in Stage s)
    {
        p.Pose = Pose.Leap;
        float before = p.Y;
        p._vy = Math.Min(p._vy + Gravity * s.Scale * dt, 1500 * s.Scale);
        p.X = Math.Clamp(p.X + p._vx * dt, p.Body / 2, Math.Max(p.Body / 2, s.Width - p.Body / 2));
        p.Y += p._vy * dt;
        if (p._vy <= 0) return; // on the way up it passes in front of windows
        int best = -1;
        for (int i = 0; i < s.Ledges.Length; i++)
        {
            var l = s.Ledges[i];
            if (p._aim.Owner != 0 && l.Owner != p._aim.Owner && p.Y < p._aim.Y + 12 * s.Scale) continue;
            if (before <= l.Y + 1 && p.Y >= l.Y && p.X > l.Left && p.X < l.Right && Fits(p, l) && (best < 0 || l.Y < s.Ledges[best].Y)) best = i;
        }
        if (best >= 0 && p.Can.Walks) Land(p, s.Ledges[best].Y, s.Ledges[best]);
        else if (p.Y >= s.Ground) Land(p, s.Ground, default);
    }

    void Land(Pet p, float y, in Ledge perch)
    {
        (p.Y, p._perch, p.Airborne, p.Pose, p._vx, p._vy, p._aim) = (y, perch, false, Pose.Sit, 0, 0, default);
        p._rest = Math.Max(p._rest, Range(8, 25));
    }

    static bool Fits(Pet p, in Ledge l) => l.Right - l.Left > p.Body * 1.4f && l.Y > p.Tall * 1.1f;

    void Walk(Pet p, float dt, in Stage s)
    {
        float step = p._pace * s.Scale * dt;
        p.Stride += dt * Math.Clamp(p._pace / 50, 0.8f, 2.6f);
        p.Pose = Pose.Walk;
        if (p.Can.ClimbsWalls && p._perch.Owner == 0 && !p._leaving)
        {
            Crawl(p, step, s);
            return;
        }
        float left = p._goal - p.X;
        if (MathF.Abs(left) > 1) p.FacesRight = left > 0;
        if (MathF.Abs(left) > step)
        {
            p.X += MathF.Sign(left) * step;
            if (p._perch.Owner != 0 && (p.X < p._perch.Left || p.X > p._perch.Right))
            {
                // Over the edge on purpose: drop to whatever is below.
                p._perch = default;
                p._walking = false;
                (p.Airborne, p._vy, p._vx) = (true, -160 * s.Scale, (p.FacesRight ? 110 : -110) * s.Scale);
            }
            return;
        }
        p.X = p._goal;
        Stop(p);
        if (p._leaving) (p._leaving, p.Away) = (false, true);
        else if (p._target.Owner != 0) Leap(p, s);
    }

    /// <summary>Round the edge of the screen: along the floor, up the right wall, back across the top and down the left.</summary>
    static void Crawl(Pet p, float step, in Stage s)
    {
        float half = p.Body / 2, way = p.FacesRight ? 1 : -1;
        p._along -= step;
        switch (p.Side)
        {
            case Side.Floor:
                p.X += way * step;
                if (p.X > s.Width - half) (p.Side, p.X, p.Y) = (Side.RightWall, s.Width, s.Ground - half);
                else if (p.X < half) (p.Side, p.X, p.Y) = (Side.LeftWall, 0, s.Ground - half);
                break;
            case Side.RightWall:
                p.Y -= way * step;
                if (p.Y < half) (p.Side, p.X, p.Y) = (Side.Ceiling, s.Width - half, 0);
                else if (p.Y > s.Ground - half) (p.Side, p.X, p.Y) = (Side.Floor, s.Width - half, s.Ground);
                break;
            case Side.Ceiling:
                p.X -= way * step;
                if (p.X < half) (p.Side, p.X, p.Y) = (Side.LeftWall, 0, half);
                else if (p.X > s.Width - half) (p.Side, p.X, p.Y) = (Side.RightWall, s.Width, half);
                break;
            default:
                p.Y += way * step;
                if (p.Y > s.Ground - half) (p.Side, p.X, p.Y) = (Side.Floor, half, s.Ground);
                else if (p.Y < half) (p.Side, p.X, p.Y) = (Side.Ceiling, half, 0);
                break;
        }
        if (p._along <= 0) Stop(p);
    }

    static void Stop(Pet p)
    {
        p._walking = false;
        if (p.Pose is Pose.Walk or Pose.Leap) p.Pose = Pose.Sit;
    }

    static void GoTo(Pet p, float x, float pace, in Stage s)
    {
        p._goal = Math.Clamp(x, p.Body / 2, Math.Max(p.Body / 2, s.Width - p.Body / 2));
        p._pace = pace;
        p._walking = MathF.Abs(p._goal - p.X) > 2;
        if (!p._walking) return;
        p.FacesRight = p._goal > p.X;
        if (p.Can.ClimbsWalls) p._along = MathF.Abs(p._goal - p.X);
    }

    // ---------------------------------------------------------------- alone

    void Wander(Pet p, in Stage s)
    {
        p._rest = p.Can.ClimbsWalls ? Range(10, 32) : Range(18, 70);
        if (!p.Can.Walks) return;
        float pick = Next();
        if (p.Can.ClimbsWalls)
        {
            p.FacesRight = Next() < 0.5f;
            (p._along, p._pace, p._walking) = (Range(0.3f, 1.6f) * s.Width * 0.6f, p.Can.Pace, true);
            return;
        }
        if (p._perch.Owner != 0)
        {
            if (pick < 0.45f) GoTo(p, Range(p._perch.Left + p.Body * 0.5f, p._perch.Right - p.Body * 0.5f), p.Can.Pace, s);
            else if (pick < 0.7f && FindLeap(p, s)) { }
            else
            {
                // Down over the nearer end.
                bool right = p._perch.Right - p.X < p.X - p._perch.Left;
                if (right ? p._perch.Right > s.Width - p.Body : p._perch.Left < p.Body) right = !right;
                GoTo(p, right ? p._perch.Right + p.Body * 0.3f : p._perch.Left - p.Body * 0.3f, p.Can.Pace, s);
            }
            return;
        }
        if (pick < 0.5f && FindLeap(p, s)) return;
        GoTo(p, HomeX(p, s) + Range(-0.22f, 0.22f) * s.Width, p.Can.Pace, s);
    }

    /// <summary>Chooses a window to jump to and walks to where the jump begins.</summary>
    bool FindLeap(Pet p, in Stage s)
    {
        if (!p.Can.Leaps || s.Ledges.Length == 0) return false;
        int start = (int)(Next() * s.Ledges.Length);
        for (int i = 0; i < s.Ledges.Length; i++)
        {
            var l = s.Ledges[(start + i) % s.Ledges.Length];
            float rise = p.Y - l.Y;
            if (l.Owner == p._perch.Owner || !Fits(p, l) || rise > 560 * s.Scale || rise < -700 * s.Scale || MathF.Abs(rise) < 12 * s.Scale) continue;
            float from = Math.Clamp(p.X, l.Left - 120 * s.Scale, l.Right + 120 * s.Scale);
            if (p._perch.Owner != 0)
            {
                from = Math.Clamp(from, p._perch.Left + 2, p._perch.Right - 2);
                if (from < l.Left - 320 * s.Scale || from > l.Right + 320 * s.Scale) continue; // too far across
            }
            p._target = l;
            GoTo(p, from, p.Can.Pace * 1.3f, s);
            if (!p._walking) Leap(p, s);
            return true;
        }
        return false;
    }

    void Leap(Pet p, in Stage s)
    {
        var wanted = p._target;
        p._target = default;
        int found = -1;
        for (int i = 0; i < s.Ledges.Length; i++)
            if (s.Ledges[i].Owner == wanted.Owner && MathF.Abs(s.Ledges[i].Y - wanted.Y) < 4 && s.Ledges[i].Left < wanted.Right && s.Ledges[i].Right > wanted.Left) found = i;
        if (found < 0) return; // it moved while we were on our way
        var l = s.Ledges[found];
        float inset = Math.Min(p.Body * 0.6f, (l.Right - l.Left) / 2);
        float x = Math.Clamp(p.X + Range(-60, 60) * s.Scale, l.Left + inset, l.Right - inset);
        // Just enough height to clear the edge, then the time in the air decides how fast to go sideways.
        float g = Gravity * s.Scale, height = Math.Max(p.Y - l.Y, 0) + 46 * s.Scale, up = MathF.Sqrt(2 * height / g);
        float down = MathF.Sqrt(2 * (height + l.Y - p.Y) / g);
        (p.Airborne, p._vy, p._vx, p._aim) = (true, -g * up, (x - p.X) / (up + down), l);
        p._perch = default;
        if (MathF.Abs(x - p.X) > 4) p.FacesRight = x > p.X;
    }

    void GoHome(Pet p, in Stage s)
    {
        if (p.Pose == Pose.Sleep) p.Pose = Pose.Sit;
        p._target = default;
        if (s.Focus) { Stop(p); return; } // work wherever you happen to be
        if (p._perch.Owner != 0 || p.Side != Side.Floor)
        {
            (p._perch, p.Side) = (default, Side.Floor);
            p.X = Math.Clamp(p.X, p.Body / 2, Math.Max(p.Body / 2, s.Width - p.Body / 2));
            (p.Airborne, p._vx, p._vy, p._walking, p._aim) = (true, 0, 0, false, new(-1, 0, 0, s.Ground)); // all the way down
        }
        else if (MathF.Abs(p.X - HomeX(p, s)) > 3)
        {
            if (!p.Can.Walks) p.X = HomeX(p, s);
            else if (!p._walking || MathF.Abs(p._goal - HomeX(p, s)) > 1) GoTo(p, HomeX(p, s), p.Can.Pace * 1.3f, s);
        }
    }

    // ---------------------------------------------------------------- together

    void KeepCompany(float dt, in Stage s)
    {
        bool rainBegan = s.Raining && !_wasRaining;
        _wasRaining = s.Raining;
        if (Company == Company.Fetch) { PlayFetch(dt, s); return; }
        if (_pets.Count < 2) return;
        if (rainBegan && Company != Company.Huddle && Umbrella() is { } frog) Begin(Company.Huddle, frog, s);

        switch (Company)
        {
            case Company.None:
                if ((_untilCompany -= dt) > 0) return;
                _untilCompany = Range(15, 30); // not a good moment: ask again soon
                if (s.Raining && Umbrella() is { } shelter) { Begin(Company.Huddle, shelter, s); return; }
                if (Next() < 0.5f) StartNap(s);
                else StartTag(s);
                return;
            case Company.Huddle:
                if (!s.Raining || Umbrella() is null) EndCompany();
                return;
            case Company.Nap:
                bool settled = true;
                foreach (var p in _pets) settled &= !p.Moving || p.Away || p.Guest;
                if (settled) foreach (var p in _pets) if (OnTaskbar(p)) p.Pose = Pose.Sleep;
                if ((_companyLeft -= dt) < 0) EndCompany();
                return;
            case Company.Tag:
                PlayTag(dt, s);
                return;
        }
    }

    Pet? Umbrella()
    {
        foreach (var p in _pets) if (p.Id == nameof(CompanionKind.Frog) && OnTaskbar(p)) return p;
        return null;
    }

    static bool OnTaskbar(Pet p) => !p.Away && !p.Guest && !p._leaving && !p.Held && !p.Airborne && p._perch.Owner == 0 && p.Side == Side.Floor;

    /// <summary>Everyone who can walks over to <paramref name="middle"/> and settles on either side.</summary>
    void Begin(Company what, Pet middle, in Stage s)
    {
        Company = what;
        foreach (var p in _pets) if (p.Pose == Pose.Sleep) p.Pose = Pose.Sit;
        Stop(middle);
        middle._target = default;
        // With room on one side only, the second guest sits further along rather than off the screen.
        int placed = 0;
        foreach (var p in _pets)
        {
            if (p == middle || !p.Can.Walks || !OnTaskbar(p)) continue;
            p._target = default;
            float close = (middle.Body + p.Body) / 2 * (what == Company.Huddle ? 0.5f : 0.68f);
            float side = placed == 0 ? (p.X < middle.X ? -1 : 1) : _firstSide * -1;
            float x = middle.X + side * close;
            if (x < p.Body / 2 || x > s.Width - p.Body / 2) x = middle.X - side * close * (placed + 1);
            if (placed++ == 0) _firstSide = side;
            GoTo(p, x, p.Can.Pace * (what == Company.Huddle ? 1.6f : 1), s);
        }
    }

    float _firstSide = 1;

    void StartNap(in Stage s)
    {
        // Those who cannot or would rather not walk make the best pillows.
        Pet? pillow = null;
        int guests = 0;
        foreach (var p in _pets)
        {
            if (!OnTaskbar(p) || !p.AtEase) continue;
            if (pillow is null || p.Can.Pace < pillow.Can.Pace) pillow = p;
            if (p.Can.Walks) guests++;
        }
        if (pillow is null || guests - (pillow.Can.Walks ? 1 : 0) < 1) return;
        _companyLeft = Range(45, 90);
        Begin(Company.Nap, pillow, s);
    }

    void StartTag(in Stage s)
    {
        int first = -1, second = -1;
        for (int i = 0; i < _pets.Count; i++)
        {
            if (!_pets[i].Can.Plays || !OnTaskbar(_pets[i]) || !_pets[i].AtEase) continue;
            if (first < 0) first = i; else if (second < 0) second = i;
        }
        if (second < 0) return;
        (Company, _companyLeft, _tags) = (Company.Tag, 24, 0);
        _chaser = Next() < 0.5f ? first : second;
        _runner = _chaser == first ? second : first;
    }

    int _runner;

    void PlayTag(float dt, in Stage s)
    {
        _companyLeft -= dt;
        if (_companyLeft < 0 || _tags >= 3 || _runner >= _pets.Count || _chaser >= _pets.Count) { EndCompany(); return; }
        Pet it = _pets[_chaser], away = _pets[_runner];
        if (!OnTaskbar(it) || !OnTaskbar(away)) { EndCompany(); return; }
        float gap = MathF.Abs(it.X - away.X), body = (it.Body + away.Body) / 2;
        if (!away._walking)
        {
            // Run for the side with more room.
            bool right = away.X < s.Width / 2;
            GoTo(away, right ? Math.Min(s.Width, away.X + Range(0.25f, 0.45f) * s.Width) : Math.Max(0, away.X - Range(0.25f, 0.45f) * s.Width), 165, s);
        }
        GoTo(it, away.X, 205, s);
        if (gap > body * 0.55f) return;
        // Got you! Now you are it, and I run on.
        (_chaser, _runner) = (_runner, _chaser);
        _tags++;
        Stop(it);
        Stop(away);
        it.X += (it.X < away.X ? -1 : 1) * Math.Max(0, body * 0.62f - gap);
        GoTo(it, it.X < away.X ? it.X - 0.35f * s.Width : it.X + 0.35f * s.Width, 185, s);
    }

    /// <summary>Starts a game or a nap now, if they are able.</summary>
    public void Suggest(Company what, in Stage s)
    {
        if (Company != Company.None || _pets.Count < 2) return;
        if (what == Company.Nap) StartNap(s);
        else if (what == Company.Tag) StartTag(s);
    }

    // ---------------------------------------------------------------- fetch

    float _ball;
    bool _ballReady;

    /// <summary>Something to chase is at <paramref name="x"/>. Call again as it moves. False when nobody feels like it.</summary>
    public bool Fetch(float x, bool catchable)
    {
        (_ball, _ballReady) = (x, catchable);
        if (Company == Company.Fetch) return true;
        bool any = false;
        foreach (var p in _pets) any |= p.Can.Plays && OnTaskbar(p) && p.Pose != Pose.Sleep;
        if (!any || _asleep) return false;
        EndCompany();
        (Company, _companyLeft) = (Company.Fetch, 14);
        return true;
    }

    /// <summary>Whoever reached the ball first. Reading it clears it.</summary>
    public Pet? TakeCatcher()
    {
        var caught = _catcher;
        _catcher = null;
        return caught;
    }

    Pet? _catcher;

    public void StopFetch() { if (Company == Company.Fetch) EndCompany(); }

    void PlayFetch(float dt, in Stage s)
    {
        if ((_companyLeft -= dt) < 0) { EndCompany(); return; }
        foreach (var p in _pets)
        {
            if (!p.Can.Plays || !OnTaskbar(p)) continue;
            if (_ballReady && MathF.Abs(p.X - _ball) < p.Body * 0.5f)
            {
                _catcher = p;
                EndCompany();
                return;
            }
            GoTo(p, _ball, 215 + 12 * p.Can.Pace / 60, s);
        }
    }

    // ---------------------------------------------------------------- visits

    /// <summary>Someone who could go and see a friend: awake, on the taskbar and able to walk.</summary>
    public Pet? Traveller()
    {
        foreach (var p in _pets) if (p.Can.Walks && OnTaskbar(p) && Enum.TryParse<CompanionKind>(p.Id, out _)) return p;
        return null;
    }

    /// <summary>Walks off the nearer side of the screen, and is then <see cref="Pet.Away"/>.</summary>
    public void Depart(Pet p, in Stage s)
    {
        EndCompany();
        p._target = default;
        p._perch = default;
        bool right = p.X > s.Width / 2;
        (p._goal, p._pace, p._walking, p._leaving, p.FacesRight, p.Pose) = (right ? s.Width + p.Body : -p.Body, p.Can.Pace * 1.5f, true, true, right, Pose.Walk);
    }

    /// <summary>Back in from the side it left by.</summary>
    public void Return(Pet p, in Stage s)
    {
        if (!p.Away && !p._leaving) return;
        (p.Away, p._leaving, p.Y, p.Side, p._perch) = (false, false, s.Ground, Side.Floor, default);
        GoTo(p, HomeX(p, s), p.Can.Pace * 1.4f, s);
    }

    /// <summary>A friend's companion comes in from the side. False when there is already one here.</summary>
    /// <param name="sleepover">Stays until sent home, rather than for a minute or so.</param>
    public bool Welcome(CompanionKind kind, float size, in Stage s, bool sleepover = false)
    {
        foreach (var p in _pets) if (p.Guest) return false;
        var can = Talents.Of(kind);
        bool right = Next() < 0.5f;
        var guest = new Pet { Id = kind.ToString(), Can = can, Size = size, Guest = true, Body = s.Body * size, Tall = s.Tall * size, _placed = true, _stay = sleepover ? float.PositiveInfinity : Range(50, 90) };
        (guest.X, guest.Y) = (right ? s.Width + guest.Body : -guest.Body, s.Ground);
        _pets.Add(guest);
        // Go and stand next to somebody, or find a nice spot alone.
        float to = s.Width * (right ? 0.7f : 0.3f);
        foreach (var p in _pets) if (!p.Guest && OnTaskbar(p)) { to = p.X + (right ? 1 : -1) * (p.Body + guest.Body) * 0.55f; break; }
        GoTo(guest, to, Math.Max(55, can.Pace), s);
        return true;
    }

    public Pet? GuestHere => _pets.Find(p => p.Guest);

    /// <summary>The guest heads off home now, by the nearer side.</summary>
    public void SendGuestHome(in Stage s)
    {
        if (GuestHere is { } g && !g._leaving && !g.Away) Depart(g, s);
    }
    /// <summary>True once, when the guest has gone out of the door.</summary>
    public bool TakeGuestLeft()
    {
        bool left = _guestLeft;
        _guestLeft = false;
        return left;
    }

    bool _guestLeft;

    void TendGuests(float dt, in Stage s)
    {
        for (int i = _pets.Count - 1; i >= 0; i--)
        {
            var p = _pets[i];
            if (!p.Guest) continue;
            if (p.Away)
            {
                _pets.RemoveAt(i);
                _guestLeft = true;
            }
            else if (!p._leaving && !p.Held && !p.Airborne && !p._walking && (p._stay -= dt) < 0) Depart(p, s);
        }
    }

    void EndCompany()
    {
        Company = Company.None;
        _untilCompany = Range(70, 200);
        foreach (var p in _pets)
        {
            if (p.Pose == Pose.Sleep) p.Pose = Pose.Sit;
            if (p._leaving || p.Guest || p.Away) continue; // they have somewhere to be
            Stop(p);
            p._rest = Range(6, 40);
        }
    }

    float Next()
    {
        _rng ^= _rng << 13;
        _rng ^= _rng >> 17;
        _rng ^= _rng << 5;
        return (_rng >> 8) * (1f / (1 << 24));
    }

    float Range(float min, float max) => max <= min ? (min + max) / 2 : min + (max - min) * Next();
}
