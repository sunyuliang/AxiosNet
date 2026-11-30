using System.Collections.Concurrent;

namespace AxiosNet.Cache;

/// <summary>内置的内存存储：进程内字典 + 到期时间 + 条目 / 字节上限，<see cref="AxiosCache"/> 默认用它。</summary>
/// <remarks>
/// 读时顺手摘掉过期项；容量满先清过期项，仍放不下就不写入（不做随机淘汰）。
/// 覆盖已有键同样受 <c>MaxBytes</c> 约束：新正文放不下时保留旧条目，占用不会越过上限。
/// 带校验器的过期条目留给条件请求复用，直到被覆盖、清掉或 <see cref="ClearAsync"/>。进程重启即清空。
/// </remarks>
public sealed class MemoryCacheStore : IAxiosCacheStore, IAxiosCacheRevalidationStore
{
    private readonly ConcurrentDictionary<string, Entry> _entries = new(StringComparer.Ordinal);
    // 写锁把条目表与字节计量绑成一次原子更新。
    private readonly object _writeLock = new();
    private readonly int _maxEntries;
    private readonly long _maxBytes;
    // 当前近似占用字节数。
    private long _bytes;
    // 当前条目数：与条目表同步维护，容量判定直接读它（ConcurrentDictionary.Count 要取全部桶锁）。
    private int _count;

    /// <summary>构造一份内存存储。</summary>
    /// <param name="maxEntries">条目上限，必须大于零。</param>
    /// <param name="maxBytes">近似字节上限，<c>0</c> = 不限制。</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="maxEntries"/> 不大于零，或 <paramref name="maxBytes"/> 为负。</exception>
    public MemoryCacheStore(int maxEntries = 1024, long maxBytes = 64L * 1024 * 1024)
    {
        if (maxEntries <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(maxEntries), maxEntries, "maxEntries 必须大于零。");
        }

        if (maxBytes < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(maxBytes), maxBytes, "maxBytes 不能为负：不限制请设为 0。");
        }

        _maxEntries = maxEntries;
        _maxBytes = maxBytes;
    }

    /// <summary>条目数上限；满了先清过期条目，仍无空位就不缓存新响应（不淘汰未过期条目）。</summary>
    public int MaxEntries => _maxEntries;

    /// <summary>近似字节上限；<c>0</c> 表示不限制。</summary>
    public long MaxBytes => _maxBytes;

    /// <summary>当前条目数（可能含已过期但还没被清掉的条目）。</summary>
    public int Count => Volatile.Read(ref _count);

    /// <summary>当前近似占用字节数（含已过期但还没被清掉的条目）。</summary>
    public long ApproximateBytes => Interlocked.Read(ref _bytes);

    /// <inheritdoc />
    public ValueTask<AxiosShortCircuit?> GetAsync(string key, CancellationToken cancellationToken)
    {
        if (_entries.TryGetValue(key, out var entry))
        {
            if (entry.ExpiresAt > PlatformCompat.TickCount64())
            {
                return new ValueTask<AxiosShortCircuit?>(entry.Reply);
            }

            // 带校验器的过期条目留给条件请求复用，只是「不命中」。
            if (CacheValidators.HasAny(entry.Reply))
            {
                return new ValueTask<AxiosShortCircuit?>((AxiosShortCircuit?)null);
            }

            // 过期顺手摘掉；摘除与退账须在写锁内。
            lock (_writeLock)
            {
                if (_entries.TryRemove(new KeyValuePair<string, Entry>(key, entry)))
                {
                    Interlocked.Add(ref _bytes, -entry.Size);
                    Interlocked.Decrement(ref _count);
                }
            }
        }

        return new ValueTask<AxiosShortCircuit?>((AxiosShortCircuit?)null);
    }

    /// <inheritdoc />
    public ValueTask<AxiosShortCircuit?> GetRevalidationAsync(string key, CancellationToken cancellationToken)
        => _entries.TryGetValue(key, out var entry) && CacheValidators.HasAny(entry.Reply)
            ? new ValueTask<AxiosShortCircuit?>(entry.Reply)
            : new ValueTask<AxiosShortCircuit?>((AxiosShortCircuit?)null);

    /// <inheritdoc />
    public ValueTask SetAsync(string key, AxiosShortCircuit entry, TimeSpan timeToLive, CancellationToken cancellationToken)
        => SetCore(key, entry, timeToLive);

    /// <inheritdoc />
    /// <remarks>内置存储只取 <see cref="AxiosCacheEntryPolicy.TimeToLive"/>；Vary / private / stale-* 等细节留给需要它们的自建存储。</remarks>
    public ValueTask SetAsync(string key, AxiosShortCircuit entry, AxiosCacheEntryPolicy policy, CancellationToken cancellationToken)
        => SetCore(key, entry, policy.TimeToLive);

    /// <summary>写入条目：算尺寸与过期时刻；容量允许时写入或替换同键旧条目，放不下就放弃这次写入。</summary>
    private ValueTask SetCore(string key, AxiosShortCircuit entry, TimeSpan timeToLive)
    {
        var size = EstimateSize(entry);

        // 亚毫秒的存活时长按 1 毫秒算：计时器的分辨率就是毫秒。
        var ttlMs = Math.Max(1, (long)Math.Ceiling(timeToLive.TotalMilliseconds));
        var expiresAt = PlatformCompat.TickCount64() + ttlMs;

        lock (_writeLock)
        {
            var exists = _entries.TryGetValue(key, out var existing);

            // 覆盖已有键时旧条目的字节先退回，再按新尺寸重新判容量：否则「同一个键换成超大正文」会绕过 MaxBytes。
            var baseBytes = Interlocked.Read(ref _bytes) - (existing?.Size ?? 0);

            if (!HasRoom(exists, size, baseBytes))
            {
                PurgeExpiredLocked();

                // 清过期条目后按同一口径重算（PurgeExpiredLocked 已更新 _bytes；键本身也可能刚被清掉）。
                var purgedExists = _entries.TryGetValue(key, out var purgedExisting);
                var purgedBase = Interlocked.Read(ref _bytes) - (purgedExisting?.Size ?? 0);

                if (!HasRoom(purgedExists, size, purgedBase))
                {
                    // 放不下就不接收：旧条目原样保留（不清空、不半途替换）。
                    return default;
                }

                existing = purgedExisting;

                // 键本身可能刚被当作过期条目清掉，占位判定要跟着刷新。
                exists = purgedExists;
            }

            _entries[key] = new Entry(entry, expiresAt, size);
            Interlocked.Add(ref _bytes, size - (existing?.Size ?? 0));

            // 只有「键原先不存在」才占新槽位。
            if (!exists)
            {
                Interlocked.Increment(ref _count);
            }
        }

        return default;
    }

    /// <inheritdoc />
    public ValueTask<bool> RemoveAsync(string key, CancellationToken cancellationToken)
    {
        // 摘除与退账在写锁内做。
        lock (_writeLock)
        {
            if (!_entries.TryRemove(key, out var removed))
            {
                return new ValueTask<bool>(false);
            }

            Interlocked.Add(ref _bytes, -removed.Size);
            Interlocked.Decrement(ref _count);
            return new ValueTask<bool>(true);
        }
    }

    /// <inheritdoc />
    public ValueTask ClearAsync(CancellationToken cancellationToken)
    {
        lock (_writeLock)
        {
            _entries.Clear();
            Interlocked.Exchange(ref _bytes, 0);
            Interlocked.Exchange(ref _count, 0);
        }

        return default;
    }

    /// <summary>容量判定：条目数与字节预算（0 表示不限字节）都还有余量。</summary>
    /// <param name="exists">该键是否已有条目：覆盖不占新槽位，但同样要过字节闸。</param>
    /// <param name="size">待写入条目的近似尺寸。</param>
    /// <param name="bytesBefore">写入前的占用字节（覆盖已有键时已扣掉旧条目）。</param>
    /// <remarks>两侧都按「写入后不超过上限」判。</remarks>
    private bool HasRoom(bool exists, long size, long bytesBefore)
        => (exists ? Volatile.Read(ref _count) : Volatile.Read(ref _count) + 1) <= _maxEntries
           && (_maxBytes == 0 || bytesBefore + size <= _maxBytes);

    /// <summary>在写锁内清掉全部过期条目（含带校验器的：容量压力下它们同样要让位）；清完由调用方重新判容量。</summary>
    private void PurgeExpiredLocked()
    {
        var now = PlatformCompat.TickCount64();
        foreach (var pair in _entries)
        {
            if (pair.Value.ExpiresAt <= now
                && _entries.TryRemove(new KeyValuePair<string, Entry>(pair.Key, pair.Value)))
            {
                Interlocked.Add(ref _bytes, -pair.Value.Size);
                Interlocked.Decrement(ref _count);
            }
        }
    }

    /// <summary>近似尺寸：正文按字节、头按 UTF-16 字符长度 ×2 估算，只用来兜住大响应。</summary>
    private static long EstimateSize(AxiosShortCircuit entry)
    {
        long size = entry.Body?.Length ?? 0;

        if (entry.Headers is { } headers)
        {
            foreach (var header in headers)
            {
                size += (header.Key.Length + header.Value.Length) * 2L;
            }
        }

        return size;
    }

    private sealed class Entry
    {
        internal Entry(AxiosShortCircuit reply, long expiresAt, long size)
        {
            Reply = reply;
            ExpiresAt = expiresAt;
            Size = size;
        }

        /// <summary>缓存下来的短路响应（正文已缓冲，可直接复用）。</summary>
        internal AxiosShortCircuit Reply { get; }

        /// <summary>到期时刻（<see cref="PlatformCompat.TickCount64()"/> 口径，单调递增）。</summary>
        internal long ExpiresAt { get; }

        /// <summary>条目的近似尺寸（<see cref="SetCore"/> 写入时算好，摘除时按它退还给字节计量）。</summary>
        internal long Size { get; }
    }
}
