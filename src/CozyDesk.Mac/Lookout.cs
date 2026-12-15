using System.Runtime.InteropServices;
using static CozyDesk.Mac.Mac;

namespace CozyDesk.Mac;

/// <summary>
/// An ordinary window showing a friend's world, enlarged by whole pixels. During a snowball fight it also takes the
/// mouse: press, drag to aim and let go to throw. It shows pixels and reports drags; it knows nothing of friends.
/// </summary>
sealed unsafe class LookoutWindow
{
    const int Zoom = 2;
    static readonly Dictionary<nint, LookoutWindow> s_views = [];
    static nint s_view, s_delegate;

    readonly nint _window, _view, _layer;
    int _width, _height;
    bool _open = true;

    public Action? Closed;
    /// <summary>Press, drag and release, in the picture's own pixels.</summary>
    public Action<float, float>? Pressed, Dragged, Let;
    public bool Open => _open;

    public LookoutWindow(string title)
    {
        if (s_view == 0)
        {
            s_view = MakeClass("CozyLookView", "NSView",
                ("mouseDown:", (nint)(delegate* unmanaged<nint, nint, nint, void>)&OnDown, "v@:@"),
                ("mouseDragged:", (nint)(delegate* unmanaged<nint, nint, nint, void>)&OnDrag, "v@:@"),
                ("mouseUp:", (nint)(delegate* unmanaged<nint, nint, nint, void>)&OnUp, "v@:@"),
                ("acceptsFirstMouse:", (nint)(delegate* unmanaged<nint, nint, nint, byte>)&Yes, "B@:@"));
            s_delegate = New(MakeClass("CozyLookDelegate", "NSObject",
                ("windowWillClose:", (nint)(delegate* unmanaged<nint, nint, nint, void>)&OnClose, "v@:@")));
        }
        var frame = new Rect(0, 0, 800, 300);
        _window = Send(Send(Class("NSWindow"), Sel("alloc")), Sel("initWithContentRect:styleMask:backing:defer:"), frame, 1 | 2 | 4, 2, 0);
        Send(_window, Sel("setReleasedWhenClosed:"), 0);
        Send(_window, Sel("setTitle:"), Text(title));
        Send(_window, Sel("setDelegate:"), s_delegate);
        _view = Send(Send(s_view, Sel("alloc")), Sel("initWithFrame:"), frame);
        _layer = Keep(New("CALayer"));
        Send(_layer, Sel("setMagnificationFilter:"), Text("nearest"));
        Send(_view, Sel("setLayer:"), _layer);
        Send(_view, Sel("setWantsLayer:"), 1);
        Send(_window, Sel("setContentView:"), _view);
        s_views[_view] = this;
        s_views[_window] = this;
    }

    /// <summary>Shows a new picture, sizing the window to fit it the first time and whenever its size changes.</summary>
    public void Present(uint[] pixels, int width, int height)
    {
        if (!_open) return;
        Send(Class("CATransaction"), Sel("begin"));
        Send(Class("CATransaction"), Sel("setDisableActions:"), 1);
        if (width != _width || height != _height)
        {
            bool first = _width == 0;
            (_width, _height) = (width, height);
            Send(_window, Sel("setContentSize:"), new Dot(width * Zoom, height * Zoom));
            Send(_layer, Sel("setFrame:"), new Rect(0, 0, width * Zoom, height * Zoom));
            if (first)
            {
                Send(_window, Sel("center"));
                Send(Send(Class("NSApplication"), Sel("sharedApplication")), Sel("activateIgnoringOtherApps:"), 1);
                Send(_window, Sel("makeKeyAndOrderFront:"), 0);
            }
        }
        nint image = Image(pixels, width, height);
        Send(_layer, Sel("setContents:"), image);
        CGImageRelease(image);
        Send(Class("CATransaction"), Sel("commit"));
    }

    public void Close()
    {
        if (_open) Send(_window, Sel("close"));
    }

    (float X, float Y) Where(nint e)
    {
        var p = SendDot(e, Sel("locationInWindow"));
        return ((float)(p.X / Zoom), (float)((_height * Zoom - p.Y) / Zoom));
    }

    [UnmanagedCallersOnly]
    static void OnDown(nint self, nint what, nint e)
    {
        if (s_views.TryGetValue(self, out var w)) { var (x, y) = w.Where(e); w.Pressed?.Invoke(x, y); }
    }

    [UnmanagedCallersOnly]
    static void OnDrag(nint self, nint what, nint e)
    {
        if (s_views.TryGetValue(self, out var w)) { var (x, y) = w.Where(e); w.Dragged?.Invoke(x, y); }
    }

    [UnmanagedCallersOnly]
    static void OnUp(nint self, nint what, nint e)
    {
        if (s_views.TryGetValue(self, out var w)) { var (x, y) = w.Where(e); w.Let?.Invoke(x, y); }
    }

    [UnmanagedCallersOnly]
    static void OnClose(nint self, nint what, nint note)
    {
        if (!s_views.TryGetValue(Send(note, Sel("object")), out var w)) return;
        w._open = false;
        s_views.Remove(w._window);
        s_views.Remove(w._view);
        w.Closed?.Invoke();
    }

    [UnmanagedCallersOnly] static byte Yes(nint self, nint what, nint e) => 1;
}
