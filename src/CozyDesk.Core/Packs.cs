using System.Text.Json;

namespace CozyDesk.Core;

public enum PackType : byte { Companion, Visitor, Particle }

/// <summary>Frames to show in order, and how many a second.</summary>
public sealed record PackAnimation(int[] Frames, float Fps)
{
    public float Seconds => Frames.Length / Fps;
    public int At(float seconds) => Frames[(int)Math.Max(0, seconds * Fps) % Frames.Length];
}

/// <summary>One custom animal or particle: a picture cut into frames, and a few numbers about how it behaves.</summary>
public sealed class Pack
{
    /// <summary>The folder name, which is what settings refer to.</summary>
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required PackType Type { get; init; }
    /// <summary>Size of one frame, in art pixels.</summary>
    public required int Width { get; init; }
    public required int Height { get; init; }
    /// <summary>Premultiplied BGRA, one array per frame.</summary>
    public required uint[][] Frames { get; init; }
    public required IReadOnlyDictionary<string, PackAnimation> Animations { get; init; }
    public bool FacesRight { get; init; }

    // Companions and visitors.
    public bool Walks { get; init; } = true;
    public bool Leaps { get; init; } = true;
    public bool Flies { get; init; }
    public float Speed { get; init; } = 60;
    public Weather[] Seasons { get; init; } = [];

    // Particles, in unscaled pixels and seconds.
    public float Size { get; init; } = 24;
    public float Fall { get; init; } = 70;
    public float Drift { get; init; }
    public float Sway { get; init; } = 20;
    public float Spin { get; init; } = 0.6f;
    public bool Settles { get; init; } = true;
    public bool PointsAlong { get; init; }

    /// <summary>Animations the app knows when to use. Any others are tricks, shown now and then.</summary>
    public static readonly string[] Standard = ["idle", "walk", "jump", "sleep", "focus", "happy"];
    public string[] Tricks => _tricks ??= [.. Animations.Keys.Where(k => !Standard.Contains(k))];
    string[]? _tricks;

    public const string IdPrefix = "pack:";
    public string PetId => IdPrefix + Id;
    public Talents Talents => new(Walks, Walks && Leaps, false, Walks, Speed);

    public PackAnimation Animation(string name) => Animations.TryGetValue(name, out var a) ? a : Animations["idle"];
}

/// <summary>Reads packs from a folder. A pack holds only a picture and settings, never code, and a bad one is skipped with a reason.</summary>
public static class PackLoader
{
    public const int MaxPacks = 40, MaxFrames = 64, MaxFrameSide = 96, MaxParticleFrames = 8;
    const long MaxPicture = 4 << 20, MaxManifest = 64 << 10;

    public static List<Pack> Load(string folder, List<string>? problems = null)
    {
        var packs = new List<Pack>();
        if (!Directory.Exists(folder)) return packs;
        foreach (var dir in Directory.EnumerateDirectories(folder).Order(StringComparer.OrdinalIgnoreCase))
        {
            string id = Path.GetFileName(dir);
            if (id.StartsWith('_') || id.StartsWith('.') || packs.Count >= MaxPacks) continue; // "_example" and the like
            try { packs.Add(Read(dir, id)); }
            catch (Exception e) when (e is InvalidDataException or JsonException or IOException or UnauthorizedAccessException or InvalidOperationException or FormatException)
            {
                problems?.Add($"{id}: {(e is JsonException ? "pack.json has a typing mistake near line " + ((e as JsonException)!.LineNumber + 1) : e.Message)}");
            }
        }
        return packs;
    }

    static Pack Read(string dir, string id)
    {
        string manifest = Path.Combine(dir, "pack.json");
        if (!File.Exists(manifest)) throw new InvalidDataException("has no pack.json");
        if (new FileInfo(manifest).Length > MaxManifest) throw new InvalidDataException("pack.json is too large");
        using var doc = JsonDocument.Parse(File.ReadAllBytes(manifest), new() { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
        var root = doc.RootElement;
        if (root.ValueKind != JsonValueKind.Object) throw new InvalidDataException("pack.json should start with {");

        string image = Text(root, "image") ?? "sheet.png";
        // The picture must sit next to the manifest; a pack has no business reading anything else on the disk.
        if (image != Path.GetFileName(image) || image.Contains(':')) throw new InvalidDataException("\"image\" must be a file name in the same folder");
        string picture = Path.Combine(dir, image);
        if (!File.Exists(picture)) throw new InvalidDataException($"{image} is missing");
        if (new FileInfo(picture).Length > MaxPicture) throw new InvalidDataException($"{image} is larger than 4 MB");
        uint[] sheet;
        int sheetWidth, sheetHeight;
        try { (sheet, sheetWidth, sheetHeight) = PngReader.Read(File.ReadAllBytes(picture)); }
        catch (InvalidDataException e) { throw new InvalidDataException($"{image} {e.Message}"); }

        var type = (Text(root, "type") ?? "companion").ToLowerInvariant() switch
        {
            "companion" => PackType.Companion, "visitor" => PackType.Visitor, "particle" => PackType.Particle,
            var other => throw new InvalidDataException($"\"type\" is \"{other}\"; use companion, visitor or particle"),
        };
        int w = (int)Number(root, "frameWidth", sheetWidth, 1, 4096), h = (int)Number(root, "frameHeight", sheetHeight, 1, 4096);
        if (w > MaxFrameSide || h > MaxFrameSide) throw new InvalidDataException($"frames can be at most {MaxFrameSide} by {MaxFrameSide} pixels");
        int across = sheetWidth / w, count = Math.Min(MaxFrames, across * (sheetHeight / h));
        if (count == 0) throw new InvalidDataException($"one frame is larger than {image}");
        if (type == PackType.Particle) count = Math.Min(count, MaxParticleFrames);
        var frames = new uint[count][];
        for (int f = 0; f < count; f++)
        {
            frames[f] = new uint[w * h];
            for (int y = 0; y < h; y++) sheet.AsSpan((f / across * h + y) * sheetWidth + f % across * w, w).CopyTo(frames[f].AsSpan(y * w));
        }

        var seasons = new List<Weather>();
        if (root.TryGetProperty("seasons", out var list) && list.ValueKind == JsonValueKind.Array)
            foreach (var s in list.EnumerateArray())
                seasons.Add(Enum.TryParse<Weather>(s.GetString(), true, out var weather) && Enum.IsDefined(weather) ? weather : throw new InvalidDataException($"\"{s}\" is not a season; use Snow, Sakura, Autumn, Rain or Fireflies"));

        string name = (Text(root, "name") ?? id).Trim();
        return new()
        {
            Id = id, Name = name.Length == 0 ? id : name.Length > 24 ? name[..24] : name, Type = type, Width = w, Height = h, Frames = frames,
            Animations = ReadAnimations(root, count), FacesRight = (Text(root, "faces") ?? "left").Equals("right", StringComparison.OrdinalIgnoreCase),
            Walks = Flag(root, "walks", true), Leaps = Flag(root, "leaps", true), Flies = Flag(root, "flies", false),
            Speed = Number(root, "speed", 60, 5, 400), Seasons = [.. seasons],
            Size = Number(root, "size", Math.Max(w, h) * 2, 4, 160), Fall = Number(root, "fall", 70, 5, 900), Drift = Number(root, "drift", 0, -900, 900),
            Sway = Number(root, "sway", 20, 0, 200), Spin = Number(root, "spin", 0.6f, 0, 12), Settles = Flag(root, "settles", true), PointsAlong = Flag(root, "pointsAlong", false),
        };
    }

    static Dictionary<string, PackAnimation> ReadAnimations(JsonElement root, int count)
    {
        var all = new Dictionary<string, PackAnimation>(StringComparer.OrdinalIgnoreCase);
        if (root.TryGetProperty("animations", out var list) && list.ValueKind == JsonValueKind.Object)
            foreach (var a in list.EnumerateObject().Take(32))
            {
                // Either [0, 1, 2] or { "frames": [0, 1, 2], "fps": 6 }.
                var frames = a.Value.ValueKind == JsonValueKind.Array ? a.Value : a.Value.ValueKind == JsonValueKind.Object && a.Value.TryGetProperty("frames", out var f) ? f : default;
                if (frames.ValueKind != JsonValueKind.Array || frames.GetArrayLength() is 0 or > 256) throw new InvalidDataException($"animation \"{a.Name}\" needs a list of frames");
                var numbers = frames.EnumerateArray().Select(n => n.GetInt32()).ToArray();
                if (Array.Exists(numbers, n => n < 0 || n >= count)) throw new InvalidDataException($"animation \"{a.Name}\" uses a frame that isn't in the picture; they go from 0 to {count - 1}");
                all[a.Name] = new(numbers, a.Value.ValueKind == JsonValueKind.Object ? Number(a.Value, "fps", 6, 0.2f, 30) : 6);
            }
        all.TryAdd("idle", new([0], 1));
        return all;
    }

    static string? Text(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    static bool Flag(JsonElement e, string name, bool otherwise) =>
        e.TryGetProperty(name, out var v) && v.ValueKind is JsonValueKind.True or JsonValueKind.False ? v.GetBoolean() : otherwise;

    static float Number(JsonElement e, string name, float otherwise, float min, float max)
    {
        if (!e.TryGetProperty(name, out var v)) return Math.Clamp(otherwise, min, max);
        if (v.ValueKind != JsonValueKind.Number) throw new InvalidDataException($"\"{name}\" should be a number");
        return Math.Clamp((float)v.GetDouble(), min, max);
    }
}
