using Sunboard.Models;

namespace Sunboard.Services;

/// <summary>
/// Default implementation of <see cref="IShortcutService"/>.
/// </summary>
public sealed class ShortcutService : IShortcutService
{
    private readonly ISoundLibraryService _libraryService;
    private readonly IKeyboardHookService _hookService;
    private readonly ILoggingService _logging;
    private readonly Lock _sync = new();

    public ShortcutService(
        ISoundLibraryService libraryService,
        IKeyboardHookService hookService,
        ILoggingService logging)
    {
        _libraryService = libraryService ?? throw new ArgumentNullException(nameof(libraryService));
        _hookService = hookService ?? throw new ArgumentNullException(nameof(hookService));
        _logging = logging ?? throw new ArgumentNullException(nameof(logging));

        SyncToHook();
    }

    public event EventHandler? BindingsChanged;

    public bool GlobalShortcutsEnabled
    {
        get
        {
            lock (_sync)
            {
                return _libraryService.CurrentSettings.GlobalShortcutsEnabled;
            }
        }
    }

    public IReadOnlyList<ShortcutBinding> Bindings
    {
        get
        {
            lock (_sync)
            {
                return _libraryService.CurrentSettings.Shortcuts.ToList();
            }
        }
    }

    public ShortcutValidationResult ValidateShortcut(string key, ShortcutModifiers modifiers, string? excludeBindingId = null)
    {
        if (string.IsNullOrWhiteSpace(key))
        {
            return new ShortcutValidationResult(false, "Tekan tombol yang valid untuk dijadikan shortcut.");
        }

        string normalizedKey = key.Trim();

        if (modifiers.HasFlag(ShortcutModifiers.Win))
        {
            return new ShortcutValidationResult(false, "Kombinasi dengan tombol Windows tidak diizinkan karena dicadangkan oleh sistem.");
        }

        if (IsReservedSystemShortcut(normalizedKey, modifiers))
        {
            string display = KeyNormalization.FormatDisplayText(normalizedKey, modifiers);
            return new ShortcutValidationResult(false, $"Shortcut '{display}' dicadangkan oleh Windows / aplikasi dan tidak dapat digunakan.");
        }

        bool isBareOrShiftOnly = modifiers is ShortcutModifiers.None or ShortcutModifiers.Shift;
        if (isBareOrShiftOnly && KeyNormalization.IsTypingOrNavigationKey(normalizedKey))
        {
            return new ShortcutValidationResult(
                false,
                "Tombol ketik atau navigasi tanpa Ctrl/Alt akan mengganggu pengetikan normal. Gunakan Numpad, F1–F12, atau tambahkan Ctrl/Alt.");
        }

        if (!KeyNormalization.IsNumpadKey(normalizedKey) &&
            !KeyNormalization.IsFunctionKey(normalizedKey) &&
            !modifiers.HasFlag(ShortcutModifiers.Ctrl) &&
            !modifiers.HasFlag(ShortcutModifiers.Alt))
        {
            return new ShortcutValidationResult(
                false,
                "Gunakan tombol Numpad, F1–F12, atau kombinasi dengan Ctrl/Alt.");
        }

        lock (_sync)
        {
            string candidateChord = KeyNormalization.BuildChordKey(normalizedKey, modifiers);
            ShortcutBinding? duplicate = _libraryService.CurrentSettings.Shortcuts.FirstOrDefault(b =>
                b.IsEnabled &&
                !string.Equals(b.Id, excludeBindingId, StringComparison.Ordinal) &&
                !string.IsNullOrWhiteSpace(b.Key) &&
                string.Equals(KeyNormalization.BuildChordKey(b.Key, b.Modifiers), candidateChord, StringComparison.OrdinalIgnoreCase));

            if (duplicate is not null)
            {
                string display = KeyNormalization.FormatDisplayText(normalizedKey, modifiers);
                string target = GetTargetLabelUnsafe(duplicate);
                return new ShortcutValidationResult(false, $"Shortcut '{display}' sudah digunakan oleh '{target}'.");
            }
        }

        return new ShortcutValidationResult(true, null);
    }

    public void SetGlobalShortcutsEnabled(bool enabled)
    {
        lock (_sync)
        {
            if (_libraryService.CurrentSettings.GlobalShortcutsEnabled == enabled)
            {
                return;
            }

            _libraryService.CurrentSettings.GlobalShortcutsEnabled = enabled;
            _libraryService.SaveNow();
        }

        SyncToHook();
        _logging.Info($"Global shortcuts set to {(enabled ? "Enabled" : "Disabled")}.");
        BindingsChanged?.Invoke(this, EventArgs.Empty);
    }

    public ShortcutOperationResult AssignSoundShortcut(string soundId, string key, ShortcutModifiers modifiers)
    {
        if (string.IsNullOrWhiteSpace(soundId))
        {
            return new ShortcutOperationResult(false, "ID sound tidak valid.");
        }

        ShortcutBinding? existing;
        lock (_sync)
        {
            existing = _libraryService.CurrentSettings.Shortcuts.FirstOrDefault(b =>
                b.Action == ShortcutAction.PlaySound &&
                string.Equals(b.TargetSoundId, soundId, StringComparison.Ordinal));
        }

        ShortcutValidationResult validation = ValidateShortcut(key, modifiers, existing?.Id);
        if (!validation.IsValid)
        {
            return new ShortcutOperationResult(false, validation.ErrorMessage);
        }

        ShortcutBinding savedBinding;
        lock (_sync)
        {
            string normalizedKey = key.Trim();
            string display = KeyNormalization.FormatDisplayText(normalizedKey, modifiers);

            if (existing is not null)
            {
                existing.Key = normalizedKey;
                existing.Modifiers = modifiers;
                existing.IsEnabled = true;
                existing.DisplayText = display;
                savedBinding = existing;
            }
            else
            {
                savedBinding = new ShortcutBinding
                {
                    Id = Guid.NewGuid().ToString("N"),
                    Key = normalizedKey,
                    Modifiers = modifiers,
                    Action = ShortcutAction.PlaySound,
                    TargetSoundId = soundId,
                    IsEnabled = true,
                    DisplayText = display
                };
                _libraryService.CurrentSettings.Shortcuts.Add(savedBinding);
            }

            _libraryService.SaveNow();
        }

        SyncToHook();
        _logging.Info($"Assigned shortcut '{savedBinding.DisplayText}' to sound '{soundId}'.");
        BindingsChanged?.Invoke(this, EventArgs.Empty);
        return new ShortcutOperationResult(true, null, savedBinding);
    }

    public bool ClearSoundShortcut(string soundId)
    {
        if (string.IsNullOrWhiteSpace(soundId))
        {
            return false;
        }

        int removed;
        lock (_sync)
        {
            removed = _libraryService.CurrentSettings.Shortcuts.RemoveAll(b =>
                b.Action == ShortcutAction.PlaySound &&
                string.Equals(b.TargetSoundId, soundId, StringComparison.Ordinal));

            if (removed > 0)
            {
                _libraryService.SaveNow();
            }
        }

        if (removed > 0)
        {
            SyncToHook();
            BindingsChanged?.Invoke(this, EventArgs.Empty);
            return true;
        }

        return false;
    }

    public ShortcutOperationResult UpdateBindingShortcut(string bindingId, string key, ShortcutModifiers modifiers)
    {
        if (string.IsNullOrWhiteSpace(bindingId))
        {
            return new ShortcutOperationResult(false, "ID binding tidak valid.");
        }

        ShortcutValidationResult validation = ValidateShortcut(key, modifiers, bindingId);
        if (!validation.IsValid)
        {
            return new ShortcutOperationResult(false, validation.ErrorMessage);
        }

        ShortcutBinding? updated;
        lock (_sync)
        {
            updated = _libraryService.CurrentSettings.Shortcuts.FirstOrDefault(b => b.Id == bindingId);
            if (updated is null)
            {
                return new ShortcutOperationResult(false, "Binding shortcut tidak ditemukan.");
            }

            updated.Key = key.Trim();
            updated.Modifiers = modifiers;
            updated.IsEnabled = true;
            updated.DisplayText = KeyNormalization.FormatDisplayText(updated.Key, updated.Modifiers);
            _libraryService.SaveNow();
        }

        SyncToHook();
        BindingsChanged?.Invoke(this, EventArgs.Empty);
        return new ShortcutOperationResult(true, null, updated);
    }

    public ShortcutOperationResult SetBindingEnabled(string bindingId, bool isEnabled)
    {
        if (string.IsNullOrWhiteSpace(bindingId))
        {
            return new ShortcutOperationResult(false, "ID binding tidak valid.");
        }

        ShortcutBinding? target;
        lock (_sync)
        {
            target = _libraryService.CurrentSettings.Shortcuts.FirstOrDefault(b => b.Id == bindingId);
            if (target is null)
            {
                return new ShortcutOperationResult(false, "Binding shortcut tidak ditemukan.");
            }
        }

        if (isEnabled)
        {
            ShortcutValidationResult validation = ValidateShortcut(target.Key, target.Modifiers, target.Id);
            if (!validation.IsValid)
            {
                return new ShortcutOperationResult(false, validation.ErrorMessage);
            }
        }

        lock (_sync)
        {
            target.IsEnabled = isEnabled;
            _libraryService.SaveNow();
        }

        SyncToHook();
        BindingsChanged?.Invoke(this, EventArgs.Empty);
        return new ShortcutOperationResult(true, null, target);
    }

    public bool RemoveBindingsForSound(string soundId) => ClearSoundShortcut(soundId);

    public void ResetToDefaultNumpadMappings()
    {
        lock (_sync)
        {
            List<ShortcutBinding> customSoundBindings = _libraryService.CurrentSettings.Shortcuts
                .Where(b => b.Action == ShortcutAction.PlaySound)
                .ToList();

            var customChords = new HashSet<string>(
                customSoundBindings
                    .Where(b => b.IsEnabled && !string.IsNullOrWhiteSpace(b.Key))
                    .Select(b => KeyNormalization.BuildChordKey(b.Key, b.Modifiers)),
                StringComparer.OrdinalIgnoreCase);

            List<ShortcutBinding> defaults = ShortcutDefaults.CreateDefaultBindings();
            foreach (ShortcutBinding def in defaults)
            {
                string chord = KeyNormalization.BuildChordKey(def.Key, def.Modifiers);
                if (customChords.Contains(chord))
                {
                    def.IsEnabled = false;
                }
            }

            _libraryService.CurrentSettings.Shortcuts = [.. defaults, .. customSoundBindings];
            _libraryService.SaveNow();
        }

        SyncToHook();
        _logging.Info("Reset default numpad shortcut mappings.");
        BindingsChanged?.Invoke(this, EventArgs.Empty);
    }

    public EffectiveShortcutInfo GetEffectiveShortcutForSound(string soundId, int zeroBasedIndex)
    {
        lock (_sync)
        {
            ShortcutBinding? custom = _libraryService.CurrentSettings.Shortcuts.FirstOrDefault(b =>
                b.IsEnabled &&
                b.Action == ShortcutAction.PlaySound &&
                string.Equals(b.TargetSoundId, soundId, StringComparison.Ordinal));

            if (custom is not null)
            {
                return new EffectiveShortcutInfo(custom.DisplayText, IsCustom: true);
            }

            int slotNumber = zeroBasedIndex + 1;
            if (slotNumber is >= 1 and <= 9)
            {
                ShortcutBinding? slot = _libraryService.CurrentSettings.Shortcuts.FirstOrDefault(b =>
                    b.IsEnabled &&
                    b.Action == ShortcutAction.PlaySlot &&
                    b.SlotIndex == slotNumber);

                if (slot is not null)
                {
                    return new EffectiveShortcutInfo(slot.DisplayText, IsCustom: false);
                }
            }

            return new EffectiveShortcutInfo(null, IsCustom: false);
        }
    }

    public string GetTargetLabel(ShortcutBinding binding)
    {
        ArgumentNullException.ThrowIfNull(binding);

        lock (_sync)
        {
            return GetTargetLabelUnsafe(binding);
        }
    }

    public void SyncToHook()
    {
        bool enabled;
        List<ShortcutBinding> snapshot;

        lock (_sync)
        {
            enabled = _libraryService.CurrentSettings.GlobalShortcutsEnabled;
            snapshot = _libraryService.CurrentSettings.Shortcuts.ToList();
        }

        _hookService.IsEnabled = enabled;
        _hookService.UpdateBindings(snapshot);
    }

    private string GetTargetLabelUnsafe(ShortcutBinding binding)
    {
        switch (binding.Action)
        {
            case ShortcutAction.PlaySlot:
                int slot = binding.SlotIndex ?? 0;
                SoundItem? slotSound = slot >= 1 && slot <= _libraryService.CurrentSettings.Sounds.Count
                    ? _libraryService.CurrentSettings.Sounds[slot - 1]
                    : null;
                return slotSound is not null
                    ? $"Sound Slot {slot} ({slotSound.Name})"
                    : $"Sound Slot {slot}";

            case ShortcutAction.PlaySound:
                SoundItem? sound = _libraryService.CurrentSettings.Sounds
                    .FirstOrDefault(s => string.Equals(s.Id, binding.TargetSoundId, StringComparison.Ordinal));
                return sound is not null ? sound.Name : "Custom Sound";

            case ShortcutAction.StopAll:
                return "Stop All";

            case ShortcutAction.ToggleMute:
                return "Mute / Unmute";

            case ShortcutAction.VolumeUp:
                return "Master Volume Up";

            case ShortcutAction.VolumeDown:
                return "Master Volume Down";

            case ShortcutAction.RandomSound:
                return "Random Sound";

            default:
                return binding.Action.ToString();
        }
    }

    private static bool IsReservedSystemShortcut(string key, ShortcutModifiers modifiers)
    {
        if (modifiers == ShortcutModifiers.Ctrl)
        {
            return key.Equals("C", StringComparison.OrdinalIgnoreCase) ||
                   key.Equals("V", StringComparison.OrdinalIgnoreCase) ||
                   key.Equals("X", StringComparison.OrdinalIgnoreCase) ||
                   key.Equals("Z", StringComparison.OrdinalIgnoreCase) ||
                   key.Equals("Y", StringComparison.OrdinalIgnoreCase) ||
                   key.Equals("A", StringComparison.OrdinalIgnoreCase) ||
                   key.Equals("S", StringComparison.OrdinalIgnoreCase) ||
                   key.Equals("W", StringComparison.OrdinalIgnoreCase) ||
                   key.Equals("F", StringComparison.OrdinalIgnoreCase) ||
                   key.Equals("P", StringComparison.OrdinalIgnoreCase) ||
                   key.Equals("Tab", StringComparison.OrdinalIgnoreCase) ||
                   key.Equals("Escape", StringComparison.OrdinalIgnoreCase);
        }

        if (modifiers == ShortcutModifiers.Alt)
        {
            return key.Equals("Tab", StringComparison.OrdinalIgnoreCase) ||
                   key.Equals("F4", StringComparison.OrdinalIgnoreCase) ||
                   key.Equals("Escape", StringComparison.OrdinalIgnoreCase) ||
                   key.Equals("Space", StringComparison.OrdinalIgnoreCase);
        }

        if (modifiers == ShortcutModifiers.Shift && key.Equals("Delete", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (modifiers == (ShortcutModifiers.Ctrl | ShortcutModifiers.Shift) &&
            key.Equals("Escape", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (modifiers == (ShortcutModifiers.Ctrl | ShortcutModifiers.Alt) &&
            key.Equals("Delete", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return false;
    }
}
