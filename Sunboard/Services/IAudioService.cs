using Sunboard.Models;

namespace Sunboard.Services;

public sealed record PlaybackResult(bool Succeeded, string? ErrorMessage);

public sealed record AudioCacheStats(int CachedSoundCount, long CachedBytes, long MaxCacheBytes);

public sealed record AudioWaveformPreview(TimeSpan Duration, IReadOnlyList<double> Peaks);

public sealed record AudioOutputStatus(
    OutputRoutingMode RoutingMode,
    bool IsPrimaryHealthy,
    string? PrimaryWarning,
    bool IsSecondaryHealthy,
    string? SecondaryWarning)
{
    public bool HasWarning => !IsPrimaryHealthy || !IsSecondaryHealthy ||
                              !string.IsNullOrWhiteSpace(PrimaryWarning) ||
                              !string.IsNullOrWhiteSpace(SecondaryWarning);
}

public sealed class PlaybackStateChangedEventArgs : EventArgs
{
    public PlaybackStateChangedEventArgs(string soundId, bool isPlaying, int activePlaybackCount)
    {
        SoundId = soundId;
        IsPlaying = isPlaying;
        ActivePlaybackCount = activePlaybackCount;
    }

    public string SoundId { get; }
    public bool IsPlaying { get; }
    public int ActivePlaybackCount { get; }
}

/// <summary>
/// Hardened multi-sound audio playback engine with persistent dual mixers, bounded cache,
/// voice limit enforcement, device selection, and independent endpoint fallback.
/// </summary>
public interface IAudioService : IAudioFormatValidator, IDisposable
{
    event EventHandler<PlaybackStateChangedEventArgs>? PlaybackStateChanged;
    event EventHandler<string>? AudioErrorOccurred;
    event EventHandler<AudioOutputStatus>? OutputStatusChanged;

    int ActivePlaybackCount { get; }
    int MaxSimultaneousVoices { get; }
    VoiceLimitPolicy VoiceLimitPolicy { get; }
    bool StopPreviousOnPlay { get; }
    AudioOutputStatus OutputStatus { get; }

    Task<PlaybackResult> PlayAsync(SoundItem sound);
    void Stop(string soundId);
    void StopAll();
    void SetMasterVolume(float volume);
    void SetSoundVolume(string soundId, float volume);
    void SetMuted(bool isMuted);
    bool IsPlaying(string soundId);
    void ConfigurePlaybackLimits(int maxSimultaneousVoices, VoiceLimitPolicy policy);
    void SetStopPreviousOnPlay(bool enabled);
    void ConfigureOutputRouting(OutputRoutingMode mode, string? primaryDeviceId, string? secondaryDeviceId);
    AudioCacheStats GetCacheStats();
    void ClearCache();
    void InvalidateCacheForPath(string filePath);
    Task<AudioWaveformPreview?> ExtractWaveformAsync(string filePath, int barCount = 72);
}
