using System.IO;
using NAudio.Wave;
using Sunboard.Models;
using Sunboard.Services;
using Xunit;

namespace Sunboard.Tests;

public sealed class AudioEngineHardeningTests : IDisposable
{
    private readonly string _tempDir;
    private readonly LoggingService _logging;

    public AudioEngineHardeningTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "SunboardHardeningTests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDir);
        _logging = new LoggingService(Path.Combine(_tempDir, "logs", "test.log"));
    }

    [Fact]
    public async Task PlayAsync_MultiSoundOverlap_PlaysConcurrentlyUpToLimit()
    {
        string wav1 = CreateTestWav("a.wav", durationSeconds: 1.0);
        string wav2 = CreateTestWav("b.wav", durationSeconds: 1.0);
        var backend = new FakeAudioOutputBackend();
        using var audio = new AudioService(_logging, backend);
        audio.ConfigurePlaybackLimits(8, VoiceLimitPolicy.StopOldest);

        var soundA = new SoundItem { Id = "a", Name = "A", FilePath = wav1 };
        var soundB = new SoundItem { Id = "b", Name = "B", FilePath = wav2 };

        Assert.True((await audio.PlayAsync(soundA)).Succeeded);
        Assert.True((await audio.PlayAsync(soundA)).Succeeded);
        Assert.True((await audio.PlayAsync(soundB)).Succeeded);

        Assert.Equal(3, audio.ActivePlaybackCount);
        Assert.True(audio.IsPlaying("a"));
        Assert.True(audio.IsPlaying("b"));
        Assert.Equal(2, audio.GetCacheStats().CachedSoundCount);
    }

    [Fact]
    public async Task VoiceLimit_StopOldest_EvictsOldestVoice()
    {
        string wav = CreateTestWav("fx.wav", durationSeconds: 1.0);
        var backend = new FakeAudioOutputBackend();
        using var audio = new AudioService(_logging, backend);
        audio.ConfigurePlaybackLimits(2, VoiceLimitPolicy.StopOldest);

        var s1 = new SoundItem { Id = "s1", Name = "S1", FilePath = wav };
        var s2 = new SoundItem { Id = "s2", Name = "S2", FilePath = wav };
        var s3 = new SoundItem { Id = "s3", Name = "S3", FilePath = wav };

        Assert.True((await audio.PlayAsync(s1)).Succeeded);
        Assert.True((await audio.PlayAsync(s2)).Succeeded);
        Assert.True((await audio.PlayAsync(s3)).Succeeded);

        Assert.Equal(2, audio.ActivePlaybackCount);
        Assert.False(audio.IsPlaying("s1"));
        Assert.True(audio.IsPlaying("s2"));
        Assert.True(audio.IsPlaying("s3"));
    }

    [Fact]
    public async Task StopPreviousOnPlay_WhenEnabled_StopsSound1WhenSound2Plays()
    {
        string wav1 = CreateTestWav("one.wav", durationSeconds: 2.0);
        string wav2 = CreateTestWav("two.wav", durationSeconds: 2.0);
        var backend = new FakeAudioOutputBackend();
        using var audio = new AudioService(_logging, backend);
        audio.SetStopPreviousOnPlay(true);

        List<PlaybackStateChangedEventArgs> events = [];
        audio.PlaybackStateChanged += (_, args) => events.Add(args);

        var s1 = new SoundItem { Id = "s1", Name = "Sound 1", FilePath = wav1 };
        var s2 = new SoundItem { Id = "s2", Name = "Sound 2", FilePath = wav2 };

        Assert.True((await audio.PlayAsync(s1)).Succeeded);
        Assert.True(audio.IsPlaying("s1"));
        Assert.Equal(1, audio.ActivePlaybackCount);

        Assert.True((await audio.PlayAsync(s2)).Succeeded);
        Assert.False(audio.IsPlaying("s1"));
        Assert.True(audio.IsPlaying("s2"));
        Assert.Equal(1, audio.ActivePlaybackCount);
        Assert.Contains(events, e => e.SoundId == "s1" && !e.IsPlaying);
    }

    [Fact]
    public async Task VoiceLimit_RejectNew_RejectsTriggerWhenFull()
    {
        string wav = CreateTestWav("fx.wav", durationSeconds: 1.0);
        var backend = new FakeAudioOutputBackend();
        using var audio = new AudioService(_logging, backend);
        audio.ConfigurePlaybackLimits(2, VoiceLimitPolicy.RejectNew);

        var s1 = new SoundItem { Id = "s1", Name = "S1", FilePath = wav };
        var s2 = new SoundItem { Id = "s2", Name = "S2", FilePath = wav };
        var s3 = new SoundItem { Id = "s3", Name = "S3", FilePath = wav };

        Assert.True((await audio.PlayAsync(s1)).Succeeded);
        Assert.True((await audio.PlayAsync(s2)).Succeeded);

        PlaybackResult third = await audio.PlayAsync(s3);
        Assert.False(third.Succeeded);
        Assert.Equal(2, audio.ActivePlaybackCount);
        Assert.True(audio.IsPlaying("s1"));
        Assert.True(audio.IsPlaying("s2"));
        Assert.False(audio.IsPlaying("s3"));
    }

    [Fact]
    public async Task StopAndStopAll_StopsTargetedOrAllVoicesCleanly()
    {
        string wav = CreateTestWav("fx.wav", durationSeconds: 1.0);
        var backend = new FakeAudioOutputBackend();
        using var audio = new AudioService(_logging, backend);
        audio.ConfigurePlaybackLimits(8, VoiceLimitPolicy.StopOldest);

        var s1 = new SoundItem { Id = "s1", Name = "S1", FilePath = wav };
        var s2 = new SoundItem { Id = "s2", Name = "S2", FilePath = wav };

        await audio.PlayAsync(s1);
        await audio.PlayAsync(s1);
        await audio.PlayAsync(s2);
        Assert.Equal(3, audio.ActivePlaybackCount);

        audio.Stop("s1");
        Assert.False(audio.IsPlaying("s1"));
        Assert.True(audio.IsPlaying("s2"));
        Assert.Equal(1, audio.ActivePlaybackCount);

        audio.StopAll();
        Assert.Equal(0, audio.ActivePlaybackCount);
        Assert.False(audio.IsPlaying("s2"));
    }

    [Fact]
    public async Task RapidRepeatedTriggers_RespectsVoiceLimitAndResetsCleanly()
    {
        string wav = CreateTestWav("rapid.wav", durationSeconds: 1.0);
        var backend = new FakeAudioOutputBackend();
        using var audio = new AudioService(_logging, backend);
        audio.ConfigurePlaybackLimits(6, VoiceLimitPolicy.StopOldest);

        var sound = new SoundItem { Id = "rapid", Name = "Rapid", FilePath = wav };
        Task<PlaybackResult>[] tasks = Enumerable.Range(0, 40)
            .Select(_ => audio.PlayAsync(sound))
            .ToArray();

        PlaybackResult[] results = await Task.WhenAll(tasks);
        Assert.All(results, r => Assert.True(r.Succeeded));
        Assert.InRange(audio.ActivePlaybackCount, 1, 6);

        audio.StopAll();
        Assert.Equal(0, audio.ActivePlaybackCount);
    }

    [Fact]
    public void BoundedAudioCache_EnforcesEntryLimitLruEvictionAndStaleCheck()
    {
        var cache = new BoundedAudioCache(maxEntryBytes: 1024, maxTotalBytes: 2048);
        var fmt = AudioService.MixerFormat;
        var t0 = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);

        // Oversized entry (> 1024 bytes = > 256 floats) is rejected
        var oversized = new CachedAudioBuffer(new float[300], fmt, t0, 100, TimeSpan.FromSeconds(1));
        Assert.False(cache.TryAdd(@"C:\big.wav", oversized));
        Assert.Equal(0, cache.EntryCount);

        var bufA = new CachedAudioBuffer(new float[200], fmt, t0, 100, TimeSpan.FromSeconds(1)); // 800 bytes
        var bufB = new CachedAudioBuffer(new float[200], fmt, t0, 100, TimeSpan.FromSeconds(1)); // 800 bytes
        var bufC = new CachedAudioBuffer(new float[200], fmt, t0, 100, TimeSpan.FromSeconds(1)); // 800 bytes

        Assert.True(cache.TryAdd(@"C:\a.wav", bufA));
        Assert.True(cache.TryAdd(@"C:\b.wav", bufB));
        Assert.Equal(1600, cache.TotalBytes);

        // Touch A so B becomes least recently used
        Assert.True(cache.TryGet(@"C:\a.wav", t0, 100, out _));

        // Adding C evicts B (1600 + 800 > 2048)
        Assert.True(cache.TryAdd(@"C:\c.wav", bufC));
        Assert.False(cache.TryGet(@"C:\b.wav", t0, 100, out _));
        Assert.True(cache.TryGet(@"C:\a.wav", t0, 100, out _));
        Assert.True(cache.TryGet(@"C:\c.wav", t0, 100, out _));

        // Stale metadata invalidates A
        Assert.False(cache.TryGet(@"C:\a.wav", t0.AddSeconds(5), 100, out _));
        Assert.Equal(1, cache.EntryCount);
    }

    [Fact]
    public async Task LargeFile_StreamsInsteadOfEnteringBoundedCache()
    {
        string wav = CreateTestWav("large_relative_to_cache.wav", durationSeconds: 0.5);
        var backend = new FakeAudioOutputBackend();
        var tinyCache = new BoundedAudioCache(maxEntryBytes: 1024, maxTotalBytes: 4096);
        using var audio = new AudioService(_logging, backend, tinyCache);

        var sound = new SoundItem { Id = "big", Name = "Big", FilePath = wav };
        PlaybackResult result = await audio.PlayAsync(sound);

        Assert.True(result.Succeeded);
        Assert.Equal(1, audio.ActivePlaybackCount);
        Assert.Equal(0, audio.GetCacheStats().CachedSoundCount);

        audio.StopAll();
        Assert.Equal(0, audio.ActivePlaybackCount);
    }

    [Fact]
    public async Task OutputFailure_CleansUpVoicesAndRecoversOnNextPlay()
    {
        string wav = CreateTestWav("recover.wav", durationSeconds: 1.0);
        var backend = new FakeAudioOutputBackend();
        using var audio = new AudioService(_logging, backend);

        string? errorMsg = null;
        audio.AudioErrorOccurred += (_, msg) => errorMsg = msg;

        var sound = new SoundItem { Id = "s1", Name = "S1", FilePath = wav };
        Assert.True((await audio.PlayAsync(sound)).Succeeded);
        Assert.Equal(1, audio.ActivePlaybackCount);

        backend.SimulateFailure(new InvalidOperationException("Device unplugged"));

        Assert.Equal(0, audio.ActivePlaybackCount);
        Assert.False(audio.IsPlaying("s1"));
        Assert.NotNull(errorMsg);

        // Next play recovers cleanly
        Assert.True((await audio.PlayAsync(sound)).Succeeded);
        Assert.Equal(1, audio.ActivePlaybackCount);
    }

    private string CreateTestWav(string fileName, double durationSeconds)
    {
        string path = Path.Combine(_tempDir, fileName);
        var format = new WaveFormat(44100, 16, 1);
        int byteCount = (int)(format.AverageBytesPerSecond * durationSeconds);
        if (byteCount % 2 != 0)
        {
            byteCount++;
        }

        using var writer = new WaveFileWriter(path, format);
        byte[] silence = new byte[byteCount];
        writer.Write(silence, 0, silence.Length);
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

    private sealed class FakeAudioOutputBackend : IAudioOutputBackend
    {
        public event EventHandler<Exception>? OutputFailed;

        public string? DeviceId { get; private set; }
        public bool IsStarted { get; private set; }
        public ISampleProvider? Mixer { get; private set; }

        public void Initialize(ISampleProvider mixerProvider) => Mixer = mixerProvider;

        public void SetDevice(string? deviceId) => DeviceId = deviceId;

        public void EnsureStarted() => IsStarted = true;

        public void StopAndRelease() => IsStarted = false;

        public void SimulateFailure(Exception ex)
        {
            IsStarted = false;
            OutputFailed?.Invoke(this, ex);
        }

        public void Dispose() => StopAndRelease();
    }
}
