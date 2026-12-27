using System.Globalization;
using System.Text.Json;
using Weather.Core.Api;
using Weather.Core.Locations;
using Weather.Core.Models;
using Weather.Core.Phone;
using Weather.Core.Station;

namespace Weather.Mobile;

/// <summary>
/// What the React client can call. Values cross as strings, and keys only ever go one way:
/// the client is told whether a key is saved, never what it is.
/// </summary>
public sealed class AppBridge(AppHost host, SettingsStore store, PhoneState phone, AppUpdater updater)
{
    /// <summary>
    /// The client's default station, the name the person gave it (if any) and its unit, for the widget and the
    /// background refresh, which can't read the WebView's storage. Sent whenever any of them changes.
    /// </summary>
    public void SetPhoneDisplay(string stationId, string? stationName, string unit)
    {
        bool changed;
        lock (PhoneRefresh.Gate)
        {
            changed = phone.StationId != stationId;
            var givenName = string.IsNullOrWhiteSpace(stationName) ? null : stationName;
            var renamed = givenName != phone.StationName;
            phone.StationId = stationId;
            phone.StationName = givenName;
            phone.Celsius = unit == "C";
            if (changed)
            {
                // A new station needs its own values, and may need a different interval.
                phone.Widget = WidgetValues.Empty with { StationName = givenName };
                phone.SeenAlerts = new Dictionary<string, string>();
            }
            else if (renamed && givenName is not null)
            {
                // A rename shows at once; removing a name waits for the next refresh, which knows the station's own.
                phone.Widget = phone.Widget with { StationName = givenName };
            }
        }

        var context = Android.App.Application.Context;
        WeatherWidget.Redraw(context);
        StatusBarTemperature.Update(context, phone);
        if (changed)
        {
            _ = WatchSync.ClearWeatherAsync(context);
        }

        _ = WatchSync.SendSettingsAsync(context, phone);
        PhoneWork.Schedule(context, refreshNow: changed);
    }

    /// <summary>The phone's notification settings, and whether Android lets the app post notifications.</summary>
    public string GetPhoneSettings() =>
        JsonSerializer.Serialize(
            new PhoneSettings(
                phone.AlertsEnabled,
                AlertNotifier.CanNotify(Android.App.Application.Context),
                phone.StatusBarEnabled,
                phone.MorningEnabled,
                phone.MorningTime.ToString("HH:mm", CultureInfo.InvariantCulture),
                phone.WatchEnabled,
                phone.WatchShowsDays),
            AppJson.Default.PhoneSettings);

    /// <summary>Turning alerts on asks for permission to notify, on Android 13 and later, at that moment.</summary>
    public async Task<string> SetAlertNotifications(string value)
    {
        var enabled = value == "true";
        await AskToNotifyAsync(enabled);
        phone.AlertsEnabled = enabled;
        PhoneWork.Schedule(Android.App.Application.Context, refreshNow: enabled);
        return GetPhoneSettings();
    }

    /// <summary>The temperature in the status bar, drawn from the widget's values and refreshed with them.</summary>
    public async Task<string> SetStatusBar(string value)
    {
        var enabled = value == "true";
        await AskToNotifyAsync(enabled);
        phone.StatusBarEnabled = enabled;
        var context = Android.App.Application.Context;
        StatusBarTemperature.Update(context, phone);
        PhoneWork.Schedule(context, refreshNow: enabled);
        return GetPhoneSettings();
    }

    /// <summary>The morning summary and its time, as HH:mm in the phone's local time.</summary>
    public async Task<string> SetMorningSummary(string value, string time)
    {
        var enabled = value == "true";
        await AskToNotifyAsync(enabled);
        phone.MorningEnabled = enabled;
        if (TimeOnly.TryParseExact(time, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var at))
        {
            phone.MorningTime = at;
        }

        MorningSummary.Schedule(Android.App.Application.Context, phone, AndroidX.Work.ExistingWorkPolicy.Replace!);
        return GetPhoneSettings();
    }

    /// <summary>
    /// Whether the watch is sent the weather, and whether its columns show days rather than hours. Turning it off
    /// removes what was sent.
    /// </summary>
    public string SetWatch(string value, string days)
    {
        var enabled = value == "true";
        var turnedOn = enabled && !phone.WatchEnabled;
        phone.WatchEnabled = enabled;
        phone.WatchShowsDays = days == "true";
        var context = Android.App.Application.Context;
        _ = WatchSync.SendSettingsAsync(context, phone);
        PhoneWork.Schedule(context, refreshNow: turnedOn);
        return GetPhoneSettings();
    }

    /// <summary>Where a check or an update has got to, which the client asks again while one is running.</summary>
    public string GetUpdateStatus() => JsonSerializer.Serialize(updater.Status(), AppJson.Default.UpdateStatus);

    public string CheckForUpdate()
    {
        updater.StartCheck();
        return GetUpdateStatus();
    }

    /// <summary>Downloads the version the last check found and opens Android's installer.</summary>
    public string InstallUpdate()
    {
        updater.StartInstall();
        return GetUpdateStatus();
    }

    /// <summary>The daily check for a new version, which only notifies.</summary>
    public async Task<string> SetUpdateNotifications(string value)
    {
        var enabled = value == "true";
        await AskToNotifyAsync(enabled);
        phone.UpdatesEnabled = enabled;
        UpdateCheck.Schedule(Android.App.Application.Context, phone);
        return GetUpdateStatus();
    }

    private static async Task AskToNotifyAsync(bool enabling)
    {
        if (enabling && !AlertNotifier.CanNotify(Android.App.Application.Context))
        {
            await MainThread.InvokeOnMainThreadAsync(Permissions.RequestAsync<Permissions.PostNotifications>);
        }
    }

    /// <summary>
    /// Setup's "Use my location": asks for approximate location at that moment, then turns one fix into a ZIP code
    /// with Android's geocoder. The position is never kept or sent anywhere else.
    /// </summary>
    public async Task<string> GetLocationZip()
    {
        var context = Android.App.Application.Context;
        var status = await MainThread.InvokeOnMainThreadAsync(Permissions.RequestAsync<PhoneLocation.CoarsePermission>);
        if (status != PermissionStatus.Granted)
        {
            return Location(null, "Location wasn't allowed. Enter a ZIP code instead.");
        }

        if (await PhoneLocation.FindAsync(context, TimeSpan.FromSeconds(20)) is not { } position)
        {
            return Location(null, "Your location couldn't be found. Check that location is on, or enter a ZIP code.");
        }

        try
        {
            var places = await Geocoding.Default.GetPlacemarksAsync(position.Latitude, position.Longitude);
            var zip = places
                .Where(place => place.CountryCode is null or "US")
                .Select(place => place.PostalCode?.Trim() is { Length: >= 5 } code ? code[..5] : null)
                .FirstOrDefault(code => code is not null && LocationResolver.IsValidZip(code));
            return zip is null
                ? Location(null, "No US ZIP code was found for your location. Enter one instead.")
                : Location(zip, null);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return Location(null, "Your ZIP code couldn't be looked up. Check your connection, or enter it instead.");
        }

        static string Location(string? zip, string? error) =>
            JsonSerializer.Serialize(new LocationResult(zip, error), AppJson.Default.LocationResult);
    }

    /// <summary>
    /// Saves the client's choices (sent as JSON), setup, the phone settings and the keys to a file in Downloads,
    /// encrypted with the password the person chose. The password is never kept, and the keys are read here, so
    /// they never cross the bridge.
    /// </summary>
    public async Task<string> ExportSettings(string browserJson, string password)
    {
        if (!OperatingSystem.IsAndroidVersionAtLeast(29))
        {
            return JsonSerializer.Serialize(new ExportResult(false, null, "Exporting settings needs Android 10 or later."), AppJson.Default.ExportResult);
        }

        if (SettingsCrypto.PasswordProblem(password) is { } passwordProblem)
        {
            return JsonSerializer.Serialize(new ExportResult(false, null, passwordProblem), AppJson.Default.ExportResult);
        }

        ExportResult result;
        try
        {
            var browser = JsonSerializer.Deserialize(browserJson, AppJson.Default.DictionaryStringString) is { } values
                ? values.ToDictionary(pair => pair.Key, pair => (string?)pair.Value)
                : [];
            var settings = store.Load();
            var backup = new SettingsBackup(
                SettingsBackups.AppName,
                SettingsBackups.CurrentVersion,
                DateTimeOffset.Now,
                browser,
                settings is null ? null : new BackupSetup(settings.Location.Zip, settings.StationIds, settings.AddedStationIds, settings.AmbientStations ?? []),
                new BackupPhone(phone.AlertsEnabled, phone.StatusBarEnabled, phone.MorningEnabled, phone.MorningTime.ToString("HH:mm", CultureInfo.InvariantCulture), phone.WatchEnabled, phone.WatchShowsDays, phone.UpdatesEnabled),
                await ReadKeysAsync(settings));
            var name = string.Create(CultureInfo.InvariantCulture, $"personal-weather-settings-{DateTime.Now:yyyy-MM-dd}.json");
            // Deriving the key takes about a second, so it stays off the UI thread.
            var json = JsonSerializer.Serialize(backup, BackupJson.Default.SettingsBackup);
            var encrypted = await Task.Run(() => SettingsCrypto.Encrypt(json, password));
            var saved = await SettingsFile.SaveAsync(Android.App.Application.Context, name, encrypted);
            result = new ExportResult(true, saved, null);
        }
        catch (Exception exception) when (exception is IOException or JsonException or Java.Lang.Exception)
        {
            result = new ExportResult(false, null, "The settings couldn't be saved to Downloads.");
        }

        return JsonSerializer.Serialize(result, AppJson.Default.ExportResult);
    }

    /// <summary>
    /// Reads a settings file the person picks, decrypted with the password they give. Every part is checked, and the
    /// ZIP code looked up, before anything is written. A wrong password changes nothing. The client's part comes back
    /// for it to write to localStorage.
    /// </summary>
    public async Task<string> ImportSettings(string password)
    {
        var result = await ImportAsync(password);
        return JsonSerializer.Serialize(result, AppJson.Default.ImportResult);
    }

    private async Task<ImportResult> ImportAsync(string password)
    {
        const string unreadable = "That settings file couldn't be read.";
        SettingsBackup? backup;
        try
        {
            var file = await MainThread.InvokeOnMainThreadAsync(() => FilePicker.Default.PickAsync(new PickOptions { PickerTitle = "Choose a settings file" }));
            if (file is null)
            {
                return new ImportResult(false, null, null);
            }

            await using var stream = await file.OpenReadAsync();
            using var reader = new StreamReader(stream);
            var buffer = new char[SettingsCrypto.MaxFileCharacters + 1];
            var read = await reader.ReadBlockAsync(buffer);
            if (read > SettingsCrypto.MaxFileCharacters)
            {
                return new ImportResult(false, unreadable, null);
            }

            var text = new string(buffer, 0, read);
            var (json, decryptProblem) = await Task.Run(() => SettingsCrypto.Decrypt(text, password));
            if (json is null || json.Length > SettingsBackups.MaxCharacters)
            {
                return new ImportResult(false, decryptProblem ?? unreadable, null);
            }

            backup = JsonSerializer.Deserialize(json, BackupJson.Default.SettingsBackup);
        }
        catch (Exception exception) when (exception is JsonException or IOException or NotSupportedException or Java.Lang.Exception)
        {
            return new ImportResult(false, unreadable, null);
        }

        if (SettingsBackups.Problem(backup) is { } problem)
        {
            return new ImportResult(false, problem, null);
        }

        ForecastLocation? location = null;
        if (backup!.Setup is { } setup)
        {
            try
            {
                location = await host.Get<LocationResolver>().ResolveAsync(setup.Zip);
            }
            catch (LocationNotFoundException)
            {
                return new ImportResult(false, "The file's ZIP code wasn't found.", null);
            }
            catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException)
            {
                return new ImportResult(false, "The file's ZIP code couldn't be checked. Check your connection and try again.", null);
            }
        }

        if (SettingsBackups.SetupProblem(backup, phoneIsSetUp: store.Load() is not null) is { } setupProblem)
        {
            return new ImportResult(false, setupProblem, null);
        }

        // Everything has been checked, so from here it's written. The file's keys win, a key it doesn't have stays,
        // and its Ambient Weather accounts are added to this phone's. If secure storage fails part-way, the keys
        // already written are put back and nothing else is changed.
        var accountIds = store.Load()?.AmbientAccountIds;
        if (backup.Keys is { } keys)
        {
            try
            {
                accountIds = await WriteKeysAsync(keys);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                return new ImportResult(false, "Your keys couldn't be saved on this phone, so nothing was imported.", null);
            }
        }

        if (backup.Setup is { } imported && location is not null)
        {
            // This phone's own station settings stay, joined with the file's.
            var current = store.Load();
            store.Save(new AppSettings(
                location,
                imported.StationIds,
                imported.AddedStationIds,
                accountIds,
                SettingsBackups.MergeAmbient(current?.AmbientStations, imported.AmbientStations)));
        }
        else if (backup.Keys is not null && store.Load() is { } current)
        {
            store.Save(current with { AmbientAccountIds = accountIds });
        }

        if (backup.Setup is not null || backup.Keys is not null)
        {
            await host.LoadAsync();
        }

        if (backup.Phone is { } settings)
        {
            await AskToNotifyAsync(settings.AlertsEnabled || settings.StatusBarEnabled || settings.MorningEnabled || settings.UpdatesEnabled);
            phone.AlertsEnabled = settings.AlertsEnabled;
            phone.StatusBarEnabled = settings.StatusBarEnabled;
            phone.MorningEnabled = settings.MorningEnabled;
            phone.MorningTime = TimeOnly.ParseExact(settings.MorningTime, "HH:mm", CultureInfo.InvariantCulture);
            phone.WatchEnabled = settings.WatchEnabled;
            phone.WatchShowsDays = settings.WatchShowsDays;
            phone.UpdatesEnabled = settings.UpdatesEnabled;
            var context = Android.App.Application.Context;
            StatusBarTemperature.Update(context, phone);
            _ = WatchSync.SendSettingsAsync(context, phone);
            PhoneWork.Schedule(context, refreshNow: true);
            MorningSummary.Schedule(context, phone, AndroidX.Work.ExistingWorkPolicy.Replace!);
            UpdateCheck.Schedule(context, phone);
        }

        return new ImportResult(true, null, backup.Browser);
    }

    private async Task<BackupKeys> ReadKeysAsync(AppSettings? settings)
    {
        var ambient = new List<BackupAmbientKeys>();
        foreach (var account in SettingsStore.AmbientAccounts(settings))
        {
            if (await store.GetAmbientKeysAsync(account) is { } keys)
            {
                ambient.Add(new BackupAmbientKeys(keys.ApiKey, keys.ApplicationKey));
            }
        }

        async Task<string?> Key(string name) => await store.GetKeyAsync(name) is { } key && !string.IsNullOrWhiteSpace(key) ? key : null;
        return new BackupKeys(
            await Key(SettingsStore.WeatherUndergroundKey),
            await Key(SettingsStore.WeatherApiKey),
            await Key(SettingsStore.AirNowKey),
            await Key(SettingsStore.MetNorwayUserAgent),
            await Key(SettingsStore.PirateWeatherKey),
            await Key(SettingsStore.VisualCrossingKey),
            await Key(SettingsStore.TomorrowIoKey),
            ambient);
    }

    // Writes an import's keys and returns the extra Ambient Weather accounts to keep. A null key leaves the phone's
    // own. The phone's accounts stay as they are, so their device IDs don't change, and the file's others are added:
    // the first into the primary account if that has no keys, the rest as new accounts.
    private async Task<List<string>> WriteKeysAsync(BackupKeys keys)
    {
        // Each key's earlier value, so a failure part-way can put them all back.
        var written = new List<(string Name, string? Previous)>();
        async Task Write(string name, string? value)
        {
            if (value is null)
            {
                return;
            }

            written.Add((name, await store.GetKeyAsync(name)));
            await store.SetKeyAsync(name, value);
        }

        try
        {
            return await WriteAllAsync(keys, Write);
        }
        catch
        {
            foreach (var (name, previous) in Enumerable.Reverse(written))
            {
                try
                {
                    // A blank removes a key the phone didn't have before.
                    await store.SetKeyAsync(name, previous ?? "");
                }
                catch (Exception)
                {
                    // Secure storage is failing; the rest are still put back where they can be.
                }
            }

            throw;
        }
    }

    private async Task<List<string>> WriteAllAsync(BackupKeys keys, Func<string, string?, Task> write)
    {
        await write(SettingsStore.WeatherUndergroundKey, keys.WeatherUnderground);
        await write(SettingsStore.WeatherApiKey, keys.WeatherApi);
        await write(SettingsStore.AirNowKey, keys.AirNow);
        await write(SettingsStore.MetNorwayUserAgent, keys.MetNorwayUserAgent);
        await write(SettingsStore.PirateWeatherKey, keys.PirateWeather);
        await write(SettingsStore.VisualCrossingKey, keys.VisualCrossing);
        await write(SettingsStore.TomorrowIoKey, keys.TomorrowIo);

        var known = SettingsStore.AmbientAccounts(store.Load());
        var kept = known.Where(id => id != SettingsStore.PrimaryAmbientAccount).ToList();
        var phoneKeys = new List<string>();
        var primaryEmpty = true;
        foreach (var account in known)
        {
            if (await store.GetAmbientKeysAsync(account) is { } saved)
            {
                phoneKeys.Add(saved.ApiKey);
                primaryEmpty &= account != SettingsStore.PrimaryAmbientAccount;
            }
        }

        foreach (var account in SettingsBackups.NewAmbientAccounts(phoneKeys, keys.Ambient))
        {
            var id = primaryEmpty ? SettingsStore.PrimaryAmbientAccount : Guid.NewGuid().ToString("N");
            primaryEmpty = false;
            await write(SettingsStore.AmbientApiKeyFor(id), account.ApiKey);
            await write(SettingsStore.AmbientApplicationKeyFor(id), account.ApplicationKey);
            if (id != SettingsStore.PrimaryAmbientAccount)
            {
                kept.Add(id);
            }
        }

        return kept;
    }

    /// <summary>
    /// The wallpaper's colours on Android 12 and later, as "#rrggbb" by tone name (a1-600 is system_accent1_600),
    /// for the client's Auto theme. "null" on older versions.
    /// </summary>
    public string GetDynamicColors()
    {
        if (!OperatingSystem.IsAndroidVersionAtLeast(31))
        {
            return "null";
        }

        var context = Android.App.Application.Context;
        var tones = new Dictionary<string, string>();
        void Add(string name, int id)
        {
            var colour = new Android.Graphics.Color(context.GetColor(id));
            tones[name] = string.Create(CultureInfo.InvariantCulture, $"#{colour.R:x2}{colour.G:x2}{colour.B:x2}");
        }

        Add("a1-200", Android.Resource.Color.SystemAccent1200);
        Add("a1-600", Android.Resource.Color.SystemAccent1600);
        Add("n1-10", Android.Resource.Color.SystemNeutral110);
        Add("n1-50", Android.Resource.Color.SystemNeutral150);
        Add("n1-900", Android.Resource.Color.SystemNeutral1900);
        Add("n2-50", Android.Resource.Color.SystemNeutral250);
        Add("n2-100", Android.Resource.Color.SystemNeutral2100);
        Add("n2-200", Android.Resource.Color.SystemNeutral2200);
        Add("n2-700", Android.Resource.Color.SystemNeutral2700);
        Add("n2-800", Android.Resource.Color.SystemNeutral2800);
        return JsonSerializer.Serialize(tones, AppJson.Default.DictionaryStringString);
    }

    /// <summary>Returns the status code, a newline, then the JSON body.</summary>
    public async Task<string> Api(string url)
    {
        var separator = url.IndexOf('?');
        var path = separator < 0 ? url : url[..separator];
        var query = separator < 0 ? "" : url[(separator + 1)..];

        var response = await host.Get<LocalApi>().HandleAsync(path, ParseQuery(query));
        return string.Create(CultureInfo.InvariantCulture, $"{response.StatusCode}\n{response.Json}");
    }

    public async Task<string> GetSetupState()
    {
        var settings = store.Load();
        var weatherUnderground = await store.GetKeyAsync(SettingsStore.WeatherUndergroundKey);
        var weatherApi = await store.GetKeyAsync(SettingsStore.WeatherApiKey);
        var airNow = await store.GetKeyAsync(SettingsStore.AirNowKey);
        var metNorway = await store.GetKeyAsync(SettingsStore.MetNorwayUserAgent);
        var pirateWeather = await store.GetKeyAsync(SettingsStore.PirateWeatherKey);
        var visualCrossing = await store.GetKeyAsync(SettingsStore.VisualCrossingKey);
        var tomorrowIo = await store.GetKeyAsync(SettingsStore.TomorrowIoKey);

        // Only accounts whose keys are still readable, so a lost key can be entered again.
        var ambientAccounts = new List<SetupAmbientAccount>();
        foreach (var account in SettingsStore.AmbientAccounts(settings))
        {
            if (await store.GetAmbientKeysAsync(account) is not null)
            {
                ambientAccounts.Add(new SetupAmbientAccount(account));
            }
        }

        var stations = host.DefaultStations
            .Select(station => new SetupStation(
                station.Id,
                station.Name ?? station.Id,
                settings?.StationIds.Contains(station.Id) ?? true))
            .Concat((settings?.AddedStationIds ?? []).Select(id => new SetupStation(id, id, true)))
            .ToList();

        return JsonSerializer.Serialize(
            new SetupState(
                settings is not null,
                settings?.Location.Zip,
                !string.IsNullOrWhiteSpace(weatherUnderground),
                ambientAccounts.Count > 0,
                !string.IsNullOrWhiteSpace(weatherApi),
                !string.IsNullOrWhiteSpace(airNow),
                !string.IsNullOrWhiteSpace(metNorway),
                !string.IsNullOrWhiteSpace(pirateWeather),
                !string.IsNullOrWhiteSpace(visualCrossing),
                !string.IsNullOrWhiteSpace(tomorrowIo),
                stations,
                AppInfo.Current.VersionString,
                ambientAccounts,
                settings?.AmbientStations ?? []),
            AppJson.Default.SetupState);
    }

    /// <summary>
    /// The devices on the accounts in setup, by ID and their name on Ambient Weather, never their MAC
    /// addresses. Typed keys are used where given, else the saved ones. Null if any account can't be read.
    /// </summary>
    public async Task<string> ListAmbientStations(string json)
    {
        var accounts = JsonSerializer.Deserialize(json, AppJson.Default.ListSetupAmbientKeys)!;
        var devices = new List<AmbientDeviceChoice>();
        foreach (var account in accounts.Where(account => !account.Remove))
        {
            var keys = !string.IsNullOrWhiteSpace(account.ApiKey) && !string.IsNullOrWhiteSpace(account.ApplicationKey)
                ? (account.ApiKey, account.ApplicationKey)
                : account.Id is null ? null : await store.GetAmbientKeysAsync(account.Id);
            if (keys is not { } found)
            {
                continue;
            }

            if (await host.Get<KeyCheck>().ListAmbientDevicesAsync(found.ApiKey, found.ApplicationKey) is not { } listed)
            {
                return "null";
            }

            devices.AddRange(listed.Select(device => new AmbientDeviceChoice(device.Id, device.Name)));
        }

        return JsonSerializer.Serialize(devices.DistinctBy(device => device.Id).ToList(), AppJson.Default.ListAmbientDeviceChoice);
    }

    public async Task<string> CheckWeatherUnderground(string apiKey) =>
        (await host.Get<KeyCheck>().CheckWeatherUndergroundAsync(apiKey.Trim())).ToString();

    public async Task<string> CheckAmbientWeather(string apiKey, string applicationKey) =>
        (await host.Get<KeyCheck>().CheckAmbientWeatherAsync(apiKey.Trim(), applicationKey.Trim())).ToString();

    public async Task<string> CheckWeatherApi(string apiKey) =>
        (await host.Get<KeyCheck>().CheckWeatherApiAsync(apiKey.Trim())).ToString();

    public async Task<string> CheckAirNow(string apiKey) =>
        (await host.Get<KeyCheck>().CheckAirNowAsync(apiKey.Trim())).ToString();

    public async Task<string> CheckMetNorway(string userAgent) =>
        (await host.Get<KeyCheck>().CheckMetNorwayAsync(userAgent.Trim())).ToString();

    public async Task<string> CheckPirateWeather(string apiKey) =>
        (await host.Get<KeyCheck>().CheckPirateWeatherAsync(apiKey.Trim())).ToString();

    public async Task<string> CheckVisualCrossing(string apiKey) =>
        (await host.Get<KeyCheck>().CheckVisualCrossingAsync(apiKey.Trim())).ToString();

    public async Task<string> CheckTomorrowIo(string apiKey) =>
        (await host.Get<KeyCheck>().CheckTomorrowIoAsync(apiKey.Trim())).ToString();

    public async Task OpenLink(string url)
    {
        if (Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps)
        {
            await Launcher.Default.OpenAsync(uri);
        }
    }

    public async Task<string> SaveSetup(string json)
    {
        var result = await SaveAsync(JsonSerializer.Deserialize(json, AppJson.Default.SetupRequest)!);
        return JsonSerializer.Serialize(result, AppJson.Default.SetupResult);
    }

    private async Task<SetupResult> SaveAsync(SetupRequest request)
    {
        var zip = request.Zip.Trim();
        if (!LocationResolver.IsValidZip(zip))
        {
            return new SetupResult(false, "Enter a 5-digit ZIP code.");
        }

        if (request.AmbientAccounts.Any(account => !account.Remove
            && string.IsNullOrWhiteSpace(account.ApiKey) != string.IsNullOrWhiteSpace(account.ApplicationKey)))
        {
            return new SetupResult(false, "Ambient Weather needs both keys. Enter the other key, or clear both.");
        }

        if (request.AmbientStations.Any(station => !string.IsNullOrWhiteSpace(station.Zip) && !LocationResolver.IsValidZip(station.Zip.Trim())))
        {
            return new SetupResult(false, "Enter a 5-digit ZIP code for each Ambient Weather station, or leave it blank.");
        }

        ForecastLocation location;
        try
        {
            location = await host.Get<LocationResolver>().ResolveAsync(zip);
        }
        catch (LocationNotFoundException)
        {
            return new SetupResult(false, "That ZIP code wasn't found.");
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException)
        {
            return new SetupResult(false, "The ZIP code couldn't be checked. Check your connection and try again.");
        }

        await store.SetKeyAsync(SettingsStore.WeatherUndergroundKey, request.WeatherUndergroundKey);
        await store.SetKeyAsync(SettingsStore.WeatherApiKey, request.WeatherApiKey);
        await store.SetKeyAsync(SettingsStore.AirNowKey, request.AirNowKey);
        await store.SetKeyAsync(SettingsStore.MetNorwayUserAgent, request.MetNorwayUserAgent);
        await store.SetKeyAsync(SettingsStore.PirateWeatherKey, request.PirateWeatherKey);
        await store.SetKeyAsync(SettingsStore.VisualCrossingKey, request.VisualCrossingKey);
        await store.SetKeyAsync(SettingsStore.TomorrowIoKey, request.TomorrowIoKey);
        var ambientAccounts = await SaveAmbientAccountsAsync(request.AmbientAccounts);

        var (defaults, added) = StationSelection.Split(request.StationIds, host.DefaultStations.Select(station => station.Id));
        var ambientStations = SettingsBackups.Normalize(request.AmbientStations);

        store.Save(new AppSettings(location, defaults, added, ambientAccounts, ambientStations));
        await host.LoadAsync();

        return new SetupResult(true, null);
    }

    // Returns the extra accounts to keep. The primary account keeps its old key names, so updating the app
    // doesn't ask for them again. A removed account's keys are deleted from secure storage.
    private async Task<List<string>> SaveAmbientAccountsAsync(List<SetupAmbientKeys> accounts)
    {
        var known = SettingsStore.AmbientAccounts(store.Load());
        var kept = new List<string>();
        foreach (var account in accounts)
        {
            // Setup always sends the primary account, even before it has keys. A new one has no ID.
            var id = account.Id is not null && (account.Id == SettingsStore.PrimaryAmbientAccount || known.Contains(account.Id))
                ? account.Id
                : Guid.NewGuid().ToString("N");

            if (account.Remove)
            {
                await store.SetKeyAsync(SettingsStore.AmbientApiKeyFor(id), "");
                await store.SetKeyAsync(SettingsStore.AmbientApplicationKeyFor(id), "");
                continue;
            }

            await store.SetKeyAsync(SettingsStore.AmbientApiKeyFor(id), account.ApiKey);
            await store.SetKeyAsync(SettingsStore.AmbientApplicationKeyFor(id), account.ApplicationKey);
            if (id != SettingsStore.PrimaryAmbientAccount && await store.GetAmbientKeysAsync(id) is not null)
            {
                kept.Add(id);
            }
        }

        // Accounts setup didn't send keep their keys.
        kept.AddRange(known.Where(id => id != SettingsStore.PrimaryAmbientAccount
            && !accounts.Any(account => account.Id == id) && !kept.Contains(id)));
        return kept;
    }

    private static Dictionary<string, string?> ParseQuery(string query) =>
        query.Split('&', StringSplitOptions.RemoveEmptyEntries)
            .Select(pair => pair.Split('=', 2))
            .ToDictionary(
                pair => Uri.UnescapeDataString(pair[0]),
                string? (pair) => pair.Length > 1 ? Uri.UnescapeDataString(pair[1]) : "");
}
