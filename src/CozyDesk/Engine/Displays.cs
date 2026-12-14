using System.Runtime.InteropServices;
using CozyDesk.Core;
using static CozyDesk.Engine.Native;

namespace CozyDesk.Engine;

/// <param name="Id">Identifies the physical monitor and port, so it survives reboots and replugging. Empty if unknown.</param>
readonly record struct Display(nint Handle, RectI Bounds, bool Primary, string Id);

/// <summary>Lists connected monitors. Used by both the engine and the control window.</summary>
static unsafe class Displays
{
    static readonly List<Display> s_found = [];

    public static List<Display> List()
    {
        s_found.Clear();
        EnumDisplayMonitors(0, 0, &OnMonitor, 0);
        return [.. s_found];
    }

    /// <summary>Index of the screen CozyDesk calls home, given the saved choice.</summary>
    public static int HomeIndex(List<Display> displays, string saved) =>
        MonitorChoice.Pick([.. displays.Select(d => (d.Id, d.Primary))], saved);

    [UnmanagedCallersOnly]
    static int OnMonitor(nint monitor, nint dc, RectI* rect, nint data)
    {
        MONITORINFOEX info = new() { Size = (uint)sizeof(MONITORINFOEX) };
        if (!GetMonitorInfoW(monitor, &info)) return 1;
        DISPLAY_DEVICE device = new() { Size = (uint)sizeof(DISPLAY_DEVICE) };
        string id = EnumDisplayDevicesW(info.Device, 0, &device, 1 /* GET_DEVICE_INTERFACE_NAME */) ? new string(device.Id) : "";
        s_found.Add(new(monitor, info.Monitor, (info.Flags & 1) != 0, id));
        return 1;
    }
}
