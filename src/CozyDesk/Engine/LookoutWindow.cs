using System.Runtime.InteropServices;
using CozyDesk.Core;
using static CozyDesk.Engine.Native;

namespace CozyDesk.Engine;

/// <summary>
/// An ordinary window showing a friend's world, enlarged by whole pixels. During a snowball fight it also takes the
/// mouse: press, drag to aim and let go to throw. It knows nothing of friends or fights: it shows pixels and reports drags.
/// </summary>
sealed unsafe partial class LookoutWindow : IDisposable
{
    const string ClassNameText = "CozyDesk.Lookout";
    static readonly Dictionary<nint, LookoutWindow> s_windows = [];
    static bool s_registered;

    readonly nint _hwnd;
    uint[] _pixels = [];
    int _width, _height, _zoom = 2;
    bool _pressed;

    /// <summary>The window was closed by its owner.</summary>
    public Action? Closed;
    /// <summary>Press, drag and release, in the picture's own pixels.</summary>
    public Action<float, float>? Pressed, Dragged, Let;

    public LookoutWindow(string title)
    {
        if (!s_registered) RegisterClass(ClassNameText, &WndProc);
        s_registered = true;
        _hwnd = CreateWindowExW(0, ClassNameText, title, 0x00CF0000 /* WS_OVERLAPPEDWINDOW */ & ~0x00050000u /* not resizable or maximizable */,
            unchecked((int)0x80000000) /* CW_USEDEFAULT */, 0, 800, 300, 0, 0, GetModuleHandleW(0), 0);
        s_windows[_hwnd] = this;
    }

    public bool Open => IsWindow(_hwnd);

    public void Title(string title) => SetWindowTextW(_hwnd, title);

    /// <summary>Shows a new picture, sizing the window to fit it the first time and whenever its size changes.</summary>
    public void Present(uint[] pixels, int width, int height)
    {
        if (width != _width || height != _height)
        {
            (_width, _height) = (width, height);
            uint dpi = GetDpiForWindow(_hwnd);
            _zoom = Math.Max(1, (int)MathF.Round(2 * dpi / 96f));
            RectI r = new(0, 0, width * _zoom, height * _zoom);
            AdjustWindowRectExForDpi(&r, 0x00CF0000 & ~0x00050000u, false, 0, dpi);
            SetWindowPos(_hwnd, 0, 0, 0, r.Width, r.Height, SWP_NOMOVE | SWP_NOACTIVATE | 0x4 /* NOZORDER */);
            ShowWindow(_hwnd, 5 /* SW_SHOW */);
            SetForegroundWindow(_hwnd);
        }
        _pixels = pixels;
        InvalidateRect(_hwnd, 0, false);
    }

    [UnmanagedCallersOnly]
    static nint WndProc(nint h, uint m, nint w, nint l) => s_windows.TryGetValue(h, out var window) && window.Handle(m, l) is { } r ? r : DefWindowProcW(h, m, w, l);

    nint? Handle(uint message, nint l)
    {
        float x = (short)(l & 0xFFFF) / (float)_zoom, y = (short)((l >> 16) & 0xFFFF) / (float)_zoom;
        switch (message)
        {
            case 0xF /* WM_PAINT */:
                PAINTSTRUCT ps;
                nint dc = BeginPaint(_hwnd, &ps);
                if (_pixels.Length >= _width * _height && _width > 0)
                {
                    BITMAPINFOHEADER header = new() { Size = (uint)sizeof(BITMAPINFOHEADER), Width = _width, Height = -_height, Planes = 1, BitCount = 32 };
                    fixed (uint* p = _pixels)
                        StretchDIBits(dc, 0, 0, _width * _zoom, _height * _zoom, 0, 0, _width, _height, p, &header, 0, 0x00CC0020 /* SRCCOPY */);
                }
                EndPaint(_hwnd, &ps);
                return 0;
            case 0x14 /* WM_ERASEBKGND */:
                return 1;
            case WM_LBUTTONDOWN:
                _pressed = true;
                SetCapture(_hwnd);
                Pressed?.Invoke(x, y);
                return 0;
            case WM_MOUSEMOVE when _pressed:
                Dragged?.Invoke(x, y);
                return 0;
            case WM_LBUTTONUP when _pressed:
                _pressed = false;
                ReleaseCapture();
                Let?.Invoke(x, y);
                return 0;
            case WM_CLOSE:
                Closed?.Invoke();
                DestroyWindow(_hwnd);
                return 0;
            case WM_DESTROY:
                s_windows.Remove(_hwnd);
                return 0;
        }
        return null;
    }

    public void Dispose()
    {
        if (IsWindow(_hwnd)) DestroyWindow(_hwnd);
        s_windows.Remove(_hwnd);
    }

    [StructLayout(LayoutKind.Sequential)]
    struct PAINTSTRUCT { public nint Dc; public int Erase; public RectI Paint; public int Restore, IncUpdate; public fixed byte Reserved[32]; }

    [LibraryImport("user32")] private static partial nint BeginPaint(nint hwnd, PAINTSTRUCT* ps);
    [LibraryImport("user32")] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool EndPaint(nint hwnd, PAINTSTRUCT* ps);
    [LibraryImport("user32")] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool InvalidateRect(nint hwnd, nint rect, [MarshalAs(UnmanagedType.Bool)] bool erase);
    [LibraryImport("user32", StringMarshalling = StringMarshalling.Utf16)] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool SetWindowTextW(nint hwnd, string text);
    [LibraryImport("user32")] private static partial uint GetDpiForWindow(nint hwnd);
    [LibraryImport("user32")] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool AdjustWindowRectExForDpi(RectI* rect, uint style, [MarshalAs(UnmanagedType.Bool)] bool menu, uint exStyle, uint dpi);
    [LibraryImport("gdi32")] private static partial int StretchDIBits(nint dc, int x, int y, int w, int h, int sx, int sy, int sw, int sh, void* bits, BITMAPINFOHEADER* info, uint usage, uint rop);
}
