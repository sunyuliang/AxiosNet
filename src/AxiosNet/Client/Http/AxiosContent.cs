using System.Collections.Concurrent;
using AxiosNet.Serialization;

namespace AxiosNet;

/// <summary>
/// 请求体 / 响应体的内容格式入口，内置 JSON（默认）与 XML 两个实现。
/// </summary>
/// <remarks>
/// 选择优先级固定为三层：实例注册表（先按媒体类型、后表内默认项）→ 进程注册表（<see cref="Register"/> 按媒体类型，
/// <see cref="Default"/> 只做兜底）→ 内置 JSON。请求方向按 <see cref="AxiosConfig.ContentType"/> 查表，响应方向按响应的 <c>Content-Type</c> 查表。
/// <para>全局注册表是进程级的；按实例隔离请用 <see cref="AxiosConfig.SerializationSettings.BodySerializers"/>。</para>
/// </remarks>
public static class AxiosContent
{
    // 媒体类型 → 序列化器（进程级）。
    private static readonly ConcurrentDictionary<string, IContentSerializer> Registry = new(StringComparer.Ordinal);

    /// <summary>注册 / 取消注册的写锁：让条目表与条目计数按「计数先增、后删先减」的顺序更新。</summary>
    private static readonly object RegistryGate = new();

    /// <summary>注册表条目数：始终不小于表内实际条目数（写路径只在增删期间短暂多计），为 0 时可跳过扫描。</summary>
    private static int _registeredCount;

    // 进程级兜底序列化器；null = 未注入。
    private static IContentSerializer? _default;

    /// <summary>
    /// 进程级兜底序列化器。<c>null</c>（默认）= 不提供兜底；按媒体类型登记始终优先，默认项不会绕过它们。
    /// </summary>
    public static IContentSerializer? Default
    {
        get => Volatile.Read(ref _default);
        set => Volatile.Write(ref _default, value);
    }

    /// <summary>为某个媒体类型注册序列化器（自动模式使用）；键忽略大小写与参数，重复注册以最后一次为准。</summary>
    /// <exception cref="ArgumentNullException"><paramref name="serializer"/> 为 <c>null</c>。</exception>
    /// <exception cref="ArgumentException"><paramref name="mediaType"/> 为空。</exception>
    public static void Register(string mediaType, IContentSerializer serializer)
    {
        ArgumentNullException.ThrowIfNull(serializer);

        var key = MediaTypes.Normalize(mediaType)
            ?? throw new ArgumentException("媒体类型不能为空。", nameof(mediaType));

        // 写路径串行化；计数先于入表增加，读侧看到 0 时表内一定为空。
        lock (RegistryGate)
        {
            if (Registry.ContainsKey(key))
            {
                // 重复注册以最后一次为准：替换不增加条目数。
                Registry[key] = serializer;
                return;
            }

            Interlocked.Increment(ref _registeredCount);
            Registry[key] = serializer;
        }
    }

    /// <summary>取消某个媒体类型的注册（回到「未注册」，即回落内置 JSON）。</summary>
    /// <returns>是否确实删掉了一项。</returns>
    public static bool Unregister(string mediaType)
    {
        var key = MediaTypes.Normalize(mediaType);
        if (key is null)
        {
            return false;
        }

        // 与 Register 同一把锁：先摘条目、再减计数，期间计数只会多不会少。
        lock (RegistryGate)
        {
            if (!Registry.TryRemove(key, out _))
            {
                return false;
            }

            Interlocked.Decrement(ref _registeredCount);
            return true;
        }
    }

    /// <summary>取本次请求实际生效的序列化器：实例注册表（类型优先、默认项次之）→ 进程默认 → 内置 JSON。</summary>
    /// <param name="config">请求配置（读取单次/实例注入与实例注册表）。</param>
    /// <param name="mediaType">请求的 <see cref="AxiosConfig.ContentType"/> 或响应的 <c>Content-Type</c>。</param>
    internal static IContentSerializer Get(AxiosConfig config, string? mediaType)
    {
        var serialization = config.SerializationOrNull;

        return serialization?.BodySerializers?.Lookup(mediaType)
            ?? Lookup(mediaType)
            ?? Volatile.Read(ref _default)
            ?? SystemTextJsonSerializer.Instance;
    }

    /// <summary>全局注册表的查表：精确匹配 → 别名 → 结构化后缀回落；未注册返回 <c>null</c>。</summary>
    private static IContentSerializer? Lookup(string? mediaType)
        // 注册表为空时直接返回。
        => Volatile.Read(ref _registeredCount) == 0
            ? null
            : ContentSerializerRegistry.Lookup(Registry, mediaType);
}
