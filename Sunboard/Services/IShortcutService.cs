using Sunboard.Models;

namespace Sunboard.Services;

public sealed record ShortcutValidationResult(bool IsValid, string? ErrorMessage);

public sealed record ShortcutOperationResult(bool Succeeded, string? ErrorMessage, ShortcutBinding? Binding = null);

public sealed record EffectiveShortcutInfo(string? DisplayText, bool IsCustom);

/// <summary>
/// Manages shortcut bindings, conflict/system validation, persistence, and synchronization with the keyboard hook.
/// </summary>
public interface IShortcutService
{
    event EventHandler? BindingsChanged;

    bool GlobalShortcutsEnabled { get; }
    IReadOnlyList<ShortcutBinding> Bindings { get; }

    ShortcutValidationResult ValidateShortcut(string key, ShortcutModifiers modifiers, string? excludeBindingId = null);
    void SetGlobalShortcutsEnabled(bool enabled);
    ShortcutOperationResult AssignSoundShortcut(string soundId, string key, ShortcutModifiers modifiers);
    bool ClearSoundShortcut(string soundId);
    ShortcutOperationResult UpdateBindingShortcut(string bindingId, string key, ShortcutModifiers modifiers);
    ShortcutOperationResult SetBindingEnabled(string bindingId, bool isEnabled);
    bool RemoveBindingsForSound(string soundId);
    void ResetToDefaultNumpadMappings();
    EffectiveShortcutInfo GetEffectiveShortcutForSound(string soundId, int zeroBasedIndex);
    string GetTargetLabel(ShortcutBinding binding);
    void SyncToHook();
}
