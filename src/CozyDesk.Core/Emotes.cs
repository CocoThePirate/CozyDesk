namespace CozyDesk.Core;

public enum Emote : byte { None, Heart, Note, Flake, Surprise, Mug, Letter, Wave }

/// <summary>Little speech bubbles with a picture instead of words.</summary>
public static class EmoteArt
{
    /// <summary>In art pixels. The tail points down at whoever is speaking.</summary>
    public const int Width = 13, Height = 13;

    static readonly string[] Bubble =
    [
        "..KKKKKKKKK..",
        ".KWWWWWWWWWK.",
        "KWWWWWWWWWWWK",
        "KWWWWWWWWWWWK",
        "KWWWWWWWWWWWK",
        "KWWWWWWWWWWWK",
        "KWWWWWWWWWWWK",
        "KWWWWWWWWWWWK",
        "KWWWWWWWWWWWK",
        ".KWWWWWWWWWK.",
        "..KKKWWKKKK..",
        "....KWK......",
        "....KK.......",
    ];

    static string[] Icon(Emote emote) => emote switch
    {
        Emote.Heart => [".RR.RR.", "RRRRRRR", "RRRRRRR", ".RRRRR.", "..RRR..", "...R..."],
        Emote.Note => ["..BBBBB", "..B...B", "..B...B", "..B...B", "BBB.BBB", "BBB.BBB"],
        Emote.Flake => ["...C...", ".C.C.C.", "..CCC..", "CCCCCCC", "..CCC..", ".C.C.C.", "...C..."],
        Emote.Surprise => ["...O...", "..OOO..", "..OOO..", "...O...", "...O...", ".......", "...O..."],
        Emote.Mug => ["..G.G..", ".G.G...", "NNNNN..", "NNNNNNN", "NNNNN.N", "NNNNNNN", ".NNN..."],
        Emote.Letter => ["NNNNNNN", "NN...NN", "N.N.N.N", "N..N..N", "N.....N", "NNNNNNN"],
        _ => [".Y.Y.Y.", ".Y.Y.Y.", "YY.Y.Y.", "YYYYYY.", ".YYYYY.", "..YYY.."], // a paw, waving hello
    };

    /// <param name="age">Seconds since it appeared: it pops up, then bobs a little.</param>
    public static void Compose(Span<uint> px, Emote emote, float age)
    {
        px[..(Width * Height)].Clear();
        if (emote == Emote.None) return;
        bool small = age < 0.09f;
        for (int y = 0; y < Height; y++)
            for (int x = 0; x < Width; x++)
            {
                if (small && (x < 3 || x > 9 || y < 5)) continue;
                px[y * Width + x] = Bubble[y][x] switch { 'K' => 0xFF3B2A2E, 'W' => 0xFFFFF9F0, _ => 0 };
            }
        if (small) return;
        var icon = Icon(emote);
        int left = (Width - icon[0].Length) / 2, top = 1 + (9 - icon.Length) / 2 - ((int)(age * 2.5f) & 1);
        for (int y = 0; y < icon.Length; y++)
            for (int x = 0; x < icon[y].Length; x++)
            {
                uint c = icon[y][x] switch { 'R' => 0xFFE8546A, 'B' => 0xFF5B6FB5, 'C' => 0xFF6FA3D6, 'O' => 0xFFE0762F, 'N' => 0xFF7A4B32, 'G' => 0xFFB9B2AA, 'Y' => 0xFFD99A4E, _ => 0u };
                if (c != 0 && top + y > 0) px[(top + y) * Width + left + x] = c;
            }
    }
}
