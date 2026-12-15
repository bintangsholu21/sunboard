using System.IO;
using Sunboard.Models;

namespace Sunboard.Services;

/// <summary>
/// Default implementation of <see cref="ISoundLibraryService"/>.
/// </summary>
public sealed class SoundLibraryService : ISoundLibraryService
{
    private static readonly string[] TilePalette =
    [
        "#F59E0B", // Amber
        "#8B5CF6", // Violet
        "#3B82F6", // Blue
        "#10B981", // Emerald
        "#EF4444", // Red
        "#EC4899", // Pink
        "#06B6D4", // Cyan
        "#F97316"  // Orange
    ];

    private static readonly string[] IconPalette =
    [
        "📢", "🎵", "🎙️", "😂", "🚨", "👏",
        "🔔", "🔥", "⚡", "💥", "🥁", "✨"
    ];

    private readonly ISettingsService _settingsService;
    private readonly IAudioFormatValidator _validator;
    private readonly ILoggingService _logging;
    private readonly string _defaultLibraryDirectory;
    private readonly Lock _sync = new();

    public SoundLibraryService(
        ISettingsService settingsService,
        IAudioFormatValidator validator,
        ILoggingService logging,
        string? defaultLibraryDirectory = null)
    {
        _settingsService = settingsService ?? throw new ArgumentNullException(nameof(settingsService));
        _validator = validator ?? throw new ArgumentNullException(nameof(validator));
        _logging = logging ?? throw new ArgumentNullException(nameof(logging));

        if (!string.IsNullOrWhiteSpace(defaultLibraryDirectory))
        {
            _defaultLibraryDirectory = Path.GetFullPath(defaultLibraryDirectory);
        }
        else
        {
            string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            _defaultLibraryDirectory = Path.Combine(localAppData, "Sunboard", "Sounds");
        }

        SettingsLoadResult loadResult = _settingsService.Load();
        CurrentSettings = loadResult.Settings;
        StartupWarning = loadResult.WarningMessage;
    }

    public AppSettings CurrentSettings { get; }
    public string? StartupWarning { get; }

    public string EffectiveLibraryDirectory
    {
        get
        {
            lock (_sync)
            {
                return string.IsNullOrWhiteSpace(CurrentSettings.LibraryDirectory)
                    ? _defaultLibraryDirectory
                    : NormalizePathSafe(CurrentSettings.LibraryDirectory) is { Length: > 0 } custom
                        ? custom
                        : _defaultLibraryDirectory;
            }
        }
    }

    public IReadOnlyList<SoundItem> Sounds
    {
        get
        {
            lock (_sync)
            {
                return CurrentSettings.Sounds.ToList();
            }
        }
    }

    public IReadOnlyList<SoundCategory> Categories
    {
        get
        {
            lock (_sync)
            {
                return CurrentSettings.Categories.ToList();
            }
        }
    }

    public async Task<SoundImportResult> ImportFilesAsync(IEnumerable<string> filePaths)
    {
        ArgumentNullException.ThrowIfNull(filePaths);

        List<string> candidatePaths = filePaths
            .Where(p => !string.IsNullOrWhiteSpace(p))
            .ToList();

        return await Task.Run(() =>
        {
            var added = new List<SoundItem>();
            var duplicates = new List<string>();
            var failures = new List<SoundImportFailure>();

            HashSet<string> existingPaths;
            int colorIndex;
            bool copyToLibrary;
            string targetLibraryDir;
            lock (_sync)
            {
                existingPaths = new HashSet<string>(
                    CurrentSettings.Sounds
                        .Select(s => NormalizePathSafe(s.FilePath))
                        .Where(p => !string.IsNullOrEmpty(p)),
                    StringComparer.OrdinalIgnoreCase);
                colorIndex = CurrentSettings.Sounds.Count;
                copyToLibrary = CurrentSettings.CopyImportedSoundsToLibrary;
                targetLibraryDir = EffectiveLibraryDirectory;
            }

            var batchSeenPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (string rawPath in candidatePaths)
            {
                string canonicalPath = NormalizePathSafe(rawPath);
                if (string.IsNullOrEmpty(canonicalPath))
                {
                    failures.Add(new SoundImportFailure(rawPath, "Path file tidak valid."));
                    continue;
                }

                if (existingPaths.Contains(canonicalPath) || !batchSeenPaths.Add(canonicalPath))
                {
                    duplicates.Add(canonicalPath);
                    continue;
                }

                AudioValidationResult validation = _validator.ValidateAudioFile(canonicalPath);
                if (!validation.IsValid)
                {
                    failures.Add(new SoundImportFailure(canonicalPath, validation.ErrorMessage ?? "File tidak valid."));
                    continue;
                }

                string storedPath = canonicalPath;
                if (copyToLibrary)
                {
                    try
                    {
                        storedPath = CopyFileToLibraryDirectory(canonicalPath, targetLibraryDir);
                    }
                    catch (Exception ex)
                    {
                        failures.Add(new SoundImportFailure(canonicalPath, $"Gagal menyalin file ke library: {ex.Message}"));
                        continue;
                    }
                }

                string displayName = Path.GetFileNameWithoutExtension(canonicalPath);
                if (string.IsNullOrWhiteSpace(displayName))
                {
                    displayName = Path.GetFileName(canonicalPath);
                }

                var item = new SoundItem
                {
                    Id = Guid.NewGuid().ToString("N"),
                    Name = displayName,
                    FilePath = storedPath,
                    TileColor = TilePalette[colorIndex % TilePalette.Length],
                    Icon = IconPalette[colorIndex % IconPalette.Length],
                    DurationSeconds = validation.Duration?.TotalSeconds,
                    Volume = 1.0f,
                    IsEnabled = true,
                    DateAdded = DateTimeOffset.UtcNow
                };

                colorIndex++;
                added.Add(item);
            }

            if (added.Count > 0)
            {
                lock (_sync)
                {
                    CurrentSettings.Sounds.AddRange(added);
                    _settingsService.Save(CurrentSettings);
                }

                _logging.Info($"Imported {added.Count} sound(s). Duplicates: {duplicates.Count}, Failed: {failures.Count}.");
            }

            return new SoundImportResult(added, duplicates, failures);
        }).ConfigureAwait(false);
    }

    public bool RemoveSound(string soundId)
    {
        if (string.IsNullOrWhiteSpace(soundId))
        {
            return false;
        }

        lock (_sync)
        {
            int removed = CurrentSettings.Sounds.RemoveAll(s => s.Id == soundId);
            if (removed == 0)
            {
                return false;
            }

            _settingsService.Save(CurrentSettings);
            _logging.Info($"Removed sound entry '{soundId}' from library (source file untouched).");
            return true;
        }
    }

    public bool RenameSound(string soundId, string newName)
    {
        if (string.IsNullOrWhiteSpace(soundId) || string.IsNullOrWhiteSpace(newName))
        {
            return false;
        }

        lock (_sync)
        {
            SoundItem? item = CurrentSettings.Sounds.FirstOrDefault(s => s.Id == soundId);
            if (item is null)
            {
                return false;
            }

            item.Name = newName.Trim();
            _settingsService.Save(CurrentSettings);
            return true;
        }
    }

    public bool UpdateSoundAppearance(string soundId, string? tileColor, string? icon)
    {
        if (string.IsNullOrWhiteSpace(soundId))
        {
            return false;
        }

        lock (_sync)
        {
            SoundItem? item = CurrentSettings.Sounds.FirstOrDefault(s => s.Id == soundId);
            if (item is null)
            {
                return false;
            }

            if (!string.IsNullOrWhiteSpace(tileColor))
            {
                item.TileColor = tileColor.Trim();
            }

            if (!string.IsNullOrWhiteSpace(icon))
            {
                item.Icon = icon.Trim();
            }

            _settingsService.Save(CurrentSettings);
            return true;
        }
    }

    public bool UpdateSoundVolume(string soundId, float volume, bool saveImmediately = true)
    {
        if (string.IsNullOrWhiteSpace(soundId))
        {
            return false;
        }

        lock (_sync)
        {
            SoundItem? item = CurrentSettings.Sounds.FirstOrDefault(s => s.Id == soundId);
            if (item is null)
            {
                return false;
            }

            item.Volume = Math.Clamp(volume, 0f, 1f);
            if (saveImmediately)
            {
                _settingsService.Save(CurrentSettings);
            }

            return true;
        }
    }

    public bool UpdateSoundTrimRange(
        string soundId,
        double? trimStartSeconds,
        double? trimEndSeconds,
        double? durationSeconds = null)
    {
        if (string.IsNullOrWhiteSpace(soundId))
        {
            return false;
        }

        lock (_sync)
        {
            SoundItem? item = CurrentSettings.Sounds.FirstOrDefault(s => s.Id == soundId);
            if (item is null)
            {
                return false;
            }

            if (durationSeconds is > 0)
            {
                item.DurationSeconds = durationSeconds.Value;
            }

            double start = Math.Max(0.0, trimStartSeconds ?? 0.0);
            double? end = trimEndSeconds;

            if (item.DurationSeconds is > 0.05)
            {
                double maxDur = item.DurationSeconds.Value;
                start = Math.Clamp(start, 0.0, Math.Max(0.0, maxDur - 0.05));
                if (end is not null)
                {
                    end = Math.Clamp(end.Value, start + 0.05, maxDur);
                }
            }
            else if (end is not null && end.Value < start + 0.05)
            {
                end = start + 0.05;
            }

            bool isFullRange = start <= 0.005 &&
                               (end is null || (item.DurationSeconds is > 0 && end.Value >= item.DurationSeconds.Value - 0.02));
            if (isFullRange)
            {
                item.TrimStartSeconds = null;
                item.TrimEndSeconds = null;
            }
            else
            {
                item.TrimStartSeconds = Math.Round(start, 3);
                item.TrimEndSeconds = end is not null ? Math.Round(end.Value, 3) : null;
            }

            _settingsService.Save(CurrentSettings);
            return true;
        }
    }

    public SoundUpdateResult RelinkSound(string soundId, string newFilePath)
    {
        if (string.IsNullOrWhiteSpace(soundId))
        {
            return new SoundUpdateResult(false, "ID sound tidak valid.");
        }

        string canonicalPath = NormalizePathSafe(newFilePath);
        if (string.IsNullOrEmpty(canonicalPath))
        {
            return new SoundUpdateResult(false, "Path file tidak valid.");
        }

        AudioValidationResult validation = _validator.ValidateAudioFile(canonicalPath);
        if (!validation.IsValid)
        {
            return new SoundUpdateResult(false, validation.ErrorMessage ?? "File audio tidak valid.");
        }

        lock (_sync)
        {
            SoundItem? item = CurrentSettings.Sounds.FirstOrDefault(s => s.Id == soundId);
            if (item is null)
            {
                return new SoundUpdateResult(false, "Sound tidak ditemukan di library.");
            }

            bool duplicateExists = CurrentSettings.Sounds.Any(s =>
                s.Id != soundId &&
                string.Equals(NormalizePathSafe(s.FilePath), canonicalPath, StringComparison.OrdinalIgnoreCase));

            if (duplicateExists)
            {
                return new SoundUpdateResult(false, "File tersebut sudah terdaftar pada tile lain.");
            }

            item.FilePath = canonicalPath;
            item.DurationSeconds = validation.Duration?.TotalSeconds;
            item.TrimStartSeconds = null;
            item.TrimEndSeconds = null;
            _settingsService.Save(CurrentSettings);
            _logging.Info($"Relinked sound '{item.Name}' ({soundId}) to '{canonicalPath}'.");
            return new SoundUpdateResult(true, null, item);
        }
    }

    public void UpdateMasterSettings(float masterVolume, bool isMuted, bool saveImmediately = true)
    {
        lock (_sync)
        {
            CurrentSettings.MasterVolume = Math.Clamp(masterVolume, 0f, 1f);
            CurrentSettings.IsMuted = isMuted;
            if (saveImmediately)
            {
                _settingsService.Save(CurrentSettings);
            }
        }
    }

    public void UpdatePlaybackLimits(int maxSimultaneousVoices, VoiceLimitPolicy policy, bool saveImmediately = true)
    {
        lock (_sync)
        {
            CurrentSettings.MaxSimultaneousVoices = Math.Clamp(maxSimultaneousVoices, 1, 64);
            CurrentSettings.VoiceLimitPolicy = policy;
            if (saveImmediately)
            {
                _settingsService.Save(CurrentSettings);
            }
        }
    }

    public void UpdateStopPreviousOnPlay(bool stopPreviousOnPlay)
    {
        lock (_sync)
        {
            CurrentSettings.StopPreviousOnPlay = stopPreviousOnPlay;
            _settingsService.Save(CurrentSettings);
        }
    }

    public void UpdateOutputRouting(
        OutputRoutingMode mode,
        string? primaryDeviceId,
        string? primaryDeviceName,
        string? secondaryDeviceId,
        string? secondaryDeviceName)
    {
        lock (_sync)
        {
            CurrentSettings.OutputRoutingMode = mode;
            CurrentSettings.SelectedPrimaryDeviceId = primaryDeviceId;
            CurrentSettings.SelectedPrimaryDeviceName = primaryDeviceName;
            CurrentSettings.SelectedSecondaryDeviceId = secondaryDeviceId;
            CurrentSettings.SelectedSecondaryDeviceName = secondaryDeviceName;
            _settingsService.Save(CurrentSettings);
        }
    }

    public bool UpdateSoundCategory(string soundId, string? categoryId)
    {
        if (string.IsNullOrWhiteSpace(soundId))
        {
            return false;
        }

        lock (_sync)
        {
            SoundItem? item = CurrentSettings.Sounds.FirstOrDefault(s => s.Id == soundId);
            if (item is null)
            {
                return false;
            }

            item.CategoryId = string.IsNullOrWhiteSpace(categoryId) ? null : categoryId.Trim();
            _settingsService.Save(CurrentSettings);
            return true;
        }
    }

    public SoundCategory? AddCategory(string name, string color = "#F59E0B")
    {
        string trimmed = name?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(trimmed))
        {
            return null;
        }

        lock (_sync)
        {
            bool exists = CurrentSettings.Categories.Any(c =>
                string.Equals(c.Name, trimmed, StringComparison.OrdinalIgnoreCase));
            if (exists)
            {
                return null;
            }

            var category = new SoundCategory
            {
                Id = Guid.NewGuid().ToString("N"),
                Name = trimmed,
                Color = string.IsNullOrWhiteSpace(color) ? "#F59E0B" : color.Trim()
            };

            CurrentSettings.Categories.Add(category);
            _settingsService.Save(CurrentSettings);
            _logging.Info($"Added category '{trimmed}'.");
            return category;
        }
    }

    public bool RemoveCategory(string categoryId)
    {
        if (string.IsNullOrWhiteSpace(categoryId))
        {
            return false;
        }

        lock (_sync)
        {
            int removed = CurrentSettings.Categories.RemoveAll(c => c.Id == categoryId);
            if (removed == 0)
            {
                return false;
            }

            foreach (SoundItem sound in CurrentSettings.Sounds)
            {
                if (string.Equals(sound.CategoryId, categoryId, StringComparison.Ordinal))
                {
                    sound.CategoryId = null;
                }
            }

            _settingsService.Save(CurrentSettings);
            _logging.Info($"Removed category '{categoryId}'.");
            return true;
        }
    }

    public SoundUpdateResult CopySoundToLibrary(string soundId)
    {
        if (string.IsNullOrWhiteSpace(soundId))
        {
            return new SoundUpdateResult(false, "ID sound tidak valid.");
        }

        string sourcePath;
        string targetDir;
        lock (_sync)
        {
            SoundItem? item = CurrentSettings.Sounds.FirstOrDefault(s => s.Id == soundId);
            if (item is null)
            {
                return new SoundUpdateResult(false, "Sound tidak ditemukan di library.");
            }

            sourcePath = item.FilePath;
            targetDir = EffectiveLibraryDirectory;
        }

        if (string.IsNullOrWhiteSpace(sourcePath) || !File.Exists(sourcePath))
        {
            return new SoundUpdateResult(false, "File audio sumber tidak ditemukan di disk.");
        }

        string copiedPath;
        try
        {
            copiedPath = CopyFileToLibraryDirectory(NormalizePathSafe(sourcePath), targetDir);
        }
        catch (Exception ex)
        {
            _logging.Error($"Failed to copy '{sourcePath}' to library.", ex);
            return new SoundUpdateResult(false, $"Gagal menyalin file: {ex.Message}");
        }

        lock (_sync)
        {
            SoundItem? item = CurrentSettings.Sounds.FirstOrDefault(s => s.Id == soundId);
            if (item is null)
            {
                return new SoundUpdateResult(false, "Sound tidak ditemukan di library.");
            }

            item.FilePath = copiedPath;
            _settingsService.Save(CurrentSettings);
            _logging.Info($"Copied sound '{item.Name}' to library '{copiedPath}'.");
            return new SoundUpdateResult(true, null, item);
        }
    }

    public void UpdateTrayAndStartupSettings(
        bool minimizeToTray,
        bool closeToTray,
        bool startMinimizedToTray,
        bool startWithWindows)
    {
        lock (_sync)
        {
            CurrentSettings.MinimizeToTray = minimizeToTray;
            CurrentSettings.CloseToTray = closeToTray;
            CurrentSettings.StartMinimizedToTray = startMinimizedToTray;
            CurrentSettings.StartWithWindows = startWithWindows;
            _settingsService.Save(CurrentSettings);
        }
    }

    public void UpdateLibraryCopySettings(bool copyOnImport, string? libraryDirectory = null)
    {
        lock (_sync)
        {
            CurrentSettings.CopyImportedSoundsToLibrary = copyOnImport;
            if (libraryDirectory is not null)
            {
                CurrentSettings.LibraryDirectory = string.IsNullOrWhiteSpace(libraryDirectory)
                    ? null
                    : NormalizePathSafe(libraryDirectory);
            }

            _settingsService.Save(CurrentSettings);
        }
    }

    private static string CopyFileToLibraryDirectory(string canonicalSourcePath, string targetDirectory)
    {
        Directory.CreateDirectory(targetDirectory);

        string normalizedDir = Path.GetFullPath(targetDirectory).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        if (canonicalSourcePath.StartsWith(normalizedDir + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
        {
            return canonicalSourcePath;
        }

        string fileName = Path.GetFileName(canonicalSourcePath);
        string baseName = Path.GetFileNameWithoutExtension(fileName);
        string ext = Path.GetExtension(fileName);

        string candidate = Path.Combine(normalizedDir, fileName);
        int counter = 2;
        while (File.Exists(candidate))
        {
            candidate = Path.Combine(normalizedDir, $"{baseName} ({counter}){ext}");
            counter++;
        }

        File.Copy(canonicalSourcePath, candidate, overwrite: false);
        return candidate;
    }

    public void SaveNow()
    {
        lock (_sync)
        {
            _settingsService.Save(CurrentSettings);
        }
    }

    private static string NormalizePathSafe(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return string.Empty;
        }

        try
        {
            return Path.GetFullPath(path.Trim());
        }
        catch
        {
            return string.Empty;
        }
    }
}
