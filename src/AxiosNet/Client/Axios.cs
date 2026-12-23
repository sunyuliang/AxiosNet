using AxiosNet.Interceptors;
using AxiosNet.Internal;
using AxiosNet.Pipeline;
using AxiosNet.Pooling;

namespace AxiosNet;

/// <summary>
/// 静态门面，对应 JS 全局 <c>axios</c>：<c>Axios.GetAsync(...)</c> 等同 <c>axios.get(...)</c>，
/// <c>Axios.Create(...)</c> 等同 <c>axios.create(...)</c>。
/// </summary>
public static class Axios
{
    // 默认实例的懒创建锁。
    private static readonly object DefaultClientLock = new();
    // 进程级默认实例；Dispose 后置回 null。
    private static AxiosClient? _defaultClient;

    /// <summary>全局默认实例（对应 axios.defaults / axios.interceptors 所在实例）。</summary>
    public static AxiosClient DefaultClient
    {
        get
        {
            var client = Volatile.Read(ref _defaultClient);
            if (client is not null)
            {
                return client;
            }

            lock (DefaultClientLock)
            {
                return _defaultClient ??= new AxiosClient();
            }
        }
    }

    /// <summary>
    /// 重置全局默认实例：释放当前实例，下次访问 <see cref="DefaultClient"/> 时按全新配置重建。
    /// </summary>
    /// <remarks>
    /// 在途请求不受影响，资源等最后一个请求结束再释放；重置后新请求走新实例。
    /// 释放过的实例对所有请求恒抛 <c>ERR_CANCELED</c>。
    /// </remarks>
    public static void Reset()
    {
        AxiosClient? previous;
        lock (DefaultClientLock)
        {
            previous = _defaultClient;
            _defaultClient = null;
        }

        previous?.Dispose();
    }

    /// <summary>
    /// 预热全局默认实例：静态首用与 <see cref="AxiosConfig.BaseAddress"/> 所属 origin 的池节点提前建好，
    /// 不建立任何 TCP 连接。对应 <see cref="AxiosClient.Warmup"/>，返回本次是否真的做了预热。
    /// </summary>
    /// <remarks>预热标记记在默认实例上：重复调用返回 <c>false</c>，<see cref="Reset"/> 后需重新预热。</remarks>
    public static bool Warmup() => DefaultClient.Warmup();

    /// <summary>对应 axios.defaults。</summary>
    public static AxiosConfig Defaults => DefaultClient.Defaults;

    /// <summary>对应 axios.interceptors。</summary>
    public static AxiosInterceptors Interceptors => DefaultClient.Interceptors;

    /// <summary>
    /// 对应 axios.create(config)。注入 <paramref name="handler"/> 时不使用连接池，它与
    /// <paramref name="pool"/> / <paramref name="poolOptions"/> 互斥（同时传入抛 <c>ERR_BAD_OPTION_VALUE</c>）。
    /// <paramref name="pipeline"/> 为 <c>null</c> 时用 <see cref="AxiosAttemptPipeline.Default"/>。
    /// </summary>
    public static AxiosClient Create(
        AxiosConfig? defaults = null,
        AxiosClientOptions? options = null,
        HttpConnectionPool? pool = null,
        ConnectionPoolOptions? poolOptions = null,
        HttpMessageHandler? handler = null,
        bool disposeHandler = true,
        AxiosAttemptPipeline? pipeline = null)
        => new(defaults, options: options, pool: pool, poolOptions: poolOptions, handler: handler, disposeHandler: disposeHandler, pipeline: pipeline);

    /// <summary>对应 axios.create(config)，用 Action 配置默认项；<paramref name="pipeline"/> 为 <c>null</c> 时用 <see cref="AxiosAttemptPipeline.Default"/>。</summary>
    public static AxiosClient Create(
        Action<AxiosConfig> configureDefaults,
        AxiosClientOptions? options = null,
        HttpConnectionPool? pool = null,
        ConnectionPoolOptions? poolOptions = null,
        HttpMessageHandler? handler = null,
        bool disposeHandler = true,
        AxiosAttemptPipeline? pipeline = null)
    {
        ArgumentNullException.ThrowIfNull(configureDefaults);
        var config = new AxiosConfig();
        configureDefaults(config);
        return new AxiosClient(config, options: options, pool: pool, poolOptions: poolOptions, handler: handler, disposeHandler: disposeHandler, pipeline: pipeline);
    }

    /// <summary>
    /// 对应 axios.create({ baseURL })：用基地址创建实例，可选再配置默认项。
    /// 相对 URL 会与 <paramref name="baseAddress"/> 合并；绝对 URL 直接覆盖。
    /// </summary>
    public static AxiosClient Create(
        string baseAddress,
        Action<AxiosConfig>? configureDefaults = null,
        AxiosClientOptions? options = null,
        HttpConnectionPool? pool = null,
        ConnectionPoolOptions? poolOptions = null,
        HttpMessageHandler? handler = null,
        bool disposeHandler = true,
        AxiosAttemptPipeline? pipeline = null)
    {
        if (string.IsNullOrWhiteSpace(baseAddress))
        {
            throw new ArgumentException("baseAddress 不能为空白。", nameof(baseAddress));
        }

        var config = new AxiosConfig { BaseAddress = baseAddress };
        configureDefaults?.Invoke(config);
        return new AxiosClient(config, options: options, pool: pool, poolOptions: poolOptions, handler: handler, disposeHandler: disposeHandler, pipeline: pipeline);
    }

    /// <summary>对应 axios(config)，用全局默认实例发送。</summary>
    public static Task<AxiosResponse> RequestAsync(AxiosConfig config)
        => DefaultClient.RequestAsync(config);

    /// <summary>对应 axios(config)，Data 反序列化为 <typeparamref name="T"/>。</summary>
    public static Task<AxiosResponse<T>> RequestAsync<T>(AxiosConfig config)
        => DefaultClient.RequestAsync<T>(config);

    /// <summary>对应 axios(config)，用 Action 配置请求。</summary>
    public static Task<AxiosResponse> RequestAsync(Action<AxiosConfig> configure)
        => DefaultClient.RequestAsync(configure);

    /// <summary>对应 axios(config)，用 Action 配置请求，Data 反序列化为 <typeparamref name="T"/>。</summary>
    public static Task<AxiosResponse<T>> RequestAsync<T>(Action<AxiosConfig> configure)
        => DefaultClient.RequestAsync<T>(configure);

    /// <summary>对应 axios.getUri：只拼 URL，不发请求。</summary>
    public static string GetUri(AxiosConfig config) => DefaultClient.GetUri(config);

    /// <summary>对应 axios.getUri：只拼 URL，不发请求。</summary>
    public static string GetUri(Action<AxiosConfig> configure) => DefaultClient.GetUri(configure);

    /// <summary>对应 axios.isAxiosError。</summary>
    public static bool IsAxiosError(Exception? exception) => exception is AxiosException;

    /// <summary>对应 axios.isCancel：判断是否由取消导致。</summary>
    public static bool IsCancel(Exception? exception) =>
        exception is not null && FailureClassifier.IsCancellation(exception);

    /// <summary>对应 axios.get，返回非泛型响应。</summary>
    public static Task<AxiosResponse> GetAsync(string url, Action<AxiosConfig>? configure = null, CancellationToken cancellationToken = default)
        => DefaultClient.GetAsync(url, configure, cancellationToken);

    /// <summary>对应 axios.get，返回完整响应（状态码 / 响应头 / 请求消息 / 正文），Data 反序列化为 <typeparamref name="T"/>。</summary>
    public static Task<AxiosResponse<T>> GetFullAsync<T>(string url, Action<AxiosConfig>? configure = null, CancellationToken cancellationToken = default)
        => DefaultClient.GetFullAsync<T>(url, configure, cancellationToken);

    /// <summary>对应 axios.get，只交付正文：正文为空时返回 <c>default</c>，要完整响应用 <c>GetFullAsync&lt;T&gt;</c>。</summary>
    public static Task<T> GetAsync<T>(string url, Action<AxiosConfig>? configure = null, CancellationToken cancellationToken = default)
        => DefaultClient.GetAsync<T>(url, configure, cancellationToken);

    /// <summary>对应 axios.get 携带查询参数，返回非泛型响应。</summary>
    public static Task<AxiosResponse> GetAsync(string url, object? query, Action<AxiosConfig>? configure = null, CancellationToken cancellationToken = default)
        => DefaultClient.GetAsync(url, query, configure, cancellationToken);

    /// <summary>对应 axios.get 携带查询参数，返回完整响应（状态码 / 响应头 / 请求消息 / 正文），Data 反序列化为 <typeparamref name="T"/>。</summary>
    public static Task<AxiosResponse<T>> GetFullAsync<T>(string url, object? query, Action<AxiosConfig>? configure = null, CancellationToken cancellationToken = default)
        => DefaultClient.GetFullAsync<T>(url, query, configure, cancellationToken);

    /// <summary>对应 axios.get 携带查询参数，只交付正文：正文为空时返回 <c>default</c>，要完整响应用 <c>GetFullAsync&lt;T&gt;</c>。</summary>
    public static Task<T> GetAsync<T>(string url, object? query, Action<AxiosConfig>? configure = null, CancellationToken cancellationToken = default)
        => DefaultClient.GetAsync<T>(url, query, configure, cancellationToken);

    /// <summary>对应 axios.delete，返回非泛型响应。</summary>
    public static Task<AxiosResponse> DeleteAsync(string url, Action<AxiosConfig>? configure = null, CancellationToken cancellationToken = default)
        => DefaultClient.DeleteAsync(url, configure, cancellationToken);

    /// <summary>对应 axios.delete，返回完整响应（状态码 / 响应头 / 请求消息 / 正文），Data 反序列化为 <typeparamref name="T"/>。</summary>
    public static Task<AxiosResponse<T>> DeleteFullAsync<T>(string url, Action<AxiosConfig>? configure = null, CancellationToken cancellationToken = default)
        => DefaultClient.DeleteFullAsync<T>(url, configure, cancellationToken);

    /// <summary>对应 axios.delete，只交付正文：正文为空时返回 <c>default</c>，要完整响应用 <c>DeleteFullAsync&lt;T&gt;</c>。</summary>
    public static Task<T> DeleteAsync<T>(string url, Action<AxiosConfig>? configure = null, CancellationToken cancellationToken = default)
        => DefaultClient.DeleteAsync<T>(url, configure, cancellationToken);

    /// <summary>对应 axios.delete 携带查询参数，返回非泛型响应。</summary>
    public static Task<AxiosResponse> DeleteAsync(string url, object? query, Action<AxiosConfig>? configure = null, CancellationToken cancellationToken = default)
        => DefaultClient.DeleteAsync(url, query, configure, cancellationToken);

    /// <summary>对应 axios.delete 携带查询参数，返回完整响应（状态码 / 响应头 / 请求消息 / 正文），Data 反序列化为 <typeparamref name="T"/>。</summary>
    public static Task<AxiosResponse<T>> DeleteFullAsync<T>(string url, object? query, Action<AxiosConfig>? configure = null, CancellationToken cancellationToken = default)
        => DefaultClient.DeleteFullAsync<T>(url, query, configure, cancellationToken);

    /// <summary>对应 axios.delete 携带查询参数，只交付正文：正文为空时返回 <c>default</c>，要完整响应用 <c>DeleteFullAsync&lt;T&gt;</c>。</summary>
    public static Task<T> DeleteAsync<T>(string url, object? query, Action<AxiosConfig>? configure = null, CancellationToken cancellationToken = default)
        => DefaultClient.DeleteAsync<T>(url, query, configure, cancellationToken);

    /// <summary>对应 axios.head，返回非泛型响应。</summary>
    public static Task<AxiosResponse> HeadAsync(string url, Action<AxiosConfig>? configure = null, CancellationToken cancellationToken = default)
        => DefaultClient.HeadAsync(url, configure, cancellationToken);

    /// <summary>对应 axios.head，返回完整响应（状态码 / 响应头 / 请求消息 / 正文），Data 反序列化为 <typeparamref name="T"/>。</summary>
    public static Task<AxiosResponse<T>> HeadFullAsync<T>(string url, Action<AxiosConfig>? configure = null, CancellationToken cancellationToken = default)
        => DefaultClient.HeadFullAsync<T>(url, configure, cancellationToken);

    /// <summary>对应 axios.head，只交付正文：正文为空时返回 <c>default</c>，要完整响应用 <c>HeadFullAsync&lt;T&gt;</c>。</summary>
    public static Task<T> HeadAsync<T>(string url, Action<AxiosConfig>? configure = null, CancellationToken cancellationToken = default)
        => DefaultClient.HeadAsync<T>(url, configure, cancellationToken);

    /// <summary>对应 axios.head 携带查询参数，返回非泛型响应。</summary>
    public static Task<AxiosResponse> HeadAsync(string url, object? query, Action<AxiosConfig>? configure = null, CancellationToken cancellationToken = default)
        => DefaultClient.HeadAsync(url, query, configure, cancellationToken);

    /// <summary>对应 axios.head 携带查询参数，返回完整响应（状态码 / 响应头 / 请求消息 / 正文），Data 反序列化为 <typeparamref name="T"/>。</summary>
    public static Task<AxiosResponse<T>> HeadFullAsync<T>(string url, object? query, Action<AxiosConfig>? configure = null, CancellationToken cancellationToken = default)
        => DefaultClient.HeadFullAsync<T>(url, query, configure, cancellationToken);

    /// <summary>对应 axios.head 携带查询参数，只交付正文：正文为空时返回 <c>default</c>，要完整响应用 <c>HeadFullAsync&lt;T&gt;</c>。</summary>
    public static Task<T> HeadAsync<T>(string url, object? query, Action<AxiosConfig>? configure = null, CancellationToken cancellationToken = default)
        => DefaultClient.HeadAsync<T>(url, query, configure, cancellationToken);

    /// <summary>对应 axios.options，返回非泛型响应。</summary>
    public static Task<AxiosResponse> OptionsAsync(string url, Action<AxiosConfig>? configure = null, CancellationToken cancellationToken = default)
        => DefaultClient.OptionsAsync(url, configure, cancellationToken);

    /// <summary>对应 axios.options，返回完整响应（状态码 / 响应头 / 请求消息 / 正文），Data 反序列化为 <typeparamref name="T"/>。</summary>
    public static Task<AxiosResponse<T>> OptionsFullAsync<T>(string url, Action<AxiosConfig>? configure = null, CancellationToken cancellationToken = default)
        => DefaultClient.OptionsFullAsync<T>(url, configure, cancellationToken);

    /// <summary>对应 axios.options，只交付正文：正文为空时返回 <c>default</c>，要完整响应用 <c>OptionsFullAsync&lt;T&gt;</c>。</summary>
    public static Task<T> OptionsAsync<T>(string url, Action<AxiosConfig>? configure = null, CancellationToken cancellationToken = default)
        => DefaultClient.OptionsAsync<T>(url, configure, cancellationToken);

    /// <summary>对应 axios.options 携带查询参数，返回非泛型响应。</summary>
    public static Task<AxiosResponse> OptionsAsync(string url, object? query, Action<AxiosConfig>? configure = null, CancellationToken cancellationToken = default)
        => DefaultClient.OptionsAsync(url, query, configure, cancellationToken);

    /// <summary>对应 axios.options 携带查询参数，返回完整响应（状态码 / 响应头 / 请求消息 / 正文），Data 反序列化为 <typeparamref name="T"/>。</summary>
    public static Task<AxiosResponse<T>> OptionsFullAsync<T>(string url, object? query, Action<AxiosConfig>? configure = null, CancellationToken cancellationToken = default)
        => DefaultClient.OptionsFullAsync<T>(url, query, configure, cancellationToken);

    /// <summary>对应 axios.options 携带查询参数，只交付正文：正文为空时返回 <c>default</c>，要完整响应用 <c>OptionsFullAsync&lt;T&gt;</c>。</summary>
    public static Task<T> OptionsAsync<T>(string url, object? query, Action<AxiosConfig>? configure = null, CancellationToken cancellationToken = default)
        => DefaultClient.OptionsAsync<T>(url, query, configure, cancellationToken);

    /// <summary>对应 axios.post 携带请求体，返回非泛型响应。</summary>
    public static Task<AxiosResponse> PostAsync(string url, object? data = null, Action<AxiosConfig>? configure = null, CancellationToken cancellationToken = default)
        => DefaultClient.PostAsync(url, data, configure, cancellationToken);

    /// <summary>对应 axios.post 携带请求体，返回完整响应（状态码 / 响应头 / 请求消息 / 正文），Data 反序列化为 <typeparamref name="T"/>。</summary>
    public static Task<AxiosResponse<T>> PostFullAsync<T>(string url, object? data = null, Action<AxiosConfig>? configure = null, CancellationToken cancellationToken = default)
        => DefaultClient.PostFullAsync<T>(url, data, configure, cancellationToken);

    /// <summary>对应 axios.post 携带请求体，只交付正文：正文为空时返回 <c>default</c>，要完整响应用 <c>PostFullAsync&lt;T&gt;</c>。</summary>
    public static Task<T> PostAsync<T>(string url, object? data = null, Action<AxiosConfig>? configure = null, CancellationToken cancellationToken = default)
        => DefaultClient.PostAsync<T>(url, data, configure, cancellationToken);

    /// <summary>对应 axios.put 携带请求体，返回非泛型响应。</summary>
    public static Task<AxiosResponse> PutAsync(string url, object? data = null, Action<AxiosConfig>? configure = null, CancellationToken cancellationToken = default)
        => DefaultClient.PutAsync(url, data, configure, cancellationToken);

    /// <summary>对应 axios.put 携带请求体，返回完整响应（状态码 / 响应头 / 请求消息 / 正文），Data 反序列化为 <typeparamref name="T"/>。</summary>
    public static Task<AxiosResponse<T>> PutFullAsync<T>(string url, object? data = null, Action<AxiosConfig>? configure = null, CancellationToken cancellationToken = default)
        => DefaultClient.PutFullAsync<T>(url, data, configure, cancellationToken);

    /// <summary>对应 axios.put 携带请求体，只交付正文：正文为空时返回 <c>default</c>，要完整响应用 <c>PutFullAsync&lt;T&gt;</c>。</summary>
    public static Task<T> PutAsync<T>(string url, object? data = null, Action<AxiosConfig>? configure = null, CancellationToken cancellationToken = default)
        => DefaultClient.PutAsync<T>(url, data, configure, cancellationToken);

    /// <summary>对应 axios.patch 携带请求体，返回非泛型响应。</summary>
    public static Task<AxiosResponse> PatchAsync(string url, object? data = null, Action<AxiosConfig>? configure = null, CancellationToken cancellationToken = default)
        => DefaultClient.PatchAsync(url, data, configure, cancellationToken);

    /// <summary>对应 axios.patch 携带请求体，返回完整响应（状态码 / 响应头 / 请求消息 / 正文），Data 反序列化为 <typeparamref name="T"/>。</summary>
    public static Task<AxiosResponse<T>> PatchFullAsync<T>(string url, object? data = null, Action<AxiosConfig>? configure = null, CancellationToken cancellationToken = default)
        => DefaultClient.PatchFullAsync<T>(url, data, configure, cancellationToken);

    /// <summary>对应 axios.patch 携带请求体，只交付正文：正文为空时返回 <c>default</c>，要完整响应用 <c>PatchFullAsync&lt;T&gt;</c>。</summary>
    public static Task<T> PatchAsync<T>(string url, object? data = null, Action<AxiosConfig>? configure = null, CancellationToken cancellationToken = default)
        => DefaultClient.PatchAsync<T>(url, data, configure, cancellationToken);

    /// <summary>对应 axios.postForm（multipart/form-data），返回非泛型响应。</summary>
    public static Task<AxiosResponse> PostFormAsync(string url, object? data = null, Action<AxiosConfig>? configure = null, CancellationToken cancellationToken = default)
        => DefaultClient.PostFormAsync(url, data, configure, cancellationToken);

    /// <summary>对应 axios.postForm（multipart/form-data），返回完整响应（状态码 / 响应头 / 请求消息 / 正文），Data 反序列化为 <typeparamref name="T"/>。</summary>
    public static Task<AxiosResponse<T>> PostFormFullAsync<T>(string url, object? data = null, Action<AxiosConfig>? configure = null, CancellationToken cancellationToken = default)
        => DefaultClient.PostFormFullAsync<T>(url, data, configure, cancellationToken);

    /// <summary>对应 axios.postForm（multipart/form-data），只交付正文：正文为空时返回 <c>default</c>，要完整响应用 <c>PostFormFullAsync&lt;T&gt;</c>。</summary>
    public static Task<T> PostFormAsync<T>(string url, object? data = null, Action<AxiosConfig>? configure = null, CancellationToken cancellationToken = default)
        => DefaultClient.PostFormAsync<T>(url, data, configure, cancellationToken);

    /// <summary>对应 axios.putForm（multipart/form-data），返回非泛型响应。</summary>
    public static Task<AxiosResponse> PutFormAsync(string url, object? data = null, Action<AxiosConfig>? configure = null, CancellationToken cancellationToken = default)
        => DefaultClient.PutFormAsync(url, data, configure, cancellationToken);

    /// <summary>对应 axios.putForm（multipart/form-data），返回完整响应（状态码 / 响应头 / 请求消息 / 正文），Data 反序列化为 <typeparamref name="T"/>。</summary>
    public static Task<AxiosResponse<T>> PutFormFullAsync<T>(string url, object? data = null, Action<AxiosConfig>? configure = null, CancellationToken cancellationToken = default)
        => DefaultClient.PutFormFullAsync<T>(url, data, configure, cancellationToken);

    /// <summary>对应 axios.putForm（multipart/form-data），只交付正文：正文为空时返回 <c>default</c>，要完整响应用 <c>PutFormFullAsync&lt;T&gt;</c>。</summary>
    public static Task<T> PutFormAsync<T>(string url, object? data = null, Action<AxiosConfig>? configure = null, CancellationToken cancellationToken = default)
        => DefaultClient.PutFormAsync<T>(url, data, configure, cancellationToken);

    /// <summary>对应 axios.patchForm（multipart/form-data），返回非泛型响应。</summary>
    public static Task<AxiosResponse> PatchFormAsync(string url, object? data = null, Action<AxiosConfig>? configure = null, CancellationToken cancellationToken = default)
        => DefaultClient.PatchFormAsync(url, data, configure, cancellationToken);

    /// <summary>对应 axios.patchForm（multipart/form-data），返回完整响应（状态码 / 响应头 / 请求消息 / 正文），Data 反序列化为 <typeparamref name="T"/>。</summary>
    public static Task<AxiosResponse<T>> PatchFormFullAsync<T>(string url, object? data = null, Action<AxiosConfig>? configure = null, CancellationToken cancellationToken = default)
        => DefaultClient.PatchFormFullAsync<T>(url, data, configure, cancellationToken);

    /// <summary>对应 axios.patchForm（multipart/form-data），只交付正文：正文为空时返回 <c>default</c>，要完整响应用 <c>PatchFormFullAsync&lt;T&gt;</c>。</summary>
    public static Task<T> PatchFormAsync<T>(string url, object? data = null, Action<AxiosConfig>? configure = null, CancellationToken cancellationToken = default)
        => DefaultClient.PatchFormAsync<T>(url, data, configure, cancellationToken);

    // 令牌直接作第二个参数的重载。
    /// <summary>对应 axios.get 的显式取消令牌重载（令牌不作请求体），返回非泛型响应。</summary>
    public static Task<AxiosResponse> GetAsync(string url, CancellationToken cancellationToken)
        => DefaultClient.GetAsync(url, cancellationToken);

    /// <summary>对应 axios.get 的显式取消令牌重载（令牌不作请求体），返回完整响应（状态码 / 响应头 / 请求消息 / 正文），Data 反序列化为 <typeparamref name="T"/>。</summary>
    public static Task<AxiosResponse<T>> GetFullAsync<T>(string url, CancellationToken cancellationToken)
        => DefaultClient.GetFullAsync<T>(url, cancellationToken);

    /// <summary>对应 axios.get 的显式取消令牌重载（令牌不作请求体），只交付正文：正文为空时返回 <c>default</c>，要完整响应用 <c>GetFullAsync&lt;T&gt;</c>。</summary>
    public static Task<T> GetAsync<T>(string url, CancellationToken cancellationToken)
        => DefaultClient.GetAsync<T>(url, cancellationToken);

    /// <summary>对应 axios.delete 的显式取消令牌重载（令牌不作请求体），返回非泛型响应。</summary>
    public static Task<AxiosResponse> DeleteAsync(string url, CancellationToken cancellationToken)
        => DefaultClient.DeleteAsync(url, cancellationToken);

    /// <summary>对应 axios.delete 的显式取消令牌重载（令牌不作请求体），返回完整响应（状态码 / 响应头 / 请求消息 / 正文），Data 反序列化为 <typeparamref name="T"/>。</summary>
    public static Task<AxiosResponse<T>> DeleteFullAsync<T>(string url, CancellationToken cancellationToken)
        => DefaultClient.DeleteFullAsync<T>(url, cancellationToken);

    /// <summary>对应 axios.delete 的显式取消令牌重载（令牌不作请求体），只交付正文：正文为空时返回 <c>default</c>，要完整响应用 <c>DeleteFullAsync&lt;T&gt;</c>。</summary>
    public static Task<T> DeleteAsync<T>(string url, CancellationToken cancellationToken)
        => DefaultClient.DeleteAsync<T>(url, cancellationToken);

    /// <summary>对应 axios.head 的显式取消令牌重载（令牌不作请求体），返回非泛型响应。</summary>
    public static Task<AxiosResponse> HeadAsync(string url, CancellationToken cancellationToken)
        => DefaultClient.HeadAsync(url, cancellationToken);

    /// <summary>对应 axios.head 的显式取消令牌重载（令牌不作请求体），返回完整响应（状态码 / 响应头 / 请求消息 / 正文），Data 反序列化为 <typeparamref name="T"/>。</summary>
    public static Task<AxiosResponse<T>> HeadFullAsync<T>(string url, CancellationToken cancellationToken)
        => DefaultClient.HeadFullAsync<T>(url, cancellationToken);

    /// <summary>对应 axios.head 的显式取消令牌重载（令牌不作请求体），只交付正文：正文为空时返回 <c>default</c>，要完整响应用 <c>HeadFullAsync&lt;T&gt;</c>。</summary>
    public static Task<T> HeadAsync<T>(string url, CancellationToken cancellationToken)
        => DefaultClient.HeadAsync<T>(url, cancellationToken);

    /// <summary>对应 axios.options 的显式取消令牌重载（令牌不作请求体），返回非泛型响应。</summary>
    public static Task<AxiosResponse> OptionsAsync(string url, CancellationToken cancellationToken)
        => DefaultClient.OptionsAsync(url, cancellationToken);

    /// <summary>对应 axios.options 的显式取消令牌重载（令牌不作请求体），返回完整响应（状态码 / 响应头 / 请求消息 / 正文），Data 反序列化为 <typeparamref name="T"/>。</summary>
    public static Task<AxiosResponse<T>> OptionsFullAsync<T>(string url, CancellationToken cancellationToken)
        => DefaultClient.OptionsFullAsync<T>(url, cancellationToken);

    /// <summary>对应 axios.options 的显式取消令牌重载（令牌不作请求体），只交付正文：正文为空时返回 <c>default</c>，要完整响应用 <c>OptionsFullAsync&lt;T&gt;</c>。</summary>
    public static Task<T> OptionsAsync<T>(string url, CancellationToken cancellationToken)
        => DefaultClient.OptionsAsync<T>(url, cancellationToken);

    /// <summary>对应 axios.post 的显式取消令牌重载（令牌不作请求体），返回非泛型响应。</summary>
    public static Task<AxiosResponse> PostAsync(string url, CancellationToken cancellationToken)
        => DefaultClient.PostAsync(url, cancellationToken);

    /// <summary>对应 axios.post 的显式取消令牌重载（令牌不作请求体），返回完整响应（状态码 / 响应头 / 请求消息 / 正文），Data 反序列化为 <typeparamref name="T"/>。</summary>
    public static Task<AxiosResponse<T>> PostFullAsync<T>(string url, CancellationToken cancellationToken)
        => DefaultClient.PostFullAsync<T>(url, cancellationToken);

    /// <summary>对应 axios.post 的显式取消令牌重载（令牌不作请求体），只交付正文：正文为空时返回 <c>default</c>，要完整响应用 <c>PostFullAsync&lt;T&gt;</c>。</summary>
    public static Task<T> PostAsync<T>(string url, CancellationToken cancellationToken)
        => DefaultClient.PostAsync<T>(url, cancellationToken);

    /// <summary>对应 axios.put 的显式取消令牌重载（令牌不作请求体），返回非泛型响应。</summary>
    public static Task<AxiosResponse> PutAsync(string url, CancellationToken cancellationToken)
        => DefaultClient.PutAsync(url, cancellationToken);

    /// <summary>对应 axios.put 的显式取消令牌重载（令牌不作请求体），返回完整响应（状态码 / 响应头 / 请求消息 / 正文），Data 反序列化为 <typeparamref name="T"/>。</summary>
    public static Task<AxiosResponse<T>> PutFullAsync<T>(string url, CancellationToken cancellationToken)
        => DefaultClient.PutFullAsync<T>(url, cancellationToken);

    /// <summary>对应 axios.put 的显式取消令牌重载（令牌不作请求体），只交付正文：正文为空时返回 <c>default</c>，要完整响应用 <c>PutFullAsync&lt;T&gt;</c>。</summary>
    public static Task<T> PutAsync<T>(string url, CancellationToken cancellationToken)
        => DefaultClient.PutAsync<T>(url, cancellationToken);

    /// <summary>对应 axios.patch 的显式取消令牌重载（令牌不作请求体），返回非泛型响应。</summary>
    public static Task<AxiosResponse> PatchAsync(string url, CancellationToken cancellationToken)
        => DefaultClient.PatchAsync(url, cancellationToken);

    /// <summary>对应 axios.patch 的显式取消令牌重载（令牌不作请求体），返回完整响应（状态码 / 响应头 / 请求消息 / 正文），Data 反序列化为 <typeparamref name="T"/>。</summary>
    public static Task<AxiosResponse<T>> PatchFullAsync<T>(string url, CancellationToken cancellationToken)
        => DefaultClient.PatchFullAsync<T>(url, cancellationToken);

    /// <summary>对应 axios.patch 的显式取消令牌重载（令牌不作请求体），只交付正文：正文为空时返回 <c>default</c>，要完整响应用 <c>PatchFullAsync&lt;T&gt;</c>。</summary>
    public static Task<T> PatchAsync<T>(string url, CancellationToken cancellationToken)
        => DefaultClient.PatchAsync<T>(url, cancellationToken);

    /// <summary>对应 axios.postForm 的显式取消令牌重载（令牌不作请求体），返回非泛型响应。</summary>
    public static Task<AxiosResponse> PostFormAsync(string url, CancellationToken cancellationToken)
        => DefaultClient.PostFormAsync(url, cancellationToken);

    /// <summary>对应 axios.postForm 的显式取消令牌重载（令牌不作请求体），返回完整响应（状态码 / 响应头 / 请求消息 / 正文），Data 反序列化为 <typeparamref name="T"/>。</summary>
    public static Task<AxiosResponse<T>> PostFormFullAsync<T>(string url, CancellationToken cancellationToken)
        => DefaultClient.PostFormFullAsync<T>(url, cancellationToken);

    /// <summary>对应 axios.postForm 的显式取消令牌重载（令牌不作请求体），只交付正文：正文为空时返回 <c>default</c>，要完整响应用 <c>PostFormFullAsync&lt;T&gt;</c>。</summary>
    public static Task<T> PostFormAsync<T>(string url, CancellationToken cancellationToken)
        => DefaultClient.PostFormAsync<T>(url, cancellationToken);

    /// <summary>对应 axios.putForm 的显式取消令牌重载（令牌不作请求体），返回非泛型响应。</summary>
    public static Task<AxiosResponse> PutFormAsync(string url, CancellationToken cancellationToken)
        => DefaultClient.PutFormAsync(url, cancellationToken);

    /// <summary>对应 axios.putForm 的显式取消令牌重载（令牌不作请求体），返回完整响应（状态码 / 响应头 / 请求消息 / 正文），Data 反序列化为 <typeparamref name="T"/>。</summary>
    public static Task<AxiosResponse<T>> PutFormFullAsync<T>(string url, CancellationToken cancellationToken)
        => DefaultClient.PutFormFullAsync<T>(url, cancellationToken);

    /// <summary>对应 axios.putForm 的显式取消令牌重载（令牌不作请求体），只交付正文：正文为空时返回 <c>default</c>，要完整响应用 <c>PutFormFullAsync&lt;T&gt;</c>。</summary>
    public static Task<T> PutFormAsync<T>(string url, CancellationToken cancellationToken)
        => DefaultClient.PutFormAsync<T>(url, cancellationToken);

    /// <summary>对应 axios.patchForm 的显式取消令牌重载（令牌不作请求体），返回非泛型响应。</summary>
    public static Task<AxiosResponse> PatchFormAsync(string url, CancellationToken cancellationToken)
        => DefaultClient.PatchFormAsync(url, cancellationToken);

    /// <summary>对应 axios.patchForm 的显式取消令牌重载（令牌不作请求体），返回完整响应（状态码 / 响应头 / 请求消息 / 正文），Data 反序列化为 <typeparamref name="T"/>。</summary>
    public static Task<AxiosResponse<T>> PatchFormFullAsync<T>(string url, CancellationToken cancellationToken)
        => DefaultClient.PatchFormFullAsync<T>(url, cancellationToken);

    /// <summary>对应 axios.patchForm 的显式取消令牌重载（令牌不作请求体），只交付正文：正文为空时返回 <c>default</c>，要完整响应用 <c>PatchFormFullAsync&lt;T&gt;</c>。</summary>
    public static Task<T> PatchFormAsync<T>(string url, CancellationToken cancellationToken)
        => DefaultClient.PatchFormAsync<T>(url, cancellationToken);

    // 需要 JS 式动态响应时用 <dynamic>：dynamic data = await Axios.GetAsync<dynamic>(url);
}
