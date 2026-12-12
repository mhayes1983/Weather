using Microsoft.Extensions.Options;

namespace Weather.Core.Station;

/// <summary>
/// The site's limits on what can spend the shared Weather Underground quota: station lookups, and stations a browser
/// looked up rather than the configured ones. Each is counted per client in a fixed window. A looked-up station
/// costs one permit the first time a client asks for it in a window, however many endpoints the page then calls,
/// so only cycling through new IDs runs out. Configured stations, Ambient Weather devices and Open-Meteo IDs are
/// never counted. The app doesn't use this, because the phone serves only itself.
/// </summary>
public sealed class LookupLimiter(StationDirectory directory, IOptions<WeatherOptions> options, TimeProvider time)
{
    /// <summary>Past this many clients, those whose windows have ended are dropped.</summary>
    private const int PruneAbove = 10_000;

    private readonly Lock _gate = new();
    private readonly Dictionary<string, Window> _windows = new(StringComparer.Ordinal);

    private RateLimitOptions Limits => options.Value.RateLimits;

    /// <summary>Null when the lookup may go ahead, otherwise how long until it may.</summary>
    public TimeSpan? CheckLookup(string client) =>
        Limits.Enabled ? Admit(client, Limits.LookupsPerWindow, station: null) : null;

    /// <summary>Null when the request may go ahead, otherwise how long until it may.</summary>
    public TimeSpan? CheckStation(string client, string? stationId) =>
        Limits.Enabled && IsCounted(stationId) ? Admit(client, Limits.NewStationsPerWindow, stationId!.ToUpperInvariant()) : null;

    /// <summary>A Weather Underground station a browser looked up, which is all that's counted.</summary>
    public bool IsCounted(string? stationId) =>
        stationId is not null
        && StationDirectory.IsValidId(stationId)
        && !directory.IsConfigured(stationId);

    private TimeSpan? Admit(string client, int limit, string? station)
    {
        var now = time.GetUtcNow();
        var length = TimeSpan.FromMinutes(Math.Max(1, Limits.WindowMinutes));
        lock (_gate)
        {
            if (_windows.Count > PruneAbove)
            {
                foreach (var ended in _windows.Where(pair => pair.Value.Start + length <= now).Select(pair => pair.Key).ToList())
                {
                    _windows.Remove(ended);
                }
            }

            var key = station is null ? $"lookup|{client}" : $"station|{client}";
            if (!_windows.TryGetValue(key, out var window) || window.Start + length <= now)
            {
                window = new Window(now);
                _windows[key] = window;
            }

            if (station is not null && window.Stations.Contains(station))
            {
                return null;
            }

            if (window.Count >= limit)
            {
                return window.Start + length - now;
            }

            window.Count++;
            if (station is not null)
            {
                window.Stations.Add(station);
            }

            return null;
        }
    }

    private sealed class Window(DateTimeOffset start)
    {
        public DateTimeOffset Start { get; } = start;
        public int Count { get; set; }
        public HashSet<string> Stations { get; } = new(StringComparer.Ordinal);
    }
}
