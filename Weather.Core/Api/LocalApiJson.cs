using System.Text.Json;
using System.Text.Json.Serialization;
using Weather.Core.Models;

namespace Weather.Core.Api;

// Source generated, because trimming on Android removes what reflection needs.
[JsonSourceGenerationOptions(JsonSerializerDefaults.Web, UseStringEnumConverter = true)]
[JsonSerializable(typeof(ForecastTable))]
[JsonSerializable(typeof(IReadOnlyList<StationSummary>))]
[JsonSerializable(typeof(StationMatch))]
[JsonSerializable(typeof(StationReport))]
[JsonSerializable(typeof(StationWeekHistory))]
[JsonSerializable(typeof(AlertReport))]
[JsonSerializable(typeof(DailyForecastReport))]
[JsonSerializable(typeof(ForecastDayDetail))]
[JsonSerializable(typeof(DiscussionReport))]
[JsonSerializable(typeof(AccuracyReport))]
[JsonSerializable(typeof(NowcastReport))]
[JsonSerializable(typeof(AirReport))]
[JsonSerializable(typeof(AuroraReport))]
[JsonSerializable(typeof(RiverReport))]
[JsonSerializable(typeof(AlmanacReport))]
[JsonSerializable(typeof(SnowTable))]
[JsonSerializable(typeof(SnowHourly))]
[JsonSerializable(typeof(IReadOnlyList<SnowTownSummary>))]
[JsonSerializable(typeof(SnowAlertReport))]
[JsonSerializable(typeof(SnowReportTable))]
[JsonSerializable(typeof(LocalApiProblem))]
internal sealed partial class LocalApiJson : JsonSerializerContext;
