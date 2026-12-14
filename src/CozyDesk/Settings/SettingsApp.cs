using System.Diagnostics;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using CozyDesk.Engine;

namespace CozyDesk.Settings;

static class SettingsApp
{
    public static int Launch()
    {
        using var single = new Mutex(true, @"Local\CozyDesk.Settings" + Ipc.Instance, out bool first);
        if (!first) return 0; // the engine brings an open window forward by itself

        if (Native.FindWindowW(Ipc.EngineClass, null) == 0)
            Process.Start(Environment.ProcessPath!, "--background").Dispose();

        // A small static window gains nothing from a GPU device, and skipping it saves a lot of memory.
        RenderOptions.ProcessRenderMode = RenderMode.SoftwareOnly;
        return new Application { ShutdownMode = ShutdownMode.OnMainWindowClose }.Run(new ControlWindow());
    }
}
