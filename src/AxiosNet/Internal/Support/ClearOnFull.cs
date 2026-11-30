using System.Collections.Concurrent;

namespace AxiosNet.Internal.Support;

/// <summary>「满了就整表清空」的缓存淘汰策略：未命中写入前调用，超过阈值时清空整表。</summary>
/// <remarks>
/// <see cref="ConcurrentDictionary{TKey,TValue}.Count"/> 要取全部桶锁，因此只允许在未命中路径调用一次，
/// 命中路径不得调用。用自维护计数的缓存（如 <c>BoundedCache</c>）刻意不并入这里，避免把它的零锁读换成全桶锁。
/// </remarks>
internal static class ClearOnFull
{
    /// <summary>达到阈值就清空整表。</summary>
    /// <typeparam name="TKey">缓存键类型。</typeparam>
    /// <typeparam name="TValue">缓存值类型。</typeparam>
    /// <param name="cache">要检查的缓存。</param>
    /// <param name="threshold">条目数阈值。</param>
    public static void Check<TKey, TValue>(ConcurrentDictionary<TKey, TValue> cache, int threshold)
        where TKey : notnull
    {
        if (cache.Count >= threshold)
        {
            cache.Clear();
        }
    }
}
