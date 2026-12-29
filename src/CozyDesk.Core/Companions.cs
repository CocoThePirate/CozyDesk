namespace CozyDesk.Core;

/// <summary>Where one companion, or a speech bubble, is shown: a small window that reports the mouse. Each system has its own.</summary>
public interface IPetView : IDisposable
{
    Action? Clicked { get; set; }
    Action? Grabbed { get; set; }
    Action? Released { get; set; }
    Action? MenuAsked { get; set; }
    Action? Hovered { get; set; }
    /// <summary>How far the mouse has moved since the press.</summary>
    Action<int, int>? Dragged { get; set; }
    /// <summary>0 (gone) to 255 (solid), for fading everything out together.</summary>
    byte Alpha { set; }
    /// <summary>Leaves the window out of screenshots, recordings and shared screens, where the system allows it.</summary>
    bool Secret { set; }
    void Show(bool visible);
    /// <summary>Puts a picture on the screen with its feet at a point, in the pixels the companions were placed in.</summary>
    /// <param name="turn">Quarter turns anticlockwise: which edge of the screen the feet are on.</param>
    void Present(ReadOnlySpan<uint> art, int columns, int rows, int pixel, int feetX, int feetY, bool mirrored, int turn);
}

/// <summary>Joins the <see cref="Troupe"/>, which decides where everyone is, to a window and a picture for each of them.</summary>
public sealed class Companions : IDisposable
{
    /// <summary>What belongs to one companion besides its place in the troupe.</summary>
    sealed class Seat(uint seed, IPetView window)
    {
        public readonly IPetView Window = window;
        public readonly IdleActs Acts = new(seed);
        public Pet? Pet;
        public CompanionKind Kind;
        public Pack? Pack;
        public uint[] Art = [], Scratch = [];
        public int Columns, Rows, Pixel;
        public bool Detailed;
        public float PettedAt = -1000, HoverUntil = -1, TrickAt = float.NaN, TrickFrom;
        public string? Trick;
        public IPetView? Bubble;
        public Emote Emote;
        public float EmoteAt = -100;
        /// <summary>A postcard shown over this one's head until then, in clock ticks.</summary>
        public Postcard Card;
        public string CardFrom = "";
        public float CardAt = -100, CardUntil = -100;
        public float GrabX, GrabY;
        /// <summary>What the current picture was drawn from, so moving about does not mean drawing again.</summary>
        public (PetLook, IdleAct, int) Drawn;
        /// <summary>Where it stood last time, for counting how far it has walked.</summary>
        public float LastX = float.NaN;
    }

    readonly Troupe _troupe = new((uint)Environment.TickCount | 1);
    readonly Seat[] _seats = new Seat[Troupe.Seats];
    readonly Random _random = new();
    IReadOnlyList<Pack> _packs = [];
    readonly List<Role> _cast = [];
    readonly uint[] _bubble = new uint[EmoteArt.Width * EmoteArt.Height];
    int _mornings;
    Companion _options = new();
    byte _alpha = 255;
    bool _secret;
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
    /// <summary>One of ours has caught something on its nose.</summary>
    public Action? Caught;
    /// <summary>One of ours has walked this many points: its kind or pack, and the distance.</summary>
    public Action<string, float>? Walked;

    /// <summary>Snow, petals, leaves or rain falling gently enough to try catching.</summary>
    public bool LightFall { get; set; }

    /// <summary>The day's hats, if holiday accents are on.</summary>
    public Holiday Holiday
    {
        get => _holiday;
        set
        {
            if (_holiday == value) return;
            _holiday = value;
            foreach (var seat in _seats) seat.Drawn = default;
        }
    }
    Holiday _holiday;

    public FocusTimer Focus { get; } = new();
    public double Now { get; set; }

    readonly Func<IPetView> _newView;

    /// <param name="newView">Makes a window for a companion or a speech bubble.</param>
    public Companions(Func<IPetView> newView)
    {
        _newView = newView;
        for (int i = 0; i < _seats.Length; i++)
        {
            var seat = _seats[i] = new((uint)(Environment.TickCount + i * 7919) | 1, newView());
            var w = seat.Window;
            w.Clicked = () =>
            {
                if (seat.Pet is null) return;
                (seat.PettedAt, seat.HoverUntil) = (_clock + 1, _clock + 12);
                if (!seat.Card.IsEmpty) (seat.CardAt, seat.CardUntil) = (_clock, _clock + 8 * CompanionArt.TicksPerSecond); // read it again
                else Say(seat, Emote.Heart);
            };
            w.Hovered = () => seat.HoverUntil = _clock + 9;
            w.Grabbed = () => { if (seat.Pet is { } p) { (seat.GrabX, seat.GrabY) = (p.X, p.Side == Side.Ceiling ? p.Y + p.Tall : p.Y); _troupe.Grab(p); } };
            w.Dragged = (dx, dy) => { if (seat.Pet is { } p) { _troupe.Carry(p, seat.GrabX + dx, seat.GrabY + dy, Stage()); Draw(seat, _last); } };
            w.Released = () =>
            {
                if (seat.Pet is not { } p) return;
                _troupe.Release(p, Stage());
                if (!p.Guest) Moved?.Invoke(p.Id, Troupe.HomeOf(p, _monitor.Width, p.Body));
            };
            w.MenuAsked = () => { if (seat.Pet is { } p) MenuAsked?.Invoke(p.Guest ? GuestPrefix + p.Id : p.Id); };
        }
    }

    /// <summary>What <see cref="MenuAsked"/> puts before a guest's name.</summary>
    public const string GuestPrefix = "guest:";

    public bool Visible => _visible && _troupe.Pets.Count > 0;

    /// <summary>Everyone steps out of sight, for a snowball fight drawn by the engine instead.</summary>
    public bool Hidden
    {
        get => _hidden;
        set { _hidden = value; Show(_visible); }
    }
    bool _hidden;

    /// <summary>Everyone here, in screen pixels, for describing this desktop to a friend.</summary>
    public IEnumerable<(CompanionKind Kind, float X, float Y, Pose Pose, bool Right, Side Side, float Size, bool Guest, bool Blanket)> Everyone()
    {
        if (!Visible) yield break;
        foreach (var seat in _seats)
            if (seat.Pet is { Away: false } p)
                yield return (seat.Pack is null ? seat.Kind : CompanionKind.Cat, _monitor.Left + p.X, _monitor.Top + p.Y, p.Pose, p.FacesRight, p.Side, p.Size, p.Guest, p.Blanket);
    }

    /// <summary>Who would go into a snowball fight from here: the first companion, as a kind and size.</summary>
    public (CompanionKind Kind, float Size)? Champion()
    {
        foreach (var seat in _seats) if (seat.Pet is { Guest: false, Away: false } p && seat.Pack is null) return (seat.Kind, p.Size);
        // Everyone is out: the one visiting the friend fights for us, over there.
        foreach (var seat in _seats) if (seat.Pet is { Guest: false } p && seat.Pack is null) return (seat.Kind, p.Size);
        return null;
    }

    /// <summary>The visiting companion, as a kind and size, for a fight with its owner.</summary>
    public (CompanionKind Kind, float Size)? Guest() => _troupe.GuestHere is { } g && Enum.TryParse<CompanionKind>(g.Id, out var kind) ? (kind, g.Size) : null;

    /// <summary>Shows a postcard over a companion: the guest, or the one who has just come home.</summary>
    public void ShowCard(bool guest, Postcard card, string from)
    {
        if (card.IsEmpty) return;
        foreach (var seat in _seats)
            if (seat.Pet is { } p && p.Guest == guest && (guest || p.Id == _traveller?.Id || _traveller is null))
            {
                (seat.Card, seat.CardFrom, seat.CardAt, seat.CardUntil) = (card, from, _clock + 3 * CompanionArt.TicksPerSecond, _clock + 13 * CompanionArt.TicksPerSecond);
                return;
            }
    }

    /// <summary>A milestone in a bubble: over the companion of that kind or pack, or the first one here.</summary>
    public void ShowNote(string? who, Postcard note)
    {
        if (note.IsEmpty || !_options.Emotes) return;
        Seat? chosen = null;
        foreach (var seat in _seats)
            if (seat.Pet is { Guest: false, Away: false, Blanket: false } p && (who is null || p.Id == who)) { chosen = seat; break; }
        if (chosen is null || !chosen.Card.IsEmpty && _clock < chosen.CardUntil) return; // a postcard is more important
        (chosen.Card, chosen.CardFrom, chosen.CardAt, chosen.CardUntil) = (note, "", _clock, _clock + 7 * CompanionArt.TicksPerSecond);
    }

    public void SendGuestHome() => _troupe.SendGuestHome(Stage());

    /// <summary>Middle of the first companion on the taskbar, in screen pixels from the left of its monitor, or NaN.</summary>
    public float GreetingSpot
    {
        get
        {
            if (Visible) foreach (var p in _troupe.Pets) if (!p.OnWindow && p.Side == Side.Floor && !p.Moving && !p.Away) return p.X;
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

    /// <param name="sameScreen">The stretch they live on has only grown or shrunk, as the Mac's Dock does: everyone stays put.</param>
    public void Place(RectI monitor, int ground, float scale, Companion options, bool sameScreen = false)
    {
        bool elsewhere = scale != _scale || !sameScreen && monitor != _monitor;
        (_monitor, _ground, _scale, _roam, _options) = (monitor, ground - monitor.Top, scale, options.Roam, options);
        (_body, _tall) = (CompanionArt.Width * 3 * scale, CompanionArt.Height * 3 * scale);

        _cast.Clear();
        _looks.Clear();
        foreach (var spot in options.Pets)
        {
            if (_cast.Count == Troupe.Max) break;
            if (Enum.TryParse<CompanionKind>(spot.Id, out var kind))
            {
                _cast.Add(new(spot.Id, Talents.Of(kind), spot.Position, (float)spot.Size));
                _looks.Add((kind, null));
            }
            else if (_packs.FirstOrDefault(p => p.Type == PackType.Companion && p.PetId == spot.Id) is { } pack)
            {
                _cast.Add(new(spot.Id, pack.Talents, spot.Position, (float)spot.Size));
                _looks.Add((CompanionKind.Cat, pack));
            }
        }
        _troupe.Cast(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_cast));

        for (int i = 0; i < _seats.Length; i++)
        {
            var seat = _seats[i];
            if (i >= _troupe.Pets.Count) { seat.Pet = null; seat.Window.Show(false); seat.Bubble?.Show(false); continue; }
            if (seat.Pet != _troupe.Pets[i]) (seat.PettedAt, seat.Trick, seat.TrickAt) = (-1000, null, float.NaN);
            var who = _troupe.Pets[i];
            (seat.Pet, seat.Kind, seat.Pack) = who.Guest ? (who, Enum.Parse<CompanionKind>(who.Id), null) : (who, _looks[i].Kind, _looks[i].Pack);
            float size = who.Size;
            bool detailed = options.Detailed && size >= CompanionArt.DetailedFrom;
            if (elsewhere) _troupe.SendHome(seat.Pet);
            // Detailed art keeps the size of each pixel and adds more of them; otherwise the pixels themselves grow.
            seat.Detailed = detailed && seat.Pack is null;
            seat.Pixel = Math.Max(1, (int)MathF.Round(3 * scale * (seat.Detailed ? 1 : size)));
            (int columns, int rows) = seat.Pack is { } k ? (k.Width, k.Height)
                : seat.Detailed ? ((int)MathF.Round(CompanionArt.Width * size), (int)MathF.Round(CompanionArt.Height * size)) : (CompanionArt.Width, CompanionArt.Height);
            seat.Drawn = default; // once a second at most, in case the settings changed the picture
            if (columns != seat.Columns || rows != seat.Rows)
                (seat.Columns, seat.Rows, seat.Art, seat.Scratch) = (columns, rows, new uint[columns * rows], new uint[columns * rows]);
            seat.Window.Show(_visible && !_hidden && !seat.Pet.Away);
        }
    }

    public void Show(bool visible)
    {
        _visible = visible;
        foreach (var seat in _seats)
        {
            seat.Window.Show(visible && !_hidden && seat.Pet is { Away: false });
            if (!visible || _hidden) seat.Bubble?.Show(false);
        }
    }

    /// <summary>0 to 255, for fading everyone out with the weather.</summary>
    public byte Alpha { set { _alpha = value; foreach (var s in _seats) { s.Window.Alpha = value; if (s.Bubble is { } b) b.Alpha = value; } } }

    /// <summary>Whether they are left out of recordings and shared screens.</summary>
    public bool Secret { set { _secret = value; foreach (var s in _seats) { s.Window.Secret = value; if (s.Bubble is { } b) b.Secret = value; } } }

    public bool Sleepy { get; set; }
    /// <summary>The window in use, as a ledge owner, for whoever likes to follow it.</summary>
    public long Favourite { get; set; }

    // ---------------------------------------------------------------- emotes

    void Say(Seat seat, Emote emote, float delay = 0)
    {
        if (_options.Emotes && seat.Pet is { Away: false, Blanket: false }) (seat.Emote, seat.EmoteAt) = (emote, _clock + delay * CompanionArt.TicksPerSecond);
    }

    /// <summary>One of them, or all of them one after another, reacts to something.</summary>
    public void Say(Emote emote, bool everyone = false)
    {
        float delay = 0;
        foreach (var seat in _seats)
        {
            if (seat.Pet is null || seat.Pet.Away || seat.Pet.Guest) continue;
            Say(seat, emote, delay);
            if (!everyone) return;
            delay += 0.35f;
        }
    }

    void DrawBubble(Seat seat, float feetX, float feetY)
    {
        int pixel = Math.Max(1, (int)MathF.Round(3 * _scale));
        bool upright = _visible && !_hidden && seat.Pet is { Side: Side.Floor, Away: false };
        // Just above the top of whoever is speaking, which for the low ones is not the top of their window.
        int first = 0;
        while (first < seat.Art.Length && seat.Art[first] >> 24 < 200) first++;
        float head = (seat.Rows - first / Math.Max(1, seat.Columns)) * seat.Pixel;

        if (!seat.Card.IsEmpty && _clock >= seat.CardAt && _clock < seat.CardUntil && upright)
        {
            var card = PostcardArt.Compose(seat.Card, seat.CardFrom, (_clock - seat.CardAt) / CompanionArt.TicksPerSecond, out int cw, out int ch);
            Bubble(seat).Present(card, cw, ch, pixel, _monitor.Left + (int)Math.Clamp(feetX, cw * pixel / 2f, _monitor.Width - cw * pixel / 2f),
                _monitor.Top + (int)Math.Max(ch * pixel, feetY - head - pixel), false, 0);
            return;
        }
        float age = (_clock - seat.EmoteAt) / CompanionArt.TicksPerSecond;
        bool talking = seat.Emote != Emote.None && age is >= 0 and < 2.6f && upright;
        if (!talking)
        {
            if (age >= 2.6f) seat.Emote = Emote.None;
            seat.Bubble?.Show(false);
            return;
        }
        EmoteArt.Compose(_bubble, seat.Emote, age);
        var bubble = Bubble(seat);
        float x = Math.Clamp(feetX, EmoteArt.Width * pixel / 2f, _monitor.Width - EmoteArt.Width * pixel / 2f);
        bubble.Present(_bubble, EmoteArt.Width, EmoteArt.Height, pixel, _monitor.Left + (int)x, _monitor.Top + (int)Math.Max(EmoteArt.Height * pixel, feetY - head - pixel), false, 0);
    }

    IPetView Bubble(Seat seat)
    {
        if (seat.Bubble is null)
        {
            seat.Bubble = _newView();
            (seat.Bubble.Alpha, seat.Bubble.Secret) = (_alpha, _secret);
        }
        seat.Bubble.Show(true);
        return seat.Bubble;
    }

    // ---------------------------------------------------------------- fetch and visits

    /// <summary>Something to chase is at this many pixels from the left of their screen.</summary>
    public bool Fetch(float x, bool catchable) => Visible && _troupe.Fetch(x, catchable);
    public void StopFetch() => _troupe.StopFetch();

    /// <summary>True once when somebody has caught it.</summary>
    public bool TakeCatch()
    {
        if (_troupe.TakeCatcher() is not { } p) return false;
        foreach (var seat in _seats)
            if (seat.Pet == p)
            {
                seat.PettedAt = _clock + 1;
                Say(seat, Emote.Heart);
            }
        return true;
    }

    /// <summary>Who could go to a friend's, and how large they are.</summary>
    public (CompanionKind Kind, float Size)? Traveller() => Visible && Focus.State != FocusState.Working && !Sleepy && _troupe.Traveller() is { } p ? (Enum.Parse<CompanionKind>(p.Id), p.Size) : null;

    Pet? _traveller;
    public void SendAway(CompanionKind kind)
    {
        _traveller = _troupe.Pets.FirstOrDefault(p => !p.Guest && p.Id == kind.ToString()) ?? _troupe.Traveller();
        if (_traveller is null) return;
        TravellerWentRight = _traveller.X > _monitor.Width / 2f;
        _troupe.Depart(_traveller, Stage());
    }

    /// <summary>Which side of the screen the traveller left by, for the buttons that wait there.</summary>
    public bool TravellerWentRight { get; private set; }
    /// <summary>The traveller's kind, while one is away.</summary>
    public CompanionKind? TravellerKind => _traveller is { } t && Enum.TryParse<CompanionKind>(t.Id, out var k) ? k : null;

    /// <summary>True once the traveller is off the screen.</summary>
    public bool HasLeft => _traveller is null or { Away: true };

    public void BringBack()
    {
        if (_traveller is not null) _troupe.Return(_traveller, Stage());
        _traveller = null;
    }

    /// <summary>A friend's companion comes in, and everyone says hello.</summary>
    public bool Welcome(CompanionKind kind, float size, bool sleepover = false)
    {
        if (!Visible || !_troupe.Welcome(kind, size, Stage(), sleepover)) return false;
        Place(_monitor, _monitor.Top + (int)_ground, _scale, _options); // find them a seat
        foreach (var seat in _seats) if (seat.Pet is { Guest: true }) Say(seat, Emote.Letter, 2.5f); else if (seat.Pet is not null) Say(seat, Emote.Wave, 4);
        return true;
    }

    public bool TakeGuestLeft() => _troupe.TakeGuestLeft();

    Stage Stage() => new()
    {
        Width = _monitor.Width, Ground = _ground, Scale = _scale, Body = _body, Tall = _tall, Roam = _roam,
        Raining = _last.Weather == Weather.Rain, Focus = Focus.State == FocusState.Working, Sleepy = Sleepy, Favourite = _options.Follow ? Favourite : 0, Ledges = _ledges.AsSpan(0, _ledgeCount),
    };

    readonly record struct Mood(Weather Weather, bool Night, bool Antics);
    Mood _last = new(Weather.Fireflies, false, true);

    /// <summary>Moves everyone along by <paramref name="dt"/> seconds and redraws whatever changed.</summary>
    public void Tick(float dt, Weather weather, bool night, bool antics)
    {
        dt = Math.Clamp(dt, 0, 0.25f);
        _clock += dt * CompanionArt.TicksPerSecond;
        _last = new(weather, night, antics);
        int here = _troupe.Pets.Count;
        _troupe.Update(dt, Stage());
        if (_troupe.Pets.Count != here) Place(_monitor, _monitor.Top + (int)_ground, _scale, _options); // a guest has gone home
        if (_troupe.Mornings != _mornings)
        {
            _mornings = _troupe.Mornings;
            foreach (var seat in _seats) seat.Acts.Begin(IdleAct.Stretch, _clock);
        }
        foreach (var seat in _seats)
        {
            if (seat.Pet is null) continue;
            var pet = seat.Pet;
            if (!pet.Guest && !pet.Away && pet.Moving && !pet.Held && !float.IsNaN(seat.LastX))
            {
                float moved = MathF.Abs(pet.X - seat.LastX) / Math.Max(0.5f, _scale);
                if (moved > 0 && moved < 400) Walked?.Invoke(pet.Id, moved); // a jump of hundreds is being carried or sent home, not walking
            }
            seat.LastX = pet.Away ? float.NaN : pet.X;
            seat.Window.Show(_visible && !_hidden && !seat.Pet.Away);
            if (!seat.Pet.Away) Draw(seat, _last);
            else seat.Bubble?.Show(false);
        }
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
    public IEnumerable<(float X, float Y)> Heads() => Visible ? _troupe.Pets.Where(p => !p.Away).Select(p => (p.X, p.Y - p.Tall * 0.7f)) : [];

    void Draw(Seat seat, Mood mood)
    {
        var pet = seat.Pet!;
        bool working = Focus.State == FocusState.Working, sheltered = _troupe.Company == Company.Huddle;
        float since = _clock - seat.PettedAt;
        bool petted = since is >= 0 and < 10;
        bool free = mood.Antics && pet.AtEase && !working && !petted && _troupe.Company == Company.None && (pet.Side == Side.Floor || seat.Kind == CompanionKind.Gecko && seat.Pack is null);
        int minutes = Focus.State != FocusState.Off && _clock < seat.HoverUntil ? Focus.MinutesLeft(Now) : 0;

        seat.Acts.Update(_clock, seat.Kind, mood.Weather, DateTime.Now, !free && !(petted && seat.Acts.Act == IdleAct.Stretch), LightFall && seat.Pack is null && !pet.Guest);
        if (seat.Acts.HootNow) Hooted?.Invoke();
        if (seat.Acts.CaughtNow)
        {
            Say(seat, mood.Weather == Weather.Snow ? Emote.Flake : Emote.Heart, 0.3f);
            Caught?.Invoke();
        }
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
            feetX = Math.Clamp(feetX + along * pet.Body * reach * (outward ? 1 : -1), pet.Body / 2, _monitor.Width - pet.Body / 2);
            feetY -= up * pet.Tall;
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
                Blanket = pet.Blanket, Postcard = pet.Guest && pose == Pose.Walk, NoHeart = _options.Emotes,
            };
            // The clock matters only to a picture that breathes or blinks; a walking one depends on its stride alone.
            var key = (pose is Pose.Walk or Pose.Leap ? look with { Clock = 0 } : look, act, act == IdleAct.None ? 0 : (int)(seat.Acts.Progress * 60));
            if (key != seat.Drawn)
            {
                seat.Drawn = key;
                Paint(seat.Art, seat.Scratch, seat.Columns, seat.Rows, seat.Detailed, look, act != IdleAct.None && pose != Pose.Walk ? seat.Acts : null, _holiday);
            }
        }
        bool mirrored = seat.Pack is { FacesRight: true } ? !right : right;
        seat.Window.Present(seat.Art, seat.Columns, seat.Rows, seat.Pixel, _monitor.Left + (int)MathF.Round(feetX), _monitor.Top + (int)MathF.Round(feetY), mirrored, (int)pet.Side);
        DrawBubble(seat, feetX, feetY);
    }

    /// <summary>
    /// One drawn companion: the pose, the day's hat, then whatever it is up to. The hat goes on before the act, so it bends
    /// and hops with the head, and a flake, note or leaf drawn above the head for the act is never taken for the top of it.
    /// </summary>
    public static void Paint(uint[] art, uint[] scratch, int columns, int rows, bool detailed, PetLook look, IdleActs? acts, Holiday holiday)
    {
        // The head is found on the companion alone, or the hat would hop onto a passing flake, a Z or the minutes.
        (int, int)? head = null;
        if (Holidays.HasHat(holiday))
        {
            PetPainter.Compose(art, scratch, columns, rows, detailed, look with { Bare = true });
            head = Holidays.Head(art, columns, rows);
        }
        PetPainter.Compose(art, scratch, columns, rows, detailed, look);
        Holidays.Dress(art, columns, rows, holiday, head);
        if (head is not null && look.Minutes > 0) PetPainter.Number(art, columns, rows, look.Minutes);
        acts?.Draw(art, scratch, columns, rows, look.Kind, look.Weather);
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
        var head = Holidays.HasHat(_holiday) ? Holidays.Head(seat.Art, seat.Columns, seat.Rows) : null;
        bool ownDesk = pack.Animations.ContainsKey("focus");
        PetPainter.Extras(seat.Art, seat.Columns, seat.Rows, new(CompanionKind.Cat, pose, Weather.Snow, _clock, seat.PettedAt)
        {
            Prop = working && !ownDesk && pose == Pose.Sit ? Focus.Laptop ? Prop.Laptop : Prop.Book : Prop.None, Minutes = minutes,
            Blanket = pose == Pose.Sleep && seat.Pet!.Blanket,
        }, petted && !_options.Emotes && !pack.Animations.ContainsKey("happy"));
        Holidays.Dress(seat.Art, seat.Columns, seat.Rows, _holiday, head);
        if (head is not null && minutes > 0) PetPainter.Number(seat.Art, seat.Columns, seat.Rows, minutes);
    }

    public void Dispose()
    {
        foreach (var seat in _seats) { seat.Window.Dispose(); seat.Bubble?.Dispose(); }
    }
}
