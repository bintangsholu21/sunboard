using NAudio.Wave;

namespace Sunboard.Services;

/// <summary>
/// Abstraction over the underlying audio output player for a mixer pipeline endpoint.
/// </summary>
public interface IAudioOutputBackend : IDisposable
{
    event EventHandler<Exception>? OutputFailed;

    string? DeviceId { get; }
    bool IsStarted { get; }

    void Initialize(ISampleProvider mixerProvider);
    void SetDevice(string? deviceId);
    void EnsureStarted();
    void StopAndRelease();
}
