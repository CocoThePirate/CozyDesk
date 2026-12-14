using System.Globalization;
using System.Text.Json;

namespace CozyDesk.Core;

/// <summary>What the sky is doing right now, as reported by Open-Meteo.</summary>
/// <param name="Code">WMO weather code.</param>
/// <param name="Wind">Wind speed in km/h.</param>
/// <param name="WindFrom">Compass direction the wind comes from, in degrees.</param>
/// <param name="Gusts">Gust speed in km/h.</param>
public readonly record struct Sky(int Code, bool IsDay, double Wind, double WindFrom, double Gusts);

/// <summary>A place found by name.</summary>
public sealed record Place(string Name, double Latitude, double Longitude);

/// <summary>Turns real weather into a <see cref="Scene"/>. No networking here, so all of it can be tested.</summary>
public static class LocalWeather
{
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    /// <summary>Two decimals is about a kilometre: plenty for weather, and it doesn't pinpoint a home.</summary>
    public static double Blur(double degrees) => Math.Round(degrees, 2);

    public static string ForecastUrl(double latitude, double longitude) => string.Create(Inv,
        $"https://api.open-meteo.com/v1/forecast?latitude={Blur(latitude)}&longitude={Blur(longitude)}&current=weather_code,is_day,wind_speed_10m,wind_direction_10m,wind_gusts_10m");

    public static string SearchUrl(string name) =>
        $"https://geocoding-api.open-meteo.com/v1/search?count=5&language={Uri.EscapeDataString(CultureInfo.CurrentUICulture.TwoLetterISOLanguageName)}&name={Uri.EscapeDataString(name.Trim())}";

    /// <summary>Returns null when the answer is not a usable forecast.</summary>
    public static Sky? ParseForecast(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var now = doc.RootElement.GetProperty("current");
            return new(now.GetProperty("weather_code").GetInt32(), now.GetProperty("is_day").GetInt32() != 0,
                Number(now, "wind_speed_10m"), Number(now, "wind_direction_10m"), Number(now, "wind_gusts_10m"));
        }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException or FormatException) { return null; }
    }

    static double Number(JsonElement parent, string name) =>
        parent.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDouble() : 0;

    public static List<Place> ParsePlaces(string json)
    {
        var places = new List<Place>();
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("results", out var results)) return places;
            foreach (var r in results.EnumerateArray())
            {
                var parts = new List<string>();
                foreach (var key in (ReadOnlySpan<string>)["name", "admin1", "country"])
                    if (r.TryGetProperty(key, out var v) && v.GetString() is { Length: > 0 } text && !parts.Contains(text)) parts.Add(text);
                places.Add(new(string.Join(", ", parts), Blur(r.GetProperty("latitude").GetDouble()), Blur(r.GetProperty("longitude").GetDouble())));
            }
        }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException) { }
        return places;
    }

    /// <summary>
    /// The user's own scene with the weather, amount, speed and wind replaced by the real ones.
    /// Null when nothing is falling and it is not a clear night.
    /// </summary>
    public static Scene? ToScene(in Sky sky, Scene own)
    {
        (Weather Weather, double Density)? match = sky.Code switch
        {
            51 or 56 => (Weather.Rain, 12),
            53 => (Weather.Rain, 20),
            55 or 57 => (Weather.Rain, 30),
            61 or 66 => (Weather.Rain, 30),
            63 => (Weather.Rain, 50),
            65 or 67 => (Weather.Rain, 80),
            80 => (Weather.Rain, 35),
            81 => (Weather.Rain, 60),
            82 or 95 or 96 or 99 => (Weather.Rain, 90),
            77 => (Weather.Snow, 15),
            71 => (Weather.Snow, 25),
            73 or 85 => (Weather.Snow, 50),
            75 or 86 => (Weather.Snow, 92),
            0 or 1 when !sky.IsDay => (Weather.Fireflies, 35),
            _ => null,
        };
        if (match is not { } m) return null;

        // Compass bearings say where wind comes from: a west wind (270) blows to the right.
        double sideways = -Math.Sin(sky.WindFrom * Math.PI / 180) * sky.Wind;
        return own with
        {
            Weather = m.Weather,
            Particles = "",
            Density = m.Density,
            FallSpeed = m.Weather == Weather.Fireflies ? 0.8 : 0.7 + m.Density / 100,
            Wind = Math.Round(Math.Clamp(sideways * 1.5, -100, 100)),
            Gust = Math.Round(Math.Clamp((sky.Gusts - sky.Wind) * 2.5, 10, 100)),
        };
    }

    public static string Describe(in Sky sky) => sky.Code switch
    {
        0 => sky.IsDay ? "Sunny" : "Clear night",
        1 => sky.IsDay ? "Mostly sunny" : "Mostly clear night",
        2 => "Partly cloudy",
        3 => "Cloudy",
        45 or 48 => "Foggy",
        51 or 53 or 55 or 56 or 57 => "Drizzle",
        61 or 66 or 80 => "Light rain",
        63 or 81 => "Rain",
        65 or 67 or 82 => "Heavy rain",
        71 or 77 => "Light snow",
        73 or 85 => "Snow",
        75 or 86 => "Heavy snow",
        95 or 96 or 99 => "Thunderstorm",
        _ => "Dry",
    };
}
