using Sunboard.Models;

namespace Sunboard.Services;

public sealed class ShortcutTriggeredEventArgs : EventArgs
{
    public ShortcutTriggeredEventArgs(ShortcutBinding binding)
    {
        Binding = binding;
    }

    public ShortcutBinding Binding { get; }
}

public sealed class KeyCapturedEventArgs : EventArgs
{
    public KeyCapturedEventArgs(string key, ShortcutModifiers modifiers, string displayText)
    {
        Key = key;
        Modifiers = modifiers;
        DisplayText = displayText;
    }

    public string Key { get; }
    public ShortcutModifiers Modifiers { get; }
    public string DisplayText { get; }
}

/// <summary>
/// Global keyboard hook abstraction for triggering shortcuts outside the application window and capturing key chords.
/// </summary>
public interface IKeyboardHookService : IDisposable
{
    event EventHandler<ShortcutTriggeredEventArgs>? ShortcutTriggered;
    event EventHandler<KeyCapturedEventArgs>? KeyCaptured;

    bool IsHookActive { get; }
    string? LastHookError { get; }
    bool IsEnabled { get; set; }
    bool IsPaused { get; set; }
    bool IsCaptureMode { get; set; }

    bool Start();
    void Stop();
    void UpdateBindings(IReadOnlyList<ShortcutBinding> bindings);
}
