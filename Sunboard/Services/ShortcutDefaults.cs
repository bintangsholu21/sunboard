using Sunboard.Models;

namespace Sunboard.Services;

/// <summary>
/// Builds the default numpad shortcut presets matching Section 11.1 of the Sunboard specification.
/// </summary>
public static class ShortcutDefaults
{
    public static List<ShortcutBinding> CreateDefaultBindings() =>
    [
        CreateSlotBinding("NumPad7", 1),
        CreateSlotBinding("NumPad8", 2),
        CreateSlotBinding("NumPad9", 3),
        CreateSlotBinding("NumPad4", 4),
        CreateSlotBinding("NumPad5", 5),
        CreateSlotBinding("NumPad6", 6),
        CreateSlotBinding("NumPad1", 7),
        CreateSlotBinding("NumPad2", 8),
        CreateSlotBinding("NumPad3", 9),
        CreateGlobalBinding("NumPad0", ShortcutAction.StopAll, isEnabled: true),
        CreateGlobalBinding("Decimal", ShortcutAction.ToggleMute, isEnabled: true),
        CreateGlobalBinding("Add", ShortcutAction.VolumeUp, isEnabled: true),
        CreateGlobalBinding("Subtract", ShortcutAction.VolumeDown, isEnabled: true),
        CreateGlobalBinding("NumPadEnter", ShortcutAction.RandomSound, isEnabled: false)
    ];

    private static ShortcutBinding CreateSlotBinding(string key, int slotIndex) => new()
    {
        Id = $"default-slot-{slotIndex}",
        Key = key,
        Modifiers = ShortcutModifiers.None,
        Action = ShortcutAction.PlaySlot,
        SlotIndex = slotIndex,
        IsEnabled = true,
        DisplayText = KeyNormalization.FormatDisplayText(key, ShortcutModifiers.None)
    };

    private static ShortcutBinding CreateGlobalBinding(string key, ShortcutAction action, bool isEnabled) => new()
    {
        Id = $"default-{action.ToString().ToLowerInvariant()}",
        Key = key,
        Modifiers = ShortcutModifiers.None,
        Action = action,
        IsEnabled = isEnabled,
        DisplayText = KeyNormalization.FormatDisplayText(key, ShortcutModifiers.None)
    };
}
