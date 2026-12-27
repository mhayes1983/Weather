using System.Globalization;
using System.Reflection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Weather.Core;
using Weather.Core.Phone;

namespace Weather.Mobile;

/// <summary>
/// Runs Weather.Core on the phone. Saving setup builds new services, which applies new keys,
/// stations and location together and drops everything cached under the old ones.
/// </summary>
public sealed class AppHost(SettingsStore store)
{
    private IServiceProvider? _services;

    public IReadOnlyList<WeatherStationOptions> DefaultStations { get; private set; } = [];

    public T Get<T>() where T : notnull => _services!.GetRequiredService<T>();

    public async Task LoadAsync()
    {
        var defaults = ReadDefaults();
        DefaultStations = defaults.GetSection(nameof(WeatherOptions.Stations)).Get<List<WeatherStationOptions>>() ?? [];

        var settings = store.Load();
        var weatherUnderground = await store.GetKeyAsync(SettingsStore.WeatherUndergroundKey);
        var weatherApi = await store.GetKeyAsync(SettingsStore.WeatherApiKey);
        var airNow = await store.GetKeyAsync(SettingsStore.AirNowKey);

        var overrides = new Dictionary<string, string?>
        {
            ["WeatherUnderground:ApiKey"] = weatherUnderground,
            ["WeatherApi:ApiKey"] = weatherApi,
            ["AirNow:ApiKey"] = airNow,
            ["MetNorway:UserAgent"] = await store.GetKeyAsync(SettingsStore.MetNorwayUserAgent),
            ["PirateWeather:ApiKey"] = await store.GetKeyAsync(SettingsStore.PirateWeatherKey),
            ["VisualCrossing:ApiKey"] = await store.GetKeyAsync(SettingsStore.VisualCrossingKey),
            ["TomorrowIo:ApiKey"] = await store.GetKeyAsync(SettingsStore.TomorrowIoKey),
        };

        var hasAmbient = await AddAmbientAsync(overrides, settings);
        overrides[nameof(WeatherOptions.HomeStationSource)] =
            (hasAmbient ? HomeStationSource.AmbientWeather : HomeStationSource.OpenMeteo).ToString();

        if (settings is not null)
        {
            var location = settings.Location;
            overrides["DefaultLocation:Zip"] = location.Zip;
            overrides["DefaultLocation:Place"] = location.Place;
            overrides["DefaultLocation:State"] = location.State;
            overrides["DefaultLocation:Latitude"] = location.Latitude.ToString(CultureInfo.InvariantCulture);
            overrides["DefaultLocation:Longitude"] = location.Longitude.ToString(CultureInfo.InvariantCulture);
            overrides["DefaultLocation:TimeZoneId"] = location.TimeZoneId;
        }

        AddStations(overrides, settings, hasWeatherUnderground: !string.IsNullOrWhiteSpace(weatherUnderground));

        var configuration = new ConfigurationBuilder()
            .AddConfiguration(defaults)
            .AddInMemoryCollection(overrides)
            .Build();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddWeatherCore(configuration);

        // Only the app updates itself, so this isn't in AddWeatherCore, which the server shares.
        services.AddSingleton<AppUpdateService>();

        // Requests still running on the old services finish there, so these aren't disposed.
        _services = services.BuildServiceProvider();
    }

    // Every account with both keys, and each device's name, ZIP and whether it's home or hidden.
    private async Task<bool> AddAmbientAsync(Dictionary<string, string?> overrides, AppSettings? settings)
    {
        var accounts = 0;
        foreach (var account in SettingsStore.AmbientAccounts(settings))
        {
            if (await store.GetAmbientKeysAsync(account) is not { } keys)
            {
                continue;
            }

            var prefix = accounts == 0 ? "AmbientWeather" : $"AmbientWeather:Accounts:{accounts - 1}";
            overrides[$"{prefix}:ApiKey"] = keys.ApiKey;
            overrides[$"{prefix}:ApplicationKey"] = keys.ApplicationKey;
            accounts++;
        }

        var stations = settings?.AmbientStations ?? [];
        for (var i = 0; i < stations.Count; i++)
        {
            var station = stations[i];
            overrides[$"AmbientWeather:Stations:{i}:DeviceId"] = station.DeviceId;
            overrides[$"AmbientWeather:Stations:{i}:Name"] = station.Name;
            overrides[$"AmbientWeather:Stations:{i}:Zip"] = station.Zip;
            overrides[$"AmbientWeather:Stations:{i}:Hidden"] = station.Hidden.ToString();
            overrides[$"AmbientWeather:Stations:{i}:Home"] = station.Home.ToString();
        }

        return accounts > 0;
    }

    // Overrides can only replace entries in the file's list, and AddWeatherCore skips blank IDs.
    private void AddStations(Dictionary<string, string?> overrides, AppSettings? settings, bool hasWeatherUnderground)
    {
        var selected = hasWeatherUnderground ? settings?.StationIds ?? [.. DefaultStations.Select(station => station.Id)] : [];

        for (var i = 0; i < DefaultStations.Count; i++)
        {
            if (!selected.Contains(DefaultStations[i].Id, StringComparer.OrdinalIgnoreCase))
            {
                overrides[$"Stations:{i}:Id"] = "";
            }
        }

        var added = hasWeatherUnderground ? settings?.AddedStationIds ?? [] : [];
        for (var i = 0; i < added.Count; i++)
        {
            overrides[$"Stations:{DefaultStations.Count + i}:Id"] = added[i];
        }
    }

    private static IConfiguration ReadDefaults()
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("appsettings.json")!;
        var bytes = new MemoryStream();
        stream.CopyTo(bytes);
        bytes.Position = 0;

        return new ConfigurationBuilder().AddJsonStream(bytes).Build().GetSection(WeatherOptions.SectionName);
    }
}
