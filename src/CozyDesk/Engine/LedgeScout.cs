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
    const double ListInterval = 0.4, MoveInterval = 0.1, Confirm = 0.8, FrontInterval = 5, BackInterval = 15, Pause = 0.7;
    /// <summary>Nothing above this share of the screen is used, so snow stays near the bottom and out of the way.</summary>
    const float Highest = 0.45f;

    sealed class Window(nint handle)
    {
        public readonly nint Handle = handle;
        public RectI Bounds, Outer;
        public bool Top, Seen;
        public double NextLook;
        // The bar as last measured, relative to the window, and how many looks in a row agree.
        public int Left, Right, Y, Agreed, Missed;
    }

    sealed record Look(nint Handle, RectI Bounds, bool Found, int Left, int Right, int Y);

    readonly List<Window> _windows = [];
    readonly List<RectI> _covers = [];
    readonly List<nint> _handles = [];
    static List<nint>? s_listing;
    Task<Look>? _look;
    double _nextList, _nextMove, _nextLook;

    /// <summary>True when <see cref="Fill"/> would give a different answer than before.</summary>
    public bool Update(double now, float scale)
    {
        bool changed = false;
        if (_look is { IsCompleted: true } done)
        {
            _look = null;
            if (done.IsCompletedSuccessfully) changed |= Learn(done.Result, now);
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
        if (_look is null && now >= _nextLook && NextToLookAt(now) is { } window)
        {
            _nextLook = now + Pause;
            window.NextLook = now + (window.Handle == GetForegroundWindow() ? FrontInterval : BackInterval);
            var (handle, bounds, outer) = (window.Handle, window.Bounds, window.Outer);
            _look = Task.Run(() => Examine(handle, bounds, outer, scale));
        }
        return changed;
    }

    public void Forget()
    {
        _windows.Clear();
        _nextList = 0;
    }

    /// <summary>Lists the visible ledges on one screen, in its own coordinates.</summary>
    public void Fill(List<Ledge> output, RectI screen, int ground, float scale)
    {
        output.Clear();
        _covers.Clear();
        float highest = screen.Top + screen.Height * Highest, lowest = ground - 44 * scale, minWidth = 110 * scale;
        foreach (var w in _windows) // front to back
        {
            if (w.Agreed >= 2) Offer(w.Handle * 2 + 1, w.Bounds.Left + w.Left, w.Bounds.Left + w.Right, w.Bounds.Top + w.Y);
            if (w.Top) Offer(w.Handle * 2, w.Bounds.Left + 6 * scale, w.Bounds.Right - 6 * scale, w.Bounds.Top);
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
            if ((ex & WS_EX_TRANSPARENT) != 0 || (ex & (WS_EX_LAYERED | WS_EX_TOOLWINDOW)) == (WS_EX_LAYERED | WS_EX_TOOLWINDOW)) continue;
            int cloaked = 0;
            DwmGetWindowAttribute(h, 14 /* CLOAKED */, &cloaked, 4);
            if (cloaked != 0 || !TryBounds(h, out var r) || r.Width < 40 || r.Height < 20) continue;
            if (ClassName(h) is "Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd") continue;

            var w = _windows.Find(o => o.Handle == h);
            if (w is null) _windows.Add(w = new(h) { NextLook = now + Pause });
            else if (w.Bounds != r) (w.Agreed, w.NextLook) = (0, now + Pause); // moved or resized: measure again once it settles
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
        if (_windows.Find(w => w.Handle == look.Handle) is not { } w || w.Bounds != look.Bounds) return false;
        bool known = w.Agreed >= 2;
        if (!look.Found)
        {
            if (w.Agreed == 0) return false;
            // A menu or tooltip may be in the way for a moment, so one miss is forgiven.
            if (++w.Missed < 2) { w.NextLook = now + Confirm; return false; }
            w.Agreed = 0;
            return known;
        }
        w.Missed = 0;
        bool same = w.Agreed > 0 && Math.Abs(look.Y - w.Y) <= 2 && Math.Abs(look.Left - w.Left) <= 12 && Math.Abs(look.Right - w.Right) <= 12;
        if (same)
        {
            w.Agreed++;
            return !known;
        }
        (w.Left, w.Right, w.Y, w.Agreed) = (look.Left, look.Right, look.Y, 1);
        w.NextLook = now + Confirm; // scrolling content won't be in the same place twice
        return known;
    }

    /// <summary>
    /// Takes a picture of the window, measures its lowest part and frees it. Runs on a background thread.
    /// PrintWindow always starts at the top-left, whatever the origin of the target, so the whole window is needed.
    /// </summary>
    static Look Examine(nint h, RectI bounds, RectI outer, float scale)
    {
        Look nothing = new(h, bounds, false, 0, 0, 0);
        uint affinity;
        // Leave alone anything that asks not to be captured, such as password managers, and anything not responding.
        if (IsHungAppWindow(h) || (GetWindowDisplayAffinity(h, &affinity) && affinity != 0)) return nothing;

        int width = bounds.Width, height = Math.Min(bounds.Height, (int)(LedgeFinder.BandHeight * scale));
        int x = bounds.Left - outer.Left, y = bounds.Bottom - outer.Top - height, fullWidth = outer.Width, fullHeight = outer.Height;
        if (x < 0 || y < 0 || x + width > fullWidth || y + height > fullHeight) return nothing;
        BITMAPINFOHEADER header = new() { Size = (uint)sizeof(BITMAPINFOHEADER), Width = fullWidth, Height = -fullHeight, Planes = 1, BitCount = 32 };
        void* bits;
        nint dc = CreateCompatibleDC(0), bitmap = CreateDIBSection(dc, &header, 0, &bits, 0, 0);
        if (bitmap == 0) { DeleteDC(dc); return nothing; }
        nint old = SelectObject(dc, bitmap);
        bool found = false;
        int left = 0, right = 0, top = 0;
        if (PrintWindow(h, dc, 2 /* RENDERFULLCONTENT */))
        {
            var all = new Span<uint>(bits, fullWidth * fullHeight);
            for (int row = 0; row < height; row++) all.Slice((y + row) * fullWidth + x, width).CopyTo(all[(row * width)..]);
            found = LedgeFinder.TryFind(all[..(width * height)], width, height, scale, out left, out right, out top)
                && y + top > fullHeight / 2; // in a short window, the edge under the title bar is not a bar
        }
        SelectObject(dc, old);
        DeleteObject(bitmap);
        DeleteDC(dc);
        return new(h, bounds, found, left, right, bounds.Height - height + top);
    }
}
