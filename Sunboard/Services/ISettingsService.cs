using Sunboard.Models;

namespace Sunboard.Services;

public sealed record SettingsLoadResult(
    AppSettings Settings,
    bool WasRecoveredFromCorruption,
    string? BackupFilePath,
    string? WarningMessage);

/// <summary>
/// Persists and loads <see cref="AppSettings"/> as atomic, versioned JSON.
/// </summary>
public interface ISettingsService
{
    string AppDataDirectory { get; }
    string SettingsFilePath { get; }

    SettingsLoadResult Load();
    void Save(AppSettings settings);
}
