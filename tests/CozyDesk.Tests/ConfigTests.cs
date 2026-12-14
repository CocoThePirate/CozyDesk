using System.Text.Json;
using CozyDesk.Core;

namespace CozyDesk.Tests;

public sealed class ConfigTests : IDisposable
{
    readonly string _dir = Path.Combine(Path.GetTempPath(), "cozydesk-test-" + Guid.NewGuid().ToString("N"));
    public void Dispose() { if (Directory.Exists(_dir)) Directory.Delete(_dir, true); }

    [Fact]
    public void Config_round_trips_with_custom_presets()
    {
        var c = new CozyConfig { FrameMode = FrameMode.Smooth, Theme = Theme.FrostedMorning, Hotkey = "Win+Shift+F9" };
        c.Scene.Weather = Weather.Rain;
        c.CustomPresets.Add(new() { Name = "Mine ❄", Scene = new() { Density = 77, Wind = -40 } });
        var back = CozyConfig.FromJson(c.ToJson());
        Assert.Equal(c.ToJson(), back.ToJson());
        Assert.Equal(c.CustomPresets[0], back.CustomPresets[0]);
    }

    [Fact]
    public void Enums_are_stored_as_readable_names() => Assert.Contains("\"weather\": \"Snow\"", new CozyConfig().ToJson());

    [Fact]
    public void Built_in_presets_serialize_and_are_already_in_range()
    {
        foreach (var p in Preset.BuiltIn)
        {
            var json = JsonSerializer.Serialize(p, CozyJson.Default.Preset);
            var back = JsonSerializer.Deserialize(json, CozyJson.Default.Preset)!;
            Assert.Equal(p, back);
            back.Scene.Sanitize();
            Assert.Equal(p, back);
        }
        Assert.Equal(Preset.BuiltIn.Count, Preset.BuiltIn.Select(p => p.Name).Distinct().Count());
    }

    [Fact]
    public void V1_flat_config_migrates()
    {
        var c = CozyConfig.FromJson("""{"enabled":false,"weather":"Sakura","opacity":0.6,"particleCount":420,"wind":-30,"fps":24,"batteryThreshold":35}""");
        Assert.Equal(CozyConfig.CurrentVersion, c.Version);
        Assert.False(c.Enabled);
        Assert.Equal(Weather.Sakura, c.Scene.Weather);
        Assert.Equal(60, c.Scene.Opacity, 6);
        Assert.Equal(42, c.Scene.Density, 6);
        Assert.Equal(-30, c.Scene.Wind);
        Assert.Equal(FrameMode.Eco, c.FrameMode);
        Assert.Equal(35, c.BatteryThreshold);
    }

    [Fact]
    public void Out_of_range_and_null_values_are_repaired()
    {
        var c = CozyConfig.FromJson("""{"version":2,"scene":{"opacity":900,"density":-5,"size":0},"companion":null,"hotkey":"banana","customPresets":[{"name":""},null],"batteryThreshold":400}""");
        Assert.Equal(100, c.Scene.Opacity);
        Assert.Equal(1, c.Scene.Density);
        Assert.Equal(0.5, c.Scene.Size);
        Assert.NotNull(c.Companion);
        Assert.Equal(Hotkey.Default, c.Hotkey);
        Assert.Empty(c.CustomPresets);
        Assert.Equal(100, c.BatteryThreshold);
    }

    [Fact]
    public void Store_saves_loads_and_defaults_when_missing()
    {
        var store = new ConfigStore(_dir);
        Assert.Equal(new CozyConfig().ToJson(), store.Load().ToJson());
        var c = new CozyConfig { AllMonitors = true };
        Assert.True(store.Save(c));
        Assert.True(store.Save(c));
        Assert.True(store.Load().AllMonitors);
        Assert.False(File.Exists(store.FilePath + ".tmp"));
    }

    [Theory]
    [InlineData("{ not json")]
    [InlineData("[]")]
    [InlineData("""{"version":2,"scene":{"weather":"Lava"}}""")]
    public void Corrupt_file_is_kept_aside_and_defaults_are_used(string content)
    {
        Directory.CreateDirectory(_dir);
        var store = new ConfigStore(_dir);
        File.WriteAllText(store.FilePath, content);
        Assert.Equal(new CozyConfig().ToJson(), store.Load().ToJson());
        Assert.Equal(content, File.ReadAllText(Path.Combine(_dir, "config.corrupt.json")));
    }

    [Theory]
    [InlineData("Ctrl+Alt+C", 3u, 0x43u)]
    [InlineData("win + shift + f9", 12u, 0x78u)]
    [InlineData("Ctrl+5", 2u, 0x35u)]
    public void Hotkeys_parse(string text, uint mods, uint key)
    {
        Assert.True(Hotkey.TryParse(text, out var h));
        Assert.Equal(new Hotkey(mods, key), h);
    }

    [Theory]
    [InlineData("C")]
    [InlineData("Shift+C")]
    [InlineData("Ctrl+Alt")]
    [InlineData("Ctrl+A+B")]
    [InlineData("Ctrl+F25")]
    [InlineData("")]
    [InlineData(null)]
    public void Unsafe_or_bad_hotkeys_are_rejected(string? text) => Assert.False(Hotkey.TryParse(text, out _));
}
