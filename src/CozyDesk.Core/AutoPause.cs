namespace CozyDesk.Core;

public enum PauseReason { None, Locked, DisplayOff, BatterySaver, LowBattery }

public readonly record struct RectI(int Left, int Top, int Right, int Bottom)
{
    public int Width => Right - Left;
    public int Height => Bottom - Top;
    public bool Covers(RectI o) => Left <= o.Left && Top <= o.Top && Right >= o.Right && Bottom >= o.Bottom;
}

/// <param name="BatteryPercent">Null on machines with no battery or an unknown charge.</param>
public readonly record struct SystemState(bool Locked, bool DisplayOff, bool BatterySaver, bool OnBattery, int? BatteryPercent);

public static class AutoPause
{
    /// <summary>Rules that stop everything. Fullscreen is separate, because it applies per monitor.</summary>
    public static PauseReason Evaluate(CozyConfig config, SystemState s)
    {
        if (s.Locked) return PauseReason.Locked;
        if (s.DisplayOff) return PauseReason.DisplayOff;
        if (config.PauseOnBatterySaver && s.BatterySaver) return PauseReason.BatterySaver;
        if (config.BatteryThreshold > 0 && s.OnBattery && s.BatteryPercent < config.BatteryThreshold) return PauseReason.LowBattery;
        return PauseReason.None;
    }

    /// <summary>
    /// A window is fullscreen when it covers the whole monitor, taskbar included. Shell windows also do,
    /// and so does a maximized window when the taskbar auto-hides, so both are excluded.
    /// </summary>
    public static bool IsFullscreen(RectI window, RectI monitor, string windowClass, bool maximizedWithCaption) =>
        window.Covers(monitor) && !maximizedWithCaption && !IsShellClass(windowClass);

    static bool IsShellClass(string c) => c is "Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd"
        or "XamlExplorerHostIslandWindow" or "MultitaskingViewFrame" or "ForegroundStaging"
        || c.StartsWith("CozyDesk", StringComparison.Ordinal);
}

/// <summary>Eases the effect in over the user's ramp time and out again quickly.</summary>
public sealed class Ramp
{
    const double FadeOutSeconds = 0.8;
    double _linear;

    public float Value => (float)(_linear * _linear * (3 - 2 * _linear));
    public bool IsOff => _linear <= 0;

    public void Update(double dt, bool on, double rampSeconds)
    {
        double step = on ? (rampSeconds <= 0 ? 1 : dt / rampSeconds) : -dt / FadeOutSeconds;
        _linear = Math.Clamp(_linear + step, 0, 1);
    }
}
