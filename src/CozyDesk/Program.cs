using CozyDesk.Engine;

namespace CozyDesk;

static class Program
{
    /// <summary>
    /// One executable, two roles. The engine (tray, overlay, sound) is plain Win32 and never loads WPF;
    /// the control window runs as a separate process, so closing it returns all of its memory.
    /// </summary>
    [STAThread]
    static int Main(string[] args)
    {
        bool Has(string flag) => args.Contains(flag, StringComparer.OrdinalIgnoreCase);

        if (Has("--settings")) return Settings.SettingsApp.Launch();

        // The installer runs --uninstall so no startup entry is left pointing at a missing file.
        if (Has("--uninstall")) EngineApp.RemoveAutostart();
        bool quit = Has("--quit") || Has("--uninstall");

        int focus = Array.FindIndex(args, a => a.Equals("--focus", StringComparison.OrdinalIgnoreCase));
        int minutes = focus >= 0 && args.Length > focus + 1 && int.TryParse(args[focus + 1], out int m) ? Math.Clamp(m, 0, 240) : 25;

        using var single = new Mutex(true, @"Local\CozyDesk.Engine" + Ipc.Instance, out bool first);
        if (!first)
        {
            nint engine = Native.FindWindowW(Ipc.EngineClass, null);
            uint engineId = Native.ProcessOf(engine);
            Native.AllowSetForegroundWindow(uint.MaxValue);
            if (engine != 0 && focus >= 0 && !quit) Native.PostMessageW(engine, Ipc.Command, Ipc.Focus, minutes);
            else if (engine != 0) Native.PostMessageW(engine, Ipc.Command, quit ? Ipc.Quit : Has("--toggle") ? Ipc.Toggle : Has("--sweep") ? Ipc.Sweep : Has("--visit") ? Ipc.Visit : Has("--gust") ? Ipc.Gust : Has("--send") ? Ipc.SendVisit : Has("--play") ? Ipc.Play : Ipc.OpenSettings, 0);
            single.Dispose(); // so a new copy can start the moment the old one is gone
            if (quit) Native.WaitForProcess(engineId, 8000); // an upgrade is about to replace the file
            return 0;
        }
        if (quit) return 0;

        int bench = Array.FindIndex(args, a => a.Equals("--bench", StringComparison.OrdinalIgnoreCase));
        using var app = new EngineApp();
        if (bench >= 0 && args.Length > bench + 2 && int.TryParse(args[bench + 1], out int seconds)) app.StartBenchmark(seconds, args[bench + 2]);
        else if (!Has("--background")) app.OpenSettings();
        app.Run();
        return 0;
    }
}
