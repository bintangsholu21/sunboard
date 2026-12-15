using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace Sunboard.Services;

/// <summary>
/// Device-targeted WASAPI shared-mode output backend for a mixer pipeline.
/// Supports both explicit <see cref="MMDevice"/> IDs and optional Windows default endpoint fallback.
/// </summary>
public sealed class WasapiAudioOutputBackend : IAudioOutputBackend
{
    private readonly bool _allowDefaultEndpoint;
    private readonly Lock _sync = new();
    private ISampleProvider? _mixerProvider;
    private WasapiOut? _wasapiOut;
    private MMDevice? _activeDevice;
    private string? _deviceId;
    private bool _disposed;

    public WasapiAudioOutputBackend(bool allowDefaultEndpoint)
    {
        _allowDefaultEndpoint = allowDefaultEndpoint;
    }

    public event EventHandler<Exception>? OutputFailed;

    public string? DeviceId
    {
        get
        {
            lock (_sync)
            {
                return _deviceId;
            }
        }
    }

    public bool IsStarted
    {
        get
        {
            lock (_sync)
            {
                return _wasapiOut is not null && _wasapiOut.PlaybackState == PlaybackState.Playing;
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
        string? normalized = string.IsNullOrWhiteSpace(deviceId) ? null : deviceId.Trim();
        bool changed;
        lock (_sync)
        {
            changed = !string.Equals(_deviceId, normalized, StringComparison.OrdinalIgnoreCase);
            _deviceId = normalized;
        }

        if (changed)
        {
            StopAndRelease();
        }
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

            if (_wasapiOut is not null)
            {
                if (_wasapiOut.PlaybackState != PlaybackState.Playing)
                {
                    _wasapiOut.Play();
                }

                return;
            }

            MMDevice device = ResolveEndpoint(_deviceId);
            WasapiOut? player = null;
            try
            {
                ISampleProvider adapted = AudioSampleHelpers.AdaptToDeviceMixFormat(
                    _mixerProvider,
                    device.AudioClient.MixFormat);

                player = new WasapiOut(device, AudioClientShareMode.Shared, useEventSync: true, latency: 60);
                player.PlaybackStopped += OnPlaybackStopped;
                player.Init(adapted);
                player.Play();

                _activeDevice = device;
                _wasapiOut = player;
            }
            catch
            {
                if (player is not null)
                {
                    player.PlaybackStopped -= OnPlaybackStopped;
                    player.Dispose();
                }

                device.Dispose();
                throw;
            }
        }
    }

    public void StopAndRelease()
    {
        WasapiOut? playerToDispose;
        MMDevice? deviceToDispose;

        lock (_sync)
        {
            playerToDispose = _wasapiOut;
            deviceToDispose = _activeDevice;
            _wasapiOut = null;
            _activeDevice = null;
        }

        if (playerToDispose is not null)
        {
            playerToDispose.PlaybackStopped -= OnPlaybackStopped;
            try
            {
                playerToDispose.Stop();
            }
            catch
            {
                // Ignore stop errors if device was unplugged.
            }

            try
            {
                playerToDispose.Dispose();
            }
            catch
            {
                // Ignore native handle disposal errors.
            }
        }

        if (deviceToDispose is not null)
        {
            try
            {
                deviceToDispose.Dispose();
            }
            catch
            {
                // Ignore MMDevice disposal errors.
            }
        }
    }

    private MMDevice ResolveEndpoint(string? deviceId)
    {
        using var enumerator = new MMDeviceEnumerator();

        if (string.IsNullOrWhiteSpace(deviceId))
        {
            if (!_allowDefaultEndpoint)
            {
                throw new InvalidOperationException("Perangkat Secondary Output belum dipilih.");
            }

            if (!enumerator.HasDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia))
            {
                throw new InvalidOperationException("Tidak ada default Windows audio output yang aktif.");
            }

            return enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
        }

        MMDevice device = enumerator.GetDevice(deviceId);
        if (device.State != DeviceState.Active)
        {
            string friendly = device.FriendlyName;
            device.Dispose();
            throw new InvalidOperationException($"Perangkat audio '{friendly}' tidak tersedia atau sedang tidak aktif.");
        }

        return device;
    }

    private void OnPlaybackStopped(object? sender, StoppedEventArgs e)
    {
        if (sender is not WasapiOut player)
        {
            return;
        }

        MMDevice? deviceToDispose = null;
        lock (_sync)
        {
            if (ReferenceEquals(_wasapiOut, player))
            {
                _wasapiOut = null;
                deviceToDispose = _activeDevice;
                _activeDevice = null;
            }
        }

        player.PlaybackStopped -= OnPlaybackStopped;
        _ = Task.Run(() =>
        {
            try
            {
                player.Dispose();
            }
            catch
            {
                // Ignore disposal errors.
            }

            try
            {
                deviceToDispose?.Dispose();
            }
            catch
            {
                // Ignore MMDevice disposal errors.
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
