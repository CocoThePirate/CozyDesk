using System.Runtime.InteropServices;
using CozyDesk.Core;

namespace CozyDesk.Engine;

/// <summary>The slice of Win32 the engine uses.</summary>
static unsafe partial class Native
{
    public const uint WS_POPUP = 0x80000000;
    public const uint WS_EX_TOPMOST = 0x8, WS_EX_TRANSPARENT = 0x20, WS_EX_TOOLWINDOW = 0x80, WS_EX_LAYERED = 0x80000,
        WS_EX_NOREDIRECTIONBITMAP = 0x200000, WS_EX_NOACTIVATE = 0x8000000;
    public const uint WM_DESTROY = 0x2, WM_CLOSE = 0x10, WM_QUIT = 0x12, WM_ENDSESSION = 0x16, WM_SETCURSOR = 0x20, WM_SETTINGCHANGE = 0x1A,
        WM_COPYDATA = 0x4A, WM_DISPLAYCHANGE = 0x7E, WM_NCHITTEST = 0x84, WM_TIMER = 0x113, WM_MOUSEMOVE = 0x200, WM_LBUTTONDOWN = 0x201, WM_LBUTTONUP = 0x202,
        WM_RBUTTONUP = 0x205, WM_CAPTURECHANGED = 0x215, WM_POWERBROADCAST = 0x218, WM_WTSSESSION_CHANGE = 0x2B1, WM_HOTKEY = 0x312, WM_APP = 0x8000;
    public const int SW_HIDE = 0, SW_SHOWNOACTIVATE = 4;
    public const uint SWP_NOSIZE = 1, SWP_NOMOVE = 2, SWP_NOACTIVATE = 0x10;
    public static readonly nint HWND_TOPMOST = -1;

    [StructLayout(LayoutKind.Sequential)]
    public struct WNDCLASSEX
    {
        public uint Size, Style;
        public delegate* unmanaged<nint, uint, nint, nint, nint> WndProc;
        public int ClsExtra, WndExtra;
        public nint Instance, Icon, Cursor, Background;
        public char* MenuName;
        public char* ClassName;
        public nint IconSm;
    }

    [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] public struct SIZE { public int W, H; }
    [StructLayout(LayoutKind.Sequential)] public struct MSG { public nint Hwnd; public uint Message; public nint W, L; public uint Time; public POINT Pt; }
    [StructLayout(LayoutKind.Sequential)] public struct COPYDATASTRUCT { public nint Data; public int Size; public nint Ptr; }
    [StructLayout(LayoutKind.Sequential)] public struct MONITORINFOEX { public uint Size; public RectI Monitor, Work; public uint Flags; public fixed char Device[32]; }
    [StructLayout(LayoutKind.Sequential)] public struct DISPLAY_DEVICE { public uint Size; public fixed char Name[32]; public fixed char Text[128]; public uint State; public fixed char Id[128]; public fixed char Key[128]; }
    [StructLayout(LayoutKind.Sequential)] public struct SYSTEM_POWER_STATUS { public byte AC, BatteryFlag, Percent, Saver; public uint Life, FullLife; }
    [StructLayout(LayoutKind.Sequential)] public struct BLENDFUNCTION { public byte Op, Flags, Alpha, Format; }
    [StructLayout(LayoutKind.Sequential)]
    public struct BITMAPINFOHEADER
    {
        public uint Size; public int Width, Height; public ushort Planes, BitCount;
        public uint Compression, SizeImage; public int Xppm, Yppm; public uint ClrUsed, ClrImportant;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct NOTIFYICONDATA
    {
        public uint Size;
        public nint Hwnd;
        public uint Id, Flags, CallbackMessage;
        public nint Icon;
        public fixed char Tip[128];
        public uint State, StateMask;
        public fixed char Info[256];
        public uint Version;
        public fixed char InfoTitle[64];
        public uint InfoFlags;
        public Guid Guid;
        public nint BalloonIcon;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct PROCESS_MEMORY_COUNTERS_EX2
    {
        public uint Size, PageFaults;
        public nuint PeakWorkingSet, WorkingSet, QuotaPeakPaged, QuotaPaged, QuotaPeakNonPaged, QuotaNonPaged, Pagefile, PeakPagefile, PrivateUsage;
        public nuint PrivateWorkingSet;
        public ulong SharedCommit;
    }

    [LibraryImport("user32", SetLastError = true)] public static partial ushort RegisterClassExW(WNDCLASSEX* c);
    [LibraryImport("user32", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    public static partial nint CreateWindowExW(uint ex, string cls, string name, uint style, int x, int y, int w, int h, nint parent, nint menu, nint inst, nint param);
    [LibraryImport("user32")] public static partial nint DefWindowProcW(nint h, uint m, nint w, nint l);
    [LibraryImport("user32")][return: MarshalAs(UnmanagedType.Bool)] public static partial bool DestroyWindow(nint h);
    [LibraryImport("user32")][return: MarshalAs(UnmanagedType.Bool)] public static partial bool ShowWindow(nint h, int cmd);
    [LibraryImport("user32")][return: MarshalAs(UnmanagedType.Bool)] public static partial bool SetWindowPos(nint h, nint after, int x, int y, int w, int hgt, uint flags);
    [LibraryImport("user32")][return: MarshalAs(UnmanagedType.Bool)] public static partial bool SetLayeredWindowAttributes(nint h, uint key, byte alpha, uint flags);
    [LibraryImport("user32")][return: MarshalAs(UnmanagedType.Bool)] public static partial bool PeekMessageW(MSG* m, nint h, uint min, uint max, uint remove);
    [LibraryImport("user32")][return: MarshalAs(UnmanagedType.Bool)] public static partial bool TranslateMessage(MSG* m);
    [LibraryImport("user32")] public static partial nint DispatchMessageW(MSG* m);
    [LibraryImport("user32")] public static partial void PostQuitMessage(int code);
    [LibraryImport("user32")][return: MarshalAs(UnmanagedType.Bool)] public static partial bool PostMessageW(nint h, uint m, nint w, nint l);
    [LibraryImport("user32")] public static partial nint SendMessageTimeoutW(nint h, uint m, nint w, nint l, uint flags, uint ms, nint* result);
    [LibraryImport("user32")] public static partial uint MsgWaitForMultipleObjectsEx(uint n, nint* handles, uint ms, uint mask, uint flags);
    [LibraryImport("user32", StringMarshalling = StringMarshalling.Utf16)] public static partial nint FindWindowW(string? cls, string? name);
    [LibraryImport("user32", StringMarshalling = StringMarshalling.Utf16)] public static partial nint FindWindowExW(nint parent, nint after, string cls, string? name);
    [LibraryImport("user32", StringMarshalling = StringMarshalling.Utf16)] public static partial uint RegisterWindowMessageW(string name);
    [LibraryImport("user32")][return: MarshalAs(UnmanagedType.Bool)] public static partial bool IsWindow(nint h);
    [LibraryImport("user32")][return: MarshalAs(UnmanagedType.Bool)] public static partial bool IsWindowVisible(nint h);
    [LibraryImport("user32")][return: MarshalAs(UnmanagedType.Bool)] public static partial bool IsZoomed(nint h);
    [LibraryImport("user32")] public static partial nint GetForegroundWindow();
    [LibraryImport("user32")][return: MarshalAs(UnmanagedType.Bool)] public static partial bool SetForegroundWindow(nint h);
    [LibraryImport("user32")][return: MarshalAs(UnmanagedType.Bool)] public static partial bool AllowSetForegroundWindow(uint pid);
    [LibraryImport("user32")] public static partial nint WindowFromPoint(POINT p);
    [LibraryImport("user32")] public static partial nint GetAncestor(nint h, uint flags);
    [LibraryImport("user32")][return: MarshalAs(UnmanagedType.Bool)] public static partial bool GetWindowRect(nint h, RectI* r);
    [LibraryImport("user32")] public static partial int GetClassNameW(nint h, char* buffer, int max);
    [LibraryImport("user32")] public static partial nint GetWindowLongPtrW(nint h, int index);
    [LibraryImport("user32")] public static partial nint MonitorFromWindow(nint h, uint flags);
    [LibraryImport("user32")][return: MarshalAs(UnmanagedType.Bool)] public static partial bool GetMonitorInfoW(nint m, MONITORINFOEX* info);
    [LibraryImport("user32")][return: MarshalAs(UnmanagedType.Bool)] public static partial bool EnumDisplayDevicesW(char* device, uint index, DISPLAY_DEVICE* info, uint flags);
    [LibraryImport("user32")][return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool EnumDisplayMonitors(nint dc, nint clip, delegate* unmanaged<nint, nint, RectI*, nint, int> proc, nint data);
    [LibraryImport("user32")][return: MarshalAs(UnmanagedType.Bool)] public static partial bool RegisterHotKey(nint h, int id, uint mods, uint vk);
    [LibraryImport("user32")][return: MarshalAs(UnmanagedType.Bool)] public static partial bool UnregisterHotKey(nint h, int id);
    [LibraryImport("user32")][return: MarshalAs(UnmanagedType.Bool)] public static partial bool GetCursorPos(POINT* p);
    [LibraryImport("user32")] public static partial nint SetCapture(nint h);
    [LibraryImport("user32")][return: MarshalAs(UnmanagedType.Bool)] public static partial bool ReleaseCapture();
    [LibraryImport("user32")] public static partial nint LoadCursorW(nint inst, nint id);
    [LibraryImport("user32")] public static partial nint SetCursor(nint c);
    [LibraryImport("user32")] public static partial nint CreatePopupMenu();
    [LibraryImport("user32", StringMarshalling = StringMarshalling.Utf16)][return: MarshalAs(UnmanagedType.Bool)] public static partial bool AppendMenuW(nint menu, uint flags, nint id, string? text);
    [LibraryImport("user32")] public static partial int TrackPopupMenuEx(nint menu, uint flags, int x, int y, nint h, nint p);
    [LibraryImport("user32")][return: MarshalAs(UnmanagedType.Bool)] public static partial bool DestroyMenu(nint menu);
    [LibraryImport("user32")] public static partial nint CreateIconFromResourceEx(byte* bits, uint size, int icon, uint ver, int w, int h, uint flags);
    [LibraryImport("user32")] public static partial int GetSystemMetrics(int i);
    [LibraryImport("user32")] public static partial nint SetTimer(nint h, nint id, uint ms, nint fn);
    [LibraryImport("user32")][return: MarshalAs(UnmanagedType.Bool)] public static partial bool KillTimer(nint h, nint id);
    [LibraryImport("user32")] public static partial nint RegisterPowerSettingNotification(nint h, Guid* guid, uint flags);
    [LibraryImport("user32")][return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool UpdateLayeredWindow(nint h, nint dst, POINT* pos, SIZE* size, nint src, POINT* srcPos, uint key, BLENDFUNCTION* blend, uint flags);

    [LibraryImport("user32")][return: MarshalAs(UnmanagedType.Bool)] public static partial bool EnumWindows(delegate* unmanaged<nint, nint, int> proc, nint data);
    [LibraryImport("user32")][return: MarshalAs(UnmanagedType.Bool)] public static partial bool IsIconic(nint h);
    [LibraryImport("user32")][return: MarshalAs(UnmanagedType.Bool)] public static partial bool IsHungAppWindow(nint h);
    [LibraryImport("user32")][return: MarshalAs(UnmanagedType.Bool)] public static partial bool GetWindowDisplayAffinity(nint h, uint* affinity);
    public const uint WDA_EXCLUDEFROMCAPTURE = 0x11;
    [LibraryImport("user32")][return: MarshalAs(UnmanagedType.Bool)] public static partial bool SetWindowDisplayAffinity(nint h, uint affinity);
    [LibraryImport("user32")] public static partial short GetAsyncKeyState(int key);
    [LibraryImport("user32")][return: MarshalAs(UnmanagedType.Bool)] public static partial bool PrintWindow(nint h, nint dc, uint flags);
    [LibraryImport("user32")][return: MarshalAs(UnmanagedType.Bool)] public static partial bool GetLastInputInfo(uint* info);
    [LibraryImport("dwmapi")] public static partial int DwmGetWindowAttribute(nint h, int attribute, int* value, int size);

    [LibraryImport("shell32")][return: MarshalAs(UnmanagedType.Bool)] public static partial bool Shell_NotifyIconW(uint msg, NOTIFYICONDATA* data);
    [LibraryImport("shcore")] public static partial int GetDpiForMonitor(nint m, int type, uint* x, uint* y);
    [LibraryImport("wtsapi32")][return: MarshalAs(UnmanagedType.Bool)] public static partial bool WTSRegisterSessionNotification(nint h, uint flags);

    [LibraryImport("gdi32")] public static partial nint CreateCompatibleDC(nint dc);
    [LibraryImport("gdi32")] public static partial nint CreateDIBSection(nint dc, BITMAPINFOHEADER* bmi, uint usage, void** bits, nint section, uint offset);
    [LibraryImport("gdi32")] public static partial nint SelectObject(nint dc, nint obj);
    [LibraryImport("gdi32")][return: MarshalAs(UnmanagedType.Bool)] public static partial bool DeleteObject(nint obj);
    [LibraryImport("gdi32")][return: MarshalAs(UnmanagedType.Bool)] public static partial bool DeleteDC(nint dc);

    [LibraryImport("kernel32")] public static partial nint GetModuleHandleW(nint name);
    [LibraryImport("kernel32")][return: MarshalAs(UnmanagedType.Bool)] public static partial bool GetSystemPowerStatus(SYSTEM_POWER_STATUS* s);
    [LibraryImport("kernel32")] public static partial nint CreateWaitableTimerExW(nint sec, nint name, uint flags, uint access);
    [LibraryImport("kernel32")][return: MarshalAs(UnmanagedType.Bool)] public static partial bool SetWaitableTimer(nint t, long* due, int period, nint fn, nint arg, int resume);
    [LibraryImport("kernel32")] public static partial nint GetCurrentProcess();
    [LibraryImport("kernel32")][return: MarshalAs(UnmanagedType.Bool)] public static partial bool SetProcessInformation(nint p, int cls, void* info, uint size);
    [LibraryImport("kernel32", EntryPoint = "K32GetProcessMemoryInfo")][return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool GetProcessMemoryInfo(nint p, PROCESS_MEMORY_COUNTERS_EX2* c, uint size);

    [LibraryImport("user32")] private static partial uint GetWindowThreadProcessId(nint h, uint* pid);

    public static uint ProcessOf(nint window)
    {
        uint id = 0;
        if (window != 0) GetWindowThreadProcessId(window, &id);
        return id;
    }

    public static void WaitForProcess(uint id, int milliseconds)
    {
        if (id == 0) return;
        try
        {
            using var process = System.Diagnostics.Process.GetProcessById((int)id);
            process.WaitForExit(milliseconds);
        }
        catch (ArgumentException) { } // already gone
    }

    /// <summary>Private working set in MB: the number Task Manager shows.</summary>
    public static double PrivateMemoryMb()
    {
        PROCESS_MEMORY_COUNTERS_EX2 c = default;
        c.Size = (uint)sizeof(PROCESS_MEMORY_COUNTERS_EX2);
        if (GetProcessMemoryInfo(GetCurrentProcess(), &c, c.Size)) return c.PrivateWorkingSet / 1048576.0;
        // Before Windows 10 22H2 only the shorter structure exists; private bytes is the closest figure.
        c.Size = (uint)(sizeof(PROCESS_MEMORY_COUNTERS_EX2) - sizeof(nuint) - sizeof(ulong));
        return GetProcessMemoryInfo(GetCurrentProcess(), &c, c.Size) ? c.PrivateUsage / 1048576.0 : 0;
    }

    /// <summary>Marks the process as efficiency-class so Windows may run it on low-power cores.</summary>
    public static void PreferEfficiency()
    {
        uint* state = stackalloc uint[3] { 1, 1, 1 }; // version, control mask, EXECUTION_SPEED
        SetProcessInformation(GetCurrentProcess(), 4, state, 12);
    }

    public static string ClassName(nint h)
    {
        char* buffer = stackalloc char[128];
        return new string(buffer, 0, GetClassNameW(h, buffer, 128));
    }

    public static void RegisterClass(string name, delegate* unmanaged<nint, uint, nint, nint, nint> proc)
    {
        fixed (char* n = name)
        {
            WNDCLASSEX c = default;
            c.Size = (uint)sizeof(WNDCLASSEX);
            c.WndProc = proc;
            c.Instance = GetModuleHandleW(0);
            c.ClassName = n;
            RegisterClassExW(&c);
        }
    }

    /// <summary>Sends UTF-16 text to another CozyDesk window. Returns false if nobody answered in time.</summary>
    public static bool SendText(nint target, int kind, string text, nint sender)
    {
        fixed (char* p = text)
        {
            COPYDATASTRUCT data = new() { Data = kind, Size = text.Length * 2, Ptr = (nint)p };
            nint result;
            return SendMessageTimeoutW(target, WM_COPYDATA, sender, (nint)(&data), 2 /* ABORTIFHUNG */, 500, &result) != 0;
        }
    }

    public static (int Kind, string Text) ReadText(nint lParam)
    {
        var data = (COPYDATASTRUCT*)lParam;
        return ((int)data->Data, new string((char*)data->Ptr, 0, Math.Max(0, data->Size) / 2));
    }
}

/// <summary>Messages exchanged between the engine, the control window and command-line launches.</summary>
static class Ipc
{
    /// <summary>Copies with their own COZYDESK_HOME are separate instances, so a portable or test copy can run alongside.</summary>
    public static readonly string Instance = Environment.GetEnvironmentVariable("COZYDESK_HOME") is { Length: > 0 } home
        ? "." + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(home.ToUpperInvariant())), 0, 6) : "";
    public static readonly string EngineClass = "CozyDesk.Engine" + Instance;
    public const uint Command = Native.WM_APP + 1;
    public const nint OpenSettings = 1, Toggle = 2, Quit = 3, Sweep = 4, Visit = 5, Reload = 6,
        /// <summary>With the minutes as the second value, or 0 to stop.</summary>
        Focus = 7,
        /// <summary>Sends a gust to a friend, or a companion to see them.</summary>
        Gust = 8, SendVisit = 9,
        /// <summary>Switches play mode on or off.</summary>
        Play = 10,
        /// <summary>Looking over at a friend's desk, a snowball fight, and calling a companion home.</summary>
        LookOver = 11, Fight = 12, Recall = 13;
    // WM_COPYDATA kinds.
    public const int Hello = 1, ApplyConfig = 2, Status = 3;
}
