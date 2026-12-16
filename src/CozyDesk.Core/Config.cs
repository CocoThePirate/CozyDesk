using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace CozyDesk.Core;

public enum Weather { Snow, Sakura, Autumn, Rain, Fireflies }
public enum FrameMode { Eco, Balanced, Smooth }
public enum CompanionKind { Cat, Fox, Mug, RedPanda, Owl, Frog, Capybara, Gecko, Squirrel }
public enum Theme { WarmEspresso, FrostedMorning }

/// <summary>Everything a preset captures: how the weather looks and moves.</summary>
public sealed record Scene
{
    public Weather Weather { get; set; } = Weather.Snow;
    /// <summary>Percent, 5 to 100.</summary>
    public double Opacity { get; set; } = 80;
    /// <summary>Multiplier, 0.25 to 3.</summary>
    public double FallSpeed { get; set; } = 1;
    /// <summary>Seconds to reach full strength after switching on, 0 to 20.</summary>
    public double RampSeconds { get; set; } = 4;
    /// <summary>Percent, 1 (a few flakes) to 100 (blizzard).</summary>
    public double Density { get; set; } = 35;
    /// <summary>Multiplier, 0.5 to 2.5.</summary>
    public double Size { get; set; } = 1;
    /// <summary>-100 (hard left) to 100 (hard right).</summary>
    public double Wind { get; set; } = 10;
    /// <summary>Percent, 0 to 100.</summary>
    public double Gust { get; set; } = 30;
    public bool Accumulate { get; set; } = true;
    public bool FairyLights { get; set; }
    /// <summary>A particle pack to show instead of the usual flakes or leaves. Empty for none.</summary>
    public string Particles { get; set; } = "";

    /// <summary>Whether this weather leaves something on the taskbar that can be swept away.</summary>
    [JsonIgnore] public bool CanSweep => Accumulate && Weather is (Weather.Snow or Weather.Sakura or Weather.Autumn);

    /// <summary>Snow heavy enough to frost the corners of the screen.</summary>
    [JsonIgnore] public bool IsBlizzard => Weather == Weather.Snow && Density > 88;

    public void Sanitize()
    {
        if (!Enum.IsDefined(Weather)) Weather = Weather.Snow;
        Particles ??= "";
        Opacity = Limits.Clamp(Opacity, 5, 100, 80);
        FallSpeed = Limits.Clamp(FallSpeed, 0.25, 3, 1);
        RampSeconds = Limits.Clamp(RampSeconds, 0, 20, 4);
        Density = Limits.Clamp(Density, 1, 100, 35);
        Size = Limits.Clamp(Size, 0.5, 2.5, 1);
        Wind = Limits.Clamp(Wind, -100, 100, 10);
        Gust = Limits.Clamp(Gust, 0, 100, 30);
    }
}

public sealed record Preset
{
    public string Name { get; set; } = "";
    public Scene Scene { get; set; } = new();

    public static IReadOnlyList<Preset> BuiltIn { get; } =
    [
        new() { Name = "Gentle Flurry", Scene = new() { Weather = Weather.Snow, Density = 28, FallSpeed = 0.7, Opacity = 80, Wind = 8, Gust = 25, RampSeconds = 6 } },
        new() { Name = "Midnight Rain", Scene = new() { Weather = Weather.Rain, Density = 45, Opacity = 55, Wind = -22, Gust = 20, RampSeconds = 4 } },
        new() { Name = "Sakura Desk", Scene = new() { Weather = Weather.Sakura, Density = 40, FallSpeed = 0.8, Opacity = 90, Wind = 25, Gust = 40, RampSeconds = 5 } },
        new() { Name = "Amber Afternoon", Scene = new() { Weather = Weather.Autumn, Density = 35, FallSpeed = 0.9, Opacity = 92, Size = 1.1, Wind = -18, Gust = 45, RampSeconds = 5 } },
        new() { Name = "Firefly Dusk", Scene = new() { Weather = Weather.Fireflies, Density = 40, FallSpeed = 0.8, Opacity = 90, Wind = 0, Gust = 15, RampSeconds = 6, Accumulate = false } },
        new() { Name = "Festive Blizzard", Scene = new() { Weather = Weather.Snow, Density = 92, FallSpeed = 1.7, Opacity = 90, Size = 1.1, Wind = 60, Gust = 70, RampSeconds = 8, FairyLights = true } },
    ];
}

/// <summary>One companion and its usual spot on the taskbar.</summary>
public sealed record PetSpot
{
    /// <summary>A <see cref="CompanionKind"/> by name, or a pack as "pack:folder".</summary>
    public string Id { get; set; } = nameof(CompanionKind.Cat);
    /// <summary>0 (left end of the taskbar) to 1 (right end).</summary>
    public double Position { get; set; } = 0.82;
    /// <summary>Multiplier, 1 to 4.</summary>
    public double Size { get; set; } = 1;
}

public sealed record Companion
{
    public bool Visible { get; set; } = true;
    /// <summary>Up to three, in the order they were chosen. May be empty when there are flyers instead.</summary>
    public List<PetSpot> Pets { get; set; } = [new()];
    /// <summary>Size of the flyers, 1 to 4. The others each have their own.</summary>
    public double Size { get; set; } = 1;
    /// <summary>Redraw with more pixels when large, instead of enlarging the small sprite.</summary>
    public bool Detailed { get; set; } = true;
    /// <summary>Now and then yawn, stretch or chase something.</summary>
    public bool Antics { get; set; } = true;
    /// <summary>Let them walk about, climb low windows and play together.</summary>
    public bool Roam { get; set; } = true;
    /// <summary>The first companion keeps to the window in use.</summary>
    public bool Follow { get; set; }
    /// <summary>Small picture bubbles: a heart, a note, a snowflake.</summary>
    public bool Emotes { get; set; } = true;
    /// <summary>Holding Ctrl and Shift over the taskbar's edge scoops up something to throw.</summary>
    public bool Toss { get; set; } = true;
    /// <summary>Minutes without keyboard or mouse before they go to sleep, 1 to 60. 0 turns it off.</summary>
    public int SleepyMinutes { get; set; } = 5;
    /// <summary>Party hats, Santa hats, pumpkins and hearts on the days they belong to. Off by default.</summary>
    public bool Holidays { get; set; }
    /// <summary>A little bubble when a count in the scrapbook reaches a round number.</summary>
    public bool Milestones { get; set; } = true;

    /// <summary>The best empty spot for a newcomer.</summary>
    public double FreeSpot()
    {
        foreach (double spot in (ReadOnlySpan<double>)[0.82, 0.7, 0.58, 0.46, 0.34])
            if (!Pets.Exists(p => Math.Abs(p.Position - spot) < 0.08)) return spot;
        return 0.5;
    }

    public void Sanitize()
    {
        Size = Limits.Clamp(Size, 1, 4, 1);
        SleepyMinutes = Math.Clamp(SleepyMinutes, 0, 60);
        Pets ??= [];
        Pets.RemoveAll(p => p?.Id is null);
        foreach (var p in Pets)
        {
            p.Position = Limits.Clamp(p.Position, 0, 1, 0.82);
            p.Size = Limits.Clamp(p.Size, 1, 4, 1);
            if (!p.Id.StartsWith(Pack.IdPrefix, StringComparison.Ordinal))
                p.Id = Enum.TryParse<CompanionKind>(p.Id, true, out var kind) && Enum.IsDefined(kind) ? kind.ToString() : "";
        }
        var seen = new HashSet<string>();
        Pets.RemoveAll(p => p.Id.Length == 0 || !seen.Add(p.Id));
        if (Pets.Count > Troupe.Max) Pets.RemoveRange(Troupe.Max, Pets.Count - Troupe.Max);
    }
}

public sealed record Sound
{
    public bool Muted { get; set; } = true;
    public double Volume { get; set; } = 40;
    public double Rain { get; set; } = 60;
    public double Fire { get; set; } = 35;
    public double Wind { get; set; } = 20;

    [JsonIgnore] public bool Audible => !Muted && Volume > 0 && (Rain > 0 || Fire > 0 || Wind > 0);
}

/// <summary>Copying the real weather. Off until the user names a place, because it needs the internet.</summary>
public sealed record Mirror
{
    public bool Enabled { get; set; }
    public string Place { get; set; } = "";
    public double Latitude { get; set; }
    public double Longitude { get; set; }
    /// <summary>On dry days show the user's own scene instead of an empty sky.</summary>
    public bool OwnSceneWhenDry { get; set; }

    [JsonIgnore] public bool Active => Enabled && Place.Length > 0;

    public void Sanitize()
    {
        Place ??= "";
        Latitude = Limits.Clamp(Latitude, -90, 90, 0);
        Longitude = Limits.Clamp(Longitude, -180, 180, 0);
    }
}

/// <summary>Animals that suit the weather and cross the screen now and then.</summary>
public sealed record SeasonalVisitors
{
    public bool Enabled { get; set; } = true;
    /// <summary>Multiplier, 0.5 to 3. At 1 they are a little smaller than the companion.</summary>
    public double Size { get; set; } = 1;
    /// <summary>The most that arrive together, 1 to 12.</summary>
    public int Group { get; set; } = 5;
    /// <summary>Roughly how long between visits, 1 to 30.</summary>
    public double Minutes { get; set; } = 5;

    public void Sanitize()
    {
        Size = Limits.Clamp(Size, 0.5, 3, 1);
        Group = Math.Clamp(Group, 1, Visitors.MaxGroup);
        Minutes = Limits.Clamp(Minutes, 1, 30, 5);
    }
}

/// <summary>Companions that fly. Any mix of them can be chosen, with or without others on the taskbar.</summary>
public sealed record FlyingFriends
{
    public bool Butterfly { get; set; }
    public bool Bee { get; set; }
    public bool Bird { get; set; }
    /// <summary>Middle of their area, 0 to 1 across the screen and down to the taskbar.</summary>
    public double AreaX { get; set; } = 0.78;
    public double AreaY { get; set; } = 0.55;
    /// <summary>How much of the screen's width and height the area spans, 0.15 to 1.</summary>
    public double AreaSize { get; set; } = 0.35;

    [JsonIgnore] public bool Any => Butterfly || Bee || Bird;

    public void Sanitize()
    {
        AreaX = Limits.Clamp(AreaX, 0, 1, 0.78);
        AreaY = Limits.Clamp(AreaY, 0, 1, 0.55);
        AreaSize = Limits.Clamp(AreaSize, 0.15, 1, 0.35);
    }
}

/// <summary>What one of the other monitors shows.</summary>
public sealed record ScreenScene
{
    public string Monitor { get; set; } = "";
    /// <summary>False leaves that screen empty.</summary>
    public bool On { get; set; } = true;
    /// <summary>The name of the preset it came from, for the settings window.</summary>
    public string Name { get; set; } = "";
    /// <summary>Its own weather, or null for the same as the main one.</summary>
    public Scene? Scene { get; set; }

    /// <summary>What another monitor should show, or null for nothing.</summary>
    /// <param name="own">The entry for that monitor, if it has one.</param>
    /// <param name="main">What the chosen screen is showing.</param>
    public static Scene? SceneFor(ScreenScene? own, bool allMonitors, Scene main) =>
        own is null ? allMonitors ? main : null : !own.On ? null : own.Scene ?? main;
}

/// <summary>Visiting a friend's desktop on the same network. Off until the user makes or enters a room.</summary>
public sealed record FriendLink
{
    public bool Enabled { get; set; }
    /// <summary>The shared secret. Both sides need the same one.</summary>
    public string Room { get; set; } = "";
    /// <summary>What the friend sees. Empty shows "a friend"; the Windows user name is never used.</summary>
    public string Name { get; set; } = "";
    /// <summary>For a friend who is not on this network but can be reached directly, such as over a VPN.</summary>
    public string Address { get; set; } = "";
    /// <summary>Let companions come and go by themselves.</summary>
    public bool Visits { get; set; } = true;
    /// <summary>A line for the postcard a visiting pet takes along.</summary>
    public string Note { get; set; } = "";
    /// <summary>A little present for the friend.</summary>
    public Gift Gift { get; set; }
    /// <summary>Pets sent over stay the night: until called home.</summary>
    public bool Sleepover { get; set; }

    [JsonIgnore] public Postcard Card => new(Note, Gift);

    [JsonIgnore] public bool Active => Enabled && LinkSeal.IsGoodRoom(Room);

    public void Sanitize()
    {
        Room = (Room ?? "").Trim();
        if (Room.Length > 80) Room = Room[..80];
        Note = Postcard.Clean(Note);
        if (!Postcard.IsChoosable(Gift)) Gift = Gift.None;
        Name = LinkSeal.CleanName(Name);
        Address = (Address ?? "").Trim();
        if (Address.Length > 120) Address = "";
    }
}

public sealed record CozyConfig
{
    public const int CurrentVersion = 4;

    public int Version { get; set; } = CurrentVersion;
    public bool Enabled { get; set; } = true;
    public Scene Scene { get; set; } = new();
    public Mirror LocalWeather { get; set; } = new();
    /// <summary>Let things settle on window tops and app bars. Off by default, because it looks at the windows' pixels.</summary>
    public bool SettleOnWindows { get; set; }
    /// <summary>Ice in the top corners of the screen during a blizzard.</summary>
    public bool FrostedCorners { get; set; } = true;
    public FrameMode FrameMode { get; set; } = FrameMode.Balanced;
    public bool AllMonitors { get; set; }
    /// <summary>Let piles melt by themselves. When off, they stay until swept.</summary>
    public bool AutoMelt { get; set; }
    /// <summary>Monitor for the weather and companion. Empty follows the Windows main display.</summary>
    public string Monitor { get; set; } = "";
    public bool PauseOnFullscreen { get; set; } = true;
    public bool PauseOnBatterySaver { get; set; } = true;
    /// <summary>Pause below this charge while unplugged. 0 turns the rule off.</summary>
    public int BatteryThreshold { get; set; } = 20;
    public Companion Companion { get; set; } = new();
    public SeasonalVisitors Visitors { get; set; } = new();
    public FlyingFriends Friends { get; set; } = new();
    public FriendLink Link { get; set; } = new();
    /// <summary>Monitors with something of their own. The rest follow <see cref="AllMonitors"/>.</summary>
    public List<ScreenScene> Screens { get; set; } = [];
    /// <summary>Keep a clear space around the mouse pointer.</summary>
    public bool ReadingBubble { get; set; }
    /// <summary>Leave the weather and companions out of screenshots, recordings and shared screens.</summary>
    public bool HideFromCapture { get; set; }
    public Sound Sound { get; set; } = new();
    /// <summary>A soft chime when a focus session or its break ends, even with ambient sound off.</summary>
    public bool FocusChime { get; set; } = true;
    public string Hotkey { get; set; } = Core.Hotkey.Default;
    public bool StartWithWindows { get; set; }
    public Theme Theme { get; set; } = Theme.WarmEspresso;
    public List<Preset> CustomPresets { get; set; } = [];

    [JsonIgnore]
    public int TargetFps => FrameMode switch { FrameMode.Eco => 24, FrameMode.Smooth => 60, _ => 30 };

    /// <summary>Repairs missing or out-of-range values, so a hand-edited file can never break the engine.</summary>
    public CozyConfig Sanitize()
    {
        Version = CurrentVersion;
        Scene ??= new();
        Scene.Sanitize();
        Monitor ??= "";
        LocalWeather ??= new();
        LocalWeather.Sanitize();
        Companion ??= new();
        Companion.Sanitize();
        Visitors ??= new();
        Visitors.Sanitize();
        Friends ??= new();
        Friends.Sanitize();
        Link ??= new();
        Link.Sanitize();
        Screens ??= [];
        Screens.RemoveAll(s => s is null || string.IsNullOrWhiteSpace(s.Monitor));
        foreach (var s in Screens) { s.Name ??= ""; s.Scene?.Sanitize(); }
        if (Screens.Count > 16) Screens.RemoveRange(16, Screens.Count - 16);
        if (Companion.Pets.Count == 0 && !Friends.Any) Companion.Pets.Add(new());
        Sound ??= new();
        Sound.Volume = Limits.Clamp(Sound.Volume, 0, 100, 40);
        Sound.Rain = Limits.Clamp(Sound.Rain, 0, 100, 60);
        Sound.Fire = Limits.Clamp(Sound.Fire, 0, 100, 35);
        Sound.Wind = Limits.Clamp(Sound.Wind, 0, 100, 20);
        if (!Enum.IsDefined(FrameMode)) FrameMode = FrameMode.Balanced;
        if (!Enum.IsDefined(Theme)) Theme = Theme.WarmEspresso;
        BatteryThreshold = Math.Clamp(BatteryThreshold, 0, 100);
        if (!Core.Hotkey.TryParse(Hotkey, out _)) Hotkey = Core.Hotkey.Default;
        CustomPresets ??= [];
        CustomPresets.RemoveAll(p => p is null || string.IsNullOrWhiteSpace(p.Name) || p.Scene is null);
        foreach (var p in CustomPresets) p.Scene.Sanitize();
        return this;
    }

    public string ToJson() => JsonSerializer.Serialize(this, CozyJson.Default.CozyConfig);

    /// <summary>Parses any known schema version. Throws <see cref="JsonException"/> on malformed input.</summary>
    public static CozyConfig FromJson(string json)
    {
        var root = JsonNode.Parse(json) as JsonObject ?? throw new JsonException("Config root must be an object.");
        ConfigMigrations.Apply(root);
        return (root.Deserialize(CozyJson.Default.CozyConfig) ?? new()).Sanitize();
    }
}

public static class ConfigMigrations
{
    static readonly string[] MovedToScene = ["weather", "fallSpeed", "rampSeconds", "size", "wind", "gust", "accumulate", "fairyLights"];

    /// <summary>Upgrades a raw config document in place, one schema version at a time.</summary>
    public static void Apply(JsonObject root)
    {
        // Files written before the "version" field existed are v1.
        int version = root["version"] is JsonValue v && v.TryGetValue(out int n) ? n : 1;
        if (version < 2) V1ToV2(root);
        if (version < 3) V2ToV3(root);
        if (version < 4) V3ToV4(root);
        root["version"] = CozyConfig.CurrentVersion;
    }

    // v3 had one size for everybody.
    static void V3ToV4(JsonObject root)
    {
        if (root["companion"] is not JsonObject companion || companion["pets"] is not JsonArray pets || Number(companion["size"]) is not { } size) return;
        foreach (var pet in pets) if (pet is JsonObject p && p["size"] is null) p["size"] = size;
    }

    // v2 had a single companion, with its kind and position directly on it.
    static void V2ToV3(JsonObject root)
    {
        if (root["companion"] is not JsonObject companion || companion["pets"] is not null || companion["kind"] is not JsonValue kind) return;
        var pet = new JsonObject { ["id"] = kind.DeepClone() };
        if (Number(companion["position"]) is { } position) pet["position"] = position;
        // Flyers used to take the place of the one on the taskbar.
        bool flying = root["friends"] is JsonObject f && new[] { "butterfly", "bee", "bird" }.Any(k => f[k] is JsonValue v && v.TryGetValue(out bool on) && on);
        companion["pets"] = flying ? new JsonArray() : new JsonArray(pet);
        companion.Remove("kind");
        companion.Remove("position");
    }

    // v1 was the flat pre-release layout: look settings at the root, "particleCount"
    // as an absolute number, opacity as a 0..1 fraction, and a raw "fps" number.
    static void V1ToV2(JsonObject root)
    {
        if (root["scene"] is not JsonObject)
        {
            var scene = new JsonObject();
            foreach (var key in MovedToScene)
                if (root[key] is { } value) scene[key] = value.DeepClone();
            if (Number(root["opacity"]) is { } opacity) scene["opacity"] = opacity <= 1 ? opacity * 100 : opacity;
            if (Number(root["particleCount"]) is { } count) scene["density"] = Math.Clamp(count / 10, 1, 100);
            root["scene"] = scene;
        }
        if (Number(root["fps"]) is { } fps && root["frameMode"] is null)
            root["frameMode"] = fps <= 24 ? "Eco" : fps >= 60 ? "Smooth" : "Balanced";
        foreach (var key in MovedToScene) root.Remove(key);
        root.Remove("opacity");
        root.Remove("particleCount");
        root.Remove("fps");
    }

    static double? Number(JsonNode? node) => node is JsonValue v && v.TryGetValue(out double d) ? d : null;
}

static class Limits
{
    public static double Clamp(double v, double min, double max, double fallback) =>
        double.IsFinite(v) ? Math.Clamp(v, min, max) : fallback;
}

/// <summary>What the engine reports to an open control window, about once a second.</summary>
public sealed record EngineStatus
{
    public CozyConfig Config { get; set; } = new();
    public double Fps { get; set; }
    public double RamMb { get; set; }
    public double CpuPercent { get; set; }
    public int Particles { get; set; }
    public string State { get; set; } = "";
    public bool HotkeyOk { get; set; } = true;
    /// <summary>What is on screen now, which differs from the saved scene while copying the real weather.</summary>
    public Scene Scene { get; set; } = new();
    /// <summary>False when the real sky is dry, so nothing is falling.</summary>
    public bool Falling { get; set; } = true;
    /// <summary>The real weather in words, or why it is unavailable. Empty when not used.</summary>
    public string Local { get; set; } = "";
    /// <summary>The focus session in words. Empty when there is none.</summary>
    public string Focus { get; set; } = "";
    /// <summary>The link to a friend in words, and how many are connected.</summary>
    public string Link { get; set; } = "";
    public int Friends { get; set; }
    public bool Play { get; set; }
    /// <summary>A friend with the newer CozyDesk is there: looking over and snowball fights work.</summary>
    public bool Newer { get; set; }
    /// <summary>Whose desk our companion is at, or empty.</summary>
    public string Away { get; set; } = "";
    /// <summary>Goes up whenever the scrapbook changes, so its page knows to read it again.</summary>
    public int Scrapbook { get; set; }
    /// <summary>A friend with CozyDesk 3.0 is linked, so focusing together works.</summary>
    public bool Together { get; set; }
}

[JsonSourceGenerationOptions(WriteIndented = true, PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    UseStringEnumConverter = true, AllowTrailingCommas = true, ReadCommentHandling = JsonCommentHandling.Skip)]
[JsonSerializable(typeof(CozyConfig))]
[JsonSerializable(typeof(Preset))]
[JsonSerializable(typeof(EngineStatus))]
[JsonSerializable(typeof(Scrapbook))]
public partial class CozyJson : JsonSerializerContext;
