using System.Collections;
using System.Runtime.InteropServices;
using AxiosNet.Internal.Headers;

namespace AxiosNet;

/// <summary>
/// 类似 axios 的 AxiosHeaders：大小写不敏感、同名覆盖（单值）、支持链式调用。
/// 头名必须是 RFC 7230 token，取值只允许 ASCII 且不允许 <c>CR</c> / <c>LF</c> 等控制字符（写入即校验）；读 / 删入口对 <c>null</c> 名称抛 <see cref="ArgumentNullException"/>。
/// </summary>
public sealed class AxiosHeaders : IEnumerable<KeyValuePair<string, string>>
{
    /// <summary>一个头条目（不可变）；<see cref="Meta"/> 是查找用的判别位。</summary>
    internal readonly struct Entry
    {
        internal readonly string Name;
        internal readonly string Value;
        internal readonly int Meta;

        internal Entry(string name, string value)
        {
            Name = name;
            Value = value;
            Meta = MetaOf(name);
        }

        /// <summary>判别位：首尾字符按 <b>ASCII 大写</b>折叠后打包；<paramref name="name"/> 不能为空。</summary>
        internal static int MetaOf(string name)
        {
            var length = name.Length;
            return (length << 16) | (Fold(name[0]) << 8) | Fold(name[length - 1]);
        }

        // 字符折叠成大写。
        private static int Fold(char c) => c is >= 'a' and <= 'z' ? c - ('a' - 'A') : c;
    }

    /// <summary>空数组单例。</summary>
    private static readonly Entry[] Empty = Array.Empty<Entry>();

    /// <summary>当前条目快照（整体替换发布）。</summary>
    private Entry[] _items;

    /// <summary>创建空集合。</summary>
    public AxiosHeaders() => _items = Empty;

    private AxiosHeaders(Entry[] items) => _items = items;

    /// <summary>按给定键值对创建集合（<c>null</c> 取值等价于删除）。</summary>
    public AxiosHeaders(IEnumerable<KeyValuePair<string, string>> headers)
    {
        ArgumentNullException.ThrowIfNull(headers);

        var capacity = headers is ICollection<KeyValuePair<string, string>> known ? known.Count : 4;
        var buffer = new List<Entry>(capacity);

        foreach (var kv in headers)
        {
            var name = ValidateName(kv.Key);

            if (kv.Value is null)
            {
                Remove(buffer, name);
                continue;
            }

            ValidateHeaderValue(name, kv.Value);
            Put(buffer, name, kv.Value);
        }

        _items = buffer.Count == 0 ? Empty : buffer.ToArray();
    }

    /// <summary>设置/覆盖请求头，返回当前对象以支持链式调用。<c>null</c> 取值等价于删除。</summary>
    /// <exception cref="ArgumentException">名称不是合法 HTTP token，或取值含控制字符。</exception>
    public AxiosHeaders Set(string name, string? value)
    {
        var key = ValidateName(name);

        // null 表示删除。
        if (value is null)
        {
            Delete(key);
            return this;
        }

        ValidateHeaderValue(key, value);
        Publish(key, value);
        return this;
    }

    /// <summary>批量合并请求头（逐条校验、逐条生效，第 k 条非法时前 k-1 条已写入）。</summary>
    public AxiosHeaders Set(IEnumerable<KeyValuePair<string, string?>> headers)
    {
        ArgumentNullException.ThrowIfNull(headers);

        // 先物化再应用：校验失败时已通过的前缀照常生效。
        var ops = new List<(string Name, string? Value)>(4);
        try
        {
            foreach (var kv in headers)
            {
                var name = ValidateName(kv.Key);

                // null 等价删除；其余校验取值。
                if (kv.Value is not null)
                {
                    ValidateHeaderValue(name, kv.Value);
                }

                ops.Add((name, kv.Value));
            }
        }
        catch
        {
            Apply(ops);
            throw;
        }

        Apply(ops);
        return this;
    }

    /// <summary>读取请求头（大小写不敏感，名称允许带首尾空白）。不存在返回 <c>null</c>。</summary>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> 为 <c>null</c>。</exception>
    public string? Get(string name)
    {
        ArgumentNullException.ThrowIfNull(name);

        var items = Volatile.Read(ref _items);
        var index = IndexOf(items, name);
        if (index >= 0)
        {
            return items[index].Value;
        }

        // 未命中时 Trim 重试一次。
        var trimmed = name.Trim();
        if (trimmed.Length == 0 || trimmed.Length == name.Length)
        {
            return null;
        }

        index = IndexOf(items, trimmed);
        return index >= 0 ? items[index].Value : null;
    }

    /// <summary>指定名称是否存在（大小写不敏感）。</summary>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> 为 <c>null</c>。</exception>
    public bool Has(string name)
    {
        ArgumentNullException.ThrowIfNull(name);

        var items = Volatile.Read(ref _items);
        if (IndexOf(items, name) >= 0)
        {
            return true;
        }

        var trimmed = name.Trim();
        return trimmed.Length != 0 && trimmed.Length != name.Length && IndexOf(items, trimmed) >= 0;
    }

    /// <summary>删除指定请求头，返回是否真的删掉了条目。</summary>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> 为 <c>null</c>。</exception>
    public bool Delete(string name)
    {
        ArgumentNullException.ThrowIfNull(name);

        var key = NormalizeName(name);
        if (key.Length == 0)
        {
            return false;
        }

        while (true)
        {
            var current = Volatile.Read(ref _items);
            var index = IndexOf(current, key);

            if (index < 0)
            {
                return false;
            }

            var next = new Entry[current.Length - 1];
            Array.Copy(current, next, index);
            Array.Copy(current, index + 1, next, index, current.Length - index - 1);

            if (ReferenceEquals(Interlocked.CompareExchange(ref _items, next, current), current))
            {
                return true;
            }
        }
    }

    /// <summary>清空：非空时发布空版本，已为空则直接返回。</summary>
    /// <remarks>用 <c>Volatile.Write</c> 盲写空单例；前提是数组永不就地修改。</remarks>
    public void Clear()
    {
        if (Volatile.Read(ref _items).Length == 0)
        {
            return;
        }

        Volatile.Write(ref _items, Empty);
    }

    /// <summary>按名称读写请求头（大小写不敏感）；赋 <c>null</c> 等价于删除。</summary>
    public string? this[string name]
    {
        get => Get(name);
        set => Set(name, value);
    }

    /// <summary>条目数，无锁读（数组长度）。</summary>
    public int Count => Volatile.Read(ref _items).Length;

    /// <summary>写时复制：不复制条目、不重新校验，新实例指向同一版数组。</summary>
    public AxiosHeaders Clone() => new(Volatile.Read(ref _items));

    /// <summary>用另一个 headers 覆盖合并当前对象（另一个对象优先）。</summary>
    internal void MergeFrom(AxiosHeaders? other)
    {
        if (other is null)
        {
            return;
        }

        var incoming = Volatile.Read(ref other._items);
        if (incoming.Length == 0)
        {
            return;
        }

        while (true)
        {
            var current = Volatile.Read(ref _items);

            if (IsUnchanged(current, incoming))
            {
                return;
            }

            var next = Merge(current, incoming);
            if (ReferenceEquals(Interlocked.CompareExchange(ref _items, next, current), current))
            {
                return;
            }
        }
    }

    /// <summary>当前版本数组的快照（零拷贝），调用方<b>不得修改</b>。</summary>
    internal Entry[] Snapshot() => Volatile.Read(ref _items);

    /// <summary>结构体枚举器：<c>foreach</c> 不装箱，进入枚举时取定快照。</summary>
    public Enumerator GetEnumerator() => new(Volatile.Read(ref _items));

    IEnumerator<KeyValuePair<string, string>> IEnumerable<KeyValuePair<string, string>>.GetEnumerator()
        => GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    /// <summary>只读结构体枚举器，基于 <see cref="Snapshot"/> 的数组。</summary>
    public struct Enumerator : IEnumerator<KeyValuePair<string, string>>
    {
        private readonly Entry[] _items;
        // 枚举游标：-1 表示首项之前。
        private int _index;

        internal Enumerator(Entry[] items)
        {
            _items = items;
            _index = -1;
        }

        /// <summary>当前条目（<see cref="MoveNext"/> 返回 <c>true</c> 后有效）。</summary>
        public KeyValuePair<string, string> Current => new(_items[_index].Name, _items[_index].Value);

        object IEnumerator.Current => Current;

        /// <summary>推进到下一项；越过数组末尾即结束（枚举的是进入枚举时的快照）。</summary>
        public bool MoveNext() => ++_index < _items.Length;

        /// <summary>回到首项之前（结构体枚举器可重复使用）。</summary>
        public void Reset() => _index = -1;

        /// <summary>无资源可释放（基于是不可变数组的快照）。</summary>
        public void Dispose()
        {
        }
    }

    /// <summary>单条写入：算出新数组后 CAS 发布；同值重设不发布。</summary>
    private void Publish(string name, string value)
    {
        while (true)
        {
            var current = Volatile.Read(ref _items);
            var index = IndexOf(current, name);

            if (index >= 0 && string.Equals(current[index].Value, value, StringComparison.Ordinal))
            {
                return;
            }

            var next = new Entry[index >= 0 ? current.Length : current.Length + 1];
            Array.Copy(current, next, current.Length);

            if (index >= 0)
            {
                next[index] = new Entry(name, value);
            }
            else
            {
                next[current.Length] = new Entry(name, value);
            }

            if (ReferenceEquals(Interlocked.CompareExchange(ref _items, next, current), current))
            {
                return;
            }
        }
    }

    /// <summary>批量应用：一次成型、只发布一次。</summary>
    private void Apply(List<(string Name, string? Value)> ops)
    {
        if (ops.Count == 0)
        {
            return;
        }

        while (true)
        {
            var current = Volatile.Read(ref _items);
            var next = ApplyOps(current, ops);

            // 无变化时 ApplyOps 原样返回 current。
            if (ReferenceEquals(next, current)
                || ReferenceEquals(Interlocked.CompareExchange(ref _items, next, current), current))
            {
                return;
            }
        }
    }

    // 批量写入：一次分配到位。
    private static Entry[] ApplyOps(Entry[] current, List<(string Name, string? Value)> ops)
    {
        var added = 0;
        var changed = false;
        for (var i = 0; i < ops.Count; i++)
        {
            var (name, value) = ops[i];
            var index = IndexOf(current, name);

            if (index < 0)
            {
                if (value is not null)
                {
                    added++;
                    changed = true;
                }

                continue;
            }

            if (!string.Equals(current[index].Value, value, StringComparison.Ordinal))
            {
                changed = true;
            }
        }

        if (!changed)
        {
            return current;
        }

        // 先按最终长度的上界一次分配，再逐条就地应用；只有真删掉了条目才裁成精确长度。
        var next = new Entry[current.Length + added];
        Array.Copy(current, next, current.Length);
        var count = current.Length;

        for (var i = 0; i < ops.Count; i++)
        {
            var (name, value) = ops[i];
            var index = IndexOf(next.AsSpan(0, count), name);
            if (value is null)
            {
                if (index < 0)
                {
                    continue;
                }

                Array.Copy(next, index + 1, next, index, count - index - 1);
                count--;
                continue;
            }

            if (index >= 0)
            {
                next[index] = new Entry(name, value);
            }
            else
            {
                next[count++] = new Entry(name, value);
            }
        }

        if (count == 0)
        {
            return Empty;
        }

        if (count == next.Length)
        {
            return next;
        }

        var trimmed = new Entry[count];
        Array.Copy(next, trimmed, count);
        return trimmed;
    }

    /// <summary>当前版本是否已经等于「并入 <paramref name="incoming"/> 之后」的结果（用于免发布）。</summary>
    private static bool IsUnchanged(Entry[] current, Entry[] incoming)
    {
        for (var i = 0; i < incoming.Length; i++)
        {
            var index = IndexOf(current, incoming[i].Name);
            if (index < 0 || !string.Equals(current[index].Value, incoming[i].Value, StringComparison.Ordinal))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>把 <paramref name="incoming"/> 覆盖合并进 <paramref name="current"/>，产出一版新数组。</summary>
    /// <remarks>
    /// 一次分配到位：先数要新增几条，按最终长度分配后先拷 <paramref name="current"/>，再逐条写入 <paramref name="incoming"/>。
    /// 同名覆盖在原位置、新名按 <paramref name="incoming"/> 的顺序追加到尾部。
    /// </remarks>
    private static Entry[] Merge(Entry[] current, Entry[] incoming)
    {
        // 先数：current 里没有、incoming 前面也没出现过的名字才占新槽位。
        var added = 0;
        for (var i = 0; i < incoming.Length; i++)
        {
            if (IndexOf(current, incoming[i].Name) < 0
                && IndexOf(incoming.AsSpan(0, i), incoming[i].Name) < 0)
            {
                added++;
            }
        }

        var merged = new Entry[current.Length + added];
        Array.Copy(current, merged, current.Length);

        // 新名从已占用槽位往后追加。
        var written = current.Length;
        for (var i = 0; i < incoming.Length; i++)
        {
            var index = IndexOf(merged.AsSpan(0, written), incoming[i].Name);
            if (index >= 0)
            {
                merged[index] = incoming[i];
                continue;
            }

            merged[written] = incoming[i];
            written++;
        }

        return merged;
    }

    /// <summary>写入（覆盖同名、否则追加）。</summary>
    private static void Put(List<Entry> items, string name, string value)
    {
        var index = IndexOf(items, name);
        if (index >= 0)
        {
            items[index] = new Entry(name, value);
            return;
        }

        items.Add(new Entry(name, value));
    }

    // 在副本上按键删项。
    private static void Remove(List<Entry> items, string name)
    {
        var index = IndexOf(items, name);
        if (index >= 0)
        {
            items.RemoveAt(index);
        }
    }

    // 先比折叠后的判别位再比字符。
    private static int IndexOf(ReadOnlySpan<Entry> items, string name)
    {
        if (name.Length == 0)
        {
            return -1;
        }

        var meta = Entry.MetaOf(name);
        for (var i = 0; i < items.Length; i++)
        {
            if (items[i].Meta == meta && string.Equals(items[i].Name, name, StringComparison.OrdinalIgnoreCase))
            {
                return i;
            }
        }

        return -1;
    }

    // net6+ 用 CollectionsMarshal 直接看 List 底层数组；netstandard2.0 按索引读。
    private static int IndexOf(List<Entry> items, string name)
    {
#if NETSTANDARD2_0
        if (name.Length == 0)
        {
            return -1;
        }

        var meta = Entry.MetaOf(name);
        for (var i = 0; i < items.Count; i++)
        {
            if (items[i].Meta == meta && string.Equals(items[i].Name, name, StringComparison.OrdinalIgnoreCase))
            {
                return i;
            }
        }

        return -1;
#else
        return IndexOf(CollectionsMarshal.AsSpan(items), name);
#endif
    }

    // 头名只去首尾空白，中间的交给 ValidateName 判非法。
    private static string NormalizeName(string name) => name.Trim();

    /// <summary>写入前的名称校验：RFC 7230 token（RFC 9110 §5.1 同），返回去首尾空白后的名称。</summary>
    /// <exception cref="ArgumentException">名称为空、含控制字符或非 token 字符。</exception>
    internal static string ValidateName(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new ArgumentException("The value cannot be an empty string or composed entirely of whitespace.", nameof(name));
        }

        // 先按原始串拒绝控制字符（含 CR/LF），再 Trim。
        foreach (var c in name)
        {
            if (c < 0x20 || c == 0x7F)
            {
                throw new ArgumentException($"非法 HTTP 请求头名称（含控制字符）：'{Escape(name)}'。", nameof(name));
            }
        }

        var trimmed = name.Trim();
        foreach (var c in trimmed)
        {
            if (!HttpTokens.IsChar(c))
            {
                throw new ArgumentException($"非法 HTTP 请求头名称 '{name}'：只允许 RFC 7230 token 字符（字母/数字与 !#$%&'*+-.^_`|~），" + "不允许空格、冒号或控制字符。", nameof(name));
            }
        }

        return trimmed;
    }

    /// <summary>把控制字符转义成可见形式，便于错误信息与日志排查。</summary>
    private static string Escape(string value)
    {
        var builder = new StringBuilder(value.Length);
        foreach (var c in value)
        {
            if (c < 0x20 || c == 0x7F)
            {
                builder.Append("\\u").Append(((int)c).ToString("X4"));
            }
            else
            {
                builder.Append(c);
            }
        }

        return builder.ToString();
    }

    /// <summary>请求头取值的写入校验：拒绝 <b>C0 控制字符</b>（HTAB 除外）、DEL 与非 ASCII 字符。</summary>
    /// <remarks>
    /// 控制字符挡的是 CR/LF 注入（CWE-113）；非 ASCII 是 .NET 传输层的硬约束（头值只接受 ASCII），
    /// 写入时就拒绝，才不会等到发送阶段变成一条 <c>ERR_NETWORK</c> 把本地配置错误伪装成网络故障。
    /// </remarks>
    /// <exception cref="ArgumentException">值里含被禁字符。</exception>
    internal static void ValidateHeaderValue(string name, string value)
    {
        foreach (var c in value)
        {
            if (c == '\t')
            {
                continue;
            }

            if (c < 0x20 || c == 0x7F)
            {
                throw new ArgumentException($"非法 HTTP 请求头取值（头 '{name}'）：不允许包含控制字符（这里是 U+{(int)c:X4}）。" + "CR / LF 会被当成头部分隔符，等于允许调用方追加任意头或请求体；" + "如果这是来自外部的数据，请先剔除控制字符——否则可能被用于注入额外的请求头或请求体。", "value");
            }

            if (c > 0x7E)
            {
                throw new ArgumentException(
                    $"非法 HTTP 请求头取值（头 '{name}'）：不允许非 ASCII 字符（这里是 U+{(int)c:X4}）："
                    + "HTTP 头值在线上只能是 ASCII，传输层会拒绝整条请求。"
                    + "中文 / 表情等内容请按 RFC 2047（encoded-word）或 RFC 5987（filename*=）自行编码后再放入头，或改放正文。",
                    "value");
            }
        }
    }

    /// <summary>把响应头落进缓存前的取值校验：只挡 C0 控制字符与 DEL。</summary>
    /// <remarks>响应头不是请求头：非 ASCII 不在这里拦，否则缓存会静默丢掉响应里本来合法的头。</remarks>
    /// <exception cref="ArgumentException">值里含控制字符。</exception>
    internal static void ValidateStorableHeaderValue(string name, string value)
    {
        foreach (var c in value)
        {
            if (c == '\t')
            {
                continue;
            }

            if (c < 0x20 || c == 0x7F)
            {
                throw new ArgumentException($"非法响应头取值（头 '{name}'）：不允许包含控制字符（这里是 U+{(int)c:X4}）。", "value");
            }
        }
    }
}
