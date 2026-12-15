using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Sunboard.Models;

namespace Sunboard.Services;

/// <summary>
/// Win32 <c>WH_KEYBOARD_LL</c> global keyboard hook implementation.
/// Hook callback performs only fast in-memory dictionary lookup and queues triggered actions onto the ThreadPool.
/// </summary>
public sealed class KeyboardHookService : IKeyboardHookService
{
    private const int WhKeyboardLl = 13;
    private const int WmKeyDown = 0x0100;
    private const int WmKeyUp = 0x0101;
    private const int WmSysKeyDown = 0x0104;
    private const int WmSysKeyUp = 0x0105;
    private const uint LlkhfExtended = 0x01;

    private delegate IntPtr LowLevelKeyboardProc(int nCode, IntPtr wParam, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential)]
    private struct KbdLlHookStruct
    {
        public uint vkCode;
        public uint scanCode;
        public uint flags;
        public uint time;
        public UIntPtr dwExtraInfo;
    }

    [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
    private static extern IntPtr SetWindowsHookEx(int idHook, LowLevelKeyboardProc lpfn, IntPtr hMod, uint dwThreadId);

    [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnhookWindowsHookEx(IntPtr hhk);

    [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
    private static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);

    [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
    private static extern IntPtr GetModuleHandle(string? lpModuleName);

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int vKey);

    private readonly ILoggingService _logging;
    private readonly LowLevelKeyboardProc _hookProc; // Pinned instance delegate to prevent GC collection
    private readonly HashSet<string> _pressedChords = new(StringComparer.OrdinalIgnoreCase);

    private IntPtr _hookHandle = IntPtr.Zero;
    private volatile Dictionary<string, ShortcutBinding> _activeBindings = new(StringComparer.OrdinalIgnoreCase);
    private volatile bool _isEnabled = true;
    private volatile bool _isPaused;
    private volatile bool _isCaptureMode;
    private bool _disposed;

    public KeyboardHookService(ILoggingService logging)
    {
        _logging = logging ?? throw new ArgumentNullException(nameof(logging));
        _hookProc = HookCallback;
    }

    public event EventHandler<ShortcutTriggeredEventArgs>? ShortcutTriggered;
    public event EventHandler<KeyCapturedEventArgs>? KeyCaptured;

    public bool IsHookActive => _hookHandle != IntPtr.Zero;
    public string? LastHookError { get; private set; }

    public bool IsEnabled
    {
        get => _isEnabled;
        set => _isEnabled = value;
    }

    public bool IsPaused
    {
        get => _isPaused;
        set => _isPaused = value;
    }

    public bool IsCaptureMode
    {
        get => _isCaptureMode;
        set => _isCaptureMode = value;
    }

    public bool Start()
    {
        if (_disposed)
        {
            return false;
        }

        if (_hookHandle != IntPtr.Zero)
        {
            return true;
        }

        try
        {
            using Process currentProcess = Process.GetCurrentProcess();
            using ProcessModule? mainModule = currentProcess.MainModule;
            IntPtr moduleHandle = mainModule is not null
                ? GetModuleHandle(mainModule.ModuleName)
                : IntPtr.Zero;

            if (moduleHandle == IntPtr.Zero)
            {
                moduleHandle = GetModuleHandle(null);
            }

            _hookHandle = SetWindowsHookEx(WhKeyboardLl, _hookProc, moduleHandle, 0);
            if (_hookHandle == IntPtr.Zero)
            {
                int errCode = Marshal.GetLastWin32Error();
                string winMessage = new Win32Exception(errCode).Message;
                LastHookError = $"Gagal memasang global keyboard hook (Win32 error {errCode}: {winMessage}).";
                _logging.Error(LastHookError);
                return false;
            }

            LastHookError = null;
            _logging.Info("Global keyboard hook (WH_KEYBOARD_LL) started.");
            return true;
        }
        catch (Exception ex)
        {
            LastHookError = $"Gagal menginisialisasi global keyboard hook: {ex.Message}";
            _logging.Error(LastHookError, ex);
            return false;
        }
    }

    public void Stop()
    {
        if (_hookHandle == IntPtr.Zero)
        {
            return;
        }

        try
        {
            UnhookWindowsHookEx(_hookHandle);
            _logging.Info("Global keyboard hook (WH_KEYBOARD_LL) stopped.");
        }
        catch (Exception ex)
        {
            _logging.Warning($"Failed to unhook keyboard hook cleanly: {ex.Message}");
        }
        finally
        {
            _hookHandle = IntPtr.Zero;
        }
    }

    public void UpdateBindings(IReadOnlyList<ShortcutBinding> bindings)
    {
        ArgumentNullException.ThrowIfNull(bindings);

        var next = new Dictionary<string, ShortcutBinding>(StringComparer.OrdinalIgnoreCase);
        foreach (ShortcutBinding binding in bindings)
        {
            if (!binding.IsEnabled || string.IsNullOrWhiteSpace(binding.Key))
            {
                continue;
            }

            string chord = KeyNormalization.BuildChordKey(binding.Key, binding.Modifiers);
            next.TryAdd(chord, binding);
        }

        _activeBindings = next;
    }

    private IntPtr HookCallback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode < 0)
        {
            return CallNextHookEx(_hookHandle, nCode, wParam, lParam);
        }

        try
        {
            int msg = wParam.ToInt32();
            bool isKeyDown = msg is WmKeyDown or WmSysKeyDown;
            bool isKeyUp = msg is WmKeyUp or WmSysKeyUp;

            if (!isKeyDown && !isKeyUp)
            {
                return CallNextHookEx(_hookHandle, nCode, wParam, lParam);
            }

            KbdLlHookStruct hookStruct = Marshal.PtrToStructure<KbdLlHookStruct>(lParam);
            int vkCode = (int)hookStruct.vkCode;
            bool isExtended = (hookStruct.flags & LlkhfExtended) != 0;

            string? normalizedKey = KeyNormalization.NormalizeVirtualKey(vkCode, isExtended);
            if (normalizedKey is null)
            {
                return CallNextHookEx(_hookHandle, nCode, wParam, lParam);
            }

            if (isKeyUp)
            {
                // Remove any pressed chord matching this key regardless of modifier release order.
                _pressedChords.RemoveWhere(chord => chord.EndsWith(":" + normalizedKey, StringComparison.OrdinalIgnoreCase));
                return CallNextHookEx(_hookHandle, nCode, wParam, lParam);
            }

            ShortcutModifiers modifiers = ReadCurrentModifiers();

            if (_isCaptureMode)
            {
                string display = KeyNormalization.FormatDisplayText(normalizedKey, modifiers);
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    KeyCaptured?.Invoke(this, new KeyCapturedEventArgs(normalizedKey, modifiers, display));
                });

                return (IntPtr)1;
            }

            if (!_isEnabled || _isPaused)
            {
                return CallNextHookEx(_hookHandle, nCode, wParam, lParam);
            }

            string chordKey = KeyNormalization.BuildChordKey(normalizedKey, modifiers);
            Dictionary<string, ShortcutBinding> bindings = _activeBindings;
            if (!bindings.TryGetValue(chordKey, out ShortcutBinding? binding))
            {
                return CallNextHookEx(_hookHandle, nCode, wParam, lParam);
            }

            bool isRepeat = !_pressedChords.Add(chordKey);
            if (isRepeat && binding.Action is not (ShortcutAction.VolumeUp or ShortcutAction.VolumeDown))
            {
                return (IntPtr)1;
            }

            ThreadPool.QueueUserWorkItem(_ =>
            {
                ShortcutTriggered?.Invoke(this, new ShortcutTriggeredEventArgs(binding));
            });

            return (IntPtr)1;
        }
        catch
        {
            // Never let exceptions escape a Win32 hook callback.
            return CallNextHookEx(_hookHandle, nCode, wParam, lParam);
        }
    }

    private static ShortcutModifiers ReadCurrentModifiers()
    {
        ShortcutModifiers mods = ShortcutModifiers.None;

        if ((GetAsyncKeyState(KeyNormalization.VkControl) & 0x8000) != 0)
        {
            mods |= ShortcutModifiers.Ctrl;
        }

        if ((GetAsyncKeyState(KeyNormalization.VkMenu) & 0x8000) != 0)
        {
            mods |= ShortcutModifiers.Alt;
        }

        if ((GetAsyncKeyState(KeyNormalization.VkShift) & 0x8000) != 0)
        {
            mods |= ShortcutModifiers.Shift;
        }

        if ((GetAsyncKeyState(KeyNormalization.VkLWin) & 0x8000) != 0 ||
            (GetAsyncKeyState(KeyNormalization.VkRWin) & 0x8000) != 0)
        {
            mods |= ShortcutModifiers.Win;
        }

        return mods;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        Stop();
    }
}
