using CozyDesk.Core;

namespace CozyDesk.Engine;

/// <summary>Joins the <see cref="Troupe"/>, which decides where everyone is, to a window and a picture for each of them.</summary>
sealed class Companions : IDisposable
{
    /// <summary>What belongs to one companion besides its place in the troupe.</summary>
    sealed class Seat(uint seed)
    {
        public readonly PetWindow Window = new();
        public readonly IdleActs Acts = new(seed);
        public Pet? Pet;
        public CompanionKind Kind;
        public Pack? Pack;
        public uint[] Art = [], Scratch = [];
        public int Columns, Rows, Pixel;
        public bool Detailed;
        public float PettedAt = -1000, HoverUntil = -1, TrickAt = float.NaN, TrickFrom;
        public string? Trick;
        public float GrabX, GrabY;
        /// <summary>What the current picture was drawn from, so moving about does not mean drawing again.</summary>
        public (PetLook, IdleAct, int) Drawn;
    }

    readonly Troupe _troupe = new((uint)Environment.TickCount | 1);
    readonly Seat[] _seats = new Seat[Troupe.Max];
    readonly Random _random = new();
    IReadOnlyList<Pack> _packs = [];
    readonly List<(string, Talents, double)> _cast = [];
    readonly List<(CompanionKind Kind, Pack? Pack)> _looks = [];

    RectI _monitor;
    float _ground, _scale = 1, _body = 60, _tall = 66, _clock;
    bool _roam, _visible;
    Ledge[] _ledges = [];
    int _ledgeCount;

    /// <summary>Raised when someone is put down on the taskbar: the pack or kind, and the new 0..1 position.</summary>
    public Action<string, double>? Moved;
    public Action<string>? MenuAsked;
    public Action? Hooted;

    public FocusTimer Focus { get; } = new();
    public double Now { get; set; }

    public Companions()
    {
        for (int i = 0; i < _seats.Length; i++)
        {
            var seat = _seats[i] = new((uint)(Environment.TickCount + i * 7919) | 1);
            var w = seat.Window;
            w.Clicked = () => { if (seat.Pet is not null) { seat.PettedAt = _clock + 1; seat.HoverUntil = _clock + 12; } };
            w.Hovered = () => seat.HoverUntil = _clock + 9;
            w.Grabbed = () => { if (seat.Pet is { } p) { (seat.GrabX, seat.GrabY) = (p.X, p.Side == Side.Ceiling ? p.Y + _tall : p.Y); _troupe.Grab(p); } };
            w.Dragged = (dx, dy) => { if (seat.Pet is { } p) { _troupe.Carry(p, seat.GrabX + dx, seat.GrabY + dy, Stage()); Draw(seat, _last); } };
            w.Released = () =>
            {
                if (seat.Pet is not { } p) return;
                _troupe.Release(p, Stage());
                Moved?.Invoke(p.Id, Troupe.HomeOf(p, _monitor.Width, _body));
            };
            w.MenuAsked = () => { if (seat.Pet is { } p) MenuAsked?.Invoke(p.Id); };
        }
    }

    public bool Visible => _visible && _troupe.Pets.Count > 0;

    /// <summary>Middle of the first companion on the taskbar, in screen pixels from the left of its monitor, or NaN.</summary>
    public float GreetingSpot
    {
        get
        {
            if (Visible) foreach (var p in _troupe.Pets) if (!p.OnWindow && p.Side == Side.Floor && !p.Moving) return p.X;
            return float.NaN;
        }
    }

    /// <summary>Walking and leaping need a smooth picture; sitting about does not.</summary>
    public int StepsPerSecond => _troupe.Moving || Busy ? 30 : CompanionArt.TicksPerSecond;

    bool Busy
    {
        get
        {
            foreach (var s in _seats) if (s.Pet is not null && (s.Acts.Act == IdleAct.Chase || s.Trick is not null || s.Pack is { } k && k.Animation("idle").Fps > 12)) return true;
            return false;
        }
    }

    public void SetPacks(IReadOnlyList<Pack> packs) => _packs = packs;

    public void SetLedges(List<Ledge> ledges)
    {
        if (_ledges.Length < ledges.Count) _ledges = new Ledge[ledges.Count + 8];
        ledges.CopyTo(_ledges);
        _ledgeCount = ledges.Count;
    }

    public void Place(RectI monitor, int ground, float scale, Companion options)
    {
        bool elsewhere = monitor != _monitor || scale != _scale;
        (_monitor, _ground, _scale, _roam) = (monitor, ground - monitor.Top, scale, options.Roam);
        float size = (float)options.Size;
        bool detailed = options.Detailed && size >= CompanionArt.DetailedFrom;
        elsewhere |= _body != CompanionArt.Width * 3 * scale * size;
        (_body, _tall) = (CompanionArt.Width * 3 * scale * size, CompanionArt.Height * 3 * scale * size);

        _cast.Clear();
        _looks.Clear();
        foreach (var spot in options.Pets)
        {
            if (_cast.Count == Troupe.Max) break;
            if (Enum.TryParse<CompanionKind>(spot.Id, out var kind))
            {
                _cast.Add((spot.Id, Talents.Of(kind), spot.Position));
                _looks.Add((kind, null));
            }
            else if (_packs.FirstOrDefault(p => p.Type == PackType.Companion && p.PetId == spot.Id) is { } pack)
            {
                _cast.Add((spot.Id, pack.Talents, spot.Position));
                _looks.Add((CompanionKind.Cat, pack));
            }
        }
        _troupe.Cast(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_cast));

        for (int i = 0; i < _seats.Length; i++)
        {
            var seat = _seats[i];
            if (i >= _troupe.Pets.Count) { seat.Pet = null; seat.Window.Show(false); continue; }
            if (seat.Pet != _troupe.Pets[i]) (seat.PettedAt, seat.Trick, seat.TrickAt) = (-1000, null, float.NaN);
            (seat.Pet, seat.Kind, seat.Pack) = (_troupe.Pets[i], _looks[i].Kind, _looks[i].Pack);
            if (elsewhere) _troupe.SendHome(seat.Pet);
            // Detailed art keeps the size of each pixel and adds more of them; otherwise the pixels themselves grow.
            seat.Detailed = detailed && seat.Pack is null;
            seat.Pixel = Math.Max(1, (int)MathF.Round(3 * scale * (seat.Detailed ? 1 : size)));
            (int columns, int rows) = seat.Pack is { } k ? (k.Width, k.Height)
                : seat.Detailed ? ((int)MathF.Round(CompanionArt.Width * size), (int)MathF.Round(CompanionArt.Height * size)) : (CompanionArt.Width, CompanionArt.Height);
            seat.Drawn = default; // once a second at most, in case the settings changed the picture
            if (columns != seat.Columns || rows != seat.Rows)
                (seat.Columns, seat.Rows, seat.Art, seat.Scratch) = (columns, rows, new uint[columns * rows], new uint[columns * rows]);
            seat.Window.Show(_visible);
        }
    }

    public void Show(bool visible)
    {
        _visible = visible;
        foreach (var seat in _seats) seat.Window.Show(visible && seat.Pet is not null);
    }

    Stage Stage() => new()
    {
        Width = _monitor.Width, Ground = _ground, Scale = _scale, Body = _body, Tall = _tall, Roam = _roam,
        Raining = _last.Weather == Weather.Rain, Focus = Focus.State == FocusState.Working, Ledges = _ledges.AsSpan(0, _ledgeCount),
    };

    readonly record struct Mood(Weather Weather, bool Night, bool Antics);
    Mood _last = new(Weather.Fireflies, false, true);

    /// <summary>Moves everyone along by <paramref name="dt"/> seconds and redraws whatever changed.</summary>
    public void Tick(float dt, Weather weather, bool night, bool antics)
    {
        dt = Math.Clamp(dt, 0, 0.25f);
        _clock += dt * CompanionArt.TicksPerSecond;
        _last = new(weather, night, antics);
        _troupe.Update(dt, Stage());
        foreach (var seat in _seats) if (seat.Pet is not null) Draw(seat, _last);
    }

    /// <summary>Everyone jumps for joy; the break has begun.</summary>
    public void Celebrate()
    {
        foreach (var seat in _seats)
        {
            seat.PettedAt = _clock + 1;
            seat.Acts.Begin(IdleAct.Stretch, _clock);
        }
    }

    public void Suggest(Company what) => _troupe.Suggest(what, Stage());
    public int Count => _troupe.Pets.Count;

    /// <summary>Where each companion's head is, for confetti.</summary>
    public IEnumerable<(float X, float Y)> Heads() => Visible ? _troupe.Pets.Select(p => (p.X, p.Y - _tall * 0.7f)) : [];

    void Draw(Seat seat, Mood mood)
    {
        var pet = seat.Pet!;
        bool working = Focus.State == FocusState.Working, sheltered = _troupe.Company == Company.Huddle;
        float since = _clock - seat.PettedAt;
        bool petted = since is >= 0 and < 10;
        bool free = mood.Antics && pet.AtEase && !working && !petted && _troupe.Company == Company.None && pet.Side == Side.Floor;
        int minutes = Focus.State != FocusState.Off && _clock < seat.HoverUntil ? Focus.MinutesLeft(Now) : 0;

        seat.Acts.Update(_clock, seat.Kind, mood.Weather, DateTime.Now, !free && !(petted && seat.Acts.Act == IdleAct.Stretch));
        if (seat.Acts.HootNow) Hooted?.Invoke();
        var act = seat.Acts.Act;

        var pose = pet.Pose;
        float feetX = pet.X, feetY = pet.Y;
        bool right = pet.FacesRight;
        // A chase is an act rather than a walk: out after something drifting past, and back to the same spot.
        if (act == IdleAct.Chase)
        {
            var (along, up, turned) = seat.Acts.Path();
            bool outward = pet.X < _monitor.Width / 2f && !pet.OnWindow || pet.OnWindow && pet.FacesRight;
            float reach = pet.OnWindow ? 0.4f : 1;
            feetX = Math.Clamp(feetX + along * _body * reach * (outward ? 1 : -1), _body / 2, _monitor.Width - _body / 2);
            feetY -= up * _tall;
            right = turned == outward;
            if (along > 0.05f && along < 2.35f) pose = Pose.Walk;
        }
        else if (pose is Pose.Sit or Pose.Sleep && pet.Side == Side.Floor) right = false; // sitting pictures are drawn to face left

        if (seat.Pack is { } pack) DrawPack(seat, pack, pose, working, petted, free, minutes);
        else
        {
            // Legs move ten times a second and everything else more slowly; the window itself glides in between.
            float clock = MathF.Floor(_clock), stride = act == IdleAct.Chase ? _clock / 3 : pet.Stride;
            var look = new PetLook(seat.Kind, pose, mood.Weather, clock, seat.PettedAt)
            {
                Night = mood.Night, EyesShut = act == IdleAct.Yawn, Awake = working || sheltered, Stride = pose is Pose.Walk or Pose.Leap ? MathF.Floor(stride * 8) / 8 : 0,
                Prop = !working || pet.Side != Side.Floor ? Prop.None : Focus.Laptop ? Prop.Laptop : Prop.Book, Minutes = minutes,
            };
            // The clock matters only to a picture that breathes or blinks; a walking one depends on its stride alone.
            var key = (pose is Pose.Walk or Pose.Leap ? look with { Clock = 0 } : look, act, act == IdleAct.None ? 0 : (int)(seat.Acts.Progress * 60));
            if (key != seat.Drawn)
            {
                seat.Drawn = key;
                PetPainter.Compose(seat.Art, seat.Scratch, seat.Columns, seat.Rows, seat.Detailed, look);
                if (act != IdleAct.None && pose != Pose.Walk) seat.Acts.Draw(seat.Art, seat.Scratch, seat.Columns, seat.Rows, seat.Kind, mood.Weather);
            }
        }
        bool mirrored = seat.Pack is { FacesRight: true } ? !right : right;
        seat.Window.Present(seat.Art, seat.Columns, seat.Rows, seat.Pixel, _monitor.Left + (int)MathF.Round(feetX), _monitor.Top + (int)MathF.Round(feetY), mirrored, (int)pet.Side);
    }

    void DrawPack(Seat seat, Pack pack, Pose pose, bool working, bool petted, bool free, int minutes)
    {
        float seconds = _clock / CompanionArt.TicksPerSecond;
        if (float.IsNaN(seat.TrickAt)) seat.TrickAt = _clock + _random.Next(20, 60) * CompanionArt.TicksPerSecond;
        if (seat.Trick is null && free && pack.Tricks.Length > 0 && _clock > seat.TrickAt) (seat.Trick, seat.TrickFrom) = (pack.Tricks[_random.Next(pack.Tricks.Length)], seconds);
        if (seat.Trick is not null && (!free || seconds - seat.TrickFrom >= pack.Animation(seat.Trick).Seconds))
            (seat.Trick, seat.TrickAt) = (null, _clock + _random.Next(40, 150) * CompanionArt.TicksPerSecond);

        string name = seat.Trick ?? pose switch
        {
            Pose.Leap => pack.Animations.ContainsKey("jump") ? "jump" : "walk",
            Pose.Walk => "walk",
            Pose.Sleep => "sleep",
            _ => petted ? "happy" : working ? "focus" : "idle",
        };
        pack.Frames[pack.Animation(name).At(seat.Trick is null ? seconds : seconds - seat.TrickFrom)].CopyTo(seat.Art, 0);
        bool ownDesk = pack.Animations.ContainsKey("focus");
        PetPainter.Extras(seat.Art, seat.Columns, seat.Rows, new(CompanionKind.Cat, pose, Weather.Snow, _clock, seat.PettedAt)
        {
            Prop = working && !ownDesk && pose == Pose.Sit ? Focus.Laptop ? Prop.Laptop : Prop.Book : Prop.None, Minutes = minutes,
        }, petted && !pack.Animations.ContainsKey("happy"));
    }

    public void Dispose()
    {
        foreach (var seat in _seats) seat.Window.Dispose();
    }
}
