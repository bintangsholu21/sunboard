using System.IO;
using Sunboard.Models;
using Sunboard.Services;
using Xunit;

namespace Sunboard.Tests;

public sealed class ShortcutValidationTests : IDisposable
{
    private readonly string _tempDir;
    private readonly LoggingService _logging;
    private readonly SettingsService _settingsService;
    private readonly StubAudioValidator _validator;
    private readonly FakeKeyboardHookService _hookService;

    public ShortcutValidationTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "SunboardShortcutTests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDir);
        _logging = new LoggingService(Path.Combine(_tempDir, "logs", "test.log"));
        _settingsService = new SettingsService(_logging, Path.Combine(_tempDir, "settings.json"));
        _validator = new StubAudioValidator();
        _hookService = new FakeKeyboardHookService();
    }

    [Fact]
    public void KeyNormalization_DistinguishesNumberRowFromNumpad()
    {
        Assert.Equal("D7", KeyNormalization.NormalizeVirtualKey(0x37, isExtended: false));
        Assert.Equal("NumPad7", KeyNormalization.NormalizeVirtualKey(KeyNormalization.VkNumPad0 + 7, isExtended: false));
        Assert.False(KeyNormalization.IsNumpadKey("D7"));
        Assert.True(KeyNormalization.IsNumpadKey("NumPad7"));
    }

    [Fact]
    public void KeyNormalization_MapsNumLockOffNumpadAndDistinguishesExtendedNavigationKeys()
    {
        // NumLock OFF physical numpad keys (non-extended)
        Assert.Equal("NumPad0", KeyNormalization.NormalizeVirtualKey(KeyNormalization.VkInsert, isExtended: false));
        Assert.Equal("NumPad1", KeyNormalization.NormalizeVirtualKey(KeyNormalization.VkEnd, isExtended: false));
        Assert.Equal("NumPad2", KeyNormalization.NormalizeVirtualKey(KeyNormalization.VkDown, isExtended: false));
        Assert.Equal("NumPad3", KeyNormalization.NormalizeVirtualKey(KeyNormalization.VkNext, isExtended: false));
        Assert.Equal("NumPad4", KeyNormalization.NormalizeVirtualKey(KeyNormalization.VkLeft, isExtended: false));
        Assert.Equal("NumPad5", KeyNormalization.NormalizeVirtualKey(KeyNormalization.VkClear, isExtended: false));
        Assert.Equal("NumPad6", KeyNormalization.NormalizeVirtualKey(KeyNormalization.VkRight, isExtended: false));
        Assert.Equal("NumPad7", KeyNormalization.NormalizeVirtualKey(KeyNormalization.VkHome, isExtended: false));
        Assert.Equal("NumPad8", KeyNormalization.NormalizeVirtualKey(KeyNormalization.VkUp, isExtended: false));
        Assert.Equal("NumPad9", KeyNormalization.NormalizeVirtualKey(KeyNormalization.VkPrior, isExtended: false));
        Assert.Equal("Decimal", KeyNormalization.NormalizeVirtualKey(KeyNormalization.VkDelete, isExtended: false));

        // Dedicated navigation cluster keys (extended)
        Assert.Equal("Insert", KeyNormalization.NormalizeVirtualKey(KeyNormalization.VkInsert, isExtended: true));
        Assert.Equal("Home", KeyNormalization.NormalizeVirtualKey(KeyNormalization.VkHome, isExtended: true));
        Assert.Equal("Up", KeyNormalization.NormalizeVirtualKey(KeyNormalization.VkUp, isExtended: true));
        Assert.Equal("Delete", KeyNormalization.NormalizeVirtualKey(KeyNormalization.VkDelete, isExtended: true));

        // Enter vs NumPadEnter
        Assert.Equal("Enter", KeyNormalization.NormalizeVirtualKey(KeyNormalization.VkReturn, isExtended: false));
        Assert.Equal("NumPadEnter", KeyNormalization.NormalizeVirtualKey(KeyNormalization.VkReturn, isExtended: true));
    }

    [Fact]
    public void DefaultBindings_MatchSpecificationAndSyncToHook()
    {
        var library = new SoundLibraryService(_settingsService, _validator, _logging);
        var service = new ShortcutService(library, _hookService, _logging);

        Assert.True(service.GlobalShortcutsEnabled);
        Assert.Equal(14, service.Bindings.Count);

        Assert.Contains(service.Bindings, b => b.Key == "NumPad7" && b.Action == ShortcutAction.PlaySlot && b.SlotIndex == 1 && b.IsEnabled);
        Assert.Contains(service.Bindings, b => b.Key == "NumPad3" && b.Action == ShortcutAction.PlaySlot && b.SlotIndex == 9 && b.IsEnabled);
        Assert.Contains(service.Bindings, b => b.Key == "NumPad0" && b.Action == ShortcutAction.StopAll && b.IsEnabled);
        Assert.Contains(service.Bindings, b => b.Key == "Decimal" && b.Action == ShortcutAction.ToggleMute && b.IsEnabled);
        Assert.Contains(service.Bindings, b => b.Key == "Add" && b.Action == ShortcutAction.VolumeUp && b.IsEnabled);
        Assert.Contains(service.Bindings, b => b.Key == "Subtract" && b.Action == ShortcutAction.VolumeDown && b.IsEnabled);
        Assert.Contains(service.Bindings, b => b.Key == "NumPadEnter" && b.Action == ShortcutAction.RandomSound && !b.IsEnabled);
        Assert.Equal(13, _hookService.LastUpdatedBindings.Count(b => b.IsEnabled));
    }

    [Fact]
    public void ValidateShortcut_RejectsSystemAndTypingConflictsAndAllowsSafeCombos()
    {
        var library = new SoundLibraryService(_settingsService, _validator, _logging);
        var service = new ShortcutService(library, _hookService, _logging);

        // System shortcuts
        Assert.False(service.ValidateShortcut("C", ShortcutModifiers.Ctrl).IsValid);
        Assert.False(service.ValidateShortcut("V", ShortcutModifiers.Ctrl).IsValid);
        Assert.False(service.ValidateShortcut("Tab", ShortcutModifiers.Alt).IsValid);
        Assert.False(service.ValidateShortcut("F4", ShortcutModifiers.Alt).IsValid);
        Assert.False(service.ValidateShortcut("R", ShortcutModifiers.Win).IsValid);

        // Bare typing / number row keys
        Assert.False(service.ValidateShortcut("A", ShortcutModifiers.None).IsValid);
        Assert.False(service.ValidateShortcut("A", ShortcutModifiers.Shift).IsValid);
        Assert.False(service.ValidateShortcut("D7", ShortcutModifiers.None).IsValid);
        Assert.False(service.ValidateShortcut("Space", ShortcutModifiers.None).IsValid);

        // Duplicate against enabled default NumPad7
        Assert.False(service.ValidateShortcut("NumPad7", ShortcutModifiers.None).IsValid);

        // Allowed combos (same key with modifier, or F-keys, or Ctrl+Alt+D7)
        Assert.True(service.ValidateShortcut("F8", ShortcutModifiers.None).IsValid);
        Assert.True(service.ValidateShortcut("D7", ShortcutModifiers.Ctrl | ShortcutModifiers.Alt).IsValid);
        Assert.True(service.ValidateShortcut("NumPad7", ShortcutModifiers.Ctrl).IsValid);

        // Disabled default NumPadEnter can be assigned without duplicate conflict
        Assert.True(service.ValidateShortcut("NumPadEnter", ShortcutModifiers.None).IsValid);
    }

    [Fact]
    public async Task AssignAndClearSoundShortcut_PersistsAndCleansUpOnSoundRemoval()
    {
        string soundFile = Path.Combine(_tempDir, "fx.wav");
        File.WriteAllText(soundFile, "wav");

        var library = new SoundLibraryService(_settingsService, _validator, _logging);
        SoundItem sound = Assert.Single((await library.ImportFilesAsync([soundFile])).AddedSounds);
        var service = new ShortcutService(library, _hookService, _logging);

        // Default slot 1 applies before custom shortcut
        EffectiveShortcutInfo slotInfo = service.GetEffectiveShortcutForSound(sound.Id, 0);
        Assert.Equal("Num 7", slotInfo.DisplayText);
        Assert.False(slotInfo.IsCustom);

        // Assign custom shortcut Ctrl+Alt+D1
        ShortcutOperationResult assignResult = service.AssignSoundShortcut(sound.Id, "D1", ShortcutModifiers.Ctrl | ShortcutModifiers.Alt);
        Assert.True(assignResult.Succeeded);

        EffectiveShortcutInfo customInfo = service.GetEffectiveShortcutForSound(sound.Id, 0);
        Assert.Equal("Ctrl+Alt+1", customInfo.DisplayText);
        Assert.True(customInfo.IsCustom);

        // Reload from disk and verify persistence
        var reloadedLibrary = new SoundLibraryService(_settingsService, _validator, _logging);
        var reloadedShortcutService = new ShortcutService(reloadedLibrary, _hookService, _logging);
        EffectiveShortcutInfo reloadedInfo = reloadedShortcutService.GetEffectiveShortcutForSound(sound.Id, 0);
        Assert.Equal("Ctrl+Alt+1", reloadedInfo.DisplayText);
        Assert.True(reloadedInfo.IsCustom);

        // Clear sound shortcut
        Assert.True(reloadedShortcutService.RemoveBindingsForSound(sound.Id));
        EffectiveShortcutInfo afterClear = reloadedShortcutService.GetEffectiveShortcutForSound(sound.Id, 0);
        Assert.Equal("Num 7", afterClear.DisplayText);
        Assert.False(afterClear.IsCustom);
    }

    [Fact]
    public void ResetToDefaultNumpadMappings_RestoresAllDefaultBindings()
    {
        var library = new SoundLibraryService(_settingsService, _validator, _logging);
        var service = new ShortcutService(library, _hookService, _logging);

        ShortcutBinding stopAllBinding = service.Bindings.First(b => b.Action == ShortcutAction.StopAll);
        ShortcutOperationResult updated = service.UpdateBindingShortcut(stopAllBinding.Id, "F9", ShortcutModifiers.None);
        Assert.True(updated.Succeeded);
        Assert.Equal("F9", service.Bindings.First(b => b.Action == ShortcutAction.StopAll).Key);

        service.ResetToDefaultNumpadMappings();
        Assert.Equal("NumPad0", service.Bindings.First(b => b.Action == ShortcutAction.StopAll).Key);
    }

    public void Dispose()
    {
        _hookService.Dispose();
        _logging.Dispose();
        if (Directory.Exists(_tempDir))
        {
            Directory.Delete(_tempDir, recursive: true);
        }
    }

    private sealed class StubAudioValidator : IAudioFormatValidator
    {
        public IReadOnlyCollection<string> SupportedExtensions => [".wav", ".mp3", ".ogg"];
        public AudioValidationResult ValidateAudioFile(string filePath) =>
            new(true, null, TimeSpan.FromSeconds(1));
    }

    private sealed class FakeKeyboardHookService : IKeyboardHookService
    {
        public event EventHandler<ShortcutTriggeredEventArgs>? ShortcutTriggered
        {
            add { }
            remove { }
        }

        public event EventHandler<KeyCapturedEventArgs>? KeyCaptured
        {
            add { }
            remove { }
        }

        public bool IsHookActive => true;
        public string? LastHookError => null;
        public bool IsEnabled { get; set; } = true;
        public bool IsPaused { get; set; }
        public bool IsCaptureMode { get; set; }
        public IReadOnlyList<ShortcutBinding> LastUpdatedBindings { get; private set; } = [];

        public bool Start() => true;
        public void Stop() { }
        public void UpdateBindings(IReadOnlyList<ShortcutBinding> bindings) => LastUpdatedBindings = bindings.ToList();
        public void Dispose() { }
    }
}
