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

/// <summary>
/// How strongly everything shows. Switching on, the weather gathers over the user's ramp time. Switching off, nothing is
/// removed: it all grows faint together while the wind dies down, which reads as calm rather than as vanishing.
/// </summary>
public sealed class Ramp
{
    public const double CalmSeconds = 1.2;
    const double AppearSeconds = 0.5;
    double _amount, _presence;

    static float Smooth(double t) => (float)(t * t * (3 - 2 * t));

    /// <summary>How much weather there is, 0 to 1. Holds steady while fading out.</summary>
    public float Value => Smooth(_amount);
    /// <summary>How visible it is, and how hard the wind blows, 0 to 1.</summary>
    public float Presence => Smooth(_presence);
    public bool IsOff => _presence <= 0;

    public void Update(double dt, bool on, double rampSeconds)
    {
        if (on && _presence <= 0) _amount = 0;
        _presence = Math.Clamp(_presence + (on ? dt / AppearSeconds : -dt / CalmSeconds), 0, 1);
        if (on) _amount = Math.Clamp(_amount + (rampSeconds <= 0 ? 1 : dt / rampSeconds), 0, 1);
    }
}
