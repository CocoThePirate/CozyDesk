using System.Runtime.InteropServices;
using CozyDesk.Core;
using static CozyDesk.Engine.Native;

namespace CozyDesk.Engine;

/// <summary>
/// One companion's window. It is separate from the overlay because it must accept the mouse; transparent pixels still
/// click through, courtesy of per-pixel alpha. It knows nothing about pets: it shows pixels and reports the mouse.
/// </summary>
sealed unsafe class PetWindow : IPetView
{
    const string ClassNameText = "CozyDesk.Companion";
    const int DragThreshold = 4;
    static readonly Dictionary<nint, PetWindow> s_windows = [];
    static bool s_registered;

    readonly nint _hwnd;
    nint _dc, _bitmap, _oldBitmap;
    uint* _bits;
    uint[] _drawn = [];
    int _columns, _rows, _pixel, _side, _turn = -1;
    bool _mirrored, _pressed, _dragging, _secret;
    byte _alpha = 255;
    POINT _at, _pressedAt;

    public Action? Clicked { get; set; }
    public Action? Grabbed { get; set; }
    public Action? Released { get; set; }
    public Action? MenuAsked { get; set; }
    public Action? Hovered { get; set; }
    public Action<int, int>? Dragged { get; set; }
    public bool Visible { get; private set; }

    public PetWindow()
    {
        if (!s_registered) RegisterClass(ClassNameText, &WndProc);
        s_registered = true;
        _hwnd = CreateWindowExW(WS_EX_LAYERED | WS_EX_TOOLWINDOW | WS_EX_TOPMOST | WS_EX_NOACTIVATE,
            ClassNameText, "CozyDesk companion", WS_POPUP, 0, 0, 1, 1, 0, 0, GetModuleHandleW(0), 0);
        s_windows[_hwnd] = this;
    }

    /// <summary>Leaves this window out of screenshots, recordings and shared screens, while it stays visible here.</summary>
    public bool Secret
    {
        set
        {
            if (_secret == value) return;
            _secret = value;
            SetWindowDisplayAffinity(_hwnd, value ? WDA_EXCLUDEFROMCAPTURE : 0);
        }
    }

    /// <summary>0 (gone) to 255 (solid), for fading everything out together.</summary>
    public byte Alpha
    {
        set
        {
            if (_alpha == value) return;
            _alpha = value;
            _turn = -1; // show it at the next opportunity
        }
    }

    public void Show(bool visible)
    {
        if (visible == Visible) return;
        Visible = visible;
        if (visible)
        {
            ShowWindow(_hwnd, SW_SHOWNOACTIVATE);
            SetWindowPos(_hwnd, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
        }
        else
        {
            if (_pressed) ReleaseCapture();
            _pressed = _dragging = false;
            ShowWindow(_hwnd, SW_HIDE);
        }
        _turn = -1;
    }

    /// <summary>Puts a picture on the screen with its feet at a point. Does nothing when neither has changed.</summary>
    /// <param name="turn">Quarter turns anticlockwise: which edge of the screen the feet are on.</param>
    public void Present(ReadOnlySpan<uint> art, int columns, int rows, int pixel, int feetX, int feetY, bool mirrored, int turn)
    {
        if (!Visible) return;
        bool sideways = (turn & 1) == 1;
        int w = columns * pixel, h = rows * pixel, across = sideways ? h : w, down = sideways ? w : h;
        POINT at = turn switch
        {
            0 => new() { X = feetX - w / 2, Y = feetY - h },
            1 => new() { X = feetX - h, Y = feetY - w / 2 },
            2 => new() { X = feetX - w / 2, Y = feetY },
            _ => new() { X = feetX, Y = feetY - w / 2 },
        };
        if (columns != _columns || rows != _rows || pixel != _pixel || _dc == 0) Resize(columns, rows, pixel);
        bool redraw = mirrored != _mirrored || turn != _turn || !art[..(columns * rows)].SequenceEqual(_drawn);
        if (!redraw && at.X == _at.X && at.Y == _at.Y) return;
        if (!redraw)
        {
            // Gliding along between two steps: Windows keeps the picture, which is far cheaper than handing it over again.
            _at = at;
            SetWindowPos(_hwnd, 0, at.X, at.Y, 0, 0, SWP_NOSIZE | SWP_NOACTIVATE | 0x4 /* NOZORDER */ | 0x8 /* NOREDRAW */);
            return;
        }
        {
            art[..(columns * rows)].CopyTo(_drawn);
            (_mirrored, _turn) = (mirrored, turn);
            for (int y = 0; y < down; y++)
                for (int x = 0; x < across; x++)
                {
                    int dx = x / pixel, dy = y / pixel;
                    var (sx, sy) = turn switch { 0 => (dx, dy), 1 => (columns - 1 - dy, dx), 2 => (columns - 1 - dx, rows - 1 - dy), _ => (dy, rows - 1 - dx) };
                    _bits[y * _side + x] = art[sy * columns + (mirrored ? columns - 1 - sx : sx)];
                }
        }
        _at = at;
        POINT origin = default;
        SIZE size = new() { W = across, H = down };
        BLENDFUNCTION blend = new() { Alpha = _alpha, Format = 1 /* AC_SRC_ALPHA */ };
        UpdateLayeredWindow(_hwnd, 0, &at, &size, _dc, &origin, 0, &blend, 2 /* ULW_ALPHA */);
    }

    void Resize(int columns, int rows, int pixel)
    {
        FreeBitmap();
        (_columns, _rows, _pixel, _side, _turn) = (columns, rows, pixel, Math.Max(columns, rows) * pixel, -1);
        _drawn = new uint[columns * rows];
        BITMAPINFOHEADER header = new() { Size = (uint)sizeof(BITMAPINFOHEADER), Width = _side, Height = -_side, Planes = 1, BitCount = 32 }; // square, so it can turn
        void* bits;
        _dc = CreateCompatibleDC(0);
        _bitmap = CreateDIBSection(_dc, &header, 0, &bits, 0, 0);
        _bits = (uint*)bits;
        _oldBitmap = SelectObject(_dc, _bitmap);
    }

    void FreeBitmap()
    {
        if (_dc == 0) return;
        SelectObject(_dc, _oldBitmap);
        DeleteObject(_bitmap);
        DeleteDC(_dc);
        _dc = 0;
    }

    [UnmanagedCallersOnly]
    static nint WndProc(nint h, uint m, nint w, nint l) => s_windows.TryGetValue(h, out var window) && window.Handle(m) ? 0 : DefWindowProcW(h, m, w, l);

    bool Handle(uint message)
    {
        POINT cursor;
        switch (message)
        {
            case WM_LBUTTONDOWN:
                GetCursorPos(&cursor);
                (_pressed, _pressedAt) = (true, cursor);
                SetCapture(_hwnd);
                return true;
            case WM_MOUSEMOVE:
                if (!_pressed) { Hovered?.Invoke(); return true; }
                GetCursorPos(&cursor);
                int dx = cursor.X - _pressedAt.X, dy = cursor.Y - _pressedAt.Y;
                if (!_dragging && Math.Max(Math.Abs(dx), Math.Abs(dy)) >= DragThreshold) { _dragging = true; Grabbed?.Invoke(); }
                if (_dragging) Dragged?.Invoke(dx, dy);
                return true;
            case WM_LBUTTONUP or WM_CAPTURECHANGED when _pressed: // capture can be taken away mid-drag, e.g. by Alt+Tab
                bool dragged = _dragging;
                _pressed = _dragging = false;
                ReleaseCapture();
                if (dragged) Released?.Invoke();
                else if (message == WM_LBUTTONUP) Clicked?.Invoke();
                return true;
            case WM_RBUTTONUP:
                MenuAsked?.Invoke();
                return true;
            case WM_SETCURSOR:
                SetCursor(LoadCursorW(0, 32649 /* IDC_HAND */));
                return true;
        }
        return false;
    }

    public void Dispose()
    {
        s_windows.Remove(_hwnd);
        FreeBitmap();
        DestroyWindow(_hwnd);
    }
}
