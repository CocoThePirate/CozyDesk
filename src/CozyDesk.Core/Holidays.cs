namespace CozyDesk.Core;

public enum Holiday : byte { None, NewYear, Valentine, Halloween, Christmas }

/// <summary>
/// A few days of the year with something extra, by the computer's own calendar: a party hat on New Year's Day, hearts
/// on Valentine's Day, pumpkins at Halloween and a Santa hat from the 20th to the 26th of December.
/// </summary>
public static class Holidays
{
    public static Holiday On(DateTime local) => (local.Month, local.Day) switch
    {
        (1, 1) => Holiday.NewYear,
        (2, 14) => Holiday.Valentine,
        (10, 31) => Holiday.Halloween,
        (12, >= 20 and <= 26) => Holiday.Christmas,
        _ => Holiday.None,
    };

    public static bool HasHat(Holiday h) => h is Holiday.NewYear or Holiday.Christmas;

    // Drawn facing left like the companions, a little wider than tall, with the brim on the bottom row.
    static readonly string[] Santa = ["....RRW", "...RRR.", "..RRRR.", ".RRRRR.", "WWWWWWW"];
    static readonly string[] Party = ["..Y..", "..P..", ".PBP.", ".BPB.", "PBPBP"];

    static uint Colour(char c) => c switch
    {
        'R' => 0xFFD23A3F, 'W' => 0xFFFFF9F0, 'Y' => 0xFFF2C744, 'P' => 0xFFE8708C, 'B' => 0xFF6FA3D6, _ => 0,
    };

    /// <summary>
    /// Finds the head in a picture of a companion: the highest solid pixels towards the front, which works for every kind
    /// and pose, packs included. Give it the companion alone, since a flake or a Z beside an ear looks like more ear.
    /// </summary>
    /// <returns>The middle of the head and how high it reaches, or null if there is nothing to put a hat on.</returns>
    public static (int X, int Top)? Head(ReadOnlySpan<uint> px, int width, int height)
    {
        if (width < 8) return null;
        int unit = Math.Max(1, (int)MathF.Round(width / (float)CompanionArt.Width));
        int front = width * 7 / 10, top = height;
        // The top of each column's longest solid run, which is the body: Zs, steam, hearts and shadows are short, so they never count.
        Span<int> tops = stackalloc int[front];
        for (int x = 0; x < front; x++)
        {
            int best = 0, bestTop = height, run = 0;
            for (int y = height - 1; y >= -1; y--)
            {
                if (y >= 0 && px[y * width + x] >> 24 >= 200) { run++; continue; }
                if (run > best) (best, bestTop) = (run, y + 1);
                run = 0;
            }
            tops[x] = best >= 3 * unit ? bestTop : height;
            top = Math.Min(top, tops[x]);
        }
        if (top >= height) return null;
        // Ears and the top of the head: the columns that reach nearly as high, which for two ears means between them.
        int left = int.MaxValue, right = -1;
        for (int x = 0; x < front; x++)
            if (tops[x] < Math.Min(height, top + 2 * unit)) (left, right) = (Math.Min(left, x), Math.Max(right, x));
        // A head is narrow: if the top is a long back, as on the capybara, wear it at the front end.
        if (right - left > 6 * unit) right = left + 5 * unit;
        return ((left + right + 1) / 2, top);
    }

    /// <summary>Puts the day's hat on a companion with nothing floating about it.</summary>
    public static void Dress(Span<uint> px, int width, int height, Holiday holiday)
    {
        if (HasHat(holiday)) Dress(px, width, height, holiday, Head(px, width, height));
    }

    /// <summary>Puts the day's hat on a finished picture, on a head found earlier.</summary>
    public static void Dress(Span<uint> px, int width, int height, Holiday holiday, (int X, int Top)? head)
    {
        if (!HasHat(holiday) || head is not var (middle, top)) return;
        var shape = holiday == Holiday.Christmas ? Santa : Party;
        int unit = Math.Max(1, (int)MathF.Round(width / (float)CompanionArt.Width)), w = shape[0].Length, h = shape.Length;
        int x0 = middle - w * unit / 2, y0 = top + (unit > 1 ? 3 * unit : 2 * unit) - h * unit; // pulled down over the ears
        for (int sy = 0; sy < h; sy++)
            for (int sx = 0; sx < w; sx++)
            {
                uint c = Colour(shape[sy][sx]);
                if (c == 0) continue;
                for (int zy = 0; zy < unit; zy++)
                    for (int zx = 0; zx < unit; zx++)
                    {
                        int x = x0 + sx * unit + zx, y = y0 + sy * unit + zy;
                        if ((uint)x < (uint)width && (uint)y < (uint)height) px[y * width + x] = c;
                    }
            }
    }
}

/// <summary>Pumpkins along the taskbar at Halloween, hearts drifting up on Valentine's Day, and a shower of confetti at New Year.</summary>
public sealed class HolidayDecor
{
    public const int PumpkinWidth = 11, PumpkinHeight = 9, HeartSize = 7;
    static readonly uint[] s_pumpkin = Pumpkin(false), s_lit = Pumpkin(true), s_heart = Heart();
    static readonly string[] Keys = ["pumpkin0", "pumpkin1", "pumpkin2", "heart0", "heart1", "heart2", "heart3", "heart4", "heart5"];
    static readonly float[] Spots = [0.09f, 0.31f, 0.93f];

    readonly List<(float X, float Y, float Age, float Sway)> _hearts = [];
    readonly List<Picture> _pictures = [];
    uint _rng;
    double _nextHeart, _nextConfetti;

    public HolidayDecor(uint seed = 0x2545F491) => _rng = seed | 1;

    /// <summary>True once in a while on New Year's Day, when the engine should throw confetti over everyone.</summary>
    public bool ConfettiNow { get; private set; }

    /// <summary>The pictures to draw over the taskbar this frame, in pixels from the top-left of the screen.</summary>
    /// <param name="heads">Where each companion's head is, for the hearts to rise from.</param>
    public List<Picture> Update(double now, float dt, Holiday holiday, bool night, float width, float ground, float scale, IEnumerable<(float X, float Y)> heads)
    {
        _pictures.Clear();
        ConfettiNow = false;
        float cell = Math.Max(1, MathF.Round(3 * scale));
        switch (holiday)
        {
            case Holiday.Halloween:
                // At night the faces glow, with a flicker now and then.
                bool lit = night && (now % 7 > 0.15);
                for (int i = 0; i < Spots.Length; i++)
                    _pictures.Add(new(Keys[i], lit ? s_lit : s_pumpkin, PumpkinWidth, PumpkinHeight, lit ? 2 : 1,
                        MathF.Round(width * Spots[i] - PumpkinWidth * cell / 2), MathF.Round(ground - PumpkinHeight * cell + cell), cell));
                break;
            case Holiday.Valentine:
                if (now >= _nextHeart)
                {
                    _nextHeart = now + 2.5 + Next() * 4;
                    var all = heads.ToList();
                    if (all.Count > 0 && _hearts.Count < 6)
                    {
                        var (x, y) = all[(int)(Next() * all.Count) % all.Count];
                        _hearts.Add((x, y, 0, Next() * 6));
                    }
                }
                for (int i = _hearts.Count - 1; i >= 0; i--)
                {
                    var (x, y, age, sway) = _hearts[i];
                    age += dt;
                    if (age > 3.2f) { _hearts.RemoveAt(i); continue; }
                    _hearts[i] = (x, y, age, sway);
                }
                for (int i = 0; i < _hearts.Count; i++)
                {
                    var (x, y, age, sway) = _hearts[i];
                    float alpha = age < 0.3f ? age / 0.3f : 1 - Math.Max(0, age - 2) / 1.2f;
                    float hx = x + MathF.Sin(age * 2.4f + sway) * 6 * scale - HeartSize * cell / 2, hy = y - age * 22 * scale - HeartSize * cell;
                    _pictures.Add(new(Keys[3 + i], s_heart, HeartSize, HeartSize, 1, MathF.Round(hx), MathF.Round(hy), cell, Math.Clamp(alpha, 0, 1)));
                }
                break;
            case Holiday.NewYear:
                if (now >= _nextConfetti)
                {
                    ConfettiNow = _nextConfetti > 0;
                    _nextConfetti = now + 40 + Next() * 50;
                }
                break;
        }
        if (holiday != Holiday.Valentine) _hearts.Clear();
        return _pictures;
    }

    static uint[] Pumpkin(bool lit)
    {
        string[] rows =
        [
            ".....SS....",
            "...OOSOO...",
            ".OOOOOOOOO.",
            "OOEOOOOOEOO",
            "OOOOOOOOOOO",
            "OOOOOOOOOOO",
            "OOMOMOMOMOO",
            ".OOMOMOMOO.",
            "...OOOOO...",
        ];
        var px = new uint[PumpkinWidth * PumpkinHeight];
        for (int y = 0; y < PumpkinHeight; y++)
            for (int x = 0; x < PumpkinWidth; x++)
                px[y * PumpkinWidth + x] = rows[y][x] switch
                {
                    'S' => 0xFF5D7A34,
                    'O' => (x is 2 or 5 or 8) ? 0xFFC9661F : 0xFFE58A2E, // ridges
                    'E' or 'M' => lit ? 0xFFFFE27A : 0xFF6A3418,
                    _ => 0,
                };
        return px;
    }

    static uint[] Heart()
    {
        string[] rows = [".RR.RR.", "RRRRRRR", "RWRRRRR", "RRRRRRR", ".RRRRR.", "..RRR..", "...R..."];
        var px = new uint[HeartSize * HeartSize];
        for (int y = 0; y < HeartSize; y++)
            for (int x = 0; x < HeartSize; x++)
                px[y * HeartSize + x] = rows[y][x] switch { 'R' => 0xFFE8506C, 'W' => 0xFFFFD6DE, _ => 0 };
        return px;
    }

    float Next()
    {
        _rng ^= _rng << 13;
        _rng ^= _rng >> 17;
        _rng ^= _rng << 5;
        return (_rng >> 8) * (1f / (1 << 24));
    }
}
