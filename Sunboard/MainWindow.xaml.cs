using System.ComponentModel;
using System.Windows;
using System.Windows.Media;

namespace Sunboard;

/// <summary>
/// Interaction logic for MainWindow.xaml
/// </summary>
public partial class MainWindow : Window
{
    private static readonly Geometry MaximizeGeometry = Geometry.Parse("M1,1 H9 V9 H1 Z");
    private static readonly Geometry RestoreGeometry = Geometry.Parse("M3,1 H9 V7 M1,3 H7 V9 H1 Z");

    private readonly Func<bool> _shouldMinimizeToTray;
    private readonly Func<bool> _shouldCloseToTray;
    private readonly Action _onHiddenToTray;
    private bool _isExplicitExit;

    public MainWindow()
        : this(() => false, () => false, static () => { })
    {
    }

    public MainWindow(
        Func<bool> shouldMinimizeToTray,
        Func<bool> shouldCloseToTray,
        Action onHiddenToTray)
    {
        _shouldMinimizeToTray = shouldMinimizeToTray;
        _shouldCloseToTray = shouldCloseToTray;
        _onHiddenToTray = onHiddenToTray;

        InitializeComponent();

        StateChanged += OnWindowStateChanged;
        Closing += OnWindowClosing;
    }

    public void RestoreFromTray()
    {
        ShowInTaskbar = true;
        if (!IsVisible)
        {
            Show();
        }

        if (WindowState == WindowState.Minimized)
        {
            WindowState = WindowState.Normal;
        }

        Activate();
        Focus();
    }

    public void PrepareExplicitExit()
    {
        _isExplicitExit = true;
    }

    private void OnMinimizeButtonClick(object sender, RoutedEventArgs e)
    {
        WindowState = WindowState.Minimized;
    }

    private void OnMaximizeRestoreButtonClick(object sender, RoutedEventArgs e)
    {
        WindowState = WindowState == WindowState.Maximized
            ? WindowState.Normal
            : WindowState.Maximized;
    }

    private void OnCloseButtonClick(object sender, RoutedEventArgs e)
    {
        Close();
    }

    private void OnWindowStateChanged(object? sender, EventArgs e)
    {
        if (WindowState == WindowState.Maximized)
        {
            WindowRootBorder.Padding = new Thickness(7);
            MaximizeRestoreButton.ToolTip = "Restore";
            MaximizeIconPath.Data = RestoreGeometry;
        }
        else
        {
            WindowRootBorder.Padding = new Thickness(0);
            MaximizeRestoreButton.ToolTip = "Maximize";
            MaximizeIconPath.Data = MaximizeGeometry;
        }

        if (WindowState == WindowState.Minimized && _shouldMinimizeToTray())
        {
            ShowInTaskbar = false;
            Hide();
            _onHiddenToTray();
        }
    }

    private void OnWindowClosing(object? sender, CancelEventArgs e)
    {
        if (_isExplicitExit || !_shouldCloseToTray())
        {
            return;
        }

        e.Cancel = true;
        ShowInTaskbar = false;
        Hide();
        _onHiddenToTray();
    }
}
