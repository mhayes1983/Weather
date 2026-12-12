namespace Weather.Mobile;

// The file's format and checks are in Core (Weather.Core/Phone/SettingsBackup.cs), where they're tested.

public sealed record ExportResult(bool Ok, string? FileName, string? Error);

/// <summary>Not ok with no error is a cancelled pick. Browser is what the client writes back to localStorage.</summary>
public sealed record ImportResult(bool Ok, string? Error, Dictionary<string, string?>? Browser);

public sealed record LocationResult(string? Zip, string? Error);
