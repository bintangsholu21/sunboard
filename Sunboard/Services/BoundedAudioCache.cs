using NAudio.Wave;

namespace Sunboard.Services;

public sealed record CachedAudioBuffer(
    float[] Samples,
    WaveFormat WaveFormat,
    DateTime FileLastWriteTimeUtc,
    long FileLength,
    TimeSpan Duration)
{
    public long ByteSize => (long)Samples.Length * sizeof(float);
}

/// <summary>
/// Thread-safe, bounded LRU cache of decoded stereo float PCM buffers for low-latency repeated sound triggers.
/// Files larger than <see cref="MaxEntryBytes"/> are excluded so large tracks stream from disk without bloating RAM.
/// </summary>
public sealed class BoundedAudioCache
{
    public const long DefaultMaxEntryBytes = 8L * 1024 * 1024;  // 8 MB (~23 sec @ 44.1kHz stereo float)
    public const long DefaultMaxTotalBytes = 48L * 1024 * 1024; // 48 MB total ceiling

    private sealed record CacheItem(string Key, CachedAudioBuffer Buffer);

    private readonly Lock _sync = new();
    private readonly Dictionary<string, LinkedListNode<CacheItem>> _map = new(StringComparer.OrdinalIgnoreCase);
    private readonly LinkedList<CacheItem> _lru = new();
    private long _totalBytes;

    public BoundedAudioCache(
        long maxEntryBytes = DefaultMaxEntryBytes,
        long maxTotalBytes = DefaultMaxTotalBytes)
    {
        if (maxEntryBytes <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(maxEntryBytes));
        }

        if (maxTotalBytes <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(maxTotalBytes));
        }

        MaxEntryBytes = maxEntryBytes;
        MaxTotalBytes = maxTotalBytes;
    }

    public long MaxEntryBytes { get; }
    public long MaxTotalBytes { get; }

    public int EntryCount
    {
        get
        {
            lock (_sync)
            {
                return _map.Count;
            }
        }
    }

    public long TotalBytes
    {
        get
        {
            lock (_sync)
            {
                return _totalBytes;
            }
        }
    }

    public bool TryGet(
        string canonicalPath,
        DateTime fileLastWriteTimeUtc,
        long fileLength,
        out CachedAudioBuffer? buffer)
    {
        if (string.IsNullOrWhiteSpace(canonicalPath))
        {
            buffer = null;
            return false;
        }

        lock (_sync)
        {
            if (!_map.TryGetValue(canonicalPath, out LinkedListNode<CacheItem>? node))
            {
                buffer = null;
                return false;
            }

            CachedAudioBuffer cached = node.Value.Buffer;
            if (cached.FileLastWriteTimeUtc != fileLastWriteTimeUtc || cached.FileLength != fileLength)
            {
                RemoveNodeUnsafe(node);
                buffer = null;
                return false;
            }

            _lru.Remove(node);
            _lru.AddFirst(node);
            buffer = cached;
            return true;
        }
    }

    public bool TryAdd(string canonicalPath, CachedAudioBuffer buffer)
    {
        ArgumentNullException.ThrowIfNull(buffer);
        if (string.IsNullOrWhiteSpace(canonicalPath))
        {
            return false;
        }

        long entryBytes = buffer.ByteSize;
        if (entryBytes <= 0 || entryBytes > MaxEntryBytes || entryBytes > MaxTotalBytes)
        {
            return false;
        }

        lock (_sync)
        {
            if (_map.TryGetValue(canonicalPath, out LinkedListNode<CacheItem>? existing))
            {
                RemoveNodeUnsafe(existing);
            }

            while (_totalBytes + entryBytes > MaxTotalBytes && _lru.Last is not null)
            {
                RemoveNodeUnsafe(_lru.Last);
            }

            var node = new LinkedListNode<CacheItem>(new CacheItem(canonicalPath, buffer));
            _lru.AddFirst(node);
            _map[canonicalPath] = node;
            _totalBytes += entryBytes;
            return true;
        }
    }

    public void Invalidate(string canonicalPath)
    {
        if (string.IsNullOrWhiteSpace(canonicalPath))
        {
            return;
        }

        lock (_sync)
        {
            if (_map.TryGetValue(canonicalPath, out LinkedListNode<CacheItem>? node))
            {
                RemoveNodeUnsafe(node);
            }
        }
    }

    public void Clear()
    {
        lock (_sync)
        {
            _map.Clear();
            _lru.Clear();
            _totalBytes = 0;
        }
    }

    private void RemoveNodeUnsafe(LinkedListNode<CacheItem> node)
    {
        _lru.Remove(node);
        _map.Remove(node.Value.Key);
        _totalBytes = Math.Max(0, _totalBytes - node.Value.Buffer.ByteSize);
    }
}
