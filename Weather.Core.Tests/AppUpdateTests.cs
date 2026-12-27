using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Weather.Core.Phone;

namespace Weather.Core.Tests;

public sealed class AppUpdateTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "weather-update-tests", Guid.NewGuid().ToString("N"));

    private string ApkPath => Path.Combine(_folder, "update.apk");

    public void Dispose()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    // The parts of GitHub's answer for version 3.1 that are read, with some that aren't.
    private const string Latest =
        """
        {"url":"https://api.github.com/repos/mhayes1983/Weather/releases/1","html_url":"https://github.com/mhayes1983/Weather/releases/tag/android-v3.1",
         "tag_name":"android-v3.1","draft":false,"prerelease":false,"assets":[
          {"name":"personal-weather-watch-app.apk","size":21474600,"digest":"sha256:24dc25c3780e5b751e396e437ee82af24655646b2177cc6134959e17a705ca08",
           "browser_download_url":"https://github.com/mhayes1983/Weather/releases/download/android-v3.1/personal-weather-watch-app.apk"},
          {"name":"personal-weather-phone.apk","size":35078229,"digest":"sha256:6fcdde318d3dc9bfb885c77fa9ce190a6799990682cbdcae4f5b279efc93ca1b",
           "browser_download_url":"https://github.com/mhayes1983/Weather/releases/download/android-v3.1/personal-weather-phone.apk"}]}
        """;

    private static AppRelease? Read(string json) => AppUpdates.Read(JsonSerializer.Deserialize(json, GitHubJson.Default.GitHubRelease));

    [Fact]
    public async Task ReadsThePhoneApkFromTheLatestRelease()
    {
        var http = StubHttp.Json(_ => Latest);

        var release = await new AppUpdateService(http).GetLatestAsync();

        Assert.Equal(
            new AppRelease(
                "3.1",
                "https://github.com/mhayes1983/Weather/releases/download/android-v3.1/personal-weather-phone.apk",
                35078229,
                "6fcdde318d3dc9bfb885c77fa9ce190a6799990682cbdcae4f5b279efc93ca1b",
                "https://github.com/mhayes1983/Weather/releases/tag/android-v3.1"),
            release);
        Assert.Equal(AppUpdates.LatestUrl, Assert.Single(http.Requests).RequestUri!.ToString());
    }

    [Theory]
    [InlineData("\"tag_name\":\"android-v3.1\"", "\"tag_name\":\"v3.1\"")]
    [InlineData("\"tag_name\":\"android-v3.1\"", "\"tag_name\":\"android-v3.1-beta\"")]
    [InlineData("\"tag_name\":\"android-v3.1\"", "\"tag_name\":null")]
    [InlineData("personal-weather-phone.apk\",\"size\"", "other.apk\",\"size\"")]
    [InlineData("sha256:6fcdde", "sha512:6fcdde")]
    [InlineData("\"size\":35078229", "\"size\":0")]
    [InlineData("\"size\":35078229", "\"size\":999999999999")]
    [InlineData("https://github.com/mhayes1983/Weather/releases/download/android-v3.1/personal-weather-phone.apk", "https://example.com/personal-weather-phone.apk")]
    [InlineData("https://github.com/mhayes1983/Weather/releases/download/android-v3.1/personal-weather-phone.apk", "http://github.com/mhayes1983/Weather/releases/download/android-v3.1/personal-weather-phone.apk")]
    public void RefusesAReleaseItCannotCheck(string part, string replacement)
    {
        Assert.Contains(part, Latest);

        Assert.Null(Read(Latest.Replace(part, replacement)));
    }

    [Fact]
    public void RefusesAReleaseWithNoFiles()
    {
        Assert.Null(Read("""{"tag_name":"android-v3.1"}"""));
        Assert.Null(Read("""{"tag_name":"android-v3.1","assets":[null]}"""));
        Assert.Null(AppUpdates.Read(null));
    }

    [Theory]
    [InlineData("3.2", "3.1", true)]
    [InlineData("3.10", "3.9", true)]
    [InlineData("3.1", "3.1", false)]
    [InlineData("3.9", "3.10", false)]
    [InlineData("4.0", "3.10", true)]
    [InlineData(null, "3.1", false)]
    [InlineData("3.2", "unknown", false)]
    public void ComparesVersionsAsNumbers(string? version, string installed, bool newer) =>
        Assert.Equal(newer, AppUpdates.IsNewer(version, installed));

    [Fact]
    public void NotifiesOncePerVersion()
    {
        Assert.True(AppUpdates.ShouldNotify("3.2", "3.1", null));
        Assert.False(AppUpdates.ShouldNotify("3.2", "3.1", "3.2"));
        Assert.True(AppUpdates.ShouldNotify("3.3", "3.1", "3.2"));
        Assert.False(AppUpdates.ShouldNotify("3.1", "3.1", null));
    }

    private static readonly byte[] Apk = Encoding.UTF8.GetBytes(new string('a', 200_000));

    private static AppRelease Release(byte[] content) =>
        new("3.2", $"{AppUpdates.ReleasesPage}/download/android-v3.2/{AppUpdates.ApkName}", content.Length, Convert.ToHexStringLower(SHA256.HashData(content)), "");

    private static StubHttp Sends(byte[] content) =>
        new(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(content) });

    [Fact]
    public async Task KeepsADownloadThatMatches()
    {
        var progress = new List<int>();
        var http = Sends(Apk);
        var service = new AppUpdateService(http);

        await service.DownloadAsync(Release(Apk), ApkPath, progress.Add);

        Assert.Equal(Apk, await File.ReadAllBytesAsync(ApkPath));
        Assert.Equal(100, progress[^1]);
        Assert.Equal(progress.Order(), progress);
        Assert.Equal([ApkPath], Directory.GetFiles(_folder));

        // Pressing the button again uses the file already there.
        await service.DownloadAsync(Release(Apk), ApkPath, progress.Add);
        Assert.Single(http.Requests);
    }

    [Fact]
    public async Task ReplacesAnOlderDownload()
    {
        Directory.CreateDirectory(_folder);
        await File.WriteAllTextAsync(ApkPath, "an older version");

        await new AppUpdateService(Sends(Apk)).DownloadAsync(Release(Apk), ApkPath, _ => { });

        Assert.Equal(Apk, await File.ReadAllBytesAsync(ApkPath));
    }

    public static TheoryData<string, byte[]> BadDownloads => new()
    {
        { "changed", [.. Apk[..^1], (byte)'b'] },
        { "too large", [.. Apk, (byte)'a'] },
        { "cut off", Apk[..100_000] },
        { "empty", [] },
    };

    [Theory]
    [MemberData(nameof(BadDownloads))]
    public async Task DropsADownloadThatDoesNotMatch(string why, byte[] sent)
    {
        await Assert.ThrowsAsync<InvalidDataException>(() => new AppUpdateService(Sends(sent)).DownloadAsync(Release(Apk), ApkPath, _ => { }));

        Assert.Empty(Directory.GetFiles(_folder));
        Assert.NotEmpty(why);
    }

    [Fact]
    public async Task StopsADownloadThatStalls()
    {
        var progress = new List<int>();
        var http = new StubHttp(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(new StallingStream(Apk[..100_000])) });
        var service = new AppUpdateService(http, TimeSpan.FromMilliseconds(200));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => service.DownloadAsync(Release(Apk), ApkPath, progress.Add).WaitAsync(TimeSpan.FromSeconds(20)));

        Assert.Equal(50, progress[^1]);
        Assert.Empty(Directory.GetFiles(_folder));
    }

    /// <summary>Sends what it has, then nothing more, without ending.</summary>
    private sealed class StallingStream(byte[] content) : MemoryStream(content)
    {
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            if (Position == Length)
            {
                await Task.Delay(Timeout.Infinite, cancellationToken);
            }

            return await base.ReadAsync(buffer, cancellationToken);
        }
    }

    [Fact]
    public async Task FailedRequestsThrow()
    {
        var service = new AppUpdateService(new StubHttp(_ => new HttpResponseMessage(HttpStatusCode.Forbidden)));

        await Assert.ThrowsAsync<HttpRequestException>(service.GetLatestAsync);
        await Assert.ThrowsAsync<HttpRequestException>(() => service.DownloadAsync(Release(Apk), ApkPath, _ => { }));
        Assert.Empty(Directory.GetFiles(_folder));
    }
}
