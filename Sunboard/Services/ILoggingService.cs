namespace Sunboard.Services;

/// <summary>
/// Local diagnostic logging service with bounded rolling file output.
/// </summary>
public interface ILoggingService : IDisposable
{
    string LogDirectoryPath { get; }
    string LogFilePath { get; }

    void Info(string message);
    void Warning(string message);
    void Error(string message, Exception? exception = null);
}
