using AxiosNet.Tests.Infrastructure;
using AxiosNet.Retry;
using System.Text;

namespace AxiosNet.Tests.Requests;

/// <summary>
/// 响应对象上对外开放的正文：<see cref="AxiosResponse.RawBody"/> 是原始字节的唯一来源，
/// <see cref="AxiosResponse.RawText"/> 由它按 charset 派生；错误、短路、缓存与 <c>byte[]</c> 形态的正文本来就被持有，不额外占内存。
/// </summary>
public sealed class RawResponseCaptureTests
{
    [Fact]
    public async Task SuccessfulResponse_KeepsNeitherTextNorBytes_ByDefault()
    {
        await using var server = TestHttpServer.Start(_ => Json());

        using var client = new AxiosClient(new AxiosConfig { BaseAddress = server.Url });

        var response = await client.GetAsync("x");

        // 正文解析成对象后字节即弃：没有开关就没有字节，也就没有派生文本。
        Assert.Null(response.RawText);
        Assert.Null(response.RawBody);
    }

    [Fact]
    public async Task CaptureRawResponseBody_KeepsTheSameBytesAsTheHook()
    {
        var payload = Encoding.UTF8.GetBytes("{\"name\":\"张三\"}");

        await using var server = TestHttpServer.Start(_ => new TestResponse
        {
            Body = payload,
            ContentType = "application/json; charset=utf-8"
        });

        using var client = new AxiosClient(new AxiosConfig { BaseAddress = server.Url });

        byte[]? hooked = null;
        var response = await client.GetFullAsync<Dictionary<string, string>>("raw", c =>
        {
            c.Observability.CaptureRawResponseBody = true;
            c.Observability.OnRawResponse = (_, bytes) => hooked = bytes.ToArray();
        });

        Assert.NotNull(response.RawBody);
        Assert.Equal(payload, response.RawBody!.Value.ToArray());
        Assert.Equal(hooked, response.RawBody.Value.ToArray());

        // 2xx 打开开关后同样能读原文：文本由同一份字节派生，不再是 null。
        Assert.Equal("{\"name\":\"张三\"}", response.RawText);
    }

    [Fact]
    public async Task ErrorResponse_KeepsTextAndBytes_WithoutOptIn()
    {
        var payload = Encoding.UTF8.GetBytes("missing");

        await using var server = TestHttpServer.Start(_ => new TestResponse
        {
            StatusCode = 404,
            Body = payload,
            ContentType = "text/plain"
        });

        using var client = new AxiosClient(new AxiosConfig { BaseAddress = server.Url });

        var ex = await Assert.ThrowsAsync<AxiosException>(() => client.GetAsync("nope"));

        // 错误响应的字节本来就在手上：文本与字节都能读到，不需要任何开关。
        Assert.Equal("missing", ex.Response!.RawText);
        Assert.Equal(payload, ex.Response.RawBody!.Value.ToArray());
    }

    [Fact]
    public async Task ErrorResponse_WithOptIn_KeepsBoth()
    {
        var payload = Encoding.UTF8.GetBytes("missing");

        await using var server = TestHttpServer.Start(_ => new TestResponse
        {
            StatusCode = 404,
            Body = payload,
            ContentType = "text/plain"
        });

        using var client = new AxiosClient(new AxiosConfig { BaseAddress = server.Url });

        var ex = await Assert.ThrowsAsync<AxiosException>(() => client.GetAsync("nope", c =>
            c.Observability.CaptureRawResponseBody = true));

        Assert.Equal("missing", ex.Response!.RawText);
        Assert.Equal(payload, ex.Response.RawBody!.Value.ToArray());
    }

    [Fact]
    public async Task StreamResponse_HasNoRawBody_EvenWhenOptedIn()
    {
        await using var server = TestHttpServer.Start(_ => new TestResponse
        {
            Body = Encoding.UTF8.GetBytes("streamed"),
            ContentType = "text/plain"
        });

        using var client = new AxiosClient(new AxiosConfig { BaseAddress = server.Url });

        var response = await client.GetAsync("s", c =>
        {
            c.ResponseType = ResponseType.Stream;
            c.Observability.CaptureRawResponseBody = true;
        });

        await using var stream = (Stream)response.Data!;
        using var reader = new StreamReader(stream);

        Assert.Equal("streamed", await reader.ReadToEndAsync());

        // 流式没有完整字节，开开关也不留。
        Assert.Null(response.RawBody);
    }

    [Fact]
    public async Task ShortCircuit_ExposesRawBody_WhenOptedIn()
    {
        using var client = new AxiosClient();

        var payload = Encoding.UTF8.GetBytes("short");
        var response = await client.GetFullAsync<byte[]>("http://short.local/x", c =>
        {
            c.Observability.CaptureRawResponseBody = true;
            c.ShortCircuit = new AxiosShortCircuit { Body = payload, ContentType = "text/plain" };
        });

        Assert.Equal(payload, response.RawBody!.Value.ToArray());
    }

    [Fact]
    public async Task ParseFailure_OnAcceptedStatus_ExposesRawBody_WhenOptedIn()
    {
        var payload = Encoding.UTF8.GetBytes("not-json");

        await using var server = TestHttpServer.Start(_ => new TestResponse
        {
            Body = payload,
            ContentType = "application/json; charset=utf-8"
        });

        using var client = new AxiosClient(new AxiosConfig { BaseAddress = server.Url });

        var ex = await Assert.ThrowsAsync<AxiosException>(() => client.GetFullAsync<Dictionary<string, string>>("bad", c =>
            c.Observability.CaptureRawResponseBody = true));

        Assert.Equal(AxiosException.ErrBadResponse, ex.Code);
        Assert.Null(ex.Response!.Data);
        Assert.Equal("not-json", ex.Response.RawText);
        Assert.Equal(payload, ex.Response.RawBody!.Value.ToArray());
    }

    [Fact]
    public async Task ParseFailure_OnAcceptedStatus_KeepsTextAndBytes_WithoutOptIn()
    {
        var payload = Encoding.UTF8.GetBytes("not-json");

        await using var server = TestHttpServer.Start(_ => new TestResponse
        {
            Body = payload,
            ContentType = "application/json; charset=utf-8"
        });

        using var client = new AxiosClient(new AxiosConfig { BaseAddress = server.Url });

        var ex = await Assert.ThrowsAsync<AxiosException>(() => client.GetFullAsync<Dictionary<string, string>>("bad"));

        Assert.Null(ex.Response!.Data);
        Assert.Equal("not-json", ex.Response.RawText);
        Assert.Equal(payload, ex.Response.RawBody!.Value.ToArray());
    }

    [Fact]
    public async Task ShortCircuit_ParseFailure_KeepsRawTextAndBody()
    {
        using var client = new AxiosClient();
        var payload = Encoding.UTF8.GetBytes("not-json");

        var ex = await Assert.ThrowsAsync<AxiosException>(() => client.GetFullAsync<Dictionary<string, int>>(
            "http://short.local/x",
            c =>
            {
                c.Observability.CaptureRawResponseBody = true;
                c.ShortCircuit = new AxiosShortCircuit { Body = payload, ContentType = "application/json; charset=utf-8" };
            }));

        Assert.Null(ex.Response!.Data);
        Assert.Equal("not-json", ex.Response.RawText);
        Assert.Equal(payload, ex.Response.RawBody!.Value.ToArray());
    }

    [Fact]
    public async Task ShortCircuit_ParseFailure_OverByteLimit_StillKeepsBytes()
    {
        using var client = new AxiosClient();
        var payload = Encoding.ASCII.GetBytes(new string('x', 70 * 1024));

        var ex = await Assert.ThrowsAsync<AxiosException>(() => client.GetFullAsync<int>(
            "http://short.local/x",
            c => c.ShortCircuit = new AxiosShortCircuit { Body = payload, ContentType = "text/plain" }));

        // 短路正文由调用方提供，本来就在内存里：不受错误体 64 KB 上限约束。
        Assert.NotNull(ex.Response!.RawBody);
        Assert.Equal(payload.Length, ex.Response.RawBody.Value.Length);
        Assert.Equal(payload.Length, ex.Response.RawText!.Length);
    }

    [Fact]
    public async Task ShortCircuit_ByteArrayData_ExposesRawBody()
    {
        using var client = new AxiosClient();
        var payload = Encoding.UTF8.GetBytes("data-bytes");

        var response = await client.GetFullAsync<byte[]>("http://short.local/x",
            c => c.ShortCircuit = new AxiosShortCircuit { Data = payload, ContentType = "text/plain" });

        // Data 直接给 byte[]：字节在手上，视图与文本同样给，且不复制。
        Assert.Same(payload, response.Data);
        Assert.Equal(payload, response.RawBody!.Value.ToArray());
        Assert.Equal("data-bytes", response.RawText);
    }

    [Fact]
    public async Task CacheHit_ParseFailure_KeepsRawTextAndBody()
    {
        var payload = Encoding.UTF8.GetBytes("{\"ok\":true}");

        await using var server = TestHttpServer.Start(_ => new TestResponse
        {
            Body = payload,
            ContentType = "application/json; charset=utf-8"
        });

        using var client = new AxiosClient(new AxiosConfig
        {
            BaseAddress = server.Url,
            Caching = new AxiosNet.Cache.AxiosCache(new AxiosNet.Cache.AxiosCacheOptions()),
        });

        await client.GetAsync("x");

        // 第二次命中缓存但不发请求：正文按本次的类型重新解析失败，原文与字节同样要能读到。
        var ex = await Assert.ThrowsAsync<AxiosException>(() => client.GetFullAsync<int>("x", c =>
            c.Observability.CaptureRawResponseBody = true));

        Assert.Single(server.Received);
        Assert.Equal("{\"ok\":true}", ex.Response!.RawText);
        Assert.Equal(payload, ex.Response.RawBody!.Value.ToArray());
    }

    [Fact]
    public async Task TransformFailure_OnAcceptedStatus_KeepsTextAndBytes()
    {
        var payload = Encoding.UTF8.GetBytes("{\"name\":\"ada\"}");

        await using var server = TestHttpServer.Start(_ => new TestResponse
        {
            Body = payload,
            ContentType = "application/json; charset=utf-8"
        });

        using var client = new AxiosClient(new AxiosConfig { BaseAddress = server.Url });
        client.Defaults.Serialization.TransformResponse.Add((_, _) => throw new InvalidOperationException("boom"));

        var ex = await Assert.ThrowsAsync<AxiosException>(() => client.GetFullAsync<Dictionary<string, string>>("bad"));

        Assert.Equal(AxiosException.ErrBadResponse, ex.Code);
        Assert.Null(ex.Response!.Data);
        Assert.Equal("{\"name\":\"ada\"}", ex.Response.RawText);
        Assert.Equal(payload, ex.Response.RawBody!.Value.ToArray());
    }

    [Fact]
    public async Task Retry_FailureResponse_DoesNotCarryThePreviousAttemptsBody()
    {
        var attempt = 0;

        await using var server = TestHttpServer.Start(_ => Interlocked.Increment(ref attempt) == 1
            ? new TestResponse { StatusCode = 500, Body = Encoding.UTF8.GetBytes("FIRST-BODY"), ContentType = "text/plain" }
            : new TestResponse { Body = Encoding.UTF8.GetBytes("not-json"), ContentType = "application/json; charset=utf-8" });

        using var client = new AxiosClient(new AxiosConfig
        {
            BaseAddress = server.Url,
            Resilience = { Retry = { Policy = new RetryPolicy { MaxRetries = 1, Delay = TimeSpan.Zero } } },
        });

        var ex = await Assert.ThrowsAsync<AxiosException>(() => client.GetFullAsync<Dictionary<string, int>>("retry", c =>
            c.Observability.CaptureRawResponseBody = true));

        Assert.Equal(2, attempt);
        Assert.Equal(200, ex.Response!.Status);
        Assert.Equal("not-json", ex.Response.RawText);
        Assert.Equal(Encoding.UTF8.GetBytes("not-json"), ex.Response.RawBody!.Value.ToArray());

        // 正文大小同样是本次尝试的，不是上一次的 "FIRST-BODY"（10 字节）。
        Assert.Equal(Encoding.UTF8.GetBytes("not-json").Length, ex.Response.BodyBytes);
    }

    [Fact]
    public async Task Failover_MirrorSuccess_DoesNotKeepThePrimaryEndpointError()
    {
        var mirrorPayload = Encoding.UTF8.GetBytes("{\"mirror\":true}");

        await using var primary = TestHttpServer.Start(_ => new TestResponse
        {
            StatusCode = 500,
            Body = Encoding.UTF8.GetBytes("PRIMARY-BODY"),
            ContentType = "text/plain"
        });

        await using var mirror = TestHttpServer.Start(_ => new TestResponse
        {
            Body = mirrorPayload,
            ContentType = "application/json; charset=utf-8"
        });

        using var client = new AxiosClient(new AxiosConfig
        {
            BaseAddress = primary.Url,
            Observability = { CaptureRawResponseBody = true },
            Resilience = { Failover = new() { Endpoints = new[] { new Uri(mirror.Url) } } },
        });

        var response = await client.GetFullAsync<Dictionary<string, bool>>("x");

        // 换端点成功：原文 / 字节 / 字节数全部是镜像这一份，不残留主端点 500 的正文。
        Assert.Equal(200, response.Status);
        Assert.True(response.Data!["mirror"]);
        Assert.Equal("{\"mirror\":true}", response.RawText);
        Assert.Equal(mirrorPayload, response.RawBody!.Value.ToArray());
        Assert.Equal(mirrorPayload.Length, response.BodyBytes);
    }

    [Fact]
    public async Task NotModified_Revalidation_ExposesStoredBody_WhenOptedIn()
    {
        var payload = TestJson.Bytes(new Person("ada", 36));

        await using var server = TestHttpServer.Start(request =>
            request.Headers.TryGetValue("If-None-Match", out var etag) && etag == "\"v1\""
                ? new TestResponse(304, Headers: HeaderValues(("ETag", "\"v1\"")))
                : TestJson.Response(new Person("ada", 36), headers: HeaderValues(("ETag", "\"v1\""))));

        using var client = new AxiosClient(new AxiosConfig
        {
            Caching = new AxiosNet.Cache.AxiosCache(new AxiosNet.Cache.AxiosCacheOptions
            {
                TimeToLive = TimeSpan.FromMilliseconds(50)
            }),
            Observability = { CaptureRawResponseBody = true },
        });

        await client.GetFullAsync<Person>(server.Url + "x");
        await Task.Delay(150);

        var revalidated = await client.GetFullAsync<Person>(server.Url + "x");

        // 304 没有正文：RawBody 是缓存里的那一份，文本由它派生，与 Data 同源。
        Assert.Equal(2, server.Received.Count);
        Assert.Equal(200, revalidated.Status);
        Assert.Equal("ada", revalidated.Data!.Name);
        Assert.Equal(Encoding.UTF8.GetString(payload), revalidated.RawText);
        Assert.Equal(payload, revalidated.RawBody!.Value.ToArray());
        Assert.Equal(payload.Length, revalidated.BodyBytes);
    }

    [Fact]
    public async Task SingleFlightSharedFailure_ExposesRawTextAndBody_ToFollower()
    {
        var payload = Encoding.UTF8.GetBytes("missing");
        var release = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var calls = 0;

        await using var server = TestHttpServer.Start(async _ =>
        {
            Interlocked.Increment(ref calls);
            await release.Task;
            return new TestResponse { StatusCode = 404, Body = payload, ContentType = "text/plain" };
        });

        using var client = new AxiosClient(new AxiosConfig
        {
            BaseAddress = server.Url,
            Caching = new AxiosNet.Cache.AxiosCache(new AxiosNet.Cache.AxiosCacheOptions()),
            Observability = { CaptureRawResponseBody = true },
        });

        var leader = client.GetAsync("x");

        for (var i = 0; i < 200 && Volatile.Read(ref calls) == 0; i++)
        {
            await Task.Delay(10);
        }

        Assert.Equal(1, Volatile.Read(ref calls));

        var follower = client.GetAsync("x");
        await Task.Delay(100);
        release.SetResult(true);

        var errors = await Task.WhenAll(CaptureFailure(leader), CaptureFailure(follower));

        // 共享的是领导者的错误正文：跟随者没发请求，但原文与字节一样能读到。
        Assert.Single(server.Received);

        foreach (var error in errors)
        {
            Assert.Equal(404, error.Response!.Status);
            Assert.Equal("missing", error.Response.RawText);
            Assert.Equal(payload, error.Response.RawBody!.Value.ToArray());
        }

        static async Task<AxiosException> CaptureFailure(Task<AxiosResponse> task)
            => await Assert.ThrowsAsync<AxiosException>(() => task);
    }

    [Fact]
    public async Task RejectedStatus_WithCaching_ReleasesTheInternalStoreBuffer()
    {
        await using var server = TestHttpServer.Start(_ => new TestResponse
        {
            Body = Encoding.UTF8.GetBytes("{\"ok\":true}"),
            ContentType = "application/json; charset=utf-8"
        });

        using var client = new AxiosClient(new AxiosConfig
        {
            BaseAddress = server.Url,
            Caching = new AxiosNet.Cache.AxiosCache(new AxiosNet.Cache.AxiosCacheOptions()),
        });

        // 状态码被拒：这条响应不会落库，内部正文缓冲不该跟着异常一起存活。
        var ex = await Assert.ThrowsAsync<AxiosException>(() => client.GetAsync("x", c =>
            c.ValidateStatus = status => status == 201));

        Assert.Equal(200, ex.Response!.Status);
        Assert.Equal("{\"ok\":true}", ex.Response.RawText);
        Assert.Null(ex.Response.RawBodyBuffer);
    }

    [Fact]
    public async Task ErrorResponse_OverByteLimit_KeepsTextButDropsBytes()
    {
        var payload = Encoding.UTF8.GetBytes(new string('x', 80 * 1024));

        await using var server = TestHttpServer.Start(_ => new TestResponse
        {
            StatusCode = 500,
            Body = payload,
            ContentType = "text/plain"
        });

        using var client = new AxiosClient(new AxiosConfig { BaseAddress = server.Url });

        var ex = await Assert.ThrowsAsync<AxiosException>(() => client.GetAsync("big"));

        // 文本始终完整；字节只在小响应上跟随，避免整段错误体常驻内存。
        Assert.Equal(payload.Length, ex.Response!.RawText!.Length);
        Assert.Null(ex.Response.RawBody);
    }

    [Fact]
    public async Task ByteArrayData_AliasesRawBody_WithoutOptIn()
    {
        var payload = Encoding.UTF8.GetBytes("binary");

        await using var server = TestHttpServer.Start(_ => new TestResponse
        {
            Body = payload,
            ContentType = "application/octet-stream"
        });

        using var client = new AxiosClient(new AxiosConfig { BaseAddress = server.Url });

        var response = await client.GetFullAsync<byte[]>("bin");

        // Data 就是那块数组：RawBody 直接别名，不额外占内存，也不需要开关。
        Assert.Equal(payload, response.Data);
        Assert.Equal(payload, response.RawBody!.Value.ToArray());
        Assert.Equal("binary", response.RawText);
    }

    [Fact]
    public async Task ShortCircuit_ExposesRawBody_WithoutOptIn()
    {
        using var client = new AxiosClient();

        var payload = Encoding.UTF8.GetBytes("short");
        var response = await client.GetFullAsync<string>("http://short.local/x", c =>
        {
            c.ShortCircuit = new AxiosShortCircuit { Body = payload, ContentType = "text/plain" };
        });

        // 短路正文由调用方提供，本来就在内存里：视图与文本都直接给。
        Assert.Equal("short", response.Data);
        Assert.Equal(payload, response.RawBody!.Value.ToArray());
        Assert.Equal("short", response.RawText);
    }

    [Fact]
    public async Task StreamResponse_Failure_KeepsSalvagedTextAndBytes()
    {
        var payload = Encoding.UTF8.GetBytes("stream-error");

        await using var server = TestHttpServer.Start(_ => new TestResponse
        {
            StatusCode = 503,
            Body = payload,
            ContentType = "text/plain"
        });

        using var client = new AxiosClient(new AxiosConfig { BaseAddress = server.Url });

        var ex = await Assert.ThrowsAsync<AxiosException>(() => client.GetAsync("s", c =>
            c.ResponseType = ResponseType.Stream));

        // 流式失败没人读正文：抢救到的这一段同时进字节与文本。
        Assert.Equal("stream-error", ex.Response!.RawText);
        Assert.Equal(payload, ex.Response.RawBody!.Value.ToArray());
    }

    [Fact]
    public async Task CacheHit_Success_ExposesRawBodyAndText_WithoutOptIn()
    {
        var payload = Encoding.UTF8.GetBytes("{\"ok\":true}");

        await using var server = TestHttpServer.Start(_ => new TestResponse
        {
            Body = payload,
            ContentType = "application/json; charset=utf-8"
        });

        using var client = new AxiosClient(new AxiosConfig
        {
            BaseAddress = server.Url,
            Caching = new AxiosNet.Cache.AxiosCache(new AxiosNet.Cache.AxiosCacheOptions()),
        });

        await client.GetFullAsync<Dictionary<string, bool>>("x");
        var hit = await client.GetFullAsync<Dictionary<string, bool>>("x");

        // 命中缓存不发请求：正文在缓存条目里，视图零成本。
        Assert.Single(server.Received);
        Assert.Equal(payload, hit.RawBody!.Value.ToArray());
        Assert.Equal("{\"ok\":true}", hit.RawText);
    }

    private static Dictionary<string, string> HeaderValues(params (string Name, string Value)[] pairs)
    {
        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (name, value) in pairs)
        {
            headers[name] = value;
        }

        return headers;
    }

    [Fact]
    public async Task InstanceDefault_IsInherited_AndCanBeTurnedOffPerRequest()
    {
        await using var server = TestHttpServer.Start(_ => Json());

        using var client = new AxiosClient(new AxiosConfig
        {
            BaseAddress = server.Url,
            Observability = { CaptureRawResponseBody = true },
        });

        var inherited = await client.GetAsync("x");
        var cleared = await client.GetAsync("x", c => c.Observability.CaptureRawResponseBody = false);

        Assert.NotNull(inherited.RawBody);
        Assert.Null(cleared.RawBody);
    }

    private static TestResponse Json() => new()
    {
        Body = Encoding.UTF8.GetBytes("{\"ok\":true}"),
        ContentType = "application/json; charset=utf-8"
    };
}
