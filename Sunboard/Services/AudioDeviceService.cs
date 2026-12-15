using NAudio.CoreAudioApi;
using NAudio.CoreAudioApi.Interfaces;
using Sunboard.Models;

namespace Sunboard.Services;

/// <summary>
/// WASAPI / CoreAudio endpoint enumerator backed by <see cref="MMDeviceEnumerator"/> and <see cref="IMMNotificationClient"/>.
/// Never alters the Windows system default audio device.
/// </summary>
public sealed class AudioDeviceService : IAudioDeviceService, IMMNotificationClient
{
    private static readonly string[] VirtualAudioKeywords =
    [
        "VB-Audio",
        "CABLE",
        "Virtual",
        "VoiceMeeter",
        "Hi-Fi Cable"
    ];

    private readonly ILoggingService _logging;
    private readonly MMDeviceEnumerator _enumerator;
    private bool _disposed;

    public AudioDeviceService(ILoggingService logging)
    {
        _logging = logging ?? throw new ArgumentNullException(nameof(logging));
        _enumerator = new MMDeviceEnumerator();

        try
        {
            _enumerator.RegisterEndpointNotificationCallback(this);
        }
        catch (Exception ex)
        {
            _logging.Warning($"Failed to register audio device notification callback: {ex.Message}");
        }
    }

    public event EventHandler? DevicesChanged;

    public IReadOnlyList<AudioDeviceInfo> GetActiveOutputDevices()
    {
        if (_disposed)
        {
            return [];
        }

        var result = new List<AudioDeviceInfo>();
        try
        {
            string? defaultId = GetDefaultOutputDeviceId();
            MMDeviceCollection collection = _enumerator.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active);

            foreach (MMDevice device in collection)
            {
                using (device)
                {
                    try
                    {
                        string id = device.ID;
                        string name = device.FriendlyName;
                        bool isDefault = !string.IsNullOrWhiteSpace(defaultId) &&
                                         string.Equals(id, defaultId, StringComparison.OrdinalIgnoreCase);
                        bool isVirtual = IsLikelyVirtualDevice(name);

                        result.Add(new AudioDeviceInfo(id, name, isDefault, IsAvailable: true, IsVirtualHint: isVirtual));
                    }
                    catch (Exception ex)
                    {
                        _logging.Warning($"Skipped unreadable audio endpoint during enumeration: {ex.Message}");
                    }
                }
            }
        }
        catch (Exception ex)
        {
            _logging.Error("Failed to enumerate Windows audio output endpoints.", ex);
        }

        return result
            .OrderByDescending(d => d.IsDefault)
            .ThenBy(d => d.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public AudioDeviceInfo? FindActiveDevice(string? deviceId)
    {
        if (string.IsNullOrWhiteSpace(deviceId) || _disposed)
        {
            return null;
        }

        return GetActiveOutputDevices()
            .FirstOrDefault(d => string.Equals(d.Id, deviceId, StringComparison.OrdinalIgnoreCase));
    }

    public string? GetDefaultOutputDeviceId()
    {
        if (_disposed)
        {
            return null;
        }

        try
        {
            if (!_enumerator.HasDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia))
            {
                return null;
            }

            using MMDevice defaultDevice = _enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
            return defaultDevice.ID;
        }
        catch (Exception ex)
        {
            _logging.Warning($"Failed to query default Windows audio output endpoint: {ex.Message}");
            return null;
        }
    }

    private static bool IsLikelyVirtualDevice(string friendlyName)
    {
        if (string.IsNullOrWhiteSpace(friendlyName))
        {
            return false;
        }

        return VirtualAudioKeywords.Any(kw =>
            friendlyName.Contains(kw, StringComparison.OrdinalIgnoreCase));
    }

    public void OnDeviceStateChanged(string deviceId, DeviceState newState)
    {
        if (!_disposed)
        {
            DevicesChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public void OnDeviceAdded(string pwstrDeviceId)
    {
        if (!_disposed)
        {
            DevicesChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public void OnDeviceRemoved(string deviceId)
    {
        if (!_disposed)
        {
            DevicesChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public void OnDefaultDeviceChanged(DataFlow flow, Role role, string defaultDeviceId)
    {
        if (!_disposed && flow == DataFlow.Render && role == Role.Multimedia)
        {
            DevicesChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public void OnPropertyValueChanged(string pwstrDeviceId, PropertyKey key)
    {
        // Ignored to avoid excessive UI refreshes on unrelated endpoint metadata updates.
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        try
        {
            _enumerator.UnregisterEndpointNotificationCallback(this);
        }
        catch
        {
            // Ignore unregister errors on shutdown.
        }

        _enumerator.Dispose();
    }
}
