using NAudio.Wave;
using NAudio.Wave.SampleProviders;
using Sunboard.Models;

namespace Sunboard.Services;

/// <summary>
/// Audio format normalization helpers and mixer-compatible voice providers.
/// </summary>
public static class AudioSampleHelpers
{
    public static ISampleProvider NormalizeToMixerFormat(ISampleProvider source, WaveFormat targetFormat)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(targetFormat);

        ISampleProvider provider = source;

        if (provider.WaveFormat.Channels == 1 && targetFormat.Channels == 2)
        {
            provider = new MonoToStereoSampleProvider(provider);
        }
        else if (provider.WaveFormat.Channels > 2 && targetFormat.Channels == 2)
        {
            var mux = new MultiplexingSampleProvider([provider], 2);
            mux.ConnectInputToOutput(0, 0);
            mux.ConnectInputToOutput(1, 1);
            provider = mux;
        }

        if (provider.WaveFormat.SampleRate != targetFormat.SampleRate)
        {
            provider = new WdlResamplingSampleProvider(provider, targetFormat.SampleRate);
        }

        return provider;
    }

    public static ISampleProvider AdaptToDeviceMixFormat(ISampleProvider source, WaveFormat deviceMixFormat)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(deviceMixFormat);

        ISampleProvider provider = source;

        if (provider.WaveFormat.SampleRate != deviceMixFormat.SampleRate)
        {
            provider = new WdlResamplingSampleProvider(provider, deviceMixFormat.SampleRate);
        }

        int targetChannels = deviceMixFormat.Channels;
        if (provider.WaveFormat.Channels == targetChannels)
        {
            return provider;
        }

        if (provider.WaveFormat.Channels == 1 && targetChannels >= 2)
        {
            provider = new MonoToStereoSampleProvider(provider);
        }

        if (provider.WaveFormat.Channels == 2 && targetChannels == 1)
        {
            return new StereoToMonoSampleProvider(provider);
        }

        if (provider.WaveFormat.Channels == 2 && targetChannels > 2)
        {
            var mux = new MultiplexingSampleProvider([provider], targetChannels);
            mux.ConnectInputToOutput(0, 0);
            mux.ConnectInputToOutput(1, 1);
            return mux;
        }

        return provider;
    }
}

/// <summary>
/// Zero-allocation cursor over an immutable <see cref="CachedAudioBuffer"/> supporting non-destructive start/end trimming.
/// </summary>
public sealed class CachedSampleProvider : ISampleProvider
{
    private readonly CachedAudioBuffer _buffer;
    private readonly int _endSample;
    private int _position;

    public CachedSampleProvider(
        CachedAudioBuffer buffer,
        double? trimStartSeconds = null,
        double? trimEndSeconds = null)
    {
        _buffer = buffer ?? throw new ArgumentNullException(nameof(buffer));

        int channels = Math.Max(1, _buffer.WaveFormat.Channels);
        int sampleRate = Math.Max(1, _buffer.WaveFormat.SampleRate);
        int totalFrames = _buffer.Samples.Length / channels;

        int startFrame = trimStartSeconds is > 0
            ? (int)Math.Clamp(Math.Round(trimStartSeconds.Value * sampleRate), 0, Math.Max(0, totalFrames - 1))
            : 0;

        int endFrame = trimEndSeconds is > 0
            ? (int)Math.Clamp(Math.Round(trimEndSeconds.Value * sampleRate), startFrame, totalFrames)
            : totalFrames;

        if (endFrame <= startFrame && totalFrames > 0 && trimEndSeconds is null)
        {
            endFrame = totalFrames;
        }

        _position = startFrame * channels;
        _endSample = endFrame * channels;
    }

    public WaveFormat WaveFormat => _buffer.WaveFormat;

    public int Read(float[] buffer, int offset, int count)
    {
        int available = _endSample - _position;
        if (available <= 0 || count <= 0)
        {
            return 0;
        }

        int toCopy = Math.Min(available, count);
        Array.Copy(_buffer.Samples, _position, buffer, offset, toCopy);
        _position += toCopy;
        return toCopy;
    }
}

/// <summary>
/// Wraps a streaming sample provider to stop after a fixed clip duration in seconds.
/// </summary>
public sealed class TrimmedSampleProvider : ISampleProvider
{
    private readonly ISampleProvider _source;
    private long _remainingSamples;

    public TrimmedSampleProvider(ISampleProvider source, double durationSeconds)
    {
        _source = source ?? throw new ArgumentNullException(nameof(source));
        int channels = Math.Max(1, source.WaveFormat.Channels);
        int sampleRate = Math.Max(1, source.WaveFormat.SampleRate);
        long frames = (long)Math.Max(0, Math.Round(durationSeconds * sampleRate));
        _remainingSamples = frames * channels;
    }

    public WaveFormat WaveFormat => _source.WaveFormat;

    public int Read(float[] buffer, int offset, int count)
    {
        if (_remainingSamples <= 0 || count <= 0)
        {
            return 0;
        }

        int toRead = (int)Math.Min(count, _remainingSamples);
        int read = _source.Read(buffer, offset, toRead);
        if (read <= 0)
        {
            _remainingSamples = 0;
            return 0;
        }

        _remainingSamples -= read;
        return read;
    }
}

/// <summary>
/// Mixer input representing a single active playback voice with live volume scaling, fast stop, and error isolation.
/// </summary>
public sealed class VoiceSampleProvider : ISampleProvider, IDisposable
{
    private readonly ISampleProvider _source;
    private readonly PlaybackSession _session;
    private float _volume;
    private int _stopRequested;

    public VoiceSampleProvider(
        ISampleProvider source,
        PlaybackSession session,
        float initialVolume)
    {
        _source = source ?? throw new ArgumentNullException(nameof(source));
        _session = session ?? throw new ArgumentNullException(nameof(session));
        _volume = Math.Clamp(initialVolume, 0f, 1f);
    }

    public string SessionId => _session.SessionId;
    public string SoundId => _session.SoundId;
    public DateTimeOffset StartedAt => _session.StartedAt;
    public bool IsFromCache => _session.IsCachedPlayback;
    public bool IsStopped => Volatile.Read(ref _stopRequested) == 1 || _session.IsDisposed;

    public WaveFormat WaveFormat => _source.WaveFormat;

    public float Volume
    {
        get => Volatile.Read(ref _volume);
        set => Volatile.Write(ref _volume, Math.Clamp(value, 0f, 1f));
    }

    public void RequestStop()
    {
        Volatile.Write(ref _stopRequested, 1);
    }

    public int Read(float[] buffer, int offset, int count)
    {
        if (Volatile.Read(ref _stopRequested) == 1 || _session.IsDisposed)
        {
            return 0;
        }

        int samplesRead;
        try
        {
            samplesRead = _source.Read(buffer, offset, count);
        }
        catch
        {
            // Isolate stream read errors so a single corrupt frame never crashes the mixer thread.
            Volatile.Write(ref _stopRequested, 1);
            return 0;
        }

        if (samplesRead <= 0)
        {
            return 0;
        }

        float vol = Volatile.Read(ref _volume);
        if (vol == 0f)
        {
            Array.Clear(buffer, offset, samplesRead);
        }
        else if (Math.Abs(vol - 1.0f) > 0.0001f)
        {
            int end = offset + samplesRead;
            for (int i = offset; i < end; i++)
            {
                buffer[i] *= vol;
            }
        }

        return samplesRead;
    }

    public void Dispose()
    {
        RequestStop();
        _session.Dispose();
    }
}
