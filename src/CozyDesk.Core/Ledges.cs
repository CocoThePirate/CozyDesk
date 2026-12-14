namespace CozyDesk.Core;

/// <summary>A flat top that snow can settle on, such as a window's title bar or the bar at the bottom of a chat app.</summary>
/// <param name="Owner">Identifies the window and which edge of it, so snow stays put while the window does.</param>
public readonly record struct Ledge(long Owner, float Left, float Right, float Y);

/// <summary>
/// Finds the bar docked at the bottom of an app: a message box or player controls. Apps draw these themselves, so Windows
/// cannot say where they are; this looks for them in a picture of the window's lowest part. Works on brightness only.
/// </summary>
public static class LedgeFinder
{
    /// <summary>How much of the window's bottom to look at, in unscaled pixels.</summary>
    public const int BandHeight = 230;
    const int MinBarHeight = 28, MaxFullWidthHeight = 160, MinBarWidth = 200, MaxRuns = 256;
    const int Step = 4, Edge = 4, Same = 2;

    readonly record struct Run(int Y, int Left, int Right);

    /// <summary>Looks through <paramref name="px"/> (BGRA, top row first), whose last row is the window's last row.</summary>
    public static bool TryFind(ReadOnlySpan<uint> px, int width, int height, float scale, out int left, out int right, out int y)
    {
        (left, right, y) = (0, 0, 0);
        int near = Math.Max(3, (int)(5 * scale)), minWidth = (int)Math.Max(MinBarWidth * scale, width * 0.25f);
        int first = near + 1, last = height - (int)(MinBarHeight * scale);
        if (width < minWidth || last <= first) return false;

        Span<Run> runs = stackalloc Run[MaxRuns];
        int count = 0;
        for (int row = first; row < height - near - 1 && count < MaxRuns; row++) CollectRuns(px, width, row, minWidth, scale, runs, ref count);
        runs = runs[..count];

        // The lowest one wins: a docked bar always sits below whatever the app is scrolling.
        for (int i = count - 1; i >= 0; i--)
        {
            var r = runs[i];
            if (r.Y > last) continue;
            if (!(height - r.Y <= MaxFullWidthHeight * scale && IsFullWidthBar(px, width, r, near)) && !IsFilledBox(px, width, height, r, near, scale) && !IsOutlinedBox(runs, r, scale)) continue;
            (left, right, y) = (r.Left, r.Right, r.Y);
            return true;
        }
        return false;
    }

    static int Light(uint c) => (int)((c >> 16 & 255) * 2 + (c >> 8 & 255) * 5 + (c & 255)) >> 3;
    static int At(ReadOnlySpan<uint> px, int width, int x, int y) => Light(px[y * width + Math.Clamp(x, 0, width - 1)]);

    /// <summary>Stretches along one row where the picture changes from the row above, with something plain above it.</summary>
    static void CollectRuns(ReadOnlySpan<uint> px, int width, int y, int minWidth, float scale, Span<Run> runs, ref int count)
    {
        int bridge = (int)(12 * scale) / Step; // small gaps, such as the space between two panels
        int start = -1, end = 0, missed = 0, margin = 2 * Step, pieces = count;
        for (int x = margin; x <= width; x += Step)
        {
            bool edge = false;
            if (x < width - margin)
            {
                int above = At(px, width, x, y - 2);
                edge = Math.Abs(At(px, width, x, y) - above) >= Edge && Math.Abs(At(px, width, x - Step, y - 2) - above) <= Same;
            }
            if (edge)
            {
                if (start < 0) start = x;
                (end, missed) = (x, 0);
            }
            else if (start >= 0 && (++missed > bridge || x >= width - Step))
            {
                if (end - start >= minWidth && count < MaxRuns && !Repeats(runs[..count], y, start, end)) runs[count++] = new(y, start, end);
                start = -1;
            }
        }

        // A blurred edge shows up on two or three rows running; keep the first.
        static bool Repeats(ReadOnlySpan<Run> runs, int y, int left, int right)
        {
            for (int i = runs.Length - 1; i >= 0 && y - runs[i].Y <= 3; i--)
                if (left < runs[i].Right && right > runs[i].Left) return true;
            return false;
        }
    }

    /// <summary>Whether the colour changes for good at this edge, rather than just for the thickness of a line.</summary>
    static bool ChangesFill(ReadOnlySpan<uint> px, int width, in Run r, int near)
    {
        int changed = 0;
        const int samples = 24;
        for (int i = 0; i < samples; i++)
        {
            int x = r.Left + (r.Right - r.Left) * (2 * i + 1) / (2 * samples);
            if (Math.Abs(At(px, width, x, r.Y + near) - At(px, width, x, r.Y - near)) > Same) changed++;
        }
        return changed > samples * 0.8f;
    }

    static bool IsFullWidthBar(ReadOnlySpan<uint> px, int width, in Run r, int near) =>
        r.Right - r.Left >= width * 0.9f && ChangesFill(px, width, r, near);

    /// <summary>A box of another colour: beside it, the background from above carries on.</summary>
    static bool IsFilledBox(ReadOnlySpan<uint> px, int width, int height, in Run r, int near, float scale)
    {
        if (!ChangesFill(px, width, r, near)) return false;
        int beside = (int)(26 * scale), below = Math.Min(height - 1, r.Y + (int)(14 * scale)); // clear of rounded corners
        if (r.Left - beside < 0 || r.Right + beside >= width) return false;
        return Math.Abs(At(px, width, r.Left - beside, below) - At(px, width, r.Left + near, r.Y - near)) <= Same
            && Math.Abs(At(px, width, r.Right + beside, below) - At(px, width, r.Right - near, r.Y - near)) <= Same;
    }

    /// <summary>Exactly two matching lines, top and bottom. More than that is a table.</summary>
    static bool IsOutlinedBox(ReadOnlySpan<Run> runs, in Run r, float scale)
    {
        float slack = 8 * scale;
        int partners = 0, bottom = 0;
        foreach (var other in runs)
            if (other != r && Math.Abs(other.Left - r.Left) <= slack && Math.Abs(other.Right - r.Right) <= slack) { partners++; bottom = other.Y; }
        return partners == 1 && bottom - r.Y >= MinBarHeight * scale;
    }

    /// <summary>Cuts away the parts of a ledge hidden behind <paramref name="covers"/> and appends what is left.</summary>
    public static void AddVisible(List<Ledge> output, in Ledge ledge, ReadOnlySpan<RectI> covers, float minWidth)
    {
        float from = ledge.Left;
        while (from < ledge.Right)
        {
            float to = ledge.Right;
            bool moved = false;
            foreach (var c in covers)
            {
                if (c.Top > ledge.Y + 2 || c.Bottom < ledge.Y - 2 || c.Right <= from || c.Left >= to) continue;
                if (c.Left <= from) { from = c.Right; moved = true; break; }
                to = c.Left;
            }
            if (moved) continue;
            if (to - from >= minWidth) output.Add(ledge with { Left = from, Right = to });
            from = to + 1;
        }
    }
}
