using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.Options;
using Weather.Core.Models;
using Weather.Core.Sources;

namespace Weather.Core.DailyForecast;

/// <summary>Half of a Weather Underground day: 7am to 7pm, or 7pm to 7am. <c>Icon</c> is null when its code has no sky.</summary>
public sealed record UndergroundPart(
    string? Conditions,
    string? Icon,
    string? Narrative,
    int? PrecipChancePercent,
    double? PrecipIn,
    double? SnowIn,
    double? WindMph,
    int? WindDirectionDegrees,
    double? UvIndex);

/// <summary>
/// The high is the daytime's and the low the night's after it, as Weather Underground's own site shows them. The
/// calendar ones run midnight to midnight. <c>Day</c> is null for today once it's over, and so is its high.
/// </summary>
public sealed record UndergroundDay(int? HighF, int? LowF, int? CalendarHighF, int? CalendarLowF, UndergroundPart? Day, UndergroundPart? Night);

/// <summary>
/// Weather Underground's daily forecast for a station's location: 6 dates, which is all the key allows. It has no
/// hourly forecast, because every hourly endpoint returns 401.
/// </summary>
public sealed class WeatherUndergroundOutlook(IHttpClientFactory httpClientFactory, IOptions<WeatherOptions> options)
{
    private KeyedSourceOptions Settings => options.Value.WeatherUnderground;

    public bool HasKey => !string.IsNullOrWhiteSpace(Settings.ApiKey);

    public TimeSpan CacheDuration => TimeSpan.FromMinutes(Settings.CacheMinutes);

    public async Task<IReadOnlyDictionary<DateOnly, UndergroundDay>> GetAsync(GeoPoint location, CancellationToken cancellationToken)
    {
        // Not every station has a ZIP, so this goes by coordinates.
        var place = string.Create(CultureInfo.InvariantCulture, $"geocode={location.Latitude:0.####},{location.Longitude:0.####}");
        var client = httpClientFactory.CreateClient(WeatherHttp.ClientName);
        return Read(await client.GetStringAsync(WeatherUndergroundForecast.Url(Settings, place), cancellationToken));
    }

    internal static Dictionary<DateOnly, UndergroundDay> Read(string json)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        var dates = root.GetProperty("validTimeLocal");
        var parts = root.GetProperty("daypart")[0];
        var days = new Dictionary<DateOnly, UndergroundDay>();
        for (var i = 0; i < dates.GetArrayLength(); i++)
        {
            // Dates look like 2026-10-30T07:00:00-0400.
            var date = DateOnly.ParseExact(dates[i].GetString()![..10], "yyyy-MM-dd", CultureInfo.InvariantCulture);
            days[date] = new UndergroundDay(
                Whole(root, "temperatureMax", i),
                Whole(root, "temperatureMin", i),
                Whole(root, "calendarDayTemperatureMax", i),
                Whole(root, "calendarDayTemperatureMin", i),
                ReadPart(parts, 2 * i),
                ReadPart(parts, (2 * i) + 1));
        }

        return days;
    }

    // A part that's over has null for every value.
    private static UndergroundPart? ReadPart(JsonElement parts, int index) =>
        Number(parts, "temperature", index) is null
            ? null
            : new UndergroundPart(
                // Phrases such as "PM Thunderstorms/Wind" need the spaces to wrap on a phone.
                Text(parts, "wxPhraseLong", index)?.Replace("/", " / "),
                Icon(Whole(parts, "iconCode", index)),
                Text(parts, "narrative", index),
                Whole(parts, "precipChance", index),
                Number(parts, "qpf", index),
                Number(parts, "qpfSnow", index),
                Number(parts, "windSpeed", index),
                Whole(parts, "windDirection", index),
                Number(parts, "uvIndex", index));

    /// <summary>
    /// Our icon for a Weather Underground icon code (0 to 47). Null for codes that aren't a sky: breezy, windy,
    /// frigid and not available.
    /// </summary>
    public static string? Icon(int? code) => code switch
    {
        // Tornado, tropical storm, hurricane, thunderstorms, and rain with hail.
        >= 0 and <= 4 or 35 or 37 or 38 or 47 => "storm",

        // Rain and snow, rain and sleet, wintry mix, freezing drizzle, freezing rain, hail and sleet.
        5 or 6 or 7 or 8 or 10 or 17 or 18 => "sleet",
        9 => "drizzle",
        11 or 12 or 39 or 40 or 45 => "rain",
        13 or 14 or 15 or 16 or 41 or 42 or 43 or 46 => "snow",

        // Dust, fog, haze and smoke.
        >= 19 and <= 22 => "fog",
        26 or 27 or 28 => "cloudy",
        29 => "partly-cloudy-night",
        30 => "partly-cloudy",
        31 => "clear-night",
        32 or 36 => "clear",
        33 => "mostly-clear-night",
        34 => "mostly-clear",
        _ => null,
    };

    /// <summary>
    /// An Open-Meteo day with Weather Underground's values where it has them. A day whose day part is over (today,
    /// from the afternoon) takes only the high and low, because what's left covers just the night, and its high is
    /// then the calendar day's. The calendar high and low are kept beside them for the almanac. Sun times are
    /// never replaced, because the almanac's daylight is worked out from them.
    /// </summary>
    public static ForecastDay Merge(ForecastDay day, UndergroundDay? underground)
    {
        if (underground is null)
        {
            return day;
        }

        var merged = day with
        {
            HighF = underground.HighF ?? underground.CalendarHighF ?? day.HighF,
            LowF = underground.LowF ?? underground.CalendarLowF ?? day.LowF,
            CalendarHighF = underground.CalendarHighF ?? day.CalendarHighF,
            CalendarLowF = underground.CalendarLowF ?? day.CalendarLowF,
            WeatherUnderground = true,
        };
        if (underground.Day is not { } daytime)
        {
            return merged;
        }

        UndergroundPart[] parts = underground.Night is { } night ? [daytime, night] : [daytime];
        var windiest = parts.Where(part => part.WindMph is not null).MaxBy(part => part.WindMph);
        return merged with
        {
            Conditions = daytime.Conditions ?? day.Conditions,
            Icon = daytime.Icon ?? day.Icon,
            PrecipChancePercent = parts.Max(part => part.PrecipChancePercent) ?? day.PrecipChancePercent,
            PrecipIn = Total(parts, part => part.PrecipIn) ?? day.PrecipIn,
            SnowIn = Total(parts, part => part.SnowIn) ?? day.SnowIn,
            WindMph = windiest?.WindMph ?? day.WindMph,
            WindDirectionDegrees = windiest is null ? day.WindDirectionDegrees : windiest.WindDirectionDegrees,
            UvIndex = daytime.UvIndex ?? day.UvIndex,
        };
    }

    private static double? Total(UndergroundPart[] parts, Func<UndergroundPart, double?> amount)
    {
        var amounts = parts.Select(amount).OfType<double>().ToList();
        return amounts.Count == 0 ? null : Math.Round(amounts.Sum(), 2);
    }

    private static JsonElement? Value(JsonElement section, string name, int index) =>
        section.TryGetProperty(name, out var values) && values.ValueKind == JsonValueKind.Array && index < values.GetArrayLength()
            ? values[index]
            : null;

    private static double? Number(JsonElement section, string name, int index) =>
        Value(section, name, index) is { ValueKind: JsonValueKind.Number } value ? value.GetDouble() : null;

    private static int? Whole(JsonElement section, string name, int index) =>
        Number(section, name, index) is { } value ? Temperature.ToWholeDegrees(value) : null;

    private static string? Text(JsonElement section, string name, int index) =>
        Value(section, name, index) is { ValueKind: JsonValueKind.String } value && value.GetString() is { Length: > 0 } text ? text : null;
}
