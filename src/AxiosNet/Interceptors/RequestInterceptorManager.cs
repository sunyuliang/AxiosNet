namespace AxiosNet.Interceptors;

/// <summary>一条请求拦截器：<c>Id</c> 用于 Eject，<c>OnRejected</c> 只兜自身 <c>OnFulfilled</c> 的异常。</summary>
/// <param name="Id">注册时分配的编号，Eject 按它定位；只增不复用。</param>
/// <param name="OnFulfilled">正常路径：拿到配置、改完再交回。</param>
/// <param name="OnRejected">补偿路径：只处理本拦截器 <c>OnFulfilled</c> 抛出的异常；null 表示不处理。</param>
internal sealed record RequestInterceptor(
    int Id,
    Func<AxiosConfig, Task<AxiosConfig>> OnFulfilled,
    Func<Exception, Task<AxiosConfig>>? OnRejected);

/// <summary>
/// 请求拦截器管理器，对应 axios.interceptors.request：按注册顺序的<b>逆序</b>执行（后注册的先执行）。
/// <see cref="RequestInterceptor.OnRejected"/> 只捕获同一拦截器自己的 <c>OnFulfilled</c> 异常，不捕获发送阶段的错误。
/// </summary>
public sealed class RequestInterceptorManager
{
    private readonly InterceptorStore<RequestInterceptor> _store = new();

    /// <summary>注册异步拦截器，返回拦截器 id（可用于 Eject）。</summary>
    public int Use(
        Func<AxiosConfig, Task<AxiosConfig>> onFulfilled,
        Func<Exception, Task<AxiosConfig>>? onRejected = null)
    {
        ArgumentNullException.ThrowIfNull(onFulfilled);
        return _store.Add(id => new RequestInterceptor(id, onFulfilled, onRejected));
    }

    /// <summary>注册同步拦截器（内部包成已完成任务）。</summary>
    public int Use(
        Func<AxiosConfig, AxiosConfig> onFulfilled,
        Func<Exception, AxiosConfig>? onRejected = null)
    {
        ArgumentNullException.ThrowIfNull(onFulfilled);
        return Use(config => Task.FromResult(onFulfilled(config)), onRejected is null ? null : ex => Task.FromResult(onRejected(ex)));
    }

    /// <summary>移除指定拦截器（对应 axios eject）。</summary>
    public bool Eject(int id) => _store.Remove(id, static item => item.Id);

    /// <summary>移除全部拦截器。</summary>
    public void Clear() => _store.Clear();

    /// <summary>当前拦截器数量。</summary>
    public int Count => _store.Count;

    /// <summary>快照并按 axios 规则逆序（后注册的先执行）；无变更时复用缓存。</summary>
    internal RequestInterceptor[] SnapshotReversed() => _store.Snapshot(reversed: true);
}
