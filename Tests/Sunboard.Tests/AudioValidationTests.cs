using System.IO;
using NAudio.Wave;
using Sunboard.Services;
using Xunit;

namespace Sunboard.Tests;

public sealed class AudioValidationTests : IDisposable
{
    private readonly string _tempDir;
    private readonly LoggingService _logging;
    private readonly AudioService _audioService;

    public AudioValidationTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "SunboardAudioTests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDir);
        _logging = new LoggingService(Path.Combine(_tempDir, "logs", "test.log"));
        _audioService = new AudioService(_logging);
    }

    [Fact]
    public void ValidateAudioFile_WithValidPcmWav_SucceedsAndReportsDuration()
    {
        string wavPath = Path.Combine(_tempDir, "tone.wav");
        var format = new WaveFormat(44100, 16, 1);
        using (var writer = new WaveFileWriter(wavPath, format))
        {
            byte[] silentHalfSecond = new byte[44100]; // 0.5 sec at 16-bit mono 44.1kHz (88200 bytes/sec)
            writer.Write(silentHalfSecond, 0, silentHalfSecond.Length);
        }

        AudioValidationResult result = _audioService.ValidateAudioFile(wavPath);

        Assert.True(result.IsValid);
        Assert.Null(result.ErrorMessage);
        Assert.NotNull(result.Duration);
        Assert.True(result.Duration!.Value > TimeSpan.Zero);
    }

    [Fact]
    public void ValidateAudioFile_WithCorruptWav_ReturnsFailureWithoutThrowing()
    {
        string corruptPath = Path.Combine(_tempDir, "corrupt.wav");
        File.WriteAllBytes(corruptPath, [0x01, 0x02, 0x03, 0x04, 0x05]);

        AudioValidationResult result = _audioService.ValidateAudioFile(corruptPath);

        Assert.False(result.IsValid);
        Assert.False(string.IsNullOrWhiteSpace(result.ErrorMessage));
    }

    [Fact]
    public void ValidateAudioFile_WithUnsupportedExtension_ReturnsFailure()
    {
        string txtPath = Path.Combine(_tempDir, "notes.txt");
        File.WriteAllText(txtPath, "hello");

        AudioValidationResult result = _audioService.ValidateAudioFile(txtPath);

        Assert.False(result.IsValid);
        Assert.Contains(".txt", result.ErrorMessage, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ValidateAudioFile_WithMissingFile_ReturnsFailure()
    {
        string missingPath = Path.Combine(_tempDir, "does_not_exist.mp3");

        AudioValidationResult result = _audioService.ValidateAudioFile(missingPath);

        Assert.False(result.IsValid);
        Assert.False(string.IsNullOrWhiteSpace(result.ErrorMessage));
    }

    public void Dispose()
    {
        _audioService.Dispose();
        _logging.Dispose();
        if (Directory.Exists(_tempDir))
        {
            Directory.Delete(_tempDir, recursive: true);
        }
    }
}
