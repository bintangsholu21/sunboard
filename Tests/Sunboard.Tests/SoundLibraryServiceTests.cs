using System.IO;
using Sunboard.Models;
using Sunboard.Services;
using Xunit;

namespace Sunboard.Tests;

public sealed class SoundLibraryServiceTests : IDisposable
{
    private readonly string _tempDir;
    private readonly LoggingService _logging;
    private readonly SettingsService _settingsService;

    public SoundLibraryServiceTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "SunboardLibTests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDir);
        _logging = new LoggingService(Path.Combine(_tempDir, "logs", "test.log"));
        _settingsService = new SettingsService(_logging, Path.Combine(_tempDir, "settings.json"));
    }

    [Fact]
    public async Task ImportFilesAsync_RejectsDuplicatesAndReportsPartialFailures()
    {
        string valid1 = Path.Combine(_tempDir, "boom.wav");
        string valid2 = Path.Combine(_tempDir, "chime.mp3");
        string invalid = Path.Combine(_tempDir, "broken.ogg");
        File.WriteAllText(valid1, "ok");
        File.WriteAllText(valid2, "ok");
        File.WriteAllText(invalid, "bad");

        var validator = new StubAudioValidator(path =>
            path.EndsWith("broken.ogg", StringComparison.OrdinalIgnoreCase)
                ? new AudioValidationResult(false, "File corrupt", null)
                : new AudioValidationResult(true, null, TimeSpan.FromSeconds(1)));

        var service = new SoundLibraryService(_settingsService, validator, _logging);

        SoundImportResult firstImport = await service.ImportFilesAsync([valid1, valid1.ToUpperInvariant(), valid2, invalid]);

        Assert.Equal(2, firstImport.AddedSounds.Count);
        Assert.Single(firstImport.DuplicatePaths);
        SoundImportFailure failure = Assert.Single(firstImport.FailedFiles);
        Assert.Equal(Path.GetFullPath(invalid), failure.FilePath);
        Assert.Equal("File corrupt", failure.Reason);
        Assert.Equal(2, service.Sounds.Count);

        SoundImportResult secondImport = await service.ImportFilesAsync([valid2]);
        Assert.Empty(secondImport.AddedSounds);
        Assert.Single(secondImport.DuplicatePaths);
    }

    [Fact]
    public async Task RemoveSound_RemovesMetadataWithoutDeletingSourceFile()
    {
        string audioFile = Path.Combine(_tempDir, "keepme.wav");
        File.WriteAllText(audioFile, "data");

        var validator = new StubAudioValidator(_ => new AudioValidationResult(true, null, TimeSpan.FromSeconds(1)));
        var service = new SoundLibraryService(_settingsService, validator, _logging);

        SoundImportResult import = await service.ImportFilesAsync([audioFile]);
        SoundItem item = Assert.Single(import.AddedSounds);

        bool removed = service.RemoveSound(item.Id);

        Assert.True(removed);
        Assert.Empty(service.Sounds);
        Assert.True(File.Exists(audioFile));
    }

    [Fact]
    public async Task UpdateSoundVolume_ClampsAndPersists()
    {
        string audioFile = Path.Combine(_tempDir, "vol.wav");
        File.WriteAllText(audioFile, "data");

        var validator = new StubAudioValidator(_ => new AudioValidationResult(true, null, TimeSpan.FromSeconds(1)));
        var service = new SoundLibraryService(_settingsService, validator, _logging);
        SoundItem item = Assert.Single((await service.ImportFilesAsync([audioFile])).AddedSounds);

        service.UpdateSoundVolume(item.Id, 1.8f, saveImmediately: true);

        var reloaded = new SoundLibraryService(_settingsService, validator, _logging);
        Assert.Equal(1.0f, Assert.Single(reloaded.Sounds).Volume);
    }

    [Fact]
    public async Task RelinkSound_UpdatesFilePathForValidReplacement()
    {
        string originalPath = Path.Combine(_tempDir, "old.wav");
        string replacementPath = Path.Combine(_tempDir, "new.wav");
        File.WriteAllText(originalPath, "a");
        File.WriteAllText(replacementPath, "b");

        var validator = new StubAudioValidator(_ => new AudioValidationResult(true, null, TimeSpan.FromSeconds(1)));
        var service = new SoundLibraryService(_settingsService, validator, _logging);
        SoundItem item = Assert.Single((await service.ImportFilesAsync([originalPath])).AddedSounds);

        SoundUpdateResult relink = service.RelinkSound(item.Id, replacementPath);

        Assert.True(relink.Succeeded);
        Assert.Equal(Path.GetFullPath(replacementPath), Assert.Single(service.Sounds).FilePath);
    }

    [Fact]
    public async Task RenameAndAppearanceUpdates_PersistAcrossRestartsWithDuration()
    {
        string audioFile = Path.Combine(_tempDir, "alarm.wav");
        File.WriteAllText(audioFile, "data");

        var validator = new StubAudioValidator(_ => new AudioValidationResult(true, null, TimeSpan.FromSeconds(4.5)));
        var service = new SoundLibraryService(_settingsService, validator, _logging);
        SoundItem item = Assert.Single((await service.ImportFilesAsync([audioFile])).AddedSounds);

        Assert.Equal(4.5, item.DurationSeconds);
        Assert.True(service.RenameSound(item.Id, "Alert Siren"));
        Assert.True(service.UpdateSoundAppearance(item.Id, "#EF4444", "🚨"));

        var reloaded = new SoundLibraryService(_settingsService, validator, _logging);
        SoundItem persisted = Assert.Single(reloaded.Sounds);
        Assert.Equal("Alert Siren", persisted.Name);
        Assert.Equal("#EF4444", persisted.TileColor);
        Assert.Equal("🚨", persisted.Icon);
        Assert.Equal(4.5, persisted.DurationSeconds);
    }

    public void Dispose()
    {
        _logging.Dispose();
        if (Directory.Exists(_tempDir))
        {
            Directory.Delete(_tempDir, recursive: true);
        }
    }

    private sealed class StubAudioValidator(Func<string, AudioValidationResult> handler) : IAudioFormatValidator
    {
        public IReadOnlyCollection<string> SupportedExtensions => [".wav", ".mp3", ".ogg"];
        public AudioValidationResult ValidateAudioFile(string filePath) => handler(filePath);
    }
}
