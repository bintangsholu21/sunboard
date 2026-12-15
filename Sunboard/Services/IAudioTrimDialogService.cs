using Sunboard.Models;

namespace Sunboard.Services;

public sealed record AudioTrimDialogResult(
    bool Confirmed,
    double? TrimStartSeconds,
    double? TrimEndSeconds,
    double TotalDurationSeconds);

/// <summary>
/// Opens a modal dialog for choosing non-destructive audio clip start/end seconds and previewing playback.
/// </summary>
public interface IAudioTrimDialogService
{
    AudioTrimDialogResult ShowTrimDialog(SoundItem sound, bool isNewImport = false);
}
