using Weather.Core.Models;

namespace Weather.Core;

public sealed class WeatherOptions
{
    public const string SectionName = "Weather";

    public ForecastLocation DefaultLocation { get; set; } = new();
    public HomeStationSource HomeStationSource { get; set; } = HomeStationSource.AmbientWeather;
    public int AboveAverageF { get; set; } = 6;
    public int BelowAverageF { get; set; } = 6;
    public int ForecastDays { get; set; } = 16;
    public int SourceTimeoutSeconds { get; set; } = 15;
    public int FreeSourceCacheMinutes { get; set; } = 60;
    public int ErrorRetryMinutes { get; set; } = 5;
    public int AlertCacheMinutes { get; set; } = 2;

    /// <summary>Shorter than the page's minute refresh, so its next check asks NWS again.</summary>
    public int AlertErrorRetrySeconds { get; set; } = 30;

    /// <summary>A week of Ambient Weather history is about 7 calls at one a second, so it gets longer than other sources.</summary>
    public int WeekHistoryTimeoutSeconds { get; set; } = 60;

    public RateLimitOptions RateLimits { get; set; } = new();
    public string UserAgent { get; set; } = "WeatherTable/1.0 (personal forecast comparison)";
    public KeyedSourceOptions WeatherUnderground { get; set; } = new() { ForecastDays = 5, CacheMinutes = 60 };

    /// <summary>WeatherAPI.com, used for snow only. Its free plan forecasts 3 days.</summary>
    public KeyedSourceOptions WeatherApi { get; set; } = new() { ForecastDays = 3, CacheMinutes = 60 };

    /// <summary>AirNow, for measured outdoor air quality. Without a key, Open-Meteo's model is used.</summary>
    public KeyedSourceOptions AirNow { get; set; } = new() { CacheMinutes = 60 };

    /// <summary>
    /// MET Norway's Locationforecast needs no key, but its terms ask every client to identify itself with a contact,
    /// so it's off until <see cref="MetNorwayOptions.UserAgent"/> is set. Nothing is filled in for you.
    /// </summary>
    public MetNorwayOptions MetNorway { get; set; } = new();

    /// <summary>Pirate Weather: 7 days of hours. The free plan allows 10,000 calls a month.</summary>
    public KeyedSourceOptions PirateWeather { get; set; } = new() { CacheMinutes = 60 };

    /// <summary>Visual Crossing works without a key (2 days of hours, then daily totals); a key gives 15 days of hours.</summary>
    public KeyedSourceOptions VisualCrossing { get; set; } = new() { CacheMinutes = 60 };

    /// <summary>Tomorrow.io: 5 days of hours. The free plan allows 25 calls an hour and 500 a day.</summary>
    public KeyedSourceOptions TomorrowIo { get; set; } = new() { CacheMinutes = 60 };

    /// <summary>The towns the Snow Forecast page starts with, in column order.</summary>
    public List<SnowTownOptions> SnowTowns { get; set; } = [];
    public AmbientWeatherOptions AmbientWeather { get; set; } = new();
    public List<WeatherStationOptions> Stations { get; set; } = [];
    public WeatherUndergroundStationOptions WeatherUndergroundStations { get; set; } = new();
    public OpenMeteoStationOptions OpenMeteoStations { get; set; } = new();
}

public enum HomeStationSource
{
    AmbientWeather,
    OpenMeteo,
}

public sealed class WeatherStationOptions
{
    public string Id { get; set; } = "";
    public string? Name { get; set; }

    /// <summary>Fills the Temperature Forecast ZIP box when this is the current station.</summary>
    public string? Zip { get; set; }
}

public sealed class SnowTownOptions
{
    public string Name { get; set; } = "";
    public string Zip { get; set; } = "";
}

public sealed class WeatherUndergroundStationOptions
{
    public int CurrentCacheMinutes { get; set; } = 5;
    public int HistoryCacheMinutes { get; set; } = 15;
    public int OfflineAfterMinutes { get; set; } = 30;
}

public sealed class OpenMeteoStationOptions
{
    public int CurrentCacheMinutes { get; set; } = 15;
    public int HistoryCacheMinutes { get; set; } = 60;
    public int OfflineAfterMinutes { get; set; } = 180;
    public int SkyTimeoutMilliseconds { get; set; } = 3000;
}

public sealed class AmbientWeatherOptions
{
    /// <summary>The first account's keys. More accounts go in <see cref="Accounts"/>.</summary>
    public string? ApiKey { get; set; }
    public string? ApplicationKey { get; set; }

    /// <summary>The home station's device, when it isn't the first account's first device.</summary>
    public string? MacAddress { get; set; }
    public string Name { get; set; } = "Home station";

    /// <summary>More Ambient Weather accounts. Every device on every account is shown.</summary>
    public List<AmbientAccountOptions> Accounts { get; set; } = [];

    /// <summary>Names, ZIPs and order for devices, and which is home or hidden.</summary>
    public List<AmbientStationOptions> Stations { get; set; } = [];
    public int CurrentCacheSeconds { get; set; } = 60;
    public int HistoryCacheMinutes { get; set; } = 5;
    public int OfflineAfterMinutes { get; set; } = 15;
    public int RequestSpacingMilliseconds { get; set; } = 1100;

    /// <summary>How long the list of devices is kept before the accounts are asked again.</summary>
    public int DiscoveryCacheMinutes { get; set; } = 60;
}

public sealed class AmbientAccountOptions
{
    public string? ApiKey { get; set; }
    public string? ApplicationKey { get; set; }
}

/// <summary>
/// Settings for one Ambient Weather device, matched by its MAC address or by the station ID the
/// app shows for it. The MAC address is only read from configuration and never leaves Core.
/// </summary>
public sealed class AmbientStationOptions
{
    public string? MacAddress { get; set; }
    public string? DeviceId { get; set; }
    public string? Name { get; set; }

    /// <summary>Locates the station's forecasts, alerts and almanac. Without one, only home has a location.</summary>
    public string? Zip { get; set; }
    public bool Hidden { get; set; }
    public bool Home { get; set; }
}

/// <summary>
/// The site's per-client limits on what spends the shared Weather Underground quota (<see cref="Station.LookupLimiter"/>).
/// Over a limit, the server answers 429 with Retry-After. The app has no limits, because the phone serves only itself.
/// </summary>
public sealed class RateLimitOptions
{
    public bool Enabled { get; set; } = true;

    /// <summary>A lookup can make up to 11 calls, so this allows at most about 110 an hour per client.</summary>
    public int LookupsPerWindow { get; set; } = 10;

    /// <summary>Looked-up Weather Underground stations a client may open per window, each counted once.</summary>
    public int NewStationsPerWindow { get; set; } = 30;

    public int WindowMinutes { get; set; } = 60;
}

public sealed class MetNorwayOptions
{
    /// <summary>An app name and a contact, such as "WeatherTable/1.0 you@example.com", as MET Norway's terms require.</summary>
    public string? UserAgent { get; set; }
    public int CacheMinutes { get; set; } = 60;
}

public sealed class KeyedSourceOptions
{
    public string? ApiKey { get; set; }
    public int ForecastDays { get; set; }
    public int CacheMinutes { get; set; }
}
