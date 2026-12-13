using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Weather.Core.Phone;

/// <summary>
/// Password protection for exported settings files: AES-256-GCM with a key from PBKDF2-SHA256 over the password and
/// a random salt. The file's header (app, version, iterations and salt) is authenticated with the contents, so a
/// wrong password, a damaged file and an edited header all fail the same way. Nothing about the password is stored.
/// </summary>
public static class SettingsCrypto
{
    public const int Version = 2;
    public const int MinPasswordLength = 8;

    /// <summary>OWASP's 2023 figure for PBKDF2-SHA256. Takes about a second on a phone, once per export or import.</summary>
    public const int Iterations = 600_000;

    /// <summary>A forged file can't make an import spin for minutes.</summary>
    private const int MaxIterations = 5_000_000;

    /// <summary>The largest file read: an encrypted backup at its limit is base64, a third longer, plus its header.</summary>
    public const int MaxFileCharacters = SettingsBackups.MaxCharacters / 3 * 4 + 4_096;

    private const int SaltBytes = 16;
    private const int KeyBytes = 32;

    public const string WrongPassword = "The password is wrong, or the file has been changed.";

    public const string NotEncrypted = "That settings file has no password. Export it again from the app, then import the new file.";

    private const string Unreadable = "That settings file couldn't be read.";

    public static string? PasswordProblem(string? password) =>
        password is null || password.Length < MinPasswordLength
            ? $"Use a password of at least {MinPasswordLength} characters."
            : null;

    public static string Encrypt(string json, string password, int iterations = Iterations)
    {
        var salt = RandomNumberGenerator.GetBytes(SaltBytes);
        var nonce = RandomNumberGenerator.GetBytes(AesGcm.NonceByteSizes.MaxSize);
        var plain = Encoding.UTF8.GetBytes(json);
        var cipher = new byte[plain.Length];
        var tag = new byte[AesGcm.TagByteSizes.MaxSize];
        using (var aes = new AesGcm(Key(password, salt, iterations), tag.Length))
        {
            aes.Encrypt(nonce, plain, cipher, tag, Header(iterations, salt));
        }

        return JsonSerializer.Serialize(new EncryptedSettings(
            SettingsBackups.AppName,
            Version,
            new EncryptedPayload("PBKDF2-SHA256", iterations, Convert.ToBase64String(salt), "AES-256-GCM", Convert.ToBase64String(nonce), Convert.ToBase64String(tag), Convert.ToBase64String(cipher))),
            SettingsCryptoJson.Default.EncryptedSettings);
    }

    /// <summary>
    /// The settings JSON inside a file, or null with a reason when it can't be opened. It never throws, whatever the
    /// file holds. Every file is encrypted: the plain files saved while encryption was being built were only ever
    /// test files, so they're refused rather than imported without a password.
    /// </summary>
    public static (string? Json, string? Problem) Decrypt(string file, string? password)
    {
        EncryptedSettings? envelope;
        try
        {
            using var document = JsonDocument.Parse(file);
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                return (null, "That isn't a Personal Weather settings file.");
            }

            if (!document.RootElement.TryGetProperty("encrypted", out _))
            {
                return (null, document.RootElement.TryGetProperty("app", out var app) && app.ValueKind == JsonValueKind.String
                    && app.GetString() == SettingsBackups.AppName
                        ? NotEncrypted
                        : "That isn't a Personal Weather settings file.");
            }

            envelope = document.RootElement.Deserialize(SettingsCryptoJson.Default.EncryptedSettings);
        }
        catch (JsonException)
        {
            return (null, Unreadable);
        }

        if (envelope is not { App: SettingsBackups.AppName, Encrypted: { } payload })
        {
            return (null, "That isn't a Personal Weather settings file.");
        }

        if (envelope.Version > Version)
        {
            return (null, "That settings file is from a newer version of the app. Update the app, then import it again.");
        }

        // A missing part deserializes as null, so each is checked before it's decoded.
        if (envelope.Version != Version || payload.Kdf != "PBKDF2-SHA256" || payload.Cipher != "AES-256-GCM"
            || payload.Salt is null || payload.Nonce is null || payload.Tag is null || payload.Data is null)
        {
            return (null, Unreadable);
        }

        if (PasswordProblem(password) is { } passwordProblem)
        {
            return (null, passwordProblem);
        }

        try
        {
            var salt = Convert.FromBase64String(payload.Salt);
            var nonce = Convert.FromBase64String(payload.Nonce);
            var tag = Convert.FromBase64String(payload.Tag);
            var cipher = Convert.FromBase64String(payload.Data);
            if (payload.Iterations is < 1 or > MaxIterations || salt.Length != SaltBytes
                || nonce.Length != AesGcm.NonceByteSizes.MaxSize || tag.Length != AesGcm.TagByteSizes.MaxSize)
            {
                return (null, Unreadable);
            }

            var plain = new byte[cipher.Length];
            using var aes = new AesGcm(Key(password!, salt, payload.Iterations), tag.Length);
            aes.Decrypt(nonce, cipher, tag, plain, Header(payload.Iterations, salt));
            return (Encoding.UTF8.GetString(plain), null);
        }
        catch (FormatException)
        {
            return (null, Unreadable);
        }
        catch (AuthenticationTagMismatchException)
        {
            return (null, WrongPassword);
        }
    }

    private static byte[] Key(string password, byte[] salt, int iterations) =>
        Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(password), salt, iterations, HashAlgorithmName.SHA256, KeyBytes);

    private static byte[] Header(int iterations, byte[] salt) =>
        Encoding.UTF8.GetBytes($"{SettingsBackups.AppName}|{Version}|PBKDF2-SHA256|{iterations}|{Convert.ToBase64String(salt)}|AES-256-GCM");
}

public sealed record EncryptedSettings(string App, int Version, EncryptedPayload Encrypted);

public sealed record EncryptedPayload(string Kdf, int Iterations, string Salt, string Cipher, string Nonce, string Tag, string Data);

[System.Text.Json.Serialization.JsonSourceGenerationOptions(JsonSerializerDefaults.Web)]
[System.Text.Json.Serialization.JsonSerializable(typeof(EncryptedSettings))]
internal sealed partial class SettingsCryptoJson : System.Text.Json.Serialization.JsonSerializerContext;
