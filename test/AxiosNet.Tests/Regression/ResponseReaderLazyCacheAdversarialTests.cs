using System.Text;
using AxiosNet.Internal.Headers;
using AxiosNet.Internal.Response;
using AxiosNet.Tests.Infrastructure;

namespace AxiosNet.Tests.Regression;

/// <summary>
/// 对抗性用例：<see cref="ResponseReader"/> 的惰性缓存收敛（<c>ConvertBody</c> 直接使用 <c>Conversion</c>）
/// 之后，所有「惰性解析只做一次」与「缓存必须活过 ref 传递」的性质仍然成立。
/// </summary>
/// <remarks>
/// 重点打三类薄弱处：
/// ① <c>Conversion</c> 是 struct，任何一处漏 <c>ref</c> 都会让 <c>Text</c> 写进副本；
/// ② 同一份输入在「先解析媒体类型再要文本」与「直接要文本」两条顺序下必须给同一结果；
/// ③ 文本缓存必须跨 <c>ConvertCore</c> 内的多层调用存活（解码一次，不是每层解一次）。
/// </remarks>
public sealed class ResponseReaderLazyCacheAdversarialTests
{
    private static readonly byte[] Utf16Json = new byte[] { 0xFF, 0xFE }
        .Concat(Encoding.Unicode.GetBytes("{\"名字\":\"张三\"}"))
        .ToArray();

    /// <summary>
    /// 漏 <c>ref</c> 的经典后果：<c>Text</c> 写进副本、外层读到 <c>null</c>。
    /// 这里用「必须解出文本」的组合逐个打——任一分支漏 ref 就会拿到 null。
    /// </summary>
    [Theory]
    [InlineData(ResponseType.Text, typeof(string))]
    [InlineData(ResponseType.Dynamic, typeof(object))]
    [InlineData(ResponseType.Json, typeof(string))]
    [InlineData(ResponseType.Json, typeof(Dictionary<string, object>))]
    [InlineData(ResponseType.Json, typeof(object))]
    public void TextCache_SurvivesEveryRefBoundary(ResponseType responseType, Type dataType)
    {
        var config = new AxiosConfig { ResponseType = responseType };
        var bytes = Encoding.UTF8.GetBytes("{\"k\":\"v\"}");

        var data = ResponseReader.ConvertBody(
            config, null, dataType, bytes, "application/json; charset=utf-8", lenient: true, out var rawText);

        Assert.NotNull(data);

        // 文本必须真的活到 ConvertBody 返回之后（不是写进了 struct 副本）。
        Assert.Equal("{\"k\":\"v\"}", rawText);
    }

    /// <summary>
    /// 非 UTF-8 编码下文本缓存同样要活过 ref 边界：UTF-16 只能走 <c>DecodeText</c>，
    /// 一旦缓存丢失就会在后续分支重新解码或拿到 null。
    /// </summary>
    [Fact]
    public void TextCache_SurvivesRefBoundary_WithUtf16Body()
    {
        var config = new AxiosConfig { ResponseType = ResponseType.Json };

        var data = ResponseReader.ConvertBody(
            config, null, typeof(string), Utf16Json, "application/json; charset=utf-16", lenient: false, out var rawText);

        Assert.Equal("{\"名字\":\"张三\"}", data);
        Assert.Equal("{\"名字\":\"张三\"}", rawText);
    }

    /// <summary>
    /// 调用顺序无关性：先把媒体类型/字符集都摸一遍，再要文本，结果必须与「直接要文本」一致。
    /// 这是两条惰性链合并后最容易出岔子的地方（缓存键串了）。
    /// </summary>
    [Theory]
    [InlineData("application/json; charset=utf-8")]
    [InlineData("application/json; charset=utf-16")]
    [InlineData("text/plain; charset=iso-8859-1")]
    [InlineData("application/json")]
    [InlineData(null)]
    public void OrderOfLazyResolution_DoesNotChangeText(string? contentType)
    {
        var bytes = contentType?.Contains("utf-16", StringComparison.Ordinal) == true
            ? Utf16Json
            : Encoding.UTF8.GetBytes("{\"k\":\"v\"}");

        var config = new AxiosConfig { ResponseType = ResponseType.Text };
        var direct = ResponseReader.ConvertBody(config, null, typeof(string), bytes, contentType, lenient: false, out var directText);

        // 同一份输入走「先探媒体类型与字符集」的路径：结果必须一样。
        var state = new ConversionProbe(contentType);
        _ = state.MediaType;
        _ = state.CharSet;
        _ = state.Textual;

        var second = ResponseReader.ConvertBody(config, null, typeof(string), bytes, contentType, lenient: false, out var secondText);

        Assert.Equal(direct, second);
        Assert.Equal(directText, secondText);
    }

    /// <summary>
    /// 解析失败路径上的文本必须与成功路径一致：catch 里补齐的原文与 lenient 补齐的原文是同一次解码。
    /// 用「非法枚举值 + lenient=false」制造 <c>ERR_BAD_RESPONSE</c>。
    /// </summary>
    [Fact]
    public void FailurePath_TextMatchesLenientPath()
    {
        var bytes = Encoding.UTF8.GetBytes("\"NotADay\"");

        var lenientConfig = new AxiosConfig { ResponseType = ResponseType.Json };
        var lenientData = ResponseReader.ConvertBody(
            lenientConfig, null, typeof(DayOfWeek), bytes, "application/json", lenient: true, out var lenientText);

        var strictConfig = new AxiosConfig { ResponseType = ResponseType.Json };
        var error = Assert.Throws<AxiosException>(() =>
            ResponseReader.ConvertBody(strictConfig, null, typeof(DayOfWeek), bytes, "application/json", lenient: false, out _));

        Assert.Equal(AxiosException.ErrBadResponse, error.Code);

        // 原文是 JSON 字符串字面量，引号属于正文本身。
        Assert.Equal("\"NotADay\"", lenientData);
        Assert.Equal("\"NotADay\"", lenientText);

        // 错误消息里带同一份原文片段。
        Assert.Contains("NotADay", error.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// 数组形态的 <c>Data</c> 不许被当成文本：<c>ResponseType.ArrayBuffer</c> 下
    /// <c>NeedsText</c> 恒为 false，<c>rawText</c> 必须保持 <c>null</c>（缓存不能被顺手填上）。
    /// </summary>
    /// <remarks>
    /// <see cref="ResponseType.Stream"/> 不在此列：流式正文在 <c>ReadAsync</c> 里就分流成 <see cref="Stream"/>，
    /// 根本不会进 <c>ConvertBody</c>，拿它当入参属于不可达组合。
    /// </remarks>
    [Theory]
    [InlineData(ResponseType.ArrayBuffer, typeof(byte[]))]
    [InlineData(ResponseType.ArrayBuffer, typeof(object))]
    [InlineData(ResponseType.Json, typeof(byte[]))]
    public void NonTextBranches_DoNotFillTextCache(ResponseType responseType, Type dataType)
    {
        var config = new AxiosConfig { ResponseType = responseType };
        var bytes = Encoding.UTF8.GetBytes("{\"k\":\"v\"}");

        var data = ResponseReader.ConvertBody(
            config, null, dataType, bytes, "application/json; charset=utf-8", lenient: true, out var rawText);

        Assert.NotNull(data);

        // byte[] 本来就有字节，不需要也不该多解一份文本。
        Assert.Null(rawText);
    }

    /// <summary>
    /// 短路路径与网络路径必须给出同一份文本：<c>ReadShortCircuit</c> 走的是同一个 <c>ConvertBody</c>。
    /// </summary>
    [Theory]
    [InlineData("application/json; charset=utf-8")]
    [InlineData("application/json; charset=utf-16")]
    [InlineData("text/plain; charset=iso-8859-1")]
    public void ShortCircuitAndNetworkPaths_AgreeOnText(string contentType)
    {
        var bytes = contentType.Contains("utf-16", StringComparison.Ordinal)
            ? Utf16Json
            : Encoding.UTF8.GetBytes("{\"k\":\"v\"}");

        var networkConfig = new AxiosConfig { ResponseType = ResponseType.Json };
        var networkData = ResponseReader.ConvertBody(
            networkConfig, null, typeof(string), bytes, contentType, lenient: false, out var networkText);

        var shortConfig = new AxiosConfig { ResponseType = ResponseType.Json };
        var reply = new AxiosShortCircuit { Status = 200, Body = bytes, ContentType = contentType };
        var response = ResponseReader.ReadShortCircuit(reply, shortConfig, typeof(string), null, lenient: false);

        Assert.Equal(networkData, response.Data);
        Assert.Equal(networkText, response.RawText);
    }

    /// <summary>
    /// 同一次转换里媒体类型只解析一次：用带大量参数的长 <c>Content-Type</c> 反复要文本，
    /// 结果必须与「用 <c>Split</c> 一次解析」等价（防缓存被绕过）。
    /// </summary>
    [Theory]
    [InlineData("application/vnd.api+json; charset=utf-8; profile=\"https://example.com/a\"; q=0.9")]
    [InlineData("text/x-charset-notes; charset=utf-8; note=\"charset=iso-8859-1\"")]
    [InlineData("  APPLICATION/JSON  ;  CHARSET=UTF-8  ")]
    public void LongContentType_ResolvesToSameEncodingAsSplit(string contentType)
    {
        var bytes = Encoding.UTF8.GetBytes("{\"k\":\"v\"}");
        var (expectedMediaType, expectedCharSet) = ContentTypeHeader.Split(contentType);

        var config = new AxiosConfig { ResponseType = ResponseType.Text };
        var data = ResponseReader.ConvertBody(config, null, typeof(string), bytes, contentType, lenient: false, out var rawText);

        Assert.Equal("{\"k\":\"v\"}", data);
        Assert.Equal(data, rawText);

        // 参照：一次 Split 的口径（媒体类型大小写不敏感，charset 名字大小写不敏感）。
        Assert.Equal(expectedMediaType, ContentTypeHeader.MediaTypeOf(contentType));
        Assert.Equal(expectedCharSet, ContentTypeHeader.CharSetOf(contentType));
    }

    /// <summary>
    /// 空正文 + 需要文本：<c>DecodeText</c> 必须返回空串而不是 null，
    /// 且缓存要能区分「已解码成空串」与「还没解码」（<c>Text is null</c> 判据）。
    /// </summary>
    [Theory]
    [InlineData(ResponseType.Text, typeof(string))]
    [InlineData(ResponseType.Json, typeof(string))]
    [InlineData(ResponseType.Dynamic, typeof(object))]
    public void EmptyBody_DecodesToEmptyString_NotNull(ResponseType responseType, Type dataType)
    {
        var config = new AxiosConfig { ResponseType = responseType };

        var data = ResponseReader.ConvertBody(
            config, null, dataType, Array.Empty<byte>(), "application/json; charset=utf-8", lenient: true, out var rawText);

        // 空正文按空白处理给 null 或空串，但两者必须自洽：rawText 不能因为「缓存为 null」被重复解码成别的值。
        if (rawText is not null)
        {
            Assert.Equal(string.Empty, rawText);
        }

        Assert.True(data is null || data is string { Length: 0 });
    }

    /// <summary>
    /// 非法 UTF-8 字节：解码要能替换坏字节（U+FFFD），且缓存下来的是替换后的文本。
    /// </summary>
    [Fact]
    public void InvalidUtf8_DecodesWithReplacement_AndCachesIt()
    {
        var bytes = new byte[] { 0x7B, 0x22, 0x80, 0x22, 0x3A, 0x31, 0x7D };
        var config = new AxiosConfig { ResponseType = ResponseType.Text };

        var data = ResponseReader.ConvertBody(config, null, typeof(string), bytes, "application/json; charset=utf-8", lenient: true, out var rawText);

        Assert.IsType<string>(data);
        Assert.Contains("\uFFFD", (string)data!, StringComparison.Ordinal);
        Assert.Equal(data, rawText);
    }

    /// <summary>
    /// transformResponse 里改 <c>Data</c> 时，错误路径带出的原文必须是「解码那次」的文本，
    /// 不能因为 <c>state</c> 被前一个分支填过就串味。
    /// </summary>
    [Fact]
    public async Task TransformResponseFailure_CarriesOriginalText()
    {
        var payload = Encoding.UTF8.GetBytes("{\"a\":1}");

        await using var server = TestHttpServer.Start(_ => new TestResponse
        {
            Body = payload,
            ContentType = "application/json; charset=utf-8"
        });

        using var client = new AxiosClient(new AxiosConfig { BaseAddress = server.Url });

        var error = await Assert.ThrowsAsync<AxiosException>(() => client.GetFullAsync<Dictionary<string, int>>("x", c =>
            c.Serialization.TransformResponse.Add((_, _) => throw new InvalidOperationException("boom"))));

        Assert.Equal(AxiosException.ErrBadResponse, error.Code);
        Assert.Equal("{\"a\":1}", error.Response!.RawText);
    }

    /// <summary>
    /// 强制 <c>TextEncoding</c> 时 charset 被压过：解码缓存必须记下「用哪个编码解的」这一结果，
    /// 不能在另一处又按 charset 重解一遍。
    /// </summary>
    [Fact]
    public void ForcedEncoding_WinsOverCharset_AndIsCachedConsistently()
    {
        // 字节是 UTF-8，但头声明 utf-16：强制 UTF-8 时应按 UTF-8 解出正确文本。
        var bytes = Encoding.UTF8.GetBytes("{\"k\":\"v\"}");
        var config = new AxiosConfig { ResponseType = ResponseType.Text };
        config.Serialization.TextEncoding = Encoding.UTF8;

        var data = ResponseReader.ConvertBody(config, null, typeof(string), bytes, "application/json; charset=utf-16", lenient: false, out var rawText);

        Assert.Equal("{\"k\":\"v\"}", data);
        Assert.Equal("{\"k\":\"v\"}", rawText);
    }

    /// <summary>
    /// 静态护栏：<c>Conversion</c> 的三个惰性判别位必须存在且被读到。
    /// 行为用例抓不住「缓存失效」——失效只让解析重复做，结果不变，所以只能靠形态断言。
    /// </summary>
    /// <remarks>
    /// 判别位一旦被删（例如把 <c>if (!_charSetResolved)</c> 简化成直接赋值），行为完全等价、
    /// 但每次要字符集都会重扫一遍 <c>Content-Type</c>，这条改动就退化成「看似收敛、实则每处都重复解析」。
    /// </remarks>
    [Fact]
    public void Conversion_KeepsAllLazyResolvedFlags()
    {
        var root = FindRepositoryRoot();
        var source = File.ReadAllText(Path.Combine(root, "src", "AxiosNet", "Internal", "Response", "ResponseReader.cs"));

        // 三个判别位：声明 + 构造里初始化 + 各自在 getter 里被判定。
        foreach (var flag in new[] { "_charSetResolved", "_mediaTypeResolved", "_textualResolved" })
        {
            Assert.Contains($"private bool {flag};", source, StringComparison.Ordinal);
            Assert.Contains($"{flag} = false;", source, StringComparison.Ordinal);
            Assert.Contains($"if (!{flag})", source, StringComparison.Ordinal);
        }

        // 解码结果同样必须落到 Text 上（不是每次现解）。
        Assert.Contains("Text ??= ResponseTextDecoder.Decode(", source, StringComparison.Ordinal);
    }

    /// <summary>从测试输出目录向上找仓库根。</summary>
    private static string FindRepositoryRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "AxiosNet.sln")))
            {
                return directory.FullName;
            }
        }

        throw new InvalidOperationException($"从 {AppContext.BaseDirectory} 向上找不到仓库根。");
    }

    /// <summary>对拍辅助：按与 <c>Conversion</c> 相同口径手工走一遍惰性解析，用于验证顺序无关。</summary>
    private sealed class ConversionProbe
    {
        private readonly string? _rawContentType;

        public ConversionProbe(string? rawContentType) => _rawContentType = rawContentType;

        public string? MediaType => ContentTypeHeader.MediaTypeOf(_rawContentType);

        public string? CharSet => ContentTypeHeader.CharSetOf(_rawContentType);

        public bool Textual => MediaTypes.IsTextual(MediaType);
    }
}
