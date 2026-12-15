using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Sunboard.Services;
using Sunboard.ViewModels;

namespace Sunboard;

/// <summary>
/// Application composition root and lifecycle manager.
/// </summary>
public partial class App : Application
{
    private LoggingService? _loggingService;
    private AudioDeviceService? _audioDeviceService;
    private AudioService? _audioService;
    private KeyboardHookService? _keyboardHookService;
    private TrayService? _trayService;
    private MainViewModel? _mainViewModel;
    private MainWindow? _mainWindow;
    private bool _unhandledPromptShown;
    private bool _trayHintShown;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        bool useHardwareRender = e.Args.Any(a =>
            string.Equals(a, "--hardware-render", StringComparison.OrdinalIgnoreCase));
        if (!useHardwareRender)
        {
            RenderOptions.ProcessRenderMode = RenderMode.SoftwareOnly;
        }

        DispatcherUnhandledException += OnDispatcherUnhandledException;

        _loggingService = new LoggingService();
        _loggingService.Info("Sunboard starting up (v1.0.0).");

        var settingsService = new SettingsService(_loggingService);
        _audioDeviceService = new AudioDeviceService(_loggingService);
        _audioService = new AudioService(_loggingService);
        var soundLibraryService = new SoundLibraryService(settingsService, _audioService, _loggingService);
        var fileDialogService = new FileDialogService();

        _keyboardHookService = new KeyboardHookService(_loggingService);
        var shortcutService = new ShortcutService(soundLibraryService, _keyboardHookService, _loggingService);
        if (shortcutService.GlobalShortcutsEnabled)
        {
            _keyboardHookService.Start();
        }

        var captureDialogService = new ShortcutCaptureDialogService(shortcutService, _keyboardHookService);
        var trimDialogService = new AudioTrimDialogService(_audioService);
        var startupService = new StartupService(_loggingService);
        _trayService = new TrayService(_loggingService);
        _trayService.Initialize();

        _mainViewModel = new MainViewModel(
            soundLibraryService,
            _audioService,
            _audioDeviceService,
            settingsService,
            fileDialogService,
            shortcutService,
            _keyboardHookService,
            captureDialogService,
            trimDialogService,
            startupService,
            _trayService,
            _loggingService);

        _trayService.OpenRequested += OnTrayOpenRequested;
        _trayService.ExitRequested += OnTrayExitRequested;

        _mainWindow = new MainWindow(
            () => _mainViewModel.MinimizeToTray,
            () => _mainViewModel.CloseToTray,
            NotifyHiddenToTray)
        {
            DataContext = _mainViewModel
        };

        MainWindow = _mainWindow;

        bool startMinimized = e.Args.Any(a =>
            string.Equals(a, "--minimized", StringComparison.OrdinalIgnoreCase));

        if (startMinimized)
        {
            _mainWindow.ShowInTaskbar = false;
            _loggingService.Info("Started minimized to system tray.");
        }
        else
        {
            _mainWindow.Show();
        }
    }

    private void OnTrayOpenRequested(object? sender, EventArgs e)
    {
        Dispatcher.BeginInvoke(() => _mainWindow?.RestoreFromTray());
    }

    private void OnTrayExitRequested(object? sender, EventArgs e)
    {
        Dispatcher.BeginInvoke(() =>
        {
            _mainWindow?.PrepareExplicitExit();
            Shutdown();
        });
    }

    private void NotifyHiddenToTray()
    {
        if (_trayHintShown)
        {
            return;
        }

        _trayHintShown = true;
        _trayService?.ShowBalloonNotification(
            "Sunboard berjalan di System Tray",
            "Shortcut global tetap aktif. Klik ikon Sunboard di tray untuk membuka kembali.");
    }

    protected override void OnExit(ExitEventArgs e)
    {
        DispatcherUnhandledException -= OnDispatcherUnhandledException;

        if (_trayService is not null)
        {
            _trayService.OpenRequested -= OnTrayOpenRequested;
            _trayService.ExitRequested -= OnTrayExitRequested;
            _trayService.Dispose();
        }

        _mainViewModel?.Dispose();
        _keyboardHookService?.Dispose();
        _audioService?.Dispose();
        _audioDeviceService?.Dispose();
        _loggingService?.Info("Sunboard shut down cleanly.");
        _loggingService?.Dispose();

        base.OnExit(e);
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        _loggingService?.Error("Unhandled UI thread exception.", e.Exception);

        if (!_unhandledPromptShown)
        {
            _unhandledPromptShown = true;
            MessageBox.Show(
                $"Terjadi kesalahan tak terduga:\n{e.Exception.Message}\n\nDetail dicatat di folder log Sunboard.",
                "Sunboard Error",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }

        e.Handled = true;
    }
}
