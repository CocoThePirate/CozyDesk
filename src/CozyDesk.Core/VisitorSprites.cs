namespace CozyDesk.Core;

/// <summary>
/// The small animals, placed pixel by pixel on the same 20-wide grid and with the same flat colours as
/// <see cref="CompanionArt"/>, so everything on screen looks drawn by one hand. Two frames each.
/// </summary>
public static class VisitorSprites
{
    public const int Width = 20, Height = 16;

    static readonly string[][] Songbird =
    [
        [
            "......KK",
            ".....KBBK",
            ".....KBBBK.KKK",
            "......KBBKKAAAK",
            "KKK...KBBBAAEAKK",
            "KAAKKKKBBBAAAAOOK",
            "KAAAAAAABBAAAAKK",
            ".KKAAAAAACCCCAK",
            "...KKAACCCCCKK",
            ".....KKKKKKK",
            "", "", "",
        ],
        [
            "", "",
            "...........KKK",
            "..........KAAAK",
            "KKK....KKKAAEAKK",
            "KAAKKKKAAAAAAAOOK",
            "KAAAABBBBAAAAAKK",
            ".KKABBBBBCCCCAK",
            "...KBBBBCCCCKK",
            "...KBBBKKKKK",
            "....KBBK",
            ".....KK",
            "",
        ],
    ];

    static readonly string[][] Goose =
    [
        [
            "....KKK",
            "....KBBK",
            "....KBBBK",
            ".....KBBBK....KKK",
            ".KK...KBBBKK.KNNNK",
            "KAAKKKKBBBAAKKNCNNKK",
            "KAAAAAABBBAAANNKNNNK",
            ".KKAACCCCAAACNNKKKK",
            "...KKCCCCCKKKKK",
            ".....KKKKK",
            "", "", "",
        ],
        [
            "", "", "",
            "..............KKK",
            ".KK..KKKKKKK.KNNNK",
            "KAAKKAAAAAAAKKNCNNKK",
            "KAAAABBBBAAAANNKNNNK",
            ".KKAABBBBBAACNNKKKK",
            "...KKBBBBCKKKKK",
            "....KBBBKK",
            "...KBBBK",
            "...KBBK",
            "...KKK",
        ],
    ];

    static readonly string[][] Butterfly =
    [
        [
            ".KKK...K.K...KKK",
            "KAAAK...K...KAAAK",
            "KACAAK.KNK.KAACAK",
            "KAAAAAKKNKKAAAAAK",
            ".KAAAAAKNKAAAAAK",
            "..KKAAAKNKAAAKK",
            ".KBBBBAKNKABBBBK",
            ".KBCBBKKNKKBBCBK",
            "..KBBK.KNK.KBBK",
            "...KK...K...KK",
        ],
        [
            "....KK.K.K.KK",
            "...KAAK.K.KAAK",
            "...KCAAKNKAACK",
            "...KAAAKNKAAAK",
            "....KAAKNKAAK",
            "....KBAKNKABK",
            "...KBBAKNKABBK",
            "...KCBKKNKKBCK",
            "....KK.KNK.KK",
            "........K",
        ],
    ];

    static readonly string[][] Bee =
    [
        [
            "....KKK.KKK",
            "...KGGGKGGGK",
            "...KGGGKGGGK..K.K",
            "....KGGGKGGK.K.K",
            "....KKKKKKKKKKK",
            "...KANNAANNAAAAK",
            ".KKAANNAANNAAEAAK",
            "KNNAANNAANNAAAAAK",
            ".KKAANNAANNAAAPK",
            "...KANNAANNAAAK",
            "....KKKKKKKKKK",
        ],
        [
            "", "",
            "...KKKKKKKK...K.K",
            "..KGGGGKGGGK.K.K",
            "...KKKKKKKKKKKK",
            "...KANNAANNAAAAK",
            ".KKAANNAANNAAEAAK",
            "KNNAANNAANNAAAAAK",
            ".KKAANNAANNAAAPK",
            "...KANNAANNAAAK",
            "....KKKKKKKKKK",
        ],
    ];

    static readonly string[][] Dragonfly =
    [
        [
            "......KKK.KKK",
            "......KGGKKGGK",
            "......KGGGKGGK",
            ".......KGGKGGK.KKK",
            "KKKKKKKKKGKKGKKAAAK",
            "KABAABAABAAAAAAAAEAK",
            "KKKKKKKKKAAAAAKAAAK",
            ".........KKKKK.KKK",
            "",
        ],
        [
            "", "",
            "....KKKKKKKKKK",
            "...KGGGGGKGGGGKKKK",
            "KKKKKKKKKKKKKKKAAAK",
            "KABAABAABAAAAAAAAEAK",
            "KKKKKKKKKAAAAAKAAAK",
            ".........KKKKK.KKK",
            "",
        ],
    ];

    static readonly string[][] Bat =
    [
        [
            "K.................K",
            "KK.....K...K.....KK",
            "KAK....KAKAK....KAK",
            "KAAK...KAAAK...KAAK",
            "KABAKKKAEAEAKKKABAK",
            ".KABAAAAAPAAAAABAK",
            "..KABKAAAAAAAKBAK",
            "...KK.KAABAAK.KK",
            ".......KKKKK",
            "",
        ],
        [
            "",
            ".......K...K",
            ".......KAKAK",
            "..KKK..KAAAK..KKK",
            ".KAABKKAEAEAKKBAAK",
            "KAABAAAAAPAAAAABAAK",
            "KABKKAAAAAAAAAKKBAK",
            "KAK..KKAABAAKK..KAK",
            "KK.....KKKKK.....KK",
            "K.................K",
        ],
    ];

    static readonly string[][] Penguin =
    [
        [
            "....KKKKK",
            "...KAAAAAK",
            "..KAAAACCCK",
            "..KAAAAECCKK",
            "..KAAAACCOOOK",
            "..KRRRRRRKKK",
            ".KAARRRCCCK",
            "KAAAACCCCCK",
            "KAKAACCCCCK",
            "KKKAACCCCCK",
            "..KAACCCCCK",
            "..KAAACCCK",
            "...KOOKOOK",
            "....KK.KK",
        ],
        [
            ".....KKKKK",
            "....KAAAAAK",
            "...KAAAACCCK",
            "...KAAAAECCKK",
            "...KAAAACCOOOK",
            "..KRRRRRRKKK",
            "..KAARRRCCCK",
            ".KAAAACCCCCK",
            ".KAKAACCCCCK",
            "..KKAACCCCCK",
            "..KAACCCCCK",
            "..KAAACCCKKK",
            "..KOOKKKOOOK",
            "...KK...KKK",
        ],
    ];

    static readonly string[][] Bunny =
    [
        [
            ".........KK.KK",
            "........KAAKAPK",
            "........KAAKAPK",
            ".........KAAKAPK",
            ".........KAAAAAK",
            "...KKKKKKAAAEAAK",
            "..KAAAAAAAAAAAPK",
            ".KAAAAAAAAAAAKK",
            "KCKAABAAAAAAK",
            "KCCKABBAAAAAK",
            ".KKAAAABKAAAK",
            "..KKKKKKKKKK",
        ],
        [
            ".......KK.KK",
            "......KAAKAPK",
            ".......KAAKAPK",
            "........KKAAAAAK",
            "...KKKKKKAAAEAAK",
            ".KKAAAAAAAAAAAPK",
            "KCCAAAAAAAAAAKK",
            "KCKAABAAAAAAAK",
            ".KAABBKKKKAAKAK",
            "KAAAK.....KAAKAK",
            "KKKK.......KK.KK",
            "",
        ],
    ];

    static readonly string[][] Duckling =
    [
        [
            ".........KK",
            ".......KKAAKK",
            ".......KAAAAK",
            ".......KAAEAKKK",
            ".......KAAAAOOOK",
            "KK.....KAAAPKKK",
            "KAKKKKKKAAAK",
            "KAAAAAAAAAAAK",
            "KAABBBBAAAAAK",
            ".KAABBAAAAAK",
            "..KAAAAAAAK",
            "...KKOKKOK",
            "...KOOKOOK",
        ],
        [
            ".........KK",
            ".......KKAAKK",
            ".......KAAAAK",
            ".......KAAEAKKK",
            ".......KAAAAOOOK",
            "KK.....KAAAPKKK",
            "KAKKKKKKAAAK",
            "KAAAAAAAAAAAK",
            "KAABBBBAAAAAK",
            ".KAABBAAAAAK",
            "..KAAAAAAAK",
            "..KOKKKKOOK",
            ".KOOK...KKK",
        ],
    ];

    static readonly string[][] Squirrel =
    [
        [
            "..KKKK",
            ".KAAAAK",
            "KAABBAAK....K.K",
            "KABKKBAK...KAKAK",
            "KABK.KK...KAAAAAK",
            "KAABK.....KAAAEAK",
            ".KAABK..KKAAAAAAPK",
            ".KAABKKKAAAAACCKKKK",
            "..KAAAAAAAAAAAAKNNK",
            "...KAABAAAAACCKKNNK",
            "...KAABBAAACCK..KK",
            "....KAABBKKAAK",
            "....KKKKKKKKKK",
        ],
        [
            ".KKKK",
            "KAAAAK......K.K",
            "KABBAAK....KAKAK",
            "KABKKAK...KAAAAAK",
            "KABK.K....KAAAEAK",
            ".KABK..KKKAAAAAAPK",
            ".KAABKKAAAAAACCKKKK",
            "..KAAAAAAAAAAAAKNNK",
            "...KAABAAAAACCKKNNK",
            "..KAABBKKKAAACK.KK",
            ".KAAKK....KKAAAK",
            ".KKK........KKK",
            "",
        ],
    ];

    static readonly string[][] Hedgehog =
    [
        [
            "....K.K.K.K",
            "..KKBKBKBKBKK",
            ".KBABABABABABK",
            "KBABABABABABAKKK",
            "KABABABABABKCCCCK",
            "KBABABABABAKCCECCKK",
            "KABABABABABKCCCCCNNK",
            ".KBABABABABKCPCCCKK",
            "..KKCCKKKKCCKKKK",
            "...KKK....KKK",
        ],
        [
            "...K.K.K.K",
            "..KKBKBKBKBKK",
            ".KBABABABABABK",
            "KBABABABABABAKKK",
            "KABABABABABKCCCCK",
            "KBABABABABAKCCECCKK",
            "KABABABABABKCCCCCNNK",
            ".KBABABABABKCPCCCKK",
            "..KKKCCKKCCKKKKK",
            "....KKK..KKK",
        ],
    ];

    static readonly string[][] Snail =
    [
        [
            ".............K..K",
            "....KKKKK....K..K",
            "..KKAAAAAKK..K..K",
            ".KAABBBBAAAK.KKKK",
            ".KABAAAABAAKKCCCCK",
            "KAABABBABAAKCCCCCK",
            "KAABABAABAAKCCCCCK",
            "KAAABAAAAAAKCCCCK",
            ".KAAABBBAAKCCCCCK",
            "KKKAAAAAAKCCCCCK",
            "KCCKKKKKKCCCCCK",
            ".KKKKKKKKKKKKK",
        ],
        [
            "..............K..K",
            "....KKKKK.....K..K",
            "..KKAAAAAKK...K..K",
            ".KAABBBBAAAK..KKKK",
            ".KABAAAABAAK.KCCCCK",
            "KAABABBABAAKKCCCCCK",
            "KAABABAABAAKCCCCCCK",
            "KAAABAAAAAAKCCCCCK",
            ".KAAABBBAAKCCCCCCK",
            "KKKAAAAAAKCCCCCCK",
            "KCCKKKKKKCCCCCCK",
            ".KKKKKKKKKKKKKK",
        ],
    ];

    static readonly string[][] Froglet =
    [
        [
            ".........KKK",
            "........KAAAK",
            "...KKKKKACEAK",
            "..KAAAAAAAAAAK",
            ".KAAAAAAAAAAAK",
            "KABBAAAAANNNNK",
            "KABBBAACCCCCK",
            "KAABBKCCCCCK",
            ".KAAAAKKAAK",
            ".KKKKKKKKKK",
        ],
        [
            "............KKK",
            "...........KAAAK",
            "......KKKKKACEAK",
            "....KKAAAAAAAAAAK",
            "...KAAAAAAAANNNNK",
            "..KBBAAAACCCCCKK",
            ".KBBKKCCCCCKAAK",
            "KBBK.KKKKKK.KAAK",
            "KAAK.........KK",
            ".KAAK",
            "..KK",
            "",
        ],
    ];

    static string[][] Rows(Animal kind) => kind switch
    {
        Animal.Songbird => Songbird, Animal.Goose => Goose, Animal.Butterfly => Butterfly, Animal.Bee => Bee, Animal.Dragonfly => Dragonfly, Animal.Bat => Bat,
        Animal.Penguin => Penguin, Animal.Bunny => Bunny, Animal.Duckling => Duckling, Animal.Squirrel => Squirrel, Animal.Hedgehog => Hedgehog, Animal.Snail => Snail,
        _ => Froglet,
    };

    /// <summary>Draws one of the four animation steps; each of the two pictures is held for two of them.</summary>
    public static void Compose(Span<uint> pixels, Animal kind, int tint, int frame)
    {
        pixels[..(Width * Height)].Clear();
        var rows = Rows(kind)[frame / 2 & 1];
        // Walkers stand on the bottom edge; flyers sit in the middle.
        int top = VisitorArt.Flies(kind) ? (Height - rows.Length) / 2 : Height - rows.Length;
        for (int y = 0; y < rows.Length; y++)
            for (int x = 0; x < rows[y].Length; x++)
                if (Colour(rows[y][x], kind, tint % VisitorArt.Tints) is var c and not 0) pixels[(y + top) * Width + x] = c;
    }

    static uint Colour(char c, Animal kind, int tint) => c switch
    {
        'K' => 0xFF3B2A2E,
        'E' => 0xFF2A1E22,
        'C' => kind is Animal.Hedgehog or Animal.Snail ? 0xFFE3C9A3 : 0xFFFFF6E9,
        'P' => 0xFFF2A7B0,
        'O' => 0xFFF0A63A,
        'G' => 0xFFD5EAF4,
        'R' => 0xFFCB4438,
        'N' => kind switch { Animal.Bee => 0xFF4A3540, Animal.Goose => 0xFF3A333C, Animal.Squirrel => 0xFF7A4B32, Animal.Froglet => 0xFF3E6A30, _ => 0xFF3B2A2E },
        'A' or 'B' => Coat(kind, tint, c == 'B'),
        _ => 0,
    };

    static uint Coat(Animal kind, int tint, bool shade) => (kind, tint) switch
    {
        (Animal.Songbird, 0) => shade ? 0xFFA8322C : 0xFFD9503F,
        (Animal.Songbird, 1) => shade ? 0xFF3F6C9E : 0xFF5E95CC,
        (Animal.Songbird, _) => shade ? 0xFFD6A32A : 0xFFF6CF55,
        (Animal.Goose, _) => shade ? 0xFF6B4A38 : 0xFF97704F,
        (Animal.Butterfly, 0) => shade ? 0xFFD9742A : 0xFFF29A40,
        (Animal.Butterfly, 1) => shade ? 0xFFD9779D : 0xFFF2A0BE,
        (Animal.Butterfly, _) => shade ? 0xFF4F7DC4 : 0xFF7AA5E4,
        (Animal.Bee, _) => 0xFFF6CF55,
        (Animal.Dragonfly, 0) => shade ? 0xFF2E7F86 : 0xFF52B0B0,
        (Animal.Dragonfly, 1) => shade ? 0xFF3F6C9E : 0xFF5E95CC,
        (Animal.Dragonfly, _) => shade ? 0xFFA8322C : 0xFFD9503F,
        (Animal.Bat, _) => shade ? 0xFF4B4364 : 0xFF6E6390,
        (Animal.Penguin, _) => 0xFF4F566D,
        (Animal.Bunny, 0) => shade ? 0xFFD9C9BD : 0xFFF8EFE4,
        (Animal.Bunny, 1) => shade ? 0xFFAD8D69 : 0xFFD3B48D,
        (Animal.Bunny, _) => shade ? 0xFF85889A : 0xFFABAEBB,
        (Animal.Duckling, _) => shade ? 0xFFE3B436 : 0xFFFBD75F,
        (Animal.Squirrel, _) => shade ? 0xFFE39A62 : 0xFFC86B35,
        (Animal.Hedgehog, _) => shade ? 0xFF6B4A38 : 0xFF97704F,
        (Animal.Snail, 0) => shade ? 0xFF9A4A24 : 0xFFD07A42,
        (Animal.Snail, 1) => shade ? 0xFFC9688E : 0xFFF2A0BE,
        (Animal.Snail, _) => shade ? 0xFF3F6C9E : 0xFF6FA3D6,
        _ => shade ? 0xFF5C9040 : 0xFF7DB356,
    };
}
