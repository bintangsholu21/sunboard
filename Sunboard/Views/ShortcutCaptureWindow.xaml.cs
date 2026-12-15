using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using Sunboard.Models;
using Sunboard.Services;

namespace Sunboard.Views;

/// <summary>
/// Modal dialog for capturing and validating a global keyboard shortcut.
/// </summary>
public partial class ShortcutCaptureWindow : Window
{
    private readonly IShortcutService _shortcutService;
    private readonly IKeyboardHookService _hookService;
    private readonly string? _excludeBindingId;

    public ShortcutCaptureWindow(
        IShortcutService shortcutService,
        IKeyboardHookService hookService,
        string targetTitle,
        string? currentDisplayText,
        string? excludeBindingId,
        bool allowClear)
    {
        _shortcutService = shortcutService ?? throw new ArgumentNullException(nameof(shortcutService));
        _hookService = hookService ?? throw new ArgumentNullException(nameof(hookService));
        _excludeBindingId = excludeBindingId;

        InitializeComponent();

        TargetTitleText.Text = targetTitle;
        CurrentBindingHintText.Text = string.IsNullOrWhiteSpace(currentDisplayText)
            ? "Belum ada shortcut khusus"
            : $"Shortcut saat ini: {currentDisplayText}";

        if (allowClear && !string.IsNullOrWhiteSpace(currentDisplayText))
        {
            ClearButton.Visibility = Visibility.Visible;
        }

        Loaded += OnLoaded;
        Closed += OnClosed;
        PreviewKeyDown += OnPreviewKeyDownFallback;
    }

    private const int DwmwaUseImmersiveDarkMode = 20;

    [DllImport("dwmapi.dll", PreserveSig = true)]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        try
        {
            IntPtr hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd != IntPtr.Zero)
            {
                int enabled = 1;
                DwmSetWindowAttribute(hwnd, DwmwaUseImmersiveDarkMode, ref enabled, sizeof(int));
            }
        }
        catch
        {
            // Safe fallback on older Windows builds that do not support dark title bar attribute.
        }
    }

    public string? CapturedKey { get; private set; }
    public ShortcutModifiers CapturedModifiers { get; private set; }
    public bool WasCleared { get; private set; }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        _hookService.KeyCaptured += OnHookKeyCaptured;
        _hookService.IsCaptureMode = true;
    }

    private void OnClosed(object? sender, EventArgs e)
    {
        _hookService.IsCaptureMode = false;
        _hookService.KeyCaptured -= OnHookKeyCaptured;
    }

    private void OnHookKeyCaptured(object? sender, KeyCapturedEventArgs e)
    {
        Dispatcher.BeginInvoke(() => ProcessCapturedChord(e.Key, e.Modifiers, e.DisplayText));
    }

    private void OnPreviewKeyDownFallback(object sender, KeyEventArgs e)
    {
        if (_hookService.IsHookActive)
        {
            return;
        }

        Key wpfKey = e.Key == Key.System ? e.SystemKey : e.Key;
        int vk = KeyInterop.VirtualKeyFromKey(wpfKey);
        if (KeyNormalization.IsModifierVirtualKey(vk))
        {
            return;
        }

        bool isExtended = IsLikelyExtendedWpfKey(wpfKey);
        string? normalizedKey = KeyNormalization.NormalizeVirtualKey(vk, isExtended);
        if (normalizedKey is null)
        {
            return;
        }

        ShortcutModifiers mods = ShortcutModifiers.None;
        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Control)) mods |= ShortcutModifiers.Ctrl;
        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Alt)) mods |= ShortcutModifiers.Alt;
        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)) mods |= ShortcutModifiers.Shift;
        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Windows)) mods |= ShortcutModifiers.Win;

        e.Handled = true;
        ProcessCapturedChord(normalizedKey, mods, KeyNormalization.FormatDisplayText(normalizedKey, mods));
    }

    private void ProcessCapturedChord(string key, ShortcutModifiers modifiers, string displayText)
    {
        if (key.Equals("Escape", StringComparison.OrdinalIgnoreCase) && modifiers == ShortcutModifiers.None)
        {
            DialogResult = false;
            Close();
            return;
        }

        CapturedKey = key;
        CapturedModifiers = modifiers;
        CapturedShortcutText.Text = displayText;

        ShortcutValidationResult validation = _shortcutService.ValidateShortcut(key, modifiers, _excludeBindingId);
        if (validation.IsValid)
        {
            SaveButton.IsEnabled = true;
            ValidationMessageText.Text = "Shortcut valid dan siap disimpan.";
            ValidationMessageText.Foreground = (Brush)FindResource("PlayingBrush");
            CaptureBox.BorderBrush = (Brush)FindResource("PlayingBrush");
        }
        else
        {
            SaveButton.IsEnabled = false;
            ValidationMessageText.Text = validation.ErrorMessage ?? "Shortcut tidak valid.";
            ValidationMessageText.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#FCA5A5"));
            CaptureBox.BorderBrush = (Brush)FindResource("DangerBrush");
        }
    }

    private void OnSaveClick(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(CapturedKey))
        {
            return;
        }

        WasCleared = false;
        DialogResult = true;
        Close();
    }

    private void OnClearClick(object sender, RoutedEventArgs e)
    {
        WasCleared = true;
        CapturedKey = null;
        CapturedModifiers = ShortcutModifiers.None;
        DialogResult = true;
        Close();
    }

    private void OnCancelClick(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }

    private static bool IsLikelyExtendedWpfKey(Key key) => key is
        Key.Insert or Key.Delete or Key.Home or Key.End or Key.PageUp or Key.PageDown or
        Key.Up or Key.Down or Key.Left or Key.Right;
}
