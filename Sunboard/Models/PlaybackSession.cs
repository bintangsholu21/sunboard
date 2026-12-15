namespace Sunboard.Models;

/// <summary>
/// Runtime-only audio playback session metadata with deterministic, idempotent resource disposal.
/// </summary>
public sealed class PlaybackSession : IDisposable
{
    private int _disposed;
    private IDisposable? _ownedResource;

    public PlaybackSession(string soundId, bool isCachedPlayback, IDisposable? ownedResource = null)
    {
        SessionId = Guid.NewGuid().ToString("N");
        SoundId = soundId;
        StartedAt = DateTimeOffset.UtcNow;
        IsCachedPlayback = isCachedPlayback;
        _ownedResource = ownedResource;
    }

    public string SessionId { get; }
    public string SoundId { get; }
    public DateTimeOffset StartedAt { get; }
    public bool IsCachedPlayback { get; }
    public bool IsDisposed => Volatile.Read(ref _disposed) == 1;

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        IDisposable? resource = Interlocked.Exchange(ref _ownedResource, null);
        if (resource is null)
        {
            return;
        }

        try
        {
            resource.Dispose();
        }
        catch
        {
            // Ignore disposal errors from native audio handles/streams.
        }
    }
}
