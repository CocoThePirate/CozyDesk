using System.Net.Http;
using CozyDesk.Core;

namespace CozyDesk.Engine;

/// <summary>Asks Open-Meteo about the sky every 15 minutes, and only while it is wanted. Sends nothing but rounded coordinates.</summary>
sealed class SkyWatch
{
    const double Interval = 15 * 60, RetryAfter = 2 * 60, StaleAfter = 3 * 3600;

    Task<string?>? _request;
    (double Latitude, double Longitude) _where;
    double _next, _seenAt;
    Sky? _sky;
    bool _failed;

    /// <summary>The latest report, or null when there is none recent enough to trust.</summary>
    public Sky? Current { get; private set; }
    public bool Failed => _failed;

    public void Update(Mirror settings, double now)
    {
        if (!settings.Active) { Current = null; _next = 0; return; }
        var where = (settings.Latitude, settings.Longitude);
        if (where != _where)
        {
            _where = where;
            _sky = null;
            _request = null; // an answer about the old place is dropped
            _next = 0;
            _failed = false;
        }
        if (_request is { IsCompleted: true } done)
        {
            _request = null;
            var sky = done.Result is { } json ? LocalWeather.ParseForecast(json) : null;
            _failed = sky is null;
            if (sky is not null) (_sky, _seenAt) = (sky, now);
            _next = now + (_failed ? RetryAfter : Interval);
        }
        else if (_request is null && now >= _next) _request = Task.Run(() => Fetch(LocalWeather.ForecastUrl(where.Latitude, where.Longitude)));
        Current = _sky is not null && now - _seenAt < StaleAfter ? _sky : null;
    }

    /// <summary>Returns null on any network trouble.</summary>
    public static async Task<string?> Fetch(string url)
    {
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(15), MaxResponseContentBufferSize = 1 << 20 };
            http.DefaultRequestHeaders.UserAgent.ParseAdd("CozyDesk"); // GitHub insists on a name
            return await http.GetStringAsync(url).ConfigureAwait(false);
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException) { return null; }
    }
}
