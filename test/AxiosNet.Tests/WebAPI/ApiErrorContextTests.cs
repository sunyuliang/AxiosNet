using AxiosNet.WebAPI;

namespace AxiosNet.Tests.WebAPI;

/// <summary>
/// <see cref="ApiErrorContext"/> 的分支边界：<c>Body</c> 的五种正文形态、
/// <c>TryReadAsync</c> 的三条提前返回（已强类型 / 空正文 / 解析失败）。
/// </summary>
/// <remarks>
/// 这几种形态只在「错误体恰好不是普通 JSON 对象」时出现，走真实服务器很难稳定命中，
/// 因此直接构造上下文：<see cref="AxiosException.FromResponse"/> 是内部入口，
/// 与客户端错误路径产出的实例同构（<c>Response</c> / <c>Config</c> 都已就位）。
/// </remarks>
public sealed class ApiErrorContextTests
{
    // Body：RawText 优先，其次按 Data 的实际形态取文本

    [Fact]
    public void Body_PrefersRawText_WhenItIsPresent()
    {
        var response = new AxiosResponse { Status = 400 };
        response.RawText = "raw-text-wins";

        // Data 也给了值，但 RawText 已经解出来：不得回落到 Data 分支
        response.Data = """{"ignored":true}""";

        Assert.Equal("raw-text-wins", Context(response).Body);
    }

    [Fact]
    public void Body_ReturnsNull_WhenNeitherRawTextNorDataExists()
    {
        var response = new AxiosResponse { Status = 400 };

        Assert.Null(response.RawText);
        Assert.Null(Context(response).Body);
    }

    [Fact]
    public void Body_ReturnsString_WhenDataIsString()
    {
        var response = new AxiosResponse { Status = 400, Data = "plain error" };

        Assert.Equal("plain error", Context(response).Body);
    }

    [Fact]
    public void Body_ReturnsDecodedString_WhenJsonElementHoldsAString()
    {
        using var document = System.Text.Json.JsonDocument.Parse("\"quoted-body\"");
        var response = new AxiosResponse { Status = 400, Data = document.RootElement };

        // JSON 字符串字面量：取字符串值本身，不取带引号的原文
        Assert.Equal("quoted-body", Context(response).Body);
    }

    [Fact]
    public void Body_ReturnsRawJson_WhenJsonElementIsNotAString()
    {
        using var document = System.Text.Json.JsonDocument.Parse("""{"code":"E1","message":"boom"}""");
        var response = new AxiosResponse { Status = 400, Data = document.RootElement };

        Assert.Equal("""{"code":"E1","message":"boom"}""", Context(response).Body);
    }

    [Fact]
    public void Body_DecodesBytes_WhenDataIsByteArray()
    {
        var bytes = "字符错误体"u8.ToArray();
        var response = new AxiosResponse { Status = 400, Data = bytes };

        Assert.Equal("字符错误体", Context(response).Body);
    }

    [Fact]
    public void Body_ReturnsNull_WhenDataIsAnUnsupportedShape()
    {
        // 既不是字符串 / JsonElement / byte[]，也不是 null：没有可靠的文本形态
        var response = new AxiosResponse { Status = 400, Data = 42 };

        Assert.Null(Context(response).Body);
    }

    // TryReadAsync：已强类型 / 空正文 / 解析失败

    [Fact]
    public async Task TryReadAsync_ReturnsDataDirectly_WhenDataIsAlreadyTheTargetType()
    {
        var typed = new ErrorPayload { Code = "E-typed" };
        var response = new AxiosResponse { Status = 400, Data = typed };

        var parsed = await Context(response).TryReadAsync<ErrorPayload>();

        // 同一实例直接返回：不重新解析，也不因正文缺失而丢掉已有的强类型值
        Assert.Same(typed, parsed);
    }

    [Fact]
    public async Task TryReadAsync_ReturnsDefault_WhenBodyIsNull()
    {
        var response = new AxiosResponse { Status = 400 };

        Assert.Null(await Context(response).TryReadAsync<ErrorPayload>());
    }

    [Fact]
    public async Task TryReadAsync_ReturnsDefault_WhenBodyIsWhitespace()
    {
        var response = new AxiosResponse { Status = 400, Data = "   " };

        // 空白正文按「没有错误体」处理，而不是喂给序列化器换一个解析异常
        Assert.Null(await Context(response).TryReadAsync<ErrorPayload>());
    }

    [Fact]
    public async Task TryReadAsync_ReturnsDefault_WhenBodyIsNotValidForTargetType()
    {
        var response = new AxiosResponse { Status = 400, Data = "<html>not json</html>" };

        // 解析失败不得冒泡：调用方要的只是「有没有强类型错误体」这个答案
        Assert.Null(await Context(response).TryReadAsync<ErrorPayload>());
    }

    [Fact]
    public async Task TryReadAsync_ParsesBody_WhenItMatchesTheTargetType()
    {
        var response = new AxiosResponse { Status = 400, Data = """{"code":"E-parsed"}""" };

        var parsed = await Context(response).TryReadAsync<ErrorPayload>();

        Assert.Equal("E-parsed", parsed?.Code);
    }

    [Fact]
    public async Task TryReadAsync_HonoursCancellation()
    {
        var response = new AxiosResponse { Status = 400, Data = """{"code":"E1"}""" };
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            async () => await Context(response).TryReadAsync<ErrorPayload>(cts.Token));
    }

    // 上下文的其余投影

    [Fact]
    public void Context_ProjectsStatusConfigAndRequestType()
    {
        var config = new AxiosConfig();
        var request = new object();
        var response = new AxiosResponse { Status = 503, StatusText = "Service Unavailable" };
        var error = AxiosException.FromResponse(config, request: null, response, maxRedirects: 0);

        var context = new ApiErrorContext(request, error);

        Assert.Equal(503, context.Status);
        Assert.Same(config, context.Config);
        Assert.Same(response, context.Response);
        Assert.Equal(typeof(object), context.RequestType);
        Assert.Same(request, context.Request);
        Assert.Same(error, context.Error);
    }

    [Fact]
    public async Task TryReadAsync_ReturnsDefault_WhenParsedValueIsNotTheTargetType()
    {
        // JSON 数组可以解析成功，但结果不是 ErrorPayload：必须落到 default 而不是强转
        var response = new AxiosResponse { Status = 400, Data = "[1,2,3]" };

        Assert.Null(await Context(response).TryReadAsync<ErrorPayload>());
    }

    [Fact]
    public void Body_DecodesBytes_WithDeclaredCharSet()
    {
        // 字节体 + 响应头声明 charset：解码口径取自 Response.CharSet。
        // 用 latin1（.NET Core 内置）而非 gb2312：后者需要额外注册编码提供程序。
        var bytes = System.Text.Encoding.GetEncoding("iso-8859-1").GetBytes("café");
        var response = new AxiosResponse { Status = 400, Data = bytes };
        var config = new AxiosConfig
        {
            Response = new AxiosResponseInfo(
                400,
                "Bad Request",
                new Dictionary<string, IEnumerable<string>>(),
                "text/plain; charset=iso-8859-1")
        };

        var error = AxiosException.FromResponse(config, request: null, response, maxRedirects: 0);

        // 若按 UTF-8 解会得到乱码，说明确实是按声明的 charset 解码
        Assert.Equal("café", new ApiErrorContext(new object(), error).Body);
    }

    private static ApiErrorContext Context(AxiosResponse response)
    {
        var error = AxiosException.FromResponse(new AxiosConfig(), request: null, response, maxRedirects: 0);
        return new ApiErrorContext(new object(), error);
    }

    private sealed class ErrorPayload
    {
        public string? Code { get; set; }
    }
}
