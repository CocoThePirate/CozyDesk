using System.Runtime.InteropServices;
using CozyDesk.Core;
using static CozyDesk.Mac.Mac;

namespace CozyDesk.Mac;

/// <summary>Borderless see-through windows that float above the Dock, on every desktop.</summary>
static class Panes
{
    /// <summary>Above the Dock (20), below the menu bar (24).</summary>
    public const int Level = 23;

    /// <param name="clickThrough">Ignore the mouse entirely, as the weather does.</param>
    /// <param name="panel">A panel that can take clicks without making CozyDesk the active app.</param>
    public static nint Clear(Rect frame, bool clickThrough, bool panel = false)
    {
        nint window = Send(Send(Class(panel ? "NSPanel" : "NSWindow"), Sel("alloc")), Sel("initWithContentRect:styleMask:backing:defer:"),
            frame, panel ? 1 << 7 /* non-activating */ : 0, 2, 0);
        Send(window, Sel("setReleasedWhenClosed:"), 0);
        Send(window, Sel("setOpaque:"), 0);
        Send(window, Sel("setHasShadow:"), 0);
        Send(window, Sel("setBackgroundColor:"), Send(Class("NSColor"), Sel("clearColor")));
        Send(window, Sel("setIgnoresMouseEvents:"), clickThrough ? 1 : 0);
        if (panel)
        {
            Send(window, Sel("setHidesOnDeactivate:"), 0);
            Send(window, Sel("setBecomesKeyOnlyIfNeeded:"), 1);
        }
        Send(window, Sel("setLevel:"), Level);
        Join(window, false);
        return window;
    }

    /// <summary>On every desktop, staying put in Mission Control and skipped by Cmd+`. Over full-screen apps only if asked.</summary>
    public static void Join(nint window, bool overFullscreen) =>
        Send(window, Sel("setCollectionBehavior:"), 1 << 0 | 1 << 4 | 1 << 6 | (overFullscreen ? 1 << 8 : 1 << 9));
}

/// <summary>
/// One companion's window, or a speech bubble's. It takes clicks only while the pointer is over one of its own solid pixels,
/// so the rest of its box clicks through to whatever is behind. It shows pixels and reports the mouse; it knows nothing of pets.
/// </summary>
sealed unsafe class PetWindow : IPetView
{
    const int DragThreshold = 4;
    static readonly Dictionary<nint, PetWindow> s_views = [];
    /// <summary>Every companion and bubble window there is.</summary>
    public static IReadOnlyCollection<PetWindow> All => s_views.Values;
    static nint s_class;

    /// <summary>The screen the companions live on, and its pixels per point.</summary>
    public static Rect Screen;
    public static float Scale = 1;

    readonly nint _window, _view, _layer;
    uint[] _drawn = [], _turned = [];
    int _columns, _rows, _pixel, _turn = -1, _across, _down;
    bool _mirrored, _pressed, _dragging, _takesMouse;
    Dot _pressedAt;
    Rect _frame;

    public Action? Clicked { get; set; }
    public Action? Grabbed { get; set; }
    public Action? Released { get; set; }
    public Action? MenuAsked { get; set; }
    public Action? Hovered { get; set; }
    public Action<int, int>? Dragged { get; set; }
    public bool Visible { get; private set; }
    /// <summary>Where it is, in points, and whether it is taking the mouse just now.</summary>
    public Rect Frame => _frame;
    public bool TakesMouse => _takesMouse;

    public PetWindow()
    {
        if (s_class == 0) s_class = MakeClass("CozyPetView", "NSView",
            ("mouseDown:", (nint)(delegate* unmanaged<nint, nint, nint, void>)&OnDown, "v@:@"),
            ("mouseDragged:", (nint)(delegate* unmanaged<nint, nint, nint, void>)&OnDrag, "v@:@"),
            ("mouseUp:", (nint)(delegate* unmanaged<nint, nint, nint, void>)&OnUp, "v@:@"),
            ("rightMouseDown:", (nint)(delegate* unmanaged<nint, nint, nint, void>)&OnRight, "v@:@"),
            ("acceptsFirstMouse:", (nint)(delegate* unmanaged<nint, nint, nint, byte>)&Yes, "B@:@"));
        _window = Panes.Clear(new Rect(0, 0, 10, 10), clickThrough: true, panel: true);
        _view = Send(Send(s_class, Sel("alloc")), Sel("initWithFrame:"), new Rect(0, 0, 10, 10));
        // A layer of our own, which AppKit leaves alone: it shows whatever picture it is given, enlarged without smoothing.
        _layer = Keep(New("CALayer"));
        Send(_layer, Sel("setMagnificationFilter:"), Text("nearest"));
        Send(_view, Sel("setLayer:"), _layer);
        Send(_view, Sel("setWantsLayer:"), 1);
        Send(_window, Sel("setContentView:"), _view);
        s_views[_view] = this;
    }

    public byte Alpha { set => Send(_window, Sel("setAlphaValue:"), value / 255.0); }

    public bool Secret { set => Send(_window, Sel("setSharingType:"), value ? 0 : 1); }

    public void Show(bool visible)
    {
        if (visible == Visible) return;
        Visible = visible;
        if (!visible) (_pressed, _dragging) = (false, false);
        Send(_window, visible ? Sel("orderFrontRegardless") : Sel("orderOut:"), 0);
        _turn = -1;
    }

    public void Present(ReadOnlySpan<uint> art, int columns, int rows, int pixel, int feetX, int feetY, bool mirrored, int turn)
    {
        if (!Visible) return;
        bool sideways = (turn & 1) == 1;
        int w = columns * pixel, h = rows * pixel;
        (int X, int Y) at = turn switch
        {
            0 => (feetX - w / 2, feetY - h),
            1 => (feetX - h, feetY - w / 2),
            2 => (feetX - w / 2, feetY),
            _ => (feetX, feetY - w / 2),
        };
        int across = sideways ? rows : columns, down = sideways ? columns : rows;
        if (columns != _columns || rows != _rows || pixel != _pixel)
            (_columns, _rows, _pixel, _drawn, _turned, _turn) = (columns, rows, pixel, new uint[columns * rows], new uint[columns * rows], -1);
        bool redraw = mirrored != _mirrored || turn != _turn || !art[..(columns * rows)].SequenceEqual(_drawn);
        var frame = new Rect(Screen.X + at.X / Scale, Screen.Top - (at.Y + down * pixel) / Scale, across * pixel / Scale, down * pixel / Scale);
        if (frame == _frame && !redraw) return;
        // Layers fade and slide between changes unless told not to, which would smear the pixel art.
        Send(Class("CATransaction"), Sel("begin"));
        Send(Class("CATransaction"), Sel("setDisableActions:"), 1);
        if (frame != _frame)
        {
            _frame = frame;
            Send(_window, Sel("setFrame:display:"), frame, 0);
            Send(_layer, Sel("setFrame:"), new Rect(0, 0, frame.W, frame.H));
        }
        if (redraw) Draw(art, columns, rows, mirrored, turn, across, down);
        Send(Class("CATransaction"), Sel("commit"));
    }

    void Draw(ReadOnlySpan<uint> art, int columns, int rows, bool mirrored, int turn, int across, int down)
    {
        art[..(columns * rows)].CopyTo(_drawn);
        (_mirrored, _turn, _across, _down) = (mirrored, turn, across, down);
        for (int y = 0; y < down; y++)
            for (int x = 0; x < across; x++)
            {
                var (sx, sy) = turn switch { 0 => (x, y), 1 => (columns - 1 - y, x), 2 => (columns - 1 - x, rows - 1 - y), _ => (y, rows - 1 - x) };
                _turned[y * across + x] = art[sy * columns + (mirrored ? columns - 1 - sx : sx)];
            }
        nint image = Image(_turned, across, down);
        Send(_layer, Sel("setContents:"), image);
        CGImageRelease(image);
    }

    /// <summary>Called often with the pointer's place, in points. Takes the mouse only over a solid pixel.</summary>
    public void Track(Dot pointer)
    {
        bool over = Visible && Over(pointer);
        if (over) Hovered?.Invoke();
        bool wanted = over || _pressed;
        if (wanted == _takesMouse) return;
        _takesMouse = wanted;
        Send(_window, Sel("setIgnoresMouseEvents:"), wanted ? 0 : 1);
    }

    bool Over(Dot p)
    {
        if (!_frame.Contains(p) || _across == 0) return false;
        int x = (int)((p.X - _frame.X) / _frame.W * _across), y = (int)((_frame.Top - p.Y) / _frame.H * _down);
        return x >= 0 && y >= 0 && x < _across && y < _down && _turned[y * _across + x] >> 24 > 0x40;
    }

    static Dot Pointer => SendDot(Class("NSEvent"), Sel("mouseLocation"));

    [UnmanagedCallersOnly]
    static void OnDown(nint self, nint what, nint e)
    {
        if (!s_views.TryGetValue(self, out var w)) return;
        if ((Send(e, Sel("modifierFlags")) & 1 << 18) != 0) { w.MenuAsked?.Invoke(); return; } // Control-click is the Mac's right click
        (w._pressed, w._dragging, w._pressedAt) = (true, false, Pointer);
    }

    [UnmanagedCallersOnly]
    static void OnDrag(nint self, nint what, nint e)
    {
        if (!s_views.TryGetValue(self, out var w) || !w._pressed) return;
        var p = Pointer;
        int dx = (int)Math.Round((p.X - w._pressedAt.X) * Scale), dy = (int)Math.Round((w._pressedAt.Y - p.Y) * Scale);
        if (!w._dragging && Math.Max(Math.Abs(dx), Math.Abs(dy)) >= DragThreshold) { w._dragging = true; w.Grabbed?.Invoke(); }
        if (w._dragging) w.Dragged?.Invoke(dx, dy);
    }

    [UnmanagedCallersOnly]
    static void OnUp(nint self, nint what, nint e)
    {
        if (!s_views.TryGetValue(self, out var w) || !w._pressed) return;
        bool dragged = w._dragging;
        (w._pressed, w._dragging) = (false, false);
        if (dragged) w.Released?.Invoke();
        else w.Clicked?.Invoke();
    }

    [UnmanagedCallersOnly]
    static void OnRight(nint self, nint what, nint e)
    {
        if (s_views.TryGetValue(self, out var w)) w.MenuAsked?.Invoke();
    }

    [UnmanagedCallersOnly] static byte Yes(nint self, nint what, nint e) => 1;

    public void Dispose()
    {
        s_views.Remove(_view);
        Send(_window, Sel("orderOut:"), 0);
        Send(_window, Sel("close"));
        Drop(_view);
        Drop(_layer);
        Drop(_window);
    }
}
