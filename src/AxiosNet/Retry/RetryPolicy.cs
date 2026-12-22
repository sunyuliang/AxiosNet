using System.Globalization;

namespace AxiosNet.Retry;

/// <summary><see cref="IAxiosRetryPolicy"/> 的默认实现：按「次数 + 间隔」重试，可选指数退避、抖动与 <c>Retry-After</c> 优先。</summary>
/// <remarks>默认只重试幂等方法上的网络错误、超时、408、429 与 5xx；POST / PATCH 需显式打开 <c>Resilience.AllowUnsafeRetry</c>。</remarks>
/// <example>
/// <code>
/// // 固定间隔重试 3 次（每次间隔 1 秒，不翻倍、不加抖动）
/// config.Resilience.Retry.Policy = RetryPolicy.Constant(3, TimeSpan.FromSeconds(1));
///
/// // 指数退避：200ms / 400ms / 800ms，单次最长 5 秒
/// config.Resilience.Retry.Policy = RetryPolicy.Exponential(3, TimeSpan.FromMilliseconds(200), TimeSpan.FromSeconds(5));
///
/// // 细粒度控制
/// config.Resilience.Retry.Policy = new RetryPolicy
/// {
///     MaxRetries = 5,
///     Delay = TimeSpan.FromMilliseconds(100),
///     BackoffFactor = 1.5,
///     MaxDelay = TimeSpan.FromSeconds(10),
///     Jitter = true,
///     RetryStatusCodes = status =&gt; status is 429 or &gt;= 500,
///     RetryWhen = ctx =&gt; ctx.ErrorCode != AxiosException.ErrBadOptionValue,
/// };
/// </code>
/// </example>
public sealed class RetryPolicy : IAxiosRetryPolicy
{
    /// <summary>默认策略：3 次、200ms 起、每次翻倍、带抖动、只重试幂等方法。</summary>
    public RetryPolicy()
    {
    }

    /// <summary>按次数与固定间隔构造：给了 <paramref name="delay"/> 就不翻倍、不加抖动（等价于 <see cref="Constant"/>）。</summary>
    /// <param name="maxRetries">最大重试次数（不含首次请求），0 表示不重试。</param>
    /// <param name="delay">每次重试前的固定等待时间；<c>null</c> 用默认的指数退避。</param>
    public RetryPolicy(int maxRetries, TimeSpan? delay = null)
    {
        MaxRetries = maxRetries;

        if (delay is { } value)
        {
            Delay = value;
            BackoffFactor = 1d;
            Jitter = false;
        }
    }

    /// <summary>最大重试次数（不含首次请求），默认 3。</summary>
    public int MaxRetries { get; set; } = 3;

    /// <summary>首次重试前的等待时间，默认 200ms。</summary>
    public TimeSpan Delay { get; set; } = TimeSpan.FromMilliseconds(200);

    /// <summary>退避倍数：第 n 次重试的等待时间是 <c>Delay * BackoffFactor^(n-1)</c>，默认 2；<c>1</c> 表示固定间隔。</summary>
    public double BackoffFactor { get; set; } = 2d;

    /// <summary>单次等待的上限，默认 30 秒；必须落在计时器可表示的范围内（约 49.7 天）。</summary>
    public TimeSpan MaxDelay { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary>是否给等待时间加随机抖动（在 50%–100% 之间取值），默认 <c>true</c>。</summary>
    public bool Jitter { get; set; } = true;

    /// <summary>是否优先采用服务端返回的 <c>Retry-After</c> 头（秒数或 HTTP 日期），默认 <c>true</c>。</summary>
    public bool HonorRetryAfter { get; set; } = true;

    private Func<int, bool> _retryStatusCodes = DefaultRetryStatus;

    /// <summary>触发重试的状态码判定，默认 408 / 429 / 5xx。</summary>
    /// <exception cref="ArgumentNullException">赋值为 <c>null</c>。</exception>
    public Func<int, bool> RetryStatusCodes
    {
        get => _retryStatusCodes;
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            _retryStatusCodes = value;
        }
    }

    /// <summary>附加条件：返回 <c>false</c> 时不重试（在内置判定之上再做一层收窄）。</summary>
    public Func<AxiosRetryContext, bool>? RetryWhen { get; set; }

    /// <summary>默认的状态码判定：408（请求超时）、429（限流）与全部 5xx。</summary>
    public static Func<int, bool> DefaultRetryStatus { get; } = static status => status is 408 or 429 or (>= 500 and < 600);

    /// <summary>固定间隔策略：每次重试都等 <paramref name="interval"/>，不翻倍、不加抖动；<see cref="HonorRetryAfter"/> 仍默认开启。</summary>
    public static RetryPolicy Constant(int maxRetries, TimeSpan interval)
        => new(maxRetries, interval);

    /// <summary>指数退避策略：<paramref name="baseDelay"/> 起每次翻倍，单次不超过 <paramref name="maxDelay"/>。</summary>
    public static RetryPolicy Exponential(int maxRetries, TimeSpan baseDelay, TimeSpan? maxDelay = null)
    {
        var policy = new RetryPolicy(maxRetries, baseDelay)
        {
            BackoffFactor = 2d,
            Jitter = true
        };

        if (maxDelay is { } cap)
        {
            policy.MaxDelay = cap;
        }

        return policy;
    }

    /// <inheritdoc />
    public bool ShouldRetry(AxiosRetryContext context)
    {
        if (context.Attempt > MaxRetries)
        {
            return false;
        }

        if (RetryWhen is { } extra && !extra(context))
        {
            return false;
        }

        // 非幂等方法需 AllowUnsafeRetry 才重试。
        if (context.Config is { } config
            && !config.AllowUnsafeRetry
            && !IsIdempotent(config.Method))
        {
            return false;
        }

        // 有响应时按状态码判定。
        if (context.StatusCode is int status)
        {
            // 凭据为提供方形态时 401 只由上层刷新重放处理，内核不再重试。
            if (status == 401 && IsCredentialProvider(context.Config))
            {
                return false;
            }

            return RetryStatusCodes(status);
        }

        // 无响应：仅网络层失败或超时。
        return FailureClassifier.IsNetworkFailure(context.Exception);
    }

    /// <inheritdoc />
    public TimeSpan GetDelay(AxiosRetryContext context)
    {
        if (HonorRetryAfter && TryGetRetryAfter(context.Response, out var serverDelay))
        {
            return Clamp(serverDelay);
        }

        var factor = BackoffFactor > 0 ? Math.Pow(BackoffFactor, context.Attempt - 1) : 1d;
        var milliseconds = Delay.TotalMilliseconds * factor;

        if (!PlatformCompat.IsFinite(milliseconds))
        {
            return Clamp(MaxDelay);
        }

        if (milliseconds <= 0)
        {
            return TimeSpan.Zero;
        }

        if (Jitter)
        {
            // 50%–100% 抖动。
            milliseconds *= 0.5d + (PlatformCompat.NextJitter() * 0.5d);
        }

        // 在 double 域先与上限比较：退避极大时直接进 TimeSpan.FromMilliseconds 会抛 OverflowException。
        if (MaxDelay <= TimeSpan.Zero || milliseconds >= MaxDelay.TotalMilliseconds)
        {
            return MaxDelay > TimeSpan.Zero ? MaxDelay : TimeSpan.Zero;
        }

        return TimeSpan.FromMilliseconds(milliseconds);
    }

    /// <summary>把等待时间收敛到 <c>[0, MaxDelay]</c>。</summary>
    private TimeSpan Clamp(TimeSpan value)
    {
        if (value < TimeSpan.Zero)
        {
            return TimeSpan.Zero;
        }

        return value > MaxDelay ? MaxDelay : value;
    }

    /// <summary>解析服务端 <c>Retry-After</c>：既可能是秒数（<c>120</c>），也可能是 HTTP 日期。</summary>
    private static bool TryGetRetryAfter(AxiosResponse? response, out TimeSpan delay)
    {
        delay = default;

        var raw = response?.GetHeader("Retry-After");
        if (string.IsNullOrWhiteSpace(raw))
        {
            return false;
        }

        raw = raw.Trim();

        if (int.TryParse(raw, NumberStyles.None, CultureInfo.InvariantCulture, out var seconds))
        {
            delay = TimeSpan.FromSeconds(seconds);
            return true;
        }

        if (DateTimeOffset.TryParse(raw, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var when))
        {
            delay = when - DateTimeOffset.UtcNow;
            if (delay < TimeSpan.Zero)
            {
                delay = TimeSpan.Zero;
            }

            return true;
        }

        return false;
    }

    /// <summary>本次请求的凭据是否来自提供方（槽位形态或门面挂进来的内部提供方；不引用声明式层类型）。</summary>
    private static bool IsCredentialProvider(AxiosConfig? config)
        => config is not null
            && (config.TransportOrNull?.Auth is { IsProvider: true } || config.InternalCredentialProvider is not null);

    /// <summary>幂等方法：重发不会改变服务端状态（或结果与发一次相同）；对冲复用同一判定。</summary>
    internal static bool IsIdempotent(HttpMethod method)
        => method == HttpMethod.Get
            || method == HttpMethod.Head
            || method == HttpMethod.Options
            || method == HttpMethod.Trace
            || method == HttpMethod.Put
            || method == HttpMethod.Delete;
}
