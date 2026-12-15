using NAudio.Wave;

namespace Sunboard.Services;

/// <summary>
/// NAudio <see cref="WaveOutEvent"/> backend for the persistent mixer pipeline with lazy start,
/// idle release, and device-failure recovery.
/// </summary>
public sealed class WaveOutAudioBackend : IAudioOutputBackend
{
    private readonly Lock _sync = new();
    private ISampleProvider? _mixerProvider;
    private WaveOutEvent? _waveOut;
    private bool _disposed;

    public event EventHandler<Exception>? OutputFailed;

    public string? DeviceId { get; private set; }

    public bool IsStarted
    {
        get
        {
            lock (_sync)
            {
                return _waveOut is not null && _waveOut.PlaybackState == PlaybackState.Playing;
            }
        }
    }

    public void Initialize(ISampleProvider mixerProvider)
    {
        ArgumentNullException.ThrowIfNull(mixerProvider);
        lock (_sync)
        {
            _mixerProvider = mixerProvider;
        }
    }

    public void SetDevice(string? deviceId)
    {
        DeviceId = deviceId;
    }

    public void EnsureStarted()
    {
        lock (_sync)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_mixerProvider is null)
            {
                throw new InvalidOperationException("Audio output backend has not been initialized.");
            }

            if (_waveOut is not null)
            {
                if (_waveOut.PlaybackState != PlaybackState.Playing)
                {
                    _waveOut.Play();
                }

                return;
            }

            var player = new WaveOutEvent
            {
                DesiredLatency = 65,
                NumberOfBuffers = 2
            };

            try
            {
                player.PlaybackStopped += OnWaveOutPlaybackStopped;
                player.Init(_mixerProvider);
                player.Play();
                _waveOut = player;
            }
            catch
            {
                player.PlaybackStopped -= OnWaveOutPlaybackStopped;
                player.Dispose();
                throw;
            }
        }
    }

    public void StopAndRelease()
    {
        WaveOutEvent? toDispose;
        lock (_sync)
        {
            toDispose = _waveOut;
            _waveOut = null;
        }

        if (toDispose is null)
        {
            return;
        }

        toDispose.PlaybackStopped -= OnWaveOutPlaybackStopped;
        try
        {
            toDispose.Stop();
        }
        catch
        {
            // Ignore errors if endpoint was already unplugged.
        }

        try
        {
            toDispose.Dispose();
        }
        catch
        {
            // Ignore native handle disposal errors.
        }
    }

    private void OnWaveOutPlaybackStopped(object? sender, StoppedEventArgs e)
    {
        if (sender is not WaveOutEvent player)
        {
            return;
        }

        lock (_sync)
        {
            if (ReferenceEquals(_waveOut, player))
            {
                _waveOut = null;
            }
        }

        player.PlaybackStopped -= OnWaveOutPlaybackStopped;
        _ = Task.Run(() =>
        {
            try
            {
                player.Dispose();
            }
            catch
            {
                // Ignore native handle disposal errors.
            }
        });

        if (e.Exception is not null && !_disposed)
        {
            OutputFailed?.Invoke(this, e.Exception);
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        StopAndRelease();
    }
}
