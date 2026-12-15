namespace Sunboard.Services;

public sealed record StartupOperationResult(bool Succeeded, string? ErrorMessage);

/// <summary>
/// Transparent, per-user Windows Startup folder integration (no administrator privileges or hidden tasks).
/// </summary>
public interface IStartupService
{
    string StartupShortcutPath { get; }

    bool IsStartupEnabled();
    StartupOperationResult SetStartupEnabled(bool enabled, bool startMinimized = false);
}
