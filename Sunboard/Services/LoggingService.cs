using System.IO;
using System.Text;

namespace Sunboard.Services;

/// <summary>
/// Thread-safe local file logger with bounded size rotation. Never sends data over network or logs audio contents.
/// </summary>
public sealed class LoggingService : ILoggingService
{
    private const long MaxLogBytes = 2 * 1024 * 1024;
    private readonly Lock _sync = new();
    private bool _disposed;

    public LoggingService(string? logFilePath = null)
    {
        if (!string.IsNullOrWhiteSpace(logFilePath))
        {
            LogFilePath = Path.GetFullPath(logFilePath);
            LogDirectoryPath = Path.GetDirectoryName(LogFilePath) ?? Path.GetTempPath();
        }
        else
        {
            string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            LogDirectoryPath = Path.Combine(appData, "Sunboard", "logs");
            LogFilePath = Path.Combine(LogDirectoryPath, "sunboard.log");
        }
    }

    public string LogDirectoryPath { get; }
    public string LogFilePath { get; }

    public void Info(string message) => WriteEntry("INFO", message, null);

    public void Warning(string message) => WriteEntry("WARN", message, null);

    public void Error(string message, Exception? exception = null) => WriteEntry("ERROR", message, exception);

    private void WriteEntry(string level, string message, Exception? exception)
    {
        if (_disposed)
        {
            return;
        }

        try
        {
            lock (_sync)
            {
                if (_disposed)
                {
                    return;
                }

                Directory.CreateDirectory(LogDirectoryPath);
                RotateIfNeeded();

                var sb = new StringBuilder();
                sb.Append('[').Append(DateTimeOffset.UtcNow.ToString("yyyy-MM-dd HH:mm:ss.fff 'UTC'")).Append("] ");
                sb.Append('[').Append(level).Append("] ");
                sb.Append(message);

                if (exception is not null)
                {
                    sb.Append(" | ").Append(exception.GetType().Name).Append(": ").Append(exception.Message);
                    if (!string.IsNullOrWhiteSpace(exception.StackTrace))
                    {
                        sb.AppendLine();
                        sb.Append(exception.StackTrace);
                    }
                }

                sb.AppendLine();
                File.AppendAllText(LogFilePath, sb.ToString(), Encoding.UTF8);
            }
        }
        catch
        {
            // Logging failures must never crash the application.
        }
    }

    private void RotateIfNeeded()
    {
        if (!File.Exists(LogFilePath))
        {
            return;
        }

        var info = new FileInfo(LogFilePath);
        if (info.Length < MaxLogBytes)
        {
            return;
        }

        string archivePath = LogFilePath + ".1";
        File.Move(LogFilePath, archivePath, overwrite: true);
    }

    public void Dispose()
    {
        _disposed = true;
    }
}
