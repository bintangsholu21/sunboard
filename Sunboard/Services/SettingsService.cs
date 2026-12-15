using System.IO;
using System.Text.Json;
using Sunboard.Models;

namespace Sunboard.Services;

/// <summary>
/// JSON settings persistence with atomic writes, corruption backup/recovery, and schema migration hooks.
/// </summary>
public sealed class SettingsService : ISettingsService
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    private readonly ILoggingService _logging;
    private readonly Lock _sync = new();

    public SettingsService(ILoggingService logging, string? settingsFilePath = null)
    {
        _logging = logging ?? throw new ArgumentNullException(nameof(logging));

        if (!string.IsNullOrWhiteSpace(settingsFilePath))
        {
            SettingsFilePath = Path.GetFullPath(settingsFilePath);
            AppDataDirectory = Path.GetDirectoryName(SettingsFilePath) ?? Path.GetTempPath();
        }
        else
        {
            string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            AppDataDirectory = Path.Combine(appData, "Sunboard");
            SettingsFilePath = Path.Combine(AppDataDirectory, "settings.json");
        }
    }

    public string AppDataDirectory { get; }
    public string SettingsFilePath { get; }

    public SettingsLoadResult Load()
    {
        lock (_sync)
        {
            if (!File.Exists(SettingsFilePath))
            {
                var defaults = CreateDefaultSettings();
                _logging.Info($"Settings file not found at '{SettingsFilePath}'. Using default settings.");
                return new SettingsLoadResult(defaults, false, null, null);
            }

            try
            {
                string json = File.ReadAllText(SettingsFilePath);
                AppSettings? loaded = JsonSerializer.Deserialize<AppSettings>(json, SerializerOptions);

                if (loaded is null)
                {
                    return RecoverFromCorruption("File settings kosong atau tidak valid.");
                }

                string? warning = null;
                string? backupPath = null;

                if (loaded.SchemaVersion < AppSettings.CurrentSchemaVersion)
                {
                    backupPath = CreateBackup($"v{loaded.SchemaVersion}.bak");
                    loaded = Migrate(loaded);
                    warning = $"Konfigurasi dimigrasi ke skema versi {AppSettings.CurrentSchemaVersion}. Backup disimpan.";
                    _logging.Info($"Migrated settings from schema v{loaded.SchemaVersion} with backup '{backupPath}'.");
                }
                else if (loaded.SchemaVersion > AppSettings.CurrentSchemaVersion)
                {
                    warning = $"File settings berasal dari versi skema lebih baru (v{loaded.SchemaVersion}). Sebagian pengaturan mungkin tidak dikenal.";
                    _logging.Warning(warning);
                }

                NormalizeSettings(loaded);
                return new SettingsLoadResult(loaded, false, backupPath, warning);
            }
            catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
            {
                _logging.Error($"Failed to load settings from '{SettingsFilePath}'.", ex);
                return RecoverFromCorruption("File settings rusak dan telah di-backup sebelum memuat pengaturan default.");
            }
        }
    }

    public void Save(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        lock (_sync)
        {
            NormalizeSettings(settings);
            Directory.CreateDirectory(AppDataDirectory);

            string tempPath = Path.Combine(AppDataDirectory, $"{Path.GetFileName(SettingsFilePath)}.{Guid.NewGuid():N}.tmp");
            string json = JsonSerializer.Serialize(settings, SerializerOptions);

            try
            {
                File.WriteAllText(tempPath, json);
                File.Move(tempPath, SettingsFilePath, overwrite: true);
            }
            catch
            {
                try
                {
                    if (File.Exists(tempPath))
                    {
                        File.Delete(tempPath);
                    }
                }
                catch
                {
                    // Best-effort cleanup of temp file.
                }

                throw;
            }
        }
    }

    private SettingsLoadResult RecoverFromCorruption(string reason)
    {
        string? backupPath = CreateBackup("corrupt");
        var defaults = CreateDefaultSettings();
        return new SettingsLoadResult(defaults, true, backupPath, reason);
    }

    private string? CreateBackup(string tag)
    {
        try
        {
            if (!File.Exists(SettingsFilePath))
            {
                return null;
            }

            Directory.CreateDirectory(AppDataDirectory);
            string baseName = Path.GetFileNameWithoutExtension(SettingsFilePath);
            string ext = Path.GetExtension(SettingsFilePath);
            string stamp = DateTimeOffset.UtcNow.ToString("yyyyMMddHHmmss");
            string backupPath = Path.Combine(AppDataDirectory, $"{baseName}.{tag}.{stamp}{ext}");
            File.Copy(SettingsFilePath, backupPath, overwrite: true);
            _logging.Warning($"Created settings backup at '{backupPath}'.");
            return backupPath;
        }
        catch (Exception ex)
        {
            _logging.Error("Failed to create settings backup.", ex);
            return null;
        }
    }

    private static AppSettings Migrate(AppSettings settings)
    {
        if (settings.SchemaVersion < 2)
        {
            settings.Shortcuts ??= [];
            if (settings.Shortcuts.Count == 0)
            {
                settings.Shortcuts = ShortcutDefaults.CreateDefaultBindings();
                settings.GlobalShortcutsEnabled = true;
            }
        }

        settings.SchemaVersion = AppSettings.CurrentSchemaVersion;
        return settings;
    }

    private static AppSettings CreateDefaultSettings() => new()
    {
        SchemaVersion = AppSettings.CurrentSchemaVersion,
        MasterVolume = 0.85f,
        IsMuted = false,
        GlobalShortcutsEnabled = true,
        Sounds = [],
        Shortcuts = ShortcutDefaults.CreateDefaultBindings(),
        Categories =
        [
            new SoundCategory { Id = "cat-effects", Name = "Effects", Color = "#F59E0B" },
            new SoundCategory { Id = "cat-memes", Name = "Memes", Color = "#8B5CF6" },
            new SoundCategory { Id = "cat-alerts", Name = "Alerts", Color = "#EF4444" }
        ]
    };

    private static void NormalizeSettings(AppSettings settings)
    {
        settings.MasterVolume = Math.Clamp(settings.MasterVolume, 0f, 1f);
        settings.MaxSimultaneousVoices = Math.Clamp(settings.MaxSimultaneousVoices, 1, 64);
        settings.Sounds ??= [];
        settings.Shortcuts ??= [];
        settings.Categories ??= [];

        foreach (SoundCategory category in settings.Categories)
        {
            if (string.IsNullOrWhiteSpace(category.Id))
            {
                category.Id = Guid.NewGuid().ToString("N");
            }

            if (string.IsNullOrWhiteSpace(category.Color))
            {
                category.Color = "#F59E0B";
            }
        }

        foreach (SoundItem sound in settings.Sounds)
        {
            if (string.IsNullOrWhiteSpace(sound.Id))
            {
                sound.Id = Guid.NewGuid().ToString("N");
            }

            if (string.IsNullOrWhiteSpace(sound.TileColor))
            {
                sound.TileColor = "#F59E0B";
            }

            if (string.IsNullOrWhiteSpace(sound.Icon))
            {
                sound.Icon = "📢";
            }

            sound.Volume = Math.Clamp(sound.Volume, 0f, 1f);
        }

        foreach (ShortcutBinding binding in settings.Shortcuts)
        {
            if (string.IsNullOrWhiteSpace(binding.Id))
            {
                binding.Id = Guid.NewGuid().ToString("N");
            }

            if (!string.IsNullOrWhiteSpace(binding.Key))
            {
                binding.DisplayText = KeyNormalization.FormatDisplayText(binding.Key, binding.Modifiers);
            }
        }
    }
}
