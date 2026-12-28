using System.Globalization;
using System.Net;
using System.Text.Json;
using Weather.Core.Models;

namespace Weather.Core.Alerts;

public sealed class NwsAlerts(IHttpClientFactory httpClientFactory, TimeProvider timeProvider)
{
    private const string Endpoint = "https://api.weather.gov/alerts/active";
    private const int MaxAttempts = 3;
    private static readonly string[] SeverityOrder = ["Extreme", "Severe", "Moderate", "Minor"];

    /// <summary>A first request that stalls is dropped after this, so the retry has the rest of the caller's time.</summary>
    public TimeSpan FirstAttemptTimeout { get; init; } = TimeSpan.FromSeconds(5);

    /// <summary>The wait before the first retry. The second waits twice as long.</summary>
    public TimeSpan RetryDelay { get; init; } = TimeSpan.FromMilliseconds(500);

    public async Task<IReadOnlyList<WeatherAlert>> GetAsync(GeoPoint location, CancellationToken cancellationToken)
    {
        // NWS redirects requests with more than four decimal places.
        var url = string.Create(
            CultureInfo.InvariantCulture,
            $"{Endpoint}?point={location.Latitude:0.####},{location.Longitude:0.####}&status=actual&message_type=alert,update");

        using var document = await FetchAsync(url, cancellationToken);

        var now = timeProvider.GetUtcNow();
        return document.RootElement.GetProperty("features").EnumerateArray()
            .Select(feature => feature.GetProperty("properties"))
            .Select(ReadAlert)
            .Where(alert => alert.Ends is null || DateTimeOffset.Parse(alert.Ends, CultureInfo.InvariantCulture) > now)
            .OrderBy(alert => SeverityRank(alert.Severity))
            .ThenBy(alert => alert.Ends is null ? DateTimeOffset.MaxValue : DateTimeOffset.Parse(alert.Ends, CultureInfo.InvariantCulture))
            .ToList();
    }

    // Single requests to NWS fail now and then, and with no last good data to show, each failure
    // would say alerts are unavailable.
    private async Task<JsonDocument> FetchAsync(string url, CancellationToken cancellationToken)
    {
        var client = httpClientFactory.CreateClient(WeatherHttp.ClientName);
        for (var attempt = 1; ; attempt++)
        {
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            if (attempt == 1)
            {
                limit.CancelAfter(FirstAttemptTimeout);
            }

            try
            {
                return JsonDocument.Parse(await client.GetStringAsync(url, limit.Token));
            }
            catch (Exception exception) when (attempt < MaxAttempts && !cancellationToken.IsCancellationRequested && IsTransient(exception))
            {
                await Task.Delay(RetryDelay * attempt, cancellationToken);
            }
        }
    }

    // Any other 4xx, including 429, would only be refused again.
    private static bool IsTransient(Exception exception) => exception switch
    {
        HttpRequestException { StatusCode: { } status } => (int)status >= 500 || status == HttpStatusCode.RequestTimeout,
        HttpRequestException or IOException or OperationCanceledException or JsonException => true,
        _ => false,
    };

    private static WeatherAlert ReadAlert(JsonElement properties) => new(
        properties.GetProperty("id").GetString()!,
        properties.GetProperty("event").GetString()!,
        Text(properties, "severity") ?? "Unknown",
        Text(properties, "headline"),
        Text(properties, "description"),
        Text(properties, "instruction"),
        Text(properties, "onset") ?? Text(properties, "effective"),
        Text(properties, "ends"),
        Replaced(properties));

    /// <summary>
    /// An update (extended, changed or upgraded wording) gets a new ID and lists the messages it replaces in
    /// <c>references</c>, so the app can tell it from a new alert. Null for anything but an update.
    /// </summary>
    private static IReadOnlyList<string>? Replaced(JsonElement properties) =>
        Text(properties, "messageType") == "Update"
        && properties.TryGetProperty("references", out var references)
        && references.ValueKind == JsonValueKind.Array
            ? references.EnumerateArray()
                .Select(reference => reference.TryGetProperty("identifier", out var id) && id.ValueKind == JsonValueKind.String ? id.GetString() : null)
                .OfType<string>()
                .ToList()
            : null;

    private static int SeverityRank(string severity)
    {
        var rank = Array.IndexOf(SeverityOrder, severity);
        return rank < 0 ? SeverityOrder.Length : rank;
    }

    private static string? Text(JsonElement properties, string name) =>
        properties.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;
}
