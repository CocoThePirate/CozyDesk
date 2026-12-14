using CozyDesk.Core;

namespace CozyDesk.Tests;

public sealed class CompanionArtTests
{
    static uint[] Frame(CompanionKind kind, Weather weather, int tick, int pettedAt = -1000)
    {
        var px = new uint[CompanionArt.Width * CompanionArt.Height];
        PetPainter.Compose(px, new uint[px.Length], CompanionArt.Width, CompanionArt.Height, false, new(kind, Pose.Sit, weather, tick, pettedAt));
        return px;
    }

    [Fact]
    public void Every_companion_draws_in_every_weather_and_stays_premultiplied()
    {
        foreach (var kind in Enum.GetValues<CompanionKind>())
            foreach (var weather in Enum.GetValues<Weather>())
                for (int tick = 0; tick < 120; tick++)
                {
                    var px = Frame(kind, weather, tick, tick % 20);
                    Assert.True(px.Count(p => p != 0) > 60);
                    foreach (uint p in px)
                        Assert.True((p >> 16 & 255) <= p >> 24 && (p >> 8 & 255) <= p >> 24 && (p & 255) <= p >> 24);
                }
    }

    [Fact]
    public void Cat_curls_up_in_rain_and_bats_at_snow()
    {
        Assert.NotEqual(Frame(CompanionKind.Cat, Weather.Fireflies, 41), Frame(CompanionKind.Cat, Weather.Rain, 41));
        Assert.NotEqual(Frame(CompanionKind.Cat, Weather.Fireflies, 41), Frame(CompanionKind.Cat, Weather.Snow, 41));
    }

    [Fact]
    public void Owl_wakes_at_night_and_the_red_panda_sleeps_on()
    {
        foreach (var (kind, changes) in new[] { (CompanionKind.Owl, true), (CompanionKind.RedPanda, false), (CompanionKind.Cat, false) })
        {
            uint[] day = new uint[40 * 44], night = new uint[40 * 44];
            CompanionArt.Compose(day, kind, Weather.Snow, 5, -1000);
            CompanionArt.Compose(night, kind, Weather.Snow, 5, -1000, true);
            Assert.Equal(changes, !day.AsSpan().SequenceEqual(night));
            DetailedArt.Compose(day, 40, 44, kind, Weather.Snow, 5, -1000);
            DetailedArt.Compose(night, 40, 44, kind, Weather.Snow, 5, -1000, true);
            Assert.Equal(changes, !day.AsSpan().SequenceEqual(night));
        }
    }

    [Fact]
    public void Petting_shows_a_heart_for_a_moment()
    {
        Assert.NotEqual(Frame(CompanionKind.Fox, Weather.Snow, 100), Frame(CompanionKind.Fox, Weather.Snow, 100, 98));
        Assert.Equal(Frame(CompanionKind.Fox, Weather.Snow, 100), Frame(CompanionKind.Fox, Weather.Snow, 100, 50));
    }
}
