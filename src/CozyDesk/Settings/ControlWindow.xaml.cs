using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using CozyDesk.Core;
using CozyDesk.Engine;

namespace CozyDesk.Settings;

/// <summary>
/// The control window. It edits a copy of the config and sends it to the engine, which applies and saves it;
/// changes made elsewhere (tray, hotkey, dragging the companion) come back in the engine's status message.
/// </summary>
public partial class ControlWindow : Window
{
    readonly List<Action> _refresh = [];
    readonly DispatcherTimer _push = new() { Interval = TimeSpan.FromMilliseconds(40) };
    readonly DispatcherTimer _connect = new() { Interval = TimeSpan.FromSeconds(1) };
    CozyConfig _config = ConfigStore.Default().Load();
    nint _hwnd, _engine;
    bool _refreshing, _hotkeyOk = true, _naming;
    Button? _hotkeyButton;
    StackPanel _screenCard = null!;
    UniformGrid _petGrid = null!;
    readonly List<(ToggleButton Tile, Func<bool> Chosen)> _petTiles = [];
    List<Pack> _packs = [];
    Scene _shown = new();
    bool _falling = true;

    public ControlWindow()
    {
        InitializeComponent();
        using (var icon = typeof(ControlWindow).Assembly.GetManifestResourceStream("cozy.ico")!)
        {
            var frames = new IconBitmapDecoder(icon, BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames;
            Logo.Source = frames[4];
            Icon = frames[3];
        }
        OnUserCheck(Master, on => _config.Enabled = on);
        BuildPages();
        Refresh();
        _push.Tick += (_, _) => Push();
        _connect.Tick += (_, _) => Connect();
    }

    // ---------------------------------------------------------------- engine link

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        _hwnd = new WindowInteropHelper(this).Handle;
        HwndSource.FromHwnd(_hwnd).AddHook(Hook);
        int round = 2;
        DwmSetWindowAttribute(_hwnd, 33 /* WINDOW_CORNER_PREFERENCE */, ref round, 4); // ignored on Windows 10
        Connect();
        _connect.Start();
    }

    void Connect()
    {
        if (_engine != 0 && Native.IsWindow(_engine)) return;
        _engine = Native.FindWindowW(Ipc.EngineClass, null);
        if (_engine != 0) Native.SendText(_engine, Ipc.Hello, "", _hwnd);
        else StateText.Text = "Starting the weather engine…";
    }

    nint Hook(nint hwnd, int message, nint w, nint l, ref bool handled)
    {
        if (message == Native.WM_COPYDATA)
        {
            var (kind, text) = Native.ReadText(l);
            handled = true;
            if (kind == Ipc.Status && JsonSerializer.Deserialize(text, CozyJson.Default.EngineStatus) is { } status)
                Dispatcher.BeginInvoke(() => Show(status)); // answer the engine first, draw later
            return 1;
        }
        if (message == Native.WM_DISPLAYCHANGE) Dispatcher.BeginInvoke(Refresh);
        if (message == (int)Ipc.Command && w == Ipc.OpenSettings)
        {
            handled = true;
            if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
            Activate();
        }
        return 0;
    }

    void Show(EngineStatus s)
    {
        _hotkeyOk = s.HotkeyOk;
        bool running = s.State == "Running";
        bool changed = s.Scene.Weather != _shown.Weather || s.Falling != _falling;
        (_shown, _falling) = (s.Scene, s.Falling);
        if (changed && !_push.IsEnabled) Refresh();
        StateText.Text = running && s.Local.Length > 0 ? s.Local : running ? $"{s.Particles:N0} particles drifting by" : s.State == "Off" ? $"Off. Press {s.Config.Hotkey} to switch on" : s.State;
        _focusText.Text = s.Focus.Length > 0 ? s.Focus : "Your companions get out a book or a laptop and keep you company";
        _linkText.Text = s.Link;
        _visitButton.IsEnabled = _gustButton.IsEnabled = s.Friends > 0;
        _togetherButtons.Visibility = s.Together ? Visibility.Visible : Visibility.Collapsed;
        if (s.Scrapbook != _scrapbookEdition)
        {
            _scrapbookEdition = s.Scrapbook;
            if (ScrapbookPage.Visibility == Visibility.Visible) BuildScrapbook();
        }
        _lookButton.IsEnabled = _fightButton.IsEnabled = s.Newer;
        _recallButton.IsEnabled = s.Newer && s.Away.Length > 0;
        _recallButton.Content = s.Away.Length > 0 ? $"Call back from {s.Away}'s" : "Call back";
        _playButton.Content = s.Play ? "Stop play mode" : "Start play mode";
        Dot.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, running ? "Good" : "Muted");
        Badge.Text = string.Create(CultureInfo.CurrentCulture, $"{s.Fps:0} FPS  ·  {s.RamMb:0} MB RAM  ·  {s.CpuPercent:0.0}% CPU");
        // Don't fight the user: their unsent or in-progress edits win.
        if (!_push.IsEnabled && Mouse.LeftButton == MouseButtonState.Released && !_naming && s.Config.ToJson() != _config.ToJson())
        {
            _config = s.Config.Sanitize();
            Refresh();
        }
        else UpdateHotkeyButton();
    }

    void Edited()
    {
        if (_refreshing) return;
        _push.Start();
        UpdatePresetSelection();
        UpdateSweepButton();
        EcoText.Text = EcoLabel();
    }

    void Push()
    {
        _push.Stop();
        if (_engine != 0) Native.SendText(_engine, Ipc.ApplyConfig, _config.ToJson(), _hwnd);
    }

    protected override void OnClosed(EventArgs e)
    {
        if (_push.IsEnabled) Push();
        base.OnClosed(e);
    }

    // ---------------------------------------------------------------- pages

    void BuildPages()
    {
        foreach (var weather in Enum.GetValues<Weather>())
        {
            var icon = new System.Windows.Shapes.Path
            {
                Data = Icons.For(weather), Width = 24, Height = 24, StrokeThickness = 1.6, Margin = new(0, 0, 0, 5),
                StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round,
            };
            icon.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, "Accent");
            string name = weather.ToString();
            var tile = new RadioButton
            {
                Style = (Style)FindResource("Tile"), GroupName = "Weather",
                Content = new StackPanel { Children = { icon, new TextBlock { Text = name, HorizontalAlignment = HorizontalAlignment.Center } } },
            };
            AutomationProperties.SetName(tile, name);
            OnUserCheck(tile, _ => { bool mirrored = _config.LocalWeather.Enabled; _config.LocalWeather.Enabled = false; bool custom = _config.Scene.Particles.Length > 0; _config.Scene.Weather = weather; _config.Scene.Particles = ""; if (mirrored || custom) Refresh(); });
            _refresh.Add(() => tile.IsChecked = Mirroring ? _falling && _shown.Weather == weather : _config.Scene.Particles.Length == 0 && _config.Scene.Weather == weather);
            WeatherTiles.Children.Add(tile);
        }

        _particleCard = Card(LookPage);
        BuildParticles();
        _refresh.Add(() => { foreach (var (tile, chosen) in _particleTiles) tile.IsChecked = chosen(); });
        BuildLocalWeather(Card(LookPage));
        var particles = Card(LookPage);
        Slider(particles, "Density", 1, 100, 1, v => v < 12 ? "A few" : v > 88 ? "Blizzard" : $"{v:0}%", () => _config.Scene.Density, v => _config.Scene.Density = v);
        Slider(particles, "Opacity", 5, 100, 1, v => $"{v:0}%", () => _config.Scene.Opacity, v => _config.Scene.Opacity = v);
        Slider(particles, "Size", 0.5, 2.5, 0.05, v => $"{v:0.00}×", () => _config.Scene.Size, v => _config.Scene.Size = v);
        var motion = Card(LookPage);
        Slider(motion, "Fall speed", 0.25, 3, 0.05, v => $"{v:0.00}×", () => _config.Scene.FallSpeed, v => _config.Scene.FallSpeed = v);
        Slider(motion, "Wind", -100, 100, 5, v => v == 0 ? "Still" : v < 0 ? $"← {-v:0}" : $"{v:0} →", () => _config.Scene.Wind, v => _config.Scene.Wind = v);
        Slider(motion, "Gustiness", 0, 100, 5, v => $"{v:0}%", () => _config.Scene.Gust, v => _config.Scene.Gust = v);
        Slider(motion, "Ramp-up time", 0, 20, 1, v => v == 0 ? "Instant" : $"{v:0} s", () => _config.Scene.RampSeconds, v => _config.Scene.RampSeconds = v);
        var touches = Card(LookPage);
        Toggle(touches, "Pile up on the taskbar", "Snow, petals and leaves settle there", () => _config.Scene.Accumulate, v => _config.Scene.Accumulate = v);
        Toggle(touches, "Settle on windows too", "Low window tops, chat boxes and player bars. Finds them by looking at your windows; nothing is saved or sent", () => _config.SettleOnWindows, v => _config.SettleOnWindows = v);
        Toggle(touches, "Melt on its own", "Otherwise it stays until you clear it", () => _config.AutoMelt, v => _config.AutoMelt = v);
        Toggle(touches, "Frosted corners", "Ice creeps in when snow reaches Blizzard", () => _config.FrostedCorners, v => _config.FrostedCorners = v);
        Toggle(touches, "Fairy lights", "Strung along the top of the screen", () => _config.Scene.FairyLights, v => _config.Scene.FairyLights = v);

        var pet = Card(PetsPage);
        Toggle(pet, "Desk companions", "Pick up to three for the taskbar, and any flyers you like", () => _config.Companion.Visible, v => _config.Companion.Visible = v);
        _petGrid = new UniformGrid { Columns = 5, Margin = new(-4, 8, -4, 2) };
        pet.Children.Add(_petGrid);
        BuildPets();
        _refresh.Add(() => { foreach (var (tile, chosen) in _petTiles) tile.IsChecked = chosen(); });
        _sizes = new StackPanel { Margin = new(0, 4, 0, 0) };
        pet.Children.Add(_sizes);
        _refresh.Add(BuildSizes);
        BuildArea(pet);
        var tips = Note("Drag to move, click to pet, right-click for a focus timer");
        tips.Margin = new(0, 4, 0, 4);
        pet.Children.Add(tips);
        Toggle(pet, "Extra detail when large", $"Redrawn with more pixels from {CompanionArt.DetailedFrom:0.#}× up", () => _config.Companion.Detailed, v => _config.Companion.Detailed = v);
        Toggle(pet, "Explore", "Stroll about, leap onto low windows and play together. The gecko takes the walls", () => _config.Companion.Roam, v => _config.Companion.Roam = v);
        pet = Card(PetsPage);
        Toggle(pet, "Follow the window I'm using", "Your first pet hops up onto it. Needs a window that isn't maximized", () => _config.Companion.Follow, v => _config.Companion.Follow = v);
        Slider(pet, "Bedtime", 0, 30, 1, v => v == 0 ? "Never" : $"{v:0} min", () => _config.Companion.SleepyMinutes, v => _config.Companion.SleepyMinutes = (int)v);
        pet.Children.Add(Note("They tuck in under blankets when you've been away this long, and stretch when you're back"));
        Toggle(pet, "Speech bubbles", "Hearts, notes and snowflakes instead of words", () => _config.Companion.Emotes, v => _config.Companion.Emotes = v);
        Toggle(pet, "Throw snowballs", "Hold Ctrl+Shift and drag from the taskbar's top edge. Cats, foxes and friends give chase", () => _config.Companion.Toss, v => _config.Companion.Toss = v);
        _playButton = new Button { Style = (Style)FindResource("PillButton"), Content = "Start play mode", HorizontalAlignment = HorizontalAlignment.Left, Margin = new(0, 4, 0, 6), ToolTip = "Throw without holding any keys" };
        _playButton.Click += (_, _) => Tell(Ipc.Play);
        pet.Children.Add(_playButton);
        Toggle(pet, "Idle antics", "Now and then a yawn, a stretch, a chase, or a snowflake caught on the nose. The owl hoots at midnight if sound is on", () => _config.Companion.Antics, v => _config.Companion.Antics = v);
        Toggle(pet, "Milestones", "A little bubble when a count in your scrapbook reaches a round number", () => _config.Companion.Milestones, v => _config.Companion.Milestones = v);
        Toggle(pet, "Holiday accents", "Party hats on New Year's Day, hearts on Valentine's, pumpkins at Halloween and Santa hats from 20 to 26 December", () => _config.Companion.Holidays, v => _config.Companion.Holidays = v);

        var focus = Card(PetsPage);
        focus.Children.Add(Label("Focus timer"));
        var left = Note("");
        focus.Children.Add(left);
        _focusText = left;
        var timers = new StackPanel { Orientation = Orientation.Horizontal, Margin = new(0, 8, 0, 4) };
        foreach (var (text, minutes) in new[] { ("25 min", 25), ("50 min", 50), ("Stop", 0) })
        {
            var start = new Button { Style = (Style)FindResource("PillButton"), Content = text, Margin = new(0, 0, 8, 0) };
            AutomationProperties.SetName(start, minutes > 0 ? $"Focus for {minutes} minutes" : "Stop the focus timer");
            start.Click += (_, _) => Tell(Ipc.Focus, minutes);
            timers.Children.Add(start);
        }
        focus.Children.Add(timers);
        _togetherButtons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new(0, 0, 0, 4) };
        foreach (int minutes in new[] { 25, 50 })
        {
            var start = new Button { Style = (Style)FindResource("PillButton"), Content = $"Together, {minutes} min", Margin = new(0, 0, 8, 0), ToolTip = "Everyone linked under Cozy window is asked to join in" };
            AutomationProperties.SetName(start, $"Focus together for {minutes} minutes");
            start.Click += (_, _) => Tell(Ipc.Focus, -minutes);
            _togetherButtons.Children.Add(start);
        }
        focus.Children.Add(_togetherButtons);
        Toggle(focus, "Chime", "A few soft bells when it's time for a break", () => _config.FocusChime, v => _config.FocusChime = v);

        BuildLink(Card(ExtrasPage));
        var visitors = Card(ExtrasPage);
        Toggle(visitors, "Seasonal visitors", "Animals that suit the weather fly over or wander past", () => _config.Visitors.Enabled, v => _config.Visitors.Enabled = v);
        Slider(visitors, "Their size", 0.5, 3, 0.1, v => $"{v:0.0}×", () => _config.Visitors.Size, v => _config.Visitors.Size = v);
        Slider(visitors, "Group size", 1, Visitors.MaxGroup, 1, v => v == 1 ? "One" : $"Up to {v:0}", () => _config.Visitors.Group, v => _config.Visitors.Group = (int)v);
        Slider(visitors, "How often", 1, 30, 1, v => $"{v:0} min", () => _config.Visitors.Minutes, v => _config.Visitors.Minutes = v);
        var summon = new Button { Style = (Style)FindResource("PillButton"), Content = "Call some over", HorizontalAlignment = HorizontalAlignment.Left, Margin = new(0, 6, 0, 2) };
        summon.Click += (_, _) => Tell(Ipc.Visit);
        visitors.Children.Add(summon);
        BuildPackCard(Card(ExtrasPage));


        var sound = Card(ExtrasPage);
        Toggle(sound, "Ambient sound", "Synthesized live, no audio files", () => !_config.Sound.Muted, v => _config.Sound.Muted = !v);
        Slider(sound, "Volume", 0, 100, 1, v => $"{v:0}%", () => _config.Sound.Volume, v => _config.Sound.Volume = v);
        Slider(sound, "Soft rain", 0, 100, 1, v => $"{v:0}%", () => _config.Sound.Rain, v => _config.Sound.Rain = v);
        Slider(sound, "Fireplace", 0, 100, 1, v => $"{v:0}%", () => _config.Sound.Fire, v => _config.Sound.Fire = v);
        Slider(sound, "Gentle wind", 0, 100, 1, v => $"{v:0}%", () => _config.Sound.Wind, v => _config.Sound.Wind = v);

        _screenCard = Card(SystemPage);
        _refresh.Add(BuildScreens);

        var performance = Card(SystemPage);
        performance.Children.Add(Label("Frame rate"));
        var modes = new UniformGrid { Rows = 1, Margin = new(-2, 6, -2, 4) };
        foreach (var (mode, text) in new[] { (FrameMode.Eco, "Cozy Eco · 24"), (FrameMode.Balanced, "Balanced · 30"), (FrameMode.Smooth, "Smooth · 60") })
        {
            var segment = new RadioButton { Style = (Style)FindResource("Segment"), GroupName = "Fps", Content = text, FontSize = 12 };
            OnUserCheck(segment, _ => _config.FrameMode = mode);
            _refresh.Add(() => segment.IsChecked = _config.FrameMode == mode);
            modes.Children.Add(segment);
        }
        performance.Children.Add(modes);
        var calm = Card(SystemPage);
        Toggle(calm, "Reading bubble", "Nothing drifts across the space around your mouse pointer", () => _config.ReadingBubble, v => _config.ReadingBubble = v);
        Toggle(calm, "Hide from screen sharing", "Only you see CozyDesk. Meetings, recordings and screenshots show a plain desktop", () => _config.HideFromCapture, v => _config.HideFromCapture = v);

        var pause = Card(SystemPage);
        Toggle(pause, "Pause for fullscreen apps", "Games and films get the screen to themselves", () => _config.PauseOnFullscreen, v => _config.PauseOnFullscreen = v);
        Toggle(pause, "Pause in battery saver", null, () => _config.PauseOnBatterySaver, v => _config.PauseOnBatterySaver = v);
        Slider(pause, "Pause on battery below", 0, 100, 5, v => v == 0 ? "Never" : $"{v:0}%", () => _config.BatteryThreshold, v => _config.BatteryThreshold = (int)v);

        BuildUpdates(Card(SystemPage));

        var general = Card(SystemPage);
        Toggle(general, "Start with Windows", null, () => _config.StartWithWindows, v => _config.StartWithWindows = v);
        _hotkeyButton = new Button { Style = (Style)FindResource("PillButton"), ToolTip = "Click, then press a new shortcut" };
        _hotkeyButton.Click += (_, _) => CaptureHotkey();
        Row(general, "Toggle shortcut", null, _hotkeyButton);
        _refresh.Add(UpdateHotkeyButton);
    }

    /// <summary>
    /// Listens to state changes rather than clicks, because screen readers toggle without clicking.
    /// Radio buttons report only being chosen; the one that lost the selection stays quiet.
    /// </summary>
    void OnUserCheck(ToggleButton button, Action<bool> action)
    {
        void Run(bool on)
        {
            if (_refreshing) return;
            action(on);
            Edited();
        }
        button.Checked += (_, _) => Run(true);
        if (button is not RadioButton) button.Unchecked += (_, _) => Run(false);
    }

    /// <summary>A small map of the connected monitors, laid out as they are in Windows. Hidden when there is only one.</summary>
    void BuildScreens()
    {
        const double maxWidth = 330, maxHeight = 92;
        _screenCard.Children.Clear();
        var displays = Displays.List();
        ((Border)_screenCard.Parent).Visibility = displays.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
        if (displays.Count < 2) return;

        int home = Displays.HomeIndex(displays, _config.Monitor);
        bool missing = _config.Monitor.Length > 0 && !displays.Exists(d => d.Id.Equals(_config.Monitor, StringComparison.OrdinalIgnoreCase));
        _screenCard.Children.Add(Label("Screen"));
        _screenCard.Children.Add(Note(missing ? "Your chosen screen is unplugged, so the main one is used for now" : "Where the weather and companion appear"));

        int left = displays.Min(d => d.Bounds.Left), top = displays.Min(d => d.Bounds.Top);
        double width = displays.Max(d => d.Bounds.Right) - left, height = displays.Max(d => d.Bounds.Bottom) - top;
        double scale = Math.Min(maxWidth / width, maxHeight / height);
        var map = new Canvas { Width = width * scale, Height = height * scale, Margin = new(0, 10, 0, 4) };
        for (int i = 0; i < displays.Count; i++)
        {
            var d = displays[i];
            string size = $"{d.Bounds.Width}×{d.Bounds.Height}";
            var tile = new RadioButton
            {
                Style = (Style)FindResource("ScreenTile"), GroupName = "Screen", IsChecked = i == home,
                Width = d.Bounds.Width * scale, Height = d.Bounds.Height * scale, FontSize = 11,
                Content = new TextBlock { Text = d.Primary ? size + "\nWindows main" : size, TextAlignment = TextAlignment.Center },
            };
            AutomationProperties.SetName(tile, $"Screen {i + 1}, {size}{(d.Primary ? ", Windows main" : "")}");
            Canvas.SetLeft(tile, (d.Bounds.Left - left) * scale);
            Canvas.SetTop(tile, (d.Bounds.Top - top) * scale);
            OnUserCheck(tile, _ => _config.Monitor = d.Primary ? "" : d.Id);
            map.Children.Add(tile);
        }
        _screenCard.Children.Add(map);
        Toggle_(_screenCard, "Show on all monitors", "Companions stay on the chosen screen", _config.AllMonitors, v => { _config.AllMonitors = v; Refresh(); });

        for (int i = 0; i < displays.Count; i++)
        {
            if (i == home) continue;
            var d = displays[i];
            var own = _config.Screens.Find(s => s.Monitor.Equals(d.Id, StringComparison.OrdinalIgnoreCase));
            string now = own is null ? _config.AllMonitors ? "Same as main" : "Nothing" : !own.On ? "Nothing" : own.Scene is null ? "Same as main" : own.Name.Length > 0 ? own.Name : "Its own look";
            var choose = new Button { Style = (Style)FindResource("PillButton"), Content = now + "  ▾" };
            var menu = new ContextMenu { PlacementTarget = choose, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
            Choice("Nothing", new() { Monitor = d.Id, On = false });
            Choice("Same as main", new() { Monitor = d.Id });
            menu.Items.Add(new Separator());
            foreach (var preset in Preset.BuiltIn.Concat(_config.CustomPresets)) Choice(preset.Name, new() { Monitor = d.Id, Name = preset.Name, Scene = preset.Scene with { Particles = "" } });
            choose.Click += (_, _) => menu.IsOpen = true;
            Row(_screenCard, $"Screen {i + 1}", $"{d.Bounds.Width}×{d.Bounds.Height}", choose);
            AutomationProperties.SetName(choose, $"Screen {i + 1}: {now}");

            void Choice(string name, ScreenScene what)
            {
                var item = new MenuItem { Header = name.Replace("_", "__"), IsChecked = name == now };
                item.Click += (_, _) =>
                {
                    _config.Screens.RemoveAll(s => s.Monitor.Equals(d.Id, StringComparison.OrdinalIgnoreCase));
                    _config.Screens.Add(what);
                    Edited();
                    Refresh();
                };
                menu.Items.Add(item);
            }
        }
    }

    /// <summary>A switch inside something that is rebuilt on every refresh, so it must not register itself.</summary>
    void Toggle_(Panel parent, string label, string hint, bool on, Action<bool> set)
    {
        var box = new ToggleButton { Style = (Style)FindResource("Switch"), IsChecked = on };
        OnUserCheck(box, set);
        Row(parent, label, hint, box);
    }

    StackPanel _sizes = null!;
    Button _playButton = null!;
    string _sized = "";

    /// <summary>One slider for each pet that is here, and one for the flyers together.</summary>
    void BuildSizes()
    {
        string who = string.Join(',', _config.Companion.Pets.Select(p => p.Id)) + _config.Friends.Any;
        if (who != _sized)
        {
            _sized = who;
            _sizes.Children.Clear();
            foreach (var spot in _config.Companion.Pets)
            {
                string id = spot.Id, name = Enum.TryParse<CompanionKind>(id, out var kind) ? NameOf(kind) : _packs.Find(p => p.PetId == id)?.Name ?? id[Pack.IdPrefix.Length..];
                // Looked up each time, because the engine sends back a fresh copy of the settings.
                AddSize(name + " size", () => _config.Companion.Pets.Find(p => p.Id == id)?.Size ?? 1, v => { if (_config.Companion.Pets.Find(p => p.Id == id) is { } pet) pet.Size = v; });
            }
            if (_config.Friends.Any) AddSize("Flyers' size", () => _config.Companion.Size, v => _config.Companion.Size = v);
        }
        foreach (var (slider, get) in _sizeSliders) slider.Value = get();
    }

    readonly List<(Slider, Func<double>)> _sizeSliders = [];

    void AddSize(string label, Func<double> get, Action<double> set)
    {
        if (_sizes.Children.Count == 0) _sizeSliders.Clear();
        int registered = _refresh.Count;
        Slider(_sizes, label, 1, 4, 0.25, v => $"{v:0.##}×", get, set);
        _refresh[registered]();
        _later.Add(() => _refresh.RemoveRange(registered, 1)); // these come and go, so they are refreshed from here instead
        var row = (Grid)_sizes.Children[^1];
        _sizeSliders.Add((row.Children.OfType<Slider>().First(), get));
    }

    readonly List<Action> _later = [];

    /// <summary>Visiting a friend on the same network.</summary>
    void BuildLink(StackPanel card)
    {
        Toggle(card, "Cozy window", "Link with a friend's CozyDesk: pets visit, and you can send each other a gust", () => _config.Link.Enabled, v =>
        {
            _config.Link.Enabled = v;
            if (v && _config.Link.Room.Length == 0) _config.Link.Room = LinkSeal.NewRoom();
            Refresh();
        });
        var details = new StackPanel();
        card.Children.Add(details);
        _linkText = Note("");
        _linkText.Margin = new(0, 4, 0, 10);
        details.Children.Add(_linkText);

        var room = Field("Room code");
        details.Children.Add(Label("Room code"));
        details.Children.Add(Note("You both need the same one. Share it privately: anyone who has it can join"));
        var copy = new Button { Style = (Style)FindResource("PillButton"), Content = "Copy", Margin = new(8, 0, 0, 0) };
        copy.Click += (_, _) => Say(copy, CopyText(_config.Link.Room) ? "Copied!" : "Busy");
        DockPanel.SetDock(copy, Dock.Right);
        details.Children.Add(new DockPanel { Margin = new(0, 5, 0, 8), Children = { copy, room } });

        var name = Field("Your name");
        details.Children.Add(Label("Your name"));
        details.Children.Add(Note("What your friend sees. Leave it empty to stay \"a friend\""));
        name.Margin = new(0, 5, 0, 8);
        details.Children.Add(name);

        var address = Field("Friend's address");
        details.Children.Add(Label("Friend's address (optional)"));
        details.Children.Add(Note("Not needed on the same Wi-Fi or network. Over the internet, everyone installs a VPN such as Tailscale. Each of you enters one friend's address, and the rest of the group is found from there"));
        address.Margin = new(0, 5, 0, 8);
        details.Children.Add(address);

        Commit(room, () => _config.Link.Room, v => _config.Link.Room = v);
        Commit(name, () => _config.Link.Name, v => _config.Link.Name = LinkSeal.CleanName(v));
        Commit(address, () => _config.Link.Address, v => _config.Link.Address = v);
        Toggle(details, "Come and go by themselves", "A pet goes visiting every 10 to 25 minutes", () => _config.Link.Visits, v => _config.Link.Visits = v);
        Toggle(details, "Sleepovers", "Pets you send stay over until you call them back", () => _config.Link.Sleepover, v => _config.Link.Sleepover = v);

        details.Children.Add(Label("Postcard"));
        details.Children.Add(Note($"A line of up to {Postcard.MaxNote} letters and a little gift, for the next pet you send. It goes once"));
        var postcard = Field("Postcard note");
        postcard.MaxLength = Postcard.MaxNote;
        postcard.Margin = new(0, 5, 0, 6);
        details.Children.Add(postcard);
        Commit(postcard, () => _config.Link.Note, v => _config.Link.Note = Postcard.Clean(v));
        var gifts = new StackPanel { Orientation = Orientation.Horizontal, Margin = new(0, 0, 0, 6) };
        foreach (var gift in new[] { Gift.None, Gift.Coffee, Gift.Clover, Gift.Flower, Gift.Umbrella })
        {
            var tile = new ToggleButton
            {
                Style = (Style)FindResource("TileToggle"), Width = 54, Margin = new(0, 0, 6, 0), ToolTip = gift == Gift.None ? "No gift" : gift.ToString(),
                Content = gift == Gift.None ? new TextBlock { Text = "None", FontSize = 11 } : GiftPicture(gift),
            };
            AutomationProperties.SetName(tile, gift == Gift.None ? "No gift" : gift.ToString());
            OnUserCheck(tile, on => { _config.Link.Gift = on ? gift : Gift.None; Refresh(); });
            _refresh.Add(() => tile.IsChecked = _config.Link.Gift == gift);
            gifts.Children.Add(tile);
        }
        details.Children.Add(gifts);
        _visitButton = new Button { Style = (Style)FindResource("PillButton"), Content = "Send a pet over", Margin = new(0, 0, 8, 0), IsEnabled = false };
        _gustButton = new Button { Style = (Style)FindResource("PillButton"), Content = "Send a gust", IsEnabled = false };
        _visitButton.Click += (_, _) => Tell(Ipc.SendVisit);
        _gustButton.Click += (_, _) => Tell(Ipc.Gust);
        details.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Margin = new(0, 8, 0, 4), Children = { _visitButton, _gustButton } });
        _lookButton = new Button { Style = (Style)FindResource("PillButton"), Content = "Look over", Margin = new(0, 0, 8, 0), IsEnabled = false, ToolTip = "See your friend's weather and pets in a window" };
        _fightButton = new Button { Style = (Style)FindResource("PillButton"), Content = "Snowball fight", Margin = new(0, 0, 8, 0), IsEnabled = false, ToolTip = "Your companions face off on one of your taskbars" };
        _recallButton = new Button { Style = (Style)FindResource("PillButton"), Content = "Call back", IsEnabled = false, ToolTip = "Your companion comes home now" };
        _lookButton.Click += (_, _) => Tell(Ipc.LookOver);
        _fightButton.Click += (_, _) => Tell(Ipc.Fight);
        _recallButton.Click += (_, _) => Tell(Ipc.Recall);
        details.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Margin = new(0, 2, 0, 4), Children = { _lookButton, _fightButton, _recallButton } });
        details.Children.Add(Note("Up to 8 friends can share a room code. Right-click a pet to choose who to visit, look over at or challenge"));
        details.Children.Add(Note("Looking over, sleepovers, postcards, snowball fights and throwing through the screen's edge need CozyDesk 2.1 or later. Groups and focusing together need 3.0"));
        details.Children.Add(Note("Messages are encrypted and go straight to your friend, with no server. Windows may ask once whether to allow CozyDesk on your network"));
        _refresh.Add(() => details.Visibility = _config.Link.Enabled ? Visibility.Visible : Visibility.Collapsed);

        TextBox Field(string label)
        {
            var box = new TextBox { MaxLength = 80, Padding = new(7, 4, 7, 4), BorderThickness = new(1) };
            box.SetResourceReference(BackgroundProperty, "Raised");
            box.SetResourceReference(ForegroundProperty, "Ink");
            box.SetResourceReference(TextBoxBase.CaretBrushProperty, "Ink");
            box.SetResourceReference(BorderBrushProperty, "Track");
            AutomationProperties.SetName(box, label);
            return box;
        }
        // Saved on Enter or on leaving the box, not on every letter: each new room code means starting the link again.
        void Commit(TextBox box, Func<string> get, Action<string> set)
        {
            void Save()
            {
                if (box.Text.Trim() == get()) return;
                set(box.Text.Trim());
                box.Text = get();
                Edited();
            }
            box.LostFocus += (_, _) => Save();
            box.KeyDown += (_, e) => { if (e.Key == Key.Enter) Save(); };
            _refresh.Add(() => { if (!box.IsKeyboardFocused) box.Text = get(); });
        }
    }

    TextBlock _linkText = null!;
    Button _visitButton = null!, _gustButton = null!, _lookButton = null!, _fightButton = null!, _recallButton = null!;

    static Image GiftPicture(Gift gift)
    {
        var pixels = new uint[PostcardArt.GiftSize * PostcardArt.GiftSize];
        PostcardArt.DrawGift(pixels, PostcardArt.GiftSize, PostcardArt.GiftSize, 0, 0, gift);
        return Picture(pixels, PostcardArt.GiftSize, PostcardArt.GiftSize, 3, new(0, 2, 0, 2));
    }

    bool Mirroring => _config.LocalWeather.Active;
    Scene Showing => Mirroring ? _shown : _config.Scene;
    static string NameOf(CompanionKind kind) => kind == CompanionKind.RedPanda ? "Red panda" : kind.ToString();

    TextBlock _focusText = null!;
    StackPanel _togetherButtons = null!;
    int _scrapbookEdition = -1;
    StackPanel _particleCard = null!;
    readonly List<(ToggleButton Tile, Func<bool> Chosen)> _particleTiles = [];

    ToggleButton Tile(string name, Image portrait, Action<bool> choose)
    {
        var tile = new ToggleButton
        {
            Style = (Style)FindResource("TileToggle"), ToolTip = name.Length > 10 ? name : null,
            Content = new StackPanel { Children = { portrait, new TextBlock { Text = name, FontSize = 11, HorizontalAlignment = HorizontalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis } } },
        };
        AutomationProperties.SetName(tile, name);
        OnUserCheck(tile, on => { choose(on); Refresh(); });
        return tile;
    }

    /// <summary>One tile for every companion, built in or from a pack. Choosing a fourth lets the first one go.</summary>
    void BuildPets()
    {
        _petGrid.Children.Clear();
        _petTiles.Clear();
        foreach (var kind in Enum.GetValues<CompanionKind>()) Ground(NameOf(kind), kind.ToString(), Portrait(kind));
        foreach (var pack in _packs.Where(p => p.Type == PackType.Companion)) Ground(pack.Name, pack.PetId, Portrait(pack));
        Flyer("Butterfly", Animal.Butterfly, () => _config.Friends.Butterfly, on => _config.Friends.Butterfly = on);
        Flyer("Bee", Animal.Bee, () => _config.Friends.Bee, on => _config.Friends.Bee = on);
        Flyer("Bird", Animal.Songbird, () => _config.Friends.Bird, on => _config.Friends.Bird = on);

        void Ground(string name, string id, Image portrait) => Add(name, portrait, () => _config.Companion.Pets.Exists(p => p.Id == id), on =>
        {
            var pets = _config.Companion.Pets;
            if (on)
            {
                if (pets.Count >= Troupe.Max) pets.RemoveAt(0);
                pets.Add(new() { Id = id, Position = _config.Companion.FreeSpot() });
            }
            else if (pets.Count > 1 || _config.Friends.Any) pets.RemoveAll(p => p.Id == id); // somebody has to stay
        });
        void Flyer(string name, Animal kind, Func<bool> chosen, Action<bool> set) => Add(name, Portrait(kind), chosen, on =>
        {
            if (on || _config.Companion.Pets.Count > 0 || FlyerCount() > 1) set(on);
        });
        int FlyerCount() => (_config.Friends.Butterfly ? 1 : 0) + (_config.Friends.Bee ? 1 : 0) + (_config.Friends.Bird ? 1 : 0);
        void Add(string name, Image portrait, Func<bool> chosen, Action<bool> choose)
        {
            var tile = Tile(name, portrait, on => { choose(on); if (on) _config.Companion.Visible = true; });
            _petTiles.Add((tile, chosen));
            _petGrid.Children.Add(tile);
        }
    }

    /// <summary>Shown only when there is a particle pack to choose.</summary>
    void BuildParticles()
    {
        _particleCard.Children.Clear();
        _particleTiles.Clear();
        var packs = _packs.Where(p => p.Type == PackType.Particle).ToList();
        ((Border)_particleCard.Parent).Visibility = packs.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        _particleCard.Children.Add(Label("Your own particles"));
        _particleCard.Children.Add(Note("Pick a weather above to go back"));
        var row = new UniformGrid { Columns = 5, Margin = new(-4, 8, -4, 0) };
        foreach (var pack in packs)
        {
            var tile = Tile(pack.Name, Portrait(pack), on =>
            {
                _config.LocalWeather.Enabled = false;
                // They land and gather like leaves, so the raker clears them.
                (_config.Scene.Particles, _config.Scene.Weather) = (on ? pack.Id : "", Weather.Autumn);
            });
            _particleTiles.Add((tile, () => !Mirroring && _config.Scene.Particles == pack.Id));
            row.Children.Add(tile);
        }
        _particleCard.Children.Add(row);
    }

    void BuildPackCard(StackPanel card)
    {
        card.Children.Add(Label("Your own art"));
        var status = Note("");
        card.Children.Add(status);
        var open = new Button { Style = (Style)FindResource("PillButton"), Content = "Open folder", Margin = new(0, 0, 8, 0) };
        var reload = new Button { Style = (Style)FindResource("PillButton"), Content = "Reload" };
        card.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Margin = new(0, 8, 0, 4), Children = { open, reload } });
        open.Click += (_, _) =>
        {
            try
            {
                PackExamples.Write(PackFolder);
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(PackFolder) { UseShellExecute = true })?.Dispose();
            }
            catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception) { status.Text = "Couldn't open the folder: " + e.Message; }
        };
        reload.Click += (_, _) => { Load(); _sized = ""; BuildPets(); BuildParticles(); Refresh(); Tell(Ipc.Reload); };
        Load();
        BuildPets();
        BuildParticles();

        void Load()
        {
            var problems = new List<string>();
            _packs = PackLoader.Load(PackFolder, problems);
            string found = _packs.Count == 0 ? "Add companions, visitors and particles from a picture and a small text file. The folder has examples to copy."
                : _packs.Count == 1 ? $"1 pack loaded: {_packs[0].Name}" : $"{_packs.Count} packs loaded";
            status.Text = problems.Count == 0 ? found : found + "\n" + string.Join("\n", problems.Take(6).Select(p => "Skipped " + p));
        }
    }

    static string PackFolder => System.IO.Path.Combine(ConfigStore.Default().Directory, "Packs");

    static Image Portrait(Pack pack)
    {
        var pixels = pack.Frames[pack.Animations["idle"].Frames[0]];
        double zoom = Math.Min(2, 44.0 / Math.Max(pack.Width, pack.Height));
        return Picture(pixels, pack.Width, pack.Height, zoom, new(0, Math.Max(0, 44 - pack.Height * zoom), 0, 4));
    }

    /// <summary>A little map of the screen to say where the flyers should stay. Shown only when one is chosen.</summary>
    void BuildArea(StackPanel card)
    {
        var details = new StackPanel { Margin = new(0, 6, 0, 4) };
        card.Children.Add(details);

        const double mapWidth = 216;
        var map = new Canvas { Width = mapWidth, ClipToBounds = true, Cursor = Cursors.Hand, Margin = new(0, 8, 0, 4) };
        map.SetResourceReference(Panel.BackgroundProperty, "Raised");
        AutomationProperties.SetName(map, "Where they stay");
        var area = new Border { CornerRadius = new(5), BorderThickness = new(1.5), IsHitTestVisible = false };
        area.SetResourceReference(Border.BorderBrushProperty, "Accent");
        area.SetResourceReference(Border.BackgroundProperty, "Track");
        map.Children.Add(area);

        void Place()
        {
            var f = _config.Friends;
            (area.Width, area.Height) = (map.Width * f.AreaSize, map.Height * f.AreaSize);
            Canvas.SetLeft(area, Math.Clamp(map.Width * f.AreaX - area.Width / 2, 0, map.Width - area.Width));
            Canvas.SetTop(area, Math.Clamp(map.Height * f.AreaY - area.Height / 2, 0, map.Height - area.Height));
        }
        void MoveTo(Point p)
        {
            double half = _config.Friends.AreaSize / 2;
            _config.Friends.AreaX = Math.Round(Math.Clamp(p.X / map.Width, half, 1 - half), 3);
            _config.Friends.AreaY = Math.Round(Math.Clamp(p.Y / map.Height, half, 1 - half), 3);
            Place();
            Edited();
        }
        map.MouseLeftButtonDown += (_, e) => { map.CaptureMouse(); MoveTo(e.GetPosition(map)); e.Handled = true; };
        map.MouseMove += (_, e) => { if (map.IsMouseCaptured) MoveTo(e.GetPosition(map)); };
        map.MouseLeftButtonUp += (_, _) => map.ReleaseMouseCapture();
        details.Children.Add(Label("Where they stay"));
        details.Children.Add(Note("Drag the box around this map of your screen"));
        details.Children.Add(map);
        Slider(details, "Area", 0.15, 1, 0.05, v => v >= 1 ? "All" : $"{v * 100:0}%", () => _config.Friends.AreaSize, v => { _config.Friends.AreaSize = v; Place(); });
        _refresh.Add(() =>
        {
            var displays = Displays.List();
            int home = Displays.HomeIndex(displays, _config.Monitor);
            map.Height = home >= 0 && home < displays.Count ? mapWidth * displays[home].Bounds.Height / displays[home].Bounds.Width : mapWidth * 0.5625;
            Place();
            details.Visibility = _config.Friends.Any ? Visibility.Visible : Visibility.Collapsed;
        });
    }

    /// <summary>Asks GitHub only when the button is pressed. Downloading is left to the browser.</summary>
    void BuildUpdates(StackPanel card)
    {
        var current = typeof(ControlWindow).Assembly.GetName().Version ?? new(0, 0, 0);
        var check = new Button { Style = (Style)FindResource("PillButton"), Content = "Check for updates" };
        Row(card, "Version", null, check);
        AutomationProperties.SetName(check, "Check for updates");
        var status = Note($"You have CozyDesk {UpdateCheck.Trim(current)}");
        card.Children.Add(status);

        var headline = new TextBlock { FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap };
        var get = new Button { Style = (Style)FindResource("PillButton"), Content = "Download", Margin = new(0, 0, 8, 0) };
        var news = new Button { Style = (Style)FindResource("PillButton"), Content = "What's new" };
        var banner = new Border
        {
            CornerRadius = new(8), BorderThickness = new(1.5), Padding = new(12, 9, 12, 10), Margin = new(0, 10, 0, 4), Visibility = Visibility.Collapsed,
            Child = new StackPanel
            {
                Children =
                {
                    headline, Note("Open the installer once it has downloaded. Your settings are kept."),
                    new StackPanel { Orientation = Orientation.Horizontal, Margin = new(0, 8, 0, 0), Children = { get, news } },
                },
            },
        };
        banner.SetResourceReference(Border.BorderBrushProperty, "Accent");
        card.Children.Add(banner);

        Release? latest = null;
        get.Click += (_, _) => Open(latest?.Installer is { Length: > 0 } msi ? msi : latest?.Page);
        news.Click += (_, _) => Open(latest?.Page);
        check.Click += async (_, _) =>
        {
            check.IsEnabled = false;
            status.Text = "Checking…";
            var answer = await SkyWatch.Fetch(UpdateCheck.Url);
            check.IsEnabled = true;
            latest = answer is null ? null : UpdateCheck.Parse(answer);
            bool newer = latest is not null && UpdateCheck.IsNewer(latest, current);
            banner.Visibility = newer ? Visibility.Visible : Visibility.Collapsed;
            headline.Text = $"CozyDesk {latest?.Version} is out";
            status.Text = latest is null ? "Couldn't reach GitHub. Try again in a little while."
                : newer ? $"You have CozyDesk {UpdateCheck.Trim(current)}" : $"You have the latest version, {UpdateCheck.Trim(current)}";
        };

        static void Open(string? url)
        {
            if (url is not null) System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true })?.Dispose();
        }
    }

    /// <summary>The place is typed by the user rather than detected, so nothing is looked up until they ask.</summary>
    void BuildLocalWeather(StackPanel card)
    {
        var mirror = new ToggleButton { Style = (Style)FindResource("Switch") };
        Row(card, "Match my local weather", "Rain when it rains, snow when it snows, fireflies on clear nights", mirror);
        var details = new StackPanel();
        card.Children.Add(details);

        var box = new TextBox { MaxLength = 60, Padding = new(7, 4, 7, 4), BorderThickness = new(1), VerticalContentAlignment = VerticalAlignment.Center };
        box.SetResourceReference(BackgroundProperty, "Raised");
        box.SetResourceReference(ForegroundProperty, "Ink");
        box.SetResourceReference(TextBoxBase.CaretBrushProperty, "Ink");
        box.SetResourceReference(BorderBrushProperty, "Track");
        AutomationProperties.SetName(box, "Town or city");
        var find = new Button { Style = (Style)FindResource("PillButton"), Content = "Find", Margin = new(8, 0, 0, 0) };
        DockPanel.SetDock(find, Dock.Right);
        var message = Note("");
        var results = new StackPanel();
        details.Children.Add(new DockPanel { Margin = new(0, 6, 0, 4), Children = { find, box } });
        details.Children.Add(message);
        details.Children.Add(results);
        Toggle(details, "My own scene on dry days", "Otherwise nothing falls until the weather turns", () => _config.LocalWeather.OwnSceneWhenDry, v => _config.LocalWeather.OwnSceneWhenDry = v);

        var credit = Note("");
        var link = new System.Windows.Documents.Hyperlink(new System.Windows.Documents.Run("Open-Meteo.com")) { NavigateUri = new("https://open-meteo.com/") };
        link.SetResourceReference(System.Windows.Documents.TextElement.ForegroundProperty, "Accent");
        link.RequestNavigate += (_, e) => System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(e.Uri.AbsoluteUri) { UseShellExecute = true })?.Dispose();
        credit.Inlines.Add("Weather data by ");
        credit.Inlines.Add(link);
        credit.Inlines.Add(". It is told your place, to the nearest kilometer.");
        details.Children.Add(credit);

        OnUserCheck(mirror, on =>
        {
            _config.LocalWeather.Enabled = on;
            Refresh();
            if (on && _config.LocalWeather.Place.Length == 0) box.Focus();
        });
        find.Click += async (_, _) => await Search();
        box.KeyDown += async (_, e) => { if (e.Key == Key.Enter) await Search(); };
        _refresh.Add(() =>
        {
            mirror.IsChecked = _config.LocalWeather.Enabled;
            details.Visibility = _config.LocalWeather.Enabled ? Visibility.Visible : Visibility.Collapsed;
            if (results.Children.Count > 0) return;
            if (!box.IsKeyboardFocused) box.Text = _config.LocalWeather.Place;
            message.Text = _config.LocalWeather.Place.Length > 0 ? "Weather, density, fall speed and wind are set for you. Pick any weather above to take over." : "Type your town or city, then press Find";
        });

        async Task Search()
        {
            if (box.Text.Trim().Length < 2 || !find.IsEnabled) return;
            results.Children.Clear();
            message.Text = "Searching…";
            find.IsEnabled = false;
            var answer = await SkyWatch.Fetch(LocalWeather.SearchUrl(box.Text));
            find.IsEnabled = true;
            var places = answer is null ? [] : LocalWeather.ParsePlaces(answer);
            message.Text = answer is null ? "Couldn't reach Open-Meteo. Check your connection and try again." : places.Count == 0 ? "No place by that name. Try a larger town nearby." : "Which one?";
            foreach (var place in places)
            {
                var choice = new Button { Style = (Style)FindResource("PillButton"), Content = place.Name, Margin = new(0, 3, 0, 3), HorizontalAlignment = HorizontalAlignment.Left };
                choice.Click += (_, _) =>
                {
                    var m = _config.LocalWeather;
                    (m.Enabled, m.Place, m.Latitude, m.Longitude) = (true, place.Name, place.Latitude, place.Longitude);
                    results.Children.Clear();
                    box.Text = place.Name;
                    Refresh();
                    Edited();
                };
                results.Children.Add(choice);
            }
        }
    }

    // ---------------------------------------------------------------- the scrapbook

    /// <summary>Reads the scrapbook the engine keeps and lays it out: fun counts, snowball fights, gifts and postcards.</summary>
    void BuildScrapbook()
    {
        var book = Scrapbook.Load(ConfigStore.Default().Directory);
        ScrapbookPage.Children.Clear();
        var st = book.Stats;
        string N(long n) => n.ToString("N0", CultureInfo.CurrentCulture);

        var counts = Card(ScrapbookPage);
        counts.Children.Add(Label("Fun stats"));
        counts.Children.Add(Note("Counted on this computer only. Nothing here is sent anywhere"));
        void Count(string what, string value) => Row(counts, what, null, new TextBlock { Text = value, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center });
        Count("Snowflakes fallen", N(st.Snowflakes));
        if (st.Petals > 0) Count("Petals fallen", N(st.Petals));
        if (st.Leaves > 0) Count("Leaves fallen", N(st.Leaves));
        if (st.Raindrops > 0) Count("Raindrops fallen", N(st.Raindrops));
        Count("Caught on a nose", N(st.Caught));
        Count("Snowballs thrown", N(st.SnowballsThrown));
        Count("Time spent focusing", st.FocusMinutes >= 60 ? $"{st.FocusMinutes / 60} h {st.FocusMinutes % 60} min" : $"{st.FocusMinutes} min");
        Count("Visits to friends", N(st.VisitsMade));
        Count("Guests welcomed", N(st.GuestsHosted));
        foreach (var (kind, distance) in st.Walked.OrderByDescending(w => w.Value))
            Count($"{(Enum.TryParse<CompanionKind>(kind, out var k) ? NameOf(k) : kind.Replace(Pack.IdPrefix, ""))} has walked", $"{N((long)distance)} px");

        var fights = Card(ScrapbookPage);
        fights.Children.Add(Label("Snowball fights"));
        if (book.Fights.Count == 0) fights.Children.Add(Note("None yet. Right-click a pet while linked to challenge a friend"));
        foreach (var f in book.Fights.OrderByDescending(f => f.Wins + f.Losses))
            Row(fights, $"Against {f.Friend}", null, new TextBlock { Text = $"{f.Wins} won · {f.Losses} lost", VerticalAlignment = VerticalAlignment.Center });

        var gifts = Card(ScrapbookPage);
        gifts.Children.Add(Label("Gifts"));
        if (book.Gifts.Count == 0) gifts.Children.Add(Note("Gifts friends send and souvenirs your pets bring home are kept here"));
        var shelf = new WrapPanel { Margin = new(0, 6, 0, 0) };
        foreach (var (gift, count) in book.Gifts.OrderByDescending(g => g.Value))
        {
            var picture = GiftPicture(gift);
            picture.Width = picture.Height = 27;
            shelf.Children.Add(new StackPanel
            {
                Margin = new(0, 0, 14, 6), ToolTip = gift.ToString(),
                Children = { picture, new TextBlock { Text = $"× {count}", FontSize = 11.5, HorizontalAlignment = HorizontalAlignment.Center } },
            });
        }
        gifts.Children.Add(shelf);

        var cards = Card(ScrapbookPage);
        cards.Children.Add(Label("Postcards"));
        if (book.Keepsakes.Count == 0) cards.Children.Add(Note("Postcards from friends' pets, and souvenirs from your pets' sleepovers, are kept here"));
        foreach (var k in Enumerable.Reverse(book.Keepsakes).Take(40))
        {
            var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            string who = k.From.Length > 0 ? k.From : "a friend";
            text.Children.Add(Note((k.Souvenir ? $"Souvenir from {who}'s" : $"From {who}") + "  ·  " + k.When.ToString("d MMM", CultureInfo.CurrentCulture)));
            if (k.Note.Length > 0) text.Children.Add(new TextBlock { Text = k.Note, TextWrapping = TextWrapping.Wrap });
            var row = new DockPanel { Margin = new(0, 6, 0, 2) };
            if (k.Gift != Gift.None)
            {
                var picture = GiftPicture(k.Gift);
                picture.Width = picture.Height = 27;
                picture.Margin = new(0, 0, 10, 0);
                DockPanel.SetDock(picture, Dock.Left);
                row.Children.Add(picture);
            }
            row.Children.Add(text);
            cards.Children.Add(row);
        }
    }

    StackPanel Card(Panel page)
    {
        var content = new StackPanel();
        page.Children.Add(new Border { Style = (Style)FindResource("Card"), Child = content });
        return content;
    }

    static TextBlock Label(string text) => new() { Text = text, VerticalAlignment = VerticalAlignment.Center };

    static TextBlock Note(string text)
    {
        var note = new TextBlock { Text = text, FontSize = 11.5, TextWrapping = TextWrapping.Wrap };
        note.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
        return note;
    }

    static void Row(Panel parent, string label, string? hint, FrameworkElement control)
    {
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new(0, 0, 10, 0), Children = { Label(label) } };
        if (hint is not null) text.Children.Add(Note(hint));
        DockPanel.SetDock(control, Dock.Right);
        AutomationProperties.SetName(control, label);
        parent.Children.Add(new DockPanel { Margin = new(0, 4, 0, 4), Children = { control, text } });
    }

    void Toggle(Panel parent, string label, string? hint, Func<bool> get, Action<bool> set)
    {
        var box = new ToggleButton { Style = (Style)FindResource("Switch") };
        OnUserCheck(box, set);
        _refresh.Add(() => box.IsChecked = get());
        Row(parent, label, hint, box);
    }

    void Slider(Panel parent, string label, double min, double max, double step, Func<double, string> format, Func<double> get, Action<double> set)
    {
        var value = Note("");
        value.TextAlignment = TextAlignment.Right;
        value.VerticalAlignment = VerticalAlignment.Center;
        var slider = new Slider
        {
            Minimum = min, Maximum = max, TickFrequency = step, IsSnapToTickEnabled = true,
            SmallChange = step, LargeChange = (max - min) / 10, VerticalAlignment = VerticalAlignment.Center,
        };
        AutomationProperties.SetName(slider, label);
        slider.ValueChanged += (_, e) =>
        {
            value.Text = format(e.NewValue);
            if (_refreshing) return;
            set(Math.Round(e.NewValue, 2));
            Edited();
        };
        _refresh.Add(() => { slider.Value = get(); value.Text = format(slider.Value); });
        var row = new Grid { Margin = new(0, 3, 0, 3) };
        row.ColumnDefinitions.Add(new() { Width = new(parent.Parent is Border && label.Length > 14 ? 142 : 92) });
        row.ColumnDefinitions.Add(new());
        row.ColumnDefinitions.Add(new() { Width = new(56) });
        Grid.SetColumn(slider, 1);
        Grid.SetColumn(value, 2);
        row.Children.Add(Label(label));
        row.Children.Add(slider);
        row.Children.Add(value);
        parent.Children.Add(row);
    }

    static Image Portrait(CompanionKind kind)
    {
        var pixels = new uint[CompanionArt.Width * CompanionArt.Height];
        PetPainter.Compose(pixels, new uint[pixels.Length], CompanionArt.Width, CompanionArt.Height, false, new(kind, Pose.Sit, Weather.Fireflies, 5, -1000));
        return Picture(pixels, CompanionArt.Width, CompanionArt.Height, 2, new(0, -4, 0, 4));
    }

    static Image Portrait(Animal kind)
    {
        var pixels = new uint[VisitorSprites.Width * VisitorSprites.Height];
        VisitorSprites.Compose(pixels, kind, kind == Animal.Songbird ? 1 : 0, 0);
        return Picture(pixels, VisitorSprites.Width, VisitorSprites.Height, 2, new(0, 6, 0, 6));
    }

    static Image Picture(uint[] pixels, int width, int height, double zoom, Thickness margin)
    {
        var bitmap = BitmapSource.Create(width, height, 96, 96, PixelFormats.Pbgra32, null, pixels, width * 4);
        var image = new Image { Source = bitmap, Width = width * zoom, Height = height * zoom, Margin = margin };
        RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.NearestNeighbor);
        return image;
    }

    // ---------------------------------------------------------------- state to screen

    void Refresh()
    {
        _refreshing = true;
        ApplyTheme();
        Master.IsChecked = _config.Enabled;
        foreach (var action in _refresh.ToArray()) action();
        foreach (var action in Enumerable.Reverse(_later)) action();
        _later.Clear();
        BuildPresets();
        UpdateSweepButton();
        EcoText.Text = EcoLabel();
        _refreshing = false;
    }

    string EcoLabel() => _config.FrameMode switch { FrameMode.Eco => "Cozy Eco", FrameMode.Smooth => "Smooth", _ => "Balanced" };

    void ApplyTheme()
    {
        (string Key, string Dark, string Light)[] palette =
        [
            ("Back", "#2A201C", "#EAF1F8"), ("CardFill", "#382C26", "#FFFFFF"), ("Raised", "#4A3B33", "#DCE7F2"), ("Track", "#604D42", "#C3D2E1"),
            ("Ink", "#F8EDE0", "#22324A"), ("Muted", "#C2AE9F", "#53677E"), ("Accent", "#E9A15B", "#3D7AB5"), ("Good", "#9CC488", "#3E9B6B"),
        ];
        foreach (var (key, dark, light) in palette)
        {
            var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(_config.Theme == Theme.WarmEspresso ? dark : light));
            brush.Freeze();
            Resources[key] = brush;
        }
        ThemeButton.ToolTip = _config.Theme == Theme.WarmEspresso ? "Switch to Frosted Morning" : "Switch to Warm Espresso";
    }

    void BuildPresets()
    {
        Presets.Children.Clear();
        var save = new ToggleButton { Style = (Style)FindResource("Chip"), Content = "+ Save", ToolTip = "Save the current look as a preset" };
        save.Checked += (_, _) => NamePreset();
        Presets.Children.Add(save);
        var copy = new Button { Style = (Style)FindResource("ChipButton"), Content = "Copy code", ToolTip = "Copy this look and your companions as a short code to share" };
        copy.Click += (_, _) => Say(copy, CopyText(ShareCode.Write(_config)) ? "Copied!" : "Clipboard is busy");
        Presets.Children.Add(copy);
        var paste = new Button { Style = (Style)FindResource("ChipButton"), Content = "Paste code", ToolTip = "Use a cozy:// code you have copied" };
        paste.Click += (_, _) =>
        {
            if (ShareCode.Read(PasteText(), _config) is not { } shared) { Say(paste, "No cozy:// code"); return; }
            shared.Enabled = true;
            _config = shared;
            Refresh();
            Edited();
        };
        Presets.Children.Add(paste);
        foreach (var preset in Preset.BuiltIn.Concat(_config.CustomPresets))
        {
            var chip = new ToggleButton { Style = (Style)FindResource("Chip"), Content = preset.Name, Tag = preset };
            OnUserCheck(chip, _ => { _config.Scene = preset.Scene with { }; _config.LocalWeather.Enabled = false; _config.Enabled = true; Refresh(); });
            if (_config.CustomPresets.Contains(preset))
            {
                var delete = new MenuItem { Header = "Delete preset" };
                delete.Click += (_, _) => { _config.CustomPresets.Remove(preset); BuildPresets(); Edited(); };
                chip.ContextMenu = new ContextMenu { Items = { delete } };
                chip.ToolTip = "Right-click to delete";
            }
            Presets.Children.Add(chip);
        }
        UpdatePresetSelection();
    }

    /// <summary>Another program can hold the clipboard for a moment, which WPF reports as an error.</summary>
    static bool CopyText(string text)
    {
        try { Clipboard.SetDataObject(text, true); return true; }
        catch (COMException) { return false; }
    }

    static string PasteText()
    {
        try { return Clipboard.GetText(); }
        catch (COMException) { return ""; }
    }

    static async void Say(Button button, string text)
    {
        object before = button.Content;
        button.Content = text;
        button.IsEnabled = false;
        await Task.Delay(1600);
        (button.Content, button.IsEnabled) = (before, true);
    }

    void UpdatePresetSelection()
    {
        bool nested = _refreshing;
        _refreshing = true;
        foreach (var child in Presets.Children)
            if (child is ToggleButton { Tag: Preset p } chip) chip.IsChecked = !Mirroring && p.Scene == _config.Scene;
        _refreshing = nested;
    }

    void NamePreset()
    {
        _naming = true;
        var box = new TextBox { Width = 130, MaxLength = 24, Padding = new(6, 3, 6, 3), Margin = new(0, 0, 6, 6), BorderThickness = new(1) };
        box.SetResourceReference(BackgroundProperty, "Raised");
        box.SetResourceReference(ForegroundProperty, "Ink");
        box.SetResourceReference(TextBoxBase.CaretBrushProperty, "Ink");
        box.SetResourceReference(BorderBrushProperty, "Accent");
        AutomationProperties.SetName(box, "Preset name");
        Presets.Children[0].Visibility = Visibility.Collapsed;
        Presets.Children.Insert(0, box);
        box.BringIntoView();
        box.Focus();
        box.KeyDown += (_, e) => { if (e.Key == Key.Enter) Finish(true); else if (e.Key == Key.Escape) Finish(false); };
        box.LostFocus += (_, _) => Finish(true);

        void Finish(bool keep)
        {
            if (!_naming) return;
            _naming = false;
            string name = box.Text.Trim();
            if (keep && name.Length > 0)
            {
                _config.CustomPresets.RemoveAll(p => p.Name.Equals(name, StringComparison.CurrentCultureIgnoreCase));
                _config.CustomPresets.Add(new() { Name = name, Scene = _config.Scene with { } });
                Edited();
            }
            BuildPresets();
        }
    }

    // ---------------------------------------------------------------- hotkey capture

    bool _capturing;

    void CaptureHotkey()
    {
        _capturing = true;
        _hotkeyButton!.Content = "Press keys…";
        Keyboard.Focus(_hotkeyButton); // a screen reader can press the button without focusing it
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        if (!_capturing) return;
        e.Handled = true;
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin) return;
        if (key != Key.Escape)
        {
            string name = key is >= Key.D0 and <= Key.D9 ? ((int)(key - Key.D0)).ToString(CultureInfo.InvariantCulture) : key.ToString();
            var mods = Keyboard.Modifiers;
            string text = (mods.HasFlag(ModifierKeys.Control) ? "Ctrl+" : "") + (mods.HasFlag(ModifierKeys.Alt) ? "Alt+" : "")
                + (mods.HasFlag(ModifierKeys.Shift) ? "Shift+" : "") + (mods.HasFlag(ModifierKeys.Windows) ? "Win+" : "") + name;
            if (!Hotkey.TryParse(text, out _))
            {
                _hotkeyButton!.Content = "Add Ctrl, Alt or Win";
                return;
            }
            _config.Hotkey = text;
            _hotkeyOk = true;
            Edited();
        }
        _capturing = false;
        UpdateHotkeyButton();
    }

    void UpdateHotkeyButton()
    {
        if (_capturing || _hotkeyButton is null) return;
        _hotkeyButton.Content = _hotkeyOk ? _config.Hotkey : $"{_config.Hotkey} (in use)";
    }

    // ---------------------------------------------------------------- window buttons

    void UpdateSweepButton()
    {
        SweepButton.Visibility = _config.Enabled && Showing.CanSweep ? Visibility.Visible : Visibility.Collapsed;
        SweepButton.Content = TrayIcon.SweepLabel(Showing.Weather);
    }

    void OnSweep(object sender, RoutedEventArgs e)
    {
        Tell(Ipc.Sweep);
    }

    void Tell(nint command, nint value = 0)
    {
        if (_push.IsEnabled) Push(); // the engine must know about a just-changed setting first
        if (_engine != 0) Native.PostMessageW(_engine, Ipc.Command, command, value);
    }

    void OnMinimize(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    void OnClose(object sender, RoutedEventArgs e) => Close();

    void OnTheme(object sender, RoutedEventArgs e)
    {
        _config.Theme = _config.Theme == Theme.WarmEspresso ? Theme.FrostedMorning : Theme.WarmEspresso;
        ApplyTheme();
        Edited();
    }

    void OnTab(object sender, RoutedEventArgs e)
    {
        if (SystemPage is null) return; // raised once while the XAML is still loading
        LookPage.Visibility = sender == TabLook ? Visibility.Visible : Visibility.Collapsed;
        PetsPage.Visibility = sender == TabPets ? Visibility.Visible : Visibility.Collapsed;
        ExtrasPage.Visibility = sender == TabExtras ? Visibility.Visible : Visibility.Collapsed;
        SystemPage.Visibility = sender == TabSystem ? Visibility.Visible : Visibility.Collapsed;
        ScrapbookPage.Visibility = sender == TabScrapbook ? Visibility.Visible : Visibility.Collapsed;
        if (sender == TabScrapbook) BuildScrapbook();
        Pages.ScrollToTop();
    }

    [LibraryImport("dwmapi")]
    private static partial int DwmSetWindowAttribute(nint hwnd, int attribute, ref int value, int size);
}
