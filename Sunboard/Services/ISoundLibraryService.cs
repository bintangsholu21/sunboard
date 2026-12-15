using Sunboard.Models;

namespace Sunboard.Services;

public sealed record SoundImportFailure(string FilePath, string Reason);

public sealed record SoundImportResult(
    IReadOnlyList<SoundItem> AddedSounds,
    IReadOnlyList<string> DuplicatePaths,
    IReadOnlyList<SoundImportFailure> FailedFiles);

public sealed record SoundUpdateResult(bool Succeeded, string? ErrorMessage, SoundItem? UpdatedSound = null);

/// <summary>
/// Manages sound library metadata, categories, batch import validation, optional copy-to-library, and JSON persistence.
/// Never deletes user audio files on disk.
/// </summary>
public interface ISoundLibraryService
{
    AppSettings CurrentSettings { get; }
    IReadOnlyList<SoundItem> Sounds { get; }
    IReadOnlyList<SoundCategory> Categories { get; }
    string EffectiveLibraryDirectory { get; }
    string? StartupWarning { get; }

    Task<SoundImportResult> ImportFilesAsync(IEnumerable<string> filePaths);
    bool RemoveSound(string soundId);
    bool RenameSound(string soundId, string newName);
    bool UpdateSoundAppearance(string soundId, string? tileColor, string? icon);
    bool UpdateSoundCategory(string soundId, string? categoryId);
    bool UpdateSoundVolume(string soundId, float volume, bool saveImmediately = true);
    bool UpdateSoundTrimRange(string soundId, double? trimStartSeconds, double? trimEndSeconds, double? durationSeconds = null);
    SoundUpdateResult RelinkSound(string soundId, string newFilePath);
    SoundUpdateResult CopySoundToLibrary(string soundId);

    SoundCategory? AddCategory(string name, string color = "#F59E0B");
    bool RemoveCategory(string categoryId);

    void UpdateMasterSettings(float masterVolume, bool isMuted, bool saveImmediately = true);
    void UpdatePlaybackLimits(int maxSimultaneousVoices, VoiceLimitPolicy policy, bool saveImmediately = true);
    void UpdateStopPreviousOnPlay(bool stopPreviousOnPlay);
    void UpdateOutputRouting(
        OutputRoutingMode mode,
        string? primaryDeviceId,
        string? primaryDeviceName,
        string? secondaryDeviceId,
        string? secondaryDeviceName);
    void UpdateTrayAndStartupSettings(
        bool minimizeToTray,
        bool closeToTray,
        bool startMinimizedToTray,
        bool startWithWindows);
    void UpdateLibraryCopySettings(bool copyOnImport, string? libraryDirectory = null);
    void SaveNow();
}
