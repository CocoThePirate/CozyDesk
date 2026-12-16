using System.Buffers.Binary;
using CozyDesk.Core;
using static CozyDesk.Engine.Native;

namespace CozyDesk.Engine;

/// <summary>
/// Playing together, on Windows: snowmen, throwing through the screen's edge, postcards, sleepovers and calling a pet home,
/// looking over at a friend's desk, and snowball fights. The rules are in <see cref="Together"/> and its neighbours in
/// CozyDesk.Core; this joins them to the overlay, the companions' windows and the mouse.
/// </summary>
sealed unsafe partial class EngineApp
{
    Together? _togetherField;
    Together Together => _togetherField ??= new(_link.Brain);
    readonly Snowmen _snowmen = new((uint)Environment.TickCount | 7);
    CozyPanel? _panel;
    LookoutWindow? _lookout;
    TossStrip? _aimStrip;
    POINT _aimFrom;
    (float Dx, float Dy)? _aim, _viewAim;
    (float X, float Y) _viewFrom;
    uint[] _band = [];
    readonly uint[][] _snowmenArt = [.. Enumerable.Range(0, Snowmen.Max).Select(_ => new uint[ObstacleArt.Width * ObstacleArt.Height])];
    readonly int[] _snowmenDrawn = new int[Snowmen.Max];
    int _bandVersion;
    bool _rolling, _wasFighting;
    double _lastLive;
    static readonly uint[] s_glow = Glow(), s_glowRight = Mirror(s_glow);

    /// <summary>Something is going on that needs the link looked at more than once a second.</summary>
    bool Live(double now) => _link.Open && (Together.Watching != 0 || Together.Role != FightRole.None || _link.Brain.Watched(now) || _ball.State != BallState.None);

    /// <summary>Called on every turn of the loop. Returns when it next needs a turn.</summary>
    double StepTogether(double now)
    {
        if (!Live(now)) return double.PositiveInfinity;
        if (now - _lastLive >= 0.04)
        {
            _lastLive = now;
            UpdateLink(now);
        }
        PresentLookout(now);
        return now + 0.05;
    }

    /// <summary>The newer letters and everything that follows from them, in <see cref="UpdateLink"/>.</summary>
    void TogetherNews(in News news, double now)
    {
        var home = _screens.Find(s => s.Home);
        switch (news.What)
        {
            case LinkNews.GuestRecalled:
                _companions.SendGuestHome();
                break;
            case LinkNews.TossArrives when home is not null && Active(home) && news.Letter.Bytes.Length >= 7:
                var b = news.Letter.Bytes;
                var kind = Enum.IsDefined((BallKind)b[0]) ? (BallKind)b[0] : BallKind.Snow;
                // It left their screen by one side, so it comes in by the other.
                _ball.Enter(kind, fromRight: b[1] == 0, b[2] / 255f, BinaryPrimitives.ReadInt16LittleEndian(b[3..]), BinaryPrimitives.ReadInt16LittleEndian(b[5..]),
                    home.Bounds.Width, home.Ground - home.Bounds.Top, home.Scale);
                _companions.Say(Emote.Surprise, everyone: true);
                break;
            case LinkNews.FightLetter:
                Together.Receive(news, _companions.Champion(), Arena(), FightWeather, now, LinkUp.Clock);
                UpdatePanel();
                break;
            case LinkNews.FocusInvite:
                _companions.Say(Emote.Mug);
                UpdatePanel();
                break;
            case LinkNews.FocusJoined:
                FocusFriends();
                _companions.Say(Emote.Wave, everyone: true);
                _tray.Notify("Focusing together", $"{news.From} is focusing with you.");
                break;
            case LinkNews.FocusLeft:
                FocusFriends();
                break;
        }
    }

    Weather FightWeather => _dry ? Weather.Snow : _scene.Weather;

    /// <summary>How long and tall a fight here can be, in art pixels: the taskbar's length, and most of the way up the screen.</summary>
    (float Width, float Ceiling) Arena()
    {
        if (_screens.Find(s => s.Home) is not { } s) return (300, 150);
        float cell = WorldView.PixelsPerCell(s.Bounds.Width, s.Scale);
        return (s.Bounds.Width / cell - 40, (s.Ground - s.Bounds.Top) / cell * 0.6f);
    }

    /// <summary>Once a second, and when something changes: describe this desktop if asked, and keep the corner buttons right.</summary>
    void TogetherTick(double now)
    {
        long clock = LinkUp.Clock;
        float dt = (float)Math.Clamp(now - _togetherAt, 0, 0.25);
        _togetherAt = now;
        Together.Update(now, dt, clock);
        if (Together.TakeNotice() is { } notice) _tray.Notify("Snowball fight", notice);
        _journal.Threw(Together.TakeThrows());
        if (Together.TakeResult() is { } result) _journal.Fought(result.Friend, result.Won);
        if (Together.ViewDue(now) && _screens.Find(s => s.Home) is { } home) _link.Brain.SendView(Describe(home), now, clock);
        if (Together.Role == FightRole.Guest && (_lookout is not { Open: true })) OpenLookout(Together.Opponent);
        bool fighting = Together.Role == FightRole.Host;
        if (fighting != _wasFighting)
        {
            _wasFighting = fighting;
            _companions.Hidden = fighting;
            if (fighting) _visitors.Clear();
        }
        UpdatePanel();
    }

    double _togetherAt;

    byte[] Describe(Screen s)
    {
        int left = s.Bounds.Left, top = s.Bounds.Top;
        var pets = _companions.Everyone().Select(p => p with { X = p.X - left, Y = p.Y - top }).ToList();
        return WorldView.Capture(_scene, !_dry, _night, s.Bounds.Width, s.Bounds.Height, s.Ground - top, s.Ground - top, null, s.Scale,
            s.Field.Pile, [], pets, _visitors.All, _snowmen.All).Encode();
    }

    // ---------------------------------------------------------------- the corner buttons

    void UpdatePanel()
    {
        var home = _screens.Find(s => s.Home);
        if (home is null || !_config.Link.Active || !Active(home))
        {
            _panel?.Hide();
            return;
        }
        _panel ??= new CozyPanel(() => new PetWindow());
        var brain = _link.Brain;
        var screen = (0 + home.Bounds.Left, home.Bounds.Top, home.Bounds.Width);
        int feet = home.Ground - (int)(8 * home.Scale);
        if (Together.Invitation is { Length: > 0 } who)
            _panel.Show($"{who} wants a snowball fight!", [("Join in", JoinFight), ("Not now", () => { Together.Decline(Now, LinkUp.Clock); UpdatePanel(); })], true, screen, feet, home.Scale);
        else if (Together.Role == FightRole.Asking)
            _panel.Show($"Asking {Together.OpponentName}...", [("Never mind", () => { Together.Surrender(Now, LinkUp.Clock); UpdatePanel(); })], true, screen, feet, home.Scale);
        else if (Together.Role is FightRole.Host or FightRole.Guest)
            _panel.Show($"Snowball fight with {Together.OpponentName}", [("White flag", () => Together.Surrender(Now, LinkUp.Clock))], true, screen, feet, home.Scale);
        else if (brain.Invitation(LinkUp.Clock) is { } focus && _companions.Focus.State == FocusState.Off)
            _panel.Show($"{focus.Name} is focusing for {focus.Minutes} min", [("Focus too", JoinFocus), ("Not now", () => { brain.DeclineFocus(); UpdatePanel(); })], true, screen, feet, home.Scale);
        else if (brain.PetIsAway && _companions.HasLeft && brain.Host != 0)
        {
            string pet = _companions.TravellerKind is { } k ? (k == CompanionKind.RedPanda ? "Red panda" : k.ToString()) : "Your pet";
            string host = brain.NameOf(brain.Host);
            bool newer = brain.Speaks2(brain.Host);
            var title = brain.OnSleepover ? $"{pet} is sleeping over at {host}'s" : $"{pet} is at {host}'s";
            if (newer) _panel.Show(title, [("Look over", () => OpenLookout(brain.Host)), ("Call back", () => { _link.Recall(Now); UpdatePanel(); })], _companions.TravellerWentRight, screen, feet, home.Scale);
            else _panel.Show(title, [], _companions.TravellerWentRight, screen, feet, home.Scale);
        }
        else _panel.Hide();
    }

    void JoinFight()
    {
        if (_companions.Champion() is { } mine) Together.Accept(mine, Arena(), FightWeather, Now, LinkUp.Clock);
        else Together.Decline(Now, LinkUp.Clock);
        UpdatePanel();
    }

    void StartFight(ulong friend)
    {
        if (_companions.Champion() is not { } mine) { _tray.Notify("Snowball fight", "Choose a companion first: they do the throwing."); return; }
        if (!Together.Challenge(friend, mine, Now, LinkUp.Clock)) _tray.Notify("Snowball fight", "Your friend needs the newest CozyDesk for that.");
        UpdatePanel();
    }

    /// <summary>The friend to do something with: the one whose pet is here, the one ours is visiting, or anyone newer.</summary>
    ulong Friend => _link.Brain.GuestFrom != 0 ? _link.Brain.GuestFrom : _link.Brain.Host != 0 ? _link.Brain.Host : _link.Brain.AnyNewer;

    // ---------------------------------------------------------------- looking over

    void OpenLookout(ulong friend)
    {
        if (friend == 0 || !_link.Brain.Speaks2(friend)) return;
        Together.StartWatching(friend);
        if (_lookout is { Open: true }) return;
        _lookout = new LookoutWindow($"{_link.Brain.NameOf(friend)}'s desk - CozyDesk")
        {
            Closed = () => { Together.StopWatching(); if (Together.Role == FightRole.Guest) Together.Surrender(Now, LinkUp.Clock); },
            Pressed = (x, y) => (_viewFrom, _viewAim) = ((x, y), (0, 0)),
            Dragged = (x, y) => _viewAim = (x - _viewFrom.X, _viewFrom.Y - y),
            Let = (x, y) =>
            {
                if (Together.Role == FightRole.Guest) Together.Throw(x - _viewFrom.X, _viewFrom.Y - y, Now, LinkUp.Clock);
                _viewAim = null;
            },
        };
        _nextPolicy = 0;
    }

    void PresentLookout(double now)
    {
        if (_lookout is not { Open: true } window) return;
        if (Together.Paint(now, 0.05f, now, Together.Role == FightRole.Guest ? _viewAim : null, out var pixels, out int w, out int h))
            window.Present(pixels, w, h);
    }

    // ---------------------------------------------------------------- on the overlay: snowmen, the fight and the portals

    /// <summary>Called for the home screen each frame, before it is drawn.</summary>
    void PicturesFor(Screen s, double now, float dt)
    {
        var o = s.Overlay!;
        o.Pictures.Clear();
        float cell = Math.Max(1, MathF.Round(3 * s.Scale)), ground = s.Ground - s.Bounds.Top;

        // Snowmen, made by whoever is sitting about when there is snow on the ground.
        bool snowing = _scene.Weather == Weather.Snow && _scene.Accumulate && _config.Enabled && Together.Role != FightRole.Host && s.Scene.Weather == Weather.Snow;
        float sweep = s.Field.Sweeping && !s.Field.SweepFlying ? s.Field.SweepX : float.NaN;
        _snowmen.Update(now, dt, snowing, _companions.Visible ? _companions.GreetingSpot : float.NaN, ground, 0, s.Bounds.Width, s.Scale, sweep);
        float rolling = _snowmen.RollingX;
        if (!float.IsNaN(rolling) && _ball.State == BallState.None) { _companions.Fetch(rolling, false); _rolling = true; }
        else if (_rolling) { _companions.StopFetch(); _rolling = false; }
        var men = _snowmen.All;
        for (int i = 0; i < men.Length; i++)
        {
            var m = men[i];
            var pixels = _snowmenArt[i];
            int version = HashCode.Combine(m.State == SnowmanState.Rolling, m.State is SnowmanState.Rolling or SnowmanState.Stacking ? (int)(m.Progress * 40) : 40, m.Look);
            if (version != _snowmenDrawn[i])
            {
                _snowmenDrawn[i] = version; // drawn again only when it has grown
                ObstacleArt.Snowman(pixels, m.State == SnowmanState.Rolling, m.State is SnowmanState.Rolling or SnowmanState.Stacking ? m.Progress : 1, m.Look);
            }
            o.Pictures.Add(new(Keys[i], pixels, ObstacleArt.Width, ObstacleArt.Height, version,
                MathF.Round(m.X - ObstacleArt.Width * cell / 2), MathF.Round(ground - ObstacleArt.Height * cell + cell), cell, Math.Clamp(m.Alpha, 0, 1)));
        }

        // A soft glow at each edge while something could be thrown through it.
        if (_ball.Portals && (_strip.Visible || _ball.State != BallState.None))
        {
            float tall = ground * 0.7f, wide = 18 * s.Scale;
            o.Pictures.Add(new("glowL", s_glow, 8, 64, 1, 0, ground - tall, wide / 8, 0.9f, true) { });
            o.Pictures.Add(new("glowR", s_glowRight, 8, 64, 1, s.Bounds.Width - wide, ground - tall, wide / 8, 0.9f, true));
        }

        // The day's pumpkins or hearts, and New Year confetti.
        var holiday = _config.Companion.Holidays && _config.Companion.Visible ? Holidays.On(DateTime.Now) : Holiday.None;
        if (holiday != Holiday.None || _holidayShown)
        {
            _holidayShown = holiday != Holiday.None;
            var heads = _companions.Heads().Select(h => (h.X, h.Y));
            o.Pictures.AddRange(_decor.Update(now, dt, holiday, _night, s.Bounds.Width, ground, s.Scale, heads));
            if (_decor.ConfettiNow) foreach (var (x, y) in _companions.Heads()) s.Field.Celebrate(x, y, 24);
        }

        // The fight, drawn in one piece over the taskbar.
        if (Together is { Role: FightRole.Host, Fight: { } fight })
        {
            float fcell = WorldView.PixelsPerCell(s.Bounds.Width, s.Scale);
            int w = (int)fight.Width + 24, h = (int)fight.Ceiling + 4;
            if (_band.Length != w * h) _band = new uint[w * h];
            else Array.Clear(_band);
            var aim = _aim is { } a ? (0, a.Dx, a.Dy) : ((int, float, float)?)null;
            FightPainter.Paint(_band, w, h, fight, 12, h - 3, now, ("You", Together.OpponentName), aim);
            float left = MathF.Round(s.Bounds.Width / 2f - w * fcell / 2), top = MathF.Round(ground - (h - 3) * fcell);
            o.Pictures.Add(new("fight", _band, w, h, ++_bandVersion, left, top, fcell));
            _fightRect = new RectI(s.Bounds.Left + (int)left, s.Bounds.Top + (int)top, s.Bounds.Left + (int)(left + w * fcell / 2), s.Bounds.Top + (int)ground);
            _fightCell = fcell;
        }
    }

    static readonly string[] Keys = ["snowman0", "snowman1", "snowman2"];
    bool _holidayShown;
    RectI _fightRect;
    float _fightCell = 3;

    static uint[] Glow()
    {
        var px = new uint[8 * 64];
        for (int y = 0; y < 64; y++)
            for (int x = 0; x < 8; x++)
            {
                float across = 1 - x / 8f, along = MathF.Sin(y / 63f * MathF.PI);
                px[y * 8 + x] = PixelCanvas.Colour(0xFFFFD9A0, across * across * along * 0.6f);
            }
        return px;
    }

    static uint[] Mirror(uint[] px)
    {
        var m = new uint[px.Length];
        for (int y = 0; y < 64; y++)
            for (int x = 0; x < 8; x++) m[y * 8 + x] = px[y * 8 + 7 - x];
        return m;
    }

    /// <summary>While a fight is on here, the near half of it takes the mouse for aiming.</summary>
    void UpdateAimStrip()
    {
        bool wanted = Together.Role == FightRole.Host && Together.Fight is { Phase: FightPhase.Playing or FightPhase.Countdown };
        if (!wanted && _aimStrip is null) return;
        _aimStrip ??= new TossStrip
        {
            Grabbed = (x, y) => { (_aimFrom.X, _aimFrom.Y) = (x, y); _aim = (0, 0); },
            LetGo = () =>
            {
                if (_aim is { } a) Together.Throw(a.Dx, a.Dy, Now, LinkUp.Clock);
                _aim = null;
            },
        };
        _aimStrip.Place(wanted, _fightRect);
        if (_aimStrip.Holding)
        {
            POINT p;
            GetCursorPos(&p);
            _aim = ((p.X - _aimFrom.X) / _fightCell, (_aimFrom.Y - p.Y) / _fightCell);
        }
    }

    // ---------------------------------------------------------------- throwing through the edge

    void Portals()
    {
        _ball.Portals = _link.Open && _link.Brain.AnyNewer != 0;
        if (_ball.TakeGone() is not { } gone) return;
        var body = new byte[7];
        (body[0], body[1], body[2]) = ((byte)gone.Kind, (byte)(gone.Right ? 1 : 0), (byte)(gone.Height * 255));
        BinaryPrimitives.WriteInt16LittleEndian(body.AsSpan(3), (short)Math.Clamp(gone.Vx, short.MinValue, short.MaxValue));
        BinaryPrimitives.WriteInt16LittleEndian(body.AsSpan(5), (short)Math.Clamp(gone.Vy, short.MinValue, short.MaxValue));
        // Off the right edge to the friend on that side of the ring, and off the left to the one on the other.
        _link.Brain.SendToss(body, Now, LinkUp.Clock, _link.Brain.Neighbour(gone.Right));
        _companions.StopFetch();
    }
}
