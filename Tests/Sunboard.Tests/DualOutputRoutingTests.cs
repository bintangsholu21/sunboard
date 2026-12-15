using System.IO;
using NAudio.Wave;
using Sunboard.Models;
using Sunboard.Services;
using Xunit;

namespace Sunboard.Tests;

public sealed class DualOutputRoutingTests : IDisposable
{
    private readonly string _tempDir;
    private readonly LoggingService _logging;

    public DualOutputRoutingTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "SunboardDualOutputTests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDir);
        _logging = new LoggingService(Path.Combine(_tempDir, "logs", "test.log"));
    }

    [Fact]
    public async Task MainOnly_StartsOnlyPrimaryBackend()
    {
        string wav = CreateTestWav("main.wav", 1.0);
        var primary = new FakeAudioOutputBackend();
        var secondary = new FakeAudioOutputBackend();
        using var audio = new AudioService(_logging, primary, secondaryBackend: secondary);

        audio.ConfigureOutputRouting(OutputRoutingMode.MainOnly, null, "sec-1");
        PlaybackResult res = await audio.PlayAsync(new SoundItem { Id = "s1", Name = "S1", FilePath = wav });

        Assert.True(res.Succeeded);
        Assert.Equal(1, primary.StartCount);
        Assert.Equal(0, secondary.StartCount);
        Assert.Equal(1, audio.ActivePlaybackCount);
    }

    [Fact]
    public async Task SecondaryOnly_RequiresDeviceAndStartsOnlySecondary()
    {
        string wav = CreateTestWav("sec.wav", 1.0);
        var primary = new FakeAudioOutputBackend();
        var secondary = new FakeAudioOutputBackend();
        using var audio = new AudioService(_logging, primary, secondaryBackend: secondary);

        // Missing secondary device returns failure cleanly
        audio.ConfigureOutputRouting(OutputRoutingMode.SecondaryOnly, null, null);
        PlaybackResult missingRes = await audio.PlayAsync(new SoundItem { Id = "s1", Name = "S1", FilePath = wav });
        Assert.False(missingRes.Succeeded);
        Assert.False(audio.OutputStatus.IsSecondaryHealthy);

        // Valid secondary device starts only secondary
        audio.ConfigureOutputRouting(OutputRoutingMode.SecondaryOnly, null, "vb-cable-id");
        PlaybackResult okRes = await audio.PlayAsync(new SoundItem { Id = "s1", Name = "S1", FilePath = wav });
        Assert.True(okRes.Succeeded);
        Assert.Equal(0, primary.StartCount);
        Assert.Equal(1, secondary.StartCount);
        Assert.Equal("vb-cable-id", secondary.DeviceId);
        Assert.True(audio.OutputStatus.IsSecondaryHealthy);
    }

    [Fact]
    public async Task BothMode_StartsBothBackendsAndCountsAsOneLogicalVoice()
    {
        string wav = CreateTestWav("both.wav", 1.0);
        var primary = new FakeAudioOutputBackend();
        var secondary = new FakeAudioOutputBackend();
        using var audio = new AudioService(_logging, primary, secondaryBackend: secondary);

        audio.ConfigureOutputRouting(OutputRoutingMode.Both, "spk-1", "vb-cable-1");
        PlaybackResult res = await audio.PlayAsync(new SoundItem { Id = "s1", Name = "S1", FilePath = wav });

        Assert.True(res.Succeeded);
        Assert.Equal(1, primary.StartCount);
        Assert.Equal(1, secondary.StartCount);
        Assert.Equal(1, audio.ActivePlaybackCount);
        Assert.True(audio.IsPlaying("s1"));
        Assert.False(audio.OutputStatus.HasWarning);

        audio.StopAll();
        Assert.Equal(0, audio.ActivePlaybackCount);
    }

    [Fact]
    public async Task BothMode_WhenSecondaryFailsToStart_FallsBackToPrimaryWithoutCrashing()
    {
        string wav = CreateTestWav("fallback1.wav", 1.0);
        var primary = new FakeAudioOutputBackend();
        var secondary = new FakeAudioOutputBackend { ThrowOnStart = new InvalidOperationException("Secondary unplugged") };
        using var audio = new AudioService(_logging, primary, secondaryBackend: secondary);

        audio.ConfigureOutputRouting(OutputRoutingMode.Both, "spk-1", "missing-cable");
        PlaybackResult res = await audio.PlayAsync(new SoundItem { Id = "s1", Name = "S1", FilePath = wav });

        Assert.True(res.Succeeded);
        Assert.Equal(1, audio.ActivePlaybackCount);
        Assert.True(audio.OutputStatus.IsPrimaryHealthy);
        Assert.False(audio.OutputStatus.IsSecondaryHealthy);
        Assert.NotNull(audio.OutputStatus.SecondaryWarning);
    }

    [Fact]
    public async Task BothMode_WhenPrimaryFailsToStart_FallsBackToSecondaryWithoutCrashing()
    {
        string wav = CreateTestWav("fallback2.wav", 1.0);
        var primary = new FakeAudioOutputBackend { ThrowOnStart = new InvalidOperationException("Primary unplugged") };
        var secondary = new FakeAudioOutputBackend();
        using var audio = new AudioService(_logging, primary, secondaryBackend: secondary);

        audio.ConfigureOutputRouting(OutputRoutingMode.Both, "missing-spk", "vb-cable");
        PlaybackResult res = await audio.PlayAsync(new SoundItem { Id = "s1", Name = "S1", FilePath = wav });

        Assert.True(res.Succeeded);
        Assert.Equal(1, audio.ActivePlaybackCount);
        Assert.False(audio.OutputStatus.IsPrimaryHealthy);
        Assert.True(audio.OutputStatus.IsSecondaryHealthy);
        Assert.NotNull(audio.OutputStatus.PrimaryWarning);
    }

    [Fact]
    public async Task BothMode_WhenSecondaryFailsAtRuntime_PrimaryContinuesPlaying()
    {
        string wav = CreateTestWav("runtime.wav", 1.0);
        var primary = new FakeAudioOutputBackend();
        var secondary = new FakeAudioOutputBackend();
        using var audio = new AudioService(_logging, primary, secondaryBackend: secondary);

        string? errorBanner = null;
        audio.AudioErrorOccurred += (_, msg) => errorBanner = msg;

        audio.ConfigureOutputRouting(OutputRoutingMode.Both, "spk-1", "vb-cable");
        Assert.True((await audio.PlayAsync(new SoundItem { Id = "s1", Name = "S1", FilePath = wav })).Succeeded);

        secondary.SimulateFailure(new InvalidOperationException("USB removed"));

        Assert.Equal(1, audio.ActivePlaybackCount);
        Assert.True(audio.IsPlaying("s1"));
        Assert.True(audio.OutputStatus.IsPrimaryHealthy);
        Assert.False(audio.OutputStatus.IsSecondaryHealthy);
        Assert.NotNull(errorBanner);
    }

    [Fact]
    public async Task BothMode_SamePrimaryAndSecondaryId_AvoidsEchoOnSecondary()
    {
        string wav = CreateTestWav("echo.wav", 1.0);
        var primary = new FakeAudioOutputBackend();
        var secondary = new FakeAudioOutputBackend();
        using var audio = new AudioService(_logging, primary, secondaryBackend: secondary);

        audio.ConfigureOutputRouting(OutputRoutingMode.Both, "same-id", "same-id");
        PlaybackResult res = await audio.PlayAsync(new SoundItem { Id = "s1", Name = "S1", FilePath = wav });

        Assert.True(res.Succeeded);
        Assert.Equal(1, primary.StartCount);
        Assert.Equal(0, secondary.StartCount);
        Assert.False(audio.OutputStatus.IsSecondaryHealthy);
    }

    [Fact]
    public void SettingsService_PersistsOutputRoutingAndDeviceSelection()
    {
        string settingsPath = Path.Combine(_tempDir, "settings.json");
        var settingsService = new SettingsService(_logging, settingsPath);

        var settings = new AppSettings
        {
            OutputRoutingMode = OutputRoutingMode.Both,
            SelectedPrimaryDeviceId = "primary-guid",
            SelectedPrimaryDeviceName = "Speakers (Realtek)",
            SelectedSecondaryDeviceId = "secondary-guid",
            SelectedSecondaryDeviceName = "CABLE Input (VB-Audio Virtual Cable)"
        };

        settingsService.Save(settings);
        SettingsLoadResult loaded = settingsService.Load();

        Assert.Equal(OutputRoutingMode.Both, loaded.Settings.OutputRoutingMode);
        Assert.Equal("primary-guid", loaded.Settings.SelectedPrimaryDeviceId);
        Assert.Equal("Speakers (Realtek)", loaded.Settings.SelectedPrimaryDeviceName);
        Assert.Equal("secondary-guid", loaded.Settings.SelectedSecondaryDeviceId);
        Assert.Equal("CABLE Input (VB-Audio Virtual Cable)", loaded.Settings.SelectedSecondaryDeviceName);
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
        public int StartCount { get; private set; }
        public Exception? ThrowOnStart { get; set; }

        public void Initialize(ISampleProvider mixerProvider) { }

        public void SetDevice(string? deviceId)
        {
            DeviceId = deviceId;
            IsStarted = false;
        }

        public void EnsureStarted()
        {
            if (ThrowOnStart is not null)
            {
                throw ThrowOnStart;
            }

            StartCount++;
            IsStarted = true;
        }

        public void StopAndRelease() => IsStarted = false;

        public void SimulateFailure(Exception ex)
        {
            IsStarted = false;
            OutputFailed?.Invoke(this, ex);
        }

        public void Dispose() => StopAndRelease();
    }
}
