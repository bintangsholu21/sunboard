namespace Sunboard.Models;

[Flags]
public enum ShortcutModifiers
{
    None = 0,
    Ctrl = 1,
    Alt = 2,
    Shift = 4,
    Win = 8
}

public enum ShortcutAction
{
    PlaySound = 0,
    PlaySlot = 1,
    StopAll = 2,
    ToggleMute = 3,
    VolumeUp = 4,
    VolumeDown = 5,
    RandomSound = 6
}

/// <summary>
/// Represents a persisted global keyboard shortcut mapping.
/// </summary>
public sealed class ShortcutBinding
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Key { get; set; } = string.Empty;
    public ShortcutModifiers Modifiers { get; set; } = ShortcutModifiers.None;
    public ShortcutAction Action { get; set; } = ShortcutAction.PlaySound;
    public string? TargetSoundId { get; set; }
    public int? SlotIndex { get; set; }
    public bool IsEnabled { get; set; } = true;
    public string DisplayText { get; set; } = string.Empty;
}
