using System.Collections;
using System.Dynamic;

namespace AxiosNet;

/// <summary>dynamic 响应（<see cref="ResponseType.Dynamic"/>）的对象节点：支持 <c>data.name</c> / <c>data["name"]</c>，缺省成员返回 <c>null</c>，运行期可增删属性。</summary>
/// <remarks>
/// 同时实现 <see cref="IDictionary{TKey,TValue}"/>，可原样当 <c>Params</c> / 请求体发出，也会被 <c>System.Text.Json</c> 序列化成普通 JSON 对象。
/// 值映射：字符串/布尔原样，整数为 <see cref="long"/>，浮点为 <see cref="double"/>，JSON <c>null</c> 保持 <c>null</c>，数组为 <c>List&lt;object?&gt;</c>。
/// 读无锁、写串行；枚举取键快照、值实时读取，枚举期间被删除的键值为 <c>null</c>。动态成员优先于 CLR 成员。
/// </remarks>
public sealed partial class AxiosDynamic : IDynamicMetaObjectProvider, IDictionary<string, object?>
{
    /// <summary>写锁：写入串行化，读不加锁。</summary>
    private readonly object _gate = new();

    /// <summary>当前形状（不可变，同形状实例共享同一实例）。</summary>
    private Shape _shape = Shape.Empty;

    /// <summary>按槽位存值；扩容走整数组替换。</summary>
    private object?[] _values = Array.Empty<object?>();

    /// <summary>创建空对象：形状为空，首次赋值才建立形状缓存。</summary>
    public AxiosDynamic()
    {
    }

    /// <summary>按源字典浅拷贝创建（键序决定枚举顺序）。</summary>
    public AxiosDynamic(IDictionary<string, object?> source)
    {
        ArgumentNullException.ThrowIfNull(source);
        foreach (var pair in source)
        {
            this[pair.Key] = pair.Value;
        }
    }

    /// <summary>索引访问：键不存在返回 <c>null</c>；赋值对已存在的键改值、对不存在的键新增槽位。</summary>
    public object? this[string key]
    {
        get => GetValue(key);
        set => SetValue(key, value);
    }

    /// <summary>属性个数（按 JSON 字段计，不含 CLR 成员）。</summary>
    public int Count => Volatile.Read(ref _shape).Count;

    /// <summary>键集合（按插入顺序的快照）。</summary>
    public ICollection<string> Keys
    {
        get
        {
            var shape = Volatile.Read(ref _shape);
            var keys = new string[shape.Count];
            shape.Slots.Keys.CopyTo(keys, 0);
            return keys;
        }
    }

    /// <summary>值集合（按插入顺序的快照）。</summary>
    public ICollection<object?> Values
    {
        get
        {
            var shape = Volatile.Read(ref _shape);
            var values = Volatile.Read(ref _values);
            var snapshot = new object?[shape.Count];
            var index = 0;
            foreach (var slot in shape.Slots.Values)
            {
                snapshot[index++] = slot < values.Length ? values[slot] : null;
            }

            return snapshot;
        }
    }

    /// <summary>恒为 false（本类型支持增删）。</summary>
    public bool IsReadOnly => false;

    /// <summary>新增键；键已存在抛 <see cref="ArgumentException"/>（与 <see cref="Dictionary{TKey,TValue}"/> 一致）。</summary>
    public void Add(string key, object? value)
    {
        ArgumentNullException.ThrowIfNull(key);
        lock (_gate)
        {
            if (Volatile.Read(ref _shape).Slots.ContainsKey(key))
            {
                throw new ArgumentException($"键“{key}”已存在。", nameof(key));
            }

            SetValue(key, value);
        }
    }

    /// <summary>新增键值对。</summary>
    public void Add(KeyValuePair<string, object?> item) => Add(item.Key, item.Value);

    /// <summary>清空全部属性。</summary>
    public void Clear()
    {
        lock (_gate)
        {
            // 先换空 shape，再回收值数组。
            Volatile.Write(ref _shape, Shape.Empty);
            Volatile.Write(ref _values, Array.Empty<object?>());
        }
    }

    /// <summary>判断键值对是否完全一致（键存在且值相等）。</summary>
    public bool Contains(KeyValuePair<string, object?> item)
        => TryGetValue(item.Key, out var value) && EqualityComparer<object?>.Default.Equals(value, item.Value);

    /// <summary>键是否存在。</summary>
    public bool ContainsKey(string key) => Volatile.Read(ref _shape).Slots.ContainsKey(key);

    /// <summary>按枚举顺序拷贝键值对。</summary>
    /// <remarks>
    /// 先按 <see cref="ICollection{T}.CopyTo"/> 的约定校验目标区间（下标非负、装得下），
    /// 再写入；否则越界会变成 <see cref="IndexOutOfRangeException"/>，调用方按契约写的
    /// <c>catch (ArgumentException)</c> 接不住。
    /// </remarks>
    public void CopyTo(KeyValuePair<string, object?>[] array, int arrayIndex)
    {
        ArgumentNullException.ThrowIfNull(array);
        if (arrayIndex < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(arrayIndex), arrayIndex, "起始下标不能为负。");
        }

        var count = Count;
        if (arrayIndex > array.Length)
        {
            // 先于容量判定拦下：否则 array.Length - arrayIndex 为负，消息里会出现「实际只有 -1 个」这种负数容量。
            throw new ArgumentException(
                $"起始下标 {arrayIndex} 超出目标数组长度 {array.Length}。",
                nameof(arrayIndex));
        }

        if (array.Length - arrayIndex < count)
        {
            throw new ArgumentException(
                $"目标数组容量不足：从下标 {arrayIndex} 起需要 {count} 个元素，实际只有 {array.Length - arrayIndex} 个。",
                nameof(array));
        }

        foreach (var pair in this)
        {
            array[arrayIndex++] = pair;
        }
    }

    /// <summary>删除键；返回是否真的删掉了。槽位不复用，被删槽位永久作废。</summary>
    public bool Remove(string key)
    {
        lock (_gate)
        {
            var shape = Volatile.Read(ref _shape);
            if (!shape.Slots.TryGetValue(key, out var slot))
            {
                return false;
            }

            var values = Volatile.Read(ref _values);

            // 先撤销可见性，再断开值引用。
            Volatile.Write(ref _shape, shape.WithRemoved(key));

            if (slot < values.Length)
            {
                // 断开引用。
                Volatile.Write(ref values[slot], null);
            }

            return true;
        }
    }

    /// <summary>删除键值对。</summary>
    public bool Remove(KeyValuePair<string, object?> item) => Contains(item) && Remove(item.Key);

    /// <summary>取值；键不存在返回 false（不区分「不存在」与「值为 null」请用 <see cref="ContainsKey"/>）。</summary>
    public bool TryGetValue(string key, out object? value)
    {
        var shape = Volatile.Read(ref _shape);
        if (shape.Slots.TryGetValue(key, out var slot))
        {
            var values = Volatile.Read(ref _values);
            value = slot < values.Length ? values[slot] : null;
            return true;
        }

        value = null;
        return false;
    }

    /// <summary>按插入顺序枚举键值对：键集合是快照，值不是（枚举期间被删除的键值为 <c>null</c>）。</summary>
    public IEnumerator<KeyValuePair<string, object?>> GetEnumerator()
    {
        var shape = Volatile.Read(ref _shape);
        var values = Volatile.Read(ref _values);
        foreach (var pair in shape.Slots)
        {
            yield return new KeyValuePair<string, object?>(pair.Key, pair.Value < values.Length ? values[pair.Value] : null);
        }
    }

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    /// <summary>按名字取值；键不存在返回 <c>null</c>。</summary>
    private object? GetValue(string name)
    {
        var shape = Volatile.Read(ref _shape);
        if (!shape.Slots.TryGetValue(name, out var slot))
        {
            return null;
        }

        var values = Volatile.Read(ref _values);
        return slot < values.Length ? values[slot] : null;
    }

    /// <summary>改值或新增槽位；需在锁内操作。</summary>
    private void SetValue(string name, object? value)
    {
        lock (_gate)
        {
            var shape = Volatile.Read(ref _shape);
            if (shape.Slots.TryGetValue(name, out var existing))
            {
                // 值数组原地可写，写入走 Volatile。
                var current = Volatile.Read(ref _values);
                Volatile.Write(ref current[existing], value);
                return;
            }

            var next = shape.WithAdded(name);
            var slot = next.Slots[name];
            EnsureCapacity(next.NextSlot);

            var values = Volatile.Read(ref _values);
            Volatile.Write(ref values[slot], value);
            Volatile.Write(ref _shape, next); // 值先就位，再发布 shape。
        }
    }

    /// <summary>槽位数组按需扩容（至少 8，否则翻倍）。</summary>
    private void EnsureCapacity(int slots)
    {
        var values = Volatile.Read(ref _values);
        if (values.Length >= slots)
        {
            return;
        }

        var grown = new object?[Math.Max(slots, Math.Max(8, values.Length * 2))];
        Array.Copy(values, grown, values.Length);
        Volatile.Write(ref _values, grown);
    }

    /// <summary>形状：名字到槽位的映射 + 有界迁移缓存；不可变，同形状共享同一实例。</summary>
    private sealed class Shape
    {
        /// <summary>单个形状节点最多缓存多少个「加字段 / 减字段」迁移。</summary>
        private const int MaxTransitions = 256;

        // 空形状。
        internal static readonly Shape Empty = new(new Dictionary<string, int>(StringComparer.Ordinal), 0);

        /// <summary>名字 → 槽位；构造后不再修改（增删都换新实例）。</summary>
        internal readonly Dictionary<string, int> Slots;

        /// <summary>下一个可用槽位（只增不减，删除不复用旧槽）。</summary>
        internal readonly int NextSlot;

        /// <summary>迁移缓存；<c>null</c> 表示已停止缓存（派生出的形状也不再缓存）。</summary>
        private readonly Dictionary<string, Shape>? _added;
        private readonly Dictionary<string, Shape>? _removed;

        internal Shape(Dictionary<string, int> slots, int nextSlot, bool cacheable = true)
        {
            Slots = slots;
            NextSlot = nextSlot;

            if (cacheable)
            {
                _added = new Dictionary<string, Shape>(StringComparer.Ordinal);
                _removed = new Dictionary<string, Shape>(StringComparer.Ordinal);
            }
        }

        /// <summary>当前形状的字段数（槽位只增不减）。</summary>
        internal int Count => Slots.Count;

        /// <summary>迁移到「多一个键」的形状；同名字序列在全进程内复用同一个实例。</summary>
        internal Shape WithAdded(string name)
        {
            if (_added is null)
            {
                return DeriveAdded(name, cacheable: false);
            }

            lock (_added)
            {
                if (_added.TryGetValue(name, out var next))
                {
                    return next;
                }

                // 缓存已满：照常派生，结果不再登记。
                var cacheable = _added.Count < MaxTransitions;
                next = DeriveAdded(name, cacheable);
                if (cacheable)
                {
                    _added[name] = next;
                }

                return next;
            }
        }

        /// <summary>迁移到「少一个键」的形状；<see cref="NextSlot"/> 保持不变。</summary>
        internal Shape WithRemoved(string name)
        {
            if (_removed is null)
            {
                return DeriveRemoved(name, cacheable: false);
            }

            lock (_removed)
            {
                if (_removed.TryGetValue(name, out var next))
                {
                    return next;
                }

                var cacheable = _removed.Count < MaxTransitions;
                next = DeriveRemoved(name, cacheable);
                if (cacheable)
                {
                    _removed[name] = next;
                }

                return next;
            }
        }

        /// <summary>在现形状上加一个槽位派生新形状。</summary>
        private Shape DeriveAdded(string name, bool cacheable)
        {
            var slots = new Dictionary<string, int>(Slots, StringComparer.Ordinal) { [name] = NextSlot };
            return new Shape(slots, NextSlot + 1, cacheable);
        }

        /// <summary>从现形状里摘掉一个槽位派生新形状；槽位号不复用。</summary>
        private Shape DeriveRemoved(string name, bool cacheable)
        {
            var slots = new Dictionary<string, int>(Slots, StringComparer.Ordinal);
            slots.Remove(name);
            return new Shape(slots, NextSlot, cacheable);
        }
    }
}
