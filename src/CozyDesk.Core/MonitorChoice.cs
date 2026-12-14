namespace CozyDesk.Core;

public static class MonitorChoice
{
    /// <summary>
    /// Finds the saved monitor. With no choice saved, or while the chosen one is unplugged, it is the Windows main display.
    /// Returns -1 only when there are no monitors at all.
    /// </summary>
    public static int Pick(IReadOnlyList<(string Id, bool Primary)> monitors, string saved)
    {
        int fallback = monitors.Count > 0 ? 0 : -1;
        for (int i = 0; i < monitors.Count; i++)
        {
            if (saved.Length > 0 && string.Equals(monitors[i].Id, saved, StringComparison.OrdinalIgnoreCase)) return i;
            if (monitors[i].Primary) fallback = i;
        }
        return fallback;
    }
}
