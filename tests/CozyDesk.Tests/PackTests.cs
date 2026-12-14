using System.Buffers.Binary;
using System.IO.Compression;
using CozyDesk.Core;

namespace CozyDesk.Tests;

public sealed class PackTests : IDisposable
{
    readonly string _folder = Directory.CreateTempSubdirectory("cozy-packs").FullName;
    public void Dispose() => Directory.Delete(_folder, true);

    /// <summary>Writes a PNG by hand, so the reader is not tested against itself.</summary>
    static byte[] Png(int width, int height, int type, int depth, Func<int, byte[]> row, byte filter = 0, byte[]? palette = null, byte[]? fade = null, byte interlace = 0)
    {
        using var file = new MemoryStream();
        file.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        var header = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(header, width);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), height);
        (header[8], header[9], header[12]) = ((byte)depth, (byte)type, interlace);
        Chunk("IHDR", header);
        if (palette is not null) Chunk("PLTE", palette);
        if (fade is not null) Chunk("tRNS", fade);
        using var packed = new MemoryStream();
        using (var zip = new ZLibStream(packed, CompressionLevel.Fastest, true))
            for (int y = 0; y < height; y++) { zip.WriteByte(filter); zip.Write(row(y)); }
        Chunk("IDAT", packed.ToArray());
        Chunk("IEND", []);
        return file.ToArray();

        void Chunk(string name, byte[] data)
        {
            var length = new byte[4];
            BinaryPrimitives.WriteInt32BigEndian(length, data.Length);
            file.Write(length);
            file.Write(System.Text.Encoding.ASCII.GetBytes(name));
            file.Write(data);
            file.Write(new byte[4]); // checksums are not looked at
        }
    }

    static byte[] Solid(int w, int h) => Png(w, h, 6, 8, _ => [.. Enumerable.Repeat(new byte[] { 200, 100, 50, 255 }, w).SelectMany(p => p)]);

    string Pack(string id, string json, byte[]? png = null, string image = "sheet.png")
    {
        string dir = Directory.CreateDirectory(Path.Combine(_folder, id)).FullName;
        File.WriteAllText(Path.Combine(dir, "pack.json"), json);
        if (png is not null) File.WriteAllBytes(Path.Combine(dir, image), png);
        return dir;
    }

    [Fact]
    public void Reads_every_common_kind_of_png()
    {
        Assert.Equal([0xFFC86432, 0x80643219], PngReader.Read(Png(2, 1, 6, 8, _ => [200, 100, 50, 255, 200, 100, 50, 128])).Pixels);
        Assert.Equal([0xFF010203], PngReader.Read(Png(1, 1, 2, 8, _ => [1, 2, 3])).Pixels);
        Assert.Equal([0xFF808080], PngReader.Read(Png(1, 1, 0, 8, _ => [128])).Pixels);
        Assert.Equal([0x40404040u], PngReader.Read(Png(1, 1, 4, 8, _ => [255, 64])).Pixels);
        // Two-bit palette: four pixels in one byte, the first color see-through.
        Assert.Equal([0u, 0xFF00FF00, 0xFF0000FF, 0xFF00FF00], PngReader.Read(Png(4, 1, 3, 2, _ => [0b00_01_10_01], palette: [255, 0, 0, 0, 255, 0, 0, 0, 255], fade: [0])).Pixels);
        Assert.Equal([0xFFFFFFFF, 0xFF000000], PngReader.Read(Png(2, 1, 0, 1, _ => [0b10_000000])).Pixels);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void Undoes_every_row_filter(byte filter)
    {
        const int w = 5, h = 4;
        var random = new Random(filter);
        var raw = Enumerable.Range(0, h).Select(_ => { var r = new byte[w * 3]; random.NextBytes(r); return r; }).ToArray();
        byte[] Filtered(int y) => [.. Enumerable.Range(0, w * 3).Select(i =>
        {
            int a = i >= 3 ? raw[y][i - 3] : 0, b = y > 0 ? raw[y - 1][i] : 0, c = i >= 3 && y > 0 ? raw[y - 1][i - 3] : 0, p = a + b - c;
            int paeth = Math.Abs(p - a) <= Math.Abs(p - b) && Math.Abs(p - a) <= Math.Abs(p - c) ? a : Math.Abs(p - b) <= Math.Abs(p - c) ? b : c;
            return (byte)(raw[y][i] - filter switch { 0 => 0, 1 => a, 2 => b, 3 => (a + b) / 2, _ => paeth });
        })];
        var read = PngReader.Read(Png(w, h, 2, 8, Filtered, filter)).Pixels;
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                Assert.Equal(0xFF000000 | (uint)(raw[y][x * 3] << 16 | raw[y][x * 3 + 1] << 8 | raw[y][x * 3 + 2]), read[y * w + x]);
    }

    [Fact]
    public void Damaged_and_hostile_pictures_are_refused_politely()
    {
        var good = Solid(8, 8);
        Assert.Throws<InvalidDataException>(() => PngReader.Read([]));
        Assert.Throws<InvalidDataException>(() => PngReader.Read("GIF89a not a png"u8.ToArray()));
        Assert.Throws<InvalidDataException>(() => PngReader.Read(Png(1, 1, 2, 8, _ => [1, 2, 3], interlace: 1)));
        Assert.Throws<InvalidDataException>(() => PngReader.Read(Png(1, 1, 2, 16, _ => new byte[6])));
        Assert.Throws<InvalidDataException>(() => PngReader.Read(Png(60000, 60000, 6, 8, _ => [], filter: 0)));
        var random = new Random(7);
        for (int i = 0; i < 4000; i++)
        {
            var bad = good.ToArray();
            for (int k = 0; k <= i % 4; k++) bad[random.Next(bad.Length)] = (byte)random.Next(256);
            if (i % 3 == 0) bad = bad[..random.Next(bad.Length)];
            try { PngReader.Read(bad); } catch (InvalidDataException) { } // anything else would fail the test
        }
    }

    [Fact]
    public void Loads_frames_animations_and_tricks()
    {
        Pack("Robot", """
            { // comments are fine
              "name": "Robot", "frameWidth": 10, "frameHeight": 8, "faces": "right", "speed": 30, "leaps": false,
              "animations": { "idle": [0], "walk": { "frames": [1, 2], "fps": 4 }, "Dance": { "frames": [3, 4, 5], "fps": 6 } }, }
            """, Solid(30, 16));
        var p = Assert.Single(PackLoader.Load(_folder));
        Assert.Equal(("pack:Robot", PackType.Companion, 6, true), (p.PetId, p.Type, p.Frames.Length, p.FacesRight));
        Assert.Equal(new Talents(true, false, false, true, 30), p.Talents);
        Assert.Equal(["Dance"], p.Tricks);
        Assert.Equal([1, 2, 1], new[] { 0f, 0.3f, 0.6f }.Select(p.Animation("walk").At));
        Assert.Equal(p.Animation("idle"), p.Animation("sleep")); // missing ones fall back
        Assert.All(p.Frames, f => Assert.Equal(80, f.Length));
    }

    [Theory]
    [InlineData("""{"type":"dragon"}""", "companion, visitor or particle")]
    [InlineData("""{"image":"../../secret.png"}""", "same folder")]
    [InlineData("""{"image":"C:\\Windows\\x.png"}""", "same folder")]
    [InlineData("""{"image":"other.png"}""", "missing")]
    [InlineData("""{"frameWidth":500}""", "at most 96")]
    [InlineData("""{"frameWidth":"ten"}""", "should be a number")]
    [InlineData("""{"animations":{"walk":[0,9]}}""", "isn't in the picture")]
    [InlineData("""{"animations":{"walk":7}}""", "list of frames")]
    [InlineData("""{"seasons":["Monsoon"]}""", "not a season")]
    [InlineData("""{"name": oops}""", "near line 1")]
    [InlineData("[]", "start with {")]
    public void Mistakes_are_explained_and_do_not_stop_the_others(string json, string reason)
    {
        Pack("bad", json, Solid(10, 10));
        Pack("good", "{}", Solid(10, 10));
        var problems = new List<string>();
        Assert.Equal("good", Assert.Single(PackLoader.Load(_folder, problems)).Id);
        Assert.Contains(reason, Assert.Single(problems));
        Assert.StartsWith("bad:", problems[0]);
    }

    [Fact]
    public void Examples_and_hidden_folders_are_not_loaded_and_a_missing_folder_is_fine()
    {
        Pack("_example", "{}", Solid(4, 4));
        Pack(".git", "{}", Solid(4, 4));
        Directory.CreateDirectory(Path.Combine(_folder, "empty"));
        var problems = new List<string>();
        Assert.Empty(PackLoader.Load(_folder, problems));
        Assert.Contains("no pack.json", Assert.Single(problems));
        Assert.Empty(PackLoader.Load(Path.Combine(_folder, "nowhere")));
    }

    [Fact]
    public void The_packs_in_the_repository_work()
    {
        string dir = AppContext.BaseDirectory;
        while (!Directory.Exists(Path.Combine(dir, "examples"))) dir = Path.GetDirectoryName(dir)!;
        var problems = new List<string>();
        var packs = PackLoader.Load(Path.Combine(dir, "examples"), problems);
        Assert.Empty(problems);
        Assert.Equal([PackType.Companion, PackType.Visitor, PackType.Particle], packs.Select(p => p.Type).Order());
        Assert.Equal(["peekaboo"], packs[0].Tricks);
    }

    Pack Load(string json, int w = 12, int h = 8)
    {
        Pack("one", json, Solid(w, h));
        return Assert.Single(PackLoader.Load(_folder));
    }

    [Fact]
    public void Custom_particles_replace_the_weather_settle_and_leave_at_once()
    {
        var field = new ParticleField(3) { Pack = Load("""{"type":"particle","frameWidth":6,"fall":300,"drift":80,"size":30}""") };
        field.SetBounds(1920, 1080, 1032, 1);
        var scene = new Scene { Weather = Weather.Autumn, Density = 80, FallSpeed = 3 };
        for (int i = 0; i < 600; i++) field.Update(1 / 30f, scene, 1);
        var all = field.Particles.ToArray();
        Assert.All(all, p => Assert.Equal(Sprite.Custom, p.Sprite));
        Assert.Equal([0, 1], all.Select(p => (int)p.Tint).Distinct().Order());
        Assert.True(field.SettledCount > 10);
        field.StartSweep();
        Assert.True(field.Sweeping);
        field.Pack = null;
        Assert.DoesNotContain(field.Particles.ToArray(), p => p.Sprite == Sprite.Custom);
    }

    [Fact]
    public void Custom_particles_can_pass_by_without_settling()
    {
        var field = new ParticleField(3) { Pack = Load("""{"type":"particle","fall":300,"settles":false}""") };
        field.SetBounds(1920, 1080, 1032, 1);
        for (int i = 0; i < 900; i++) field.Update(1 / 30f, new Scene { Weather = Weather.Autumn, FallSpeed = 3 }, 1);
        Assert.Equal(0, field.SettledCount);
        Assert.True(field.FallingCount > 0);
    }

    [Fact]
    public void Custom_visitors_come_in_their_season_only()
    {
        var pack = Load("""{"type":"visitor","flies":true,"seasons":["Rain"],"frameWidth":6}""");
        int Seen(Weather weather)
        {
            int count = 0;
            for (uint seed = 1; seed < 60; seed++)
            {
                var v = new Visitors(seed * 7919) { Packs = [pack] };
                v.Summon();
                for (int i = 0; i < 40; i++)
                    v.Update(100 + i / 30.0, 1 / 30f, new Habitat { Width = 1920, Ground = 1032, Scale = 1, Weather = weather, CompanionX = float.NaN }, new(), new(), 1);
                if (v.All[0].Pack == pack) { count++; Assert.True(v.All[0].Flies); }
            }
            return count;
        }
        Assert.InRange(Seen(Weather.Rain), 5, 40);
        Assert.Equal(0, Seen(Weather.Snow));
    }

    // ---- share codes

    static CozyConfig Fancy() => new()
    {
        Scene = new() { Weather = Weather.Sakura, Opacity = 72, FallSpeed = 1.35, RampSeconds = 5, Density = 64, Size = 1.25, Wind = -45, Gust = 70, Accumulate = false, FairyLights = true },
        Companion = new() { Size = 2.5, Detailed = false, Pets = [new() { Id = "Cat", Position = 0.2 }, new() { Id = "Mug", Position = 0.5 }, new() { Id = "Gecko", Position = 0.9 }] },
        Friends = new() { Bee = true, Bird = true, AreaX = 0.25, AreaY = 0.6, AreaSize = 0.4 },
    };

    [Fact]
    public void A_code_carries_the_whole_look_and_fits_in_a_chat()
    {
        var sent = Fancy();
        string code = ShareCode.Write(sent);
        Assert.StartsWith("cozy://", code);
        Assert.True(code.Length < 50, code);
        Assert.Matches("^cozy://[A-Za-z0-9_-]+$", code);

        var mine = new CozyConfig { Hotkey = "Ctrl+Alt+J", StartWithWindows = true, Theme = Theme.FrostedMorning, SettleOnWindows = true };
        mine.LocalWeather = new() { Enabled = true, Place = "Oslo" };
        var got = ShareCode.Read($"try this one!! {code} :)", mine)!;
        Assert.Equal(sent.Scene, got.Scene);
        Assert.Equal(sent.Friends, got.Friends);
        Assert.Equal(sent.Companion.Pets, got.Companion.Pets);
        Assert.Equal((2.5, false), (got.Companion.Size, got.Companion.Detailed));
        // Nothing personal changes hands in either direction.
        Assert.Equal(("Ctrl+Alt+J", true, Theme.FrostedMorning, true), (got.Hotkey, got.StartWithWindows, got.Theme, got.SettleOnWindows));
        Assert.Equal((false, "Oslo"), (got.LocalWeather.Enabled, got.LocalWeather.Place));
        Assert.True(mine.LocalWeather.Enabled, "the original must not change");
    }

    [Fact]
    public void Custom_packs_stay_out_of_codes()
    {
        var c = new CozyConfig { Companion = new() { Pets = [new() { Id = "pack:Secret project" }, new() { Id = "Owl", Position = 0.4 }] } };
        c.Scene.Particles = "Secret too";
        var got = ShareCode.Read(ShareCode.Write(c), new())!;
        Assert.Equal("Owl", Assert.Single(got.Companion.Pets).Id);
        Assert.Equal("", got.Scene.Particles);
    }

    [Fact]
    public void Mistyped_cut_and_made_up_codes_are_refused_or_harmless()
    {
        string code = ShareCode.Write(Fancy());
        foreach (var bad in new[] { "", "hello", "cozy://", "cozy://!!!!", code[..^1], code[..^4], "cozy://" + new string('A', 150), "https://example.com" })
            Assert.Null(ShareCode.Read(bad, new()));
        var random = new Random(3);
        int accepted = 0;
        for (int i = 0; i < 20000; i++)
        {
            var chars = code.ToCharArray();
            chars[random.Next(7, chars.Length)] = "ABCxyz019-_"[random.Next(11)];
            if (ShareCode.Read(new(chars), new()) is not { } got) continue;
            if (new string(chars) != code) accepted++;
            var clean = got.Scene with { };
            clean.Sanitize();
            Assert.Equal(clean, got.Scene);
            Assert.InRange(got.Companion.Pets.Count, 0, 3);
            Assert.InRange(got.Companion.Size, 1, 4);
        }
        Assert.True(accepted < 200, $"{accepted} wrong codes accepted");
    }

    // ---- settings

    [Fact]
    public void One_companion_becomes_the_first_of_several()
    {
        var old = CozyConfig.FromJson("""{"version":2,"companion":{"kind":"Fox","position":0.31,"size":2}}""");
        Assert.Equal([new PetSpot { Id = "Fox", Position = 0.31, Size = 2 }], old.Companion.Pets);
        Assert.Equal((2.0, true), (old.Companion.Size, old.Companion.Roam));
        // Flyers used to replace the one on the taskbar, so it does not suddenly come back.
        Assert.Empty(CozyConfig.FromJson("""{"version":2,"companion":{"kind":"Fox"},"friends":{"bee":true}}""").Companion.Pets);

        var messy = CozyConfig.FromJson("""{"version":3,"companion":{"pets":[{"id":"cat"},{"id":"Cat"},null,{"id":"Dragon"},{"id":"7"},{"id":"pack:x","position":9},{"id":"Owl"},{"id":"Mug"}]}}""");
        Assert.Equal(["Cat", "Gecko", "pack:x"], messy.Companion.Pets.Select(p => p.Id));
        Assert.Equal(1, messy.Companion.Pets[2].Position);
        Assert.Equal("Cat", Assert.Single(CozyConfig.FromJson("""{"version":3,"companion":{"pets":[]}}""").Companion.Pets).Id);
        Assert.Equal(messy.ToJson(), CozyConfig.FromJson(messy.ToJson()).ToJson());
    }
}
