using System.Windows;
using Sunboard.Views;

namespace Sunboard.Services;

/// <summary>
/// WPF modal implementation of <see cref="IShortcutCaptureDialogService"/>.
/// </summary>
public sealed class ShortcutCaptureDialogService : IShortcutCaptureDialogService
{
    private readonly IShortcutService _shortcutService;
    private readonly IKeyboardHookService _hookService;

    public ShortcutCaptureDialogService(IShortcutService shortcutService, IKeyboardHookService hookService)
    {
        _shortcutService = shortcutService ?? throw new ArgumentNullException(nameof(shortcutService));
        _hookService = hookService ?? throw new ArgumentNullException(nameof(hookService));
    }

    public ShortcutCaptureOutcome ShowCaptureDialog(
        string targetTitle,
        string? currentDisplayText,
        string? excludeBindingId,
        bool allowClear)
    {
        var dialog = new ShortcutCaptureWindow(
            _shortcutService,
            _hookService,
            targetTitle,
            currentDisplayText,
            excludeBindingId,
            allowClear)
        {
            Owner = Application.Current?.MainWindow
        };

        bool? result = dialog.ShowDialog();
        if (result != true)
        {
            return new ShortcutCaptureOutcome(false, false, null, Models.ShortcutModifiers.None);
        }

        return new ShortcutCaptureOutcome(
            Confirmed: true,
            Cleared: dialog.WasCleared,
            Key: dialog.CapturedKey,
            Modifiers: dialog.CapturedModifiers);
    }
}
