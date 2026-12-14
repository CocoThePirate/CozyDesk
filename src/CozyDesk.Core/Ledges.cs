namespace CozyDesk.Core;

/// <summary>A flat top that snow can settle on, such as a window's title bar or the bar at the bottom of a chat app.</summary>
/// <param name="Owner">Identifies the window and which edge of it, so snow stays put while the window does.</param>
public readonly record struct Ledge(long Owner, float Left, float Right, float Y);

/// <summary>The top edge of a box or bar drawn inside a window, in pixels from the picture's top-left.</summary>
public readonly record struct Bar(int Left, int Right, int Y);

/// <summary>
/// Finds boxes and bars inside an app, such as a message box or player controls. Apps draw these themselves, so Windows
/// cannot say where they are; this looks for them in a picture of the window. Works on brightness only, and decides
/// by majority vote along each edge, because there is nearly always some text scrolling past behind it.
/// </summary>
public static class LedgeFinder
{
    public const int MaxBars = 6;
    const int MinBoxHeight = 34, MinBarHeight = 28, MaxFullWidthHeight = 160, MinWidth = 180, MaxRuns = 256;
    const int Step = 4, Edge = 4, Same = 2, Votes = 48;

    readonly record struct Run(int Y, int Left, int Right);

    /// <summary>Looks through <paramref name="px"/> (BGRA, top row first), whose last row is the window's last row.</summary>
    /// <returns>How many were found, top to bottom. When there are too many, the lowest are kept.</returns>
    public static int FindAll(ReadOnlySpan<uint> px, int width, int height, float scale, Span<Bar> found)
    {
        int near = Near(scale), minWidth = (int)(MinWidth * scale), last = height - (int)(MinBarHeight * scale);
        if (width < minWidth || last <= near + 1) return 0;

        Span<Run> runs = stackalloc Run[MaxRuns];
        int total = 0;
        for (int row = near + 1; row < height - near - 1 && total < MaxRuns; row++) CollectRuns(px, width, row, minWidth, scale, runs, ref total);
        runs = runs[..total];

        Span<Bar> all = stackalloc Bar[MaxRuns];
        Span<int> bottoms = stackalloc int[MaxRuns];
        int count = 0;
        foreach (var r in runs)
        {
            if (r.Y > last) break;
            Bar bar;
            int bottom;
            if (IsFullWidthBar(px, width, height, r, scale)) (bar, bottom) = (new(r.Left, r.Right, r.Y), height);
            else if (IsFilledBox(px, width, height, r, scale, out bar, out bottom)) { }
            else if (IsOutlinedBox(runs, r, scale, out bottom)) bar = new(r.Left, r.Right, r.Y);
            else continue;

            // Chips and buttons inside a small box belong to it. A tall panel is more like a page, so look inside those.
            bool inside = false;
            for (int i = 0; i < count && !inside; i++)
                inside = bar.Y <= bottoms[i] + near && bar.Right > all[i].Left && bar.Left < all[i].Right && bottoms[i] - all[i].Y < 220 * scale;
            if (inside) continue;
            (all[count], bottoms[count++]) = (bar, bottom);
        }

        // Four or more of the same width is a list or a table, not furniture.
        int kept = 0;
        Span<Bar> keep = stackalloc Bar[count];
        for (int i = 0; i < count; i++)
        {
            int alike = 0;
            for (int j = 0; j < count; j++)
                if (Math.Abs(all[i].Left - all[j].Left) <= 8 * scale && Math.Abs(all[i].Right - all[j].Right) <= 8 * scale) alike++;
            if (alike < 4) keep[kept++] = all[i];
        }
        int take = Math.Min(kept, Math.Min(MaxBars, found.Length));
        keep.Slice(kept - take, take).CopyTo(found);
        return take;
    }

    /// <summary>
    /// Whether a bar found earlier is still in the same place. Much more forgiving than finding it afresh: half of the
    /// edge showing is plenty, so a menu, a tooltip or busy text in front does not knock the snow off.
    /// </summary>
    public static bool StillThere(ReadOnlySpan<uint> px, int width, int height, float scale, in Bar bar)
    {
        int near = Near(scale), hits = 0;
        if (bar.Y - near < 0 || bar.Y + near >= height || bar.Right > width) return false;
        for (int i = 0; i < Votes; i++)
        {
            int x = Sample(bar.Left, bar.Right, i);
            for (int y = bar.Y - 2; y <= bar.Y + 2; y++)
                if (Math.Abs(At(px, width, x, y) - At(px, width, x, Math.Max(0, y - 2))) >= Edge) { hits++; break; }
        }
        return hits >= Votes / 2;
    }

    static int Near(float scale) => Math.Max(3, (int)(5 * scale));
    static int Sample(int left, int right, int i) => left + (int)((long)(right - left) * (2 * i + 1) / (2 * Votes));
    static int Light(uint c) => (int)((c >> 16 & 255) * 2 + (c >> 8 & 255) * 5 + (c & 255)) >> 3;
    static int At(ReadOnlySpan<uint> px, int width, int x, int y) => Light(px[y * width + Math.Clamp(x, 0, width - 1)]);

    /// <summary>The brightness most of this stretch has, and the share of it that agrees.</summary>
    static (int Light, float Share) Usual(ReadOnlySpan<uint> px, int width, int left, int right, int y)
    {
        Span<int> seen = stackalloc int[Votes];
        for (int i = 0; i < Votes; i++) seen[i] = At(px, width, Sample(left, right, i), y);
        int best = 0, most = 0;
        for (int i = 0; i < Votes; i++)
        {
            int votes = 0;
            foreach (int other in seen) if (Math.Abs(other - seen[i]) <= Same) votes++;
            if (votes > most) (best, most) = (seen[i], votes);
        }
        return (best, most / (float)Votes);
    }

    static float ShareOf(ReadOnlySpan<uint> px, int width, int left, int right, int y, int light)
    {
        int votes = 0;
        for (int i = 0; i < Votes; i++) if (Math.Abs(At(px, width, Sample(left, right, i), y) - light) <= Same) votes++;
        return votes / (float)Votes;
    }

    /// <summary>Stretches along one row where the picture changes from the row above, with something plain above it.</summary>
    static void CollectRuns(ReadOnlySpan<uint> px, int width, int y, int minWidth, float scale, Span<Run> runs, ref int count)
    {
        int bridge = (int)(14 * scale) / Step; // small gaps: the space between two panels, or a word passing behind
        int start = -1, end = 0, missed = 0, hits = 0, margin = 2 * Step;

        // Most rows have nothing on them. A few samples settle that, which makes the whole search several times faster.
        const int Coarse = 8 * Step;
        int hints = 0;
        for (int x = margin; x < width - margin; x += Coarse) if (Math.Abs(At(px, width, x, y) - At(px, width, x, y - 2)) >= Edge) hints++;
        if (hints * Coarse < minWidth / 2) return;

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
                if (start < 0) (start, hits) = (x, 0);
                (end, missed) = (x, 0);
                hits++;
            }
            else if (start >= 0 && (++missed > bridge || x >= width - Step))
            {
                // The tops of a line of text change here and there; an edge changes nearly everywhere.
                bool solid = hits * Step >= (end - start) * 0.7f;
                if (solid && end - start >= minWidth && count < runs.Length && !Repeats(runs[..count], y, start, end)) runs[count++] = new(y, start, end);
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

    static bool IsFullWidthBar(ReadOnlySpan<uint> px, int width, int height, in Run r, float scale)
    {
        if (r.Right - r.Left < width * 0.9f || height - r.Y > MaxFullWidthHeight * scale) return false;
        var below = Usual(px, width, r.Left, r.Right, r.Y + Near(scale));
        var above = Usual(px, width, r.Left, r.Right, r.Y - Near(scale));
        return Math.Abs(below.Light - above.Light) > Same && below.Share > 0.7f && above.Share > 0.5f;
    }

    /// <summary>A box of another colour: beside it, the background from above carries on.</summary>
    static bool IsFilledBox(ReadOnlySpan<uint> px, int width, int height, in Run r, float scale, out Bar bar, out int bottom)
    {
        (bar, bottom) = (default, 0);
        int near = Near(scale);
        var fill = Usual(px, width, r.Left, r.Right, r.Y + near);
        // A line of text may sit right on top of the box, so try a little higher as well.
        var back = Usual(px, width, r.Left, r.Right, r.Y - near);
        foreach (int up in (ReadOnlySpan<int>)[2, 4])
            if (back.Share < 0.8f && r.Y - near * up >= 0 && Usual(px, width, r.Left, r.Right, r.Y - near * up) is var higher && higher.Share > back.Share) back = higher;
        if (Math.Abs(fill.Light - back.Light) <= Same || fill.Share < 0.7f || back.Share < 0.45f) return false;

        int tall = (int)(MinBoxHeight * scale), row = Math.Min(height - 1, r.Y + (int)(13 * scale)); // clear of rounded corners
        if (r.Y + tall >= height || ShareOf(px, width, r.Left, r.Right, r.Y + tall - 2, fill.Light) < 0.4f) return false;

        // Measure the sides from the fill rather than from the edge, which text behind it can shorten.
        int left = Reach(px, width, r.Left + near, row, -1, fill.Light, scale), right = Reach(px, width, r.Right - near, row, 1, fill.Light, scale);
        if (right - left < MinWidth * scale) return false;
        // One side may touch the side of the window or another panel; both would make it a stripe across a page.
        bool? before = Beside(px, width, left, -1, row, back.Light, scale), after = Beside(px, width, right, 1, row, back.Light, scale);
        if (before != true && after != true) return false;

        bottom = r.Y + tall;
        while (bottom < height && ShareOf(px, width, left, right, bottom, fill.Light) > 0.3f) bottom += 4;
        int corner = (int)(6 * scale);
        bar = new(left + corner, right - corner, r.Y);
        return true;
    }

    static int Reach(ReadOnlySpan<uint> px, int width, int x, int y, int direction, int fill, float scale)
    {
        int edge = x, gap = 0, allowed = (int)(10 * scale);
        for (; x >= 0 && x < width && gap <= allowed; x += direction)
            if (Math.Abs(At(px, width, x, y) - fill) <= Same) (edge, gap) = (x, 0);
            else gap++;
        return edge;
    }

    /// <summary>Whether the background shows next to the box. Null when the window ends there.</summary>
    static bool? Beside(ReadOnlySpan<uint> px, int width, int edge, int direction, int row, int back, float scale)
    {
        foreach (int away in (ReadOnlySpan<int>)[4, 8, 14, 24])
        {
            int x = edge + direction * (int)(away * scale);
            if (x < 0 || x >= width) return null;
            if (Math.Abs(At(px, width, x, row) - back) <= Same) return true;
        }
        return false;
    }

    /// <summary>Exactly two matching lines, top and bottom. More than that is a table.</summary>
    static bool IsOutlinedBox(ReadOnlySpan<Run> runs, in Run r, float scale, out int bottom)
    {
        float slack = 12 * scale;
        int partners = 0;
        bottom = 0;
        foreach (var other in runs)
            if (other != r && Math.Abs(other.Left - r.Left) <= slack && Math.Abs(other.Right - r.Right) <= slack) { partners++; bottom = other.Y; }
        return partners == 1 && bottom - r.Y >= MinBarHeight * scale && bottom - r.Y < 260 * scale;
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
