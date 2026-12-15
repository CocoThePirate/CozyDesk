using System.Globalization;
using System.Runtime.InteropServices;
using CozyDesk.Core;
using static CozyDesk.Mac.Mac;

namespace CozyDesk.Mac;

/// <summary>
/// CozyDesk for the Mac. It lives in the menu bar, with no icon in the Dock; opening it again shows its settings.
/// "--report 20" writes a report after 20 seconds and quits, and "--script" plays a few steps first: the build uses both to check itself.
/// </summary>
static unsafe class Program
{
    static void Main(string[] args)
    {
        LoadFrameworks();
        nint pool = objc_autoreleasePoolPush();
        nint app = Send(Class("NSApplication"), Sel("sharedApplication"));
        Send(app, Sel("setActivationPolicy:"), 1); // no icon in the Dock
        // A mistake in a call to macOS stops the app with its reason, rather than leaving a frozen overlay on the screen.
        Send(Send(Class("NSUserDefaults"), Sel("standardUserDefaults")), Sel("registerDefaults:"),
            Send(Class("NSDictionary"), Sel("dictionaryWithObject:forKey:"), Send(Class("NSNumber"), Sel("numberWithBool:"), 1), Text("NSApplicationCrashOnExceptions")));
        nint watcher = New(MakeClass("CozyAppDelegate", "NSObject",
            ("applicationShouldHandleReopen:hasVisibleWindows:", (nint)(delegate* unmanaged<nint, nint, nint, byte, byte>)&OnReopen, "B@:@B"),
            ("applicationWillTerminate:", (nint)(delegate* unmanaged<nint, nint, nint, void>)&OnQuit, "v@:@")));
        Send(app, Sel("setDelegate:"), watcher);

        // Otherwise macOS takes this for an app nobody is looking at and slows its timer down. The Mac may still sleep.
        Keep(Send(Send(Class("NSProcessInfo"), Sel("processInfo")), Sel("beginActivityWithOptions:reason:"), 0x00EFFFFF, Text("Animating the desktop")));

        bool firstTime = !File.Exists(ConfigStore.Default().FilePath);
        var engine = new App();
        for (int i = 0; i < args.Length - 1; i++)
        {
            if (args[i] == "--report") engine.ReportAfter = double.Parse(args[i + 1], CultureInfo.InvariantCulture);
            if (args[i] == "--script") engine.Script = args[i + 1];
        }
        engine.Start();
        if (firstTime && !args.Contains("--background")) Settings.Open();
        objc_autoreleasePoolPop(pool);
        Send(app, Sel("run"));
    }

    /// <summary>Opened again while running, perhaps because the menu bar icon is hidden behind a notch.</summary>
    [UnmanagedCallersOnly]
    static byte OnReopen(nint self, nint what, nint app, byte visible)
    {
        Settings.Open();
        return 0;
    }

    [UnmanagedCallersOnly]
    static void OnQuit(nint self, nint what, nint note) => App.Instance.SaveNow();
}
