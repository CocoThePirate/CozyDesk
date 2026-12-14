namespace CozyDesk.Core;

/// <summary>
/// A look and its companions as a short piece of text, such as <c>cozy://AQBQ…</c>, for pasting into a chat.
/// The bytes are packed by hand to stay short. Codes come from strangers, so everything read back is checked and limited.
/// Custom packs are left out, because the other person would not have them.
/// </summary>
public static class ShareCode
{
    public const string Prefix = "cozy://";
    const byte Format = 2;
    const int SceneBytes = 10;

    public static string Write(CozyConfig config)
    {
        var s = config.Scene;
        var pets = config.Companion.Pets.Where(p => Enum.TryParse<CompanionKind>(p.Id, out _)).Take(Troupe.Max).ToList();
        var f = config.Friends;
        var bytes = new List<byte>
        {
            Format,
            (byte)s.Weather, Byte(s.Opacity), Byte(s.FallSpeed * 20), Byte(s.RampSeconds * 10), Byte(s.Density), Byte(s.Size * 20), Byte(s.Wind + 100), Byte(s.Gust),
            (byte)((s.Accumulate ? 1 : 0) | (s.FairyLights ? 2 : 0) | (config.Companion.Visible ? 4 : 0) | (config.Companion.Detailed ? 8 : 0)),
            Byte(config.Companion.Size * 20),
            (byte)((f.Butterfly ? 1 : 0) | (f.Bee ? 2 : 0) | (f.Bird ? 4 : 0) | pets.Count << 4),
        };
        if (f.Any) bytes.AddRange([Byte(f.AreaX * 200), Byte(f.AreaY * 200), Byte(f.AreaSize * 200)]);
        foreach (var p in pets) bytes.AddRange([(byte)Enum.Parse<CompanionKind>(p.Id), Byte(p.Position * 250), Byte(p.Size * 20)]);
        bytes.Add(Check(bytes));
        return Prefix + Convert.ToBase64String([.. bytes]).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }

    /// <summary>
    /// Finds a code anywhere in some text and returns a copy of <paramref name="current"/> wearing it.
    /// Null when there is none, or it was cut short or mistyped.
    /// </summary>
    public static CozyConfig? Read(string text, CozyConfig current)
    {
        int at = text.IndexOf(Prefix, StringComparison.OrdinalIgnoreCase);
        if (at < 0 || text.Length > 100_000) return null;
        int end = at += Prefix.Length;
        while (end < text.Length && end - at < 200 && (char.IsAsciiLetterOrDigit(text[end]) || text[end] is '-' or '_')) end++;
        string code = text[at..end].Replace('-', '+').Replace('_', '/');
        byte[] b;
        try { b = Convert.FromBase64String(code.PadRight((code.Length + 3) / 4 * 4, '=')); }
        catch (FormatException) { return null; }
        if (b.Length < SceneBytes + 3 || b[0] is not (1 or Format) || Check(b.AsSpan(..^1)) != b[^1]) return null;

        var flags = b[9];
        bool any = (b[11] & 7) != 0;
        int pets = b[11] >> 4, next = 12 + (any ? 3 : 0), each = b[0] == 1 ? 2 : 3; // 1.6 had one size for everybody
        if (b.Length != next + pets * each + 1 || pets > Troupe.Max) return null;

        var config = CozyConfig.FromJson(current.ToJson()); // a deep copy
        config.Scene = new()
        {
            Weather = (Weather)b[1], Opacity = b[2], FallSpeed = b[3] / 20.0, RampSeconds = b[4] / 10.0, Density = b[5], Size = b[6] / 20.0,
            Wind = b[7] - 100, Gust = b[8], Accumulate = (flags & 1) != 0, FairyLights = (flags & 2) != 0,
        };
        config.LocalWeather.Enabled = false;
        (config.Companion.Visible, config.Companion.Detailed, config.Companion.Size) = ((flags & 4) != 0, (flags & 8) != 0, b[10] / 20.0);
        config.Friends = config.Friends with { Butterfly = (b[11] & 1) != 0, Bee = (b[11] & 2) != 0, Bird = (b[11] & 4) != 0 };
        if (any) config.Friends = config.Friends with { AreaX = b[12] / 200.0, AreaY = b[13] / 200.0, AreaSize = b[14] / 200.0 };
        if (pets > 0)
        {
            config.Companion.Pets.Clear();
            for (int i = 0; i < pets; i++)
            {
                int at_ = next + i * each;
                if (Enum.IsDefined((CompanionKind)b[at_]))
                    config.Companion.Pets.Add(new() { Id = ((CompanionKind)b[at_]).ToString(), Position = b[at_ + 1] / 250.0, Size = b[each == 3 ? at_ + 2 : 10] / 20.0 });
            }
        }
        return config.Sanitize();
    }

    static byte Byte(double v) => (byte)Math.Clamp(Math.Round(v), 0, 255);

    static byte Check(IEnumerable<byte> bytes) => Check(bytes.ToArray().AsSpan());

    /// <summary>CRC-8, which catches a lost or mistyped character.</summary>
    static byte Check(ReadOnlySpan<byte> bytes)
    {
        byte crc = 0x5A;
        foreach (byte b in bytes)
        {
            crc ^= b;
            for (int i = 0; i < 8; i++) crc = (byte)((crc & 0x80) != 0 ? crc << 1 ^ 0x07 : crc << 1);
        }
        return crc;
    }
}
