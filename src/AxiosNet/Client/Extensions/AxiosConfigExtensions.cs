using AxiosNet.Circuit;
using AxiosNet.Retry;

namespace AxiosNet;

/// <summary>
/// 请求构造链：每个方法就地改值并返回同一个 <see cref="AxiosConfig"/>，可以在调用点连续装饰后再交给发送入口。
/// </summary>
/// <remarks>
/// <para>
/// 只改传入的那份配置，不做克隆、不读实例默认值；配合 <see cref="AxiosClient.RequestAsync(AxiosConfig)"/> 或
/// <c>XxxAsync(url, config)</c> 重载使用，也可以写在 <c>client.Defaults</c> 上作实例默认值。
/// </para>
/// <para>
/// 取值范围不在这里校验：负的超时 / 重试次数等仍由发送前的校验以 <c>ERR_BAD_OPTION_VALUE</c> 拒绝，
/// 与直接给属性赋值同一时机。
/// </para>
/// </remarks>
/// <example>
/// <code>
/// var config = new AxiosConfig()
///     .WithUrl("users")
///     .WithBearer(token)
///     .WithQuery("page", 2)
///     .WithTimeout(TimeSpan.FromSeconds(5))
///     .WithRetry(3);
///
/// var users = await http.RequestAsync&lt;List&lt;User&gt;&gt;(config);
/// </code>
/// </example>
public static class AxiosConfigExtensions
{
    /// <summary>设置请求地址（相对地址与实例 baseAddress 合并），返回当前配置以继续链式调用。</summary>
    /// <param name="config">要装饰的请求配置。</param>
    /// <param name="url">请求地址，不能为 <c>null</c> 或空白。</param>
    /// <returns>同一个 <paramref name="config"/> 实例。</returns>
    /// <remarks>要请求 baseAddress 本身请传 <c>"/"</c>；等价于直接给 <see cref="AxiosConfig.Url"/> 赋一个非空白值。</remarks>
    /// <exception cref="ArgumentNullException"><paramref name="config"/> 为 <c>null</c>。</exception>
    /// <exception cref="ArgumentException"><paramref name="url"/> 为 <c>null</c> 或空白。</exception>
    public static AxiosConfig WithUrl(this AxiosConfig config, string url)
    {
        ArgumentNullException.ThrowIfNull(config);
        if (string.IsNullOrWhiteSpace(url))
        {
            throw new ArgumentException(
                "url 不能为 null 或空白：要请求 baseAddress 本身请传 \"/\"。", nameof(url));
        }

        config.Url = url;
        return config;
    }

    /// <summary>设置请求方法（默认 GET），返回当前配置以继续链式调用。</summary>
    /// <param name="config">要装饰的请求配置。</param>
    /// <param name="method">HTTP 方法，不能为 <c>null</c>。</param>
    /// <returns>同一个 <paramref name="config"/> 实例。</returns>
    /// <exception cref="ArgumentNullException"><paramref name="config"/> 或 <paramref name="method"/> 为 <c>null</c>。</exception>
    public static AxiosConfig WithMethod(this AxiosConfig config, HttpMethod method)
    {
        ArgumentNullException.ThrowIfNull(config);
        ArgumentNullException.ThrowIfNull(method);
        config.Method = method;
        return config;
    }

    /// <summary>设置一个请求头（同名覆盖），返回当前配置以继续链式调用。</summary>
    /// <param name="config">要装饰的请求配置。</param>
    /// <param name="name">头名，必须是合法 HTTP token。</param>
    /// <param name="value">头值；<c>null</c> 等价于删除该头。</param>
    /// <returns>同一个 <paramref name="config"/> 实例。</returns>
    /// <remarks>值写 <c>null</c> 只删本份配置里的同名头；要压住宿主实例上的同名默认头请用 <see cref="WithoutHeader"/>。</remarks>
    /// <exception cref="ArgumentNullException"><paramref name="config"/> 为 <c>null</c>。</exception>
    /// <exception cref="ArgumentException">头名或头值非法（含控制字符 / 非 ASCII）。</exception>
    public static AxiosConfig WithHeader(this AxiosConfig config, string name, string? value)
    {
        ArgumentNullException.ThrowIfNull(config);
        config.Headers.Set(name, value);
        return config;
    }

    /// <summary>批量设置请求头（逐条校验、逐条生效），返回当前配置以继续链式调用。</summary>
    /// <param name="config">要装饰的请求配置。</param>
    /// <param name="headers">头名与头值；值为 <c>null</c> 的条目等价于删除。</param>
    /// <returns>同一个 <paramref name="config"/> 实例。</returns>
    /// <exception cref="ArgumentNullException"><paramref name="config"/> 或 <paramref name="headers"/> 为 <c>null</c>。</exception>
    /// <exception cref="ArgumentException">某个头名或头值非法。</exception>
    public static AxiosConfig WithHeaders(this AxiosConfig config, IEnumerable<KeyValuePair<string, string?>> headers)
    {
        ArgumentNullException.ThrowIfNull(config);
        config.Headers.Set(headers);
        return config;
    }

    /// <summary>摘掉一个头：实例默认值里同名的头也会被删，返回当前配置以继续链式调用。</summary>
    /// <param name="config">要装饰的请求配置。</param>
    /// <param name="name">要删除的头名。</param>
    /// <returns>同一个 <paramref name="config"/> 实例。</returns>
    /// <remarks>删除发生在默认值合并完成之后，因此可以压住宿主实例上的同名默认头；直接对 <see cref="AxiosConfig.Headers"/> 调删除做不到这一点。</remarks>
    /// <exception cref="ArgumentNullException"><paramref name="config"/> 为 <c>null</c>。</exception>
    /// <exception cref="ArgumentException"><paramref name="name"/> 不是合法 HTTP token。</exception>
    public static AxiosConfig WithoutHeader(this AxiosConfig config, string name)
    {
        ArgumentNullException.ThrowIfNull(config);
        config.RemoveHeaders.Add(AxiosHeaders.ValidateName(name));
        return config;
    }

    /// <summary>用静态令牌认证（落 <c>{scheme} {token}</c> 头），返回当前配置以继续链式调用。</summary>
    /// <param name="config">要装饰的请求配置。</param>
    /// <param name="token">令牌本体，不能为空白。</param>
    /// <param name="scheme">认证方案名，默认 <c>Bearer</c>。</param>
    /// <returns>同一个 <paramref name="config"/> 实例。</returns>
    /// <remarks>写的是 <see cref="AxiosConfig.TransportSettings.Auth"/> 槽位；与显式 <c>Authorization</c> 头同时设置会在发送前报配置冲突。</remarks>
    /// <exception cref="ArgumentNullException"><paramref name="config"/> 为 <c>null</c>。</exception>
    /// <exception cref="ArgumentException"><paramref name="token"/> 为空白。</exception>
    public static AxiosConfig WithBearer(this AxiosConfig config, string token, string? scheme = null)
    {
        ArgumentNullException.ThrowIfNull(config);
        config.Transport.Auth = AxiosCredential.Bearer(token, scheme);
        return config;
    }

    /// <summary>用静态 HTTP Basic 认证，返回当前配置以继续链式调用。</summary>
    /// <param name="config">要装饰的请求配置。</param>
    /// <param name="username">用户名，不能含冒号（RFC 7617）。</param>
    /// <param name="password">密码。</param>
    /// <returns>同一个 <paramref name="config"/> 实例。</returns>
    /// <exception cref="ArgumentNullException"><paramref name="config"/> 为 <c>null</c>。</exception>
    /// <exception cref="ArgumentException"><paramref name="username"/> 含 <c>:</c>。</exception>
    public static AxiosConfig WithBasicAuth(this AxiosConfig config, string username, string password)
    {
        ArgumentNullException.ThrowIfNull(config);
        config.Transport.Auth = AxiosCredential.Basic(username, password);
        return config;
    }

    /// <summary>直接给出凭据槽位（含每请求调用一次的提供方形态），返回当前配置以继续链式调用。</summary>
    /// <param name="config">要装饰的请求配置。</param>
    /// <param name="credential">凭据；<c>null</c> 表示本次不带凭据，会压住实例默认值。</param>
    /// <returns>同一个 <paramref name="config"/> 实例。</returns>
    /// <exception cref="ArgumentNullException"><paramref name="config"/> 为 <c>null</c>。</exception>
    public static AxiosConfig WithCredential(this AxiosConfig config, AxiosCredential? credential)
    {
        ArgumentNullException.ThrowIfNull(config);
        config.Transport.Auth = credential;
        return config;
    }

    /// <summary>追加一个查询参数，返回当前配置以继续链式调用。</summary>
    /// <param name="config">要装饰的请求配置。</param>
    /// <param name="name">参数名。</param>
    /// <param name="value">参数值；<c>null</c> 在序列化时跳过。</param>
    /// <returns>同一个 <paramref name="config"/> 实例。</returns>
    /// <remarks>与 <see cref="AxiosConfig.SetQuery"/> 同一限制：<see cref="AxiosConfig.Params"/> 已是匿名对象 / 查询串时无法追加，请改用 <see cref="WithParams"/> 一次性给出。</remarks>
    /// <exception cref="ArgumentNullException"><paramref name="config"/> 或 <paramref name="name"/> 为 <c>null</c>。</exception>
    /// <exception cref="AxiosException"><see cref="AxiosConfig.Params"/> 已是无法原地写入的形态（<c>ERR_BAD_OPTION_VALUE</c>）。</exception>
    public static AxiosConfig WithQuery(this AxiosConfig config, string name, object? value)
    {
        ArgumentNullException.ThrowIfNull(config);
        config.SetQuery(name, value);
        return config;
    }

    /// <summary>整体设置查询参数（对象 / 字典 / 查询串），返回当前配置以继续链式调用。</summary>
    /// <param name="config">要装饰的请求配置。</param>
    /// <param name="query">查询参数；<c>null</c> 表示本次没有查询参数，会摘掉实例默认值。</param>
    /// <returns>同一个 <paramref name="config"/> 实例。</returns>
    /// <remarks>展平与转义规则同 <see cref="AxiosConfig.Params"/>：数组 <c>a[]=1&amp;a[]=2</c>、嵌套 <c>o[k]=v</c>、<c>null</c> 跳过。</remarks>
    /// <exception cref="ArgumentNullException"><paramref name="config"/> 为 <c>null</c>。</exception>
    public static AxiosConfig WithParams(this AxiosConfig config, object? query)
    {
        ArgumentNullException.ThrowIfNull(config);
        config.Params = query;
        return config;
    }

    /// <summary>设置请求体，返回当前配置以继续链式调用。</summary>
    /// <param name="config">要装饰的请求配置。</param>
    /// <param name="body">请求体；<c>null</c> 表示本次没有正文。</param>
    /// <returns>同一个 <paramref name="config"/> 实例。</returns>
    /// <remarks>按 <see cref="AxiosConfig.ContentType"/> 编码；<c>string</c> / <c>byte[]</c> / <see cref="Stream"/> / <see cref="HttpContent"/> 原样发送。</remarks>
    /// <exception cref="ArgumentNullException"><paramref name="config"/> 为 <c>null</c>。</exception>
    public static AxiosConfig WithBody(this AxiosConfig config, object? body)
    {
        ArgumentNullException.ThrowIfNull(config);
        config.Body = body;
        return config;
    }

    /// <summary>设置请求体媒体类型，返回当前配置以继续链式调用。</summary>
    /// <param name="config">要装饰的请求配置。</param>
    /// <param name="contentType">媒体类型，不能为空白。</param>
    /// <returns>同一个 <paramref name="config"/> 实例。</returns>
    /// <exception cref="ArgumentNullException"><paramref name="config"/> 为 <c>null</c>。</exception>
    /// <exception cref="ArgumentException"><paramref name="contentType"/> 为空白或含非法字符。</exception>
    public static AxiosConfig WithContentType(this AxiosConfig config, string contentType)
    {
        ArgumentNullException.ThrowIfNull(config);
        config.ContentType = contentType;
        return config;
    }

    /// <summary>设置一次尝试的时间预算，返回当前配置以继续链式调用。</summary>
    /// <param name="config">要装饰的请求配置。</param>
    /// <param name="timeout">一次尝试（建连 + 响应头 + 正文）的预算；<see cref="TimeSpan.Zero"/> 表示不超时。</param>
    /// <returns>同一个 <paramref name="config"/> 实例。</returns>
    /// <remarks>重试 / 备用端点 / 对冲的每次尝试各复制一份；整条请求的总预算见 <see cref="WithTotalTimeout"/>。</remarks>
    /// <exception cref="ArgumentNullException"><paramref name="config"/> 为 <c>null</c>。</exception>
    public static AxiosConfig WithTimeout(this AxiosConfig config, TimeSpan timeout)
    {
        ArgumentNullException.ThrowIfNull(config);
        config.Timeout = timeout;
        return config;
    }

    /// <summary>设置整条逻辑请求的总预算，返回当前配置以继续链式调用。</summary>
    /// <param name="config">要装饰的请求配置。</param>
    /// <param name="totalTimeout">跨重试 / 备用端点 / 对冲共享的总预算；<c>null</c> 表示不设。</param>
    /// <returns>同一个 <paramref name="config"/> 实例。</returns>
    /// <remarks>每次尝试的上限取 <c>min(Timeout, 剩余总预算)</c>；排队时间与流式正文都计入。</remarks>
    /// <exception cref="ArgumentNullException"><paramref name="config"/> 为 <c>null</c>。</exception>
    public static AxiosConfig WithTotalTimeout(this AxiosConfig config, TimeSpan? totalTimeout)
    {
        ArgumentNullException.ThrowIfNull(config);
        config.Resilience.TotalTimeout = totalTimeout;
        return config;
    }

    /// <summary>设置外部取消令牌，返回当前配置以继续链式调用。</summary>
    /// <param name="config">要装饰的请求配置。</param>
    /// <param name="cancellationToken">取消令牌；<see cref="CancellationToken.None"/> 表示不取消。</param>
    /// <returns>同一个 <paramref name="config"/> 实例。</returns>
    /// <exception cref="ArgumentNullException"><paramref name="config"/> 为 <c>null</c>。</exception>
    public static AxiosConfig WithCancellation(this AxiosConfig config, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(config);
        config.CancellationToken = cancellationToken;
        return config;
    }

    /// <summary>设置响应正文的读取形态，返回当前配置以继续链式调用。</summary>
    /// <param name="config">要装饰的请求配置。</param>
    /// <param name="responseType">正文形态（JSON / 文本 / 字节 / 流 / dynamic）。</param>
    /// <returns>同一个 <paramref name="config"/> 实例。</returns>
    /// <remarks>显式设置后不再按目标类型自动展开；<see cref="ResponseType.Stream"/> 的正文所有权归调用方。</remarks>
    /// <exception cref="ArgumentNullException"><paramref name="config"/> 为 <c>null</c>。</exception>
    public static AxiosConfig WithResponseType(this AxiosConfig config, ResponseType responseType)
    {
        ArgumentNullException.ThrowIfNull(config);
        config.ResponseType = responseType;
        return config;
    }

    /// <summary>设置响应体上限，返回当前配置以继续链式调用。</summary>
    /// <param name="config">要装饰的请求配置。</param>
    /// <param name="bytes">上限字节数；<c>null</c> 表示不限，超出抛 <c>ERR_BAD_RESPONSE</c>。</param>
    /// <returns>同一个 <paramref name="config"/> 实例。</returns>
    /// <exception cref="ArgumentNullException"><paramref name="config"/> 为 <c>null</c>。</exception>
    public static AxiosConfig WithMaxResponseBytes(this AxiosConfig config, long? bytes)
    {
        ArgumentNullException.ThrowIfNull(config);
        config.Limits.MaxResponseBytes = bytes;
        return config;
    }

    /// <summary>打开指数退避重试，返回当前配置以继续链式调用。</summary>
    /// <param name="config">要装饰的请求配置。</param>
    /// <param name="maxRetries">最大重试次数（不含首次请求）；<c>0</c> 表示不重试。</param>
    /// <param name="baseDelay">首次重试前的等待时间，默认 200ms，之后每次翻倍并带抖动。</param>
    /// <returns>同一个 <paramref name="config"/> 实例。</returns>
    /// <remarks>只对幂等方法生效（POST / PATCH 需另开 <see cref="AxiosConfig.ResilienceSettings.AllowUnsafeRetry"/>）。</remarks>
    /// <exception cref="ArgumentNullException"><paramref name="config"/> 为 <c>null</c>。</exception>
    public static AxiosConfig WithRetry(this AxiosConfig config, int maxRetries, TimeSpan? baseDelay = null)
    {
        ArgumentNullException.ThrowIfNull(config);
        config.Resilience.Retry.Policy = RetryPolicy.Exponential(
            maxRetries,
            baseDelay ?? TimeSpan.FromMilliseconds(200));
        return config;
    }

    /// <summary>直接给出重试策略，返回当前配置以继续链式调用。</summary>
    /// <param name="config">要装饰的请求配置。</param>
    /// <param name="policy">重试策略；<c>null</c> 表示本次不重试，会压住实例默认值。</param>
    /// <returns>同一个 <paramref name="config"/> 实例。</returns>
    /// <exception cref="ArgumentNullException"><paramref name="config"/> 为 <c>null</c>。</exception>
    public static AxiosConfig WithRetryPolicy(this AxiosConfig config, IAxiosRetryPolicy? policy)
    {
        ArgumentNullException.ThrowIfNull(config);
        config.Resilience.Retry.Policy = policy;
        return config;
    }

    /// <summary>关掉重试（压住实例默认策略），返回当前配置以继续链式调用。</summary>
    /// <param name="config">要装饰的请求配置。</param>
    /// <returns>同一个 <paramref name="config"/> 实例。</returns>
    /// <exception cref="ArgumentNullException"><paramref name="config"/> 为 <c>null</c>。</exception>
    public static AxiosConfig WithoutRetry(this AxiosConfig config)
    {
        ArgumentNullException.ThrowIfNull(config);
        config.Resilience.Retry.Policy = null;
        return config;
    }

    /// <summary>打开熔断，返回当前配置以继续链式调用。</summary>
    /// <param name="config">要装饰的请求配置。</param>
    /// <param name="failureThreshold">连续多少次下游故障后打开熔断，必须 <c>&gt;= 1</c>。</param>
    /// <param name="breakDuration">打开后多久才允许探测，必须 <c>&gt; Zero</c>。</param>
    /// <returns>同一个 <paramref name="config"/> 实例。</returns>
    /// <remarks>新建的策略实例只属于这一份配置；要在多个请求间共享熔断状态，请传同一个策略实例。</remarks>
    /// <exception cref="ArgumentNullException"><paramref name="config"/> 为 <c>null</c>。</exception>
    public static AxiosConfig WithCircuitBreaker(this AxiosConfig config, int failureThreshold, TimeSpan breakDuration)
    {
        ArgumentNullException.ThrowIfNull(config);
        config.Resilience.Circuit.Policy = new CircuitBreaker(failureThreshold, breakDuration);
        return config;
    }

    /// <summary>直接给出熔断策略，返回当前配置以继续链式调用。</summary>
    /// <param name="config">要装饰的请求配置。</param>
    /// <param name="policy">熔断策略；<c>null</c> 表示本次不熔断，会压住实例默认值。</param>
    /// <returns>同一个 <paramref name="config"/> 实例。</returns>
    /// <exception cref="ArgumentNullException"><paramref name="config"/> 为 <c>null</c>。</exception>
    public static AxiosConfig WithCircuitPolicy(this AxiosConfig config, IAxiosCircuitPolicy? policy)
    {
        ArgumentNullException.ThrowIfNull(config);
        config.Resilience.Circuit.Policy = policy;
        return config;
    }

    /// <summary>关掉熔断（压住实例默认策略），返回当前配置以继续链式调用。</summary>
    /// <param name="config">要装饰的请求配置。</param>
    /// <returns>同一个 <paramref name="config"/> 实例。</returns>
    /// <exception cref="ArgumentNullException"><paramref name="config"/> 为 <c>null</c>。</exception>
    public static AxiosConfig WithoutCircuitBreaker(this AxiosConfig config)
    {
        ArgumentNullException.ThrowIfNull(config);
        config.Resilience.Circuit.Policy = null;
        return config;
    }

    /// <summary>打开幂等键，返回当前配置以继续链式调用。</summary>
    /// <param name="config">要装饰的请求配置。</param>
    /// <param name="key">显式键；<c>null</c> 表示每个逻辑请求自动生成一个。</param>
    /// <returns>同一个 <paramref name="config"/> 实例。</returns>
    /// <remarks>键写进请求头，重试 / 换端点 / 对冲的各次发送共用同一个键；默认头名 <c>Idempotency-Key</c>。</remarks>
    /// <exception cref="ArgumentNullException"><paramref name="config"/> 为 <c>null</c>。</exception>
    public static AxiosConfig WithIdempotencyKey(this AxiosConfig config, string? key = null)
    {
        ArgumentNullException.ThrowIfNull(config);
        config.Resilience.Idempotency.Enabled = true;
        config.Resilience.Idempotency.Key = key;
        return config;
    }

    /// <summary>关掉幂等键（压住实例默认），返回当前配置以继续链式调用。</summary>
    /// <param name="config">要装饰的请求配置。</param>
    /// <returns>同一个 <paramref name="config"/> 实例。</returns>
    /// <remarks>只写显式关闭标记：实例上若已默认打开，本次请求不再写 <c>Idempotency-Key</c> 头。</remarks>
    /// <exception cref="ArgumentNullException"><paramref name="config"/> 为 <c>null</c>。</exception>
    public static AxiosConfig WithoutIdempotencyKey(this AxiosConfig config)
    {
        ArgumentNullException.ThrowIfNull(config);
        config.Resilience.Idempotency.Enabled = false;
        return config;
    }
}
