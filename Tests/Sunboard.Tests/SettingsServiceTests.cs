using System.IO;
using Sunboard.Models;
using Sunboard.Services;
using Xunit;

namespace Sunboard.Tests;

public sealed class SettingsServiceTests : IDisposable
{
    private readonly string _tempDir;
    private readonly LoggingService _logging;

    public SettingsServiceTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "SunboardTests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDir);
        _logging = new LoggingService(Path.Combine(_tempDir, "logs", "test.log"));
    }

    [Fact]
    public void Load_WhenFileMissing_ReturnsDefaults()
    {
        string settingsPath = Path.Combine(_tempDir, "settings.json");
        var service = new SettingsService(_logging, settingsPath);

        SettingsLoadResult result = service.Load();

        Assert.False(result.WasRecoveredFromCorruption);
        Assert.Null(result.WarningMessage);
        Assert.Equal(AppSettings.CurrentSchemaVersion, result.Settings.SchemaVersion);
        Assert.Equal(0.85f, result.Settings.MasterVolume);
        Assert.False(result.Settings.IsMuted);
        Assert.Empty(result.Settings.Sounds);
    }

    [Fact]
    public void SaveAndLoad_RoundTripsLibraryAndSettings()
    {
        string settingsPath = Path.Combine(_tempDir, "settings.json");
        var service = new SettingsService(_logging, settingsPath);

        var input = new AppSettings
        {
            MasterVolume = 0.65f,
            IsMuted = true,
            Sounds =
            [
                new SoundItem
                {
                    Id = "sound-1",
                    Name = "Airhorn",
                    FilePath = @"C:\Audio\airhorn.wav",
                    TileColor = "#3B82F6",
                    Volume = 0.9f,
                    IsEnabled = true
                }
            ]
        };

        service.Save(input);
        SettingsLoadResult loaded = service.Load();

        Assert.False(loaded.WasRecoveredFromCorruption);
        Assert.Equal(0.65f, loaded.Settings.MasterVolume);
        Assert.True(loaded.Settings.IsMuted);
        SoundItem sound = Assert.Single(loaded.Settings.Sounds);
        Assert.Equal("sound-1", sound.Id);
        Assert.Equal("Airhorn", sound.Name);
        Assert.Equal(@"C:\Audio\airhorn.wav", sound.FilePath);
        Assert.Equal("#3B82F6", sound.TileColor);
        Assert.Equal(0.9f, sound.Volume);
        Assert.Empty(Directory.GetFiles(_tempDir, "*.tmp"));
    }

    [Fact]
    public void Load_WhenJsonCorrupted_CreatesBackupAndReturnsDefaults()
    {
        string settingsPath = Path.Combine(_tempDir, "settings.json");
        const string corruptPayload = "{ invalid json ::: [";
        File.WriteAllText(settingsPath, corruptPayload);

        var service = new SettingsService(_logging, settingsPath);
        SettingsLoadResult result = service.Load();

        Assert.True(result.WasRecoveredFromCorruption);
        Assert.NotNull(result.BackupFilePath);
        Assert.True(File.Exists(result.BackupFilePath));
        Assert.Equal(corruptPayload, File.ReadAllText(result.BackupFilePath!));
        Assert.NotNull(result.WarningMessage);
        Assert.Empty(result.Settings.Sounds);
    }

    [Fact]
    public void Load_WhenOlderSchemaVersion_CreatesBackupAndMigrates()
    {
        string settingsPath = Path.Combine(_tempDir, "settings.json");
        File.WriteAllText(settingsPath, """{"SchemaVersion": 1, "MasterVolume": 0.5, "Sounds": [{"Id": "s1", "Name": "Bell", "FilePath": "C:\\bell.wav"}]}""");

        var service = new SettingsService(_logging, settingsPath);
        SettingsLoadResult result = service.Load();

        Assert.False(result.WasRecoveredFromCorruption);
        Assert.NotNull(result.BackupFilePath);
        Assert.True(File.Exists(result.BackupFilePath));
        Assert.Equal(AppSettings.CurrentSchemaVersion, result.Settings.SchemaVersion);
        Assert.Equal(0.5f, result.Settings.MasterVolume);
        Assert.Single(result.Settings.Sounds);
        Assert.True(result.Settings.GlobalShortcutsEnabled);
        Assert.Equal(14, result.Settings.Shortcuts.Count);
    }

    public void Dispose()
    {
        _logging.Dispose();
        if (Directory.Exists(_tempDir))
        {
            Directory.Delete(_tempDir, recursive: true);
        }
    }
}
