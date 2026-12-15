using System.Runtime.InteropServices;
using CozyDesk.Core;
using static CozyDesk.Mac.Mac;

namespace CozyDesk.Mac;

/// <param name="Frame">The whole screen, in points, measured from the bottom-left of the main screen as macOS does.</param>
/// <param name="Free">The part windows may use: without the menu bar and the Dock.</param>
/// <param name="Id">Identifies the monitor by maker, model and serial number, so it survives reboots and replugging.</param>
readonly record struct Display(Rect Frame, Rect Free, float Scale, bool Primary, string Id, string Name);

static class Displays
{
    /// <summary>Every connected screen. The first is the one with the menu bar.</summary>
    public static List<Display> List()
    {
        var found = new List<Display>();
        nint screens = Send(Class("NSScreen"), Sel("screens"));
        for (nint i = 0, n = Count(screens); i < n; i++)
        {
            nint s = At(screens, i);
            uint number = (uint)Double(Get(Send(s, Sel("deviceDescription")), "NSScreenNumber"));
            string id = $"{CGDisplayVendorNumber(number):x}-{CGDisplayModelNumber(number):x}-{CGDisplaySerialNumber(number):x}";
            if (found.Exists(d => d.Id == id)) id += $"-{CGDisplayUnitNumber(number)}"; // two of the same monitor
            found.Add(new(SendRect(s, Sel("frame")), SendRect(s, Sel("visibleFrame")), (float)SendDouble(s, Sel("backingScaleFactor")), i == 0,
                id, Read(Send(s, Sel("localizedName")))));
        }
        return found;
    }

    public static int HomeIndex(List<Display> displays, string saved) =>
        MonitorChoice.Pick([.. displays.Select(d => (d.Id, d.Primary))], saved);

    /// <summary>Height of the main screen in points, for turning macOS's upward coordinates into window-list ones.</summary>
    public static double MainHeight => SendRect(At(Send(Class("NSScreen"), Sel("screens")), 0), Sel("frame")).H;
}

/// <summary>
/// Where the Dock is. macOS says how tall it is, but its width is only available to apps with the Accessibility permission,
/// so the width is worked out from what is in it.
/// </summary>
static class Dock
{
    /// <param name="Left">Points from the left of its screen.</param>
    /// <param name="Height">Points from the bottom of the screen to the top of the Dock.</param>
    public readonly record struct Place(bool AtBottom, float Left, float Right, float Height, double Tile, int Icons);

    /// <param name="frame">The whole screen.</param>
    /// <param name="free">The part of it windows may use.</param>
    public static Place Find(Rect frame, Rect free)
    {
        nint app = Text("com.apple.dock");
        CFPreferencesAppSynchronize(app); // or changes made since we started go unnoticed
        double tile = Number(app, "tilesize", 48);
        var pinned = new HashSet<string>();
        int icons = 2 + Count(app, "persistent-others"), lines = 1; // Finder and the Trash
        icons += Ids(app, "persistent-apps", pinned);

        // Running apps that are not pinned, and recent ones, each get an icon too.
        var extra = new HashSet<string>();
        if (Number(app, "show-recents", 1) != 0) Ids(app, "recent-apps", extra);
        nint running = Send(Send(Class("NSWorkspace"), Sel("sharedWorkspace")), Sel("runningApplications"));
        for (nint i = 0, n = Mac.Count(running); i < n; i++)
        {
            nint one = At(running, i);
            if (Send(one, Sel("activationPolicy")) == 0) extra.Add(Read(Send(one, Sel("bundleIdentifier"))));
        }
        extra.ExceptWith(pinned);
        extra.Remove("com.apple.finder");
        extra.Remove("");
        icons += extra.Count;
        if (extra.Count > 0) lines++;

        float height = (float)(free.Y - frame.Y);
        if (height < 12) return new(false, 0, (float)frame.W, 0, tile, icons); // hidden, at the side, or on another screen
        // A crowded Dock shrinks its icons to fit, which shows in its height: that is the icons plus a fixed margin.
        double shown = height - (OperatingSystem.IsMacOSVersionAtLeast(26) ? 20.7 : 17.7);
        if (shown > tile - 2) shown = tile;
        float width = (float)Width(shown, icons, lines), left = ((float)frame.W - width) / 2;
        return new(true, Math.Max(0, left), Math.Min((float)frame.W, left + width), height - 2, tile, icons);
    }

    /// <summary>Measured on macOS 15 and 26, at icon sizes from 24 to 48 and with one and two dividing lines.</summary>
    static double Width(double tile, int icons, int lines) => icons * (tile + 2) + lines * 12 + 12;

    static double Number(nint app, string key, double otherwise)
    {
        nint v = CFPreferencesCopyAppValue(Text(key), app);
        if (v == 0) return otherwise;
        double d = Send(v, Sel("isKindOfClass:"), Class("NSNumber")) != 0 ? SendDouble(v, Sel("doubleValue")) : otherwise;
        CFRelease(v);
        return d;
    }

    static int Count(nint app, string key)
    {
        nint v = CFPreferencesCopyAppValue(Text(key), app);
        if (v == 0) return 0;
        int n = (int)Mac.Count(v);
        CFRelease(v);
        return n;
    }

    static int Ids(nint app, string key, HashSet<string> into)
    {
        nint v = CFPreferencesCopyAppValue(Text(key), app);
        if (v == 0) return 0;
        int n = (int)Mac.Count(v);
        for (nint i = 0; i < n; i++)
            into.Add(Read(Send(At(v, i), Sel("valueForKeyPath:"), Text("tile-data.bundle-identifier"))));
        CFRelease(v);
        return n;
    }
}

/// <summary>
/// Keeps track of the tops of other apps' windows, for snow to settle on and companions to climb. macOS tells any app
/// where windows are without asking permission; looking inside them would need screen recording, so CozyDesk doesn't.
/// </summary>
sealed class WindowScout
{
    const double ListInterval = 0.25;
    /// <summary>Nothing above this share of the screen is used, so snow stays near the bottom and out of the way.</summary>
    const float Highest = 0.45f;

    /// <param name="Bounds">In points, from the top-left of the main screen.</param>
    readonly record struct Seen(long Number, int Pid, Rect Bounds);

    List<Seen> _windows = [], _spare = [];
    readonly List<RectI> _covers = [];
    readonly List<Ledge> _one = [];
    double _next;
    readonly int _me = Environment.ProcessId;
    readonly nint _layerKey, _boundsKey, _pidKey, _numberKey, _alphaKey;

    public WindowScout()
    {
        (_layerKey, _boundsKey, _pidKey, _numberKey, _alphaKey) = (Keep(Text("kCGWindowLayer")), Keep(Text("kCGWindowBounds")),
            Keep(Text("kCGWindowOwnerPID")), Keep(Text("kCGWindowNumber")), Keep(Text("kCGWindowAlpha")));
    }

    /// <summary>True when windows have moved, opened or closed since last time.</summary>
    public bool Update(double now)
    {
        if (now < _next) return false;
        _next = now + ListInterval;
        (_spare, _windows) = (_windows, _spare);
        _windows.Clear();
        nint list = CGWindowListCopyWindowInfo(1 /* on screen only */ | 16 /* not the desktop */, 0);
        for (nint i = 0, n = Count(list); i < n; i++)
        {
            nint info = At(list, i);
            if (Double(Send(info, Sel("objectForKey:"), _layerKey), -1) != 0) continue; // menus, the Dock, floating panels
            if (Double(Send(info, Sel("objectForKey:"), _alphaKey), 1) < 0.1) continue;
            int pid = (int)Double(Send(info, Sel("objectForKey:"), _pidKey));
            if (pid == _me) continue;
            Rect r;
            unsafe { if (CGRectMakeWithDictionaryRepresentation(Send(info, Sel("objectForKey:"), _boundsKey), &r) == 0) continue; }
            if (r.W < 40 || r.H < 20) continue;
            _windows.Add(new((long)Double(Send(info, Sel("objectForKey:"), _numberKey)), pid, r));
        }
        if (list != 0) CFRelease(list);
        return !_windows.SequenceEqual(_spare);
    }

    public void Forget() => (_windows, _next) = ([], 0);

    /// <summary>The window in use: the front window of the app in front.</summary>
    public long Front()
    {
        nint app = Send(Send(Class("NSWorkspace"), Sel("sharedWorkspace")), Sel("frontmostApplication"));
        int pid = app == 0 ? -1 : (int)Send(app, Sel("processIdentifier"));
        foreach (var w in _windows) if (w.Pid == pid) return w.Number;
        return 0;
    }

    /// <summary>Lists the visible window tops on one screen, in that screen's own pixels from its top-left.</summary>
    /// <param name="lowest">Points from the screen's top below which nothing counts: the Dock, or the bottom.</param>
    public void Fill(List<Ledge> output, Display d, float lowest)
    {
        output.Clear();
        _covers.Clear();
        var screen = Area(d);
        float highest = (float)(screen.Top + d.Frame.H * Highest), floor = screen.Top + lowest - 44, minWidth = 110;
        foreach (var w in _windows) // front to back
        {
            var b = w.Bounds;
            if (b.H > 90) Offer(w.Number * 16, (float)b.X + 6, (float)b.Right - 6, (float)b.Y);
            _covers.Add(new((int)b.X, (int)b.Y, (int)b.Right, (int)(b.Y + b.H)));
        }

        void Offer(long owner, float left, float right, float y)
        {
            left = Math.Max(left, screen.Left);
            right = Math.Min(right, screen.Right);
            if (y < highest || y > floor || right - left < minWidth) return;
            int before = output.Count;
            LedgeFinder.AddVisible(output, new(owner, left, right, y), System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_covers), minWidth);
            for (int i = before; i < output.Count; i++) output[i] = Local(output[i], screen, d.Scale);
        }
    }

    /// <summary>The top of one window as a ledge, however high it is, or null if there is no room above it or it is covered.</summary>
    public Ledge? TopOf(long number, Display d, float lowest)
    {
        _covers.Clear();
        var screen = Area(d);
        foreach (var w in _windows)
        {
            var b = w.Bounds;
            if (w.Number != number) { _covers.Add(new((int)b.X, (int)b.Y, (int)b.Right, (int)(b.Y + b.H))); continue; }
            if (b.Y > screen.Top + lowest - 44 || b.Y < screen.Top + 60) return null;
            _one.Clear();
            LedgeFinder.AddVisible(_one, new(number * 16, Math.Max(screen.Left, (float)b.X + 6), Math.Min(screen.Right, (float)b.Right - 6), (float)b.Y),
                System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_covers), 110);
            return _one.Count == 0 ? null : Local(_one.MaxBy(l => l.Right - l.Left), screen, d.Scale);
        }
        return null;
    }

    /// <summary>A screen in window-list coordinates: points from the top-left of the main screen.</summary>
    static RectI Area(Display d)
    {
        int top = (int)(Displays.MainHeight - d.Frame.Top);
        return new((int)d.Frame.X, top, (int)d.Frame.Right, top + (int)d.Frame.H);
    }

    static Ledge Local(Ledge l, RectI screen, float scale) =>
        l with { Left = (l.Left - screen.Left) * scale, Right = (l.Right - screen.Left) * scale, Y = (l.Y - screen.Top) * scale };
}
