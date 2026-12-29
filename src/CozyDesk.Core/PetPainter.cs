namespace CozyDesk.Core;

public enum Prop : byte { None, Book, Laptop }

/// <summary>Everything that decides how a companion looks at one moment.</summary>
public readonly record struct PetLook(CompanionKind Kind, Pose Pose, Weather Weather, float Clock, float PettedAt)
{
    public bool Night { get; init; }
    public bool EyesShut { get; init; }
    /// <summary>Keeps the sleepy ones up, for work or under an umbrella.</summary>
    public bool Awake { get; init; }
    /// <summary>Counts steps while moving.</summary>
    public float Stride { get; init; }
    public Prop Prop { get; init; }
    /// <summary>Tucked in under a blanket.</summary>
    public bool Blanket { get; init; }
    /// <summary>Carrying a postcard.</summary>
    public bool Postcard { get; init; }
    /// <summary>Speech bubbles are on, so the floating heart is left to them.</summary>
    public bool NoHeart { get; init; }
    /// <summary>Minutes to show overhead, or 0 for none.</summary>
    public int Minutes { get; init; }
    /// <summary>Only the companion itself, without what floats about it: flakes, Zs, steam, hearts and minutes. For finding its head.</summary>
    public bool Bare { get; init; }
}

/// <summary>
/// Draws a companion in any pose: sitting art from <see cref="CompanionArt"/> or <see cref="DetailedArt"/>, and the walking,
/// leaping and working pictures here. Companions face left; the window mirrors them.
/// </summary>
public static class PetPainter
{
    const int Width = CompanionArt.Width, Height = CompanionArt.Height;

    static readonly string[][] Cat =
    [
        [
            ".K....K",
            "KGK..KGK.........KK",
            "KGPKKPGK........KGDK",
            "KGGGGGGK.........KGK",
            "KGEGGEGKKKKKKKKKKKGK",
            "KGGNNGGGGDGGDGGDGGK",
            "KWWWWWWKGDGGDGGDGGK",
            ".KWWWWKGGGGGGGGGGGK",
            "..KKKKGGGGGGGGGGGGK",
            "....KGGKKKKKKKKGGGK",
            "....KGGK.....KGGKGGK",
            "....KWWK.....KWWKWWK",
            "....KKKK.....KKKKKKK",
        ],
        [
            ".K....K...........KK",
            "KGK..KGK.........KGK",
            "KGPKKPGK........KGDK",
            "KGGGGGGK........KGK",
            "KGEGGEGKKKKKKKKKKGK",
            "KGGNNGGGGDGGDGGDGGK",
            "KWWWWWWKGDGGDGGDGGK",
            ".KWWWWKGGGGGGGGGGGK",
            "..KKKKGGGGGGGGGGGGK",
            "....KGGGKKKKKKGGGGK",
            "...KGGKGGK..KGGKGGK",
            "...KWWKWWK..KWWKKWWK",
            "...KKKKKKK..KKKK.KKK",
        ],
    ];

    static readonly string[][] Fox =
    [
        [
            "K....K",
            "KOK..KOK",
            "KOOKKOOK........KKK",
            "KOOOOOOK......KKOOOK",
            "KOEOOEOKKKKKKKOOOOOK",
            "KWOOOOWOOOOOOOOOOWWK",
            ".KWNNWKOOOOOOOOOWWK",
            "..KKKKOOOOOOOOOKKK",
            ".....KOOOOOOOOOK",
            ".....KOOKKKKKOOK",
            ".....KOOK...KOOK",
            ".....KNNK...KNNK",
            ".....KKKK...KKKK",
        ],
        [
            "K....K",
            "KOK..KOK",
            "KOOKKOOK",
            "KOOOOOOK........KKKK",
            "KOEOOEOKKKKKKKKKOOOK",
            "KWOOOOWOOOOOOOOOOOOK",
            ".KWNNWKOOOOOOOOOWWWK",
            "..KKKKOOOOOOOOOKWWK",
            ".....KOOOOOOOOOKKK",
            "....KOOOKKKKOOOOK",
            "....KOKOOK.KOOKOOK",
            "....KNKKNK.KNKKKNK",
            "....KKK.KK.KKK.KKK",
        ],
    ];

    static readonly string[][] RedPanda =
    [
        [
            ".KK....KK",
            "KWWK..KWWK",
            "KWDKKKKDWK......KKK",
            ".KOOOOOOK.....KKTOOK",
            "KOWOOOOWOKKKKKTTOOTK",
            "KWEWOOWEWOOOOOOOTTK",
            "KWOOWWOOWOOOOOOKKK",
            ".KWWNNWWKOOOOOOK",
            "..KKKKKKDOOOOODK",
            ".....KDDDKKKKDDK",
            ".....KDDK...KDDK",
            ".....KKKK...KKKK",
        ],
        [
            ".KK....KK",
            "KWWK..KWWK",
            "KWDKKKKDWK",
            ".KOOOOOOK......KKKKK",
            "KOWOOOOWOKKKKKKTOOTK",
            "KWEWOOWEWOOOOOTTOOTK",
            "KWOOWWOOWOOOOOOOTTK",
            ".KWWNNWWKOOOOOOKKK",
            "..KKKKKKDOOOOODK",
            "....KDDDKKKKDDDDK",
            "....KDKDDK.KDDKDDK",
            "....KKK.KK.KKK.KKK",
        ],
    ];

    static readonly string[][] Gecko =
    [
        [
            "..KKKK",
            ".KAAAAK............K",
            "KAEAAEAK..........KS",
            "KAAAAAAKKKKKK....KAK",
            "KANNNNAAASAASKKKKASK",
            ".KAAAAASAASAASAAAAK",
            "..KKKAAAAAAAAAAAKK",
            "....KWWWWWWWWWKK",
            "...KAAKKKKKKAAK",
            "..KAAK.....KAAK",
            "..KKKK.....KKKK",
        ],
        [
            "..KKKK............KK",
            ".KAAAAK...........KS",
            "KAEAAEAK..........KA",
            "KAAAAAAKKKKKK....KAK",
            "KANNNNAAASAASKKKKSK",
            ".KAAAAASAASAASAAAK",
            "..KKKAAAAAAAAAAKK",
            "....KWWWWWWWWKK",
            "....KAAKKKKKAAAK",
            "....KKAAK..KKKAAK",
            ".....KKKK....KKKK",
        ],
    ];

    static readonly string[] BookOpen =
    [
        ".KKKK.KKKK.",
        "KWWWWKWWWWK",
        "KWSSWKWSSWK",
        "KWWWWKWWWWK",
        "KWSSWKWSSWK",
        "KRRRRKRRRRK",
        ".KKKKKKKKK.",
    ];

    static readonly string[] BookTurning =
    [
        ".KKKKKKKKK.",
        "KWWWWKWKWWK",
        "KWSSWKWWKWK",
        "KWWWWKWSWKK",
        "KWSSWKWWWWK",
        "KRRRRKRRRRK",
        ".KKKKKKKKK.",
    ];

    static readonly string[] LaptopBack =
    [
        "KKKKKKKKKKK",
        "KLLLLLLLLLK",
        "KLLLLHLLLLK",
        "KLLLHHHLLLK",
        "KLLLLHLLLLK",
        "KLLLLLLLLLK",
        "KKKKKKKKKKK",
        "KMMMMMMMMMK",
    ];

    /// <param name="scratch">Same size as <paramref name="pixels"/>.</param>
    public static void Compose(Span<uint> pixels, Span<uint> scratch, int width, int height, bool detailed, in PetLook look)
    {
        // Curled up, these would disappear behind a book, so they stand to read.
        bool standing = look.Prop != Prop.None && look.Pose == Pose.Sit && look.Kind is (CompanionKind.Fox or CompanionKind.RedPanda);
        bool moving = standing || look.Pose is Pose.Walk or Pose.Leap;
        bool asleep = look.Pose == Pose.Sleep;
        int frame = look.Pose == Pose.Leap ? 1 : (int)(look.Stride * 2.2f) & 1;
        var weather = asleep && look.Kind == CompanionKind.Cat ? Weather.Rain : look.Awake && look.Weather == Weather.Rain && look.Kind != CompanionKind.Frog ? Weather.Fireflies : look.Weather;

        if (look.Kind == CompanionKind.Squirrel || (moving && look.Kind == CompanionKind.Frog))
            Borrow(pixels, scratch, width, height, detailed, look, moving, frame);
        else if (moving && detailed && DetailedWalk.Has(look.Kind)) DetailedWalk.Compose(pixels, width, height, look.Kind, look.Pose == Pose.Leap, look.Stride);
        else if (moving && !detailed && Frames(look.Kind) is { } frames) Stamp(pixels, frames[frame], look.Kind, false);
        else if (look.Kind == CompanionKind.Gecko)
        {
            bool blink = asleep || look.EyesShut || look.Clock % 31 < 1;
            if (detailed) DetailedWalk.Gecko(pixels, width, height, 0, blink, look.Clock);
            else Stamp(pixels, Gecko[0], look.Kind, blink);
            if (!look.NoHeart && !look.Bare && look.Clock - look.PettedAt is >= 0 and < 10) Heart(pixels, width, height, look.Clock - look.PettedAt);
        }
        else if (detailed) DetailedArt.Compose(pixels, width, height, look.Kind, weather, look.Clock, look.PettedAt, look.Night, look.EyesShut || asleep, look.Awake, asleep, !look.NoHeart, look.Bare);
        else CompanionArt.Compose(pixels, look.Kind, weather, (int)look.Clock, (int)look.PettedAt, look.Night, look.EyesShut || asleep, look.Awake, asleep, !look.NoHeart, look.Bare);

        if (moving && look.Kind is (CompanionKind.Capybara or CompanionKind.Owl)) Waddle(pixels, scratch, width, height, look.Pose == Pose.Leap ? 1 : MathF.Sin(look.Stride * 7));
        Extras(pixels, width, height, look, false);
    }

    /// <summary>The things any companion can have, packs included: something to work on, the minutes left, a heart.</summary>
    public static void Extras(Span<uint> pixels, int width, int height, in PetLook look, bool heart)
    {
        if (look.Prop != Prop.None && look.Pose is (Pose.Sit or Pose.Sleep) && width >= 12) Work(pixels, width, height, look);
        if (look.Blanket) TuckIn(pixels, width, height, look.Kind);
        if (look.Postcard) Card(pixels, width, height);
        if (heart) Heart(pixels, width, height, look.Clock - look.PettedAt);
        if (look.Minutes > 0 && !look.Bare) Number(pixels, width, height, look.Minutes);
    }

    static string[][]? Frames(CompanionKind kind) => kind switch
    {
        CompanionKind.Cat => Cat, CompanionKind.Fox => Fox, CompanionKind.RedPanda => RedPanda, CompanionKind.Gecko => Gecko, _ => null,
    };

    static void Stamp(Span<uint> px, string[] rows, CompanionKind kind, bool eyesShut)
    {
        px[..(Width * Height)].Clear();
        for (int y = 0; y < rows.Length; y++)
            for (int x = 0; x < rows[y].Length; x++)
                if (Colour(rows[y][x], kind, eyesShut) is var c and not 0) px[(Height - rows.Length + y) * Width + x] = c;
    }

    static uint Colour(char c, CompanionKind kind, bool eyesShut) => (c, kind) switch
    {
        ('A', CompanionKind.Gecko) => 0xFFF0C465,
        ('S', CompanionKind.Gecko) => 0xFFA56A3C,
        ('N', CompanionKind.Gecko) => 0xFFC98F45,
        ('E', CompanionKind.Gecko) => eyesShut ? 0xFFC98F45 : 0xFF2A1E22,
        _ => CompanionArt.Colour(c, kind, eyesShut),
    };

    /// <summary>The frog on the move and the squirrel use the visitors' art, which faces the other way.</summary>
    static void Borrow(Span<uint> pixels, Span<uint> scratch, int width, int height, bool detailed, in PetLook look, bool moving, int frame)
    {
        var animal = look.Kind == CompanionKind.Frog ? Animal.Froglet : Animal.Squirrel;
        int step = moving ? (look.Pose == Pose.Leap || frame == 1 ? 2 : 0) : 0, h;
        if (detailed)
        {
            h = width * VisitorArt.Height / VisitorArt.Width;
            VisitorArt.Compose(scratch, width, h, width / (float)VisitorArt.Width, animal, 0, moving ? look.Pose == Pose.Leap ? 2 : (int)(look.Stride * 4) & 3 : 0);
        }
        else
        {
            h = VisitorSprites.Height;
            VisitorSprites.Compose(scratch, animal, 0, step);
        }
        pixels[..(width * height)].Clear();
        for (int y = 0; y < h; y++)
            for (int x = 0; x < width; x++) pixels[(height - h + y) * width + x] = scratch[y * width + width - 1 - x];
        if (moving) return;
        float scale = width / (float)Width, since = look.Clock - look.PettedAt;
        if (look.Pose == Pose.Sleep || look.EyesShut) CloseEyes(pixels, width, height);
        if (look.Bare) return;
        if (look.Pose == Pose.Sleep) Zs(pixels, width, height, scale, look.Clock);
        if (!look.NoHeart && since is >= 0 and < 10) Heart(pixels, width, height, since);
    }

    /// <summary>Paints over the squirrel's one dark eye.</summary>
    static void CloseEyes(Span<uint> px, int width, int height)
    {
        float s = width / (float)Width;
        for (int y = (int)(height * 0.4f); y < height * 0.75f; y++)
            for (int x = (int)(2 * s); x < 7 * s; x++)
                if (px[y * width + x] is 0xFF2A1E22 or 0xFFFFFFFF) px[y * width + x] = 0xFF8A4A24;
    }

    /// <summary>For those with no walking pose of their own: the sitting picture, rocking from foot to foot.</summary>
    static void Waddle(Span<uint> px, Span<uint> scratch, int width, int height, float sway)
    {
        int tilt = (int)MathF.Round(sway * 1.2f * width / Width);
        if (tilt == 0) return;
        px[..(width * height)].CopyTo(scratch);
        for (int y = 0; y < height; y++)
        {
            int shift = (int)MathF.Round(tilt * (height - 1 - y) / (float)height);
            for (int x = 0; x < width; x++) px[y * width + x] = (uint)(x - shift) < (uint)width ? scratch[y * width + x - shift] : 0;
        }
    }

    // ---------------------------------------------------------------- props, drawn on the companion's own pixel grid

    static void Work(Span<uint> px, int width, int height, in PetLook look)
    {
        bool typing = look.Prop == Prop.Laptop;
        var rows = typing ? LaptopBack : look.Clock % 50 < 2 ? BookTurning : BookOpen;
        // Short ones get a smaller book, or only their ears would show.
        if (look.Kind is (CompanionKind.Gecko or CompanionKind.Squirrel or CompanionKind.Fox or CompanionKind.RedPanda)) rows = [rows[0], rows[1], rows[2], rows[^2], rows[^1]];
        float cell = Math.Max(1, width / (float)Width);
        int w = (int)(rows[0].Length * cell), h = (int)(rows.Length * cell);
        // In front of the face, wherever that is on this one.
        float face = look.Kind switch
        {
            CompanionKind.Owl or CompanionKind.Frog => 9, CompanionKind.Mug => 7.5f, CompanionKind.Cat => 7, CompanionKind.Capybara => 4.5f, CompanionKind.Squirrel => 5, _ => 5.5f,
        };
        int left = Math.Clamp((int)(face * width / Width - w / 2f), 0, Math.Max(0, width - w)), top = height - h;
        if (typing && cell >= 2 && (int)(look.Clock * 1.5f) % 7 < 3) top++; // the lid trembles a little with the typing
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                uint c = rows[Math.Min(rows.Length - 1, (int)(y / cell))][Math.Min(rows[0].Length - 1, (int)(x / cell))] switch
                {
                    'K' => 0xFF3B2A2E, 'W' => 0xFFFFF6E9, 'S' => 0xFFC9B8A6, 'R' => 0xFFCB4438, 'L' => 0xFFB9C1CE, 'M' => 0xFF8E96A6, 'H' => 0xFFFFF6E9, _ => 0u,
                };
                if (c != 0 && top + y < height) px[(top + y) * width + left + x] = c;
            }
    }

    /// <summary>The color of every Z, which floats above the blanket rather than lying under it.</summary>
    const uint Snore = 0xFFB9C7E8;

    /// <summary>Lays a checked blanket over the body, following its outline, with the head left out.</summary>
    static void TuckIn(Span<uint> px, int width, int height, CompanionKind kind)
    {
        // Most of them curl up with the head on the left. The upright ones are covered from the chest down.
        bool upright = kind is CompanionKind.Owl or CompanionKind.Frog or CompanionKind.Mug;
        float unit = width / (float)Width;
        for (int x = (int)((upright ? 0 : 8.2f) * unit); x < width; x++)
        {
            int first = -1;
            for (int y = 0; y < height; y++) if (px[y * width + x] >> 24 == 255 && px[y * width + x] != Snore) { first = y; break; }
            if (first < 0) continue;
            int top = upright ? Math.Max(first, (int)(height * 0.66f)) : first;
            for (int y = top; y < height; y++)
            {
                if (px[y * width + x] >> 24 != 255 || px[y * width + x] == Snore) continue;
                int cx = (int)(x / unit), cy = (int)((y - top) / unit);
                bool hem = y - top < unit, stripe = cx % 4 == 0 || cy % 4 == 2;
                px[y * width + x] = hem ? 0xFFFFF6E9 : y >= height - unit ? 0xFF3B2A2E : stripe ? 0xFFF2C98A : (cx / 4 + cy / 4) % 2 == 0 ? 0xFFC75B4E : 0xFFB04A44;
            }
        }
    }

    static readonly string[] PostcardRows = ["KKKKKK", "KWWWRK", "KSSWWK", "KWWWWK", "KKKKKK"];

    static void Card(Span<uint> px, int width, int height)
    {
        float cell = Math.Max(1, width / (float)Width);
        int w = (int)(6 * cell), h = (int)(5 * cell), top = (int)(height * 0.8f) - h / 2;
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                if (top + y < height)
                    px[(top + y) * width + x] = PostcardRows[(int)(y / cell)][(int)(x / cell)] switch { 'K' => 0xFF3B2A2E, 'W' => 0xFFFFF9F0, 'R' => 0xFFE8546A, _ => 0xFF9DB4D6 };
    }

    static readonly ushort[] Digits = [0b111101101101111, 0b010110010010111, 0b111001111100111, 0b111001111001111, 0b101101111001001, 0b111100111001111, 0b111100111101111, 0b111001010010010, 0b111101111101111, 0b111101111001111];

    /// <summary>The minutes left, overhead. On hat days this goes on last, so the hat never covers a digit.</summary>
    public static void Number(Span<uint> px, int width, int height, int minutes)
    {
        string text = Math.Min(minutes, 999).ToString(System.Globalization.CultureInfo.InvariantCulture);
        int cell = Math.Max(1, (int)MathF.Round(width / (float)Width)), w = (text.Length * 4 + 1) * cell, left = (width - w) / 2;
        for (int y = 0; y < 7 * cell && y < height; y++)
            for (int x = 0; x < w; x++)
            {
                int cx = x / cell, cy = y / cell, digit = (cx - 1) / 4, dx = cx - 1 - digit * 4;
                bool lit = cx > 0 && cy is > 0 and < 6 && digit < text.Length && dx < 3 && (Digits[text[digit] - '0'] >> 14 - (cy - 1) * 3 - dx & 1) != 0;
                px[y * width + left + x] = lit ? 0xFFFFF6E9 : 0xFF3B2A2E;
            }
    }

    static void Heart(Span<uint> px, int width, int height, float since)
    {
        Span<byte> parts = stackalloc byte[width * height];
        parts.Clear();
        var p = new PixelPainter(px, parts, width, height, width / (float)Width);
        float x = 13.5f, y = 7 - since * 0.4f;
        p.Ellipse(255, 0xFFE8546A, x - 0.9f, y, 1.1f, 1);
        p.Ellipse(255, 0xFFE8546A, x + 0.9f, y, 1.1f, 1);
        p.Triangle(255, 0xFFE8546A, x - 1.9f, y + 0.4f, x + 1.9f, y + 0.4f, x, y + 2.6f);
    }

    static void Zs(Span<uint> px, int width, int height, float scale, float clock)
    {
        Span<byte> parts = stackalloc byte[width * height];
        parts.Clear();
        var p = new PixelPainter(px, parts, width, height, scale);
        float t = clock * 0.12f % 3, x = 8 + t, y = 8 - t * 2, s = 1.4f + t * 0.4f;
        p.Line(255, 0xFFB9C7E8, x, y, x + s, y, 0.2f);
        p.Line(255, 0xFFB9C7E8, x + s, y, x, y + s, 0.2f);
        p.Line(255, 0xFFB9C7E8, x, y + s, x + s, y + s, 0.2f);
    }
}

/// <summary>Side-on walking art with more pixels, for large companions. Same space and palette as <see cref="DetailedArt"/>.</summary>
static class DetailedWalk
{
    const uint Ink = 0xFF33262B;
    static readonly Tones Fur = new(0xFF6C7285, 0xFF8E95A6, 0xFFA6ADBC, 0xFFC0C6D2);
    static readonly Tones Stripe = new(0xFF515769, 0xFF636A7D, 0xFF737A8D, 0xFF848B9D);
    static readonly Tones Cream = new(0xFFD9C9BD, 0xFFF3E8DC, 0xFFFFF9F0, 0xFFFFFFFF);
    static readonly Tones Orange = new(0xFFB9552A, 0xFFDF7836, 0xFFF0944A, 0xFFFBB470);
    static readonly Tones Brown = new(0xFF3A2528, 0xFF4E3231, 0xFF64423C, 0xFF7B544A);
    static readonly Tones Rust = new(0xFF8A3620, 0xFFB44F2B, 0xFFCF6A3C, 0xFFE38A57);
    static readonly Tones Honey = new(0xFFB97A45, 0xFFDB9C60, 0xFFECB57C, 0xFFF7CE9E);
    static readonly Tones Sand = new(0xFFC08F3E, 0xFFE3B452, 0xFFF4CB6E, 0xFFFFE3A0);

    public static bool Has(CompanionKind kind) => kind is CompanionKind.Cat or CompanionKind.Fox or CompanionKind.RedPanda or CompanionKind.Gecko;

    public static void Compose(Span<uint> pixels, int width, int height, CompanionKind kind, bool leaping, float stride)
    {
        if (kind == CompanionKind.Gecko) { Gecko(pixels, width, height, stride, false, stride * 6); return; }
        Span<byte> parts = stackalloc byte[width * height];
        parts.Clear();
        pixels[..(width * height)].Clear();
        var p = new PixelPainter(pixels, parts, width, height, width / (float)CompanionArt.Width);
        const byte far = 1, tail = 2, body = 3, near = 4, ear = 5, head = 6;
        var coat = kind switch { CompanionKind.Cat => Fur, CompanionKind.Fox => Orange, _ => Rust };
        var sock = kind switch { CompanionKind.Cat => Cream, _ => Brown };
        var limb = kind == CompanionKind.RedPanda ? Brown : coat;
        float phase = stride * 7, swing = leaping ? 1 : MathF.Sin(phase), bob = leaping ? -0.6f : MathF.Abs(MathF.Cos(phase)) * 0.35f;

        Leg(p, far, limb.Shadow, 8.2f, -swing, leaping, true);
        Leg(p, far, limb.Shadow, 15.4f, swing, leaping, false);
        if (kind == CompanionKind.Cat)
        {
            p.Curve(tail, Fur, 16.4f, 14.6f + bob, 19.4f, 13 + bob, 18.6f + swing * 0.5f, 8 + bob, 1, 0.8f);
            p.Curve(0, Stripe, 18.9f, 10.8f + bob, 18.9f, 9.4f + bob, 18.6f + swing * 0.5f, 8 + bob, 0.9f, 0.9f, tail);
        }
        else
        {
            p.Curve(tail, coat, 15.8f, 14.4f + bob, 18.4f, 13.6f + bob, 18.4f, 10.4f + bob + swing * 0.4f, 1.3f, 1.7f);
            if (kind == CompanionKind.Fox) p.Ellipse(0, Cream, 18.4f, 9.4f + bob + swing * 0.4f, 1.8f, 1.5f, 0, tail);
            else for (int i = 0; i < 3; i++) p.Curve(0, Honey, 16.2f, 14 - i * 1.6f + bob, 18, 13.4f - i * 1.6f + bob, 20, 13.8f - i * 1.6f + bob, 0.4f, 0.4f, tail);
        }
        p.Ellipse(body, coat, 12, 15.6f + bob, 5.8f, 3.1f, leaping ? 0.16f : 0);
        if (kind == CompanionKind.Cat)
            for (int i = 0; i < 4; i++) p.Curve(0, Stripe, 9.4f + i * 1.8f, 12.4f + bob, 9.9f + i * 1.8f, 13.8f + bob, 9.6f + i * 1.8f, 15.4f + bob, 0.42f, 0.12f, body);
        else if (kind == CompanionKind.Fox) p.Ellipse(0, Cream, 8.6f, 17.2f + bob, 2.6f, 1.5f, 0, body);
        else p.Ellipse(0, Brown, 11.5f, 18 + bob, 5, 1.2f, 0, body);
        Leg(p, near, limb, 9.4f, swing, leaping, true);
        Leg(p, near, limb, 16.2f, -swing, leaping, false);
        Paw(p, near, sock, 9.4f, swing, leaping, true);
        Paw(p, near, sock, 16.2f, -swing, leaping, false);

        float y = bob * 0.6f - (leaping ? 0.5f : 0);
        for (int s = -1; s <= 1; s += 2)
        {
            if (kind == CompanionKind.RedPanda)
            {
                p.Ellipse(ear, Cream, 5 + s * 3.2f, 9.6f + y, 1.5f, 1.5f);
                p.Ellipse(0, Brown, 5 + s * 3.1f, 9.9f + y, 0.8f, 0.8f, 0, ear);
            }
            else
            {
                p.Triangle(ear, coat, 5 + s * 1, 9.8f + y, 5 + s * 3.8f, 7.2f + y, 5 + s * 4, 11.4f + y);
                p.Triangle(0, kind == CompanionKind.Cat ? 0xFFF4B7BE : Brown.Mid, 5 + s * 2, 9.8f + y, 5 + s * 3.5f, 8.3f + y, 5 + s * 3.6f, 10.8f + y, ear);
            }
        }
        p.Ellipse(head, coat, 5, 12.8f + y, 4.2f, 3.3f);
        if (kind == CompanionKind.Cat)
        {
            p.Curve(0, Stripe, 5, 9.4f + y, 5, 10.2f + y, 5, 11 + y, 0.38f, 0.12f, head);
            for (int s = -1; s <= 1; s += 2) p.Ellipse(0, Cream, 5 + s * 0.95f, 14.4f + y, 1.45f, 1.15f, 0, head);
        }
        else
        {
            for (int s = -1; s <= 1; s += 2) p.Ellipse(0, Cream, 5 + s * 2.6f, 14.2f + y, 1.6f, 1.5f, s * 0.4f, head);
            p.Ellipse(0, Cream, 5, 15 + y, 1.7f, 1.1f, 0, head);
            if (kind == CompanionKind.RedPanda) for (int s = -1; s <= 1; s += 2) p.Ellipse(0, Cream, 5 + s * 2, 11.2f + y, 0.9f, 0.5f, s * 0.3f, head);
        }
        uint iris = kind switch { CompanionKind.Cat => 0xFFB9CF6A, CompanionKind.Fox => 0xFFE9B44C, _ => 0xFF7A4A30 };
        for (int s = -1; s <= 1; s += 2)
        {
            p.Ellipse(0, Ink, 5 + s * 1.9f, 12.7f + y, 0.75f, 0.9f, 0, head);
            p.Ellipse(0, iris, 5 + s * 1.9f, 12.9f + y, 0.5f, 0.6f, 0, head);
            p.Ellipse(0, Ink, 5 + s * 1.9f, 12.8f + y, 0.3f, 0.6f, 0, head);
        }
        p.Ellipse(0, kind == CompanionKind.Cat ? 0xFFE59BA6 : Ink, 5, 14 + y, 0.55f, 0.4f, 0, head);
        p.SeparateParts();
        p.Outline(Ink);

        static void Leg(PixelPainter p, byte part, in Tones tones, float hip, float swing, bool leaping, bool front)
        {
            float foot = leaping ? hip + (front ? -2.6f : 2.6f) : hip + swing * 1.5f, down = leaping ? 19.4f : 20.6f - Math.Max(0, -swing) * 0.5f;
            p.Curve(part, tones, hip, 16.6f, hip + (front ? -0.3f : 0.5f), 18.6f, foot, down, 1.15f, 0.9f);
        }

        static void Paw(PixelPainter p, byte part, in Tones tones, float hip, float swing, bool leaping, bool front)
        {
            float foot = leaping ? hip + (front ? -2.8f : 2.8f) : hip + swing * 1.5f, down = leaping ? 19.5f : 20.7f - Math.Max(0, -swing) * 0.5f;
            p.Ellipse(part, tones, foot - 0.3f, down, 1.15f, 0.75f);
        }
    }

    public static void Gecko(Span<uint> pixels, int width, int height, float stride, bool blink, float clock)
    {
        Span<byte> parts = stackalloc byte[width * height];
        parts.Clear();
        pixels[..(width * height)].Clear();
        var p = new PixelPainter(pixels, parts, width, height, width / (float)CompanionArt.Width);
        const byte far = 1, tail = 2, body = 3, near = 4, head = 5;
        float swing = MathF.Sin(stride * 8) * (stride > 0 ? 1 : 0), curl = MathF.Sin(clock * 0.25f) * 0.5f;
        for (int i = 0; i < 2; i++)
        {
            float hip = 7.4f + i * 6, step = i == 0 ? -swing : swing;
            p.Curve(far, Sand.Shadow, hip, 18.4f, hip - 1, 19.2f, hip - 1.2f + step * 1.2f, 20.8f, 0.8f, 0.6f);
        }
        p.Curve(tail, Sand, 14, 18, 20, 20 + curl * 0.6f, 18.6f + curl, 13.6f, 1.5f, 0.45f);
        for (int i = 0; i < 3; i++) p.Ellipse(0, 0xFFA56A3C, 16.2f + i * 1.1f, 18.4f - i * 1.4f, 0.55f, 0.5f, 0, tail);
        p.Ellipse(body, Sand, 10.4f, 17.8f, 5.6f, 2.1f);
        p.Ellipse(0, Cream, 10, 19.4f, 4.8f, 0.9f, 0, body);
        foreach (var (x, y) in (ReadOnlySpan<(float, float)>)[(8, 16.8f), (9.8f, 17.6f), (11.2f, 16.6f), (12.8f, 17.6f), (14.2f, 17), (7.4f, 18)]) p.Ellipse(0, 0xFFA56A3C, x, y, 0.5f, 0.42f, 0, body);
        for (int i = 0; i < 2; i++)
        {
            float hip = 7.8f + i * 6.2f, step = i == 0 ? swing : -swing, foot = hip - 0.6f + step * 1.3f;
            p.Curve(near, Sand, hip, 18.4f, hip + 0.8f, 19.4f, foot, 20.8f, 0.95f, 0.7f);
            for (int toe = -1; toe <= 1; toe++) p.Ellipse(near, Sand.High, foot - 0.2f + toe * 0.75f, 21.1f, 0.45f, 0.4f); // sticky toes
        }
        p.Ellipse(head, Sand, 4.6f, 16.2f, 3.5f, 2.5f);
        p.Ellipse(0, Cream, 4.2f, 17.9f, 2.8f, 0.8f, 0, head);
        p.Ellipse(0, 0xFFA56A3C, 6.6f, 15, 0.5f, 0.4f, 0, head);
        for (int s = -1; s <= 1; s += 2)
        {
            float x = 4.4f + s * 1.5f;
            if (blink) { p.Curve(0, Ink, x - 0.7f, 15.6f, x, 16.2f, x + 0.7f, 15.6f, 0.14f, 0.14f, head); continue; }
            p.Ellipse(0, Ink, x, 15.6f, 0.95f, 1, 0, head);
            p.Ellipse(0, 0xFF8FC46A, x, 15.7f, 0.7f, 0.75f, 0, head);
            p.Ellipse(0, Ink, x, 15.6f, 0.28f, 0.8f, 0, head);
        }
        p.Curve(0, Ink, 2.2f, 17.2f, 4.2f, 18, 6.4f, 17, 0.1f, 0.1f, head);
        p.SeparateParts();
        p.Outline(Ink);
    }
}
