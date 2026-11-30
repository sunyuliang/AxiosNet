namespace AxiosNet.Interceptors;

/// <summary>一条响应拦截器：<c>Id</c> 用于 Eject，<c>OnRejected</c> 兜的是内层链（更靠近真正发请求的那一步）抛出的异常。</summary>
/// <remarks>
/// 拦截器按注册顺序套在末端调用外面（见 <c>AxiosClient.Interceptors.cs</c> 的 <c>WrapWithInterceptors</c>）：
/// 每次调用先 <c>await previous()</c>，抛错才交给本拦截器的 <c>OnRejected</c>。因此
/// <c>OnRejected</c> 不兜自身 <c>OnFulfilled</c> 的异常——那是在 <c>previous()</c> 成功返回之后才抛的，
/// 会交给更外层拦截器的 <c>OnRejected</c>，或在没有外层时原样漏给调用方。
/// </remarks>
/// <param name="Id">注册时分配的编号，Eject 按它定位；只增不复用。</param>
/// <param name="OnFulfilled">正常路径：拿到响应、改完再交回。</param>
/// <param name="OnRejected">补偿路径：处理内层链（<c>previous()</c>）抛出的异常；null 表示不处理。</param>
internal sealed record ResponseInterceptor(
    int Id,
    Func<AxiosResponse, Task<AxiosResponse>> OnFulfilled,
    Func<Exception, Task<AxiosResponse>>? OnRejected);

/// <summary>
/// 响应拦截器管理器，对应 axios.interceptors.response，按注册顺序执行。
/// </summary>
public sealed class ResponseInterceptorManager
{
    private readonly InterceptorStore<ResponseInterceptor> _store = new();

    /// <summary>注册异步拦截器，返回拦截器 id（可用于 Eject）。</summary>
    public int Use(
        Func<AxiosResponse, Task<AxiosResponse>> onFulfilled,
        Func<Exception, Task<AxiosResponse>>? onRejected = null)
    {
        ArgumentNullException.ThrowIfNull(onFulfilled);
        return _store.Add(id => new ResponseInterceptor(id, onFulfilled, onRejected));
    }

    /// <summary>注册同步拦截器（内部包成已完成任务）。</summary>
    public int Use(
        Func<AxiosResponse, AxiosResponse> onFulfilled,
        Func<Exception, AxiosResponse>? onRejected = null)
    {
        ArgumentNullException.ThrowIfNull(onFulfilled);
        return Use(response => Task.FromResult(onFulfilled(response)), onRejected is null ? null : ex => Task.FromResult(onRejected(ex)));
    }

    /// <summary>移除指定拦截器（对应 axios eject）。</summary>
    public bool Eject(int id) => _store.Remove(id, static item => item.Id);

    /// <summary>移除全部拦截器。</summary>
    public void Clear() => _store.Clear();

    /// <summary>当前拦截器数量。</summary>
    public int Count => _store.Count;

    /// <summary>取不可变快照：稳态无锁，重建在锁内复查一次。</summary>
    internal ResponseInterceptor[] Snapshot() => _store.Snapshot(reversed: false);
}
