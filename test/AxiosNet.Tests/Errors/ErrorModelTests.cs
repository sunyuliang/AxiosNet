
using AxiosNet.Pooling;
using AxiosNet.Serialization;
using AxiosNet.Tests.Infrastructure;
using AxiosNet.WebAPI;
using AxiosNet.WebAPI.Attributes;
using System.Diagnostics;
using System.Globalization;
using System.Net.Http.Headers;
using System.Net.Security;
using System.Net;
using System.Security.Authentication;
using System.Text.Json.Serialization;
using System.Text.Json;
using System.Text;

namespace AxiosNet.Tests.Errors;

/// <summary>
/// 统一错误模型：稳定 `Code`、状态与响应快照、回调异常归一、配置错误携带 config。
/// </summary>
/// <remarks>
/// `Timeout_ThrowsECONNABORTED_Quickly` 断言的是「一次尝试的超时必须尽快生效」，
/// 与其它集合并行跑时会被抢走 CPU 与线程池线程而超预算，故整类进 <see cref="TimingCollection"/> 独占运行（约 3 秒）。
/// </remarks>
[Collection(TimingCollection.Name)]
public sealed class ErrorModelTests
{
    [Fact]
    public async Task ErrorContext_Body_DecodesByteArrayWithDeclaredCharset()
    {
        // 0xE9 在 iso-8859-1 下是 é，不能按 UTF-8 解成替换字符。
        var body = new byte[] { (byte)'{', 0xE9, (byte)'}' };
        await using var server = TestHttpServer.Start(
            _ => new TestResponse(StatusCode: 500, Body: body, ContentType: "application/json; charset=iso-8859-1"));
        var factory = new CapturingErrorFactory();
        using var client = new ApiClient(server.Url) { ErrorFactory = factory };

        await Assert.ThrowsAsync<AxiosException>(() => client.RequestFullAsync(new ByteBodyErrorRequest()));

        Assert.NotNull(factory.Captured);
        Assert.Equal("{é}", factory.Captured!.Body);
    }

    [Fact]
    public async Task RequestBodySerializationFailure_IsWrappedAsBadRequest()
    {
        await using var server = TestHttpServer.Start(_ => TestJson.Response(new { ok = true }));
        using var client = new AxiosClient();

        var node = new Node();
        node.Self = node;

        var ex = await Assert.ThrowsAsync<AxiosException>(() => client.PostAsync(server.Url + "x", node));

        Assert.Equal(AxiosException.ErrBadRequest, ex.Code);
        Assert.IsType<JsonException>(ex.Cause);
        Assert.Empty(server.Received);
    }

    [Fact]
    public async Task TransformRequestFailure_IsWrappedAsBadRequest()
    {
        await using var server = TestHttpServer.Start(req => TestJson.Echo(req));
        using var client = new AxiosClient();

        var ex = await Assert.ThrowsAsync<AxiosException>(() => client.PostAsync(
            server.Url + "x",
            new { a = 1 },
            c => c.Serialization.TransformRequest.Add((_, _) => throw new FormatException("bad transform"))));

        Assert.Equal(AxiosException.ErrBadRequest, ex.Code);
        Assert.IsType<FormatException>(ex.Cause);
        Assert.Empty(server.Received);
    }

    [Fact]
    public async Task ErrorStatus_WithUnparsableBody_KeepsStatusAndResponse()
    {
        const string html = "<html><body>Not Found</body></html>";
        await using var server = TestHttpServer.Start(_ => new TestResponse(404, "Not Found", Encoding.UTF8.GetBytes(html), "text/html; charset=utf-8"));

        using var client = new AxiosClient();

        var ex = await Assert.ThrowsAsync<AxiosException>(() => client.GetFullAsync<Person>(server.Url + "missing"));

        Assert.Equal(AxiosException.ErrBadRequest, ex.Code);
        Assert.Equal(404, ex.Status);
        Assert.NotNull(ex.Response);
        Assert.Equal(html, ex.Response!.Data);
    }

    [Fact]
    public async Task OkStatus_WithUnparsableBody_StillThrowsBadResponse()
    {
        await using var server = TestHttpServer.Start(_ => new TestResponse(200, "OK", Encoding.UTF8.GetBytes("<html>not json</html>"), "text/html; charset=utf-8"));

        using var client = new AxiosClient();

        var ex = await Assert.ThrowsAsync<AxiosException>(() => client.GetFullAsync<Person>(server.Url + "x"));

        Assert.Equal(AxiosException.ErrBadResponse, ex.Code);
    }

    [Fact]
    public async Task InvalidJson_ForComplexType_ThrowsAxiosException()
    {
        await using var server = TestHttpServer.Start(_ =>
            new TestResponse(Body: Encoding.UTF8.GetBytes("not-json"), ContentType: "text/plain; charset=utf-8"));
        using var client = new AxiosClient();

        var ex = await Assert.ThrowsAsync<AxiosException>(() => client.GetFullAsync<Person>(server.Url));

        Assert.Equal("ERR_BAD_RESPONSE", ex.Code);
    }

    /// <summary>
    /// 契约：反序列化失败时响应已存在，调用方应能从错误上读到状态码与响应头（见 AxiosException.Response 文档）。
    /// </summary>
    [Fact]
    public async Task DeserializationFailure_ExposesResponseContext()
    {
        await using var server = TestHttpServer.Start(_ => new TestResponse(
            200,
            "OK",
            Encoding.UTF8.GetBytes("{\"name\":\"ok\",\"age\":\"not-an-int\"}"),
            "application/json; charset=utf-8"));
        using var client = new AxiosClient();

        var ex = await Assert.ThrowsAsync<AxiosException>(() => client.GetFullAsync<Person>(server.Url));

        Assert.Equal(AxiosException.ErrBadResponse, ex.Code);
        Assert.NotNull(ex.Response);
        Assert.Equal(200, ex.Response!.Status);
        Assert.Equal("application/json", ex.Response.GetHeader("Content-Type")?.Split(';')[0]);
    }

// validateStatus 只判定一次

    [Fact]
    public async Task ValidateStatus_IsInvokedExactlyOncePerRequest()
    {
        await using var server = TestHttpServer.Start(_ => TestJson.Response(new { ok = true }));
        using var client = new AxiosClient();

        var calls = 0;
        await client.GetAsync(server.Url, c => c.ValidateStatus = _ =>
        {
            calls++;
            return true;
        });

        Assert.Equal(1, calls);
    }

    [Fact]
    public async Task ValidateStatus_IsInvokedOnce_ForErrorStatusToo()
    {
        await using var server = TestHttpServer.Start(_ => TestJson.Response(new { error = true }, statusCode: 500));
        using var client = new AxiosClient();

        var calls = 0;
        var ex = await Assert.ThrowsAsync<AxiosException>(() => client.GetAsync(server.Url, c =>
            c.ValidateStatus = _ =>
            {
                calls++;
                return false;
            }));

        Assert.Equal(AxiosException.ErrBadResponse, ex.Code);
        Assert.Equal(1, calls);
    }

    [Fact]
    public async Task ErrorBody_ForTypedCall_IsLenientlyParsedIntoDefaultInstance()
    {
        await using var server = TestHttpServer.Start(_ => new TestResponse(
            400,
            Body: Encoding.UTF8.GetBytes("{\"error\":\"bad thing\"}"),
            ContentType: "application/json; charset=utf-8"));
        using var client = new AxiosClient();

        var ex = await Assert.ThrowsAsync<AxiosException>(() => client.GetFullAsync<Person>(server.Url));

        // 状态码被拒绝时按宽松口径解析：体里没有 Name / Age，得到的是默认实例而不是 null。
        var data = Assert.IsType<Person>(ex.Response!.Data);
        Assert.Null(data.Name);
        Assert.Equal(0, data.Age);

        // 可信的是原文。
        Assert.Contains("bad thing", ex.ResponseBody, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ValidateStatus_SeesThisResponseContext()
    {
        await using var server = TestHttpServer.Start(_ => new TestResponse(
            200,
            Body: Encoding.UTF8.GetBytes("{\"ok\":true}"),
            Headers: new Dictionary<string, string> { ["X-Trace"] = "abc" },
            ContentType: "application/json; charset=utf-8"));
        using var client = new AxiosClient();

        AxiosResponseInfo? seen = null;
        var response = await client.GetAsync(server.Url, c => c.ValidateStatus = _ =>
        {
            // 按次配置就是本次生效配置：委托里读到的响应上下文属于这一次响应。
            seen = c.Response;
            return true;
        });

        Assert.Equal(200, response.Status);
        Assert.NotNull(seen);
        Assert.Equal(200, seen!.Status);
        Assert.Equal("abc", seen.GetHeader("X-Trace"));
        Assert.Equal("application/json", seen.MediaType);
        Assert.Equal("utf-8", seen.CharSet);
    }

    [Fact]
    public async Task ValidateStatus_ThrowingDelegate_IsNormalizedToAxiosException()
    {
        await using var server = TestHttpServer.Start(_ => TestJson.Response(new { ok = true }));
        using var client = new AxiosClient();

        var ex = await Assert.ThrowsAsync<AxiosException>(() => client.GetAsync(server.Url, c =>
            c.ValidateStatus = _ => throw new InvalidOperationException("validate boom")));

        // 委托异常属于请求管线：错误码 / 配置 / Cause 都按统一错误模型给出，调用方 catch (AxiosException) 接得住。
        Assert.Equal(AxiosException.ErrBadResponse, ex.Code);
        Assert.NotNull(ex.Config);
        Assert.IsType<InvalidOperationException>(ex.Cause);
        Assert.Contains(nameof(AxiosConfig.ValidateStatus), ex.Message, StringComparison.Ordinal);
    }

    /// <summary>短路响应同样走 validateStatus：委托抛错按统一错误模型归一（与网络路径同口径）。</summary>
    [Fact]
    public async Task ValidateStatus_ThrowingDelegate_OnShortCircuit_IsNormalizedToAxiosException()
    {
        using var client = new AxiosClient();

        var ex = await Assert.ThrowsAsync<AxiosException>(() => client.GetAsync("https://example.invalid/short", c =>
        {
            c.ShortCircuit = new AxiosShortCircuit { Status = 200, Body = Encoding.UTF8.GetBytes("{}") };
            c.ValidateStatus = _ => throw new InvalidOperationException("validate boom");
        }));

        Assert.Equal(AxiosException.ErrBadResponse, ex.Code);
        Assert.NotNull(ex.Config);
        Assert.IsType<InvalidOperationException>(ex.Cause);
        Assert.Contains(nameof(AxiosConfig.ValidateStatus), ex.Message, StringComparison.Ordinal);
    }

// 池级错误也带 Config

    [Fact]
    public async Task PoolCapacityError_FromRequest_CarriesConfig()
    {
        await using var server = TestHttpServer.Start(_ => TestJson.Response(new { ok = true }));

        using var pool = new HttpConnectionPool(new ConnectionPoolOptions
        {
            MaxEndpointCount = 1,
            EvictionInterval = TimeSpan.Zero,
            IdleHandlerLifetime = TimeSpan.Zero
        });

        // 先把唯一的 origin 名额占住（另一个 origin 的租约，不发请求）
        using var busy = pool.Lease(new Uri("http://127.0.0.1:1/warmup"));

        using var client = new AxiosClient(pool: pool);
        var ex = await Assert.ThrowsAsync<AxiosException>(() => client.GetAsync(server.Url));

        Assert.Equal(AxiosException.ErrPoolExhausted, ex.Code);
        // 请求期从池里抛出的错误同样要指回本次请求的配置，而不是 Config == null
        Assert.NotNull(ex.Config);
        Assert.Empty(server.Received);
    }

// 超长 URL 的异常消息

    [Fact]
    public void InvalidUrl_WithHugeQuery_DoesNotEmbedWholeUrlInMessage()
    {
        using var client = new AxiosClient(new AxiosConfig { BaseAddress = "http://example.com/" });
        var huge = new string('a', 200_000);

        // 超长 URL 一律报 ERR_INVALID_URL，由库的闸门（UrlBuilder.MaxUrlLength = 65519）保证：
        // .NET 10 之前 Uri 自己会抛，之后 Uri 不再限长，只能靠这道闸门——两个运行时的结果因此一致；
        // 但消息里不该塞进整条 URL（否则一条日志几十万字符）。
        var ex = Assert.Throws<AxiosException>(() => client.GetUri(c =>
        {
            c.Url = "p";
            c.Params = new { q = huge };
        }));

        Assert.Equal(AxiosException.ErrInvalidUrl, ex.Code);
        Assert.True(ex.Message.Length < 1024, $"异常消息长度 {ex.Message.Length}");
        Assert.Contains("truncated", ex.Message);
    }

    [Fact]
    public async Task Status404_ThrowsAxiosException_WithResponseAndBadRequestCode()
    {
        await using var server = TestHttpServer.Start(_ => new TestResponse(404, Body: TestJson.Bytes(new { error = "missing" })));

        using var client = new AxiosClient();
        var config = new AxiosConfig { Url = server.Url + "missing" };

        var ex = await Assert.ThrowsAsync<AxiosException>(() => client.RequestAsync(config));

        Assert.True(ex.IsAxiosError);
        Assert.Equal("ERR_BAD_REQUEST", ex.Code);
        Assert.Equal(404, ex.Response!.Status);
        Assert.Equal("Not Found", ex.Response.StatusText);
        Assert.Equal("missing", ex.Response.Data is JsonElement el ? el.GetProperty("error").GetString() : null);
        Assert.NotNull(ex.Request);
        Assert.Equal(config.Url, ex.Config!.Url);
        Assert.Contains("404", ex.Message);
    }

// 错误消息里的响应正文片段：状态被拒 / 解析失败时，日志应能直接看到服务端原因

    [Fact]
    public async Task Status404_MessageAndResponseBody_CarryServerReason()
    {
        const string body = "{\"error\":\"user not found\",\"requestId\":\"r-1\"}";
        await using var server = TestHttpServer.Start(_ => new TestResponse(404, Body: Encoding.UTF8.GetBytes(body)));
        using var client = new AxiosClient();

        var ex = await Assert.ThrowsAsync<AxiosException>(() => client.GetAsync(server.Url + "users/1"));

        // 只给状态码时日志看不出是哪个业务错误；正文片段要和状态码一起出现。
        Assert.Contains("status code 404", ex.Message);
        Assert.Contains(body, ex.Message);

        // 消息里的片段是截断过的，完整原文走 ResponseBody（与 Response.RawText 同一口径）。
        Assert.Equal(body, ex.ResponseBody);
        Assert.Equal(body, ex.Response!.RawText);
    }

    [Fact]
    public async Task StatusError_HugeBody_IsTruncatedInMessageButKeptWholeInResponseBody()
    {
        // 错误页可能是几十 KB 的 HTML：消息必须有上限，正文另外保留完整一份。
        var body = new string('x', 2_000);
        await using var server = TestHttpServer.Start(_ => new TestResponse(
            502,
            Body: Encoding.UTF8.GetBytes(body),
            ContentType: "text/html; charset=utf-8"));
        using var client = new AxiosClient();

        var ex = await Assert.ThrowsAsync<AxiosException>(() => client.GetAsync(server.Url));

        Assert.Contains("truncated", ex.Message);
        Assert.Contains("2000 chars", ex.Message);
        Assert.True(ex.Message.Length < 1024, $"异常消息长度 {ex.Message.Length}");
        Assert.Equal(body, ex.ResponseBody);
    }

    [Fact]
    public async Task StatusError_MultilineBody_IsFlattenedIntoOneLineMessage()
    {
        var body = "upstream failed\n  at Service.Do\n  at Controller.Handle";
        await using var server = TestHttpServer.Start(_ => new TestResponse(
            500,
            Body: Encoding.UTF8.GetBytes(body),
            ContentType: "text/plain; charset=utf-8"));
        using var client = new AxiosClient();

        var ex = await Assert.ThrowsAsync<AxiosException>(() => client.GetAsync(server.Url));

        // 换行折成空格：多行堆栈不会把一条日志拆成多行；首尾空白仍然去掉。
        Assert.DoesNotContain('\n', ex.Message);
        Assert.DoesNotContain('\r', ex.Message);
        Assert.Contains("upstream failed", ex.Message);
        Assert.Contains("Controller.Handle", ex.Message);
    }

    [Fact]
    public async Task StatusError_WithoutBody_KeepsPlainMessage()
    {
        // 没有正文时不追加正文分隔符：前缀「Request failed with status code 500」保持原样。
        // 新增 method / url / attempt 上下文后，消息会在前缀后追加后缀，故用 Matches 断言前缀边界（防止放过「status code 5000」）。
        await using var server = TestHttpServer.Start(_ => new TestResponse(500));
        using var client = new AxiosClient();

        var ex = await Assert.ThrowsAsync<AxiosException>(() => client.GetAsync(server.Url));

        Assert.Matches(@"^Request failed with status code 500( |$)", ex.Message);

        // 空正文解码为 ""（与 Response.RawText 同口径），不是 null；两者都不该进消息。
        Assert.True(string.IsNullOrEmpty(ex.ResponseBody));
    }

    [Fact]
    public async Task DeserializationFailure_MessageCarriesResponseBody()
    {
        // 200 + 非 JSON：类型不匹配时，原文比异常栈更直接地说明问题。
        const string body = "this is not json";
        await using var server = TestHttpServer.Start(_ => new TestResponse(
            200,
            Body: Encoding.UTF8.GetBytes(body),
            ContentType: "text/plain; charset=utf-8"));
        using var client = new AxiosClient();

        var ex = await Assert.ThrowsAsync<AxiosException>(() => client.GetFullAsync<Person>(server.Url));

        Assert.Equal(AxiosException.ErrBadResponse, ex.Code);
        Assert.Contains("'Person'", ex.Message);
        Assert.Contains(body, ex.Message);
    }

    [Fact]
    public async Task DynamicParseFailure_MessageCarriesResponseBody()
    {
        await using var server = TestHttpServer.Start(_ => new TestResponse(
            200,
            Body: Encoding.UTF8.GetBytes("boom"),
            ContentType: "application/json; charset=utf-8"));
        using var client = new AxiosClient();

        var ex = await Assert.ThrowsAsync<AxiosException>(() => client.GetFullAsync<dynamic>(server.Url));

        Assert.Equal(AxiosException.ErrBadResponse, ex.Code);
        Assert.Contains("dynamic JSON", ex.Message);
        Assert.Contains("boom", ex.Message);
    }

    [Fact]
    public async Task ToJson_IncludesBoundedResponseBodySnippet()
    {
        var body = new string('y', 2_000);
        await using var server = TestHttpServer.Start(_ => new TestResponse(500, Body: Encoding.UTF8.GetBytes(body)));
        using var client = new AxiosClient();

        var ex = await Assert.ThrowsAsync<AxiosException>(() => client.GetAsync(server.Url));
        var json = ex.ToJson();

        // 结构化日志里只看 message 不用再回头翻响应；片段同样有上限，不把快照撑大。
        var snippet = Assert.IsType<string>(json["responseBody"]);
        Assert.Contains("truncated", snippet);
        Assert.Contains("2000 chars", snippet);
        Assert.True(snippet.Length < 1024, $"responseBody 片段长度 {snippet.Length}");
    }

    [Fact]
    public async Task Status500_UsesBadResponseCode()
    {
        await using var server = TestHttpServer.Start(_ => new TestResponse(500));
        using var client = new AxiosClient();

        var ex = await Assert.ThrowsAsync<AxiosException>(() => client.GetAsync(server.Url));

        Assert.Equal("ERR_BAD_RESPONSE", ex.Code);
        Assert.Equal(500, ex.Response!.Status);
    }

    [Fact]
    public async Task ValidateStatus_True_AcceptsAnyStatusCode()
    {
        await using var server = TestHttpServer.Start(_ => new TestResponse(503));
        using var client = new AxiosClient();

        var response = await client.GetAsync(server.Url, c => c.ValidateStatus = _ => true);

        Assert.Equal(503, response.Status);
    }

    [Fact]
    public async Task ValidateStatus_CustomRule_IsRespected()
    {
        await using var server = TestHttpServer.Start(_ => new TestResponse(404));
        using var client = new AxiosClient();

        // 只接受 404
        var response = await client.GetAsync(server.Url, c => c.ValidateStatus = status => status == 404);
        Assert.Equal(404, response.Status);

        await using var server2 = TestHttpServer.Start(_ => new TestResponse(400));
        await Assert.ThrowsAsync<AxiosException>(() => client.GetAsync(server2.Url, c => c.ValidateStatus = status => status == 404));
    }

    [Fact]
    public async Task Timeout_ThrowsECONNABORTED_Quickly()
    {
        await using var server = TestHttpServer.Start(async _ =>
        {
            // 20 秒才回包，必须远大于下面的 5 秒预算，否则分不清「超时生效」与「刚好等到回包」。
            await Task.Delay(20_000);
            return TestJson.Response(new { ok = true });
        });

        using var client = new AxiosClient();
        var stopwatch = Stopwatch.StartNew();

        var ex = await Assert.ThrowsAsync<AxiosException>(() => client.GetAsync(server.Url, c => c.Timeout = TimeSpan.FromMilliseconds(300)));

        stopwatch.Stop();

        Assert.Equal("ECONNABORTED", ex.Code);
        Assert.Contains("timeout", ex.Message);

        // 5 秒：给调度抖动留足余量，又远小于「自己等完」的 20 秒。
        Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(5), $"实际耗时 {stopwatch.Elapsed}，超时未及时生效");
    }

    [Fact]
    public async Task ExternalCancellation_ThrowsERRCANCELED()
    {
        await using var server = TestHttpServer.Start(async _ =>
        {
            await Task.Delay(2_000);
            return TestJson.Response(new { ok = true });
        });

        using var client = new AxiosClient();
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(200));

        var ex = await Assert.ThrowsAsync<AxiosException>(() => client.GetAsync(server.Url, cancellationToken: cts.Token));

        Assert.Equal("ERR_CANCELED", ex.Code);
    }

    [Fact]
    public async Task NetworkError_UsesERRNETWORKCode()
    {
        using var client = new AxiosClient();

        // 未被监听的端口，连接会被拒绝。
        var ex = await Assert.ThrowsAsync<AxiosException>(() => client.GetAsync("http://127.0.0.1:1/unreachable", c => c.Timeout = TimeSpan.FromSeconds(5)));

        Assert.Equal("ERR_NETWORK", ex.Code);
        Assert.NotNull(ex.InnerException);
    }

    [Fact]
    public async Task InstanceDefaultToken_IsRespected_WhenNoPerRequestTokenIsGiven()
    {
        await using var server = TestHttpServer.Start(async _ =>
        {
            await Task.Delay(2_000);
            return TestJson.Response(new { ok = true });
        });

        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(200));
        using var client = new AxiosClient(new AxiosConfig
        {
            BaseAddress = server.Url,
            CancellationToken = cts.Token
        });

        // 不按请求传 token 时应沿用实例默认 token。
        var ex = await Assert.ThrowsAsync<AxiosException>(() => client.GetAsync("slow"));

        Assert.Equal("ERR_CANCELED", ex.Code);
    }

    [Fact]
    public async Task PerRequestToken_TakesPrecedenceOverInstanceDefault()
    {
        await using var server = TestHttpServer.Start(async _ =>
        {
            await Task.Delay(2_000);
            return TestJson.Response(new { ok = true });
        });

        using var defaultCts = new CancellationTokenSource(); // 永不取消
        using var perRequestCts = new CancellationTokenSource(TimeSpan.FromMilliseconds(200));
        using var client = new AxiosClient(new AxiosConfig
        {
            BaseAddress = server.Url,
            CancellationToken = defaultCts.Token
        });

        // 实例默认 token 永不取消，这里应被按请求的 token 取消。
        var ex = await Assert.ThrowsAsync<AxiosException>(() => client.GetAsync("slow", cancellationToken: perRequestCts.Token));

        Assert.Equal("ERR_CANCELED", ex.Code);
    }

    [Fact]
    public async Task TimeoutMessage_OverridesDefaultText()
    {
        await using var server = TestHttpServer.Start(async _ =>
        {
            await Task.Delay(600);
            return TestJson.Response(new { ok = true });
        });
        using var client = new AxiosClient();

        var ex = await Assert.ThrowsAsync<AxiosException>(() => client.GetAsync(
            server.Url + "slow",
            c =>
            {
                c.Timeout = TimeSpan.FromMilliseconds(100);
                c.Observability.TimeoutMessage = "上游响应超时，请稍后重试";
            }));

        Assert.Equal(AxiosException.ErrConnAborted, ex.Code);
        Assert.Equal("上游响应超时，请稍后重试", ex.Message);
    }

    [Fact]
    public async Task Timeout_WithoutMessage_UsesDefaultText()
    {
        await using var server = TestHttpServer.Start(async _ =>
        {
            await Task.Delay(600);
            return TestJson.Response(new { ok = true });
        });
        using var client = new AxiosClient();

        var ex = await Assert.ThrowsAsync<AxiosException>(() => client.GetAsync(server.Url + "slow", c => c.Timeout = TimeSpan.FromMilliseconds(100)));

        Assert.Equal(AxiosException.ErrConnAborted, ex.Code);
        Assert.False(ex.IsTotalTimeoutExceeded);   // 发出之后才超时：不算「预算耗尽没发出」
        Assert.Contains("timeout of 100ms exceeded", ex.Message);
    }

    [Fact]
    public async Task AxiosException_ExposesStatusAndSerializableSnapshot()
    {
        await using var server = TestHttpServer.Start(_ => TestJson.Response(new { message = "nope" }, statusCode: 404));
        using var client = new AxiosClient();

        var ex = await Assert.ThrowsAsync<AxiosException>(() => client.GetAsync(server.Url + "missing"));

        Assert.Equal(404, ex.Status);
        Assert.True(ex.IsAxiosError);
        Assert.Equal(AxiosException.ErrBadRequest, ex.Code);

        var json = ex.ToJson();
        Assert.Equal("AxiosError", json["name"]);
        Assert.Equal("ERR_BAD_REQUEST", json["code"]);
        Assert.Equal(404, json["status"]);
        Assert.Equal("GET", json["method"]);
        Assert.EndsWith("/missing", (string)json["url"]!);
        Assert.Equal(true, json["isAxiosError"]);
    }

    [Fact]
    public void ErrorCodeConstants_MatchAxiosStrings()
    {
        Assert.Equal("ERR_BAD_REQUEST", AxiosException.ErrBadRequest);
        Assert.Equal("ERR_BAD_RESPONSE", AxiosException.ErrBadResponse);
        Assert.Equal("ECONNABORTED", AxiosException.ErrConnAborted);
        Assert.Equal("ERR_NETWORK", AxiosException.ErrNetwork);
        Assert.Equal("ERR_CANCELED", AxiosException.ErrCanceled);
        Assert.Equal("ERR_INVALID_URL", AxiosException.ErrInvalidUrl);
        Assert.Equal("ERR_BAD_OPTION_VALUE", AxiosException.ErrBadOptionValue);

        // 库里自定义的错误码（axios 没有对应项，命名沿用同一风格）
        Assert.Equal("ERR_QUEUE_TIMEOUT", AxiosException.ErrQueueTimeout);
        Assert.Equal("ERR_QUEUE_FULL", AxiosException.ErrQueueFull);
    }

    [Fact]
    public async Task StaticHelpers_DetectAxiosErrorAndCancellation()
    {
        using var client = new AxiosClient();
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var ex = await Assert.ThrowsAsync<AxiosException>(() => client.GetAsync("http://127.0.0.1:1/never", cancellationToken: cts.Token));

        Assert.True(Axios.IsAxiosError(ex));
        Assert.True(Axios.IsCancel(ex));
        Assert.Equal(AxiosException.ErrCanceled, ex.Code);

        Assert.False(Axios.IsAxiosError(new InvalidOperationException()));
        Assert.False(Axios.IsCancel(new InvalidOperationException()));
        Assert.True(Axios.IsCancel(new OperationCanceledException()));
    }

    [Fact]
    public async Task GenericStreamRequest_WithTextResponseType_IsWrappedAsBadResponse()
    {
        // 泛型参数与显式 responseType 不匹配时，走统一错误模型而不是漏出 InvalidCastException。
        await using var server = TestHttpServer.Start(_ => TestJson.Response(new { ok = true }));
        using var client = new AxiosClient();

        var ex = await Assert.ThrowsAsync<AxiosException>(() => client.GetFullAsync<Stream>(server.Url + "x", c => c.ResponseType = ResponseType.Text));

        Assert.Equal(AxiosException.ErrBadResponse, ex.Code);
        Assert.Contains("Stream", ex.Message);
    }

    [Fact]
    public async Task GenericStreamRequest_WithArrayBufferResponseType_IsWrappedAsBadResponse()
    {
        await using var server = TestHttpServer.Start(_ => TestJson.Response(new { ok = true }));
        using var client = new AxiosClient();

        var ex = await Assert.ThrowsAsync<AxiosException>(() => client.GetFullAsync<Stream>(server.Url + "x", c => c.ResponseType = ResponseType.ArrayBuffer));

        Assert.Equal(AxiosException.ErrBadResponse, ex.Code);
        Assert.Contains("Stream", ex.Message);
    }

    [Fact]
    public async Task GenericStreamRequest_WithoutExplicitResponseType_StillWorks()
    {
        // 未显式配置 responseType 时，<Stream> 自动切流式。
        await using var server = TestHttpServer.Start(_ => TestJson.Response(new { ok = true }));
        using var client = new AxiosClient();

        await using var stream = (await client.GetFullAsync<Stream>(server.Url + "x")).Data!;

        using var reader = new StreamReader(stream);
        Assert.Equal("{\"ok\":true}", await reader.ReadToEndAsync());
    }

// L11：ERR_INVALID_URL / ERR_BAD_OPTION_VALUE 携带 Config

    [Fact]
    public async Task InvalidUrl_ErrorCarriesConfig()
    {
        using var client = new AxiosClient();
        var config = new AxiosConfig { Url = "/relative-without-base" };

        var ex = await Assert.ThrowsAsync<AxiosException>(() => client.RequestAsync(config));

        Assert.Equal(AxiosException.ErrInvalidUrl, ex.Code);
        // 挂上的是合并后的生效配置（与 axios error.config 一致）
        Assert.NotNull(ex.Config);
        Assert.Equal("/relative-without-base", ex.Config!.Url);
    }

    [Fact]
    public async Task InvalidOption_ErrorCarriesConfig()
    {
        await using var server = TestHttpServer.Start(_ => TestJson.Response(new { ok = true }));
        using var client = new AxiosClient();

        var ex = await Assert.ThrowsAsync<AxiosException>(() =>
            client.GetAsync(server.Url + "x", c => c.Timeout = TimeSpan.FromSeconds(-1)));

        Assert.Equal(AxiosException.ErrBadOptionValue, ex.Code);
        Assert.NotNull(ex.Config);
    }

    [Fact]
    public void PoolOptionError_FromClientConstructor_CarriesDefaults()
    {
        var defaults = new AxiosConfig { BaseAddress = "http://127.0.0.1:1/" };
        var options = new AxiosClientOptions
        {
            Pool = new ConnectionPoolOptions { MaxConnectionsPerServer = 0 },
        };

        var ex = Assert.Throws<AxiosException>(() => new AxiosClient(defaults, options));

        // 构造期错误带的是实例自己那份默认值快照（构造时复制），内容与调用方传入的一致。
        Assert.Equal(AxiosException.ErrBadOptionValue, ex.Code);
        Assert.NotNull(ex.Config);
        Assert.Equal(defaults.BaseAddress, ex.Config!.BaseAddress);
    }

// 测试辅助


    /// <summary>固定应答的离线 Handler（回放语义用例只需要一条稳定的响应）。</summary>
    private sealed class RecordingHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, HttpResponseMessage> _respond;

        public RecordingHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) => _respond = respond;

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
            => Task.FromResult(_respond(request));
    }


    /// <summary>捕获错误上下文后放行（返回 null = 仍抛原始 AxiosException）。</summary>
    private sealed class CapturingErrorFactory : IApiErrorFactory
    {
        public ApiErrorContext? Captured { get; private set; }

        public ValueTask<Exception?> CreateAsync(ApiErrorContext context, CancellationToken cancellationToken)
        {
            Captured = context;
            return new ValueTask<Exception?>((Exception?)null);
        }
    }


    [Get("/err")]
    public sealed class ByteBodyErrorRequest : IApiRequest<byte[]>
    {
    }

    private sealed class Node
    {
        public Node? Self { get; set; }
    }

    /// <summary>把请求挡在 <see cref="TaskCompletionSource"/> 之后的测试 Handler。</summary>
    private sealed class GatedHandler : HttpMessageHandler
    {
        private readonly TaskCompletionSource _gate;

        public GatedHandler(TaskCompletionSource gate) => _gate = gate;

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            await _gate.Task.ConfigureAwait(false);

            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("{\"ok\":true}", Encoding.UTF8, "application/json"),
                RequestMessage = request
            };
        }
    }
}
