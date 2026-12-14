using CozyDesk.Core;

namespace CozyDesk.Tests;

public sealed class AutoPauseTests
{
    static readonly SystemState Normal = new(false, false, false, false, 80);
    static readonly RectI Monitor = new(0, 0, 1920, 1080);

    [Fact]
    public void Runs_normally() => Assert.Equal(PauseReason.None, AutoPause.Evaluate(new(), Normal));

    [Fact]
    public void Lock_and_display_off_always_pause()
    {
        var c = new CozyConfig { PauseOnBatterySaver = false, BatteryThreshold = 0 };
        Assert.Equal(PauseReason.Locked, AutoPause.Evaluate(c, Normal with { Locked = true }));
        Assert.Equal(PauseReason.DisplayOff, AutoPause.Evaluate(c, Normal with { DisplayOff = true }));
    }

    [Theory]
    [InlineData(true, PauseReason.BatterySaver)]
    [InlineData(false, PauseReason.None)]
    public void Battery_saver_rule_is_optional(bool rule, PauseReason expected) =>
        Assert.Equal(expected, AutoPause.Evaluate(new() { PauseOnBatterySaver = rule }, Normal with { BatterySaver = true }));

    [Theory]
    [InlineData(true, 19, 20, PauseReason.LowBattery)]
    [InlineData(true, 20, 20, PauseReason.None)]
    [InlineData(false, 5, 20, PauseReason.None)]   // plugged in
    [InlineData(true, 5, 0, PauseReason.None)]     // rule off
    [InlineData(true, 45, 50, PauseReason.LowBattery)]
    [InlineData(true, null, 20, PauseReason.None)] // no battery
    public void Low_battery(bool onBattery, int? percent, int threshold, PauseReason expected) =>
        Assert.Equal(expected, AutoPause.Evaluate(new() { BatteryThreshold = threshold }, Normal with { OnBattery = onBattery, BatteryPercent = percent }));

    [Fact]
    public void Fullscreen_detection()
    {
        Assert.True(AutoPause.IsFullscreen(Monitor, Monitor, "UnityWndClass", false));
        Assert.True(AutoPause.IsFullscreen(new(-1, -1, 1921, 1081), Monitor, "Chrome_WidgetWin_1", false));
        Assert.False(AutoPause.IsFullscreen(new(-8, -8, 1928, 1040), Monitor, "Notepad", true)); // ordinary maximized
        Assert.False(AutoPause.IsFullscreen(new(-8, -8, 1928, 1088), Monitor, "Notepad", true)); // maximized, taskbar auto-hidden
        Assert.False(AutoPause.IsFullscreen(Monitor, Monitor, "Progman", false));
        Assert.False(AutoPause.IsFullscreen(Monitor, Monitor, "WorkerW", false));
        Assert.False(AutoPause.IsFullscreen(Monitor, Monitor, "CozyDesk.Overlay", false));
        Assert.False(AutoPause.IsFullscreen(Monitor, new(1920, 0, 3840, 1080), "UnityWndClass", false)); // other monitor
    }

    [Fact]
    public void Ramp_rises_over_the_set_time_and_falls_quickly()
    {
        var r = new Ramp();
        Assert.True(r.IsOff);
        for (int i = 0; i < 50; i++) r.Update(0.1, true, 10);
        Assert.InRange(r.Value, 0.45f, 0.55f);
        for (int i = 0; i < 51; i++) r.Update(0.1, true, 10);
        Assert.Equal(1, r.Value, 3);
        for (int i = 0; i < 9; i++) r.Update(0.1, false, 10);
        Assert.True(r.IsOff);
        r.Update(0.01, true, 0);
        Assert.Equal(1, r.Value);
    }
}
