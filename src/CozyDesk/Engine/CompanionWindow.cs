using System.Runtime.InteropServices;
using CozyDesk.Core;
using static CozyDesk.Engine.Native;

namespace CozyDesk.Engine;

/// <summary>
/// The pet on the taskbar. It is a separate small window because it must accept the mouse, unlike the overlay.
/// Transparent pixels still click through, courtesy of per-pixel alpha.
/// </summary>
sealed unsafe class CompanionWindow : IDisposable
{
    const string ClassNameText = "CozyDesk.Companion";
    const int DragThreshold = 4;
    static CompanionWindow? s_instance;

    readonly nint _hwnd;
    uint[] _art = [], _drawn = [], _scratch = [];
    readonly IdleActs _acts = new();
    int _seat, _lift;
    bool _turned, _mirrored;
    nint _dc, _bitmap, _oldBitmap;
    uint* _bits;
    int _pixel, _columns, _rows;
    float _clock, _pettedAt = -1000;
    bool _detailed;
    RectI _monitor;
    int _ground, _x, _y, _dragOffset, _dragStart;
    bool _pressed, _dragging, _dirty = true;

    /// <summary>Raised with the new 0..1 position after a drag.</summary>
    public Action<double>? Moved;
    public Action? HideRequested;
    public bool Visible { get; private set; }
    public Action? Hooted;
    /// <summary>Middle of the companion on the desktop.</summary>
    public int CentreX => _x + PixelWidth / 2;

    public CompanionWindow()
    {
        s_instance = this;
        RegisterClass(ClassNameText, &WndProc);
        _hwnd = CreateWindowExW(WS_EX_LAYERED | WS_EX_TOOLWINDOW | WS_EX_TOPMOST | WS_EX_NOACTIVATE,
            ClassNameText, "CozyDesk companion", WS_POPUP, 0, 0, 1, 1, 0, 0, GetModuleHandleW(0), 0);
    }

    int PixelWidth => _columns * _pixel;
    int PixelHeight => _rows * _pixel;

    /// <summary>Detailed art has enough pixels to show smoother movement.</summary>
    public int StepsPerSecond => _detailed ? CompanionArt.TicksPerSecond * 2 : CompanionArt.TicksPerSecond;

    public void Place(RectI monitor, int ground, float scale, Companion options)
    {
        // Detailed art keeps the size of each pixel and adds more of them; otherwise the pixels themselves grow.
        float size = (float)options.Size;
        bool detailed = options.Detailed && size >= CompanionArt.DetailedFrom;
        int pixel = Math.Max(2, (int)MathF.Round(3 * scale * (detailed ? 1 : size)));
        int columns = detailed ? (int)MathF.Round(CompanionArt.Width * size) : CompanionArt.Width;
        int rows = detailed ? (int)MathF.Round(CompanionArt.Height * size) : CompanionArt.Height;
        if (pixel != _pixel || columns != _columns || detailed != _detailed) Resize(pixel, columns, rows, detailed);
        (_monitor, _ground) = (monitor, ground);
        if (_dragging) return;
        MoveTo(monitor.Left + (int)(options.Position * Math.Max(1, monitor.Width - PixelWidth)));
    }

    void MoveTo(int x)
    {
        x = Math.Clamp(x, _monitor.Left, Math.Max(_monitor.Left, _monitor.Right - PixelWidth));
        _seat = x;
        Settle();
    }

    /// <summary>Puts the window at its seat, or wherever a chase has taken it.</summary>
    void Settle()
    {
        var (along, up, turned) = _acts.Path();
        // Run towards whichever side has room. The art faces left, so it is mirrored on the way to the right.
        bool right = _seat + PixelWidth / 2 < (_monitor.Left + _monitor.Right) / 2;
        int x = Math.Clamp(_seat + (int)(along * PixelWidth * (right ? 1 : -1)), _monitor.Left, Math.Max(_monitor.Left, _monitor.Right - PixelWidth));
        _lift = (int)(up * PixelHeight);
        _turned = _acts.Act == IdleAct.Chase && turned == right;
        int y = _ground - PixelHeight - _lift;
        if (x == _x && y == _y) return;
        (_x, _y, _dirty) = (x, y, true);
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
        _dirty = true;
    }

    /// <summary>Advances one animation step, touching the screen only if something changed.</summary>
    public void Tick(CompanionKind kind, Weather weather, bool night, bool antics)
    {
        if (_dc == 0) return;
        _clock += CompanionArt.TicksPerSecond / (float)StepsPerSecond;
        _acts.Update(_clock, kind, weather, DateTime.Now, !antics || _pressed || _clock - _pettedAt < 10);
        if (_acts.HootNow) Hooted?.Invoke();
        bool yawning = _acts.Act == IdleAct.Yawn;
        if (_detailed) DetailedArt.Compose(_art, _columns, _rows, kind, weather, _clock, _pettedAt, night, yawning);
        else CompanionArt.Compose(_art, kind, weather, (int)_clock, (int)_pettedAt, night, yawning);
        _acts.Draw(_art, _scratch, _columns, _rows, kind, weather);
        if (!_dragging) Settle();
        if (!_art.AsSpan().SequenceEqual(_drawn) || _turned != _mirrored)
        {
            _mirrored = _turned;
            _art.CopyTo(_drawn, 0);
            for (int y = 0; y < PixelHeight; y++)
                for (int x = 0; x < PixelWidth; x++)
                    _bits[y * PixelWidth + x] = _art[y / _pixel * _columns + (_mirrored ? _columns - 1 - x / _pixel : x / _pixel)];
            _dirty = true;
        }
        Present();
    }

    void Present()
    {
        if (!_dirty || !Visible || _dc == 0) return;
        _dirty = false;
        POINT position = new() { X = _x, Y = _y }, origin = default;
        SIZE size = new() { W = PixelWidth, H = PixelHeight };
        BLENDFUNCTION blend = new() { Alpha = 255, Format = 1 /* AC_SRC_ALPHA */ };
        UpdateLayeredWindow(_hwnd, 0, &position, &size, _dc, &origin, 0, &blend, 2 /* ULW_ALPHA */);
    }

    void Resize(int pixel, int columns, int rows, bool detailed)
    {
        FreeBitmap();
        (_pixel, _columns, _rows, _detailed) = (pixel, columns, rows, detailed);
        _art = new uint[columns * rows];
        _drawn = new uint[columns * rows];
        _scratch = new uint[columns * rows];
        BITMAPINFOHEADER header = new() { Size = (uint)sizeof(BITMAPINFOHEADER), Width = PixelWidth, Height = -PixelHeight, Planes = 1, BitCount = 32 };
        void* bits;
        _dc = CreateCompatibleDC(0);
        _bitmap = CreateDIBSection(_dc, &header, 0, &bits, 0, 0);
        _bits = (uint*)bits;
        _oldBitmap = SelectObject(_dc, _bitmap);
        _y = int.MinValue;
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
    static nint WndProc(nint h, uint m, nint w, nint l) => s_instance?.Handle(m) == true ? 0 : DefWindowProcW(h, m, w, l);

    bool Handle(uint message)
    {
        POINT cursor;
        switch (message)
        {
            case WM_LBUTTONDOWN:
                GetCursorPos(&cursor);
                (_pressed, _dragStart, _dragOffset) = (true, cursor.X, cursor.X - _x);
                SetCapture(_hwnd);
                return true;
            case WM_MOUSEMOVE when _pressed:
                GetCursorPos(&cursor);
                if (Math.Abs(cursor.X - _dragStart) >= DragThreshold) _dragging = true;
                if (_dragging) { MoveTo(cursor.X - _dragOffset); Present(); }
                return true;
            case WM_LBUTTONUP or WM_CAPTURECHANGED when _pressed: // capture can be taken away mid-drag, e.g. by Alt+Tab
                bool dragged = _dragging;
                _pressed = _dragging = false;
                ReleaseCapture();
                if (dragged) Moved?.Invoke((_x - _monitor.Left) / (double)Math.Max(1, _monitor.Width - PixelWidth));
                else if (message == WM_LBUTTONUP) _pettedAt = _clock + 1;
                return true;
            case WM_RBUTTONUP:
                HideRequested?.Invoke();
                return true;
            case WM_SETCURSOR:
                SetCursor(LoadCursorW(0, 32649 /* IDC_HAND */));
                return true;
        }
        return false;
    }

    public void Dispose()
    {
        s_instance = null;
        FreeBitmap();
        DestroyWindow(_hwnd);
    }
}
