using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using CozyDesk.Core;
using static CozyDesk.Mac.Mac;

namespace CozyDesk.Mac;

/// <summary>
/// The Mac engine: the same simulation, companions, visitors and rules as on Windows, driven by one timer on the main
/// thread. Each screen works in its own pixels from its top-left, so everything is the size it is on Windows at that scale.
/// </summary>
sealed unsafe partial class App
{
    const double PolicyInterval = 1, SaveDelay = 0.6, ReleaseGraphicsAfter = 15;
    /// <summary>The Dock's ends are rounded, so nothing rests on the last few points.</summary>
    const float Corner = 12;

    sealed class Screen(Display display)
    {
        public Display Display = display;
        public string Id => Display.Id;
        public float Scale => Display.Scale;
        public int Width => (int)Math.Round(Display.Frame.W * Scale);
        public int Height => (int)Math.Round(Display.Frame.H * Scale);
        public Scene Scene = new();
        public bool Same = true, Home, Fullscreen;
        public readonly ParticleField Field = new((uint)Environment.TickCount | 1);
        public Overlay? Overlay;
        public Dock.Place Dock;
        public bool Placed;
        /// <summary>Where the companions walk, in pixels: the top of the Dock, or the bottom of the screen.</summary>
        public float Ground => Dock.AtBottom ? (float)(Display.Frame.H - Dock.Height) * Scale : Height;
        /// <summary>The stretch they walk along: the Dock, or the whole width.</summary>
        public (float Left, float Right) Span => Dock.AtBottom ? (Dock.Left * Scale, Dock.Right * Scale) : (0, Width);
    }

    public static App Instance { get; private set; } = null!;

    readonly ConfigStore _store = ConfigStore.Default();
    readonly Companions _companions = new(() => new PetWindow());
    readonly Soundscape _soundscape = new();
    readonly Ramp _ramp = new();
    readonly List<Screen> _screens = [];
    readonly SkyWatch _sky = new();
    readonly WindowScout _scout = new();
    readonly List<Ledge> _ledges = [], _petLedges = [];
    readonly LinkUp _link = new();
    readonly Ball _ball = new();
    readonly Visitors _visitors = new((uint)Environment.TickCount | 1);
    readonly Journal _journal;
    readonly HolidayDecor _decor = new((uint)Environment.TickCount);
    TossStrip? _strip;
    bool _playMode, _wasBlizzard, _wasAudible;
    int _arrivals;
    double _nextNote, _nextCup;

    CozyConfig _config;
    Scene _scene = new();
    bool _dry, _night, _ledgesInUse, _snowOnLedges, _hotkeyOk;
    List<Pack> _packs = [];
    Pack? _particles;
    double _lastCritter;
    string _local = "", _state = "", _tip = "";
    Graphics? _graphics;
    bool _noGpu;
    PauseReason _pause;
    double _nextFrame, _nextPolicy, _nextCritter, _saveAt = double.PositiveInfinity, _hiddenSince, _lastFrame, _graphicsRetryAt;
    int _frames;
    double _fps, _cpuPercent, _statAt, _drawing;
    TimeSpan _statCpu;
    nint _timer;
    string? _askedAbout;

    static readonly Stopwatch Clock = Stopwatch.StartNew();
    static double Now => Clock.Elapsed.TotalSeconds;

    public CozyConfig Config => _config;

    public App()
    {
        Instance = this;
        _config = _store.Load();
        _journal = new(_store.Directory);
        _companions.Caught = _journal.Caught;
        _companions.Walked = _journal.Walked;
        _companions.Moved = (id, x) =>
        {
            if (_config.Companion.Pets.Find(p => p.Id == id) is not { } pet) return;
            pet.Position = x;
            Changed();
        };
        _companions.MenuAsked = id => _askedAbout = id; // shown from the loop, not from inside the click
        _companions.Hooted = _soundscape.Hoot;
        Shortcut.Pressed = () => { _config.Enabled = !_config.Enabled; Changed(); };
        Menus.Fill = menu => Menus.Build(menu, _config, _scene, _playMode);
        Menus.Chosen = Choose;
    }

    public void Start()
    {
        Menus.Create();
        LoadPacks();
        _hotkeyOk = Shortcut.Take(_config.Hotkey);
        if (_config.StartWithWindows) MacState.OpenAtLogin(true);
        FindScreens();
        UpdatePolicy();
        if (!_hotkeyOk) MacState.Notify("Shortcut unavailable", $"{Shortcut.Symbols(_config.Hotkey)} is used by another app. Pick a different one in CozyDesk settings.");

        // Watch for screens being plugged in, moved or rearranged.
        nint centre = Send(Class("NSNotificationCenter"), Sel("defaultCenter"));
        nint watcher = New(MakeClass("CozyScreenWatcher", "NSObject", ("screensChanged:", (nint)(delegate* unmanaged<nint, nint, nint, void>)&OnScreens, "v@:@")));
        Send(centre, Sel("addObserver:selector:name:object:"), watcher, Sel("screensChanged:"), Text("NSApplicationDidChangeScreenParametersNotification"), 0);

        _timer = CFRunLoopTimerCreate(0, CFAbsoluteTimeGetCurrent() + 0.05, 1e6, 0, 0, &OnTimer, 0);
        // This has to be the system's own constant; the same text in another string is taken for a different mode.
        CFRunLoopAddTimer(CFRunLoopGetMain(), _timer, Constant(CF, "kCFRunLoopCommonModes"));
    }

    [UnmanagedCallersOnly]
    static void OnScreens(nint self, nint what, nint note)
    {
        Instance.FindScreens();
        Instance._nextPolicy = 0;
    }

    [UnmanagedCallersOnly]
    static void OnTimer(nint timer, nint context)
    {
        nint pool = objc_autoreleasePoolPush();
        double next;
        try { next = Instance.Step(); }
        catch (Exception e)
        {
            Console.Error.WriteLine(e);
            next = Now + 1;
        }
        objc_autoreleasePoolPop(pool);
        CFRunLoopTimerSetNextFireDate(timer, CFAbsoluteTimeGetCurrent() + Math.Max(0.001, next - Now));
    }

    // ---------------------------------------------------------------- loop

    /// <summary>Does whatever is due and returns the time of the next deadline.</summary>
    double Step()
    {
        double now = Now;
        if (now >= _nextPolicy)
        {
            UpdatePolicy();
            _nextPolicy = now + PolicyInterval;
        }
        if (now >= _saveAt)
        {
            _store.Save(_config);
            _saveAt = double.PositiveInfinity;
        }
        if (_askedAbout is { } id) { _askedAbout = null; if (id.StartsWith(Companions.GuestPrefix, StringComparison.Ordinal)) ShowGuestMenu(); else ShowPetMenu(id); }

        bool animating = Animating();
        if (animating || _companions.Visible) FindLedges(now);
        UpdateStrip();
        TrackPointer();
        Settings.Drain();

        double next = Math.Min(Math.Min(_nextPolicy, _saveAt), StepTogether(now));
        UpdateAimStrip();
        if (animating)
        {
            if (now >= _nextFrame)
            {
                Frame(now);
                _drawing += Now - now;
                double interval = 1.0 / _config.TargetFps;
                _nextFrame += interval;
                if (_nextFrame < now) _nextFrame = now + interval; // fell behind: drop frames, don't race
            }
            next = Math.Min(next, _nextFrame);
        }
        if (_companions.Visible)
        {
            if (now >= _nextCritter)
            {
                _companions.Now = now;
                _companions.Sleepy = _config.Companion.SleepyMinutes > 0 && MacState.InputAge >= _config.Companion.SleepyMinutes * 60;
                _companions.Tick((float)(now - _lastCritter), _dry ? Weather.Fireflies : _scene.Weather, _night, _config.Companion.Antics);
                _lastCritter = now;
                _nextCritter = now + 1.0 / _companions.StepsPerSecond;
            }
            next = Math.Min(next, _nextCritter);
            next = Math.Min(next, now + 1.0 / 20); // the pointer is watched, so the pets can tell when it is over them
        }
        return next;
    }

    /// <summary>Lets each companion take the mouse while the pointer is over it, and only then.</summary>
    void TrackPointer()
    {
        if (PetWindow.All.Count == 0) return;
        var at = MacState.Pointer;
        foreach (var w in PetWindow.All) w.Track(at);
    }

    bool Active(Screen s) => _pause == PauseReason.None && (_config.Enabled || !_ramp.IsOff) && !(s.Fullscreen && _config.PauseOnFullscreen);

    bool Animating()
    {
        if (Now < _graphicsRetryAt || _noGpu) return false;
        foreach (var s in _screens)
            if (Active(s) && !(_dry && s.Same && s.Field.IsEmpty && s.Overlay is not null && !s.Scene.FairyLights
                && !(s.Home && (Flyers.Any || _visitors.Busy(Now) || _ball.State != BallState.None || _snowmen.Count > 0 || Together.Role == FightRole.Host || HolidayPictures)))) return true;
        return false;
    }

    /// <summary>Pumpkins or hearts are out today, which need drawing even when the sky is clear.</summary>
    bool HolidayPictures => _config.Companion.Holidays && _config.Companion.Visible && Holidays.On(DateTime.Now) is Holiday.Halloween or Holiday.Valentine;

    (float X, float Y, float Radius) _hush;

    void Frame(double now)
    {
        float dt = (float)Math.Clamp(now - _lastFrame, 0.001, 0.1);
        _lastFrame = now;
        _ramp.Update(dt, _config.Enabled, _scene.RampSeconds);
        if (_ramp.IsOff && !_config.Enabled)
        {
            foreach (var s in _screens) s.Field.Clear();
            _visitors.Clear();
            _ball.Clear();
            UpdateVisibility();
            return;
        }

        // On the way out everything grows faint together while the wind dies down.
        float presence = _ramp.Presence;
        bool calming = !_config.Enabled;
        _companions.Alpha = (byte)(presence * 255);
        var pointer = MacState.Pointer;

        bool healthy = true;
        try
        {
            if (_graphics is null)
            {
                if (Gpu.Open() is not { } gpu) { _noGpu = true; return; }
                _graphics = new Graphics(gpu);
            }
            bool frosty = false;
            float atlasScale = 0;
            foreach (var s in _screens) atlasScale = Math.Max(atlasScale, s.Scale * (float)s.Scene.Size);
            _graphics.EnsureAtlas(atlasScale, _particles);
            foreach (var s in _screens)
            {
                if (!Active(s)) continue;
                s.Overlay ??= new Overlay(_graphics, s.Display.Frame, s.Scale, s.Field);
                s.Overlay.Show(true);
                if (!s.Overlay.Seen) continue; // behind an app in full screen, or the screen saver
                s.Field.FrostAllowed = _config.FrostedCorners;
                s.Field.Pack = s.Same ? _particles : null;
                var f = s.Display.Frame;
                _hush = _config.ReadingBubble && f.Contains(pointer)
                    ? ((float)((pointer.X - f.X) * s.Scale), (float)((f.Top - pointer.Y) * s.Scale), 120 * s.Scale) : default;
                s.Field.SetHush(_hush.X, _hush.Y, _hush.Radius);
                var scene = s.Scene;
                if (calming) scene = scene with { Wind = scene.Wind * presence, Gust = scene.Gust * presence, FallSpeed = Math.Max(0.25, scene.FallSpeed * (0.35 + 0.65 * presence)) };
                s.Field.Update(dt, scene, _dry && s.Same ? 0 : _ramp.Value, _config.AutoMelt);
                s.Overlay.Secret = _config.HideFromCapture;
                s.Overlay.OverFullscreen = !_config.PauseOnFullscreen;
                s.Overlay.Hidden = s.Dock.AtBottom ? (s.Span.Left, s.Span.Right, s.Ground) : default;
                if (s.Home) { UpdateVisitors(s, now, dt); UpdateBall(s, dt); PicturesFor(s, now, dt); }
                healthy &= s.Overlay.Render(s.Scene, _ramp.Value, dt, s.Home ? _visitors : null, _config.Visitors.Size, _config.Companion.Size, _config.Companion.Detailed, presence, s.Home ? _ball : null);
                frosty |= s.Field.Frost > 0;
            }
            if (!frosty) _graphics.DropFrost();
            if (_visitors.Count == 0) _graphics.DropAnimals();
        }
        catch (InvalidOperationException e)
        {
            Console.Error.WriteLine(e.Message);
            healthy = false;
        }
        _frames++;
        _framesTotal++;
        if (!healthy)
        {
            ReleaseGraphics();
            _graphicsRetryAt = now + 2;
        }
    }

    // ---------------------------------------------------------------- play

    /// <summary>Puts the strip there only while somebody means to use it.</summary>
    void UpdateStrip()
    {
        var home = _screens.Find(s => s.Home);
        bool keys = _config.Companion.Toss && MacState.ControlShift;
        bool wanted = (keys || _playMode) && home is not null && Active(home) && _config.Enabled;
        if (home is null || (!wanted && _strip is null)) return;
        _strip ??= new TossStrip
        {
            Grabbed = () =>
            {
                if (_screens.Find(s => s.Home) is not { } s) return;
                var (x, y) = Local(s, MacState.Pointer);
                _ball.Scoop(s.Field.Scoop(x), x, y);
                _companions.StopFetch();
            },
            LetGo = () =>
            {
                if (_ball.State == BallState.Held) _journal.Threw();
                _ball.Throw();
            },
        };
        var f = home.Display.Frame;
        var (left, right) = home.Span;
        double top = f.Top - home.Ground / home.Scale;
        _strip.Place(wanted, new Rect(f.X + left / home.Scale, top, (right - left) / home.Scale, 64));
    }

    static (float X, float Y) Local(Screen s, Dot p) =>
        ((float)((p.X - s.Display.Frame.X) * s.Scale), (float)((s.Display.Frame.Top - p.Y) * s.Scale));

    void UpdateBall(Screen s, float dt)
    {
        Portals();
        if (_ball.State == BallState.None) return;
        if (_strip is { Holding: true })
        {
            var (x, y) = Local(s, MacState.Pointer);
            _ball.Carry(x, y);
        }
        bool crumbled = _ball.Update(dt, s.Width, s.Ground, s.Scale);
        if (_ball.State is BallState.Flying or BallState.Resting) _companions.Fetch(_ball.X - s.Span.Left, _ball.Catchable);
        bool caught = _companions.TakeCatch();
        if (!crumbled && !caught) return;
        s.Field.Burst(_ball.X, _ball.Y, _ball.Kind);
        _ball.Clear();
        _companions.StopFetch();
    }

    // ---------------------------------------------------------------- emotes and friends

    void UpdateEmotes(double now)
    {
        bool blizzard = _scene.IsBlizzard && !_dry && _config.Enabled, audible = _config.Sound.Audible && _config.Enabled;
        if (blizzard && !_wasBlizzard) _companions.Say(Emote.Flake, everyone: true);
        if (_visitors.Arrivals != _arrivals) _companions.Say(Emote.Surprise, everyone: true);
        if (audible && (!_wasAudible || now > _nextNote))
        {
            _companions.Say(Emote.Note);
            _nextNote = now + 50 + Random.Shared.NextDouble() * 70;
        }
        if (_companions.Focus.State == FocusState.Working && now > _nextCup)
        {
            _companions.Say(Emote.Mug, everyone: _nextCup == 0);
            _nextCup = now + 300;
        }
        else if (_companions.Focus.State != FocusState.Working) _nextCup = 0;
        (_wasBlizzard, _wasAudible, _arrivals) = (blizzard, audible, _visitors.Arrivals);
    }

    void UpdateLink(double now)
    {
        _link.Update(_config.Link, now);
        var brain = _link.Brain;
        if (_companions.TakeGuestLeft()) _link.GuestLeft(now, new Postcard("", Postcard.Souvenir(_dry ? Weather.Fireflies : _scene.Weather)));
        if (brain.PetIsAway && _companions.HasLeft) _link.PetLeft(now);
        while (brain.TryNews(out var news))
        {
            string who = news.From.Length > 0 ? news.From : "A friend";
            switch (news.What)
            {
                case LinkNews.PetMayLeave:
                    _companions.SendAway((CompanionKind)news.Kind);
                    _journal.Visited();
                    break;
                case LinkNews.PetReturns:
                    _companions.BringBack();
                    _companions.ShowCard(false, news.Card, news.From.Length > 0 ? $"Back from {news.From}'s" : "");
                    _journal.Keep(news.Card, news.From, souvenir: true);
                    break;
                case LinkNews.GuestArrives:
                    if (!_companions.Welcome((CompanionKind)news.Kind, news.Size, news.Stay)) _link.GuestLeft(now); // nobody home: straight back
                    else
                    {
                        _companions.ShowCard(true, news.Card, $"From {who}");
                        _journal.Hosted();
                        _journal.Keep(news.Card, news.From, souvenir: false);
                    }
                    break;
                case LinkNews.GustArrives:
                    foreach (var s in _screens) if (s.Home && Active(s)) s.Field.Gust((Weather)news.Kind, (_arrivals & 1) == 0);
                    _companions.Say(Emote.Surprise, everyone: true);
                    break;
                case LinkNews.VisitRefused: MacState.Notify("Not right now", $"{who} already has company. Try again in a little while."); break;
                default: TogetherNews(news, now); break;
            }
        }
        if (brain.WantsToVisit(now)) SendVisit();
        TogetherTick(now);
    }

    /// <param name="sleepover">Stay over until called home, whatever the settings say.</param>
    /// <param name="to">The friend to visit, or 0 for any.</param>
    public void SendVisit(bool sleepover = false, ulong to = 0)
    {
        if (_companions.Traveller() is not { } pet) return;
        var link = _config.Link;
        if (!_link.AskToVisit(pet.Kind, pet.Size, Now, link.Card, sleepover || link.Sleepover, to) || link.Card.IsEmpty) return;
        (link.Note, link.Gift) = ("", Gift.None); // a postcard goes once
        _saveAt = Now + SaveDelay;
    }

    public void SendGust() => _link.SendGust(_dry ? Weather.Sakura : _scene.Weather, Now);

    static readonly FlyingFriends NoFlyers = new();
    FlyingFriends Flyers => _config.Companion.Visible ? _config.Friends : NoFlyers;

    void UpdateVisitors(Screen s, double now, float dt)
    {
        float spot = _companions.GreetingSpot;
        var habitat = new Habitat
        {
            // Walkers go along the top of the Dock rather than across its icons.
            Width = s.Width, Ground = s.Ground, Scale = s.Scale, Pile = s.Field.Pile,
            Weather = _scene.Weather, Fair = _dry, Night = _night,
            CompanionX = float.IsNaN(spot) ? spot : spot + s.Span.Left, Hush = _hush,
        };
        _visitors.Update(now, dt, habitat, _config.Visitors, Flyers, _config.Companion.Size);
    }

    void FindLedges(double now)
    {
        bool climbing = _companions.Visible && (_config.Companion.Roam || _config.Companion.Follow);
        bool snow = false;
        if (_config.SettleOnWindows)
            foreach (var s in _screens) snow |= !(s.Same && _dry) && s.Scene.Weather != Weather.Fireflies && (s.Scene.Accumulate || s.Scene.Weather == Weather.Rain);
        if (!snow && !climbing)
        {
            if (!_ledgesInUse) return;
            _ledgesInUse = _snowOnLedges = _refill = false;
            _scout.Forget();
            _petLedges.Clear();
            _companions.SetLedges(_petLedges);
            foreach (var s in _screens) SetFieldLedges(s, []);
            return;
        }
        _ledgesInUse = true;
        if (!_scout.Update(now) && snow == _snowOnLedges && !_refill) return;
        (_snowOnLedges, _refill) = (snow, false);
        foreach (var s in _screens)
        {
            float lowest = (float)(s.Display.Frame.H - s.Dock.Height);
            _scout.Fill(_ledges, s.Display, lowest);
            SetFieldLedges(s, snow ? CollectionsMarshal.AsSpan(_ledges) : []);
            if (!s.Home) continue;
            if (_config.Companion.Follow)
            {
                // The window in use counts however high up it is, as long as there is room on top.
                long front = _scout.Front();
                _companions.Favourite = front * 16;
                if (_scout.TopOf(front, s.Display, lowest) is { } top && !_ledges.Contains(top)) _ledges.Add(top);
            }
            // The companions' world starts at the left end of the Dock.
            var (left, right) = s.Span;
            _petLedges.Clear();
            foreach (var l in _ledges)
            {
                float from = Math.Max(0, l.Left - left), to = Math.Min(right - left, l.Right - left);
                if (to - from >= 60 * s.Scale) _petLedges.Add(l with { Left = from, Right = to });
            }
            _companions.SetLedges(_petLedges);
        }
    }

    /// <summary>The windows, plus the Dock itself, which snow settles on as it would on a shelf.</summary>
    void SetFieldLedges(Screen s, ReadOnlySpan<Ledge> windows)
    {
        Span<Ledge> all = stackalloc Ledge[Math.Min(ParticleField.MaxLedges, windows.Length + 1)];
        int n = 0;
        if (s.Dock.AtBottom) all[n++] = new Ledge(1, (s.Dock.Left + Corner) * s.Scale, (s.Dock.Right - Corner) * s.Scale, s.Ground);
        foreach (var l in windows) if (n < all.Length) all[n++] = l;
        s.Field.SetLedges(all[..n]);
    }

    /// <summary>Works out what to show from the user's scene and, if they asked for it, the sky outside.</summary>
    void ChooseScene()
    {
        var mirror = _config.LocalWeather;
        _sky.Update(mirror, Now);
        int hour = DateTime.Now.Hour;
        _night = _sky.Current is { } now ? !now.IsDay : hour is < 6 or >= 20;
        (_dry, _local) = (false, "");
        if (!mirror.Active) { _scene = _config.Scene; return; }

        string town = mirror.Place.Split(',')[0];
        if (_sky.Current is not { } sky)
        {
            _scene = _config.Scene;
            _local = _sky.Failed ? $"Can't reach the weather for {town}; showing yours" : $"Checking the weather in {town}…";
            return;
        }
        _local = $"{LocalWeather.Describe(sky)} in {town}";
        if (LocalWeather.ToScene(sky, _config.Scene) is { } real) _scene = real;
        else if (mirror.OwnSceneWhenDry) _scene = _config.Scene;
        else
        {
            // Keep the last weather's settings, so snow already on the Dock can stay there.
            _dry = true;
            _scene = _config.Scene with { Weather = _scene.Weather, Density = 1 };
        }
    }

    public void Sweep()
    {
        if (!_config.Enabled) return;
        foreach (var s in _screens) if (Active(s) && s.Scene.CanSweep) s.Field.StartSweep();
    }

    void ReleaseGraphics()
    {
        foreach (var s in _screens) { s.Overlay?.Dispose(); s.Overlay = null; }
        _graphics?.Dispose();
        _graphics = null;
    }

    // ---------------------------------------------------------------- rules

    void UpdatePolicy()
    {
        double started = Now;
        _pause = AutoPause.Evaluate(_config, MacState.Read());
        foreach (var s in _screens)
        {
            var dock = Dock.Find(s.Display.Frame, s.Display.Free);
            s.Field.SetBounds(s.Width, s.Height, s.Height, s.Scale);
            if (dock != s.Dock || !s.Placed)
            {
                (s.Dock, s.Placed) = (dock, true);
                if (_ledgesInUse) _refill = true; // the Dock is one of the ledges
                else SetFieldLedges(s, []);
            }
            // An app in full screen has a desktop of its own, where the overlay is not shown: it is then hidden from view.
            s.Fullscreen = s.Overlay is { Visible: true } o && !o.Seen;
        }
        ChooseScene();
        _particles = _scene.Particles.Length == 0 ? null : _packs.Find(p => p.Type == PackType.Particle && p.Id == _scene.Particles);
        foreach (var s in _screens)
        {
            var own = s.Home ? null : OwnScene(s.Id);
            s.Same = s.Home || own?.Scene is null;
            s.Scene = s.Same ? _scene : own!.Scene!;
        }
        UpdateVisibility();
        UpdateFocus();
        UpdateEmotes(started);
        UpdateLink(started);
        UpdateJournal();
        _soundscape.Set(_config.Sound, _screens.Exists(s => s.Home && Active(s)) && _config.Enabled);

        double now = Now, elapsed = now - _statAt;
        if (elapsed >= 0.9)
        {
            var cpu = Environment.CpuUsage.TotalTime;
            _cpuPercent = (cpu - _statCpu).TotalSeconds / elapsed * 100;
            _fps = _frames / elapsed;
            _drawMs = _frames > 0 ? _drawing / _frames * 1000 : 0;
            (_statAt, _statCpu, _frames, _drawing) = (now, cpu, 0, 0);
        }
        Settings.Status();
        ReportTick(now);
    }

    double _drawMs;

    /// <summary>Once a second: counts what fell, decides whether there is something to catch, and puts on the day's hats.</summary>
    void UpdateJournal()
    {
        foreach (var s in _screens) _journal.Fell(s.Field, s.Scene.Weather, Active(s) && _config.Enabled && !(_dry && s.Same));
        _companions.LightFall = _config.Enabled && !_dry && IdleActs.CanCatch(_scene.Weather) && _scene.Density <= 45 && _scene.Particles.Length == 0;
        _companions.Holiday = _holidayOverride ?? (_config.Companion.Holidays ? Holidays.On(DateTime.Now) : Holiday.None);
        if (_journal.TakeMilestone() is { } m && _config.Companion.Milestones) _companions.ShowNote(m.Who, m.Card);
        _journal.Tick();
    }

    /// <summary>For the build's checks: a holiday on any day.</summary>
    Holiday? _holidayOverride;

    /// <summary>The scrapbook as the settings page reads it.</summary>
    public string ScrapbookJson() => _journal.Book.ToJson();

    void UpdateVisibility()
    {
        double now = Now;
        bool any = false, homeActive = false;
        foreach (var s in _screens)
        {
            bool active = Active(s);
            any |= active;
            homeActive |= active && s.Home;
            if (!active && !s.Fullscreen) s.Overlay?.Show(false); // over a full-screen app it stays, to notice when that ends
            if (s.Home)
            {
                PetWindow.Screen = s.Display.Frame;
                PetWindow.Scale = s.Scale;
                var (left, right) = s.Span;
                _companions.Place(new RectI((int)left, 0, (int)right, s.Height), (int)s.Ground, s.Scale, _config.Companion, sameScreen: _homeId == s.Id);
                _homeId = s.Id;
            }
        }
        _companions.Show(homeActive && (_config.Enabled || !_ramp.IsOff) && _config.Companion.Visible);
        _companions.Secret = _config.HideFromCapture;

        if (any) _hiddenSince = now;
        else if (_graphics is not null && now - _hiddenSince > ReleaseGraphicsAfter)
        {
            ReleaseGraphics(); // a long pause: hand the GPU memory back
            GC.Collect();
        }

        _state = !_config.Enabled ? "Off" : _pause switch
        {
            PauseReason.Locked => "Paused: locked",
            PauseReason.DisplayOff => "Paused: display off",
            PauseReason.BatterySaver => "Paused: Low Power Mode",
            PauseReason.LowBattery => "Paused: low battery",
            _ => _noGpu ? "Paused: no GPU" : any ? "Running" : "Paused: full-screen app",
        };
        string tip = _companions.Focus.State == FocusState.Off ? $"CozyDesk: {_state}" : $"CozyDesk: {_companions.Focus.Describe(now)}";
        if (tip != _tip) Menus.Update(_config.Enabled, _tip = tip);
    }

    string _homeId = "";
    bool _refill;

    ScreenScene? OwnScene(string id) => _config.Screens.Find(s => s.Monitor.Equals(id, StringComparison.OrdinalIgnoreCase));

    void FindScreens()
    {
        ReleaseGraphics();
        var displays = Displays.List();
        int home = Displays.HomeIndex(displays, _config.Monitor);
        var old = _screens.ToList();
        _screens.Clear();
        for (int i = 0; i < displays.Count; i++)
        {
            var d = displays[i];
            if (i != home && ScreenScene.SceneFor(OwnScene(d.Id), _config.AllMonitors, _config.Scene) is null) continue;
            var screen = old.Find(s => s.Display == d) ?? new Screen(d);
            screen.Display = d;
            screen.Home = i == home;
            _screens.Add(screen);
        }
    }

    // ---------------------------------------------------------------- settings and menus

    /// <summary>Call after editing the config from the menu, the shortcut or a companion.</summary>
    void Changed()
    {
        _saveAt = Now + SaveDelay;
        _tip = "";
        UpdatePolicy();
    }

    /// <summary>A new config from the settings window.</summary>
    public void Apply(CozyConfig next)
    {
        var old = _config;
        _config = next;
        if (old.Hotkey != next.Hotkey) _hotkeyOk = Shortcut.Take(next.Hotkey);
        if (old.StartWithWindows != next.StartWithWindows) MacState.OpenAtLogin(next.StartWithWindows);
        if (old.AllMonitors != next.AllMonitors || old.Monitor != next.Monitor || !old.Screens.SequenceEqual(next.Screens)) FindScreens();
        _saveAt = Now + SaveDelay;
        if (old.Enabled != next.Enabled) _tip = "";
        _nextPolicy = 0;
    }

    void Choose(Choice choice)
    {
        switch (choice)
        {
            case Choice.Toggle: _config.Enabled = !_config.Enabled; Changed(); break;
            case Choice.Companion: _config.Companion.Visible = !_config.Companion.Visible; Changed(); break;
            case Choice.Sound: _config.Sound.Muted = !_config.Sound.Muted; Changed(); break;
            case Choice.Secret: _config.HideFromCapture = !_config.HideFromCapture; Changed(); break;
            case Choice.Play: _playMode = !_playMode; break;
            case Choice.Sweep: Sweep(); break;
            case Choice.Open: Settings.Open(); break;
            case Choice.Quit: Quit(); break;
            case >= Choice.Preset:
                var all = Preset.BuiltIn.Concat(_config.CustomPresets).ToList();
                if (choice - Choice.Preset >= all.Count) break;
                _config.Scene = all[choice - Choice.Preset].Scene with { };
                _config.LocalWeather.Enabled = false; // choosing a look takes over from the real weather
                _config.Enabled = true;
                Changed();
                break;
        }
    }

    void ShowPetMenu(string id)
    {
        var friends = _link.Open ? _link.Brain.All.ToList() : [];
        var (choice, friend) = Menus.Pet(_companions.Focus, Now, _companions.Count > 1, _playMode, friends);
        if (friend == 0 && friends.Count > 0) friend = Friend;
        switch (choice)
        {
            case Choice.Focus25: SetFocus(25); break;
            case Choice.Focus50: SetFocus(50); break;
            case Choice.Together25: SetFocus(25, together: true); break;
            case Choice.Together50: SetFocus(50, together: true); break;
            case Choice.StopFocus: SetFocus(0); break;
            case Choice.Nap: _companions.Suggest(Company.Nap); break;
            case Choice.Tag: _companions.Suggest(Company.Tag); break;
            case Choice.Open: Settings.Open(); break;
            case Choice.Play: _playMode = !_playMode; break;
            case Choice.Visit: SendVisit(to: friends.Count > 1 ? friend : 0); break;
            case Choice.Sleepover: SendVisit(sleepover: true, to: friends.Count > 1 ? friend : 0); break;
            case Choice.Fight: StartFight(friend); break;
            case Choice.LookOver: OpenLookout(friend); break;
            case Choice.Gust: SendGust(); break;
            case Choice.Hide:
                // The last one out switches the companions off, so they can be switched back on the same way.
                if (_config.Companion.Pets.Count > 1) _config.Companion.Pets.RemoveAll(p => p.Id == id);
                else _config.Companion.Visible = false;
                Changed();
                break;
        }
    }

    public void Quit()
    {
        if (double.IsFinite(_saveAt)) _store.Save(_config);
        _journal.Flush();
        Settings.Close();
        _lookout?.Close();
        _link.Dispose();
        _soundscape.Dispose();
        Send(Send(Class("NSApplication"), Sel("sharedApplication")), Sel("terminate:"), 0);
    }

    public void SaveNow()
    {
        if (double.IsFinite(_saveAt)) _store.Save(_config);
        _saveAt = double.PositiveInfinity;
    }

    // ---------------------------------------------------------------- focus and packs

    /// <param name="together">Ask everyone linked to join in.</param>
    public void SetFocus(int minutes, bool together = false)
    {
        if (minutes > 0) _companions.Focus.Start(minutes, Now);
        else _companions.Focus.Stop();
        if (minutes > 0 && together && _link.Open) _link.Brain.InviteFocus(minutes, Now, LinkUp.Clock);
        else _link.Brain.LeaveFocus(Now, LinkUp.Clock);
        _companions.Focus.With = "";
        _nextPolicy = 0;
    }

    /// <summary>Takes up a friend's invitation to focus at the same time.</summary>
    void JoinFocus()
    {
        if (_link.Brain.JoinFocus(Now, LinkUp.Clock) is { } join)
        {
            _companions.Focus.StartUntil(join.Minutes, Now + join.Seconds);
            FocusFriends();
        }
        UpdatePanel();
        _nextPolicy = 0;
    }

    void FocusFriends() => _companions.Focus.With = string.Join(" and ", _link.Brain.FocusBuddies.Take(3));

    public void TogglePlay() => _playMode = !_playMode;
    public void Summon() => _visitors.Summon();

    void UpdateFocus()
    {
        var happened = _companions.Focus.Update(Now);
        if (happened == FocusEvent.None) return;
        bool begins = happened == FocusEvent.BreakBegins;
        if (_config.FocusChime) _soundscape.Chime(rising: begins);
        var timer = _companions.Focus;
        string with = timer.With;
        if (begins)
        {
            _journal.Focused(timer.Minutes);
            _link.Brain.FocusDone();
            timer.With = "";
        }
        if (begins && with.Length > 0) MacState.Notify("Time for a break", $"You and {with} did {timer.Minutes} minutes of focus. Take {timer.MinutesLeft(Now)}.");
        else if (begins) MacState.Notify("Time for a break", $"That was {timer.Minutes} minutes of focus. Take {timer.MinutesLeft(Now)}.");
        else MacState.Notify("Break over", "Right-click a companion when you're ready for another round.");
        if (!begins) return;
        _companions.Celebrate();
        foreach (var s in _screens)
            if (s.Home && Active(s))
            {
                foreach (var (x, y) in _companions.Heads()) s.Field.Celebrate(x + s.Span.Left, y);
                if (!_companions.Visible) s.Field.Celebrate(s.Width / 2f, s.Ground - 60 * s.Scale, 80);
            }
    }

    public string PacksFolder => Path.Combine(_store.Directory, "Packs");
    public List<Pack> Packs => _packs;

    public void LoadPacks()
    {
        _packs = PackLoader.Load(PacksFolder);
        _companions.SetPacks(_packs);
        _visitors.Clear();
        _visitors.Packs = [.. _packs.Where(p => p.Type == PackType.Visitor)];
        _graphics?.DropAnimals();
        _nextPolicy = 0;
    }

    /// <summary>What the settings window shows, about once a second.</summary>
    public EngineStatus Status()
    {
        int particles = 0;
        foreach (var s in _screens) if (Active(s)) particles += s.Field.Count;
        return new()
        {
            Config = _config, Fps = _fps, RamMb = Environment.WorkingSet / 1048576.0, CpuPercent = _cpuPercent,
            Particles = particles, State = _state, HotkeyOk = _hotkeyOk,
            Scene = _scene, Falling = !_dry, Local = _local, Focus = _companions.Focus.Describe(Now), Link = _link.Describe(_config.Link),
            Friends = _link.Open ? _link.Brain.Friends : 0, Play = _playMode,
            Newer = _link.Open && _link.Brain.AnyNewer != 0, Away = _link.Brain.PetIsAway ? _link.Brain.NameOf(_link.Brain.Host) : "",
            Scrapbook = _journal.Book.Edition, Together = _link.Open && _link.Brain.All.Any(f => f.Version >= 3),
        };
    }
}
