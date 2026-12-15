using System.Runtime.InteropServices;
using CozyDesk.Core;
using static CozyDesk.Engine.Native;

namespace CozyDesk.Engine;

/// <summary>
/// A nearly invisible strip along the top of the taskbar that can be grabbed. The overlay itself never accepts the mouse,
/// and this exists only while Ctrl and Shift are held or play mode is on, so nothing else ever loses a click to it.
/// </summary>
sealed unsafe class TossStrip : IDisposable
{
    const string ClassNameText = "CozyDesk.Toss";
    static readonly Dictionary<nint, TossStrip> s_strips = [];
    static bool s_registered;
    readonly nint _hwnd;
    bool _visible, _pressed;
    RectI _at;

    public Action<int, int>? Grabbed;
    public Action? LetGo;
    public bool Holding => _pressed;
    public bool Visible => _visible;

    public TossStrip()
    {
        if (!s_registered) RegisterClass(ClassNameText, &WndProc);
        s_registered = true;
        _hwnd = CreateWindowExW(WS_EX_LAYERED | WS_EX_TOOLWINDOW | WS_EX_TOPMOST | WS_EX_NOACTIVATE, ClassNameText, "CozyDesk toss", WS_POPUP, 0, 0, 1, 1, 0, 0, GetModuleHandleW(0), 0);
        SetLayeredWindowAttributes(_hwnd, 0, 1, 2); // fully clear windows let clicks through, so it is one step from that
        s_strips[_hwnd] = this;
    }

    public void Place(bool wanted, RectI at)
    {
        if (_pressed) return; // never pull it away in the middle of a throw
        if (wanted != _visible)
        {
            _visible = wanted;
            ShowWindow(_hwnd, wanted ? SW_SHOWNOACTIVATE : SW_HIDE);
            _at = default;
        }
        if (!wanted || at == _at) return;
        _at = at;
        SetWindowPos(_hwnd, HWND_TOPMOST, at.Left, at.Top, at.Width, at.Height, SWP_NOACTIVATE);
    }

    [UnmanagedCallersOnly]
    static nint WndProc(nint h, uint m, nint w, nint l) => s_strips.TryGetValue(h, out var strip) && strip.Handle(m) ? 0 : DefWindowProcW(h, m, w, l);

    bool Handle(uint message)
    {
        switch (message)
        {
            case WM_LBUTTONDOWN:
                POINT p;
                GetCursorPos(&p);
                _pressed = true;
                SetCapture(_hwnd);
                Grabbed?.Invoke(p.X, p.Y);
                return true;
            case WM_LBUTTONUP or WM_CAPTURECHANGED when _pressed:
                _pressed = false;
                ReleaseCapture();
                LetGo?.Invoke();
                return true;
            case WM_SETCURSOR:
                SetCursor(LoadCursorW(0, 32649 /* IDC_HAND */));
                return true;
        }
        return false;
    }

    public void Dispose()
    {
        s_strips.Remove(_hwnd);
        DestroyWindow(_hwnd);
    }
}
