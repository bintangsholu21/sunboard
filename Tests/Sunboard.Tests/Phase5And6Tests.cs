using System.IO;
using Sunboard.Models;
using Sunboard.Services;
using Xunit;

namespace Sunboard.Tests;

public sealed class Phase5And6Tests : IDisposable
{
    private readonly string _tempDir;
    private readonly LoggingService _logging;
    private readonly SettingsService _settingsService;

    public Phase5And6Tests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "SunboardPhase56Tests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDir);
        _logging = new LoggingService(Path.Combine(_tempDir, "logs", "test.log"));
        _settingsService = new SettingsService(_logging, Path.Combine(_tempDir, "settings.json"));
    }

    [Fact]
    public void StartupService_CreatesAndDeletesPerUserShortcut()
    {
        string fakeStartupFolder = Path.Combine(_tempDir, "Startup");
        string fakeExe = Path.Combine(_tempDir, "Sunboard.exe");
        File.WriteAllText(fakeExe, "stub");

        var startup = new StartupService(_logging, fakeStartupFolder, fakeExe);
        Assert.False(startup.IsStartupEnabled());

        StartupOperationResult enableRes = startup.SetStartupEnabled(true, startMinimized: true);
        Assert.True(enableRes.Succeeded);
        Assert.True(startup.IsStartupEnabled());
        Assert.True(File.Exists(startup.StartupShortcutPath));

        StartupOperationResult disableRes = startup.SetStartupEnabled(false);
        Assert.True(disableRes.Succeeded);
        Assert.False(startup.IsStartupEnabled());
        Assert.False(File.Exists(startup.StartupShortcutPath));
    }

    [Fact]
    public async Task Categories_AddAssignAndRemoveWithoutDeletingSounds()
    {
        string audioFile = Path.Combine(_tempDir, "ding.wav");
        File.WriteAllText(audioFile, "wav");

        var validator = new StubAudioValidator();
        var service = new SoundLibraryService(_settingsService, validator, _logging, Path.Combine(_tempDir, "Lib"));
        SoundItem sound = Assert.Single((await service.ImportFilesAsync([audioFile])).AddedSounds);

        SoundCategory? created = service.AddCategory("Stream FX");
        Assert.NotNull(created);
        Assert.Null(service.AddCategory("stream fx")); // Duplicate rejected case-insensitively

        Assert.True(service.UpdateSoundCategory(sound.Id, created!.Id));

        var reloaded = new SoundLibraryService(_settingsService, validator, _logging, Path.Combine(_tempDir, "Lib"));
        Assert.Contains(reloaded.Categories, c => c.Id == created.Id && c.Name == "Stream FX");
        Assert.Equal(created.Id, Assert.Single(reloaded.Sounds).CategoryId);

        Assert.True(reloaded.RemoveCategory(created.Id));
        SoundItem afterRemove = Assert.Single(reloaded.Sounds);
        Assert.Null(afterRemove.CategoryId);
    }

    [Fact]
    public async Task CopyToLibrary_CopiesFilesSafelyAndHandlesNameCollisions()
    {
        string srcDir1 = Path.Combine(_tempDir, "src1");
        string srcDir2 = Path.Combine(_tempDir, "src2");
        string libDir = Path.Combine(_tempDir, "SunboardLibrary");
        Directory.CreateDirectory(srcDir1);
        Directory.CreateDirectory(srcDir2);

        string source1 = Path.Combine(srcDir1, "boom.wav");
        string source2 = Path.Combine(srcDir2, "boom.wav");
        File.WriteAllText(source1, "audio-one");
        File.WriteAllText(source2, "audio-two");

        var validator = new StubAudioValidator();
        var service = new SoundLibraryService(_settingsService, validator, _logging, libDir);
        service.UpdateLibraryCopySettings(copyOnImport: true);

        SoundImportResult importResult = await service.ImportFilesAsync([source1, source2]);
        Assert.Equal(2, importResult.AddedSounds.Count);

        string copied1 = importResult.AddedSounds[0].FilePath;
        string copied2 = importResult.AddedSounds[1].FilePath;

        Assert.StartsWith(Path.GetFullPath(libDir), copied1, StringComparison.OrdinalIgnoreCase);
        Assert.StartsWith(Path.GetFullPath(libDir), copied2, StringComparison.OrdinalIgnoreCase);
        Assert.NotEqual(copied1, copied2, StringComparer.OrdinalIgnoreCase);
        Assert.Equal("audio-one", File.ReadAllText(copied1));
        Assert.Equal("audio-two", File.ReadAllText(copied2));
        Assert.True(File.Exists(source1));
        Assert.True(File.Exists(source2));

        // Also test CopySoundToLibrary on a referenced sound imported while copyOnImport=false
        service.UpdateLibraryCopySettings(copyOnImport: false);
        string refSource = Path.Combine(srcDir1, "bell.wav");
        File.WriteAllText(refSource, "bell-bytes");
        SoundItem refItem = Assert.Single((await service.ImportFilesAsync([refSource])).AddedSounds);
        Assert.Equal(Path.GetFullPath(refSource), refItem.FilePath);

        SoundUpdateResult copyRes = service.CopySoundToLibrary(refItem.Id);
        Assert.True(copyRes.Succeeded);
        Assert.StartsWith(Path.GetFullPath(libDir), copyRes.UpdatedSound!.FilePath, StringComparison.OrdinalIgnoreCase);
        Assert.True(File.Exists(refSource));
    }

    [Fact]
    public void SettingsService_PersistsTrayStartupAndLibraryFlags()
    {
        var input = new AppSettings
        {
            MinimizeToTray = true,
            CloseToTray = true,
            StartMinimizedToTray = true,
            StartWithWindows = true,
            CopyImportedSoundsToLibrary = true,
            LibraryDirectory = @"C:\CustomSounds",
            Categories = [new SoundCategory { Id = "c1", Name = "Custom", Color = "#10B981" }]
        };

        _settingsService.Save(input);
        SettingsLoadResult loaded = _settingsService.Load();

        Assert.True(loaded.Settings.MinimizeToTray);
        Assert.True(loaded.Settings.CloseToTray);
        Assert.True(loaded.Settings.StartMinimizedToTray);
        Assert.True(loaded.Settings.StartWithWindows);
        Assert.True(loaded.Settings.CopyImportedSoundsToLibrary);
        Assert.Equal(@"C:\CustomSounds", loaded.Settings.LibraryDirectory);
        SoundCategory cat = Assert.Single(loaded.Settings.Categories);
        Assert.Equal("Custom", cat.Name);
    }

    public void Dispose()
    {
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
}
