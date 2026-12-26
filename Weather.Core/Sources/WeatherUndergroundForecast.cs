namespace Weather.Core.Sources;

/// <summary>
/// The Weather Underground daily forecast response, shared by the temperature and snow columns
/// so both pages together use one call of the shared quota per ZIP.
/// </summary>
internal static class WeatherUndergroundForecast
{
    /// <summary><paramref name="place"/> is a postalKey or geocode parameter. The key is in the address, so never log it.</summary>
    public static string Url(KeyedSourceOptions settings, string place) =>
        $"https://api.weather.com/v3/wx/forecast/daily/{settings.ForecastDays}day?{place}&units=e&language=en-US&format=json&apiKey={Uri.EscapeDataString(settings.ApiKey!)}";

    public static Task<string> GetJsonAsync(
        IHttpClientFactory httpClientFactory,
        WeatherCache cache,
        KeyedSourceOptions settings,
        string zip,
        CancellationToken cancellationToken) =>
        cache.GetOrCreateAsync(
            $"wu-daily:{zip}",
            async () =>
            {
                var client = httpClientFactory.CreateClient(WeatherHttp.ClientName);
                return (await client.GetStringAsync(Url(settings, $"postalKey={zip}:US"), cancellationToken), TimeSpan.FromMinutes(settings.CacheMinutes));
            });
}
