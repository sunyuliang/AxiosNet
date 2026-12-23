using System.Text;
using AxiosNet.Internal.Response;
using AxiosNet.Tests.Infrastructure;

namespace AxiosNet.Tests.Regression;

/// <summary>
/// 正文解码的独立对拍：期望文本全部由用例手写（不调用被测的解码器、也不拿旧实现当参照），
/// 因此「新旧实现一起错」也能被抓到 —— 这一层与「与旧实现对拍」互补。
/// </summary>
/// <remarks>
/// 重点打 <c>ConvertBody</c> 收敛后最容易退化的两处：
/// ① 字符集缓存（<c>Conversion.GetCharSet</c>）只在第一次解析，后续分支必须复用同一结果；
/// ② 解析失败与 lenient 回退走的 <c>EnsureText</c> 必须与成功路径解出成同一份文本。
/// </remarks>
public sealed class ResponseBodyDecodeOracleTests
{
    /// <summary>Latin-1 的 <c>café</c>：第 4 字节 <c>0xE9</c> 在 UTF-8 下非法，只有按 iso-8859-1 解才对。</summary>
    private static readonly byte[] Latin1Cafe = { 0x63, 0x61, 0x66, 0xE9 };

    /// <summary>UTF-16LE + BOM 的 <c>{"a":1}</c>。</summary>
    private static readonly byte[] Utf16LeJson = new byte[] { 0xFF, 0xFE }
        .Concat(Encoding.Unicode.GetBytes("{\"a\":1}"))
        .ToArray();

    /// <summary>UTF-16BE + BOM 的 <c>{"a":1}</c>。</summary>
    private static readonly byte[] Utf16BeJson = new byte[] { 0xFE, 0xFF }
        .Concat(Encoding.BigEndianUnicode.GetBytes("{\"a\":1}"))
        .ToArray();

    /// <summary>UTF-8 BOM + <c>{"a":1}</c>。</summary>
    private static readonly byte[] Utf8BomJson = new byte[] { 0xEF, 0xBB, 0xBF }
        .Concat(Encoding.UTF8.GetBytes("{\"a\":1}"))
        .ToArray();

    /// <summary>非法 UTF-8：<c>ab</c> + 落单的 <c>0x80</c> + <c>cd</c>。</summary>
    private static readonly byte[] BrokenUtf8 = { 0x61, 0x62, 0x80, 0x63, 0x64 };

    /// <summary>全角空格（U+3000）的 UTF-8 字节：字节级判空认不出，只有解码后按字符判才认。</summary>
    private static readonly byte[] FullWidthSpace = Encoding.UTF8.GetBytes("\u3000");

    /// <summary>
    /// 成功路径：<c>Data</c> 与 <c>out rawText</c> 必须同时等于手写期望值。
    /// 任何一处字符集缓存丢解，都会落到 UTF-8 兜底并解出替换字符。
    /// </summary>
    [Theory]
    [InlineData("latin1", "text/plain; charset=iso-8859-1", null, typeof(string), ResponseType.Json, "café")]
    [InlineData("latin1", "text/plain; charset=iso-8859-1", null, typeof(object), ResponseType.Json, "café")]
    [InlineData("latin1", "text/plain; charset=utf-8", "iso-8859-1", typeof(string), ResponseType.Json, "café")]
    [InlineData("utf16le", "application/json; charset=utf-16", null, typeof(string), ResponseType.Json, "{\"a\":1}")]
    [InlineData("utf16le", "application/json", null, typeof(string), ResponseType.Json, "{\"a\":1}")]
    [InlineData("utf16be", "application/json", null, typeof(string), ResponseType.Json, "{\"a\":1}")]
    [InlineData("utf8bom", "application/json; charset=utf-8", null, typeof(string), ResponseType.Json, "{\"a\":1}")]
    [InlineData("broken", "text/plain; charset=utf-8", null, typeof(string), ResponseType.Json, "ab\uFFFDcd")]
    public void SuccessPath_TextAndDataMatchHandWrittenOracle(
        string payloadKey,
        string contentType,
        string? forcedEncoding,
        Type dataType,
        ResponseType responseType,
        string expected)
    {
        var config = new AxiosConfig { ResponseType = responseType };
        if (forcedEncoding is not null)
        {
            config.Serialization.TextEncoding = Encoding.GetEncoding(forcedEncoding);
        }

        var data = ResponseReader.ConvertBody(
            config, null, dataType, PayloadOf(payloadKey), contentType, lenient: false, out var rawText);

        Assert.Equal(expected, rawText);
        Assert.Equal(expected, data);
    }

    /// <summary>
    /// 解析失败路径：文本由 <c>catch</c> 分支补齐，必须与成功路径解出同一份（同一字符集口径）。
    /// 这里用「目标类型是对象、正文不是 JSON」制造失败，再按 latin-1 校验原文。
    /// </summary>
    [Fact]
    public void FailurePath_TextUsesTheDeclaredCharSet()
    {
        var config = new AxiosConfig { ResponseType = ResponseType.Json };

        var error = Assert.Throws<AxiosException>(() => ResponseReader.ConvertBody(
            config, null, typeof(Dictionary<string, string>), Latin1Cafe, "application/json; charset=iso-8859-1", lenient: false, out _));

        Assert.Equal(AxiosException.ErrBadResponse, error.Code);

        // 错误消息里的正文片段同样按声明的字符集解码，不能是替换字符。
        Assert.Contains("café", error.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// lenient 回退：解析失败一律交回解码后的原文，且与声明字符集一致。
    /// </summary>
    [Theory]
    [InlineData(typeof(Dictionary<string, string>))]
    [InlineData(typeof(int))]
    [InlineData(typeof(DayOfWeek))]
    public void LenientFallback_TextUsesTheDeclaredCharSet(Type dataType)
    {
        var config = new AxiosConfig { ResponseType = ResponseType.Json };

        var data = ResponseReader.ConvertBody(
            config, null, dataType, Latin1Cafe, "application/json; charset=iso-8859-1", lenient: true, out var rawText);

        Assert.Equal("café", rawText);
        Assert.Equal("café", Assert.IsType<string>(data));
    }

    /// <summary>
    /// 字节级判空认不出全角空格：<c>Data</c> 给 <c>null</c>，但原文仍是那一个字符（不是空串、不是替换字符）。
    /// </summary>
    [Fact]
    public void FullWidthSpaceOnly_IsNullDataButKeepsExactText()
    {
        var config = new AxiosConfig { ResponseType = ResponseType.Json };

        var data = ResponseReader.ConvertBody(
            config, null, typeof(object), FullWidthSpace, "text/plain; charset=utf-8", lenient: false, out var rawText);

        Assert.Null(data);
        Assert.Equal("\u3000", rawText);
    }

    /// <summary>
    /// 字节形态不参与解码：<c>byte[]</c> 与 <c>ArrayBuffer</c> 下 <c>rawText</c> 恒 <c>null</c>，
    /// 且 <c>Data</c> 就是入参那块数组（不复制）。
    /// </summary>
    [Theory]
    [InlineData(ResponseType.Json, typeof(byte[]))]
    [InlineData(ResponseType.ArrayBuffer, typeof(byte[]))]
    [InlineData(ResponseType.ArrayBuffer, typeof(object))]
    public void ByteBranches_NeverDecode(ResponseType responseType, Type dataType)
    {
        var config = new AxiosConfig { ResponseType = responseType };

        var data = ResponseReader.ConvertBody(
            config, null, dataType, Latin1Cafe, "application/json; charset=iso-8859-1", lenient: true, out var rawText);

        Assert.Null(rawText);
        Assert.Same(Latin1Cafe, data);
    }

    /// <summary>
    /// 端到端：错误响应的原文按响应声明的字符集解码（不是 UTF-8 兜底），且字节视图一致。
    /// </summary>
    [Fact]
    public async Task ErrorResponse_NonUtf8Body_DecodesByDeclaredCharSet()
    {
        var payload = new byte[] { 0x63, 0x61, 0x66, 0xE9, 0x20, 0x2D, 0x20, 0x6E, 0x6F };

        await using var server = TestHttpServer.Start(_ => new TestResponse
        {
            StatusCode = 400,
            Body = payload,
            ContentType = "text/plain; charset=iso-8859-1"
        });

        using var client = new AxiosClient(new AxiosConfig { BaseAddress = server.Url });

        var error = await Assert.ThrowsAsync<AxiosException>(() => client.GetAsync("x"));

        Assert.Equal(400, error.Response!.Status);
        Assert.Equal("café - no", error.Response.RawText);
        Assert.Equal(payload, error.Response.RawBody!.Value.ToArray());
        Assert.Equal(payload.Length, error.Response.BodyBytes);
    }

    /// <summary>
    /// 端到端：解析失败（状态码放行）时，异常响应里的原文同样按声明的字符集解码。
    /// </summary>
    [Fact]
    public async Task ParseFailure_NonUtf8Body_KeepsDecodedText()
    {
        await using var server = TestHttpServer.Start(_ => new TestResponse
        {
            Body = Latin1Cafe,
            ContentType = "application/json; charset=iso-8859-1"
        });

        using var client = new AxiosClient(new AxiosConfig { BaseAddress = server.Url });

        var error = await Assert.ThrowsAsync<AxiosException>(() => client.GetFullAsync<Dictionary<string, string>>("x"));

        Assert.Equal(AxiosException.ErrBadResponse, error.Code);
        Assert.Equal("café", error.Response!.RawText);
        Assert.Equal(Latin1Cafe, error.Response.RawBody!.Value.ToArray());
    }

    /// <summary>
    /// 端到端：UTF-16 正文（BOM）的成功解析——字节入口解不了，必须落到解码文本入口。
    /// </summary>
    [Fact]
    public async Task Utf16Body_Success_ParsesThroughDecodedText()
    {
        await using var server = TestHttpServer.Start(_ => new TestResponse
        {
            Body = Utf16LeJson,
            ContentType = "application/json; charset=utf-16"
        });

        using var client = new AxiosClient(new AxiosConfig { BaseAddress = server.Url });

        // 成功响应默认不留字节，原文读不到；打开开关后文本必须由同一份字节按 utf-16 派生。
        var response = await client.GetFullAsync<Dictionary<string, int>>("x", c =>
            c.Observability.CaptureRawResponseBody = true);

        Assert.Equal(1, response.Data!["a"]);
        Assert.Equal("{\"a\":1}", response.RawText);
    }

    /// <summary>
    /// 解析失败且正文超过错误体字节上限：字节不再保留，原文只能来自 <c>ConvertBody</c> 的 catch 分支。
    /// 这是「<c>RawText</c> 由 <c>RawBody</c> 惰性派生」唯一不成立的场合，也是那条 catch 的判别点。
    /// </summary>
    [Fact]
    public async Task ParseFailure_OverByteLimit_TextStillComesFromTheCatchBranch()
    {
        var payload = Encoding.ASCII.GetBytes(new string('x', 80 * 1024));

        await using var server = TestHttpServer.Start(_ => new TestResponse
        {
            Body = payload,
            ContentType = "application/json; charset=utf-8"
        });

        using var client = new AxiosClient(new AxiosConfig { BaseAddress = server.Url });

        var error = await Assert.ThrowsAsync<AxiosException>(() => client.GetFullAsync<Dictionary<string, string>>("x"));

        Assert.Equal(AxiosException.ErrBadResponse, error.Code);
        Assert.Null(error.Response!.RawBody);
        Assert.Equal(payload.Length, error.Response.RawText!.Length);
    }

    /// <summary>
    /// transformResponse 失败且正文超过错误体字节上限：与解析失败同一条判据 ——
    /// 原文必须由转换阶段的 catch 补齐，否则 <c>RawText</c> 会退化成 <c>null</c>。
    /// </summary>
    [Fact]
    public async Task TransformFailure_OverByteLimit_TextStillComesFromTheCatchBranch()
    {
        // 必须是合法 JSON 且超过 64 KB：非法 JSON 会在解析阶段就失败，走不到转换阶段。
        var payload = Encoding.ASCII.GetBytes("{\"v\":\"" + new string('y', 80 * 1024) + "\"}");

        await using var server = TestHttpServer.Start(_ => new TestResponse
        {
            Body = payload,
            ContentType = "application/json; charset=utf-8"
        });

        using var client = new AxiosClient(new AxiosConfig { BaseAddress = server.Url });
        client.Defaults.Serialization.TransformResponse.Add((_, _) => throw new InvalidOperationException("boom"));

        var error = await Assert.ThrowsAsync<AxiosException>(() => client.GetFullAsync<Dictionary<string, string>>("x"));

        Assert.Equal(AxiosException.ErrBadResponse, error.Code);
        Assert.Null(error.Response!.RawBody);
        Assert.Equal(payload.Length, error.Response.RawText!.Length);
    }

    /// <summary>按关键字取一份手写载荷。</summary>
    private static byte[] PayloadOf(string key) => key switch
    {
        "latin1" => Latin1Cafe,
        "utf16le" => Utf16LeJson,
        "utf16be" => Utf16BeJson,
        "utf8bom" => Utf8BomJson,
        "broken" => BrokenUtf8,
        _ => throw new ArgumentOutOfRangeException(nameof(key), key, "未知载荷")
    };
}
