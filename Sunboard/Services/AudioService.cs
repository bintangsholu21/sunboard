using System.IO;
using NAudio.Vorbis;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;
using Sunboard.Models;

namespace Sunboard.Services;

/// <summary>
/// Hardened NAudio playback engine with independent Primary and Secondary mixers for dual output routing,
/// bounded LRU PCM cache, configurable voice limits, and per-endpoint failure isolation.
/// </summary>
public sealed class AudioService : IAudioService
{
    public static readonly WaveFormat MixerFormat = WaveFormat.CreateIeeeFloatWaveFormat(44100, 2);

    private static readonly HashSet<string> SupportedExtensionSet = new(StringComparer.OrdinalIgnoreCase)
    {
        ".wav",
        ".mp3",
        ".ogg"
    };

    private static readonly TimeSpan IdleReleaseDelay = TimeSpan.FromSeconds(3);

    private sealed class ActiveVoiceGroup
    {
        public int AttachState; // 0 = Created, 1 = AttachedToMixer, 2 = EvictedBeforeAttach, 3 = Disposed

        public ActiveVoiceGroup(string soundId, VoiceSampleProvider? primaryLeg, VoiceSampleProvider? secondaryLeg)
        {
            SoundId = soundId;
            PrimaryLeg = primaryLeg;
            SecondaryLeg = secondaryLeg;
        }

        public string SoundId { get; }
        public VoiceSampleProvider? PrimaryLeg { get; set; }
        public VoiceSampleProvider? SecondaryLeg { get; set; }
        public bool HasAnyLeg => PrimaryLeg is not null || SecondaryLeg is not null;

        public void RequestStopAll()
        {
            PrimaryLeg?.RequestStop();
            SecondaryLeg?.RequestStop();
        }

        public void SetVolume(float volume)
        {
            if (PrimaryLeg is not null && !PrimaryLeg.IsStopped)
            {
                PrimaryLeg.Volume = volume;
            }

            if (SecondaryLeg is not null && !SecondaryLeg.IsStopped)
            {
                SecondaryLeg.Volume = volume;
            }
        }

        public void DisposeAll()
        {
            PrimaryLeg?.Dispose();
            SecondaryLeg?.Dispose();
            PrimaryLeg = null;
            SecondaryLeg = null;
        }
    }

    private readonly ILoggingService _logging;
    private readonly IAudioOutputBackend _primaryBackend;
    private readonly IAudioOutputBackend _secondaryBackend;
    private readonly BoundedAudioCache _cache;
    private readonly MixingSampleProvider _primaryMixer;
    private readonly MixingSampleProvider _secondaryMixer;
    private readonly Timer _idleTimer;
    private readonly Lock _sync = new();
    private readonly List<ActiveVoiceGroup> _activeVoices = [];
    private readonly Dictionary<string, float> _soundVolumes = new(StringComparer.Ordinal);

    private float _masterVolume = 0.85f;
    private bool _isMuted;
    private int _maxSimultaneousVoices = 8;
    private VoiceLimitPolicy _voiceLimitPolicy = VoiceLimitPolicy.StopOldest;
    private bool _stopPreviousOnPlay;
    private OutputRoutingMode _routingMode = OutputRoutingMode.MainOnly;
    private string? _primaryDeviceId;
    private string? _secondaryDeviceId;
    private bool _isPrimaryHealthy = true;
    private string? _primaryWarning;
    private bool _isSecondaryHealthy = true;
    private string? _secondaryWarning;
    private bool _disposed;

    public AudioService(
        ILoggingService logging,
        IAudioOutputBackend? primaryBackend = null,
        BoundedAudioCache? cache = null,
        IAudioOutputBackend? secondaryBackend = null)
    {
        _logging = logging ?? throw new ArgumentNullException(nameof(logging));
        _primaryBackend = primaryBackend ?? new WasapiAudioOutputBackend(allowDefaultEndpoint: true);
        _secondaryBackend = secondaryBackend ?? new WasapiAudioOutputBackend(allowDefaultEndpoint: false);
        _cache = cache ?? new BoundedAudioCache();

        _primaryMixer = new MixingSampleProvider(MixerFormat) { ReadFully = true };
        _secondaryMixer = new MixingSampleProvider(MixerFormat) { ReadFully = true };

        _primaryMixer.MixerInputEnded += OnPrimaryMixerInputEnded;
        _secondaryMixer.MixerInputEnded += OnSecondaryMixerInputEnded;
        _primaryBackend.OutputFailed += OnPrimaryOutputFailed;
        _secondaryBackend.OutputFailed += OnSecondaryOutputFailed;

        _primaryBackend.Initialize(_primaryMixer);
        _secondaryBackend.Initialize(_secondaryMixer);

        _idleTimer = new Timer(OnIdleTimerTick, null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
    }

    public event EventHandler<PlaybackStateChangedEventArgs>? PlaybackStateChanged;
    public event EventHandler<string>? AudioErrorOccurred;
    public event EventHandler<AudioOutputStatus>? OutputStatusChanged;

    public IReadOnlyCollection<string> SupportedExtensions => SupportedExtensionSet;

    public int ActivePlaybackCount
    {
        get
        {
            lock (_sync)
            {
                return _activeVoices.Count;
            }
        }
    }

    public int MaxSimultaneousVoices
    {
        get
        {
            lock (_sync)
            {
                return _maxSimultaneousVoices;
            }
        }
    }

    public VoiceLimitPolicy VoiceLimitPolicy
    {
        get
        {
            lock (_sync)
            {
                return _voiceLimitPolicy;
            }
        }
    }

    public bool StopPreviousOnPlay
    {
        get
        {
            lock (_sync)
            {
                return _stopPreviousOnPlay;
            }
        }
    }

    public AudioOutputStatus OutputStatus
    {
        get
        {
            lock (_sync)
            {
                return BuildOutputStatusUnsafe();
            }
        }
    }

    public AudioValidationResult ValidateAudioFile(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath))
        {
            return new AudioValidationResult(false, "Path file audio kosong.", null);
        }

        string fullPath;
        try
        {
            fullPath = Path.GetFullPath(filePath);
        }
        catch (Exception ex)
        {
            return new AudioValidationResult(false, $"Path file tidak valid: {ex.Message}", null);
        }

        if (!File.Exists(fullPath))
        {
            return new AudioValidationResult(false, "File audio tidak ditemukan.", null);
        }

        string ext = Path.GetExtension(fullPath);
        if (!SupportedExtensionSet.Contains(ext))
        {
            return new AudioValidationResult(false, $"Format '{ext}' belum didukung. Gunakan WAV, MP3, atau OGG.", null);
        }

        try
        {
            using WaveStream stream = CreateDecoderStream(fullPath);
            if (stream.WaveFormat.SampleRate <= 0 || stream.WaveFormat.Channels <= 0)
            {
                return new AudioValidationResult(false, "Stream audio tidak memiliki format PCM yang valid.", null);
            }

            return new AudioValidationResult(true, null, stream.TotalTime);
        }
        catch (Exception ex)
        {
            _logging.Warning($"Audio validation failed for '{fullPath}': {ex.Message}");
            return new AudioValidationResult(false, $"File audio rusak atau tidak dapat didekode: {ex.Message}", null);
        }
    }

    public void ConfigureOutputRouting(OutputRoutingMode mode, string? primaryDeviceId, string? secondaryDeviceId)
    {
        string? normPrimary = string.IsNullOrWhiteSpace(primaryDeviceId) ? null : primaryDeviceId.Trim();
        string? normSecondary = string.IsNullOrWhiteSpace(secondaryDeviceId) ? null : secondaryDeviceId.Trim();

        AudioOutputStatus status;
        lock (_sync)
        {
            _routingMode = mode;
            _primaryDeviceId = normPrimary;
            _secondaryDeviceId = normSecondary;

            _isPrimaryHealthy = true;
            _primaryWarning = null;
            _isSecondaryHealthy = true;
            _secondaryWarning = null;

            if (mode == OutputRoutingMode.SecondaryOnly && string.IsNullOrWhiteSpace(normSecondary))
            {
                _isSecondaryHealthy = false;
                _secondaryWarning = "Perangkat Secondary Output belum dipilih.";
            }
            else if (mode == OutputRoutingMode.Both && string.IsNullOrWhiteSpace(normSecondary))
            {
                _isSecondaryHealthy = false;
                _secondaryWarning = "Secondary Output belum dipilih; audio hanya dikirim ke Main Output.";
            }

            status = BuildOutputStatusUnsafe();
        }

        _primaryBackend.SetDevice(normPrimary);
        _secondaryBackend.SetDevice(normSecondary);
        OutputStatusChanged?.Invoke(this, status);
    }

    public async Task<PlaybackResult> PlayAsync(SoundItem sound)
    {
        ArgumentNullException.ThrowIfNull(sound);

        if (_disposed)
        {
            return new PlaybackResult(false, "Audio engine sedang ditutup.");
        }

        if (string.IsNullOrWhiteSpace(sound.FilePath) || !File.Exists(sound.FilePath))
        {
            return new PlaybackResult(false, $"File '{sound.Name}' tidak ditemukan di '{sound.FilePath}'.");
        }

        string fullPath;
        try
        {
            fullPath = Path.GetFullPath(sound.FilePath);
        }
        catch (Exception ex)
        {
            return new PlaybackResult(false, $"Path '{sound.Name}' tidak valid: {ex.Message}");
        }

        string ext = Path.GetExtension(fullPath);
        if (!SupportedExtensionSet.Contains(ext))
        {
            return new PlaybackResult(false, $"Format '{ext}' tidak didukung.");
        }

        OutputRoutingMode modeSnapshot;
        string? primaryIdSnapshot;
        string? secondaryIdSnapshot;
        lock (_sync)
        {
            modeSnapshot = _routingMode;
            primaryIdSnapshot = _primaryDeviceId;
            secondaryIdSnapshot = _secondaryDeviceId;
        }

        bool wantPrimary = modeSnapshot is OutputRoutingMode.MainOnly or OutputRoutingMode.Both;
        bool wantSecondary = modeSnapshot is OutputRoutingMode.SecondaryOnly or OutputRoutingMode.Both;
        string? nonFatalRoutingWarning = null;

        if (wantSecondary && string.IsNullOrWhiteSpace(secondaryIdSnapshot))
        {
            if (modeSnapshot == OutputRoutingMode.SecondaryOnly)
            {
                AudioOutputStatus errStatus;
                lock (_sync)
                {
                    _isSecondaryHealthy = false;
                    _secondaryWarning = "Perangkat Secondary Output belum dipilih.";
                    errStatus = BuildOutputStatusUnsafe();
                }

                OutputStatusChanged?.Invoke(this, errStatus);
                return new PlaybackResult(false, "Perangkat Secondary Output belum dipilih. Pilih perangkat di Settings.");
            }

            wantSecondary = false;
            nonFatalRoutingWarning = "Secondary Output belum dipilih; suara hanya diputar melalui Main Output.";
        }

        if (wantPrimary && wantSecondary &&
            !string.IsNullOrWhiteSpace(primaryIdSnapshot) &&
            string.Equals(primaryIdSnapshot, secondaryIdSnapshot, StringComparison.OrdinalIgnoreCase))
        {
            wantSecondary = false;
            nonFatalRoutingWarning = "Main dan Secondary Output mengarah ke perangkat yang sama; diputar di Main Output untuk mencegah echo.";
        }

        VoiceSampleProvider? primaryLeg = null;
        VoiceSampleProvider? secondaryLeg = null;
        try
        {
            (primaryLeg, secondaryLeg) = await CreateVoiceLegsAsync(
                sound.Id,
                fullPath,
                sound.TrimStartSeconds,
                sound.TrimEndSeconds,
                wantPrimary,
                wantSecondary).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            primaryLeg?.Dispose();
            secondaryLeg?.Dispose();
            _logging.Error($"Failed to prepare playback for '{sound.Name}' ({fullPath}).", ex);
            return new PlaybackResult(false, $"Gagal memutar '{sound.Name}': {ex.Message}");
        }

        string? primaryFailure = null;
        string? secondaryFailure = null;

        if (primaryLeg is not null)
        {
            try
            {
                _primaryBackend.EnsureStarted();
            }
            catch (Exception ex)
            {
                primaryFailure = $"Main Output gagal: {ex.Message}";
                _logging.Error($"Primary audio backend failed for '{sound.Name}'.", ex);
                primaryLeg.Dispose();
                primaryLeg = null;
            }
        }

        if (secondaryLeg is not null)
        {
            try
            {
                _secondaryBackend.EnsureStarted();
            }
            catch (Exception ex)
            {
                secondaryFailure = $"Secondary Output gagal: {ex.Message}";
                _logging.Error($"Secondary audio backend failed for '{sound.Name}'.", ex);
                secondaryLeg.Dispose();
                secondaryLeg = null;
            }
        }

        AudioOutputStatus statusSnapshot;
        lock (_sync)
        {
            if (wantPrimary)
            {
                _isPrimaryHealthy = primaryFailure is null;
                _primaryWarning = primaryFailure;
            }

            if (wantSecondary)
            {
                _isSecondaryHealthy = secondaryFailure is null;
                _secondaryWarning = secondaryFailure;
            }
            else if (nonFatalRoutingWarning is not null && modeSnapshot == OutputRoutingMode.Both)
            {
                _isSecondaryHealthy = false;
                _secondaryWarning = nonFatalRoutingWarning;
            }

            statusSnapshot = BuildOutputStatusUnsafe();
        }

        OutputStatusChanged?.Invoke(this, statusSnapshot);

        if (primaryLeg is null && secondaryLeg is null)
        {
            string combinedError = primaryFailure ?? secondaryFailure ?? "Perangkat audio output tidak tersedia.";
            return new PlaybackResult(false, combinedError);
        }

        if (primaryFailure is not null || secondaryFailure is not null)
        {
            AudioErrorOccurred?.Invoke(this, primaryFailure ?? secondaryFailure!);
        }

        var group = new ActiveVoiceGroup(sound.Id, primaryLeg, secondaryLeg);
        List<ActiveVoiceGroup> evictedGroups = [];
        int activeCount;
        int limitSnapshot;
        bool rejectNew = false;

        lock (_sync)
        {
            if (_disposed)
            {
                group.DisposeAll();
                return new PlaybackResult(false, "Audio engine sedang ditutup.");
            }

            limitSnapshot = _maxSimultaneousVoices;
            if (_stopPreviousOnPlay)
            {
                while (_activeVoices.Count > 0)
                {
                    ActiveVoiceGroup prev = _activeVoices[0];
                    _activeVoices.RemoveAt(0);
                    prev.RequestStopAll();
                    evictedGroups.Add(prev);
                }
            }
            else if (_activeVoices.Count >= _maxSimultaneousVoices)
            {
                if (_voiceLimitPolicy == VoiceLimitPolicy.RejectNew)
                {
                    rejectNew = true;
                }
                else
                {
                    while (_activeVoices.Count >= _maxSimultaneousVoices)
                    {
                        ActiveVoiceGroup oldest = _activeVoices[0];
                        _activeVoices.RemoveAt(0);
                        oldest.RequestStopAll();
                        evictedGroups.Add(oldest);
                    }
                }
            }

            if (!rejectNew)
            {
                _soundVolumes[sound.Id] = Math.Clamp(sound.Volume, 0f, 1f);
                float effectiveVol = ComputeEffectiveVolume(sound.Id, sound.Volume);
                group.SetVolume(effectiveVol);
                _activeVoices.Add(group);
                _idleTimer.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
            }

            activeCount = _activeVoices.Count;
        }

        if (rejectNew)
        {
            group.DisposeAll();
            return new PlaybackResult(false, $"Batas maksimum voice aktif tercapai ({limitSnapshot}).");
        }

        foreach (ActiveVoiceGroup evicted in evictedGroups)
        {
            TryTeardownVoiceGroup(evicted);
            NotifyVoiceRemovedState(evicted.SoundId);
        }

        if (primaryLeg is not null)
        {
            _primaryMixer.AddMixerInput(primaryLeg);
        }

        if (secondaryLeg is not null)
        {
            _secondaryMixer.AddMixerInput(secondaryLeg);
        }

        int prevState = Interlocked.CompareExchange(ref group.AttachState, 1, 0);
        if (prevState == 2)
        {
            // Evicted or stopped while attaching to mixers; clean up safely now.
            Interlocked.Exchange(ref group.AttachState, 3);
            if (primaryLeg is not null)
            {
                _primaryMixer.RemoveMixerInput(primaryLeg);
            }

            if (secondaryLeg is not null)
            {
                _secondaryMixer.RemoveMixerInput(secondaryLeg);
            }

            group.DisposeAll();
        }

        PlaybackStateChanged?.Invoke(this, new PlaybackStateChangedEventArgs(sound.Id, true, activeCount));
        return new PlaybackResult(true, null);
    }

    public void Stop(string soundId)
    {
        if (string.IsNullOrWhiteSpace(soundId))
        {
            return;
        }

        List<ActiveVoiceGroup> toStop;
        int remainingCount;
        lock (_sync)
        {
            toStop = _activeVoices.Where(v => v.SoundId == soundId).ToList();
            if (toStop.Count == 0)
            {
                return;
            }

            foreach (ActiveVoiceGroup group in toStop)
            {
                group.RequestStopAll();
                _activeVoices.Remove(group);
            }

            remainingCount = _activeVoices.Count;
            if (remainingCount == 0 && !_disposed)
            {
                _idleTimer.Change(IdleReleaseDelay, Timeout.InfiniteTimeSpan);
            }
        }

        foreach (ActiveVoiceGroup group in toStop)
        {
            TryTeardownVoiceGroup(group);
        }

        PlaybackStateChanged?.Invoke(this, new PlaybackStateChangedEventArgs(soundId, false, remainingCount));
    }

    public void StopAll()
    {
        List<ActiveVoiceGroup> toStop;
        lock (_sync)
        {
            if (_activeVoices.Count == 0)
            {
                return;
            }

            toStop = [.. _activeVoices];
            _activeVoices.Clear();
            foreach (ActiveVoiceGroup group in toStop)
            {
                group.RequestStopAll();
            }

            if (!_disposed)
            {
                _idleTimer.Change(IdleReleaseDelay, Timeout.InfiniteTimeSpan);
            }
        }

        _primaryMixer.RemoveAllMixerInputs();
        _secondaryMixer.RemoveAllMixerInputs();

        var affectedSoundIds = new HashSet<string>(toStop.Select(v => v.SoundId), StringComparer.Ordinal);
        foreach (ActiveVoiceGroup group in toStop)
        {
            if (Interlocked.CompareExchange(ref group.AttachState, 2, 0) == 1 &&
                Interlocked.Exchange(ref group.AttachState, 3) == 1)
            {
                group.DisposeAll();
            }
        }

        foreach (string soundId in affectedSoundIds)
        {
            PlaybackStateChanged?.Invoke(this, new PlaybackStateChangedEventArgs(soundId, false, 0));
        }
    }

    private void TryTeardownVoiceGroup(ActiveVoiceGroup group)
    {
        int prev = Interlocked.CompareExchange(ref group.AttachState, 2, 0);
        if (prev == 1 && Interlocked.Exchange(ref group.AttachState, 3) == 1)
        {
            if (group.PrimaryLeg is not null)
            {
                _primaryMixer.RemoveMixerInput(group.PrimaryLeg);
            }

            if (group.SecondaryLeg is not null)
            {
                _secondaryMixer.RemoveMixerInput(group.SecondaryLeg);
            }

            group.DisposeAll();
        }
    }

    public void SetMasterVolume(float volume)
    {
        float clamped = Math.Clamp(volume, 0f, 1f);
        lock (_sync)
        {
            _masterVolume = clamped;
            ApplyVolumesToActiveVoices();
        }
    }

    public void SetSoundVolume(string soundId, float volume)
    {
        if (string.IsNullOrWhiteSpace(soundId))
        {
            return;
        }

        float clamped = Math.Clamp(volume, 0f, 1f);
        lock (_sync)
        {
            _soundVolumes[soundId] = clamped;
            foreach (ActiveVoiceGroup group in _activeVoices)
            {
                if (group.SoundId == soundId)
                {
                    group.SetVolume(ComputeEffectiveVolume(soundId, clamped));
                }
            }
        }
    }

    public void SetMuted(bool isMuted)
    {
        lock (_sync)
        {
            _isMuted = isMuted;
            ApplyVolumesToActiveVoices();
        }
    }

    public bool IsPlaying(string soundId)
    {
        lock (_sync)
        {
            return _activeVoices.Any(v => v.SoundId == soundId);
        }
    }

    public void ConfigurePlaybackLimits(int maxSimultaneousVoices, VoiceLimitPolicy policy)
    {
        lock (_sync)
        {
            _maxSimultaneousVoices = Math.Clamp(maxSimultaneousVoices, 1, 64);
            _voiceLimitPolicy = policy;
        }
    }

    public void SetStopPreviousOnPlay(bool enabled)
    {
        lock (_sync)
        {
            _stopPreviousOnPlay = enabled;
        }
    }

    public AudioCacheStats GetCacheStats() =>
        new(_cache.EntryCount, _cache.TotalBytes, _cache.MaxTotalBytes);

    public void ClearCache() => _cache.Clear();

    public void InvalidateCacheForPath(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath))
        {
            return;
        }

        try
        {
            _cache.Invalidate(Path.GetFullPath(filePath));
        }
        catch
        {
            // Ignore malformed paths.
        }
    }

    private Task<(VoiceSampleProvider? Primary, VoiceSampleProvider? Secondary)> CreateVoiceLegsAsync(
        string soundId,
        string fullPath,
        double? trimStartSeconds,
        double? trimEndSeconds,
        bool wantPrimary,
        bool wantSecondary)
    {
        var fileInfo = new FileInfo(fullPath);
        if (_cache.TryGet(fullPath, fileInfo.LastWriteTimeUtc, fileInfo.Length, out CachedAudioBuffer? cached) &&
            cached is not null)
        {
            VoiceSampleProvider? p = wantPrimary ? CreateCachedVoice(soundId, cached, trimStartSeconds, trimEndSeconds) : null;
            VoiceSampleProvider? s = wantSecondary ? CreateCachedVoice(soundId, cached, trimStartSeconds, trimEndSeconds) : null;
            return Task.FromResult((p, s));
        }

        return Task.Run(() => DecodeOrStreamVoices(
            soundId,
            fullPath,
            fileInfo.LastWriteTimeUtc,
            fileInfo.Length,
            trimStartSeconds,
            trimEndSeconds,
            wantPrimary,
            wantSecondary));
    }

    private (VoiceSampleProvider? Primary, VoiceSampleProvider? Secondary) DecodeOrStreamVoices(
        string soundId,
        string fullPath,
        DateTime lastWriteUtc,
        long fileLength,
        double? trimStartSeconds,
        double? trimEndSeconds,
        bool wantPrimary,
        bool wantSecondary)
    {
        WaveStream stream = CreateDecoderStream(fullPath);
        try
        {
            long maxSamplesForCache = _cache.MaxEntryBytes / sizeof(float);
            double estimatedSamples = stream.TotalTime.TotalSeconds * MixerFormat.SampleRate * MixerFormat.Channels;
            if (estimatedSamples > maxSamplesForCache)
            {
                ISampleProvider prepared = PrepareStreamingSource(stream, trimStartSeconds, trimEndSeconds);
                return CreateStreamingVoiceLegs(
                    soundId,
                    fullPath,
                    stream,
                    prepared,
                    trimStartSeconds,
                    trimEndSeconds,
                    wantPrimary,
                    wantSecondary);
            }

            ISampleProvider normalized = AudioSampleHelpers.NormalizeToMixerFormat(stream.ToSampleProvider(), MixerFormat);
            var decoded = new List<float>((int)Math.Min(Math.Max(estimatedSamples, 4096), maxSamplesForCache));
            float[] scratch = new float[8192];
            bool exceededCacheLimit = false;

            while (true)
            {
                int read = normalized.Read(scratch, 0, scratch.Length);
                if (read <= 0)
                {
                    break;
                }

                if (decoded.Count + read > maxSamplesForCache)
                {
                    exceededCacheLimit = true;
                    break;
                }

                for (int i = 0; i < read; i++)
                {
                    decoded.Add(scratch[i]);
                }
            }

            if (exceededCacheLimit)
            {
                stream.Dispose();
                WaveStream freshStream = CreateDecoderStream(fullPath);
                try
                {
                    ISampleProvider freshPrepared = PrepareStreamingSource(freshStream, trimStartSeconds, trimEndSeconds);
                    return CreateStreamingVoiceLegs(
                        soundId,
                        fullPath,
                        freshStream,
                        freshPrepared,
                        trimStartSeconds,
                        trimEndSeconds,
                        wantPrimary,
                        wantSecondary);
                }
                catch
                {
                    freshStream.Dispose();
                    throw;
                }
            }

            TimeSpan duration = stream.TotalTime;
            stream.Dispose();

            var buffer = new CachedAudioBuffer(
                decoded.ToArray(),
                MixerFormat,
                lastWriteUtc,
                fileLength,
                duration);

            _cache.TryAdd(fullPath, buffer);
            VoiceSampleProvider? p = wantPrimary ? CreateCachedVoice(soundId, buffer, trimStartSeconds, trimEndSeconds) : null;
            VoiceSampleProvider? s = wantSecondary ? CreateCachedVoice(soundId, buffer, trimStartSeconds, trimEndSeconds) : null;
            return (p, s);
        }
        catch
        {
            stream.Dispose();
            throw;
        }
    }

    private (VoiceSampleProvider? Primary, VoiceSampleProvider? Secondary) CreateStreamingVoiceLegs(
        string soundId,
        string fullPath,
        WaveStream firstStream,
        ISampleProvider firstPrepared,
        double? trimStartSeconds,
        double? trimEndSeconds,
        bool wantPrimary,
        bool wantSecondary)
    {
        VoiceSampleProvider? primary = null;
        VoiceSampleProvider? secondary = null;

        try
        {
            if (wantPrimary)
            {
                var session = new PlaybackSession(soundId, isCachedPlayback: false, ownedResource: firstStream);
                primary = new VoiceSampleProvider(firstPrepared, session, 1.0f);
            }

            if (wantSecondary)
            {
                if (!wantPrimary)
                {
                    var session = new PlaybackSession(soundId, isCachedPlayback: false, ownedResource: firstStream);
                    secondary = new VoiceSampleProvider(firstPrepared, session, 1.0f);
                }
                else
                {
                    WaveStream secondStream = CreateDecoderStream(fullPath);
                    try
                    {
                        ISampleProvider secondPrepared = PrepareStreamingSource(secondStream, trimStartSeconds, trimEndSeconds);
                        var session = new PlaybackSession(soundId, isCachedPlayback: false, ownedResource: secondStream);
                        secondary = new VoiceSampleProvider(secondPrepared, session, 1.0f);
                    }
                    catch
                    {
                        secondStream.Dispose();
                        throw;
                    }
                }
            }

            return (primary, secondary);
        }
        catch
        {
            primary?.Dispose();
            secondary?.Dispose();
            throw;
        }
    }

    private ISampleProvider PrepareStreamingSource(
        WaveStream stream,
        double? trimStartSeconds,
        double? trimEndSeconds)
    {
        double start = Math.Max(0.0, trimStartSeconds ?? 0.0);
        if (start > 0.001)
        {
            try
            {
                double maxSeek = Math.Max(0.0, stream.TotalTime.TotalSeconds - 0.02);
                stream.CurrentTime = TimeSpan.FromSeconds(Math.Min(start, maxSeek));
            }
            catch (Exception ex)
            {
                _logging.Warning($"Audio stream seek to {start:F2}s failed cleanly: {ex.Message}");
            }
        }

        ISampleProvider normalized = AudioSampleHelpers.NormalizeToMixerFormat(
            stream.ToSampleProvider(),
            MixerFormat);

        if (trimEndSeconds is not null)
        {
            double takeSeconds = Math.Max(0.05, trimEndSeconds.Value - start);
            normalized = new TrimmedSampleProvider(normalized, takeSeconds);
        }

        return normalized;
    }

    private static VoiceSampleProvider CreateCachedVoice(
        string soundId,
        CachedAudioBuffer buffer,
        double? trimStartSeconds,
        double? trimEndSeconds)
    {
        var session = new PlaybackSession(soundId, isCachedPlayback: true);
        return new VoiceSampleProvider(
            new CachedSampleProvider(buffer, trimStartSeconds, trimEndSeconds),
            session,
            1.0f);
    }

    public Task<AudioWaveformPreview?> ExtractWaveformAsync(string filePath, int barCount = 72)
    {
        if (string.IsNullOrWhiteSpace(filePath))
        {
            return Task.FromResult<AudioWaveformPreview?>(null);
        }

        int clampedBars = Math.Clamp(barCount, 12, 240);
        return Task.Run<AudioWaveformPreview?>(() =>
        {
            try
            {
                string fullPath = Path.GetFullPath(filePath);
                if (!File.Exists(fullPath) || !SupportedExtensionSet.Contains(Path.GetExtension(fullPath)))
                {
                    return null;
                }

                using WaveStream stream = CreateDecoderStream(fullPath);
                TimeSpan duration = stream.TotalTime;
                ISampleProvider provider = stream.ToSampleProvider();
                int channels = Math.Max(1, provider.WaveFormat.Channels);
                int sampleRate = Math.Max(1, provider.WaveFormat.SampleRate);
                long estimatedSamples = Math.Max(clampedBars, (long)Math.Ceiling(duration.TotalSeconds * sampleRate * channels));

                double[] rawPeaks = new double[clampedBars];
                float[] scratch = new float[4096];
                long sampleIndex = 0;

                while (true)
                {
                    int read = provider.Read(scratch, 0, scratch.Length);
                    if (read <= 0)
                    {
                        break;
                    }

                    for (int i = 0; i < read; i++)
                    {
                        int bucket = (int)Math.Min(clampedBars - 1, (sampleIndex * clampedBars) / estimatedSamples);
                        double abs = Math.Abs(scratch[i]);
                        if (abs > rawPeaks[bucket])
                        {
                            rawPeaks[bucket] = abs;
                        }

                        sampleIndex++;
                    }
                }

                double maxPeak = rawPeaks.Length > 0 ? rawPeaks.Max() : 0.0;
                double[] normalized = new double[clampedBars];
                for (int i = 0; i < clampedBars; i++)
                {
                    normalized[i] = maxPeak > 0.0001
                        ? Math.Clamp(0.08 + 0.92 * (rawPeaks[i] / maxPeak), 0.08, 1.0)
                        : 0.25;
                }

                return new AudioWaveformPreview(duration, normalized);
            }
            catch (Exception ex)
            {
                _logging.Warning($"Failed to extract waveform preview for '{filePath}': {ex.Message}");
                return null;
            }
        });
    }

    private static WaveStream CreateDecoderStream(string filePath)
    {
        string ext = Path.GetExtension(filePath);
        return ext.Equals(".ogg", StringComparison.OrdinalIgnoreCase)
            ? new VorbisWaveReader(filePath)
            : new AudioFileReader(filePath);
    }

    private void OnPrimaryMixerInputEnded(object? sender, SampleProviderEventArgs e) =>
        HandleMixerInputEnded(e.SampleProvider as VoiceSampleProvider, isPrimary: true);

    private void OnSecondaryMixerInputEnded(object? sender, SampleProviderEventArgs e) =>
        HandleMixerInputEnded(e.SampleProvider as VoiceSampleProvider, isPrimary: false);

    private void HandleMixerInputEnded(VoiceSampleProvider? voice, bool isPrimary)
    {
        if (voice is null)
        {
            return;
        }

        bool groupCompleted = false;
        bool stillPlayingForSound = false;
        int activeCount = 0;

        lock (_sync)
        {
            ActiveVoiceGroup? owner = _activeVoices.FirstOrDefault(g =>
                isPrimary
                    ? ReferenceEquals(g.PrimaryLeg, voice)
                    : ReferenceEquals(g.SecondaryLeg, voice));

            if (owner is not null)
            {
                if (isPrimary)
                {
                    owner.PrimaryLeg = null;
                }
                else
                {
                    owner.SecondaryLeg = null;
                }

                if (!owner.HasAnyLeg)
                {
                    _activeVoices.Remove(owner);
                    groupCompleted = true;
                    stillPlayingForSound = _activeVoices.Any(g => g.SoundId == owner.SoundId);
                    activeCount = _activeVoices.Count;
                    if (activeCount == 0 && !_disposed)
                    {
                        _idleTimer.Change(IdleReleaseDelay, Timeout.InfiniteTimeSpan);
                    }
                }
            }
        }

        _ = Task.Run(voice.Dispose);

        if (groupCompleted)
        {
            PlaybackStateChanged?.Invoke(
                this,
                new PlaybackStateChangedEventArgs(voice.SoundId, stillPlayingForSound, activeCount));
        }
    }

    private void OnPrimaryOutputFailed(object? sender, Exception ex) =>
        HandleBackendFailure(isPrimary: true, ex);

    private void OnSecondaryOutputFailed(object? sender, Exception ex) =>
        HandleBackendFailure(isPrimary: false, ex);

    private void HandleBackendFailure(bool isPrimary, Exception ex)
    {
        string label = isPrimary ? "Main Output" : "Secondary Output";
        _logging.Error($"{label} device failure occurred during playback.", ex);

        List<VoiceSampleProvider> failedLegs = [];
        List<string> endedSoundIds = [];
        int remainingActiveCount;
        AudioOutputStatus statusSnapshot;

        lock (_sync)
        {
            for (int i = _activeVoices.Count - 1; i >= 0; i--)
            {
                ActiveVoiceGroup group = _activeVoices[i];
                VoiceSampleProvider? leg = isPrimary ? group.PrimaryLeg : group.SecondaryLeg;
                if (leg is null)
                {
                    continue;
                }

                leg.RequestStop();
                failedLegs.Add(leg);

                if (isPrimary)
                {
                    group.PrimaryLeg = null;
                }
                else
                {
                    group.SecondaryLeg = null;
                }

                if (!group.HasAnyLeg)
                {
                    _activeVoices.RemoveAt(i);
                    endedSoundIds.Add(group.SoundId);
                }
            }

            if (isPrimary)
            {
                _isPrimaryHealthy = false;
                _primaryWarning = $"Main Output terputus: {ex.Message}";
            }
            else
            {
                _isSecondaryHealthy = false;
                _secondaryWarning = $"Secondary Output terputus: {ex.Message}";
            }

            remainingActiveCount = _activeVoices.Count;
            statusSnapshot = BuildOutputStatusUnsafe();
        }

        if (isPrimary)
        {
            _primaryMixer.RemoveAllMixerInputs();
        }
        else
        {
            _secondaryMixer.RemoveAllMixerInputs();
        }

        foreach (VoiceSampleProvider leg in failedLegs)
        {
            leg.Dispose();
        }

        OutputStatusChanged?.Invoke(this, statusSnapshot);

        foreach (string soundId in endedSoundIds.Distinct(StringComparer.Ordinal))
        {
            bool stillPlaying;
            lock (_sync)
            {
                stillPlaying = _activeVoices.Any(g => g.SoundId == soundId);
            }

            PlaybackStateChanged?.Invoke(this, new PlaybackStateChangedEventArgs(soundId, stillPlaying, remainingActiveCount));
        }

        AudioErrorOccurred?.Invoke(
            this,
            $"{label} terputus atau mengalami gangguan ({ex.Message}).");
    }

    private void OnIdleTimerTick(object? state)
    {
        bool shouldRelease;
        lock (_sync)
        {
            shouldRelease = !_disposed && _activeVoices.Count == 0;
        }

        if (shouldRelease)
        {
            _primaryBackend.StopAndRelease();
            _secondaryBackend.StopAndRelease();
        }
    }

    private void NotifyVoiceRemovedState(string soundId)
    {
        bool stillPlaying;
        int activeCount;
        lock (_sync)
        {
            stillPlaying = _activeVoices.Any(v => v.SoundId == soundId);
            activeCount = _activeVoices.Count;
        }

        PlaybackStateChanged?.Invoke(this, new PlaybackStateChangedEventArgs(soundId, stillPlaying, activeCount));
    }

    private AudioOutputStatus BuildOutputStatusUnsafe() => new(
        _routingMode,
        _isPrimaryHealthy,
        _primaryWarning,
        _isSecondaryHealthy,
        _secondaryWarning);

    private void ApplyVolumesToActiveVoices()
    {
        foreach (ActiveVoiceGroup group in _activeVoices)
        {
            float soundVol = _soundVolumes.TryGetValue(group.SoundId, out float cached) ? cached : 1.0f;
            group.SetVolume(_isMuted ? 0f : _masterVolume * soundVol);
        }
    }

    private float ComputeEffectiveVolume(string soundId, float fallbackSoundVolume)
    {
        if (_isMuted)
        {
            return 0f;
        }

        float soundVol = _soundVolumes.TryGetValue(soundId, out float cached)
            ? cached
            : Math.Clamp(fallbackSoundVolume, 0f, 1f);
        return _masterVolume * soundVol;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _idleTimer.Dispose();
        StopAll();

        _primaryMixer.MixerInputEnded -= OnPrimaryMixerInputEnded;
        _secondaryMixer.MixerInputEnded -= OnSecondaryMixerInputEnded;
        _primaryBackend.OutputFailed -= OnPrimaryOutputFailed;
        _secondaryBackend.OutputFailed -= OnSecondaryOutputFailed;

        _primaryBackend.Dispose();
        _secondaryBackend.Dispose();
        _cache.Clear();
    }
}
