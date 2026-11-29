using System.Text;
using AxiosNet;
using AxiosNet.Tests.WebAPI;
using AxiosNet.WebAPI;
using AxiosNet.WebAPI.Attributes;

namespace AxiosNet.Tests.Governance;

/// <summary>
/// 流式单帧上限的字节口径：README 声明上限统计的是**原始线上字节**
/// （含字段前缀与行尾），SSE 每行比 payload 多 7 B。这里把该口径卡在边界上。
/// </summary>
/// <remarks>
/// 用 1 MB（<see cref="AxiosConfig.MinStreamFrameBytes"/>，合法下限）做上限，
/// 让「顶满」与「多 1 B」两个用例的正文都在 1 MB 量级，边界差异只有 1 字节。
/// </remarks>
public sealed class StreamFrameByteAccountingTests
{
    private const int Limit = 1024 * 1024;

    /// <summary>SSE 一帧的线上开销：<c>data: </c> 前缀 6 B + LF 1 B。</summary>
    private const int SseOverhead = 7;

    /// <summary>JSON 字符串字面量多出的两个引号。</summary>
    private const int QuoteOverhead = 2;

    /// <summary>线上字节恰好等于上限：帧被正常交付。</summary>
    [Fact]
    public async Task Sse_FrameAtLimit_IsAccepted()
    {
        var payload = new string('a', Limit - SseOverhead - QuoteOverhead);
        var wire = Encoding.UTF8.GetBytes("data: \"" + payload + "\"\n\n");

        // 该帧的线上字节（前缀 + 引号 + payload + LF）恰好顶到上限。
        Assert.Equal(Limit, wire.Length - 1);

        using var client = CreateClient(wire, "text/event-stream", Limit);

        var frames = await ReadAllAsync(client);

        Assert.Single(frames);
        Assert.Equal(payload, frames[0]);
    }

    /// <summary>线上字节超过上限 1 B：必须报超限，且错误码与文案带上限值。</summary>
    [Fact]
    public async Task Sse_FrameOneByteOverLimit_IsRejected()
    {
        var payload = new string('a', Limit - SseOverhead - QuoteOverhead + 1);
        var wire = Encoding.UTF8.GetBytes("data: \"" + payload + "\"\n\n");

        Assert.Equal(Limit + 1, wire.Length - 1);

        using var client = CreateClient(wire, "text/event-stream", Limit);

        var error = await Assert.ThrowsAsync<AxiosException>(() => ReadAllAsync(client));

        Assert.Equal(AxiosException.ErrBadResponse, error.Code);
        Assert.Contains(Limit.ToString(), error.Message);
    }

    /// <summary>同一 payload 交给 NDJSON：开销只有 1 B 行尾，因此远未触顶。</summary>
    [Fact]
    public async Task Ndjson_SamePayload_UsesOneByteOverhead()
    {
        var payload = new string('a', Limit - SseOverhead - QuoteOverhead);
        var wire = Encoding.UTF8.GetBytes("\"" + payload + "\"\n");

        Assert.Equal(Limit - SseOverhead + 1, wire.Length);

        using var client = CreateClient(wire, "application/x-ndjson", Limit);

        var frames = await ReadAllAsync(client, AxiosStreamFormat.NewlineDelimitedJson);

        Assert.Single(frames);
        Assert.Equal(payload, frames[0]);
    }

    /// <summary>按块吐正文的客户端：块宽 64 KB，避免一次把 1 MB 交给读取方。</summary>
    private static ApiClient CreateClient(byte[] body, string contentType, int limit)
        => new(
            new AxiosClient(
                new AxiosConfig
                {
                    BaseAddress = "http://stream.test/",
                    Limits = { MaxStreamFrameBytes = limit },
                },
                handler: new ScriptedStreamHandler(Chunk(body), contentType: contentType),
                disposeHandler: true),
            ownsAxiosClient: true);

    /// <summary>把帧序列抽干成列表（流只能枚举一次）。</summary>
    private static async Task<List<string>> ReadAllAsync(
        ApiClient client,
        AxiosStreamFormat format = AxiosStreamFormat.ServerSentEvents)
    {
        var response = await client.RequestStreamAsync(new FrameRequest(), format);

        var items = new List<string>();
        await foreach (var item in response.Data!)
        {
            items.Add(item);
        }

        return items;
    }

    /// <summary>切成 64 KB 块。</summary>
    private static byte[][] Chunk(byte[] body)
    {
        const int chunkSize = 64 * 1024;
        var chunks = new List<byte[]>((body.Length / chunkSize) + 1);
        for (var offset = 0; offset < body.Length; offset += chunkSize)
        {
            chunks.Add(body[offset..Math.Min(offset + chunkSize, body.Length)]);
        }

        return chunks.ToArray();
    }

    /// <summary>帧类型是 JSON 字符串：一个元素一个 token。</summary>
    [Get("stream/any")]
    private sealed class FrameRequest : IApiRequest<string>
    {
    }
}
