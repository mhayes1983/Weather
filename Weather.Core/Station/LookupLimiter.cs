using System.Globalization;
using System.Net;
using System.Net.Sockets;
using Microsoft.Extensions.Options;

namespace Weather.Core.Station;

/// <summary>
/// The site's limits on what can spend the shared Weather Underground quota: station lookups, and stations a browser
/// looked up rather than the configured ones. Each is counted per client in a fixed window. A looked-up station
/// costs one permit the first time a client asks for it in a window, however many endpoints the page then calls,
/// so only cycling through new IDs runs out. Configured stations, Ambient Weather devices and Open-Meteo IDs are
/// never counted, and nor are Open-Meteo lookups, which make no Weather Underground calls. The app doesn't use
/// this, because the phone serves only itself.
/// </summary>
public sealed class LookupLimiter(StationDirectory directory, IOptions<WeatherOptions> options, TimeProvider time)
{
    public const string LookupPath = "/api/stations/lookup";

    /// <summary>The query parameters that name a station: `id` on /api/station, `station` everywhere else.</summary>
    private static readonly string[] StationParameters = ["id", "station"];

    private static readonly TimeSpan PruneEvery = TimeSpan.FromMinutes(1);

    private readonly Lock _gate = new();
    private readonly Dictionary<string, Window> _windows = new(StringComparer.Ordinal);
    private DateTimeOffset _lastPrune = DateTimeOffset.MinValue;

    /// <summary>
    /// The limit an API request falls under, or null when it may go ahead. Query keys match case-insensitively and
    /// every value counts, as ASP.NET binds them, so a blank or second parameter can't hide a station. A request
    /// naming several looked-up stations is charged for each and refused if any is over the limit.
    /// </summary>
    public LimitRefusal? CheckRequest(string client, string path, IEnumerable<KeyValuePair<string, string?>> query)
    {
        var values = query.ToList();
        IEnumerable<string> Values(string name) => values
            .Where(pair => string.Equals(pair.Key, name, StringComparison.OrdinalIgnoreCase))
            .Select(pair => pair.Value)
            .OfType<string>();

        if (string.Equals(path.TrimEnd('/'), LookupPath, StringComparison.OrdinalIgnoreCase))
        {
            // The controller compares the bound value exactly, so anything else is a Weather Underground lookup.
            var sources = Values("source").ToList();
            var openMeteo = sources.Count > 0 && sources.All(source => source == "open-meteo");
            return !openMeteo && CheckLookup(client) is { } wait ? new LimitRefusal(true, wait) : null;
        }

        TimeSpan? longest = null;
        foreach (var id in StationParameters.SelectMany(Values).Where(id => !string.IsNullOrWhiteSpace(id)).Select(id => id.Trim()))
        {
            if (CheckStation(client, id) is { } wait && (longest is null || wait > longest))
            {
                longest = wait;
            }
        }

        return longest is { } retryAfter ? new LimitRefusal(false, retryAfter) : null;
    }

    /// <summary>
    /// The client a request counts against: an IPv4 address, or an IPv6 address's /64 prefix, because one host can
    /// use any address in its /64. IPv4-mapped IPv6 addresses count as IPv4.
    /// </summary>
    public static string ClientKey(IPAddress? address)
    {
        if (address is null)
        {
            return "unknown";
        }

        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }

        if (address.AddressFamily != AddressFamily.InterNetworkV6)
        {
            return address.ToString();
        }

        var bytes = address.GetAddressBytes();
        Array.Clear(bytes, 8, 8);
        return string.Create(CultureInfo.InvariantCulture, $"{new IPAddress(bytes)}/64");
    }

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
            // Ended windows go at most once a minute, so many clients don't make every request scan them all.
            if (now - _lastPrune >= PruneEvery)
            {
                _lastPrune = now;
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

/// <summary>A refused request: which limit, and when to try again, as the server's 429 says it.</summary>
public sealed record LimitRefusal(bool Lookup, TimeSpan RetryAfter)
{
    /// <summary>For the Retry-After header, rounded up so a client never retries too soon.</summary>
    public int RetryAfterSeconds => Math.Max(1, (int)Math.Ceiling(RetryAfter.TotalSeconds));

    public string Detail
    {
        get
        {
            var minutes = Math.Max(1, (int)Math.Ceiling(RetryAfter.TotalMinutes));
            return string.Create(
                CultureInfo.InvariantCulture,
                $"{(Lookup ? "Too many station lookups" : "Too many new stations")} from this address. Try again in {minutes} minute{(minutes == 1 ? "" : "s")}.");
        }
    }
}
