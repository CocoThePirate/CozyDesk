using CozyDesk.Core;

namespace CozyDesk.Tests;

public sealed class SimulationTests
{
    const float W = 1920, H = 1080, Ground = 1032;

    static ParticleField Run(Scene scene, float seconds, float intensity = 1, ParticleField? field = null, Action<ParticleField>? check = null)
    {
        if (field is null)
        {
            field = new(42);
            field.SetBounds(W, H, Ground, 1);
        }
        for (float t = 0; t < seconds; t += 1 / 30f)
        {
            field.Update(1 / 30f, scene, intensity);
            check?.Invoke(field);
        }
        return field;
    }

    public static TheoryData<Weather> AllWeather => [.. Enum.GetValues<Weather>()];

    [Theory, MemberData(nameof(AllWeather))]
    public void Worst_case_stays_in_bounds_and_within_the_pool(Weather weather)
    {
        var scene = new Scene { Weather = weather, Density = 100, Size = 2.5, Wind = 100, Gust = 100, FallSpeed = 3 };
        Run(scene, 40, check: f =>
        {
            Assert.InRange(f.Count, 0, ParticleField.Capacity);
            Assert.InRange(f.SettledCount, 0, ParticleField.MaxSettled);
            foreach (ref readonly var p in f.Particles)
            {
                Assert.True(p.X >= -p.Size - 0.01f && p.X <= W + p.Size + 0.01f, $"x={p.X}");
                Assert.True(p.Y <= H + p.Size && p.Y >= -H * 0.1f - p.Size, $"y={p.Y}");
                Assert.InRange(p.Alpha, 0, 1);
                Assert.True(float.IsFinite(p.Rotation));
            }
            foreach (float h in f.Pile) Assert.InRange(h, 0, f.MaxPile);
        });
    }

    [Theory, MemberData(nameof(AllWeather))]
    public void Population_settles_at_the_target(Weather weather)
    {
        var scene = new Scene { Weather = weather, Density = 50 };
        Assert.Equal(ParticleField.TargetCount(weather, 50, W, H, 1), Run(scene, 10).FallingCount);
    }

    [Theory, MemberData(nameof(AllWeather))]
    public void Update_allocates_nothing(Weather weather)
    {
        var scene = new Scene { Weather = weather, Density = 100 };
        var field = Run(scene, 5);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 600; i++) field.Update(1 / 60f, scene, 1);
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    [Fact]
    public void Density_is_monotonic_and_spans_gentle_to_blizzard()
    {
        int last = 0;
        for (int d = 1; d <= 100; d++)
        {
            int n = ParticleField.TargetCount(Weather.Snow, d, W, H, 1);
            Assert.True(n >= last);
            last = n;
        }
        Assert.InRange(ParticleField.TargetCount(Weather.Snow, 1, W, H, 1), 1, 10);
        Assert.True(last > 1000);
    }

    [Fact]
    public void Snow_piles_up_then_melts_after_the_weather_changes()
    {
        var scene = new Scene { Weather = Weather.Snow, Density = 80, FallSpeed = 2 };
        var field = Run(scene, 90);
        Assert.True(field.HasPile);
        float depth = field.Pile.ToArray().Average();
        Assert.True(depth > 2, $"average depth {depth}");
        Run(scene with { Weather = Weather.Fireflies }, 40, field: field);
        Assert.False(field.HasPile);
    }

    [Fact]
    public void A_long_blizzard_leaves_rolling_drifts_not_a_flat_slab()
    {
        var pile = Run(new() { Weather = Weather.Snow, Density = 100, FallSpeed = 3 }, 180).Pile.ToArray();
        Assert.True(pile.Max() - pile.Min() > 6, $"{pile.Min()}..{pile.Max()}");
        Assert.True(pile.Average() > 5);
    }

    [Fact]
    public void No_accumulation_when_turned_off()
    {
        Assert.False(Run(new() { Weather = Weather.Snow, Density = 80, FallSpeed = 3, Accumulate = false }, 30).HasPile);
        Assert.Equal(0, Run(new() { Weather = Weather.Autumn, Density = 80, FallSpeed = 3, Accumulate = false }, 30).SettledCount);
    }

    [Fact]
    public void Leaves_settle_on_the_taskbar() =>
        Assert.True(Run(new() { Weather = Weather.Autumn, Density = 60, FallSpeed = 2 }, 30).SettledCount > 10);

    [Fact]
    public void Field_empties_when_intensity_falls_to_zero()
    {
        var scene = new Scene { Weather = Weather.Snow, Accumulate = false };
        var field = Run(scene, 5);
        Assert.Equal(0, Run(scene, 2, 0, field).Count);
    }

    [Fact]
    public void Wind_pushes_the_way_it_says()
    {
        Assert.True(Run(new() { Wind = 80, Gust = 0 }, 1).WindSpeed > 0);
        Assert.True(Run(new() { Wind = -80, Gust = 0 }, 1).WindSpeed < 0);
    }

    [Fact]
    public void Long_stalls_and_bad_time_steps_are_harmless()
    {
        var scene = new Scene();
        var field = Run(scene, 3);
        float y = field.Particles[0].Y;
        field.Update(500, scene, 1);
        Assert.True(Math.Abs(field.Particles[0].Y - y) < 50);
        field.Update(float.NaN, scene, 1);
        field.Update(-1, scene, 1);
        Assert.True(float.IsFinite(field.Particles[0].Y));
    }

    [Fact]
    public void Synth_is_silent_when_muted_and_audible_without_clipping()
    {
        var synth = new SoundSynth();
        var buffer = new short[64000];
        synth.Fill(buffer, new() { Muted = true }, true);
        Assert.DoesNotContain(buffer, s => s != 0);

        var loud = new Sound { Muted = false, Volume = 100, Rain = 100, Fire = 100, Wind = 100 };
        synth.Fill(buffer, loud, true);
        long before = GC.GetAllocatedBytesForCurrentThread();
        synth.Fill(buffer, loud, true);
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
        double rms = Math.Sqrt(buffer.Average(s => (double)s * s));
        Assert.InRange(rms, 500, 20000);
        Assert.True(buffer.Count(s => Math.Abs((int)s) > 31500) < buffer.Length / 100);
    }
}
