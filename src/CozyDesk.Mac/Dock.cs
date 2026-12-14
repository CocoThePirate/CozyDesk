using static CozyDesk.Mac.Mac;

namespace CozyDesk.Mac;

/// <summary>
/// Where the Dock is. macOS says how tall it is, but its width is only available to apps with the Accessibility permission,
/// so the width is worked out from what is in it.
/// </summary>
static class Dock
{
    public readonly record struct Place(bool AtBottom, float Left, float Right, float Height, double Tile, int Icons);

    /// <param name="frame">The whole screen.</param>
    /// <param name="free">The part of it windows may use.</param>
    /// <param name="nudge">Points to add at each end, from the menu.</param>
    public static Place Find(Rect frame, Rect free, float nudge)
    {
        nint app = Text("com.apple.dock");
        CFPreferencesAppSynchronize(app); // or changes made since we started go unnoticed
        double tile = Number(app, "tilesize", 48);
        var pinned = new HashSet<string>();
        int icons = 2 + Count(app, "persistent-others"), lines = 1; // Finder and the Trash
        icons += Ids(app, "persistent-apps", pinned);

        // Running apps that are not pinned, and recent ones, each get an icon too.
        var extra = new HashSet<string>();
        if (Number(app, "show-recents", 1) != 0) Ids(app, "recent-apps", extra);
        nint running = Send(Send(Class("NSWorkspace"), Sel("sharedWorkspace")), Sel("runningApplications"));
        for (nint i = 0, n = Send(running, Sel("count")); i < n; i++)
        {
            nint one = Send(running, Sel("objectAtIndex:"), i);
            if (Send(one, Sel("activationPolicy")) == 0) extra.Add(Read(Send(one, Sel("bundleIdentifier"))));
        }
        extra.ExceptWith(pinned);
        extra.Remove("com.apple.finder");
        extra.Remove("");
        icons += extra.Count;
        if (extra.Count > 0) lines++;

        float height = (float)(free.Y - frame.Y);
        if (height < 12) return new(false, 0, (float)frame.W, 0, tile, icons); // hidden, or at the side
        float width = (float)Width(tile, icons, lines, frame.W) + nudge * 2, left = ((float)frame.W - width) / 2;
        return new(true, Math.Max(0, left), Math.Min((float)frame.W, left + width), height, tile, icons);
    }

    public static double Width(double tile, int icons, int lines, double screen) =>
        Math.Min(screen - 8, icons * tile * 1.12 + lines * tile * 0.3 + tile * 0.25);

    static double Number(nint app, string key, double otherwise)
    {
        nint v = CFPreferencesCopyAppValue(Text(key), app);
        if (v == 0) return otherwise;
        double d = Send(v, Sel("isKindOfClass:"), Class("NSNumber")) != 0 ? SendDouble(v, Sel("doubleValue")) : otherwise;
        CFRelease(v);
        return d;
    }

    static int Count(nint app, string key)
    {
        nint v = CFPreferencesCopyAppValue(Text(key), app);
        if (v == 0) return 0;
        int n = (int)Send(v, Sel("count"));
        CFRelease(v);
        return n;
    }

    static int Ids(nint app, string key, HashSet<string> into)
    {
        nint v = CFPreferencesCopyAppValue(Text(key), app);
        if (v == 0) return 0;
        int n = (int)Send(v, Sel("count"));
        for (nint i = 0; i < n; i++)
            into.Add(Read(Send(Send(v, Sel("objectAtIndex:"), i), Sel("valueForKeyPath:"), Text("tile-data.bundle-identifier"))));
        CFRelease(v);
        return n;
    }
}
