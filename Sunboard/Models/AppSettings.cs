using System.Text.Json.Serialization;

namespace Sunboard.Models;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum VoiceLimitPolicy
{
    StopOldest = 0,
    RejectNew = 1
}

/// <summary>
/// Persisted application configuration and sound library metadata.
/// </summary>
public sealed class AppSettings
{
    public const int CurrentSchemaVersion = 2;

    public int SchemaVersion { get; set; } = CurrentSchemaVersion;
    public float MasterVolume { get; set; } = 0.85f;
    public bool IsMuted { get; set; }
    public bool GlobalShortcutsEnabled { get; set; } = true;
    public List<SoundItem> Sounds { get; set; } = [];
    public List<ShortcutBinding> Shortcuts { get; set; } = [];
    public List<SoundCategory> Categories { get; set; } = [];

    // Audio hardening settings (Phase 3)
    public int MaxSimultaneousVoices { get; set; } = 8;
    public VoiceLimitPolicy VoiceLimitPolicy { get; set; } = VoiceLimitPolicy.StopOldest;
    public bool StopPreviousOnPlay { get; set; } = true;

    // Audio output & dual routing settings (Phase 4)
    public OutputRoutingMode OutputRoutingMode { get; set; } = OutputRoutingMode.MainOnly;
    public string? SelectedPrimaryDeviceId { get; set; }
    public string? SelectedPrimaryDeviceName { get; set; }
    public string? SelectedSecondaryDeviceId { get; set; }
    public string? SelectedSecondaryDeviceName { get; set; }

    // System tray & startup settings (Phase 5)
    public bool MinimizeToTray { get; set; }
    public bool CloseToTray { get; set; }
    public bool StartMinimizedToTray { get; set; }
    public bool StartWithWindows { get; set; }

    // Library management settings (Phase 6)
    public bool CopyImportedSoundsToLibrary { get; set; }
    public string? LibraryDirectory { get; set; }
}
