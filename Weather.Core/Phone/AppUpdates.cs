using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace Weather.Core.Phone;

/// <summary>A published version of the phone app. The SHA-256 is lower-case hex.</summary>
public sealed record AppRelease(string Version, string ApkUrl, long Size, string Sha256, string PageUrl);

/// <summary>
/// Reads the app's GitHub releases. The tag, the APK's name and the repository are what android-release.yml
/// publishes, and every installed copy looks for exactly these, so changing any of them stops updates.
/// </summary>
public static partial class AppUpdates
{
    public const string LatestUrl = "https://api.github.com/repos/mhayes1983/Weather/releases/latest";
    public const string ReleasesPage = "https://github.com/mhayes1983/Weather/releases";
    public const string ApkName = "personal-weather-phone.apk";

    /// <summary>Far larger than any real APK, which is about 35 MB.</summary>
    public const long MaxSize = 300_000_000;

    [GeneratedRegex(@"\Aandroid-v([0-9]{1,6}(?:\.[0-9]{1,6}){1,3})\z")]
    private static partial Regex Tag();

    [GeneratedRegex(@"\Asha256:([0-9a-fA-F]{64})\z")]
    private static partial Regex Digest();

    /// <summary>
    /// Null unless it's one of the app's releases with an APK that can be checked. The addresses must be exactly
    /// the ones GitHub gives that release, so a strange response can't send the app anywhere else.
    /// </summary>
    public static AppRelease? Read(GitHubRelease? release)
    {
        if (release?.TagName is not { } tag || Tag().Match(tag) is not { Success: true } version)
        {
            return null;
        }

        var apk = release.Assets?.FirstOrDefault(asset => asset?.Name == ApkName);
        if (apk is null || apk.Size is <= 0 or > MaxSize
            || Digest().Match(apk.Digest ?? "") is not { Success: true } digest
            || apk.BrowserDownloadUrl != $"{ReleasesPage}/download/{tag}/{ApkName}")
        {
            return null;
        }

        return new AppRelease(version.Groups[1].Value, apk.BrowserDownloadUrl, apk.Size, digest.Groups[1].Value.ToLowerInvariant(), $"{ReleasesPage}/tag/{tag}");
    }

    /// <summary>Compared as numbers, so 3.10 is newer than 3.9. A version that can't be read is never newer.</summary>
    public static bool IsNewer(string? version, string installed) =>
        Version.TryParse(version, out var candidate) && Version.TryParse(installed, out var current) && candidate > current;

    /// <summary>Each new version notifies once.</summary>
    public static bool ShouldNotify(string version, string installed, string? lastNotified) =>
        IsNewer(version, installed) && version != lastNotified;
}

/// <summary>
/// Checks for the app's latest release and downloads its APK. Failures throw. A download that receives nothing for
/// <paramref name="stallTimeout"/> (45 seconds unless a test sets it) fails, so the person can try again.
/// </summary>
public sealed class AppUpdateService(IHttpClientFactory httpClientFactory, TimeSpan? stallTimeout = null)
{
    private static readonly TimeSpan CheckTimeout = TimeSpan.FromSeconds(20);
    private static readonly TimeSpan DownloadTimeout = TimeSpan.FromMinutes(20);
    private readonly TimeSpan _stallTimeout = stallTimeout ?? TimeSpan.FromSeconds(45);

    /// <summary>Where a download is kept until it's complete and checked. Android closing the app can leave it behind.</summary>
    public static string PartPath(string path) => path + ".part";

    public async Task<AppRelease> GetLatestAsync()
    {
        using var timeout = new CancellationTokenSource(CheckTimeout);
        var client = httpClientFactory.CreateClient(WeatherHttp.ClientName);
        var release = await client.GetFromJsonAsync(AppUpdates.LatestUrl, GitHubJson.Default.GitHubRelease, timeout.Token);
        return AppUpdates.Read(release) ?? throw new InvalidDataException("The latest release isn't one the app can install.");
    }

    /// <summary>
    /// Saves the release's APK at <paramref name="path"/>, which only ever holds a complete file whose size and
    /// SHA-256 match. A file already there that matches is used as it is. Progress is 0 to 100.
    /// </summary>
    public async Task DownloadAsync(AppRelease release, string path, Action<int> progress)
    {
        if (await MatchesAsync(release, path))
        {
            return;
        }

        var part = PartPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        try
        {
            using var total = new CancellationTokenSource(DownloadTimeout);
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(total.Token);
            timeout.CancelAfter(_stallTimeout);
            var client = httpClientFactory.CreateClient(WeatherHttp.ClientName);
            // Only the headers count towards the client's own timeout, which is too short for the whole file.
            using var response = await client.GetAsync(release.ApkUrl, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
            response.EnsureSuccessStatusCode();

            await using (var source = await response.Content.ReadAsStreamAsync(timeout.Token))
            await using (var file = File.Create(part))
            {
                var buffer = new byte[81920];
                long received = 0;
                int read;
                while ((read = await source.ReadAsync(buffer, timeout.Token)) > 0)
                {
                    // Each part that arrives restarts the wait.
                    timeout.CancelAfter(_stallTimeout);
                    received += read;
                    if (received > release.Size)
                    {
                        throw new InvalidDataException("The download is larger than the release says.");
                    }

                    await file.WriteAsync(buffer.AsMemory(0, read), timeout.Token);
                    progress((int)(received * 100 / release.Size));
                }
            }

            if (!await MatchesAsync(release, part))
            {
                throw new InvalidDataException("The download doesn't match the release.");
            }

            File.Move(part, path, overwrite: true);
        }
        finally
        {
            File.Delete(part);
        }
    }

    private static async Task<bool> MatchesAsync(AppRelease release, string path)
    {
        if (!File.Exists(path))
        {
            return false;
        }

        await using var file = File.OpenRead(path);
        return file.Length == release.Size && Convert.ToHexStringLower(await SHA256.HashDataAsync(file)) == release.Sha256;
    }
}

public sealed record GitHubRelease(string? TagName, List<GitHubAsset?>? Assets);

public sealed record GitHubAsset(string? Name, long Size, string? Digest, string? BrowserDownloadUrl);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.SnakeCaseLower)]
[JsonSerializable(typeof(GitHubRelease))]
public sealed partial class GitHubJson : JsonSerializerContext;
