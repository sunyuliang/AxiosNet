using System.Collections;
using AxiosNet.Metadata;

namespace AxiosNet.Internal.Serialization;

/// <summary>对象图展平的集合展开形态。</summary>
internal enum ObjectGraphElements
{
    /// <summary>策略已自行处理（写出或无需输出），遍历器不再展开。</summary>
    Handled = 0,

    /// <summary>逐元素展开，元素名由 <see cref="IObjectGraphPolicy{TSelf}.ArrayItemName"/> 决定。</summary>
    Elements = 1,

    /// <summary>逐元素展开，元素沿用父名（同名重复展开）。</summary>
    SameNameElements = 2
}

/// <summary>对象图展平的节点上下文：成员级格式化与 multipart 部件覆盖，随递归下传。</summary>
internal struct FlattenEntry
{
    /// <summary>成员级 <c>[Format]</c>（或 <c>FormData.Formats</c> 覆盖）；<c>null</c> 走通道默认规则。</summary>
    public ValueFormat? Format;

    /// <summary>multipart 部件覆盖（<c>FormData.Overrides</c>）；其它通道恒为默认值。</summary>
    public FormPartOverride PartOverride;
}

/// <summary>对象图展平的通道策略：遍历器负责判空 / 判环 / 结构分派，策略只决定命名、叶子、文件与集合怎么写。</summary>
/// <typeparam name="TSelf">策略自身的结构体类型（按 <c>ref</c> 传递）。</typeparam>
internal interface IObjectGraphPolicy<TSelf>
    where TSelf : struct, IObjectGraphPolicy<TSelf>
{
    /// <summary>是否跳过被 <see cref="ShapeMember.Ignored"/> 标记的 POCO 成员（表单 / multipart 跳过，查询串展开）。</summary>
    bool SkipIgnoredMembers { get; }

    /// <summary>把字典键拼成子名。</summary>
    /// <param name="prefix">当前节点的键名；根节点为 <c>null</c>。</param>
    /// <param name="key">字典键。</param>
    string KeyName(string? prefix, string key);

    /// <summary>把 POCO 成员拼成子名。</summary>
    /// <param name="prefix">当前节点的键名；根节点为 <c>null</c>。</param>
    /// <param name="member">对象形状里的成员。</param>
    string MemberName(string? prefix, in ShapeMember member);

    /// <summary>集合元素的名字（<paramref name="index"/> 只在根集合使用）。</summary>
    /// <param name="prefix">集合自身的键名；根集合为 <c>null</c>。</param>
    /// <param name="index">元素序号。</param>
    string? ArrayItemName(string? prefix, int index);

    /// <summary>字典条目进入子节点前调整上下文（<c>FormData</c> 的覆盖与格式）；无特殊规则的通道留空。</summary>
    /// <param name="dictionary">当前字典值。</param>
    /// <param name="key">当前条目键。</param>
    /// <param name="entry">待调整的节点上下文。</param>
    void PrepareDictionaryEntry(object dictionary, string key, ref FlattenEntry entry);

    /// <summary>处理特殊值（文件类 / <c>JsonElement</c> / 已定型文本）；返回 <c>true</c> 表示已处理或已抛出。</summary>
    /// <param name="name">当前节点的键名；根节点为 <c>null</c>。</param>
    /// <param name="value">待处理的值（非 <c>null</c>）。</param>
    /// <param name="entry">节点上下文。</param>
    bool TryWriteSpecial(string? name, object value, in FlattenEntry entry);

    /// <summary>写出叶子（字符串 / 标量 / 二进制）。</summary>
    /// <param name="name">当前节点的键名；根节点为 <c>null</c>。</param>
    /// <param name="value">叶子的值（非 <c>null</c>）。</param>
    /// <param name="entry">节点上下文。</param>
    void WriteLeaf(string? name, object value, in FlattenEntry entry);

    /// <summary>处理集合：<see cref="ObjectGraphElements.Handled"/> 表示不再展开，<paramref name="replacement"/> 非空时用它替换原集合重放。</summary>
    /// <param name="prefix">集合自身的键名；根集合为 <c>null</c>。</param>
    /// <param name="values">集合值。</param>
    /// <param name="entry">节点上下文。</param>
    /// <param name="replacement">已物化的替换集合；<c>null</c> 表示继续用原集合。</param>
    ObjectGraphElements HandleEnumerable(string? prefix, IEnumerable values, in FlattenEntry entry, out List<object?>? replacement);
}

/// <summary>对象图展平的统一遍历：判空、判环、字典 / 集合 / POCO 下钻只此一份，通道差异全部交给策略。</summary>
internal static class ObjectGraphFlattener
{
    /// <summary>按值的运行时形态展平一个节点；子节点递归同一策略。</summary>
    /// <typeparam name="TPolicy">通道策略（结构体）。</typeparam>
    /// <param name="prefix">当前节点的键名；根节点为 <c>null</c>。</param>
    /// <param name="value">待展平的值。</param>
    /// <param name="entry">当前节点的格式化与部件覆盖上下文。</param>
    /// <param name="path">祖先链（判环用）。</param>
    /// <param name="policy">通道策略。</param>
    public static void Flatten<TPolicy>(
        string? prefix,
        object? value,
        in FlattenEntry entry,
        ref ObjectPath path,
        ref TPolicy policy)
        where TPolicy : struct, IObjectGraphPolicy<TPolicy>
    {
        if (value is null)
        {
            return;
        }

        if (policy.TryWriteSpecial(prefix, value, in entry))
        {
            return;
        }

        if (ObjectGraphDictionaries.TryCreate(value, out var dictionary))
        {
            path.Enter(value);
            try
            {
                while (dictionary.MoveNext(out var key, out var item))
                {
                    var next = entry;
                    policy.PrepareDictionaryEntry(value, key, ref next);
                    Flatten(policy.KeyName(prefix, key), item, in next, ref path, ref policy);
                }
            }
            finally
            {
                try
                {
                    dictionary.Dispose();
                }
                finally
                {
                    path.Exit(value);
                }
            }

            return;
        }

        var type = value.GetType();
        if (ScalarTypes.IsScalarType(type) || ScalarTypes.IsBinaryType(type))
        {
            policy.WriteLeaf(prefix, value, in entry);
            return;
        }

        if (value is IEnumerable enumerable)
        {
            var shape = policy.HandleEnumerable(prefix, enumerable, in entry, out var replacement);
            if (shape == ObjectGraphElements.Handled)
            {
                return;
            }

            path.Enter(value);
            try
            {
                if (replacement is not null)
                {
                    for (var index = 0; index < replacement.Count; index++)
                    {
                        Flatten(ItemName(prefix, index, shape, ref policy), replacement[index], in entry, ref path, ref policy);
                    }
                }
                else
                {
                    var index = 0;
                    foreach (var item in enumerable)
                    {
                        Flatten(ItemName(prefix, index, shape, ref policy), item, in entry, ref path, ref policy);
                        index++;
                    }
                }
            }
            finally
            {
                path.Exit(value);
            }

            return;
        }

        // 嵌套 POCO：成员清单来自对象形状；成员级格式化随上下文下传，部件覆盖重置。
        path.Enter(value);
        try
        {
            var shape = ShapeCache.Get(type, prefix);
            foreach (var member in shape.Members)
            {
                if (policy.SkipIgnoredMembers && member.Ignored)
                {
                    continue;
                }

                var next = new FlattenEntry { Format = member.Format };
                Flatten(policy.MemberName(prefix, in member), member.GetValue(value), in next, ref path, ref policy);
            }
        }
        finally
        {
            path.Exit(value);
        }
    }

    /// <summary>取当前元素的键名：同名展开沿用父名，其余走策略的数组命名。</summary>
    private static string? ItemName<TPolicy>(string? prefix, int index, ObjectGraphElements shape, ref TPolicy policy)
        where TPolicy : struct, IObjectGraphPolicy<TPolicy>
        => shape == ObjectGraphElements.SameNameElements ? prefix : policy.ArrayItemName(prefix, index);
}

/// <summary>对象图展平的字典枚举器：四类字典形态（泛型 / 只读 / 非泛型 / 自定义可枚举字典）统一成键值对序列。</summary>
internal struct ObjectGraphDictionaries : IDisposable
{
    /// <summary>按值到键值对序列的枚举器（泛型字典 / 只读字典 / 自定义字典共用）。</summary>
    private IEnumerator<KeyValuePair<string, object?>>? _pairs;

    /// <summary>非泛型 <see cref="IDictionary"/> 的枚举器。</summary>
    private IDictionaryEnumerator? _entries;

    /// <summary>尝试把值包装成字典枚举器；不是字典时返回 <c>false</c>。</summary>
    /// <param name="value">待判定的值（非 <c>null</c>）。</param>
    /// <param name="dictionary">包装好的枚举器。</param>
    public static bool TryCreate(object value, out ObjectGraphDictionaries dictionary)
    {
        if (value is IDictionary<string, object?> generic)
        {
            dictionary = new ObjectGraphDictionaries { _pairs = generic.GetEnumerator() };
            return true;
        }

        if (value is IReadOnlyDictionary<string, object?> readOnly)
        {
            dictionary = new ObjectGraphDictionaries { _pairs = readOnly.GetEnumerator() };
            return true;
        }

        if (value is IDictionary nonGeneric)
        {
            dictionary = new ObjectGraphDictionaries { _entries = nonGeneric.GetEnumerator() };
            return true;
        }

        // 字符串与 byte[] 虽然实现 IEnumerable，但按叶子处理，不参与字典识别。
        if (value is not string and not byte[] and IEnumerable custom && QueryMap.CanEnumerate(custom))
        {
            dictionary = new ObjectGraphDictionaries { _pairs = QueryMap.Enumerate(custom).GetEnumerator() };
            return true;
        }

        dictionary = default;
        return false;
    }

    /// <summary>移到下一对键值；非泛型字典的 <c>null</c> 键跳过。</summary>
    /// <param name="key">当前键（字符串）。</param>
    /// <param name="item">当前值。</param>
    public bool MoveNext(out string key, out object? item)
    {
        var pairs = _pairs;
        if (pairs is not null)
        {
            if (pairs.MoveNext())
            {
                var current = pairs.Current;
                key = current.Key;
                item = current.Value;
                return true;
            }

            key = string.Empty;
            item = null;
            return false;
        }

        var entries = _entries!;
        while (entries.MoveNext())
        {
            var entry = entries.Entry;

            // 非泛型字典允许 null 键：与查询参数 / 表单的空键跳过口径一致。
            if (entry.Key is null)
            {
                continue;
            }

            key = entry.Key.ToString() ?? string.Empty;
            item = entry.Value;
            return true;
        }

        key = string.Empty;
        item = null;
        return false;
    }

    /// <summary>归还枚举器占用的资源（枚举器持有的是共享状态，不释放数据本身）。</summary>
    public void Dispose()
    {
        _pairs?.Dispose();
        if (_entries is IDisposable disposable)
        {
            disposable.Dispose();
        }
    }
}
