using Sunboard.Models;

namespace Sunboard.Services;

public sealed record ShortcutCaptureOutcome(
    bool Confirmed,
    bool Cleared,
    string? Key,
    ShortcutModifiers Modifiers);

/// <summary>
/// Opens a modal dialog to capture a keyboard shortcut combination.
/// </summary>
public interface IShortcutCaptureDialogService
{
    ShortcutCaptureOutcome ShowCaptureDialog(
        string targetTitle,
        string? currentDisplayText,
        string? excludeBindingId,
        bool allowClear);
}
