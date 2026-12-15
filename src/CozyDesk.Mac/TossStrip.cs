using System.Runtime.InteropServices;
using static CozyDesk.Mac.Mac;

namespace CozyDesk.Mac;

/// <summary>
/// A nearly invisible strip along the top of the Dock that can be grabbed. The overlay itself never takes the mouse,
/// and this is there only while Control and Shift are held or play mode is on, so nothing else ever loses a click to it.
/// </summary>
sealed unsafe class TossStrip
{
    static readonly Dictionary<nint, TossStrip> s_strips = [];
    static nint s_class;
    readonly nint _window;
    bool _visible;
    Rect _at;

    public Action? Grabbed, LetGo;
    public bool Holding { get; private set; }
    public bool Visible => _visible;

    public TossStrip()
    {
        if (s_class == 0) s_class = MakeClass("CozyTossView", "NSView",
            ("mouseDown:", (nint)(delegate* unmanaged<nint, nint, nint, void>)&OnDown, "v@:@"),
            ("mouseUp:", (nint)(delegate* unmanaged<nint, nint, nint, void>)&OnUp, "v@:@"),
            ("acceptsFirstMouse:", (nint)(delegate* unmanaged<nint, nint, nint, byte>)&Yes, "B@:@"));
        _window = Panes.Clear(new Rect(0, 0, 10, 10), clickThrough: false, panel: true);
        // Windows with nothing in them let clicks through, so this is one step from nothing.
        Send(_window, Sel("setBackgroundColor:"), Send(Class("NSColor"), Sel("colorWithWhite:alpha:"), 1.0, 0.01));
        nint view = Send(Send(s_class, Sel("alloc")), Sel("initWithFrame:"), new Rect(0, 0, 10, 10));
        Send(_window, Sel("setContentView:"), view);
        s_strips[view] = this;
    }

    /// <param name="at">In points, from the bottom-left of the main screen.</param>
    public void Place(bool wanted, Rect at)
    {
        if (Holding) return; // never pull it away in the middle of a throw
        if (wanted != _visible)
        {
            _visible = wanted;
            Send(_window, wanted ? Sel("orderFrontRegardless") : Sel("orderOut:"), 0);
            _at = default;
        }
        if (!wanted || at == _at) return;
        _at = at;
        Send(_window, Sel("setFrame:display:"), at, 0);
    }

    [UnmanagedCallersOnly]
    static void OnDown(nint self, nint what, nint e)
    {
        if (!s_strips.TryGetValue(self, out var strip)) return;
        strip.Holding = true;
        strip.Grabbed?.Invoke();
    }

    [UnmanagedCallersOnly]
    static void OnUp(nint self, nint what, nint e)
    {
        if (!s_strips.TryGetValue(self, out var strip) || !strip.Holding) return;
        strip.Holding = false;
        strip.LetGo?.Invoke();
    }

    [UnmanagedCallersOnly] static byte Yes(nint self, nint what, nint e) => 1;
}
