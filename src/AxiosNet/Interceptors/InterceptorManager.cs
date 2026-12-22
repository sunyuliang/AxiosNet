namespace AxiosNet.Interceptors;

/// <summary>
/// 拦截器清单的公共实现：注册 / 弹出 / 清空都改同一份 <see cref="List{T}"/>，
/// 并让快照缓存失效；读路径稳态零锁，重建在锁内复查一次。
/// </summary>
/// <typeparam name="TInterceptor">拦截器记录类型。</typeparam>
/// <remarks>
/// 两个具体管理器只在「快照是否逆序」上不同（见 <see cref="Snapshot"/>），
/// 其余语义完全一致，因此共用这一份实现，避免 <c>Eject</c> / <c>Clear</c> 的失效纪律分两处维护。
/// 用组合而非继承：具体管理器是 public、拦截器记录是 internal，继承会撞可访问性不一致。
/// </remarks>
internal sealed class InterceptorStore<TInterceptor>
    where TInterceptor : class
{
    private readonly List<TInterceptor> _interceptors = new();

    // 单调递增的拦截器编号（Eject 用），只增不复用。
    private int _nextId;

    // 快照缓存（快照数组与方向作为一个整体发布）：注册 / 弹出 / 清空时失效。
    private CachedSnapshot? _snapshot;

    /// <summary>一份不可变快照：数组与方向绑定在一起，读侧不会拿到「新数组配旧方向」。</summary>
    private sealed class CachedSnapshot
    {
        internal CachedSnapshot(TInterceptor[] items, bool reversed)
        {
            Items = items;
            Reversed = reversed;
        }

        internal TInterceptor[] Items { get; }

        internal bool Reversed { get; }
    }

    /// <summary>注册一条拦截器，返回它分配的编号。</summary>
    /// <param name="create">按编号构造拦截器记录。</param>
    internal int Add(Func<int, TInterceptor> create)
    {
        lock (_interceptors)
        {
            var id = ++_nextId;
            _interceptors.Add(create(id));
            Volatile.Write(ref _snapshot, null);
            return id;
        }
    }

    /// <summary>按编号移除拦截器。</summary>
    /// <param name="id">注册时分配的编号。</param>
    /// <param name="idOf">取某条拦截器的编号。</param>
    internal bool Remove(int id, Func<TInterceptor, int> idOf)
    {
        lock (_interceptors)
        {
            var removed = _interceptors.RemoveAll(item => idOf(item) == id) > 0;
            if (removed)
            {
                Volatile.Write(ref _snapshot, null);
            }

            return removed;
        }
    }

    /// <summary>移除全部拦截器。</summary>
    internal void Clear()
    {
        lock (_interceptors)
        {
            _interceptors.Clear();
            Volatile.Write(ref _snapshot, null);
        }
    }

    /// <summary>当前拦截器数量。</summary>
    internal int Count
    {
        get
        {
            lock (_interceptors)
            {
                return _interceptors.Count;
            }
        }
    }

    /// <summary>取不可变快照：注册顺序；稳态零锁，重建在锁内复查一次。</summary>
    internal TInterceptor[] Snapshot() => GetOrBuild(reversed: false);

    /// <summary>取不可变快照：后注册的先执行；稳态零锁，重建在锁内复查一次。</summary>
    internal TInterceptor[] SnapshotReversed() => GetOrBuild(reversed: true);

    /// <summary>按方向取快照：缓存命中且方向一致才复用，方向不同就重建。</summary>
    /// <param name="reversed">是否逆序。</param>
    private TInterceptor[] GetOrBuild(bool reversed)
    {
        // 稳态零锁：快照是不可变数组；数组与方向同属一个引用，一次读即可配对。
        var snapshot = Volatile.Read(ref _snapshot);
        if (snapshot is not null && snapshot.Reversed == reversed)
        {
            return snapshot.Items;
        }

        lock (_interceptors)
        {
            // 锁内复查：多条线程同时排队时只重建一次。
            snapshot = Volatile.Read(ref _snapshot);
            if (snapshot is not null && snapshot.Reversed == reversed)
            {
                return snapshot.Items;
            }

            var items = _interceptors.ToArray();
            if (reversed)
            {
                Array.Reverse(items);
            }

            Volatile.Write(ref _snapshot, new CachedSnapshot(items, reversed));
            return items;
        }
    }
}
