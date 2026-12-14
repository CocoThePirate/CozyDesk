using CozyDesk.Core;

namespace CozyDesk.Tests;

public sealed class LocalWeatherTests
{
    static Scene? Show(int code, bool day, Scene? own = null) => LocalWeather.ToScene(new Sky(code, day, 10, 270, 20), own ?? new());

    [Theory]
    [InlineData(51, Weather.Rain)]
    [InlineData(65, Weather.Rain)]
    [InlineData(95, Weather.Rain)]
    [InlineData(71, Weather.Snow)]
    [InlineData(86, Weather.Snow)]
    public void Rain_and_snow_match_day_and_night(int code, Weather expected)
    {
        Assert.Equal(expected, Show(code, true)!.Weather);
        Assert.Equal(expected, Show(code, false)!.Weather);
    }

    [Fact]
    public void Fireflies_come_out_only_on_clear_nights()
    {
        Assert.Equal(Weather.Fireflies, Show(0, false)!.Weather);
        Assert.Null(Show(0, true));
        Assert.Null(Show(3, false));
        Assert.Null(Show(45, false));
    }

    [Fact]
    public void Heavier_weather_is_denser_and_heavy_snow_is_a_blizzard()
    {
        Assert.True(Show(61, true)!.Density < Show(63, true)!.Density && Show(63, true)!.Density < Show(65, true)!.Density);
        Assert.True(Show(75, true)!.IsBlizzard);
        Assert.False(Show(73, true)!.IsBlizzard);
    }

    [Fact]
    public void The_users_own_touches_are_kept()
    {
        var own = new Scene { Weather = Weather.Sakura, Opacity = 55, Size = 2, FairyLights = true, Accumulate = false };
        var scene = Show(73, true, own)!;
        Assert.Equal((55, 2, true, false), (scene.Opacity, scene.Size, scene.FairyLights, scene.Accumulate));
        Assert.Equal(Weather.Sakura, own.Weather);
    }

    [Fact]
    public void Wind_blows_away_from_where_it_comes_from()
    {
        Assert.True(LocalWeather.ToScene(new(73, true, 30, 270, 40), new())!.Wind > 30);   // westerly: to the right
        Assert.True(LocalWeather.ToScene(new(73, true, 30, 90, 40), new())!.Wind < -30);
        Assert.Equal(100, LocalWeather.ToScene(new(73, true, 300, 270, 400), new())!.Wind);
    }

    [Fact]
    public void Every_code_gives_a_scene_within_limits()
    {
        for (int code = -1; code < 120; code++)
        {
            var sky = new Sky(code, code % 2 == 0, code * 7, code * 31, code * 9);
            Assert.NotEmpty(LocalWeather.Describe(sky));
            if (LocalWeather.ToScene(sky, new()) is not { } scene) continue;
            var clean = scene with { };
            clean.Sanitize();
            Assert.Equal(clean, scene);
        }
    }

    [Fact]
    public void Forecasts_are_parsed_and_nonsense_is_refused()
    {
        var sky = LocalWeather.ParseForecast("""{"current":{"weather_code":73,"is_day":0,"wind_speed_10m":8.3,"wind_direction_10m":49,"wind_gusts_10m":13.7}}""");
        Assert.Equal(new Sky(73, false, 8.3, 49, 13.7), sky);
        foreach (var bad in new[] { "", "<html>", "[]", "{}", """{"current":{}}""", """{"current":{"weather_code":"x","is_day":1}}""", """{"current":5}""", """{"error":true}""" })
            Assert.Null(LocalWeather.ParseForecast(bad));
    }

    [Fact]
    public void Places_are_parsed_named_and_rounded()
    {
        var places = LocalWeather.ParsePlaces("""{"results":[{"name":"Oslo","latitude":59.91273,"longitude":10.74609,"country":"Norway","admin1":"Oslo"},{"name":"Oslo","latitude":48.2,"longitude":-97.1,"country":"United States","admin1":"Minnesota"}]}""");
        Assert.Equal([new("Oslo, Norway", 59.91, 10.75), new("Oslo, Minnesota, United States", 48.2, -97.1)], places);
        Assert.Empty(LocalWeather.ParsePlaces("""{"generationtime_ms":0.1}"""));
        Assert.Empty(LocalWeather.ParsePlaces("oops"));
    }

    [Fact]
    public void Addresses_are_safe_in_any_language_and_blur_the_position()
    {
        var before = System.Globalization.CultureInfo.CurrentCulture;
        try
        {
            System.Globalization.CultureInfo.CurrentCulture = new("de-DE");
            string url = LocalWeather.ForecastUrl(59.912734, -10.746092);
            Assert.Contains("latitude=59.91&longitude=-10.75&", url);
        }
        finally { System.Globalization.CultureInfo.CurrentCulture = before; }
        Assert.EndsWith("name=S%C3%A3o%20Paulo%26x%3D1", LocalWeather.SearchUrl(" São Paulo&x=1 "));
    }

    [Fact]
    public void New_settings_survive_saving_and_old_files_get_quiet_defaults()
    {
        var old = CozyConfig.FromJson("""{"version":2,"scene":{"weather":"Rain"}}""");
        Assert.False(old.LocalWeather.Active);
        Assert.False(old.SettleOnWindows);
        Assert.True(old.FrostedCorners);

        old.LocalWeather = new() { Enabled = true, Place = "Oslo", Latitude = 59.91, Longitude = 10.75 };
        old.SettleOnWindows = true;
        old.Companion.Kind = CompanionKind.RedPanda;
        var back = CozyConfig.FromJson(old.ToJson());
        Assert.Equal(old.LocalWeather, back.LocalWeather);
        Assert.True(back.SettleOnWindows && back.Companion.Kind == CompanionKind.RedPanda);
        Assert.False(CozyConfig.FromJson("""{"version":2,"localWeather":{"enabled":true,"place":null,"latitude":900}}""").LocalWeather.Active);
    }
}
