using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using CozyDesk.Core;
using Microsoft.Win32;
using SharpGen.Runtime;
using static CozyDesk.Engine.Native;

namespace CozyDesk.Engine;

/// <summary>
/// Owns the tray icon, the hotkey, the pause rules and the one loop that drives everything.
/// The loop sleeps in the kernel until the next deadline, so an idle or paused CozyDesk wakes once a second.
/// </summary>
sealed unsafe partial class EngineApp : IDisposable
{
    const int HotkeyId = 1;
    const double PolicyInterval = 1, SaveDelay = 0.6, ReleaseGraphicsAfter = 15;

    /// <summary>One monitor. The simulation outlives the GPU objects, which are dropped when idle.</summary>
    sealed class Screen(nint monitor, string id, RectI bounds, float scale, bool primary)
    {
        public readonly nint Monitor = monitor;
        public readonly string Id = id;
        /// <summary>What this screen shows. The chosen one shows the main scene; others may have their own.</summary>
        public Scene Scene = new();
        /// <summary>Follows the main scene, so it shares its dry spells and custom particles.</summary>
        public bool Same = true;
        public readonly RectI Bounds = bounds;
        public readonly float Scale = scale;
        /// <summary>The Windows main display, which has the main taskbar.</summary>
        public readonly bool Primary = primary;
        /// <summary>The screen the user chose: the companion lives here.</summary>
        public bool Home;
        public readonly ParticleField Field = new((uint)Environment.TickCount | 1);
        public Overlay? Overlay;
        public int Ground;
        public bool Fullscreen;
    }

    static EngineApp? s_instance;

    readonly ConfigStore _store = ConfigStore.Default();
    readonly nint _hwnd, _timer;
    readonly uint _taskbarCreated;
    readonly TrayIcon _tray;
    readonly Companions _companions = new(() => new PetWindow());
    readonly Soundscape _soundscape = new();
    readonly Ramp _ramp = new();
    readonly List<Screen> _screens = [];
    readonly SkyWatch _sky = new();
    readonly LedgeScout _scout = new();
    readonly List<Ledge> _ledges = [];
    readonly LinkUp _link = new();
    readonly TossStrip _strip = new();
    readonly Ball _ball = new();
    bool _playMode, _wasBlizzard, _wasAudible;
    int _arrivals;
    double _nextNote, _nextCup;
    readonly Visitors _visitors = new((uint)Environment.TickCount | 1);
    readonly Journal _journal;
    readonly HolidayDecor _decor = new((uint)Environment.TickCount);

    CozyConfig _config;
    /// <summary>What to show: the user's own scene, or the real weather.</summary>
    Scene _scene = new();
    /// <summary>The real sky is dry, so nothing new falls.</summary>
    bool _dry;
    bool _night, _ledgesInUse, _snowOnLedges;
    List<Pack> _packs = [];
    Pack? _particles;
    double _lastCritter;
    string _local = "";
    Graphics? _graphics;
    nint _settings;
    bool _quit, _locked, _displayOff, _hotkeyOk, _inMenu;
    PauseReason _pause;
    string _state = "", _trayTip = "";
    double _nextFrame, _nextPolicy, _nextCritter, _saveAt = double.PositiveInfinity, _hiddenSince, _lastFrame, _graphicsRetryAt;
    int _frames;
    double _fps, _cpuPercent, _statAt;
    TimeSpan _statCpu;

    static double Now => Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency;

    public EngineApp()
    {
        s_instance = this;
        PreferEfficiency();
        _config = _store.Load();
        _journal = new(_store.Directory);
        _timer = CreateWaitableTimerExW(0, 0, 2 /* HIGH_RESOLUTION */, 0x1F0003);
        if (_timer == 0) _timer = CreateWaitableTimerExW(0, 0, 0, 0x1F0003);

        RegisterClass(Ipc.EngineClass, &WndProc);
        Overlay.RegisterWindowClass();
        // A normal hidden window rather than a message-only one: those miss TaskbarCreated and display changes.
        _hwnd = CreateWindowExW(WS_EX_TOOLWINDOW, Ipc.EngineClass, "CozyDesk engine", WS_POPUP, 0, 0, 0, 0, 0, 0, GetModuleHandleW(0), 0);
        _taskbarCreated = RegisterWindowMessageW("TaskbarCreated");
        WTSRegisterSessionNotification(_hwnd, 0);
        Guid displayState = new("6fe69556-704a-47a0-8f24-c28d936fda47");
        RegisterPowerSettingNotification(_hwnd, &displayState, 0);

        _tray = new(_hwnd);
        _companions.Moved = (id, x) =>
        {
            if (_config.Companion.Pets.Find(p => p.Id == id) is not { } pet) return;
            pet.Position = x;
            Changed();
        };
        _strip.Grabbed = (x, y) =>
        {
            if (_screens.Find(s => s.Home) is not { } s) return;
            float at = x - s.Bounds.Left;
            _ball.Scoop(s.Field.Scoop(at), at, y - s.Bounds.Top);
            _companions.StopFetch();
        };
        _strip.LetGo = () =>
        {
            if (_ball.State == BallState.Held) _journal.Threw();
            _ball.Throw();
        };
        _companions.Caught = _journal.Caught;
        _companions.Walked = _journal.Walked;
        _companions.MenuAsked = id => _askedAbout = id; // shown from the loop, not from inside the window's own message

        _companions.Hooted = _soundscape.Hoot;
        LoadPacks();

        RegisterHotkey();
        if (_config.StartWithWindows) ApplyAutostart(); // keeps the path right if the app was moved
        FindScreens();
        UpdatePolicy();
        if (!_hotkeyOk) _tray.Notify("Shortcut unavailable", $"{_config.Hotkey} is used by another app. Pick a different one in CozyDesk settings.");
    }

    // ---------------------------------------------------------------- loop

    public void Run()
    {
        MSG msg;
        while (!_quit)
        {
            while (PeekMessageW(&msg, 0, 0, 0, 1))
            {
                if (msg.Message == WM_QUIT) { _quit = true; break; }
                TranslateMessage(&msg);
                DispatchMessageW(&msg);
            }
            if (_quit) break;
            double wait = Step() - Now;
            if (wait <= 0) continue;
            long due = -(long)(wait * 10_000_000);
            SetWaitableTimer(_timer, &due, 0, 0, 0, 0);
            nint timer = _timer;
            MsgWaitForMultipleObjectsEx(1, &timer, 5000, 0x4FF /* QS_ALLINPUT */, 4 /* INPUTAVAILABLE */);
        }
        if (double.IsFinite(_saveAt)) _store.Save(_config);
        _journal.Flush();
        if (IsWindow(_settings))
        {
            uint id = ProcessOf(_settings);
            PostMessageW(_settings, WM_CLOSE, 0, 0);
            WaitForProcess(id, 3000); // both processes share one file, so leave together
        }
    }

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

        double next = Math.Min(Math.Min(_nextPolicy, _saveAt), StepTogether(now));
        UpdateAimStrip();
        if (animating)
        {
            if (now >= _nextFrame)
            {
                Frame(now);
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
                _companions.Sleepy = _config.Companion.SleepyMinutes > 0 && LedgeScout.InputAge() >= _config.Companion.SleepyMinutes * 60;
                _companions.Tick((float)(now - _lastCritter), _dry ? Weather.Fireflies : _scene.Weather, _night, _config.Companion.Antics);
                _lastCritter = now;
                _nextCritter = now + 1.0 / _companions.StepsPerSecond;
            }
            next = Math.Min(next, _nextCritter);
        }
        return next;
    }

    bool Active(Screen s) => _pause == PauseReason.None && (_config.Enabled || !_ramp.IsOff) && !(s.Fullscreen && _config.PauseOnFullscreen);

    bool Animating()
    {
        if (Now < _graphicsRetryAt) return false;
        foreach (var s in _screens)
            if (Active(s) && !(_dry && s.Same && s.Field.IsEmpty && s.Overlay is not null && !s.Scene.FairyLights
                && !(s.Home && (Flyers.Any || _visitors.Busy(Now) || _ball.State != BallState.None || _snowmen.Count > 0 || Together.Role == FightRole.Host || HolidayPictures)))) return true;
        return false;
    }

    /// <summary>Pumpkins or hearts are out today, which need drawing even when the sky is clear.</summary>
    bool HolidayPictures => _config.Companion.Holidays && _config.Companion.Visible && Holidays.On(DateTime.Now) is Holiday.Halloween or Holiday.Valentine;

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
        POINT pointer = default;
        bool hush = _config.ReadingBubble && GetCursorPos(&pointer);

        bool healthy = true;
        try
        {
            _graphics ??= new Graphics();
            bool frosty = false;
            float atlasScale = 0;
            foreach (var s in _screens) atlasScale = Math.Max(atlasScale, s.Scale * (float)s.Scene.Size);
            _graphics.EnsureAtlas(atlasScale, _particles);
            foreach (var s in _screens)
            {
                if (!Active(s)) continue;
                s.Field.FrostAllowed = _config.FrostedCorners;
                s.Field.Pack = s.Same ? _particles : null;
                _hush = hush ? (pointer.X - s.Bounds.Left, pointer.Y - s.Bounds.Top, 120 * s.Scale) : default;
                s.Field.SetHush(_hush.X, _hush.Y, _hush.Radius);
                var scene = s.Scene;
                if (calming) scene = scene with { Wind = scene.Wind * presence, Gust = scene.Gust * presence, FallSpeed = Math.Max(0.25, scene.FallSpeed * (0.35 + 0.65 * presence)) };
                s.Field.Update(dt, scene, _dry && s.Same ? 0 : _ramp.Value, _config.AutoMelt);
                s.Overlay ??= new Overlay(_graphics, s.Bounds, s.Scale, s.Field);
                s.Overlay.Secret = _config.HideFromCapture;
                if (s.Home) { UpdateVisitors(s, now, dt); UpdateBall(s, dt); PicturesFor(s, now, dt); }
                healthy &= s.Overlay.Render(s.Scene, _ramp.Value, dt, s.Home ? _visitors : null, _config.Visitors.Size, _config.Companion.Size, _config.Companion.Detailed, presence, s.Home ? _ball : null);
                s.Overlay.Show(true);
                frosty |= s.Field.Frost > 0;
            }
            if (!frosty) _graphics.DropFrost();
            if (_visitors.Count == 0) _graphics.DropAnimals();
        }
        catch (Exception e) when (e is SharpGenException or InvalidOperationException) { healthy = false; }

        _frames++;
        if (!healthy) // driver update, GPU removed, remote session: rebuild shortly
        {
            ReleaseGraphics();
            _graphicsRetryAt = now + 2;
        }
    }

    (float X, float Y, float Radius) _hush;

    // ---------------------------------------------------------------- play

    /// <summary>Puts the strip there only while somebody means to use it.</summary>
    void UpdateStrip()
    {
        bool keys = _config.Companion.Toss && GetAsyncKeyState(0x11 /* CONTROL */) < 0 && GetAsyncKeyState(0x10 /* SHIFT */) < 0;
        var home = _screens.Find(s => s.Home);
        bool wanted = (keys || _playMode) && home is not null && Active(home) && _config.Enabled && !_inMenu;
        if (home is null) return;
        int tall = (int)(64 * home.Scale);
        _strip.Place(wanted, new(home.Bounds.Left, home.Ground - tall, home.Bounds.Right, home.Ground));
    }

    void UpdateBall(Screen s, float dt)
    {
        Portals();
        if (_ball.State == BallState.None) return;
        if (_strip.Holding)
        {
            POINT p;
            GetCursorPos(&p);
            _ball.Carry(p.X - s.Bounds.Left, p.Y - s.Bounds.Top);
        }
        bool crumbled = _ball.Update(dt, s.Bounds.Width, s.Ground - s.Bounds.Top, s.Scale);
        if (_ball.State is BallState.Flying or BallState.Resting) _companions.Fetch(_ball.X, _ball.Catchable);
        bool caught = _companions.TakeCatch();
        if (!crumbled && !caught) return;
        s.Field.Burst(_ball.X, _ball.Y, _ball.Kind);
        _ball.Clear();
        _companions.StopFetch();
    }

    // ---------------------------------------------------------------- the scrapbook, catching flakes and holidays

    /// <summary>Once a second: counts what fell, decides whether there is something to catch, and puts on the day's hats.</summary>
    void UpdateJournal()
    {
        foreach (var s in _screens) _journal.Fell(s.Field, s.Scene.Weather, Active(s) && _config.Enabled && !(_dry && s.Same));
        _companions.LightFall = _config.Enabled && !_dry && IdleActs.CanCatch(_scene.Weather) && _scene.Density <= 45 && _scene.Particles.Length == 0;
        _companions.Holiday = _config.Companion.Holidays ? Holidays.On(DateTime.Now) : Holiday.None;
        if (_journal.TakeMilestone() is { } m && _config.Companion.Milestones) _companions.ShowNote(m.Who, m.Card);
        _journal.Tick();
    }

    // ---------------------------------------------------------------- emotes and friends

    /// <summary>The small things they remark on.</summary>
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
                case LinkNews.VisitRefused: _tray.Notify("Not right now", $"{who} already has company. Try again in a little while."); break;
                default: TogetherNews(news, now); break;
            }
        }
        if (brain.WantsToVisit(now)) SendVisit();
        TogetherTick(now);
    }

    /// <param name="sleepover">Stay over until called home, whatever the settings say.</param>
    /// <param name="to">The friend to visit, or 0 for any.</param>
    void SendVisit(bool sleepover = false, ulong to = 0)
    {
        if (_companions.Traveller() is not { } pet) return;
        var link = _config.Link;
        if (!_link.AskToVisit(pet.Kind, pet.Size, Now, link.Card, sleepover || link.Sleepover, to) || link.Card.IsEmpty) return;
        (link.Note, link.Gift) = ("", Gift.None); // a postcard goes once
        _saveAt = Now + SaveDelay;
    }

    static readonly FlyingFriends NoFlyers = new();
    /// <summary>The flying companions, unless the companion is switched off.</summary>
    FlyingFriends Flyers => _config.Companion.Visible ? _config.Friends : NoFlyers;

    void UpdateVisitors(Screen s, double now, float dt)
    {
        var habitat = new Habitat
        {
            Width = s.Bounds.Width, Ground = s.Ground - s.Bounds.Top, Scale = s.Scale, Pile = s.Field.Pile,
            Weather = _scene.Weather, Fair = _dry, Night = _night,
            CompanionX = _companions.GreetingSpot, Hush = _hush,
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
            _ledgesInUse = _snowOnLedges = false;
            _scout.Forget();
            _ledges.Clear();
            _companions.SetLedges(_ledges);
            foreach (var s in _screens) s.Field.SetLedges([]);
            return;
        }
        _ledgesInUse = true;
        float scale = 1;
        foreach (var s in _screens) if (s.Home) scale = s.Scale;
        if (!_scout.Update(now, scale, snow) && snow == _snowOnLedges) return;
        _snowOnLedges = snow;
        foreach (var s in _screens)
        {
            _scout.Fill(_ledges, s.Bounds, s.Ground, s.Scale);
            s.Field.SetLedges(snow ? CollectionsMarshal.AsSpan(_ledges) : []);
            if (!s.Home) continue;
            if (_config.Companion.Follow)
            {
                // The window in use counts however high up it is, as long as there is room on top.
                nint front = GetForegroundWindow();
                _companions.Favourite = front * 16;
                if (_scout.TopOf(front, s.Bounds, s.Ground, s.Scale) is { } top && !_ledges.Contains(top)) _ledges.Add(top);
            }
            _companions.SetLedges(_ledges);
        }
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
            // Keep the last weather's settings, so snow already on the taskbar can stay there.
            _dry = true;
            _scene = _config.Scene with { Weather = _scene.Weather, Density = 1 };
        }
    }

    void Sweep()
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
        SYSTEM_POWER_STATUS power;
        GetSystemPowerStatus(&power);
        _pause = AutoPause.Evaluate(_config, new(_locked, _displayOff, power.Saver == 1, power.AC == 0, power.Percent <= 100 ? power.Percent : null));

        foreach (var s in _screens)
        {
            s.Ground = FindGround(s);
            s.Field.SetBounds(s.Bounds.Width, s.Bounds.Height, s.Ground - s.Bounds.Top, s.Scale);
            s.Fullscreen = HasFullscreenWindow(s);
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

        double now = Now, elapsed = now - _statAt;
        if (elapsed >= 0.9)
        {
            var cpu = Environment.CpuUsage.TotalTime;
            _cpuPercent = (cpu - _statCpu).TotalSeconds / elapsed / Environment.ProcessorCount * 100;
            _fps = _frames / elapsed;
            (_statAt, _statCpu, _frames) = (now, cpu, 0);
        }
        SendStatus();
        BenchmarkTick(now);
    }

    void UpdateVisibility()
    {
        double now = Now;
        bool any = false, homeActive = false;
        foreach (var s in _screens)
        {
            bool active = Active(s);
            any |= active;
            homeActive |= active && s.Home;
            if (!active) s.Overlay?.Show(false);
            if (s.Home) _companions.Place(s.Bounds, s.Ground, s.Scale, _config.Companion);
        }
        _companions.Show(homeActive && (_config.Enabled || !_ramp.IsOff) && _config.Companion.Visible);
        _companions.Secret = _config.HideFromCapture;
        _soundscape.Set(_config.Sound, homeActive && _config.Enabled);

        if (any) _hiddenSince = now;
        else if (_graphics is not null && now - _hiddenSince > ReleaseGraphicsAfter)
        {
            // Long pause, typically a game: hand the video memory back.
            ReleaseGraphics();
            GC.Collect();
        }

        _state = !_config.Enabled ? "Off" : _pause switch
        {
            PauseReason.Locked => "Paused: locked",
            PauseReason.DisplayOff => "Paused: display off",
            PauseReason.BatterySaver => "Paused: battery saver",
            PauseReason.LowBattery => "Paused: low battery",
            _ => any ? "Running" : "Paused: fullscreen app",
        };
        string tip = _companions.Focus.State == FocusState.Off ? $"CozyDesk: {_state}" : $"CozyDesk: {_companions.Focus.Describe(now)}";
        if (tip != _trayTip) _tray.Update(_config.Enabled, _trayTip = tip);
    }

    static int FindGround(Screen s)
    {
        nint bar = s.Primary ? FindWindowW("Shell_TrayWnd", null) : 0;
        if (!s.Primary)
            while ((bar = FindWindowExW(0, bar, "Shell_SecondaryTrayWnd", null)) != 0 && MonitorFromWindow(bar, 2) != s.Monitor) { }
        RectI r;
        if (bar == 0 || !IsWindowVisible(bar) || !GetWindowRect(bar, &r)) return s.Bounds.Bottom;
        // Only a visible bar along the bottom counts; auto-hidden ones leave a sliver a few pixels high.
        return r.Top > s.Bounds.Top + s.Bounds.Height / 2 && r.Top < s.Bounds.Bottom - 8 ? r.Top : s.Bounds.Bottom;
    }

    /// <summary>Checks the active window and whatever is on top mid-screen, so a film on one monitor counts while you work on another.</summary>
    static bool HasFullscreenWindow(Screen s)
    {
        POINT centre = new() { X = (s.Bounds.Left + s.Bounds.Right) / 2, Y = (s.Bounds.Top + s.Bounds.Bottom) / 2 };
        return IsFullscreen(GetForegroundWindow(), s) || IsFullscreen(GetAncestor(WindowFromPoint(centre), 2 /* GA_ROOT */), s);
    }

    static bool IsFullscreen(nint window, Screen s)
    {
        RectI r;
        if (window == 0 || !GetWindowRect(window, &r) || !r.Covers(s.Bounds)) return false;
        bool captioned = IsZoomed(window) && (GetWindowLongPtrW(window, -16) & 0xC00000) == 0xC00000;
        return AutoPause.IsFullscreen(r, s.Bounds, ClassName(window), captioned);
    }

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
            uint dpi = 96, y;
            GetDpiForMonitor(d.Handle, 0, &dpi, &y);
            float scale = dpi / 96f;
            var screen = old.Find(s => s.Monitor == d.Handle && s.Bounds == d.Bounds && s.Scale == scale && s.Primary == d.Primary)
                ?? new(d.Handle, d.Id, d.Bounds, scale, d.Primary);
            screen.Home = i == home;
            _screens.Add(screen);
        }
    }

    // ---------------------------------------------------------------- settings

    /// <summary>Call after editing <see cref="_config"/> from the tray, hotkey or companion.</summary>
    void Changed()
    {
        _saveAt = Now + SaveDelay;
        _trayTip = "";
        UpdatePolicy();
    }

    void Apply(CozyConfig next)
    {
        var old = _config;
        _config = next;
        if (old.Hotkey != next.Hotkey) RegisterHotkey();
        if (old.StartWithWindows != next.StartWithWindows) ApplyAutostart();
        if (old.AllMonitors != next.AllMonitors || old.Monitor != next.Monitor || !old.Screens.SequenceEqual(next.Screens)) FindScreens();
        _saveAt = Now + SaveDelay;
        if (old.Enabled != next.Enabled) _trayTip = "";
        _nextPolicy = 0;
    }

    void RegisterHotkey()
    {
        UnregisterHotKey(_hwnd, HotkeyId);
        _hotkeyOk = Hotkey.TryParse(_config.Hotkey, out var h) && RegisterHotKey(_hwnd, HotkeyId, h.Modifiers | 0x4000 /* NOREPEAT */, h.Key);
    }

    void ApplyAutostart()
    {
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run");
            if (_config.StartWithWindows) key.SetValue("CozyDesk", $"\"{Environment.ProcessPath}\" --background");
            else key.DeleteValue("CozyDesk", throwOnMissingValue: false);
        }
        catch (Exception e) when (e is UnauthorizedAccessException or IOException or System.Security.SecurityException) { }
    }

    public static void RemoveAutostart()
    {
        using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", writable: true);
        key?.DeleteValue("CozyDesk", throwOnMissingValue: false);
    }

    public void OpenSettings()
    {
        if (IsWindow(_settings)) { PostMessageW(_settings, Ipc.Command, Ipc.OpenSettings, 0); return; }
        using var process = Process.Start(Environment.ProcessPath!, "--settings");
    }

    void SendStatus()
    {
        if (_settings == 0) return;
        if (!IsWindow(_settings)) { _settings = 0; return; }
        int particles = 0;
        foreach (var s in _screens) if (Active(s)) particles += s.Field.Count;
        var status = new EngineStatus
        {
            Config = _config, Fps = _fps, RamMb = PrivateMemoryMb(), CpuPercent = _cpuPercent,
            Particles = particles, State = _state, HotkeyOk = _hotkeyOk,
            Scene = _scene, Falling = !_dry, Local = _local, Focus = _companions.Focus.Describe(Now), Link = _link.Describe(_config.Link), Friends = _link.Open ? _link.Brain.Friends : 0, Play = _playMode,
            Newer = _link.Open && _link.Brain.AnyNewer != 0, Away = _link.Brain.PetIsAway ? _link.Brain.NameOf(_link.Brain.Host) : "",
            Scrapbook = _journal.Book.Edition,
            Together = _link.Open && _link.Brain.All.Any(f => f.Version >= 3),
        };
        // The window reads the scrapbook from its file, so keep that up to date while it is open, every few seconds at most.
        if (_journal.Book.Dirty && Now >= _nextFlush) { _journal.Flush(); _nextFlush = Now + 5; }
        SendText(_settings, Ipc.Status, JsonSerializer.Serialize(status, CozyJson.Default.EngineStatus), _hwnd);
    }

    // ---------------------------------------------------------------- messages

    [UnmanagedCallersOnly]
    static nint WndProc(nint h, uint m, nint w, nint l)
    {
        if (s_instance is { } app && app._hwnd == h && app.Handle(m, w, l)) return 1;
        return DefWindowProcW(h, m, w, l);
    }

    bool Handle(uint message, nint w, nint l)
    {
        if (message == _taskbarCreated)
        {
            _tray.Forget();
            Changed();
            return true;
        }
        switch (message)
        {
            case WM_HOTKEY:
                _config.Enabled = !_config.Enabled;
                Changed();
                return true;
            case TrayIcon.CallbackMessage:
                uint what = (uint)l & 0xFFFF;
                if (what == 0x400 /* NIN_SELECT */) { _config.Enabled = !_config.Enabled; Changed(); }
                else if (what == 0x7B /* WM_CONTEXTMENU */) ShowMenu();
                return true;
            case WM_TIMER:
                Step(); // keeps the weather moving while the menu's own message loop is running
                return true;
            case Ipc.Command:
                if (w == Ipc.OpenSettings) OpenSettings();
                else if (w == Ipc.Toggle) { _config.Enabled = !_config.Enabled; Changed(); }
                else if (w == Ipc.Sweep) Sweep();
                else if (w == Ipc.Visit) _visitors.Summon();
                else if (w == Ipc.Reload) LoadPacks();
                else if (w == Ipc.Focus) SetFocus(Math.Abs((int)l), together: l < 0);
                else if (w == Ipc.Gust) _link.SendGust(_dry ? Weather.Sakura : _scene.Weather, Now);
                else if (w == Ipc.SendVisit) SendVisit();
                else if (w == Ipc.Play) _playMode = !_playMode;
                else if (w == Ipc.LookOver) OpenLookout(Friend);
                else if (w == Ipc.Fight) StartFight(Friend);
                else if (w == Ipc.Recall) _link.Recall(Now);
                else if (w == Ipc.Quit) _quit = true;
                return true;
            case WM_COPYDATA:
                var (kind, text) = ReadText(l);
                if (kind == Ipc.Hello) { _settings = w; SendStatus(); }
                else if (kind == Ipc.ApplyConfig)
                    try { Apply(CozyConfig.FromJson(text)); }
                    catch (Exception e) when (e is JsonException or InvalidOperationException) { return false; }
                return true;
            case WM_DISPLAYCHANGE:
                FindScreens();
                _nextPolicy = 0;
                return false;
            case WM_WTSSESSION_CHANGE:
                if (w == 7 /* LOCK */) _locked = true;
                else if (w == 8 /* UNLOCK */) _locked = false;
                else return true;
                UpdatePolicy();
                return true;
            case WM_POWERBROADCAST:
                if (w == 0x8013 /* PBT_POWERSETTINGCHANGE */) _displayOff = *(int*)(l + 20) == 0;
                _nextPolicy = 0;
                return true;
            case WM_ENDSESSION when w != 0:
                _store.Save(_config);
                return true;
        }
        return false;
    }

    void ShowMenu()
    {
        if (_inMenu) return;
        _inMenu = true;
        SetTimer(_hwnd, 1, (uint)(1000 / _config.TargetFps), 0);
        var result = _tray.ShowMenu(_config, _scene, _playMode);
        KillTimer(_hwnd, 1);
        _inMenu = false;
        if (result == MenuResult.Changed) Changed();
        else if (result == MenuResult.Play) _playMode = !_playMode;
        else if (result == MenuResult.Sweep) Sweep();
        else if (result == MenuResult.Open) OpenSettings();
        else if (result == MenuResult.Quit) _quit = true;
    }

    string? _askedAbout;
    double _nextFlush;

    void ShowPetMenu(string id)
    {
        if (_inMenu) return;
        _inMenu = true;
        SetTimer(_hwnd, 1, (uint)(1000 / _config.TargetFps), 0);
        var friends = _link.Open ? _link.Brain.All.ToList() : [];
        var (choice, friend) = _tray.ShowPetMenu(_companions.Focus, Now, _companions.Count > 1, _playMode, friends);
        KillTimer(_hwnd, 1);
        _inMenu = false;
        if (friend == 0 && friends.Count > 0) friend = Friend;
        switch (choice)
        {
            case PetChoice.Focus25: SetFocus(25); break;
            case PetChoice.Focus50: SetFocus(50); break;
            case PetChoice.Together25: SetFocus(25, together: true); break;
            case PetChoice.Together50: SetFocus(50, together: true); break;
            case PetChoice.Stop: SetFocus(0); break;
            case PetChoice.Nap: _companions.Suggest(Company.Nap); break;
            case PetChoice.Play: _companions.Suggest(Company.Tag); break;
            case PetChoice.Open: OpenSettings(); break;
            case PetChoice.PlayMode: _playMode = !_playMode; break;
            case PetChoice.Visit: SendVisit(to: friends.Count > 1 ? friend : 0); break;
            case PetChoice.Sleepover: SendVisit(sleepover: true, to: friends.Count > 1 ? friend : 0); break;
            case PetChoice.Fight: StartFight(friend); break;
            case PetChoice.LookOver: OpenLookout(friend); break;
            case PetChoice.Gust: _link.SendGust(_dry ? Weather.Sakura : _scene.Weather, Now); break;
            case PetChoice.Hide:
                // The last one out switches the companion off, so it can be switched back on the same way.
                if (_config.Companion.Pets.Count > 1) _config.Companion.Pets.RemoveAll(p => p.Id == id);
                else _config.Companion.Visible = false;
                Changed();
                break;
        }
    }

    void ShowGuestMenu()
    {
        if (_inMenu) return;
        _inMenu = true;
        SetTimer(_hwnd, 1, (uint)(1000 / _config.TargetFps), 0);
        ulong from = _link.Brain.GuestFrom;
        var choice = _tray.ShowGuestMenu(_link.Brain.NameOf(from), _link.Brain.Speaks2(from));
        KillTimer(_hwnd, 1);
        _inMenu = false;
        switch (choice)
        {
            case PetChoice.SendHome: _companions.SendGuestHome(); break;
            case PetChoice.Fight: StartFight(from); break;
            case PetChoice.LookOver: OpenLookout(from); break;
        }
    }

    // ---------------------------------------------------------------- focus and packs

    /// <param name="together">Ask everyone linked to join in.</param>
    void SetFocus(int minutes, bool together = false)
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
        if (begins && with.Length > 0) _tray.Notify("Time for a break", $"You and {with} did {timer.Minutes} minutes of focus. Take {timer.MinutesLeft(Now)}.");
        else if (begins) _tray.Notify("Time for a break", $"That was {timer.Minutes} minutes of focus. Take {timer.MinutesLeft(Now)}.");
        else _tray.Notify("Break over", "Right-click a companion when you're ready for another round.");
        if (!begins) return;
        _companions.Celebrate();
        foreach (var s in _screens)
            if (s.Home && Active(s))
            {
                foreach (var (x, y) in _companions.Heads()) s.Field.Celebrate(x, y);
                if (!_companions.Visible) s.Field.Celebrate(s.Bounds.Width / 2f, s.Ground - s.Bounds.Top - 60 * s.Scale, 80);
            }
    }

    void LoadPacks()
    {
        _packs = PackLoader.Load(System.IO.Path.Combine(_store.Directory, "Packs"));
        _companions.SetPacks(_packs);
        _visitors.Clear();
        _visitors.Packs = [.. _packs.Where(p => p.Type == PackType.Visitor)];
        _graphics?.DropAnimals();
        _nextPolicy = 0;
    }

    // ---------------------------------------------------------------- benchmark

    string? _benchFile;
    double _benchSeconds, _benchStart, _benchFrom = double.PositiveInfinity;
    TimeSpan _benchCpu;
    long _benchAllocated;
    int _benchCollections;
    bool _benchMeasuring;

    /// <summary>Measures the current config after a 12 second warm-up, writes JSON, then exits.</summary>
    public void StartBenchmark(int seconds, string file) =>
        (_benchFile, _benchSeconds, _benchFrom) = (file, seconds, Now + 12);

    void BenchmarkTick(double now)
    {
        if (_benchFile is null || now < _benchFrom) return;
        if (!_benchMeasuring)
        {
            (_benchMeasuring, _benchFrom, _benchStart) = (true, now + _benchSeconds, now);
            (_benchCpu, _benchAllocated, _benchCollections) = (Environment.CpuUsage.TotalTime, GC.GetAllocatedBytesForCurrentThread(), GC.CollectionCount(0));
            return;
        }
        double elapsed = now - _benchStart, cpu = (Environment.CpuUsage.TotalTime - _benchCpu).TotalSeconds;
        int particles = 0;
        int ledges = 0;
        foreach (var s in _screens) { particles += s.Field.Count; ledges += s.Field.Ledges.Length; }
        FormattableString json = $$"""{"state":"{{_state}}","mode":"{{_config.FrameMode}}","weather":"{{_config.Scene.Weather}}","screens":{{_screens.Count}},"particles":{{particles}},"ledges":{{ledges}},"fps":{{_fps:0.0}},"ramMb":{{PrivateMemoryMb():0.0}},"cpuPercentOfOneCore":{{cpu / elapsed * 100:0.00}},"cpuPercentTaskManager":{{cpu / elapsed / Environment.ProcessorCount * 100:0.000}},"allocatedBytesPerSecond":{{(GC.GetAllocatedBytesForCurrentThread() - _benchAllocated) / elapsed:0}},"collections":{{GC.CollectionCount(0) - _benchCollections}}}""";
        File.WriteAllText(_benchFile, FormattableString.Invariant(json));
        _quit = true;
    }

    public void Dispose()
    {
        _tray.Dispose();
        _soundscape.Dispose();
        _link.Dispose();
        _strip.Dispose();
        _aimStrip?.Dispose();
        _panel?.Dispose();
        _lookout?.Dispose();
        _companions.Dispose();
        _journal.Flush();
        ReleaseGraphics();
        s_instance = null;
        DestroyWindow(_hwnd);
    }
}
