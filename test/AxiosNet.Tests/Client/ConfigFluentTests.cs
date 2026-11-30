using System.Text;
using AxiosNet.Circuit;
using AxiosNet.Retry;
using AxiosNet.Tests.Infrastructure;

namespace AxiosNet.Tests.Client;

/// <summary>
/// 请求构造链（<see cref="AxiosConfigExtensions"/>）：每个方法都返回同一个实例、只改对应一项、
/// 并且真的走到管线（合并语义与直接赋属性一致）。
/// </summary>
public sealed class ConfigFluentTests
{
    private static TestResponse Json(string body = "{}")
        => new(Body: Encoding.UTF8.GetBytes(body));

    [Fact]
    public void EveryMethod_ReturnsSameInstance()
    {
        var config = new AxiosConfig();

        Assert.Same(config, config.WithUrl("x"));
        Assert.Same(config, config.WithMethod(HttpMethod.Post));
        Assert.Same(config, config.WithHeader("X-A", "1"));
        Assert.Same(config, config.WithHeaders(new Dictionary<string, string?> { ["X-B"] = "2" }));
        Assert.Same(config, config.WithoutHeader("X-C"));
        Assert.Same(config, config.WithBearer("token"));
        Assert.Same(config, config.WithBasicAuth("user", "pass"));
        Assert.Same(config, config.WithCredential(AxiosCredential.Bearer("token")));
        Assert.Same(config, config.WithQuery("a", 1));
        Assert.Same(config, config.WithParams(new { b = 2 }));
        Assert.Same(config, config.WithBody("body"));
        Assert.Same(config, config.WithContentType(AxiosContentType.Json));
        Assert.Same(config, config.WithTimeout(TimeSpan.FromSeconds(1)));
        Assert.Same(config, config.WithTotalTimeout(TimeSpan.FromSeconds(2)));
        Assert.Same(config, config.WithCancellation(CancellationToken.None));
        Assert.Same(config, config.WithResponseType(ResponseType.Json));
        Assert.Same(config, config.WithMaxResponseBytes(1024));
        Assert.Same(config, config.WithRetry(2));
        Assert.Same(config, config.WithRetryPolicy(null));
        Assert.Same(config, config.WithoutRetry());
        Assert.Same(config, config.WithCircuitBreaker(3, TimeSpan.FromSeconds(1)));
        Assert.Same(config, config.WithCircuitPolicy(null));
        Assert.Same(config, config.WithoutCircuitBreaker());
        Assert.Same(config, config.WithIdempotencyKey());
        Assert.Same(config, config.WithoutIdempotencyKey());
    }

    [Fact]
    public void EachMethod_WritesOnlyItsOwnItem()
    {
        var config = new AxiosConfig()
            .WithUrl("items")
            .WithMethod(HttpMethod.Post)
            .WithHeader("X-Trace", "t1")
            .WithBearer("token")
            .WithQuery("page", 2)
            .WithBody("payload")
            .WithContentType(AxiosContentType.Json)
            .WithTimeout(TimeSpan.FromSeconds(3))
            .WithTotalTimeout(TimeSpan.FromSeconds(9))
            .WithResponseType(ResponseType.Text)
            .WithMaxResponseBytes(4096)
            .WithRetry(2, TimeSpan.FromMilliseconds(10))
            .WithCircuitBreaker(4, TimeSpan.FromSeconds(2))
            .WithIdempotencyKey("key-1");

        Assert.Equal("items", config.Url);
        Assert.Equal(HttpMethod.Post, config.Method);
        Assert.Equal("t1", config.Headers.Get("X-Trace"));
        Assert.Equal("token", config.Transport.Auth?.ToHeaderValue()?.Replace("Bearer ", string.Empty));
        Assert.Equal(2, ((IDictionary<string, object?>)config.Params!)["page"]);
        Assert.Equal("payload", config.Body);
        Assert.Equal(AxiosContentType.Json, config.ContentType);
        Assert.Equal(TimeSpan.FromSeconds(3), config.Timeout);
        Assert.Equal(TimeSpan.FromSeconds(9), config.Resilience.TotalTimeout);
        Assert.Equal(ResponseType.Text, config.ResponseType);
        Assert.Equal(4096, config.Limits.MaxResponseBytes);
        Assert.Equal(2, config.Resilience.Retry.Policy!.MaxRetries);
        Assert.Equal(4, ((CircuitBreaker)config.Resilience.Circuit.Policy!).FailureThreshold);
        Assert.True(config.Resilience.Idempotency.Enabled);
        Assert.Equal("key-1", config.Resilience.Idempotency.Key);
    }

    [Fact]
    public void WithUrl_RejectsNullOrBlank()
    {
        var config = new AxiosConfig();

        // null 与空白走同一条拒绝分支：url 是必填项，要请求 baseAddress 本身请传 "/"。
        Assert.Throws<ArgumentException>(() => config.WithUrl(null!));
        Assert.Throws<ArgumentException>(() => config.WithUrl("   "));
    }

    [Fact]
    public void WithRetry_UsesExponentialWithGivenBaseDelay()
    {
        var policy = (RetryPolicy)new AxiosConfig().WithRetry(4, TimeSpan.FromMilliseconds(75)).Resilience.Retry.Policy!;

        Assert.Equal(4, policy.MaxRetries);
        Assert.Equal(TimeSpan.FromMilliseconds(75), policy.Delay);
        Assert.Equal(2d, policy.BackoffFactor);
        Assert.True(policy.Jitter);
    }

    [Fact]
    public void WithRetry_DefaultBaseDelayIs200ms()
    {
        var policy = (RetryPolicy)new AxiosConfig().WithRetry(1).Resilience.Retry.Policy!;

        Assert.Equal(TimeSpan.FromMilliseconds(200), policy.Delay);
    }

    [Fact]
    public void WithoutRetry_And_WithoutCircuitBreaker_WriteExplicitNull()
    {
        var config = new AxiosConfig()
            .WithRetry(3)
            .WithCircuitBreaker(3, TimeSpan.FromSeconds(1))
            .WithoutRetry()
            .WithoutCircuitBreaker();

        Assert.Null(config.Resilience.Retry.Policy);
        Assert.Null(config.Resilience.Circuit.Policy);
    }

    [Fact]
    public async Task ChainedConfig_ReachesTheWire()
    {
        await using var server = TestHttpServer.Start(_ => Json());

        using var http = new AxiosClient(new AxiosConfig { BaseAddress = server.Url });

        var response = await http.RequestAsync<string>(new AxiosConfig()
            .WithUrl("items")
            .WithMethod(HttpMethod.Post)
            .WithHeader("X-Trace", "trace-1")
            .WithBearer("demo-token")
            .WithQuery("page", 2)
            .WithBody("""{"a":1}""")
            .WithContentType(AxiosContentType.Json)
            .WithResponseType(ResponseType.Text));

        var request = server.Received[0];
        Assert.Equal("POST", request.Method);
        Assert.Equal("/items", request.Path);
        Assert.Equal("page=2", request.Query);
        Assert.Equal("trace-1", request.Headers["X-Trace"]);
        Assert.Equal("Bearer demo-token", request.Headers["Authorization"]);
        Assert.Equal("""{"a":1}""", Encoding.UTF8.GetString(request.Body));
        Assert.Equal(200, response.Status);
    }

    [Fact]
    public async Task WithParams_FlattensLikeParamsProperty()
    {
        await using var server = TestHttpServer.Start(_ => Json());

        using var http = new AxiosClient(new AxiosConfig { BaseAddress = server.Url });

        await http.RequestAsync(new AxiosConfig()
            .WithUrl("search")
            .WithParams(new { page = 2, ids = new[] { 1, 2 } }));

        Assert.Equal("page=2&ids[]=1&ids[]=2", server.Received[0].Query);
    }

    [Fact]
    public async Task WithoutHeader_RemovesInstanceDefaultHeader()
    {
        await using var server = TestHttpServer.Start(_ => Json());

        using var http = new AxiosClient(new AxiosConfig { BaseAddress = server.Url });
        http.Defaults.Headers.Set("X-Instance", "keep-me");

        await http.RequestAsync(new AxiosConfig().WithUrl("x").WithoutHeader("X-Instance"));

        Assert.False(server.Received[0].Headers.ContainsKey("X-Instance"));
    }

    [Fact]
    public async Task WithoutRetry_OverridesInstanceDefaultPolicy()
    {
        var attempts = 0;
        await using var server = TestHttpServer.Start(_ =>
        {
            var current = Interlocked.Increment(ref attempts);
            return current == 1
                ? new TestResponse(503, Body: Encoding.UTF8.GetBytes("{}"))
                : Json();
        });

        using var http = new AxiosClient(new AxiosConfig { BaseAddress = server.Url }
            .WithRetry(3, TimeSpan.FromMilliseconds(5)));

        await Assert.ThrowsAsync<AxiosException>(() => http.RequestAsync(new AxiosConfig()
            .WithUrl("x")
            .WithoutRetry()));

        Assert.Equal(1, attempts);
    }

    [Fact]
    public async Task WithRetry_RetriesOnInstanceWithoutDefaultPolicy()
    {
        var attempts = 0;
        await using var server = TestHttpServer.Start(_ =>
        {
            var current = Interlocked.Increment(ref attempts);
            return current <= 2
                ? new TestResponse(503, Body: Encoding.UTF8.GetBytes("{}"))
                : Json();
        });

        using var http = new AxiosClient(new AxiosConfig { BaseAddress = server.Url });

        var response = await http.RequestAsync(new AxiosConfig()
            .WithUrl("x")
            .WithRetry(3, TimeSpan.FromMilliseconds(5)));

        Assert.Equal(200, response.Status);
        Assert.Equal(3, attempts);
    }

    [Fact]
    public async Task WithMaxResponseBytes_RejectsOversizedBody()
    {
        await using var server = TestHttpServer.Start(_ => new TestResponse(
            Body: new byte[4096],
            ContentType: "application/octet-stream"));

        using var http = new AxiosClient(new AxiosConfig { BaseAddress = server.Url });

        var error = await Assert.ThrowsAsync<AxiosException>(() => http.RequestAsync<byte[]>(new AxiosConfig()
            .WithUrl("big")
            .WithResponseType(ResponseType.ArrayBuffer)
            .WithMaxResponseBytes(1024)));

        Assert.Equal(AxiosException.ErrBadResponse, error.Code);
    }

    [Fact]
    public async Task WithIdempotencyKey_WritesHeader()
    {
        await using var server = TestHttpServer.Start(_ => Json());

        using var http = new AxiosClient(new AxiosConfig { BaseAddress = server.Url });

        await http.RequestAsync(new AxiosConfig().WithUrl("x").WithIdempotencyKey("key-abc"));

        Assert.Equal("key-abc", server.Received[0].Headers["Idempotency-Key"]);
    }

    /// <summary>实例默认开了幂等键时，链上的 <c>WithoutIdempotencyKey</c> 必须把它压住。</summary>
    [Fact]
    public async Task WithoutIdempotencyKey_OverridesInstanceDefault()
    {
        await using var server = TestHttpServer.Start(_ => Json());

        using var http = new AxiosClient(new AxiosConfig { BaseAddress = server.Url }
            .WithIdempotencyKey("instance-key"));

        await http.RequestAsync(new AxiosConfig().WithUrl("x").WithoutIdempotencyKey());

        Assert.False(server.Received[0].Headers.ContainsKey("Idempotency-Key"));
    }

    [Fact]
    public async Task WithBearer_ConflictsWithExplicitAuthorizationHeader()
    {
        await using var server = TestHttpServer.Start(_ => Json());

        using var http = new AxiosClient(new AxiosConfig { BaseAddress = server.Url });

        var error = await Assert.ThrowsAsync<AxiosException>(() => http.RequestAsync(new AxiosConfig()
            .WithUrl("x")
            .WithBearer("token")
            .WithHeader("Authorization", "Bearer other")));

        Assert.Equal(AxiosException.ErrBadOptionValue, error.Code);
    }
}
