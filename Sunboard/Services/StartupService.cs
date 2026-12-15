using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace Sunboard.Services;

/// <summary>
/// Manages a transparent per-user shortcut in the Windows Startup folder using Shell COM (<c>IShellLinkW</c>).
/// </summary>
public sealed class StartupService : IStartupService
{
    private readonly ILoggingService _logging;
    private readonly string _executablePath;

    public StartupService(
        ILoggingService logging,
        string? startupFolderPath = null,
        string? executablePath = null)
    {
        _logging = logging ?? throw new ArgumentNullException(nameof(logging));

        string folder = string.IsNullOrWhiteSpace(startupFolderPath)
            ? Environment.GetFolderPath(Environment.SpecialFolder.Startup)
            : Path.GetFullPath(startupFolderPath);

        StartupShortcutPath = Path.Combine(folder, "Sunboard.lnk");
        _executablePath = !string.IsNullOrWhiteSpace(executablePath)
            ? executablePath
            : Environment.ProcessPath ?? string.Empty;
    }

    public string StartupShortcutPath { get; }

    public bool IsStartupEnabled()
    {
        try
        {
            return File.Exists(StartupShortcutPath);
        }
        catch
        {
            return false;
        }
    }

    public StartupOperationResult SetStartupEnabled(bool enabled, bool startMinimized = false)
    {
        try
        {
            if (!enabled)
            {
                if (File.Exists(StartupShortcutPath))
                {
                    File.Delete(StartupShortcutPath);
                    _logging.Info($"Removed startup shortcut '{StartupShortcutPath}'.");
                }

                return new StartupOperationResult(true, null);
            }

            if (string.IsNullOrWhiteSpace(_executablePath) || !File.Exists(_executablePath))
            {
                return new StartupOperationResult(false, "Lokasi executable Sunboard tidak ditemukan.");
            }

            string? dir = Path.GetDirectoryName(StartupShortcutPath);
            if (!string.IsNullOrWhiteSpace(dir))
            {
                Directory.CreateDirectory(dir);
            }

            string? workingDir = Path.GetDirectoryName(_executablePath);
            string arguments = startMinimized ? "--minimized" : string.Empty;

            CreateShellShortcut(
                StartupShortcutPath,
                _executablePath,
                workingDir ?? string.Empty,
                arguments,
                "Sunboard Desktop Soundboard");

            _logging.Info($"Created startup shortcut '{StartupShortcutPath}' -> '{_executablePath}' (minimized={startMinimized}).");
            return new StartupOperationResult(true, null);
        }
        catch (Exception ex)
        {
            _logging.Error("Failed to update Windows startup registration.", ex);
            return new StartupOperationResult(false, $"Gagal memperbarui startup Windows: {ex.Message}");
        }
    }

    private static void CreateShellShortcut(
        string shortcutPath,
        string targetPath,
        string workingDirectory,
        string arguments,
        string description)
    {
        var link = (IShellLinkW)new ShellLink();
        try
        {
            Marshal.ThrowExceptionForHR(link.SetPath(targetPath));
            Marshal.ThrowExceptionForHR(link.SetWorkingDirectory(workingDirectory));
            Marshal.ThrowExceptionForHR(link.SetArguments(arguments));
            Marshal.ThrowExceptionForHR(link.SetDescription(description));
            Marshal.ThrowExceptionForHR(link.SetIconLocation(targetPath, 0));

            var persist = (IPersistFile)link;
            Marshal.ThrowExceptionForHR(persist.Save(shortcutPath, true));
        }
        finally
        {
            if (Marshal.IsComObject(link))
            {
                Marshal.FinalReleaseComObject(link);
            }
        }
    }

    [ComImport]
    [Guid("00021401-0000-0000-C000-000000000046")]
    private class ShellLink
    {
    }

    [ComImport]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    [Guid("000214F9-0000-0000-C000-000000000046")]
    private interface IShellLinkW
    {
        int GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszFile, int cchMaxPath, IntPtr pfd, int fFlags);
        int GetIDList(out IntPtr ppidl);
        int SetIDList(IntPtr pidl);
        int GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszName, int cchMaxName);
        int SetDescription([MarshalAs(UnmanagedType.LPWStr)] string pszName);
        int GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszDir, int cchMaxPath);
        int SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string pszDir);
        int GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszArgs, int cchMaxPath);
        int SetArguments([MarshalAs(UnmanagedType.LPWStr)] string pszArgs);
        int GetHotkey(out short pwHotkey);
        int SetHotkey(short wHotkey);
        int GetShowCmd(out int piShowCmd);
        int SetShowCmd(int iShowCmd);
        int GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszIconPath, int cchIconPath, out int piIcon);
        int SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string pszIconPath, int iIcon);
        int SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string pszPathRel, int dwReserved);
        int Resolve(IntPtr hwnd, int fFlags);
        int SetPath([MarshalAs(UnmanagedType.LPWStr)] string pszFile);
    }

    [ComImport]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    [Guid("0000010B-0000-0000-C000-000000000046")]
    private interface IPersistFile
    {
        int GetClassID(out Guid pClassID);
        int IsDirty();
        int Load([MarshalAs(UnmanagedType.LPWStr)] string pszFileName, uint dwMode);
        int Save([MarshalAs(UnmanagedType.LPWStr)] string pszFileName, [MarshalAs(UnmanagedType.Bool)] bool fRemember);
        int SaveCompleted([MarshalAs(UnmanagedType.LPWStr)] string pszFileName);
        int GetCurFile([MarshalAs(UnmanagedType.LPWStr)] out string ppszFileName);
    }
}
