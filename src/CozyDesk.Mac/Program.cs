using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using CozyDesk.Core;
using static CozyDesk.Mac.Mac;

namespace CozyDesk.Mac;

/// <summary>
/// A small test of CozyDesk on a Mac: snow, one cat on the Dock, clicks that pass straight through and a menu bar icon.
/// The snow and the cat are the same simulation as on Windows; only the drawing is new.
/// </summary>
static unsafe class Program
{
    const int FramesPerSecond = 30, CatPixel = 3, BankRows = 72;
    const float BankHeight = 36; // points; a little over the deepest a pile gets

    static readonly ParticleField Field = new((uint)Environment.TickCount | 1);
    static readonly Scene Snow = new() { Weather = Weather.Snow, Density = 35 };
    static readonly Troupe Troupe = new((uint)Environment.TickCount | 1);
    static readonly IdleActs Acts = new((uint)Environment.TickCount | 1);
    static readonly uint[] CatArt = new uint[CompanionArt.Width * CompanionArt.Height], CatScratch = new uint[CatArt.Length];

    static nint _app, _window, _root, _ground, _dockSnow, _cat, _status, _pauseItem, _heavyItem;
    static readonly nint[] Sprites = new nint[3];
    static readonly List<(nint Layer, int Sprite, float Size, bool Shown)> Flakes = [];

    static Rect _screen, _free;
    static double _density = 2;
    static Dock.Place _dock;
    static float _nudge, _clock;
    static bool _paused, _placed, _still;
    static (PetLook, IdleAct, int) _drawn;

    static readonly Stopwatch Time = Stopwatch.StartNew();
    static double _last, _looked = -10, _banked = -10, _worst, _drawing, _cpuFrom, _measuredFrom;
    static int _frames, _reportAfter;

    static void Main(string[] args)
    {
        // "--report 20" prints the test report after 20 seconds and quits; the build uses it to check itself.
        // "--still" leaves out the drawing, to tell a slow screen from a slow timer.
        if (args is ["--report", var seconds, ..]) _reportAfter = int.Parse(seconds, CultureInfo.InvariantCulture);
        _still = args.Contains("--still");

        // Nothing else in here pulls these in, and a class cannot be found before its framework is loaded.
        NativeLibrary.Load("/System/Library/Frameworks/AppKit.framework/AppKit");
        NativeLibrary.Load("/System/Library/Frameworks/QuartzCore.framework/QuartzCore");

        nint pool = objc_autoreleasePoolPush();
        _app = Send(Class("NSApplication"), Sel("sharedApplication"));
        Send(_app, Sel("setActivationPolicy:"), 1); // no icon in the Dock
        nint target = MakeTarget();
        Send(_app, Sel("setDelegate:"), target);
        MakeWindow();
        MakeMenu(target);
        Look();

        // Otherwise macOS takes this for an app nobody is looking at and slows its timer down. The Mac may still go to sleep.
        Send(Send(Send(Class("NSProcessInfo"), Sel("processInfo")), Sel("beginActivityWithOptions:reason:"), 0x00EFFFFF, Text("Animating the desktop")), Sel("retain"));

        nint timer = CFRunLoopTimerCreate(0, CFAbsoluteTimeGetCurrent() + 0.1, 1.0 / FramesPerSecond, 0, 0, &Tick, 0);
        // This has to be the system's own constant; the same text in another string is taken for a different mode.
        nint foundation = NativeLibrary.Load("/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation");
        CFRunLoopAddTimer(CFRunLoopGetMain(), timer, *(nint*)NativeLibrary.GetExport(foundation, "kCFRunLoopCommonModes"));
        objc_autoreleasePoolPop(pool);
        Send(_app, Sel("run"));
    }

    // ---------------------------------------------------------------- setting up

    static nint MakeTarget()
    {
        nint type = objc_allocateClassPair(Class("NSObject"), "CozyDeskTarget", 0);
        class_addMethod(type, Sel("pause:"), (nint)(delegate* unmanaged<nint, nint, nint, void>)&OnPause, "v@:@");
        class_addMethod(type, Sel("heavy:"), (nint)(delegate* unmanaged<nint, nint, nint, void>)&OnHeavy, "v@:@");
        class_addMethod(type, Sel("clear:"), (nint)(delegate* unmanaged<nint, nint, nint, void>)&OnClear, "v@:@");
        class_addMethod(type, Sel("wider:"), (nint)(delegate* unmanaged<nint, nint, nint, void>)&OnWider, "v@:@");
        class_addMethod(type, Sel("narrower:"), (nint)(delegate* unmanaged<nint, nint, nint, void>)&OnNarrower, "v@:@");
        class_addMethod(type, Sel("report:"), (nint)(delegate* unmanaged<nint, nint, nint, void>)&OnReport, "v@:@");
        class_addMethod(type, Sel("applicationShouldHandleReopen:hasVisibleWindows:"), (nint)(delegate* unmanaged<nint, nint, nint, byte, byte>)&OnReopen, "B@:@B");
        objc_registerClassPair(type);
        return Send(Send(type, Sel("alloc")), Sel("init"));
    }

    static void MakeWindow()
    {
        _window = Send(Send(Class("NSWindow"), Sel("alloc")), Sel("initWithContentRect:styleMask:backing:defer:"), new Rect(0, 0, 100, 100), 0, 2, 0);
        Send(_window, Sel("setReleasedWhenClosed:"), 0);
        Send(_window, Sel("setOpaque:"), 0);
        Send(_window, Sel("setHasShadow:"), 0);
        Send(_window, Sel("setBackgroundColor:"), Send(Class("NSColor"), Sel("clearColor")));
        Send(_window, Sel("setIgnoresMouseEvents:"), 1);
        Send(_window, Sel("setLevel:"), 23); // above the Dock (20), below the menu bar (24)
        // On every desktop, staying put in Mission Control, skipped by Cmd+`, and never over a full-screen app.
        Send(_window, Sel("setCollectionBehavior:"), 1 << 0 | 1 << 4 | 1 << 6 | 1 << 9);

        _root = Send(New("CALayer"), Sel("retain"));
        nint view = Send(_window, Sel("contentView"));
        Send(view, Sel("setLayer:"), _root);
        Send(view, Sel("setWantsLayer:"), 1);

        _ground = Layer();
        _dockSnow = Layer();
        _cat = Layer();
        Send(_cat, Sel("setMagnificationFilter:"), Text("nearest"));
        Send(_cat, Sel("setZPosition:"), 1.0);
        Send(_cat, Sel("setBounds:"), new Rect(0, 0, CompanionArt.Width * CatPixel, CompanionArt.Height * CatPixel));
        Troupe.Cast([new Role(nameof(CompanionKind.Cat), Talents.Of(CompanionKind.Cat), 0.7)]);
    }

    static nint Layer()
    {
        nint layer = New("CALayer");
        Send(_root, Sel("addSublayer:"), layer);
        return layer;
    }

    static void MakeMenu(nint target)
    {
        nint bar = Send(Class("NSStatusBar"), Sel("systemStatusBar"));
        _status = Send(Send(bar, Sel("statusItemWithLength:"), -1.0), Sel("retain"));
        Send(Send(_status, Sel("button")), Sel("setTitle:"), Text("❄︎"));
        nint menu = New("NSMenu");
        Item("CozyDesk Mac test", null);
        Send(menu, Sel("addItem:"), Send(Class("NSMenuItem"), Sel("separatorItem")));
        _pauseItem = Item("Pause", "pause:");
        _heavyItem = Item("Heavy snow", "heavy:");
        Item("Clear the snow", "clear:");
        Send(menu, Sel("addItem:"), Send(Class("NSMenuItem"), Sel("separatorItem")));
        Item("The Dock is wider than that", "wider:");
        Item("The Dock is narrower than that", "narrower:");
        Item("Copy test report", "report:");
        Send(menu, Sel("addItem:"), Send(Class("NSMenuItem"), Sel("separatorItem")));
        nint quit = Send(menu, Sel("addItemWithTitle:action:keyEquivalent:"), Text("Quit CozyDesk"), Sel("terminate:"), Text("q"));
        Send(quit, Sel("setTarget:"), _app);
        Send(_status, Sel("setMenu:"), menu);

        nint Item(string title, string? action)
        {
            nint item = Send(menu, Sel("addItemWithTitle:action:keyEquivalent:"), Text(title), action is null ? 0 : Sel(action), Text(""));
            if (action is not null) Send(item, Sel("setTarget:"), target);
            return item;
        }
    }

    // ---------------------------------------------------------------- the menu

    [UnmanagedCallersOnly]
    static void OnPause(nint self, nint what, nint sender)
    {
        _paused = !_paused;
        Send(_pauseItem, Sel("setTitle:"), Text(_paused ? "Resume" : "Pause"));
        Send(_window, _paused ? Sel("orderOut:") : Sel("orderFrontRegardless"), 0);
    }

    [UnmanagedCallersOnly]
    static void OnHeavy(nint self, nint what, nint sender)
    {
        bool heavy = Snow.Density < 60;
        Snow.Density = heavy ? 85 : 35;
        Send(_heavyItem, Sel("setState:"), heavy ? 1 : 0);
    }

    [UnmanagedCallersOnly] static void OnClear(nint self, nint what, nint sender) => Field.Clear();
    [UnmanagedCallersOnly] static void OnWider(nint self, nint what, nint sender) { _nudge += 12; Look(); }
    [UnmanagedCallersOnly] static void OnNarrower(nint self, nint what, nint sender) { _nudge -= 12; Look(); }

    [UnmanagedCallersOnly]
    static void OnReport(nint self, nint what, nint sender)
    {
        nint board = Send(Class("NSPasteboard"), Sel("generalPasteboard"));
        Send(board, Sel("clearContents"));
        Send(board, Sel("setString:forType:"), Text(Report()), Text("public.utf8-plain-text"));
    }

    /// <summary>Opened again while running. The menu bar icon can be lost behind a notch, so this is another way out.</summary>
    [UnmanagedCallersOnly]
    static byte OnReopen(nint self, nint what, nint app, byte visible)
    {
        nint alert = New("NSAlert");
        Send(alert, Sel("setMessageText:"), Text("CozyDesk is already running"));
        Send(alert, Sel("setInformativeText:"), Text("Its menu is the ❄︎ in the menu bar, at the top right of the screen."));
        Send(alert, Sel("addButtonWithTitle:"), Text("Keep it running"));
        Send(alert, Sel("addButtonWithTitle:"), Text("Quit CozyDesk"));
        Send(_app, Sel("activateIgnoringOtherApps:"), 1);
        nint answer = Send(alert, Sel("runModal"));
        Send(alert, Sel("release"));
        if (answer == 1001) Send(_app, Sel("terminate:"), 0);
        return 0;
    }

    static string Report()
    {
        double seconds = Math.Max(0.1, Time.Elapsed.TotalSeconds - _measuredFrom);
        using var me = Process.GetCurrentProcess();
        double cpu = (me.TotalProcessorTime.TotalSeconds - _cpuFrom) / seconds * 100;
        nint number = Send(_window, Sel("windowNumber"));
        // Which window would a click on the cat go to? Anything but ours.
        var (x, y) = CatAt();
        nint hit = Send(Class("NSWindow"), Sel("windowNumberAtPoint:belowWindowWithWindowNumber:"), new Dot(_screen.X + x, _screen.Y + _screen.H - y + 20), 0);
        return string.Create(CultureInfo.InvariantCulture, $"""
            CozyDesk Mac test report
            macOS: {Read(Send(Send(Class("NSProcessInfo"), Sel("processInfo")), Sel("operatingSystemVersionString")))}
            Screen: {_screen.W} x {_screen.H} at {_density}x, {Send(Send(Class("NSScreen"), Sel("screens")), Sel("count"))} connected
            Dock: {(_dock.AtBottom ? $"bottom, {_dock.Height:0} high, guessed {_dock.Left:0} to {_dock.Right:0} ({_dock.Right - _dock.Left:0} wide)" : "hidden or at the side")}, icon size {_dock.Tile:0}, {_dock.Icons} icons, adjusted by {_nudge:0}
            Speed: {_frames / seconds:0.0} of {FramesPerSecond} frames a second, slowest gap {_worst * 1000:0} ms, {_drawing / Math.Max(1, _frames) * 1000:0.0} ms of drawing each
            Cost: {cpu:0.0}% of one core, {me.WorkingSet64 / 1048576} MB
            Snow: {Field.FallingCount} flakes
            Cat: at {x:0}, {y:0} of {_screen.W:0}, {_screen.H:0}
            Clicks pass through: {(hit != number ? "yes" : "NO")}

            """);
    }

    // ---------------------------------------------------------------- every frame

    /// <summary>Finds the screen and the Dock again, in case either has changed.</summary>
    static void Look()
    {
        nint screens = Send(Class("NSScreen"), Sel("screens"));
        if (Send(screens, Sel("count")) == 0) return;
        nint screen = Send(screens, Sel("objectAtIndex:"), 0); // the one with the menu bar
        var (frame, free) = (SendRect(screen, Sel("frame")), SendRect(screen, Sel("visibleFrame")));
        double density = SendDouble(screen, Sel("backingScaleFactor"));
        if (frame != _screen || density != _density || !_placed)
        {
            (_screen, _density, _placed) = (frame, density, true);
            Send(_window, Sel("setFrame:display:"), frame, 1);
            for (int i = 0; i < Sprites.Length; i++)
            {
                if (Sprites[i] != 0) CGImageRelease(Sprites[i]);
                int size = (int)Math.Ceiling((i == SnowArt.Soft ? 10 : 19) * density);
                Sprites[i] = Image(SnowArt.Sprite(i, size), size, size);
            }
            for (int i = 0; i < Flakes.Count; i++) Flakes[i] = Flakes[i] with { Sprite = -1 };
            if (!_paused) Send(_window, Sel("orderFrontRegardless"), 0);
        }
        _free = free;
        _dock = Dock.Find(_screen, _free, _nudge);
        Field.SetBounds((float)_screen.W, (float)_screen.H, (float)_screen.H, 1);
        Field.SetLedges(_dock.AtBottom ? [new Ledge(1, _dock.Left + Corner, _dock.Right - Corner, DockTop)] : []);
    }

    static float DockTop => (float)_screen.H - _dock.Height;

    /// <summary>The Dock's ends are rounded, so nothing rests on the last few points.</summary>
    const float Corner = 12;

    // The cat's world is the top of the Dock, or the bottom of the screen when there is no Dock to walk on.
    static Stage CatStage() => new()
    {
        Width = _dock.Right - _dock.Left, Ground = _dock.AtBottom ? DockTop : (float)_screen.H, Scale = 1,
        Body = CompanionArt.Width * CatPixel, Tall = CompanionArt.Height * CatPixel, Roam = true,
    };

    static (float X, float Y) CatAt() => (_dock.Left + Troupe.Pets[0].X, Troupe.Pets[0].Y);

    [UnmanagedCallersOnly]
    static void Tick(nint timer, nint context)
    {
        double now = Time.Elapsed.TotalSeconds;
        float dt = (float)(now - _last);
        _last = now;
        nint pool = objc_autoreleasePoolPush();
        if (now - _looked > 1) { _looked = now; Look(); }
        // Nothing to do while the screen is off, or something full-screen is in front.
        bool seen = !_paused && CGDisplayIsAsleep(CGMainDisplayID()) == 0 && (Send(_window, Sel("occlusionState")) & 2) != 0;
        if (seen && !_still) Draw(now, dt);
        _drawing += Time.Elapsed.TotalSeconds - now;
        if (!seen || now < 3) StartMeasuring(now);
        else { _frames++; _worst = Math.Max(_worst, dt); }
        if (_reportAfter > 0 && now > _reportAfter)
        {
            Console.WriteLine(Report());
            Console.Out.Flush();
            Environment.Exit(_frames > 0 ? 0 : 1);
        }
        objc_autoreleasePoolPop(pool);
    }

    static void StartMeasuring(double now)
    {
        if (now - _measuredFrom < 0.5) return; // asking costs more than the answer is worth
        using var me = Process.GetCurrentProcess();
        (_measuredFrom, _frames, _worst, _drawing, _cpuFrom) = (now, 0, 0, 0, me.TotalProcessorTime.TotalSeconds);
    }

    static void Draw(double now, float dt)
    {
        float high = (float)_screen.H, opacity = (float)Snow.Opacity / 100;
        Field.Update(dt, Snow, 1);
        Send(Class("CATransaction"), Sel("begin"));
        Send(Class("CATransaction"), Sel("setDisableActions:"), 1);

        var particles = Field.Particles;
        while (Flakes.Count < particles.Length) Flakes.Add((Layer(), -1, 0, true));
        for (int i = 0; i < Flakes.Count; i++)
        {
            var (layer, sprite, size, shown) = Flakes[i];
            bool show = i < particles.Length;
            if (show != shown) Send(layer, Sel("setHidden:"), show ? 0 : 1);
            if (show)
            {
                ref readonly var p = ref particles[i];
                if (sprite != (int)p.Sprite) Send(layer, Sel("setContents:"), Sprites[sprite = (int)p.Sprite]);
                if (size != p.Size) Send(layer, Sel("setBounds:"), new Rect(0, 0, size = p.Size, size));
                Send(layer, Sel("setPosition:"), new Dot(p.X, high - p.Y));
                SendFloat(layer, Sel("setOpacity:"), p.Alpha * opacity * (0.6f + 0.4f * p.Depth));
                if (sprite != SnowArt.Soft)
                {
                    var (sin, cos) = Math.SinCos(-p.Rotation); // this world's y points up
                    Send(layer, Sel("setAffineTransform:"), new Affine(cos, sin, -sin, cos, 0, 0));
                }
                else if (Flakes[i].Sprite is 1 or 2) Send(layer, Sel("setAffineTransform:"), new Affine(1, 0, 0, 1, 0, 0));
            }
            Flakes[i] = (layer, sprite, size, show);
        }
        if (now - _banked > 0.25) { _banked = now; DrawBanks(opacity); }
        DrawCat(dt, high);
        Send(Class("CATransaction"), Sel("commit"));
    }

    static uint[] _bank = [];
    static float[] _depths = [];

    static void DrawBanks(float opacity)
    {
        int columns = Field.Pile.Length;
        if (_bank.Length != columns * BankRows) (_bank, _depths) = (new uint[columns * BankRows], new float[columns]);
        // The ground is the bottom of the screen, except where the Dock is: a drift there would bury the icons.
        Field.Pile.CopyTo(_depths);
        if (_dock.AtBottom)
            for (int c = 0; c < columns; c++)
            {
                float x = c * ParticleField.PileColumnWidth, clear = Math.Max(_dock.Left - x, x - _dock.Right);
                _depths[c] *= Math.Clamp(clear / 40, 0, 1);
            }
        Bank(_ground, Field.HasPile, 0);
        bool any = Field.Ledges.Length > 0 && Field.HasLedgeSnow;
        if (any)
        {
            Field.LedgePile(0).CopyTo(_depths);
            for (int c = 0; c < columns; c++)
            {
                float x = c * ParticleField.PileColumnWidth;
                _depths[c] *= Math.Clamp((Math.Min(x - _dock.Left, _dock.Right - x) - Corner) / 20, 0, 1); // thinning out towards the ends
            }
        }
        Bank(_dockSnow, any, _dock.Height);

        void Bank(nint layer, bool any, double bottom)
        {
            Send(layer, Sel("setHidden:"), any ? 0 : 1);
            if (!any) return;
            SnowArt.Bank(_bank, columns, BankRows, _depths, BankRows / BankHeight);
            nint image = Image(_bank, columns, BankRows);
            Send(layer, Sel("setContents:"), image);
            CGImageRelease(image); // the layer keeps its own hold on it
            Send(layer, Sel("setFrame:"), new Rect(0, bottom, columns * ParticleField.PileColumnWidth, BankHeight));
            SendFloat(layer, Sel("setOpacity:"), opacity);
        }
    }

    static void DrawCat(float dt, float high)
    {
        _clock += Math.Min(dt, 0.25f) * CompanionArt.TicksPerSecond;
        var stage = CatStage();
        Troupe.Update(dt, stage);
        var cat = Troupe.Pets[0];
        var local = DateTime.Now;
        bool night = local.Hour is >= 21 or < 7;
        Acts.Update(_clock, CompanionKind.Cat, Weather.Snow, local, !cat.AtEase);
        var (act, pose, x, y, right) = (Acts.Act, cat.Pose, cat.X, cat.Y, cat.FacesRight);
        if (act == IdleAct.Chase)
        {
            // Out after something drifting past, and back to the same spot.
            var (along, up, turned) = Acts.Path();
            bool outward = x < stage.Width / 2;
            x = Math.Clamp(x + along * cat.Body * (outward ? 1 : -1), cat.Body / 2, Math.Max(cat.Body / 2, stage.Width - cat.Body / 2));
            y -= up * cat.Tall;
            right = turned == outward;
            if (along > 0.05f && along < 2.35f) pose = Pose.Walk;
        }
        else if (pose is Pose.Sit or Pose.Sleep) right = false; // sitting pictures are drawn to face left

        bool walking = pose is Pose.Walk or Pose.Leap;
        var look = new PetLook(CompanionKind.Cat, pose, Weather.Snow, walking ? 0 : MathF.Floor(_clock), -1000)
        {
            Night = night, EyesShut = act == IdleAct.Yawn, Stride = walking ? MathF.Floor((act == IdleAct.Chase ? _clock / 3 : cat.Stride) * 8) / 8 : 0,
        };
        var key = (look, act, act == IdleAct.None ? 0 : (int)(Acts.Progress * 60));
        if (key != _drawn)
        {
            _drawn = key;
            PetPainter.Compose(CatArt, CatScratch, CompanionArt.Width, CompanionArt.Height, false, look);
            if (act != IdleAct.None && pose != Pose.Walk) Acts.Draw(CatArt, CatScratch, CompanionArt.Width, CompanionArt.Height, CompanionKind.Cat, Weather.Snow);
            nint image = Image(CatArt, CompanionArt.Width, CompanionArt.Height);
            Send(_cat, Sel("setContents:"), image);
            CGImageRelease(image);
        }
        // Whole points, so the pixels stay square.
        Send(_cat, Sel("setPosition:"), new Dot(Math.Round(_dock.Left + x), Math.Round(high - y) + CompanionArt.Height * CatPixel / 2.0));
        Send(_cat, Sel("setAffineTransform:"), new Affine(right ? -1 : 1, 0, 0, 1, 0, 0));
    }
}
