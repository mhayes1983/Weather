using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using Microsoft.Extensions.Options;
using Weather.Core.Models;

namespace Weather.Core.Station;

public enum KeyCheckResult
{
    Valid,
    Invalid,
    CouldNotCheck,
}

public sealed record AmbientDeviceSummary(string Id, string? Name);

/// <summary>Tries keys someone has just typed, before they're saved. Each check is one call.</summary>
public sealed class KeyCheck(IHttpClientFactory httpClientFactory, IOptions<WeatherOptions> options, AmbientCatalog? ambient = null)
{
    private const string WeatherUndergroundUrl = "https://api.weather.com/v3/location/near";
    private const string AmbientWeatherUrl = "https://rt.ambientweather.net/v1/devices";
    private const string WeatherApiUrl = "https://api.weatherapi.com/v1/current.json";
    private const string AirNowUrl = "https://www.airnowapi.org/aq/observation/current/ziplatLong";
    private const string TomorrowIoUrl = "https://api.tomorrow.io/v4/weather/realtime";

    public Task<KeyCheckResult> CheckWeatherUndergroundAsync(string apiKey) => CheckAsync(
        $"{WeatherUndergroundUrl}?postalKey={options.Value.DefaultLocation.Zip}:US&product=pws&format=json&apiKey={Uri.EscapeDataString(apiKey)}");

    public Task<KeyCheckResult> CheckAmbientWeatherAsync(string apiKey, string applicationKey) => CheckAsync(
        $"{AmbientWeatherUrl}?apiKey={Uri.EscapeDataString(apiKey)}&applicationKey={Uri.EscapeDataString(applicationKey)}");

    /// <summary>
    /// The devices on an Ambient Weather account, by the IDs <see cref="AmbientCatalog"/> gives them, so
    /// setup can name them. Never their MAC addresses. Null when the keys don't work or can't be checked.
    /// </summary>
    public async Task<IReadOnlyList<AmbientDeviceSummary>?> ListAmbientDevicesAsync(string apiKey, string applicationKey)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(options.Value.SourceTimeoutSeconds));
        try
        {
            // Saved keys use the stations' own account, so these calls queue behind theirs within the key's limit.
            var account = ambient?.FindAccount(apiKey, applicationKey)
                ?? new AmbientAccount(apiKey.Trim(), applicationKey.Trim(), httpClientFactory, options, TimeProvider.System);
            var devices = await account.GetDevicesAsync(timeout.Token);
            return devices.Select(device => new AmbientDeviceSummary(device.DeviceId, device.Name)).ToList();
        }
        catch (Exception exception) when (exception is HttpRequestException or OperationCanceledException or System.Text.Json.JsonException or InvalidOperationException)
        {
            return null;
        }
    }

    public Task<KeyCheckResult> CheckWeatherApiAsync(string apiKey) => CheckAsync(
        $"{WeatherApiUrl}?key={Uri.EscapeDataString(apiKey)}&q={options.Value.DefaultLocation.Zip}&aqi=no");

    public Task<KeyCheckResult> CheckAirNowAsync(string apiKey) => CheckAsync(
        $"{AirNowUrl}?format=application/json&zipCode={options.Value.DefaultLocation.Zip}&api_key={Uri.EscapeDataString(apiKey)}");

    public Task<KeyCheckResult> CheckPirateWeatherAsync(string apiKey) => CheckAsync(
        $"{Sources.PirateWeatherProvider.Endpoint}/{Uri.EscapeDataString(apiKey)}/{Place()}?exclude=minutely,hourly,daily,alerts,day_night");

    public Task<KeyCheckResult> CheckVisualCrossingAsync(string apiKey) => CheckAsync(
        $"{Sources.VisualCrossingProvider.Endpoint}/{Place()}/today?include=current&elements=temp&key={Uri.EscapeDataString(apiKey)}");

    public Task<KeyCheckResult> CheckTomorrowIoAsync(string apiKey) => CheckAsync(
        $"{TomorrowIoUrl}?location={Place()}&apikey={Uri.EscapeDataString(apiKey)}");

    /// <summary>MET Norway answers 403 to a User-Agent it won't serve, so this checks the one typed.</summary>
    public Task<KeyCheckResult> CheckMetNorwayAsync(string userAgent) => CheckAsync(
        $"{Sources.MetNorwayProvider.Endpoint}?lat={Place().Replace(",", "&lon=", StringComparison.Ordinal)}", userAgent);

    private string Place() =>
        string.Create(CultureInfo.InvariantCulture, $"{options.Value.DefaultLocation.Latitude:0.####},{options.Value.DefaultLocation.Longitude:0.####}");

    private async Task<KeyCheckResult> CheckAsync(string url, string? userAgent = null)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(options.Value.SourceTimeoutSeconds));
        try
        {
            var client = httpClientFactory.CreateClient(WeatherHttp.ClientName);
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            // Some services refuse requests that can't take gzip. Only the status is read.
            request.Headers.AcceptEncoding.Add(new StringWithQualityHeaderValue("gzip"));
            if (userAgent is not null)
            {
                request.Headers.TryAddWithoutValidation("User-Agent", userAgent);
            }

            using var response = await client.SendAsync(request, timeout.Token);

            return response.StatusCode switch
            {
                HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden => KeyCheckResult.Invalid,
                _ when response.IsSuccessStatusCode => KeyCheckResult.Valid,
                _ => KeyCheckResult.CouldNotCheck,
            };
        }
        catch (Exception exception) when (exception is HttpRequestException or OperationCanceledException)
        {
            return KeyCheckResult.CouldNotCheck;
        }
    }
}
