using System.Text.Json.Nodes;
using Weather.Core.Phone;

namespace Weather.Core.Tests;

public class SettingsCryptoTests
{
    // Few iterations keep the tests quick; the format is the same.
    private static string Encrypt(string json = """{"app":"personal-weather"}""", string password = "correct horse") =>
        SettingsCrypto.Encrypt(json, password, iterations: 1_000);

    [Fact]
    public void RoundTrips()
    {
        var file = Encrypt();

        Assert.DoesNotContain("personal-weather\"}", file.Replace("\"app\":\"personal-weather\"", ""));
        Assert.Equal(("""{"app":"personal-weather"}""", null), SettingsCrypto.Decrypt(file, "correct horse"));
    }

    [Fact]
    public void AWrongPasswordFails() =>
        Assert.Equal((null, SettingsCrypto.WrongPassword), SettingsCrypto.Decrypt(Encrypt(), "wrong horse"));

    [Theory]
    [InlineData("data")]
    [InlineData("salt")]
    [InlineData("iterations")]
    public void AnyChangeFails(string field)
    {
        var file = JsonNode.Parse(Encrypt())!;
        var encrypted = file["encrypted"]!;
        if (field == "iterations")
        {
            encrypted["iterations"] = 1_001;
        }
        else
        {
            var bytes = Convert.FromBase64String(encrypted[field]!.GetValue<string>());
            bytes[0] ^= 1;
            encrypted[field] = Convert.ToBase64String(bytes);
        }

        Assert.Equal((null, SettingsCrypto.WrongPassword), SettingsCrypto.Decrypt(file.ToJsonString(), "correct horse"));
    }

    [Fact]
    public void SaltsDiffer() => Assert.NotEqual(Encrypt(), Encrypt());

    [Theory]
    [InlineData(null)]
    [InlineData("short")]
    public void ShortPasswordsAreRefused(string? password)
    {
        Assert.NotNull(SettingsCrypto.PasswordProblem(password));
        Assert.Null(SettingsCrypto.Decrypt(Encrypt(), password).Json);
    }

    [Fact]
    public void AnOlderPlainFileStillOpens() =>
        Assert.Equal(("""{"app":"personal-weather","version":1}""", null), SettingsCrypto.Decrypt("""{"app":"personal-weather","version":1}""", null));

    [Fact]
    public void ANewerFileSaysSo()
    {
        var file = JsonNode.Parse(Encrypt())!;
        file["version"] = 3;

        Assert.StartsWith("That settings file is from a newer version", SettingsCrypto.Decrypt(file.ToJsonString(), "correct horse").Problem);
    }

    [Fact]
    public void AForgedIterationCountIsRefusedBeforeDeriving()
    {
        var file = JsonNode.Parse(Encrypt())!;
        file["encrypted"]!["iterations"] = int.MaxValue;

        Assert.Equal("That settings file couldn't be read.", SettingsCrypto.Decrypt(file.ToJsonString(), "correct horse").Problem);
    }
}
