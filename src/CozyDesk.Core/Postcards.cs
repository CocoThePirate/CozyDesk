namespace CozyDesk.Core;

/// <summary>A tiny present a visiting pet carries. The last few are souvenirs, brought home from the weather where it stayed.</summary>
/// The last two are for the scrapbook's milestones.
public enum Gift : byte { None, Coffee, Clover, Flower, Umbrella, Snowflake, Blossom, Leaf, Raindrop, Firefly, Snowball, Paw }

/// <summary>What a visiting pet brings: a short note and a gift. Both can be left out.</summary>
public readonly record struct Postcard(string Note, Gift Gift)
{
    public const int MaxNote = 60;
    /// <summary>The note, never null: a postcard nobody wrote has no note.</summary>
    public string Text => Note ?? "";
    public bool IsEmpty => Text.Length == 0 && Gift == Gift.None;

    /// <summary>One line of plain letters the pixel font can draw, at most <see cref="MaxNote"/> long.</summary>
    public static string Clean(string? note)
    {
        var kept = new System.Text.StringBuilder();
        foreach (char c in (note ?? "").Trim())
        {
            if (kept.Length >= MaxNote) break;
            if (char.IsControl(c) || char.IsSurrogate(c)) continue; // line breaks, emoji halves
            kept.Append(PixelFont.Fold(c));
        }
        return kept.ToString().Trim();
    }

    /// <summary>What a pet brings back from a friend, going by the weather there.</summary>
    public static Gift Souvenir(Weather weather) => weather switch
    {
        Weather.Snow => Gift.Snowflake, Weather.Sakura => Gift.Blossom, Weather.Autumn => Gift.Leaf, Weather.Rain => Gift.Raindrop, _ => Gift.Firefly,
    };

    public static bool IsChoosable(Gift g) => g is Gift.None or Gift.Coffee or Gift.Clover or Gift.Flower or Gift.Umbrella;
}

/// <summary>The gifts as 9 by 9 pictures, and the postcard bubble they arrive in.</summary>
public static class PostcardArt
{
    public const int GiftSize = 9;
    /// <summary>The widest a line of the note may be, in art pixels.</summary>
    public const int TextWidth = 100;

    static string[] Shape(Gift g) => g switch
    {
        Gift.Coffee => ["..G..G...", ".G..G....", "..G..G...", "KKKKKKK..", "KBBBBBKKK", "KWWWWWK.K", "KWWWWWKKK", "KWWWWWK..", ".KKKKK..."],
        Gift.Clover => ["..LL.LL..", ".LLLLLLL.", ".LLLDLLL.", "..LDDDL..", ".LLLDLLL.", ".LLLLLLL.", "..LL.LL..", "....D....", "...D....."],
        Gift.Flower => ["...P.P...", "..PPPPP..", ".PPYYYPP.", "..PYYYP..", ".PPYYYPP.", "..PPPPP..", "...PLP...", "LL..L....", ".LLLL...."],
        Gift.Umbrella => ["....K....", "..RRRRR..", ".RRRRRRR.", "RRRRRRRRR", "R.R.K.R.R", "....K....", "....K....", "..K.K....", "...K....."],
        Gift.Snowflake => ["....C....", ".C..C..C.", "..C.C.C..", "...CCC...", "CCCCCCCCC", "...CCC...", "..C.C.C..", ".C..C..C.", "....C...."],
        Gift.Blossom => ["...QQQ...", "QQ.QQQ.QQ", "QQQQYQQQQ", ".QQYYYQQ.", "..QQYQQ..", ".QQQQQQQ.", "QQQ...QQQ", "QQ.....QQ", "........."],
        Gift.Leaf => ["....O....", "...OOO...", "..OOOOO..", ".OOONOOO.", "OOOONOOOO", ".OOONOOO.", "..OONOO..", "....N....", "....N...."],
        Gift.Raindrop => ["....U....", "....U....", "...UUU...", "..UUUUU..", ".UUWUUUU.", ".UWUUUUU.", ".UUUUUUU.", "..UUUUU..", "...UUU..."],
        Gift.Firefly => ["..KKKKK..", "...KKK...", "..K...K..", ".K..Y..K.", ".K.YYY.K.", ".K..Y..K.", ".K.Y...K.", ".K.....K.", "..KKKKK.."],
        Gift.Snowball => ["...CCC...", ".CWWWWWC.", ".WWWWWWW.", "CWWWWWWSC", "CWWWWWSSC", "CWWWWSSSC", ".WWWSSSW.", ".CSSSSSC.", "...CCC..."],
        Gift.Paw => [".N.....N.", "NNN...NNN", ".N.N.N.N.", "..NNN.NN.", "...N.....", "..NNNNN..", ".NNNNNNN.", ".NNNNNNN.", "..NN.NN.."],
        _ => [],
    };

    static uint Colour(char c) => c switch
    {
        'K' => 0xFF3B2A2E, 'W' => 0xFFFFF9F0, 'B' => 0xFF7A4B32, 'G' => 0xFFB9B2AA, 'L' => 0xFF5DAA4F, 'D' => 0xFF3E7D3A,
        'P' => 0xFFE8708C, 'Q' => 0xFFF6B7C8, 'Y' => 0xFFF2C744, 'R' => 0xFFD9474B, 'C' => 0xFF6FA3D6, 'O' => 0xFFE58A2E, 'N' => 0xFF8A5A33,
        'U' => 0xFF5B9BE0, 'S' => 0xFFC9D6E6, _ => 0,
    };

    /// <summary>Draws a gift with its top-left at a point.</summary>
    public static void DrawGift(Span<uint> px, int stride, int rows, int left, int top, Gift gift)
    {
        var shape = Shape(gift);
        for (int y = 0; y < shape.Length; y++)
            for (int x = 0; x < shape[y].Length; x++)
            {
                uint c = Colour(shape[y][x]);
                int py = top + y, px_ = left + x;
                if (c != 0 && py >= 0 && py < rows && px_ >= 0 && px_ < stride) px[py * stride + px_] = c;
            }
    }

    /// <summary>
    /// A speech bubble with the gift on the left and the note beside it, wrapped onto up to four lines, with the tail
    /// pointing down at the pet. Its size depends on what is in it.
    /// </summary>
    /// <param name="age">Seconds since it appeared: it pops up, then the gift bobs a little.</param>
    public static uint[] Compose(Postcard card, string from, float age, out int width, out int height)
    {
        var lines = card.Text.Length == 0 ? [] : PixelFont.Wrap(card.Text, TextWidth);
        if (lines.Count > 4) lines = lines[..4];
        if (from.Length > 0) lines.Insert(0, from.Length > 18 ? from[..18] : from);
        int text = lines.Count == 0 ? 0 : lines.Max(l => PixelFont.Measure(l));
        bool gift = card.Gift != Gift.None;
        int inner = (gift ? GiftSize : 0) + (gift && text > 0 ? 4 : 0) + text;
        width = Math.Max(15, inner + 8);
        int body = Math.Max(gift ? GiftSize : 0, lines.Count * PixelFont.LineHeight - 1) + 8;
        height = body + 3;
        var px = new uint[width * height];
        bool small = age < 0.09f;
        const uint ink = 0xFF3B2A2E, paper = 0xFFFFF9F0, accent = 0xFFB0623A;
        for (int y = 0; y < body; y++)
            for (int x = 0; x < width; x++)
            {
                bool l = x == 0, r = x == width - 1, t = y == 0, b = y == body - 1;
                if ((l || r) && (t || b)) continue; // rounded corners
                bool round = (x == 1 || x == width - 2) && (y == 1 || y == body - 2);
                px[y * width + x] = l || r || t || b || round ? ink : paper;
            }
        // The tail, a little left of the middle.
        int tail = width / 2 - 2;
        for (int x = tail; x < tail + 3; x++) px[(body - 1) * width + x] = paper;
        px[(body - 1) * width + tail - 1] = ink;
        px[(body - 1) * width + tail + 3] = ink;
        px[body * width + tail] = ink; px[body * width + tail + 1] = paper; px[body * width + tail + 2] = ink;
        px[(body + 1) * width + tail] = ink; px[(body + 1) * width + tail + 1] = ink;
        px[(body + 2) * width + tail] = ink;
        if (small) return px;

        int left = 4;
        if (gift)
        {
            int bob = (int)(age * 2.5f) & 1;
            DrawGift(px, width, height, left, (body - GiftSize) / 2 - bob, card.Gift);
            left += GiftSize + 4;
        }
        int top = (body - (lines.Count * PixelFont.LineHeight - 1)) / 2;
        for (int i = 0; i < lines.Count; i++)
            PixelFont.Draw(px, width, height, left, top + i * PixelFont.LineHeight, lines[i], from.Length > 0 && i == 0 ? accent : ink);
        return px;
    }
}
