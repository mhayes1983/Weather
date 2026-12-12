using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Weather.Core.Models;
using Weather.Core.Sources;
using Weather.Core.Station;

namespace Weather.Core.Nearby;

/// <summary>
/// Outdoor air quality. AirNow's monitors are measured, so they're used when there's a key and an area
/// reports nearby; otherwise Open-Meteo's CAMS model, always marked as modelled. A failure hides the card.
/// </summary>
public sealed class AirQualityService(
    StationPlaces places,
    IHttpClientFactory httpClientFactory,
    WeatherCache cache,
    IOptions<WeatherOptions> options,
    TimeProvider timeProvider,
    ILogger<AirQualityService> logger)
{
    public const string OpenMeteoEndpoint = "https://air-quality-api.open-meteo.com/v1/air-quality";
    public const string AirNowEndpoint = "https://www.airnowapi.org/aq";

    /// <summary>Returns null when the ID is badly formed.</summary>
    public async Task<AirReport?> GetAsync(string? stationId = null)
    {
        if (await places.FindAsync(stationId) is not { } place)
        {
            return null;
        }

        if (place.Location is not { } location)
        {
            return new AirReport(place.Station.Name, place.Status, place.Message, null, [], []);
        }

        var modelTask = GetModelAsync(location, place.Station.Id);
        var observedTask = GetAirNowAsync(location, place.Station.Id);
        await Task.WhenAll(modelTask, observedTask);

        var (modelCurrent, hours) = modelTask.Result ?? (null, []);
        var (observed, forecast) = observedTask.Result ?? (null, []);
        var current = observed ?? modelCurrent;
        return current is null
            ? new AirReport(place.Station.Name, SourceStatus.Error, "Air quality couldn't be loaded.", null, [], [])
            : new AirReport(place.Station.Name, SourceStatus.Ok, null, current, hours, forecast);
    }

    private async Task<(AirReading? Current, IReadOnlyList<AirHour> Hours)?> GetModelAsync(GeoPoint location, string stationId)
    {
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(options.Value.SourceTimeoutSeconds));
            var fields = string.Join(',', OutdoorAir.ModelFields.Select(pollutant => pollutant.Field));
            var url = string.Create(
                CultureInfo.InvariantCulture,
                $"{OpenMeteoEndpoint}?latitude={location.Latitude:F4}&longitude={location.Longitude:F4}&current=us_aqi,{fields}&hourly=us_aqi&timezone=auto&forecast_days=2");
            var json = await OpenMeteoRequests.GetSharedAsync(
                httpClientFactory,
                cache,
                string.Create(CultureInfo.InvariantCulture, $"air-model:{location.Latitude:F4},{location.Longitude:F4}"),
                url,
                TimeSpan.FromHours(1),
                timeout.Token);

            using var document = JsonDocument.Parse(json);
            return OutdoorAir.ReadModel(document.RootElement, timeProvider.GetUtcNow());
        }
        catch (Exception exception)
        {
            logger.LogWarning("Modelled air for {Id} failed: {Error}", stationId, exception.GetType().Name);
            return null;
        }
    }

    // Without a key there's nothing to ask, which isn't a failure: the model stands in.
    // The reading and the forecast are separate calls, and one failing never drops the other.
    private async Task<(AirReading? Current, IReadOnlyList<AirForecastDay> Forecast)?> GetAirNowAsync(GeoPoint location, string stationId)
    {
        var key = options.Value.AirNow.ApiKey;
        if (string.IsNullOrWhiteSpace(key))
        {
            return null;
        }

        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(options.Value.SourceTimeoutSeconds));
        // AirNow's reporting agencies decide how far a reading may come from, so there's no distance to send.
        var place = string.Create(CultureInfo.InvariantCulture, $"latitude={location.Latitude:F4}&longitude={location.Longitude:F4}&api_key={Uri.EscapeDataString(key)}");
        var ttl = TimeSpan.FromMinutes(Math.Max(1, options.Value.AirNow.CacheMinutes));
        var cacheKey = string.Create(CultureInfo.InvariantCulture, $"airnow:{location.Latitude:F4},{location.Longitude:F4}");

        var observedTask = ReadAirNowAsync(
            stationId, "reading", $"{cacheKey}:current", $"{AirNowEndpoint}/observation/current/ziplatLong?format=application/json&{place}", ttl, OutdoorAir.ReadAirNowCurrent, timeout.Token);
        var forecastTask = ReadAirNowAsync(
            stationId, "forecast", $"{cacheKey}:forecast", $"{AirNowEndpoint}/forecast/current/?format=application/json&{place}", ttl, OutdoorAir.ReadAirNowForecast, timeout.Token);
        await Task.WhenAll(observedTask, forecastTask);
        return (observedTask.Result, forecastTask.Result ?? []);
    }

    private async Task<T?> ReadAirNowAsync<T>(
        string stationId, string part, string cacheKey, string url, TimeSpan ttl, Func<JsonElement, T?> read, CancellationToken cancellationToken)
        where T : class
    {
        try
        {
            using var document = JsonDocument.Parse(await GetStringAsync(cacheKey, url, ttl, cancellationToken));
            return read(document.RootElement);
        }
        catch (Exception exception)
        {
            logger.LogWarning("AirNow {Part} for {Id} failed: {Error}", part, stationId, exception.GetType().Name);
            return null;
        }
    }

    // The key is in the query string, which is why the weather client doesn't log URLs.
    private Task<string> GetStringAsync(string key, string url, TimeSpan ttl, CancellationToken cancellationToken) =>
        cache.GetOrCreateAsync(key, async () =>
            (await httpClientFactory.CreateClient(WeatherHttp.ClientName).GetStringAsync(url, cancellationToken), ttl));
}

public static class OutdoorAir
{
    /// <summary>The EPA's categories, 1 Good to 6 Hazardous.</summary>
    public static (int Number, string Name) Category(int aqi)
    {
        var number = aqi switch
        {
            <= 50 => 1,
            <= 100 => 2,
            <= 150 => 3,
            <= 200 => 4,
            <= 300 => 5,
            _ => 6,
        };
        return (number, CategoryNames[number - 1]);
    }

    private static readonly string[] CategoryNames =
        ["Good", "Moderate", "Unhealthy for sensitive groups", "Unhealthy", "Very unhealthy", "Hazardous"];

    private static readonly Dictionary<string, string> AirNowPollutants = new(StringComparer.OrdinalIgnoreCase)
    {
        ["O3"] = "Ozone",
        ["OZONE"] = "Ozone",
        ["PM2.5"] = "PM2.5",
        ["PM10"] = "PM10",
        ["NO2"] = "Nitrogen dioxide",
        ["CO"] = "Carbon monoxide",
        ["SO2"] = "Sulphur dioxide",
    };

    /// <summary>Open-Meteo's AQI for each pollutant, to say which leads.</summary>
    public static readonly (string Field, string Name)[] ModelFields =
    [
        ("us_aqi_pm2_5", "PM2.5"),
        ("us_aqi_pm10", "PM10"),
        ("us_aqi_ozone", "Ozone"),
        ("us_aqi_nitrogen_dioxide", "Nitrogen dioxide"),
        ("us_aqi_carbon_monoxide", "Carbon monoxide"),
        ("us_aqi_sulphur_dioxide", "Sulphur dioxide"),
    ];

    /// <summary>Open-Meteo's current AQI, led by its worst pollutant, and the next 24 hours.</summary>
    public static (AirReading? Current, IReadOnlyList<AirHour> Hours) ReadModel(JsonElement root, DateTimeOffset now)
    {
        var offset = TimeSpan.FromSeconds(root.GetProperty("utc_offset_seconds").GetInt32());
        AirReading? current = null;
        if (root.TryGetProperty("current", out var values) && Whole(values, "us_aqi") is { } aqi)
        {
            var worst = ModelFields
                .Select(pollutant => (pollutant.Name, Value: Whole(values, pollutant.Field)))
                .Where(pollutant => pollutant.Value is not null)
                .OrderByDescending(pollutant => pollutant.Value)
                .Select(pollutant => pollutant.Name)
                .FirstOrDefault();
            var (number, name) = Category(aqi);
            current = new AirReading(aqi, number, name, worst, true, null, Local(values.GetProperty("time").GetString()!, offset));
        }

        var hours = new List<AirHour>();
        if (root.TryGetProperty("hourly", out var hourly))
        {
            var times = hourly.GetProperty("time");
            var aqis = hourly.GetProperty("us_aqi");
            var from = now.AddHours(-1);
            for (var i = 0; i < times.GetArrayLength() && i < aqis.GetArrayLength() && hours.Count < 24; i++)
            {
                var time = new DateTimeOffset(DateTime.ParseExact(times[i].GetString()!, "yyyy-MM-dd'T'HH:mm", CultureInfo.InvariantCulture), offset);
                if (time > from && aqis[i].ValueKind == JsonValueKind.Number)
                {
                    var value = (int)Math.Round(aqis[i].GetDouble());
                    hours.Add(new AirHour(Local(times[i].GetString()!, offset), value, Category(value).Number));
                }
            }
        }

        return (current, hours);
    }

    // AirNow's field names differ in case between its documentation and its responses, so they're matched either way.
    private static readonly string[] AqiFields = ["nowcastAQI", "AQI"];

    /// <summary>AirNow's current readings for the location, led by its worst pollutant, or null when none reports.</summary>
    public static AirReading? ReadAirNowCurrent(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Array)
        {
            throw new InvalidOperationException("AirNow returned no observations.");
        }

        var worst = root.EnumerateArray()
            .Where(item => Whole(item, AqiFields) is >= 0 && ReadCategory(item, 0).Number is not 0)
            .OrderByDescending(item => Whole(item, AqiFields))
            .FirstOrDefault();
        if (worst.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        var aqi = Whole(worst, AqiFields)!.Value;
        var (number, name) = ReadCategory(worst, aqi);
        var reporting = Text(worst, "reportingAreaName", "ReportingArea");
        var site = Text(worst, "siteName");
        var area = reporting is null ? site : site is null ? reporting : $"{reporting} ({site})";
        var observed = Text(worst, "dateObserved")?.Trim() is { Length: > 0 } date && Hour(worst) is { } hour
            ? string.Create(CultureInfo.InvariantCulture, $"{date}T{hour:00}:00 {Text(worst, "localTimeZone")}").Trim()
            : null;
        return new AirReading(aqi, number, name, Pollutant(worst), false, area, observed);
    }

    /// <summary>AirNow's forecast, the worst pollutant for each date. An AQI of -1 means only a category was forecast.</summary>
    /// <remarks>Category 7, Unavailable, is left out.</remarks>
    public static IReadOnlyList<AirForecastDay> ReadAirNowForecast(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Array)
        {
            throw new InvalidOperationException("AirNow returned no forecast.");
        }

        return root.EnumerateArray()
            .Select(item =>
            {
                var date = DateOnly.TryParse(Text(item, "dateValid", "DateForecast")?.Trim(), CultureInfo.InvariantCulture, out var parsed) ? parsed : (DateOnly?)null;
                var aqi = Whole(item, "aqi") is { } value and >= 0 ? value : (int?)null;
                var (number, name) = ReadCategory(item, aqi ?? 0);
                var action = Property(item, "actionDay") is { ValueKind: JsonValueKind.True };
                if (number == 0)
                {
                    date = null;
                }
                return (date, Day: new AirForecastDay(default, aqi, number, name, Pollutant(item), action));
            })
            .Where(item => item.date is not null)
            .GroupBy(item => item.date!.Value)
            .OrderBy(group => group.Key)
            .Select(group =>
            {
                var ranked = group.OrderByDescending(item => item.Day.Category).ThenByDescending(item => item.Day.Aqi ?? -1).Select(item => item.Day).ToList();
                var worst = ranked[0];
                // A pollutant is named only when it's clearly the worst, never for a tie such as two categories without a number.
                var tied = ranked.Count > 1 && ranked[1].Category == worst.Category && ranked[1].Aqi == worst.Aqi;
                return worst with { Date = group.Key, Pollutant = tied ? null : worst.Pollutant, ActionDay = group.Any(item => item.Day.ActionDay) };
            })
            .ToList();
    }

    // AirNow's own category wins, because a forecast may give one without an AQI. Its seventh, Unavailable, comes back as 0.
    private static (int Number, string Name) ReadCategory(JsonElement item, int aqi)
    {
        var number = Whole(item, "categoryNumber")
            ?? (Property(item, "Category") is { ValueKind: JsonValueKind.Object } category ? Whole(category, "Number") : null);
        if (number is null && Text(item, "aqiCategoryName", "categoryName") is { } categoryName)
        {
            var index = Array.FindIndex(CategoryNames, known => known.Equals(categoryName.Trim(), StringComparison.OrdinalIgnoreCase));
            number = index >= 0 ? index + 1 : 7;
        }

        return number switch
        {
            >= 1 and <= 6 => (number.Value, CategoryNames[number.Value - 1]),
            null => Category(aqi),
            _ => (0, "Unavailable"),
        };
    }

    private static int? Hour(JsonElement item) =>
        Property(item, "hourObserved") switch
        {
            { ValueKind: JsonValueKind.Number } number => number.GetInt32(),
            { ValueKind: JsonValueKind.String } text when int.TryParse(text.GetString()!.Split(':')[0], CultureInfo.InvariantCulture, out var hour) => hour,
            _ => null,
        };

    private static string? Pollutant(JsonElement item) =>
        Text(item, "parameterName") is { } parameter ? AirNowPollutants.GetValueOrDefault(parameter, parameter) : null;

    private static JsonElement? Property(JsonElement item, string name)
    {
        if (item.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        foreach (var property in item.EnumerateObject())
        {
            if (property.NameEquals(name) || property.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
            {
                return property.Value;
            }
        }

        return null;
    }

    private static int? Whole(JsonElement item, params string[] names) =>
        names.Select(name => Property(item, name)).FirstOrDefault(value => value is { ValueKind: JsonValueKind.Number }) is { } found
            ? (int)Math.Round(found.GetDouble())
            : null;

    private static string? Text(JsonElement item, params string[] names) =>
        names.Select(name => Property(item, name)).FirstOrDefault(value => value is { ValueKind: JsonValueKind.String }) is { } found
            ? found.GetString()
            : null;

    private static string Local(string time, TimeSpan offset) =>
        new DateTimeOffset(DateTime.ParseExact(time, "yyyy-MM-dd'T'HH:mm", CultureInfo.InvariantCulture), offset)
            .ToString("yyyy-MM-dd'T'HH:mmzzz", CultureInfo.InvariantCulture);

}
