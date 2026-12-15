using System.IO;
using System.Windows;
using System.Windows.Resources;
using Drawing = System.Drawing;
using WinForms = System.Windows.Forms;

namespace Sunboard.Services;

/// <summary>
/// Windows Forms <see cref="WinForms.NotifyIcon"/> wrapper with deterministic icon/menu disposal.
/// </summary>
public sealed class TrayService : ITrayService
{
    private readonly ILoggingService _logging;
    private WinForms.NotifyIcon? _notifyIcon;
    private WinForms.ContextMenuStrip? _contextMenu;
    private WinForms.ToolStripMenuItem? _stopAllItem;
    private WinForms.ToolStripMenuItem? _muteItem;
    private WinForms.ToolStripMenuItem? _shortcutsItem;
    private Drawing.Icon? _ownedIcon;
    private bool _disposed;

    public TrayService(ILoggingService logging)
    {
        _logging = logging ?? throw new ArgumentNullException(nameof(logging));
    }

    public event EventHandler? OpenRequested;
    public event EventHandler? StopAllRequested;
    public event EventHandler? ToggleMuteRequested;
    public event EventHandler? ToggleShortcutsRequested;
    public event EventHandler? ExitRequested;

    public void Initialize()
    {
        if (_disposed || _notifyIcon is not null)
        {
            return;
        }

        try
        {
            _ownedIcon = LoadTrayIcon();
            _contextMenu = new WinForms.ContextMenuStrip();

            var openItem = new WinForms.ToolStripMenuItem("Open Sunboard");
            openItem.Font = new Drawing.Font(openItem.Font, Drawing.FontStyle.Bold);
            openItem.Click += (_, _) => OpenRequested?.Invoke(this, EventArgs.Empty);

            _stopAllItem = new WinForms.ToolStripMenuItem("Stop All");
            _stopAllItem.Enabled = false;
            _stopAllItem.Click += (_, _) => StopAllRequested?.Invoke(this, EventArgs.Empty);

            _muteItem = new WinForms.ToolStripMenuItem("Mute Audio");
            _muteItem.Click += (_, _) => ToggleMuteRequested?.Invoke(this, EventArgs.Empty);

            _shortcutsItem = new WinForms.ToolStripMenuItem("Shortcuts Active");
            _shortcutsItem.Click += (_, _) => ToggleShortcutsRequested?.Invoke(this, EventArgs.Empty);

            var exitItem = new WinForms.ToolStripMenuItem("Exit");
            exitItem.Click += (_, _) => ExitRequested?.Invoke(this, EventArgs.Empty);

            _contextMenu.Items.Add(openItem);
            _contextMenu.Items.Add(new WinForms.ToolStripSeparator());
            _contextMenu.Items.Add(_stopAllItem);
            _contextMenu.Items.Add(_muteItem);
            _contextMenu.Items.Add(_shortcutsItem);
            _contextMenu.Items.Add(new WinForms.ToolStripSeparator());
            _contextMenu.Items.Add(exitItem);

            _notifyIcon = new WinForms.NotifyIcon
            {
                Icon = _ownedIcon ?? Drawing.SystemIcons.Application,
                Text = "Sunboard",
                ContextMenuStrip = _contextMenu,
                Visible = true
            };

            _notifyIcon.MouseClick += (_, e) =>
            {
                if (e.Button == WinForms.MouseButtons.Left)
                {
                    OpenRequested?.Invoke(this, EventArgs.Empty);
                }
            };
            _notifyIcon.DoubleClick += (_, _) => OpenRequested?.Invoke(this, EventArgs.Empty);

            _logging.Info("System tray icon initialized.");
        }
        catch (Exception ex)
        {
            _logging.Error("Failed to initialize system tray icon.", ex);
        }
    }

    public void UpdateState(bool isMuted, bool globalShortcutsEnabled, bool isShortcutsPaused, int activePlaybackCount)
    {
        if (_disposed || _notifyIcon is null)
        {
            return;
        }

        if (_stopAllItem is not null)
        {
            _stopAllItem.Enabled = activePlaybackCount > 0;
            _stopAllItem.Text = activePlaybackCount > 0
                ? $"Stop All ({activePlaybackCount} playing)"
                : "Stop All";
        }

        if (_muteItem is not null)
        {
            _muteItem.Checked = isMuted;
            _muteItem.Text = isMuted ? "Unmute Audio" : "Mute Audio";
        }

        if (_shortcutsItem is not null)
        {
            _shortcutsItem.Enabled = globalShortcutsEnabled;
            _shortcutsItem.Checked = globalShortcutsEnabled && !isShortcutsPaused;
            _shortcutsItem.Text = !globalShortcutsEnabled
                ? "Shortcuts Disabled (Settings)"
                : isShortcutsPaused
                    ? "Resume Shortcuts"
                    : "Pause Shortcuts";
        }

        string status = activePlaybackCount > 0 ? $"{activePlaybackCount} playing" : "Idle";
        string shortcutPart = !globalShortcutsEnabled ? "Shortcuts Off" : isShortcutsPaused ? "Paused" : "Shortcuts On";
        string tooltip = $"Sunboard • {status} • {shortcutPart}";
        _notifyIcon.Text = tooltip.Length > 63 ? tooltip[..63] : tooltip;
    }

    public void ShowBalloonNotification(string title, string message)
    {
        if (_disposed || _notifyIcon is null)
        {
            return;
        }

        try
        {
            _notifyIcon.ShowBalloonTip(2200, title, message, WinForms.ToolTipIcon.Info);
        }
        catch
        {
            // Ignore balloon tip errors on restricted desktop sessions.
        }
    }

    private Drawing.Icon? LoadTrayIcon()
    {
        try
        {
            var uri = new Uri("pack://application:,,,/Resources/Icons/sunboard.ico", UriKind.Absolute);
            StreamResourceInfo? resourceInfo = Application.GetResourceStream(uri);
            if (resourceInfo?.Stream is not null)
            {
                using Stream stream = resourceInfo.Stream;
                return new Drawing.Icon(stream);
            }
        }
        catch (Exception ex)
        {
            _logging.Warning($"Could not load embedded sunboard.ico for tray: {ex.Message}");
        }

        return null;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;

        if (_notifyIcon is not null)
        {
            try
            {
                _notifyIcon.Visible = false;
                _notifyIcon.Dispose();
            }
            catch
            {
                // Ignore cleanup errors.
            }

            _notifyIcon = null;
        }

        _contextMenu?.Dispose();
        _contextMenu = null;

        _ownedIcon?.Dispose();
        _ownedIcon = null;
    }
}
