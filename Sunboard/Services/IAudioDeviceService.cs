using Sunboard.Models;

namespace Sunboard.Services;

/// <summary>
/// Enumerates Windows audio playback endpoints and monitors hot-plug / removal notifications.
/// </summary>
public interface IAudioDeviceService : IDisposable
{
    event EventHandler? DevicesChanged;

    IReadOnlyList<AudioDeviceInfo> GetActiveOutputDevices();
    AudioDeviceInfo? FindActiveDevice(string? deviceId);
    string? GetDefaultOutputDeviceId();
}
