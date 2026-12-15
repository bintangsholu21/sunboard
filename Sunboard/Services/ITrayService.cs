namespace Sunboard.Services;

/// <summary>
/// System tray icon and quick-action context menu abstraction.
/// </summary>
public interface ITrayService : IDisposable
{
    event EventHandler? OpenRequested;
    event EventHandler? StopAllRequested;
    event EventHandler? ToggleMuteRequested;
    event EventHandler? ToggleShortcutsRequested;
    event EventHandler? ExitRequested;

    void Initialize();
    void UpdateState(bool isMuted, bool globalShortcutsEnabled, bool isShortcutsPaused, int activePlaybackCount);
    void ShowBalloonNotification(string title, string message);
}
