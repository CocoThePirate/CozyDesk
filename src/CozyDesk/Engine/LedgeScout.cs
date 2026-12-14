using System.Runtime.InteropServices;
using CozyDesk.Core;
using static CozyDesk.Engine.Native;

namespace CozyDesk.Engine;

/// <summary>
/// Keeps track of things snow can settle on: the tops of windows, and the bar at the bottom of an app.
/// Window positions are cheap to ask for and checked often. Bars need a picture of the window, so those are taken one
/// window at a time on a background thread, every few seconds, and thrown away as soon as they have been measured.
/// </summary>
sealed unsafe class LedgeScout
{
    const double ListInterval = 0.4, MoveInterval = 0.1, Confirm = 0.5, BackInterval = 12, Pause = 0.3;
    /// <summary>Little scrolls or opens by itself, so the front window is watched closely only while the user is doing something.</summary>
    const double BusyInterval = 1.5, IdleInterval = 8;
    /// <summary>Nothing above this share of the screen is used, so snow stays near the bottom and out of the way.</summary>
    const float Highest = 0.45f;
    /// <summary>The share of a window's own height that is skipped, where its title bar and toolbars are.</summary>
    const float SkippedTop = 0.4f;

    /// <summary>A bar being tracked, relative to its window. It counts once two looks in a row agree.</summary>
    struct Known
    {
        public Bar Bar;
        public int Agreed, Missed, Id;
    }

    sealed class Window(nint handle)
    {
        public readonly nint Handle = handle;
        public RectI Bounds, Outer;
        public bool Top, Seen;
        public double NextLook;
        public readonly List<Known> Bars = [];
        public double LookedAt;
    }

    sealed record Look(nint Handle, int Width, int Height, Bar[] Found, Bar[] Asked, bool[] StillThere);

    readonly List<Window> _windows = [];
    readonly List<RectI> _covers = [];
    readonly List<nint> _handles = [];
    static List<nint>? s_listing;
    Task<Look>? _look;
    double _nextList, _nextMove, _nextLook;

    /// <summary>True when <see cref="Fill"/> would give a different answer than before.</summary>
    /// <param name="inside">Also look inside windows for bars. Without it only their positions are used, and no pictures are taken.</param>
    public bool Update(double now, float scale, bool inside)
    {
        bool changed = false;
        if (!inside) foreach (var w in _windows) if (w.Bars.Count > 0) { w.Bars.Clear(); changed = true; }
        if (_look is { IsCompleted: true } done)
        {
            _look = null;
            if (done.IsCompletedSuccessfully && inside) changed |= Learn(done.Result, now);
        }
        if (now >= _nextList)
        {
            _nextList = now + ListInterval;
            _nextMove = now + MoveInterval;
            List(now);
            changed = true;
        }
        else if (now >= _nextMove)
        {
            _nextMove = now + MoveInterval;
            foreach (var w in _windows)
                if (!TryBounds(w.Handle, out var r) || r != w.Bounds) { _nextList = 0; break; } // dragged: list again next time round
        }
        if (!inside) return changed;
        if (InputAge() < 1)
        {
            nint front = GetForegroundWindow();
            foreach (var w in _windows) if (w.Handle == front) w.NextLook = Math.Min(w.NextLook, w.LookedAt + BusyInterval);
        }
        if (_look is null && now >= _nextLook && NextToLookAt(now) is { } window)
        {
            _nextLook = now + Pause;
            window.LookedAt = now;
            window.NextLook = now + (window.Handle == GetForegroundWindow() ? IdleInterval : BackInterval);
            var (handle, bounds, outer) = (window.Handle, window.Bounds, window.Outer);
            var known = window.Bars.Select(b => b.Bar).ToArray();
            _look = Task.Run(() => Examine(handle, bounds, outer, scale, known));
        }
        return changed;
    }

    public void Forget()
    {
        _windows.Clear();
        _nextList = 0;
    }

    /// <summary>The top of one window as a ledge, however high it is, or null if there is no room above it or it is covered.</summary>
    public Ledge? TopOf(nint window, RectI screen, int ground, float scale)
    {
        _covers.Clear();
        foreach (var w in _windows)
        {
            if (w.Handle != window) { _covers.Add(w.Bounds); continue; }
            if (!w.Top || w.Bounds.Top > ground - 44 * scale || w.Bounds.Top < screen.Top + 60 * scale) return null;
            _one.Clear();
            LedgeFinder.AddVisible(_one, new(window * 16, Math.Max(screen.Left, w.Bounds.Left + 6 * scale), Math.Min(screen.Right, w.Bounds.Right - 6 * scale), w.Bounds.Top),
                CollectionsMarshal.AsSpan(_covers), 110 * scale);
            if (_one.Count == 0) return null;
            var best = _one.MaxBy(l => l.Right - l.Left);
            return best with { Left = best.Left - screen.Left, Right = best.Right - screen.Left, Y = best.Y - screen.Top };
        }
        return null;
    }

    readonly List<Ledge> _one = [];

    /// <summary>Lists the visible ledges on one screen, in its own coordinates.</summary>
    public void Fill(List<Ledge> output, RectI screen, int ground, float scale)
    {
        output.Clear();
        _covers.Clear();
        float highest = screen.Top + screen.Height * Highest, lowest = ground - 44 * scale, minWidth = 110 * scale;
        foreach (var w in _windows) // front to back
        {
            foreach (var b in w.Bars)
                if (b.Agreed >= 2) Offer(w.Handle * 16 + b.Id, w.Bounds.Left + b.Bar.Left, w.Bounds.Left + b.Bar.Right, w.Bounds.Top + b.Bar.Y);
            if (w.Top) Offer(w.Handle * 16, w.Bounds.Left + 6 * scale, w.Bounds.Right - 6 * scale, w.Bounds.Top);
            _covers.Add(w.Bounds);
        }

        void Offer(long owner, float left, float right, float y)
        {
            left = Math.Max(left, screen.Left);
            right = Math.Min(right, screen.Right);
            if (y < highest || y > lowest || right - left < minWidth) return;
            int before = output.Count;
            LedgeFinder.AddVisible(output, new(owner, left, right, y), CollectionsMarshal.AsSpan(_covers), minWidth);
            for (int i = before; i < output.Count; i++)
                output[i] = output[i] with { Left = output[i].Left - screen.Left, Right = output[i].Right - screen.Left, Y = y - screen.Top };
        }
    }

    [UnmanagedCallersOnly]
    static int OnWindow(nint h, nint _) { s_listing!.Add(h); return 1; }

    void List(double now)
    {
        _handles.Clear();
        s_listing = _handles;
        EnumWindows(&OnWindow, 0);
        foreach (var w in _windows) w.Seen = false;
        int place = 0;
        foreach (nint h in _handles)
        {
            if (!IsWindowVisible(h) || IsIconic(h)) continue;
            long ex = GetWindowLongPtrW(h, -20), style = GetWindowLongPtrW(h, -16);
            // Click-through windows and floating layers, such as screen recorders, cover the screen without hiding anything.
            if ((ex & WS_EX_TRANSPARENT) != 0 || ((ex & WS_EX_LAYERED) != 0 && (ex & (WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE)) != 0)) continue;
            int cloaked = 0;
            DwmGetWindowAttribute(h, 14 /* CLOAKED */, &cloaked, 4);
            if (cloaked != 0 || !TryBounds(h, out var r) || r.Width < 40 || r.Height < 20) continue;
            if (ClassName(h) is "Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd") continue;

            var w = _windows.Find(o => o.Handle == h);
            if (w is null) _windows.Add(w = new(h) { NextLook = now + Pause });
            else if (w.Bounds.Width != r.Width || w.Bounds.Height != r.Height)
            {
                w.Bars.Clear(); // resized: measure again once it settles. Merely moved, everything inside moves along.
                w.NextLook = now + Pause;
            }
            RectI outer;
            GetWindowRect(h, &outer);
            (w.Bounds, w.Outer, w.Seen) = (r, outer, true);
            w.Top = !IsZoomed(h) && (style & 0x40000 /* THICKFRAME */ | style & 0x800000 /* BORDER */) != 0 && r.Height > 90;
            _windows.Remove(w);
            _windows.Insert(Math.Min(place++, _windows.Count), w);
        }
        _windows.RemoveAll(w => !w.Seen);
    }

    static bool TryBounds(nint h, out RectI bounds)
    {
        RectI r;
        bool ok = DwmGetWindowAttribute(h, 9 /* EXTENDED_FRAME_BOUNDS */, (int*)&r, sizeof(RectI)) == 0;
        bounds = r;
        return ok;
    }

    Window? NextToLookAt(double now)
    {
        _covers.Clear();
        foreach (var w in _windows)
        {
            if (now >= w.NextLook && w.Bounds.Width >= 300 && w.Bounds.Height >= 200 && !Hidden(w.Bounds)) return w;
            _covers.Add(w.Bounds);
        }
        return null;

        bool Hidden(RectI r)
        {
            int x = (r.Left + r.Right) / 2, y = r.Bottom - Math.Min(60, r.Height / 4);
            foreach (var c in _covers) if (x >= c.Left && x < c.Right && y >= c.Top && y < c.Bottom) return true;
            return false;
        }
    }

    bool Learn(Look look, double now)
    {
        if (_windows.Find(w => w.Handle == look.Handle) is not { } w || w.Bounds.Width != look.Width || w.Bounds.Height != look.Height) return false;
        bool changed = false, unsure = false;
        var found = look.Found.ToList();
        for (int i = w.Bars.Count - 1; i >= 0; i--)
        {
            var known = w.Bars[i];
            int match = found.FindIndex(f => Math.Abs(f.Y - known.Bar.Y) <= 4 && Overlap(f, known.Bar) > 0.6f);
            int asked = Array.IndexOf(look.Asked, known.Bar);
            if (match >= 0 || (known.Agreed >= 2 && asked >= 0 && look.StillThere[asked]))
            {
                // Keep the first measurement: snow would otherwise shuffle about whenever the edge reads a little differently.
                if (match >= 0)
                {
                    if (known.Agreed < 2) known.Bar = found[match];
                    found.RemoveAt(match);
                }
                known.Missed = 0;
                if (++known.Agreed == 2) changed = true;
                unsure |= known.Agreed < 2;
                w.Bars[i] = known;
            }
            else if (known.Agreed < 2 || ++known.Missed >= 2)
            {
                changed |= known.Agreed >= 2;
                w.Bars.RemoveAt(i);
            }
            else
            {
                unsure = true;
                w.Bars[i] = known;
            }
        }
        foreach (var bar in found)
        {
            if (w.Bars.Count >= 12) break;
            int id = 1;
            while (w.Bars.Exists(b => b.Id == id)) id++;
            w.Bars.Add(new() { Bar = bar, Agreed = 1, Id = id });
            unsure = true; // scrolling content won't be in the same place twice
        }
        if (unsure) w.NextLook = now + Confirm;
        return changed;
    }

    static float Overlap(in Bar a, in Bar b) =>
        Math.Max(0, Math.Min(a.Right, b.Right) - Math.Max(a.Left, b.Left)) / (float)Math.Max(1, Math.Max(a.Right - a.Left, b.Right - b.Left));

    /// <summary>Seconds since the last key press, click or mouse movement.</summary>
    public static double InputAge()
    {
        uint* info = stackalloc uint[2] { 8, 0 };
        return GetLastInputInfo(info) ? unchecked((uint)Environment.TickCount - info[1]) / 1000.0 : 0;
    }

    /// <summary>
    /// Takes a picture of the window, measures its lower part and frees it. Runs on a background thread.
    /// PrintWindow always starts at the top-left, whatever the origin of the target, so the whole window is needed.
    /// </summary>
    static Look Examine(nint h, RectI bounds, RectI outer, float scale, Bar[] known)
    {
        var still = new bool[known.Length];
        Look nothing = new(h, bounds.Width, bounds.Height, [], known, still);
        uint affinity;
        // Leave alone anything that asks not to be captured, such as password managers, and anything not responding.
        if (IsHungAppWindow(h) || (GetWindowDisplayAffinity(h, &affinity) && affinity != 0)) return nothing;

        int skipped = (int)(bounds.Height * SkippedTop), width = bounds.Width, height = bounds.Height - skipped;
        int x = bounds.Left - outer.Left, y = bounds.Top - outer.Top + skipped, fullWidth = outer.Width, fullHeight = outer.Height;
        if (x < 0 || y < 0 || x + width > fullWidth || y + height > fullHeight) return nothing;
        BITMAPINFOHEADER header = new() { Size = (uint)sizeof(BITMAPINFOHEADER), Width = fullWidth, Height = -fullHeight, Planes = 1, BitCount = 32 };
        void* bits;
        nint dc = CreateCompatibleDC(0), bitmap = CreateDIBSection(dc, &header, 0, &bits, 0, 0);
        if (bitmap == 0) { DeleteDC(dc); return nothing; }
        nint old = SelectObject(dc, bitmap);
        Span<Bar> found = stackalloc Bar[LedgeFinder.MaxBars];
        int count = 0;
        if (PrintWindow(h, dc, 2 /* RENDERFULLCONTENT */))
        {
            var all = new Span<uint>(bits, fullWidth * fullHeight);
            for (int row = 0; row < height; row++) all.Slice((y + row) * fullWidth + x, width).CopyTo(all[(row * width)..]);
            all = all[..(width * height)];
            count = LedgeFinder.FindAll(all, width, height, scale, found);
            for (int i = 0; i < known.Length; i++) still[i] = LedgeFinder.StillThere(all, width, height, scale, known[i] with { Y = known[i].Y - skipped });
        }
        SelectObject(dc, old);
        DeleteObject(bitmap);
        DeleteDC(dc);
        var bars = new Bar[count];
        for (int i = 0; i < count; i++) bars[i] = found[i] with { Y = found[i].Y + skipped };
        return new(h, bounds.Width, bounds.Height, bars, known, still);
    }
}
