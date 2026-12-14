using CozyDesk.Core;

namespace CozyDesk.Tests;

public sealed class SweepTests
{
    static ParticleField Pile(Weather weather, float seconds, bool autoMelt = false)
    {
        var field = new ParticleField(7);
        field.SetBounds(1920, 1080, 1032, 1);
        Run(field, weather, seconds, 1, autoMelt);
        return field;
    }

    static void Run(ParticleField field, Weather weather, float seconds, float intensity = 1, bool autoMelt = false)
    {
        var scene = new Scene { Weather = weather, Density = 100, FallSpeed = 3 };
        for (float t = 0; t < seconds; t += 1 / 30f)
        {
            field.Update(1 / 30f, scene, intensity, autoMelt);
            Assert.InRange(field.Count, 0, ParticleField.Capacity);
            foreach (float h in field.Pile) Assert.InRange(h, 0, field.MaxPile);
        }
    }

    [Fact]
    public void Without_melting_everything_stays_until_swept()
    {
        var snow = Pile(Weather.Snow, 60);
        float depth = snow.Pile.ToArray().Average();
        Run(snow, Weather.Snow, 60, 0); // it stops snowing
        Assert.InRange(snow.Pile.ToArray().Average(), depth * 0.9f, depth * 1.2f);

        var leaves = Pile(Weather.Autumn, 20); // before the taskbar is full
        int settled = leaves.SettledCount;
        Run(leaves, Weather.Autumn, 60, 0); // longer than leaves last when melting is on
        Assert.True(leaves.SettledCount >= settled);
    }

    [Fact]
    public void Tractor_clears_the_snow()
    {
        var field = Pile(Weather.Snow, 90);
        Assert.True(field.Pile.ToArray().Average() > 8);
        field.StartSweep();
        Assert.Equal(Sweeper.Tractor, field.Sweeper);
        Run(field, Weather.Snow, 3, 0);
        Assert.True(field.Sweeping);
        int behind = (int)((field.SweepX - 60) / ParticleField.PileColumnWidth), ahead = (int)((field.SweepX + 200) / ParticleField.PileColumnWidth);
        Assert.True(field.Pile[..behind].ToArray().Average() < 1);
        Assert.True(field.Pile[ahead..].ToArray().Average() > 8);
        Run(field, Weather.Snow, 12, 0);
        Assert.False(field.Sweeping);
        Assert.True(field.Pile.ToArray().Average() < 1);
    }

    [Theory]
    [InlineData(Weather.Autumn)]
    [InlineData(Weather.Sakura)]
    public void Raker_takes_every_leaf_and_petal(Weather weather)
    {
        var field = Pile(weather, 90);
        Assert.True(field.SettledCount > 100);
        field.StartSweep();
        Assert.Equal(Sweeper.Raker, field.Sweeper);
        Run(field, weather, 25, 0);
        Assert.False(field.Sweeping);
        Assert.True(field.SettledCount < 10, $"{field.SettledCount} left");
    }

    [Fact]
    public void Full_taskbar_makes_room_instead_of_overflowing()
    {
        var field = Pile(Weather.Autumn, 600);
        Assert.InRange(field.SettledCount, ParticleField.MaxSettled - 40, ParticleField.MaxSettled);
    }

    [Fact]
    public void Nothing_to_sweep_in_rain_or_after_clearing()
    {
        var field = Pile(Weather.Rain, 2);
        field.StartSweep();
        Assert.False(field.Sweeping);
        Assert.False(new Scene { Weather = Weather.Rain }.CanSweep);
        Assert.False(new Scene { Accumulate = false }.CanSweep);
        Assert.True(new Scene { Weather = Weather.Sakura }.CanSweep);

        var snow = Pile(Weather.Snow, 2);
        snow.StartSweep();
        snow.Clear();
        Assert.False(snow.Sweeping);
    }

    [Fact]
    public void Sweeping_allocates_nothing()
    {
        var field = Pile(Weather.Autumn, 60);
        var scene = new Scene { Weather = Weather.Autumn };
        field.StartSweep();
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 300; i++) field.Update(1 / 30f, scene, 1, false);
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    [Fact]
    public void Sweepers_are_drawn_grounded_and_animated()
    {
        foreach (var who in Enum.GetValues<Sweeper>())
        {
            var a = new uint[SweeperArt.Width * SweeperArt.Height];
            var b = new uint[a.Length];
            SweeperArt.Compose(a, who, 0);
            SweeperArt.Compose(b, who, 2);
            Assert.NotEqual(a, b);
            Assert.Contains(a[^(SweeperArt.Width * 2)..], c => c != 0);
        }
    }

    [Fact]
    public void Detailed_companions_draw_at_every_size_mood_and_stay_premultiplied()
    {
        for (double size = CompanionArt.DetailedFrom; size <= 4; size += 0.25)
        {
            int w = (int)Math.Round(CompanionArt.Width * size), h = (int)Math.Round(CompanionArt.Height * size);
            var px = new uint[w * h];
            foreach (var kind in Enum.GetValues<CompanionKind>())
                foreach (var weather in Enum.GetValues<Weather>())
                    for (float t = 0; t < 100; t += 9.5f)
                    {
                        PetPainter.Compose(px, new uint[px.Length], w, h, true, new(kind, Pose.Sit, weather, t, t % 19));
                        Assert.True(px.Count(p => p != 0) > px.Length / 5);
                        foreach (uint p in px)
                            Assert.True((p >> 16 & 255) <= p >> 24 && (p >> 8 & 255) <= p >> 24 && (p & 255) <= p >> 24);
                    }
        }
    }

    [Fact]
    public void New_settings_default_sensibly_and_are_repaired()
    {
        var old = CozyConfig.FromJson("""{"version":2,"companion":{"kind":"Fox"}}""");
        Assert.Equal(1, old.Companion.Size);
        Assert.True(old.Companion.Detailed);
        Assert.False(old.AutoMelt);
        Assert.Equal(4, CozyConfig.FromJson("""{"version":2,"companion":{"size":99}}""").Companion.Size);
    }
}
