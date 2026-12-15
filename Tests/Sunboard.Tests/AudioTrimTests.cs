using System.IO;
using NAudio.Wave;
using Sunboard.Models;
using Sunboard.Services;
using Xunit;

namespace Sunboard.Tests;

public sealed class AudioTrimTests : IDisposable
{
    private readonly string _tempDir;
    private readonly LoggingService _logging;
    private readonly SettingsService _settingsService;

    public AudioTrimTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "SunboardTrimTests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDir);
        _logging = new LoggingService(Path.Combine(_tempDir, "logs", "test.log"));
        _settingsService = new SettingsService(_logging, Path.Combine(_tempDir, "settings.json"));
    }

    [Fact]
    public void CachedSampleProvider_WithTrimRange_ReadsExactFrameAlignedSlice()
    {
        var format = WaveFormat.CreateIeeeFloatWaveFormat(1000, 2); // 1000 frames/s, 2 channels = 2000 samples/s
        float[] samples = new float[10000]; // 5 seconds
        for (int frame = 0; frame < 5000; frame++)
        {
            float value = frame; // monotonic marker per frame
            samples[frame * 2] = value;
            samples[frame * 2 + 1] = value;
        }

        var buffer = new CachedAudioBuffer(samples, format, DateTime.UtcNow, samples.Length * 4, TimeSpan.FromSeconds(5));
        var trimmed = new CachedSampleProvider(buffer, trimStartSeconds: 1.5, trimEndSeconds: 3.5);

        float[] readBuf = new float[10000];
        int totalRead = 0;
        while (true)
        {
            int n = trimmed.Read(readBuf, totalRead, 512);
            if (n <= 0)
            {
                break;
            }

            totalRead += n;
        }

        // 2.0 seconds at 1000 Hz stereo = 4000 samples; first frame = 1500, last frame = 3499
        Assert.Equal(4000, totalRead);
        Assert.Equal(1500f, readBuf[0]);
        Assert.Equal(3499f, readBuf[totalRead - 1]);
    }

    [Fact]
    public async Task AudioService_PlayAsync_WithTrimRange_ProducesExpectedTrimmedSampleCount()
    {
        string wavPath = CreateToneWav("long_tone.wav", durationSeconds: 4.0);

        // 1. Cached playback trimmed to 1.0s - 2.5s (1.5s clip = 66150 frames * 2 = 132300 stereo mixer samples at 44100 Hz)
        var backendCached = new FakeAudioOutputBackend();
        using (var audioCached = new AudioService(_logging, backendCached))
        {
            var sound = new SoundItem
            {
                Id = "trim-cached",
                Name = "Cached Trim",
                FilePath = wavPath,
                TrimStartSeconds = 1.0,
                TrimEndSeconds = 2.5
            };

            Assert.True((await audioCached.PlayAsync(sound)).Succeeded);

            long nonZeroSamples = DrainMixerWhilePlaying(backendCached.Mixer!, () => audioCached.IsPlaying("trim-cached"));
            Assert.InRange(nonZeroSamples, 128000, 136500);
        }

        // 2. Streaming playback (tiny cache cap forces streaming) trimmed to 0.5s - 1.5s (1.0s clip = ~88200 stereo samples)
        var backendStream = new FakeAudioOutputBackend();
        var tinyCache = new BoundedAudioCache(maxTotalBytes: 4096, maxEntryBytes: 1024);
        using (var audioStream = new AudioService(_logging, backendStream, tinyCache))
        {
            var sound = new SoundItem
            {
                Id = "trim-stream",
                Name = "Stream Trim",
                FilePath = wavPath,
                TrimStartSeconds = 0.5,
                TrimEndSeconds = 1.5
            };

            Assert.True((await audioStream.PlayAsync(sound)).Succeeded);
            Assert.Equal(0, audioStream.GetCacheStats().CachedSoundCount);

            long nonZeroSamples = DrainMixerWhilePlaying(backendStream.Mixer!, () => audioStream.IsPlaying("trim-stream"));
            Assert.InRange(nonZeroSamples, 84000, 92000);
        }
    }

    [Fact]
    public async Task SoundLibraryService_UpdateSoundTrimRange_PersistsAndResetsOnRelink()
    {
        string wav1 = CreateToneWav("one.wav", durationSeconds: 10.0);
        string wav2 = CreateToneWav("two.wav", durationSeconds: 3.0);

        var validator = new RealTestAudioValidator();
        var service = new SoundLibraryService(_settingsService, validator, _logging, Path.Combine(_tempDir, "Lib"));
        SoundItem sound = Assert.Single((await service.ImportFilesAsync([wav1])).AddedSounds);

        Assert.True(service.UpdateSoundTrimRange(sound.Id, 1.25, 6.25, durationSeconds: 10.0));

        var reloaded = new SoundLibraryService(_settingsService, validator, _logging, Path.Combine(_tempDir, "Lib"));
        SoundItem persisted = Assert.Single(reloaded.Sounds);
        Assert.Equal(1.25, persisted.TrimStartSeconds);
        Assert.Equal(6.25, persisted.TrimEndSeconds);

        // Full range normalizes back to null (unclipped)
        Assert.True(reloaded.UpdateSoundTrimRange(persisted.Id, 0.0, 10.0, durationSeconds: 10.0));
        Assert.Null(persisted.TrimStartSeconds);
        Assert.Null(persisted.TrimEndSeconds);

        // Set trim again, then relink -> trim resets cleanly
        Assert.True(reloaded.UpdateSoundTrimRange(persisted.Id, 2.0, 7.0, durationSeconds: 10.0));
        SoundUpdateResult relink = reloaded.RelinkSound(persisted.Id, wav2);
        Assert.True(relink.Succeeded);
        Assert.Null(relink.UpdatedSound!.TrimStartSeconds);
        Assert.Null(relink.UpdatedSound.TrimEndSeconds);
    }

    [Fact]
    public async Task AudioService_ExtractWaveformAsync_ReturnsNormalizedPeaksAndDuration()
    {
        string wav = CreateToneWav("wave_test.wav", durationSeconds: 2.0);
        var backend = new FakeAudioOutputBackend();
        using var audio = new AudioService(_logging, backend);

        AudioWaveformPreview? preview = await audio.ExtractWaveformAsync(wav, barCount: 48);

        Assert.NotNull(preview);
        Assert.InRange(preview!.Duration.TotalSeconds, 1.9, 2.1);
        Assert.Equal(48, preview.Peaks.Count);
        Assert.All(preview.Peaks, p => Assert.InRange(p, 0.08, 1.0));
    }

    private static long DrainMixerWhilePlaying(ISampleProvider mixer, Func<bool> isPlaying)
    {
        float[] chunk = new float[4410];
        long nonZero = 0;

        for (int iter = 0; iter < 150 && isPlaying(); iter++)
        {
            int read = mixer.Read(chunk, 0, chunk.Length);
            for (int i = 0; i < read; i++)
            {
                if (Math.Abs(chunk[i]) > 0.0001f)
                {
                    nonZero++;
                }
            }
        }

        return nonZero;
    }

    private string CreateToneWav(string fileName, double durationSeconds)
    {
        string path = Path.Combine(_tempDir, fileName);
        var format = new WaveFormat(44100, 16, 1);
        int totalFrames = (int)(44100 * durationSeconds);
        byte[] pcm = new byte[totalFrames * 2];

        for (int i = 0; i < totalFrames; i++)
        {
            short sample = (short)(Math.Sin(2.0 * Math.PI * 440.0 * i / 44100.0) * 16000);
            pcm[i * 2] = (byte)(sample & 0xFF);
            pcm[i * 2 + 1] = (byte)((sample >> 8) & 0xFF);
        }

        using var writer = new WaveFileWriter(path, format);
        writer.Write(pcm, 0, pcm.Length);
        return path;
    }

    public void Dispose()
    {
        _logging.Dispose();
        if (Directory.Exists(_tempDir))
        {
            Directory.Delete(_tempDir, recursive: true);
        }
    }

    private sealed class RealTestAudioValidator : IAudioFormatValidator
    {
        public IReadOnlyCollection<string> SupportedExtensions => [".wav"];

        public AudioValidationResult ValidateAudioFile(string filePath)
        {
            using var reader = new WaveFileReader(filePath);
            return new AudioValidationResult(true, null, reader.TotalTime);
        }
    }

    private sealed class FakeAudioOutputBackend : IAudioOutputBackend
    {
        public event EventHandler<Exception>? OutputFailed
        {
            add { }
            remove { }
        }

        public string? DeviceId { get; private set; }
        public bool IsStarted { get; private set; }
        public ISampleProvider? Mixer { get; private set; }

        public void Initialize(ISampleProvider mixerProvider) => Mixer = mixerProvider;
        public void SetDevice(string? deviceId) => DeviceId = deviceId;
        public void EnsureStarted() => IsStarted = true;
        public void StopAndRelease() => IsStarted = false;
        public void Dispose() => StopAndRelease();
    }
}
