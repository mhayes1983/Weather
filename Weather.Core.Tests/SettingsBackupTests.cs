using Weather.Core.Phone;

namespace Weather.Core.Tests;

public class SettingsBackupTests
{
    private const string A = "amb-aaaaaaaaaaaa";
    private const string B = "amb-bbbbbbbbbbbb";
    private const string C = "amb-cccccccccccc";

    private static SettingsBackup Valid() => new(
        SettingsBackups.AppName,
        SettingsBackups.CurrentVersion,
        DateTimeOffset.UnixEpoch,
        new Dictionary<string, string?> { ["theme"] = "dark" },
        new BackupSetup("04086", ["home"], ["KMEBRUNS12"], [new AmbientStationSetting(A, "Barn", "04011", false, true)]),
        new BackupPhone(true, false, true, "07:00"));

    [Fact]
    public void AcceptsAWellFormedFile() => Assert.Null(SettingsBackups.Problem(Valid()));

    [Fact]
    public void RejectsAnotherApp() =>
        Assert.Equal("That isn't a Personal Weather settings file.", SettingsBackups.Problem(Valid() with { App = "other" }));

    [Fact]
    public void RejectsANewerVersion() =>
        Assert.StartsWith("That settings file is from a newer version", SettingsBackups.Problem(Valid() with { Version = 2 }));

    public static TheoryData<string, Func<SettingsBackup, SettingsBackup>> Damaged => new()
    {
        { "bad ZIP", backup => backup with { Setup = backup.Setup! with { Zip = "4086" } } },
        { "bad station ID", backup => backup with { Setup = backup.Setup! with { AddedStationIds = ["no spaces allowed"] } } },
        { "bad device ID", backup => backup with { Setup = backup.Setup! with { AmbientStations = [new("12:34:56", null, null, false, false)] } } },
        { "bad device ZIP", backup => backup with { Setup = backup.Setup! with { AmbientStations = [new(A, null, "ME", false, false)] } } },
        { "too many stations", backup => backup with { Setup = backup.Setup! with { AddedStationIds = [.. Enumerable.Repeat("KMEBRUNS12", 201)] } } },
        { "bad time", backup => backup with { Phone = backup.Phone! with { MorningTime = "7am" } } },
        // The client refuses these, so the phone must too, or setup would be imported and the rest not.
        { "null browser value", backup => backup with { Browser = new() { ["theme"] = null } } },
        { "long browser value", backup => backup with { Browser = new() { ["savedStations"] = new string('x', SettingsBackups.MaxValueLength + 1) } } },
    };

    [Theory]
    [MemberData(nameof(Damaged))]
    public void RejectsADamagedFile(string why, Func<SettingsBackup, SettingsBackup> damage)
    {
        Assert.Equal("That settings file couldn't be read.", SettingsBackups.Problem(damage(Valid())));
        Assert.NotEmpty(why);
    }

    [Theory]
    [InlineData(true, true, true)]
    [InlineData(true, false, true)]
    [InlineData(false, true, true)]
    [InlineData(false, false, false)]
    public void OnlyAPhoneNotSetUpNeedsAFileWithSetup(bool fileHasSetup, bool phoneIsSetUp, bool accepted)
    {
        // Keys don't make up for a missing setup, because they need one to be saved with.
        var backup = fileHasSetup ? Valid() : Valid() with { Setup = null, Keys = Keys() };

        Assert.Null(SettingsBackups.Problem(backup));
        var problem = SettingsBackups.SetupProblem(backup, phoneIsSetUp);
        if (accepted)
        {
            Assert.Null(problem);
        }
        else
        {
            Assert.StartsWith("That file has no location or stations.", problem);
        }
    }

    [Fact]
    public void FileFromBeforeTheWatchReadsAsOff()
    {
        // A version 2.0 file, read with the serializer the app uses.
        var backup = System.Text.Json.JsonSerializer.Deserialize(
            """
            {"app":"personal-weather","version":1,"exported":"2026-12-13T12:00:00-05:00","browser":{"theme":"dark"},
             "setup":{"zip":"04086","stationIds":[],"addedStationIds":[],"ambientStations":[]},
             "phone":{"alertsEnabled":true,"statusBarEnabled":false,"morningEnabled":true,"morningTime":"07:00"},"keys":null}
            """,
            BackupJson.Default.SettingsBackup)!;

        Assert.Null(SettingsBackups.Problem(backup));
        Assert.Equal(new BackupPhone(true, false, true, "07:00", false, false, false), backup.Phone);
    }

    [Fact]
    public void WatchAndUpdateSettingsSurviveExportAndImport()
    {
        var phone = new BackupPhone(false, true, false, "06:30", true, true, true);
        var backup = new SettingsBackup(SettingsBackups.AppName, SettingsBackups.CurrentVersion, DateTimeOffset.UnixEpoch, [], null, phone);

        var json = System.Text.Json.JsonSerializer.Serialize(backup, BackupJson.Default.SettingsBackup);

        Assert.Equal(phone, System.Text.Json.JsonSerializer.Deserialize(json, BackupJson.Default.SettingsBackup)!.Phone);
    }

    [Fact]
    public void AnotherAccountsFileKeepsThisPhonesStations()
    {
        List<AmbientStationSetting> mine = [new(A, "Home", null, false, true), new(B, "Shed", "04011", true, false)];

        var merged = SettingsBackups.MergeAmbient(mine, [new(C, "Their home", "04101", false, true)]);

        Assert.Equal(
            [new(A, "Home", null, false, true), new(B, "Shed", "04011", true, false), new(C, "Their home", "04101", false, false)],
            merged);
    }

    [Fact]
    public void TheFileWinsForADeviceBothName()
    {
        List<AmbientStationSetting> mine = [new(A, "Home", null, false, true), new(B, "Shed", null, false, false)];

        var merged = SettingsBackups.MergeAmbient(mine, [new(B, "Workshop", "04011", false, true)]);

        Assert.Equal([new(A, "Home", null, false, false), new(B, "Workshop", "04011", false, true)], merged);
    }

    [Fact]
    public void ThePhoneWithoutAHomeTakesTheFiles()
    {
        var merged = SettingsBackups.MergeAmbient(null, [new(A, " Barn ", " ", false, true), new(A, "Duplicate", null, false, false)]);

        Assert.Equal([new AmbientStationSetting(A, "Barn", null, false, true)], merged);
    }

    private static BackupKeys Keys() => new("wu", null, null, "weather-table/1.0 someone@example.com", null, null, null, [new("api-1", "app-1")]);

    [Fact]
    public void AcceptsKeys() => Assert.Null(SettingsBackups.Problem(Valid() with { Keys = Keys() }));

    public static TheoryData<string, BackupKeys> DamagedKeys => new()
    {
        { "blank key", Keys() with { AirNow = " " } },
        { "control character", Keys() with { WeatherUnderground = "wu\r\nX-Other: 1" } },
        { "long key", Keys() with { TomorrowIo = new string('k', SettingsBackups.MaxKeyLength + 1) } },
        { "no Ambient list", Keys() with { Ambient = null! } },
        { "half an Ambient account", Keys() with { Ambient = [new("api-1", "")] } },
        { "too many accounts", Keys() with { Ambient = [.. Enumerable.Repeat(new BackupAmbientKeys("a", "b"), SettingsBackups.MaxAmbientAccounts + 1)] } },
    };

    [Theory]
    [MemberData(nameof(DamagedKeys))]
    public void RejectsDamagedKeys(string because, BackupKeys keys)
    {
        _ = because;
        Assert.Equal("That settings file couldn't be read.", SettingsBackups.Problem(Valid() with { Keys = keys }));
    }

    [Fact]
    public void OnlyNewAmbientAccountsAreAdded()
    {
        var added = SettingsBackups.NewAmbientAccounts(["api-1"], [new(" api-1 ", "app-1"), new("api-2", " app-2 "), new("api-2", "again")]);

        Assert.Equal([new BackupAmbientKeys("api-2", "app-2")], added);
    }
}
