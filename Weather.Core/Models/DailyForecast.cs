using System.Text.Json.Serialization;

namespace Weather.Core.Models;

public sealed record GeoPoint(double Latitude, double Longitude);

/// <summary><c>WeatherUnderground</c> is true when it supplied the high and low, so the page can credit it.</summary>
public sealed record ForecastDay(
    DateOnly Date,
    string Conditions,
    string Icon,
    int? HighF,
    int? LowF,
    int? PrecipChancePercent,
    double? PrecipIn,
    double? SnowIn,
    double? WindMph,
    int? WindDirectionDegrees,
    double? UvIndex,
    string? Sunrise,
    string? Sunset,
    bool HasHourly,
    bool WeatherUnderground = false)
{
    /// <summary>
    /// Midnight to midnight, for the almanac, whose normals and records are measured that way. Open-Meteo's values
    /// already are. Weather Underground's high and low are the daytime's and the following night's, and its amounts
    /// run 7am to 7am with no calendar version, so those stay Open-Meteo's here. Not in the API.
    /// </summary>
    [JsonIgnore]
    public int? CalendarHighF { get; init; } = HighF;

    /// <inheritdoc cref="CalendarHighF"/>
    [JsonIgnore]
    public int? CalendarLowF { get; init; } = LowF;

    /// <inheritdoc cref="CalendarHighF"/>
    [JsonIgnore]
    public double? CalendarPrecipIn { get; init; } = PrecipIn;

    /// <inheritdoc cref="CalendarHighF"/>
    [JsonIgnore]
    public double? CalendarSnowIn { get; init; } = SnowIn;
}

public sealed record ForecastHour(
    string Time,
    string Conditions,
    string Icon,
    int? TemperatureF,
    int? FeelsLikeF,
    int? PrecipChancePercent,
    double? PrecipIn,
    double? SnowIn,
    int? CloudCoverPercent,
    int? DewPointF,
    int? HumidityPercent,
    double? WindMph,
    int? WindDirectionDegrees,
    double? PressureInHg);

public sealed record PeriodPrecip(int? ChancePercent, double? AmountIn, double? SnowIn);

public sealed record MoonInfo(string? Phase, int? IlluminationPercent, string? Moonrise, string? Moonset);

/// <summary>USNO's answer for one date. Times are local "HH:mm", and any can be missing.</summary>
public sealed record UsnoDay(string? Sunrise, string? Sunset, MoonInfo Moon);

public sealed record DiscussionSection(string Title, IReadOnlyList<string> Paragraphs);

/// <summary>The local NWS office's Area Forecast Discussion. <c>Office</c> is its code, such as GYX.</summary>
public sealed record ForecastDiscussion(string Office, DateTimeOffset IssuedAt, IReadOnlyList<DiscussionSection> Sections);

/// <summary><c>Discussion</c> is null when there isn't one to show.</summary>
public sealed record DiscussionReport(ForecastDiscussion? Discussion);

public sealed record DailyForecastReport(
    string StationName,
    SourceStatus Status,
    string? Message,
    DateOnly? Today,
    IReadOnlyList<ForecastDay> Days);

/// <summary>Descriptions come from Weather Underground where the flags say so, and otherwise from NWS.</summary>
public sealed record ForecastDayDetail(
    string StationName,
    ForecastDay Day,
    string? DayDescription,
    string? NightDescription,
    PeriodPrecip? DayPrecip,
    PeriodPrecip? NightPrecip,
    MoonInfo? Moon,
    IReadOnlyList<ForecastHour> Hours,
    DateOnly? PreviousDate,
    DateOnly? NextDate,
    bool DayFromWeatherUnderground = false,
    bool NightFromWeatherUnderground = false);
