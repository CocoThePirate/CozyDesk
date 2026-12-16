using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace CozyDesk.Core;

/// <summary>A postcard or souvenir that came home, kept in the scrapbook.</summary>
public sealed record Keepsake
{
    public DateTime When { get; set; }
    public string From { get; set; } = "";
    public string Note { get; set; } = "";
    public Gift Gift { get; set; }
    /// <summary>Brought back by our own pet, rather than carried here by a friend's.</summary>
    public bool Souvenir { get; set; }
}

/// <summary>Snowball fights against one friend.</summary>
public sealed record FightRecord
{
    public string Friend { get; set; } = "";
    public int Wins { get; set; }
    public int Losses { get; set; }
}

/// <summary>The things worth counting. Nothing here leaves the computer.</summary>
public sealed record FunStats
{
    public long Snowflakes { get; set; }
    public long Petals { get; set; }
    public long Leaves { get; set; }
    public long Raindrops { get; set; }
    /// <summary>Caught on a nose or a paw.</summary>
    public long Caught { get; set; }
    public long SnowballsThrown { get; set; }
    public long FocusMinutes { get; set; }
    public long VisitsMade { get; set; }
    public long GuestsHosted { get; set; }
    /// <summary>How far each kind of companion has walked, in screen points.</summary>
    public Dictionary<string, double> Walked { get; set; } = [];
}

/// <summary>
/// The scrapbook: postcards and souvenirs, how many gifts of each kind, snowball fights, and fun counts, with a little
/// speech bubble when a count reaches a round number. Kept in its own file beside the settings, so resetting the
/// settings or sharing them leaves it alone, and saved now and then rather than whenever a number changes.
/// </summary>
public sealed record Scrapbook
{
    public const int MaxKeepsakes = 120;
    public int Version { get; set; } = 1;
    public List<Keepsake> Keepsakes { get; set; } = [];
    public Dictionary<Gift, int> Gifts { get; set; } = [];
    public List<FightRecord> Fights { get; set; } = [];
    public FunStats Stats { get; set; } = new();

    /// <summary>Changes since the last save.</summary>
    [JsonIgnore] public bool Dirty { get; private set; }
    /// <summary>Goes up with every change, so a window showing the scrapbook knows when to look again.</summary>
    [JsonIgnore] public int Edition { get; private set; }

    void Touch() { Dirty = true; Edition++; }
    public void Saved() => Dirty = false;

    public void Keep(Postcard card, string from, bool souvenir, DateTime when)
    {
        if (card.IsEmpty) return;
        Keepsakes.Add(new() { When = when, From = LinkSeal.CleanName(from), Note = Postcard.Clean(card.Text), Gift = card.Gift, Souvenir = souvenir });
        if (Keepsakes.Count > MaxKeepsakes) Keepsakes.RemoveRange(0, Keepsakes.Count - MaxKeepsakes);
        if (card.Gift != Gift.None) Gifts[card.Gift] = Gifts.GetValueOrDefault(card.Gift) + 1;
        Touch();
    }

    public void Fought(string friend, bool won)
    {
        friend = LinkSeal.CleanName(friend);
        if (friend.Length == 0) friend = "a friend";
        var record = Fights.Find(f => f.Friend.Equals(friend, StringComparison.OrdinalIgnoreCase));
        if (record is null) Fights.Add(record = new() { Friend = friend });
        if (won) record.Wins++; else record.Losses++;
        Touch();
    }

    // ---------------------------------------------------------------- counting, and the round numbers

    /// <summary>Things that have fallen to the ground in a weather. Returns a milestone to celebrate, if one was reached.</summary>
    public Milestone? Fell(Weather weather, long count)
    {
        if (count <= 0) return null;
        var (before, gift, word) = weather switch
        {
            Weather.Snow => (Stats.Snowflakes, Gift.Snowflake, "snowflakes"),
            Weather.Sakura => (Stats.Petals, Gift.Blossom, "petals"),
            Weather.Autumn => (Stats.Leaves, Gift.Leaf, "leaves"),
            Weather.Rain => (Stats.Raindrops, Gift.Raindrop, "raindrops"),
            _ => (0L, Gift.None, ""),
        };
        if (word.Length == 0) return null;
        long after = before + count;
        switch (weather)
        {
            case Weather.Snow: Stats.Snowflakes = after; break;
            case Weather.Sakura: Stats.Petals = after; break;
            case Weather.Autumn: Stats.Leaves = after; break;
            default: Stats.Raindrops = after; break;
        }
        Touch();
        return Crossed(before, after, FallSteps) is { } round ? new(null, $"{Round(round)} {word} have fallen!", gift) : null;
    }

    public Milestone? CaughtOne()
    {
        long before = Stats.Caught++;
        Touch();
        return Crossed(before, Stats.Caught, SmallSteps) is { } round ? new(null, $"{Round(round)} caught on my nose!", Gift.Snowflake) : null;
    }

    public Milestone? Threw(int count = 1)
    {
        long before = Stats.SnowballsThrown;
        Stats.SnowballsThrown += count;
        Touch();
        return Crossed(before, Stats.SnowballsThrown, SmallSteps) is { } round ? new(null, $"{Round(round)} snowballs thrown!", Gift.Snowball) : null;
    }

    public Milestone? Focused(int minutes)
    {
        long before = Stats.FocusMinutes;
        Stats.FocusMinutes += Math.Max(0, minutes);
        Touch();
        return Crossed(before / 60, Stats.FocusMinutes / 60, HourSteps) is { } round ? new(null, round == 1 ? "1 hour of focus!" : $"{Round(round)} hours of focus!", Gift.Coffee) : null;
    }

    public void Visited() { Stats.VisitsMade++; Touch(); }
    public void Hosted() { Stats.GuestsHosted++; Touch(); }

    /// <summary>A companion has walked a little further. Distances are in screen points.</summary>
    public Milestone? Walk(string kind, double points)
    {
        if (points <= 0 || !double.IsFinite(points)) return null;
        double before = Stats.Walked.GetValueOrDefault(kind);
        double after = before + points;
        Stats.Walked[kind] = after;
        Touch();
        return Crossed((long)before, (long)after, WalkSteps) is { } round ? new(kind, $"{Round(round)} pixels walked!", Gift.Paw) : null;
    }

    [JsonIgnore] public long TotalFallen => Stats.Snowflakes + Stats.Petals + Stats.Leaves + Stats.Raindrops;

    static readonly long[] FallSteps = Steps(1_000, 10_000, 100_000, 1_000_000, 10_000_000, 100_000_000);
    static readonly long[] SmallSteps = Steps(10, 50, 100, 250, 500, 1_000, 2_500, 5_000, 10_000);
    static readonly long[] HourSteps = Steps(1, 5, 10, 25, 50, 100, 250, 500, 1_000);
    static readonly long[] WalkSteps = Steps(10_000, 100_000, 1_000_000, 10_000_000, 100_000_000);

    static long[] Steps(params long[] steps) => steps;

    /// <summary>The largest round number passed between two counts, if any.</summary>
    public static long? Crossed(long before, long after, long[] steps)
    {
        long? found = null;
        foreach (long s in steps) if (before < s && after >= s) found = s;
        return found;
    }

    static string Round(long n) => n.ToString("N0", CultureInfo.InvariantCulture);

    // ---------------------------------------------------------------- reading and writing

    public Scrapbook Sanitize()
    {
        Keepsakes ??= [];
        Keepsakes.RemoveAll(k => k is null);
        foreach (var k in Keepsakes)
        {
            k.From = LinkSeal.CleanName(k.From);
            k.Note = Postcard.Clean(k.Note);
            if (!Enum.IsDefined(k.Gift)) k.Gift = Gift.None;
        }
        if (Keepsakes.Count > MaxKeepsakes) Keepsakes.RemoveRange(0, Keepsakes.Count - MaxKeepsakes);
        Gifts ??= [];
        foreach (var g in Gifts.Keys.ToArray()) if (!Enum.IsDefined(g) || g == Gift.None || Gifts[g] < 0) Gifts.Remove(g);
        Fights ??= [];
        Fights.RemoveAll(f => f is null || string.IsNullOrWhiteSpace(f.Friend));
        foreach (var f in Fights) (f.Wins, f.Losses) = (Math.Max(0, f.Wins), Math.Max(0, f.Losses));
        Stats ??= new();
        Stats.Walked ??= [];
        foreach (var k in Stats.Walked.Keys.ToArray()) if (!double.IsFinite(Stats.Walked[k]) || Stats.Walked[k] < 0) Stats.Walked.Remove(k);
        return this;
    }

    public string ToJson() => JsonSerializer.Serialize(this, CozyJson.Default.Scrapbook);

    public static Scrapbook FromJson(string json) => (JsonSerializer.Deserialize(json, CozyJson.Default.Scrapbook) ?? new()).Sanitize();

    public static string PathIn(string directory) => Path.Combine(directory, "scrapbook.json");

    /// <summary>Never throws: a missing or damaged file starts a new scrapbook, and the damaged one is kept aside.</summary>
    public static Scrapbook Load(string directory)
    {
        string file = PathIn(directory);
        try { return FromJson(File.ReadAllText(file)); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return new(); }
        catch (Exception e) when (e is JsonException or InvalidOperationException or ArgumentException or NotSupportedException)
        {
            try { File.Copy(file, Path.Combine(directory, "scrapbook.corrupt.json"), overwrite: true); }
            catch (Exception io) when (io is IOException or UnauthorizedAccessException) { }
            return new();
        }
    }

    public bool Save(string directory)
    {
        try
        {
            Directory.CreateDirectory(directory);
            string file = PathIn(directory), tmp = file + ".tmp";
            File.WriteAllText(tmp, ToJson());
            File.Move(tmp, file, overwrite: true);
            Saved();
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }
}

/// <summary>A round number reached: who says it (a companion's kind, or null for anyone), the words, and the picture beside them.</summary>
public readonly record struct Milestone(string? Who, string Text, Gift Gift)
{
    public Postcard Card => new(Text, Gift);
}
