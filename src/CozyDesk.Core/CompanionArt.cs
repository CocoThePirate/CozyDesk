namespace CozyDesk.Core;

/// <summary>Hand-placed pixel art for the desk companions, composed into a small premultiplied BGRA grid.</summary>
public static class CompanionArt
{
    public const int Width = 20, Height = 22;
    /// <summary>Size from which <see cref="DetailedArt"/> has enough pixels to look better than this.</summary>
    public const float DetailedFrom = 1.5f;
    const int BodyHeight = 16, BodyTop = Height - BodyHeight;
    const int HeartTicks = 10;

    /// <summary>Animation steps per second. Pixel art looks right, and costs little, at a slow tick.</summary>
    public const int TicksPerSecond = 6;

    static readonly string[] CatSit =
    [
        "...K......K",
        "..KGK....KGK",
        "..KGPKKKKPGK",
        "..KGGGGGGGGK",
        "..KGEGGGGEGK",
        "..KGGGNNGGGK....KK",
        "..KGWWWWWWGK...KGGK",
        "...KGWWWWGKKK..KGDK",
        "...KKGGGGKGGGK..KGK",
        "...KGGGGGGGDGGK.KGK",
        "...KGWWWWGGGDGGKKDK",
        "...KGWWWWGGGGGGGGK",
        "...KGWWWWGGDGGGGK",
        "...KGGKGGKGGGGGK",
        "...KWWKWWKKGGGWWK",
        "...KKKKKKKKKKKKKK",
    ];

    static readonly string[] CatTail =
    [
        "...K......K",
        "..KGK....KGK",
        "..KGPKKKKPGK",
        "..KGGGGGGGGK",
        "..KGEGGGGEGK",
        "..KGGGNNGGGK",
        "..KGWWWWWWGK",
        "...KGWWWWGKKK...KKK",
        "...KKGGGGKGGGK.KGGDK",
        "...KGGGGGGGDGGK.KKGK",
        "...KGWWWWGGGDGGKKGDK",
        "...KGWWWWGGGGGGGGGK",
        "...KGWWWWGGDGGGGKK",
        "...KGGKGGKGGGGGK",
        "...KWWKWWKKGGGWWK",
        "...KKKKKKKKKKKKKK",
    ];

    static readonly string[] CatPaw =
    [
        "...K......K",
        "..KGK....KGK",
        ".KKGPKKKKPGK",
        "KWKGGGGGGGGK",
        "KWKGEGGGGEGK",
        "KGKGGGNNGGGK....KK",
        "KGKGWWWWWWGK...KGGK",
        ".KGKGWWWWGKKK..KGDK",
        ".KGGGGGGGKGGGK..KGK",
        "..KGGGGGGGGDGGK.KGK",
        "...KGWWWWGGGDGGKKDK",
        "...KGWWWWGGGGGGGGK",
        "...KGWWWWGGDGGGGK",
        "...KGGGGGKGGGGGK",
        "...KKKKWWKKGGGWWK",
        "......KKKKKKKKKKK",
    ];

    static readonly string[] CatCurl =
    [
        "", "", "", "", "", "", "",
        "......KKKKKKK",
        "....KKGGDGGDGKK",
        "...KGGGDGGDGGGGK",
        "..K.KGGGGGGGGGGGK",
        ".KGKKGKGGGGGGGDGGK",
        ".KGGGGKGGGGGGGGDGK",
        ".KCGGCGKGGGGGGGGGK",
        ".KWNNWGKDDGGGGGGK",
        "..KKKKKKKKKKKKKK",
    ];

    static readonly string[] CatCurlOut =
    [
        "", "", "", "", "", "", "", "",
        "....KKKKKKKKKKK",
        "...KGGGDGGDGGGGK",
        "..K.KGGGGGGGGGGGK",
        ".KGKKGKGGGGGGGDGGK",
        ".KGGGGKGGGGGGGGDGK",
        ".KCGGCGKGGGGGGGGGK",
        ".KWNNWGKDDGGGGGGK",
        "..KKKKKKKKKKKKKK",
    ];

    static readonly string[] FoxCurl =
    [
        "", "", "", "", "", "",
        "........KKKKK",
        ".K..K.KKOOOOOKK",
        "KOKKOKOOOOOOOOOK",
        "KOOOOKOOOOOOOOOOK",
        "KOOOOOKOOOOOOOOOK",
        "KOCOOCKOOOOOOOOOOK",
        ".KWOOWKOOOKKKKKOOK",
        "..KNWKKOKKOOOOOKKK",
        "..KKKOOOKOOOOWWWWK",
        "....KKKKKKKKKKKKK",
    ];

    static readonly string[] FoxCurlOut =
    [
        "", "", "", "", "", "", "",
        ".K..K.KKKKKKKKK",
        "KOKKOKOOOOOOOOOK",
        "KOOOOKOOOOOOOOOOK",
        "KOOOOOKOOOOOOOOOK",
        "KOCOOCKOOOOOOOOOOK",
        ".KWOOWKOOOKKKKKOOK",
        "..KNWKKOKKOOOOOKKK",
        "..KKKOOOKOOOOWWWWK",
        "....KKKKKKKKKKKKK",
    ];

    static readonly string[] MugBody =
    [
        "", "", "", "", "", "",
        "..KKKKKKKKKKK",
        ".KBBBBBBBBBBBK",
        ".KKBBBBBBBBBKKKK",
        ".KRRKKKKKKKRRKRRK",
        ".KRRRRRRRRRRRK.KRK",
        ".KRRRERRRERRRK.KRK",
        ".KRRPRRNRRPRRKKRK",
        ".KRRRRRRRRRRRKKK",
        "..KRRRRRRRRRK",
        "...KKKKKKKKK",
    ];

    static readonly string[] PandaCurl =
    [
        "", "", "", "", "", "",
        ".........KKKKKK",
        ".KKK..KKKOOOOOOKK",
        "KWWWKKWWWKOOOOOOOK",
        "KWOOOOOOWKOOOOOOOK",
        ".KOWOOWOKOOOOOOOOOK",
        "KOWCOOCWOKOOOOOOOOK",
        "KWWOWWOWWKKKKKKKKOK",
        ".KWWNNWWKTTOOTTOOKK",
        "..KKKKKKDKTTOOTTOOK",
        "....KKKKKKKKKKKKKK",
    ];

    static readonly string[] PandaCurlOut =
    [
        "", "", "", "", "", "", "",
        ".KKK..KKKKKKKKKK",
        "KWWWKKWWWKOOOOOOKK",
        "KWOOOOOOWKOOOOOOOK",
        ".KOWOOWOKOOOOOOOOOK",
        "KOWCOOCWOKOOOOOOOOK",
        "KWWOWWOWWKKKKKKKKOK",
        ".KWWNNWWKTTOOTTOOKK",
        "..KKKKKKDKTTOOTTOOK",
        "....KKKKKKKKKKKKKK",
    ];

    static readonly string[] FrogSit =
    [
        "", "", "", "",
        "....KKK....KKK",
        "...KGGGK..KGGGK",
        "...KGEGKKKKGEGK",
        "...KGGGGGGGGGGK",
        "..KGGGGGGGGGGGGK",
        "..KGPGGGGGGGGPGK",
        "..KGGNNNNNNNNGGK",
        "...KGGWWWWWWGGK",
        "..KDGWWWWWWWWGDK",
        ".KDDKWWWWWWWWKDDK",
        ".KGGGKGWWWWGKGGGK",
        "..KKKKKKKKKKKKKK",
    ];

    static readonly string[] CapySit =
    [
        ".....YY",
        "....YYYY",
        "....YYYYK.K",
        "...KKKKKKKDK",
        "..KUUUUUUUUUK",
        ".KUUUUEUUUUUUKKKK",
        "KDDUUUUUUUUUUUUUUKK",
        "KKDUUUUUUUUUUUUUUUUK",
        "KDDUUUUUUUUUUUUUUUUK",
        ".KDDUUUUUUUUUUUUUUUK",
        "..KKKKUUUUUUUUUUUUUK",
        ".....KUUUUUUUUUUUUUK",
        ".....KUUUUUUUUUUUUDK",
        ".....KUDUUDDDDUUDUDK",
        ".....KDDKDDKKKDDKDDK",
        "......KK.KK...KK.KK",
    ];

    static readonly string[] OwlSit =
    [
        "...K..........K",
        "...KUK......KUK",
        "...KUUKKKKKKUUK",
        "...KUUUUUUUUUUK",
        "...KUWWWUUWWWUK",
        "...KWIIWUUWIIWK",
        "...KWJEWYYWEJWK",
        "...KUWWWYYWWWUK",
        "..KDUUWWWWWWUUDK",
        "..KDDWWDWWDWWDDK",
        "..KDDWWWWWWWWDDK",
        "..KDDWDWWDWWDDDK",
        "..KDDWWWWWWWWDDK",
        "...KDDWWWWWWDDK",
        "....KKYYKKYYKK",
        "......KK..KK",
    ];

    static readonly string[] OwlFlap =
    [
        "...K..........K",
        "...KUK......KUK",
        "...KUUKKKKKKUUK",
        "...KUUUUUUUUUUK",
        "...KUWWWUUWWWUK",
        "...KWIIWUUWIIWK",
        "K..KWJEWYYWEJWK..K",
        "KKKKUWWWYYWWWUKKKK",
        "KDDDUUWWWWWWUUDDDK",
        ".KDDDWWDWWDWWDDDK",
        "..KKDWWWWWWWWDKK",
        "...KDWDWWDWWDDK",
        "...KDWWWWWWWWDK",
        "...KKDWWWWWWDKK",
        "....KKYYKKYYKK",
        "......KK..KK",
    ];

    /// <summary>Draws one animation step.</summary>
    /// <param name="pettedAt">Tick of the last click, for the floating heart. Use a large negative number for never.</param>
    public static void Compose(Span<uint> pixels, CompanionKind kind, Weather weather, int tick, int pettedAt, bool night = false, bool eyesShut = false, bool awake = false, bool asleep = false, bool heart = true, bool bare = false)
    {
        pixels[..(Width * Height)].Clear();
        bool petted = tick - pettedAt is >= 0 and < HeartTicks;
        bool rain = weather == Weather.Rain, blink = eyesShut || tick % 27 == 0;
        bool playful = weather is Weather.Snow or Weather.Sakura or Weather.Autumn;
        bool exhale = tick / 5 % 2 == 1;

        switch (kind)
        {
            case CompanionKind.Cat when rain && !petted && !awake:
                Stamp(pixels, exhale ? CatCurlOut : CatCurl, kind, true);
                if (!bare) Snore(pixels, tick, 7);
                break;
            case CompanionKind.Cat:
                // Every few seconds, bat at whatever is drifting past.
                int play = tick % 60;
                bool swat = playful && play is >= 40 and < 54;
                Stamp(pixels, swat && play % 4 < 2 ? CatPaw : tick / 4 % 5 == 0 ? CatTail : CatSit, kind, blink || petted);
                if (swat && !bare) Drifter(pixels, weather, play - 40);
                break;
            case CompanionKind.Fox:
                // Asleep, but opens an eye for falling things and for you.
                bool peeking = awake || (!rain && !asleep && (petted || (playful && tick % 80 < 18)));
                Stamp(pixels, exhale ? FoxCurlOut : FoxCurl, kind, !peeking || blink);
                if (!peeking && !bare) Snore(pixels, tick, 5);
                break;
            case CompanionKind.RedPanda:
                // The heaviest sleeper of them all: only a pat opens those eyes.
                Stamp(pixels, exhale ? PandaCurlOut : PandaCurl, kind, !(petted || awake) || (awake && blink));
                if (!petted && !awake && !bare) Snore(pixels, tick, 5);
                break;
            case CompanionKind.Frog:
                Stamp(pixels, FrogSit, kind, blink || petted);
                if (rain) Umbrella(pixels);
                break;
            case CompanionKind.Capybara:
                Stamp(pixels, CapySit, kind, blink || petted || rain || tick % 70 > 48);
                break;
            case CompanionKind.Owl:
                bool up = (night && !asleep) || petted || awake;
                Stamp(pixels, up && (petted ? tick % 4 < 2 : tick % 90 is >= 60 and < 70 && tick % 4 < 2) ? OwlFlap : OwlSit, kind, !up || blink);
                if (!up && !bare) Snore(pixels, tick, 13);
                break;
            case CompanionKind.Mug:
                Stamp(pixels, MugBody, kind, blink);
                if (!bare) Steam(pixels, tick, weather is Weather.Rain or Weather.Snow ? 3 : 2);
                break;
        }
        if (bare) return;
        if (asleep && kind is (CompanionKind.Frog or CompanionKind.Capybara or CompanionKind.Mug)) Snore(pixels, tick, 13);
        if (petted && heart) Heart(pixels, tick - pettedAt);
    }

    /// <summary>A leaf held overhead, which only ever happens in the rain.</summary>
    static void Umbrella(Span<uint> px)
    {
        const uint leaf = 0xFF5F9E45, rib = 0xFF8CC56A, ink = 0xFF2F4A2A;
        for (int y = 0; y < 5; y++)
            for (int x = 0; x < Width; x++)
            {
                float u = (x - 9.5f) / 9.2f, top = 5 * u * u;
                if (y >= top && y < 4.6f) Put(px, x, y + 1, y - top < 1 ? ink : x % 5 == 4 ? rib : leaf);
            }
        for (int y = 6; y < 19; y++) if (px[y * Width + 17] == 0) Put(px, 17, y, ink);
    }

    static void Stamp(Span<uint> px, string[] rows, CompanionKind kind, bool eyesShut)
    {
        for (int y = 0; y < rows.Length; y++)
            for (int x = 0; x < rows[y].Length; x++)
                if (Colour(rows[y][x], kind, eyesShut) is var c and not 0) px[(y + BodyTop) * Width + x] = c;
    }

    internal static uint Colour(char c, CompanionKind kind, bool eyesShut) => c switch
    {
        'K' => kind == CompanionKind.Mug ? 0xFF4A2C2A : 0xFF3B2A2E,
        'G' => kind == CompanionKind.Frog ? 0xFF7DB356 : 0xFF9AA0AE,
        'D' => kind switch { CompanionKind.RedPanda => 0xFF4B2E30, CompanionKind.Owl => 0xFF6E4A35, CompanionKind.Frog => 0xFF5C9040, CompanionKind.Capybara => 0xFF7A5238, _ => 0xFF767C8C },
        'T' => 0xFFE6A165,
        'U' => kind == CompanionKind.Capybara ? 0xFFA87850 : 0xFF94694A,
        'Y' => 0xFFF0A63A,
        'J' => eyesShut ? 0xFF5A3428 : 0xFFF7C948,
        'I' => eyesShut ? 0xFFFFF6E9 : 0xFFF7C948,
        'W' => 0xFFFFF6E9,
        'P' => 0xFFF2A7B0,
        'N' => kind == CompanionKind.Frog ? 0xFF3E6A30 : kind is CompanionKind.Fox or CompanionKind.RedPanda ? 0xFF3B2A2E : 0xFFD9737F,
        'O' => kind == CompanionKind.RedPanda ? 0xFFBF5630 : 0xFFE8853D,
        'R' => 0xFFE9DCC6,
        'B' => 0xFF7A4B32,
        // Eyes: "E" is open by default, "C" closed by default; both follow eyesShut.
        'E' or 'C' => eyesShut
            ? kind switch { CompanionKind.Cat => 0xFF5C6170, CompanionKind.Fox => 0xFF9C4F1E, CompanionKind.RedPanda => 0xFF8A3A22, CompanionKind.Owl => 0xFF5A3428, CompanionKind.Frog => 0xFF4B7A36, CompanionKind.Capybara => 0xFF6A4630, _ => 0xFFA08B78 }
            : 0xFF2A1E22,
        _ => 0,
    };

    static void Put(Span<uint> px, int x, int y, uint colour)
    {
        if ((uint)x < Width && (uint)y < Height) px[y * Width + x] = colour;
    }

    static void Snore(Span<uint> px, int tick, int x)
    {
        int step = tick / 3 % 8;
        if (step > 4) return;
        int y = 10 - step;
        x += step / 2;
        const uint z = 0xFFB9C7E8;
        Put(px, x, y, z); Put(px, x + 1, y, z); Put(px, x + 2, y, z);
        Put(px, x + 1, y + 1, z);
        Put(px, x, y + 2, z); Put(px, x + 1, y + 2, z); Put(px, x + 2, y + 2, z);
    }

    static void Steam(Span<uint> px, int tick, int plumes)
    {
        for (int p = 0; p < plumes; p++)
            for (int i = 0; i < 6; i++)
            {
                int phase = tick / 2 + p * 3;
                if ((i + phase) % 7 > 4) continue;
                int x = (plumes == 3 ? 4 : 5) + p * 3 + ((i + phase) / 2 % 2);
                uint a = (uint)(90 + i * 24), grey = a * 7 / 8; // premultiplied, thinner as it rises
                Put(px, x, 5 + i, a << 24 | grey << 16 | grey << 8 | a);
            }
    }

    static void Drifter(Span<uint> px, Weather weather, int step)
    {
        uint c = weather switch { Weather.Sakura => 0xFFF5A9C0, Weather.Autumn => 0xFFD9772B, _ => 0xFFFFFFFF };
        int x = 2 + step % 2, y = step / 2;
        Put(px, x, y, c); Put(px, x - 1, y + 1, c); Put(px, x + 1, y + 1, c); Put(px, x, y + 2, c);
        Put(px, x, y + 1, weather == Weather.Snow ? 0xFF9CC4EE : c);
    }

    static void Heart(Span<uint> px, int step)
    {
        const uint c = 0xFFE8546A;
        int x = 13, y = 7 - step / 2;
        Put(px, x, y, c); Put(px, x + 2, y, c);
        for (int i = -1; i < 4; i++) Put(px, x + i, y + 1, c);
        for (int i = 0; i < 3; i++) Put(px, x + i, y + 2, c);
        Put(px, x + 1, y + 3, c);
    }
}
