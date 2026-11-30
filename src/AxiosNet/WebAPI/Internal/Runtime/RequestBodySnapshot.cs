using AxiosNet.Internal.Headers;

namespace AxiosNet.WebAPI.Internal.Runtime;

/// <summary>
/// 401 重放用的正文快照：在首次发送失败（401）之后把内存缓冲的 HttpContent 读成字节并记下内容头，
/// 重放时用快照新建内容实例。
/// </summary>
/// <remarks>
/// 不能在首次发送前读：没有 401 的默认路径会白付一份正文大小（<c>ReadAsByteArrayAsync</c> 还会多一倍缓冲）。
/// 401 时发送管线会保留模板正文（见 <c>AxiosConfig.RetainBodyContent</c>），快照读的是保留下来、尚未释放的那份。
/// 流与含流部件的 multipart 不在此列（库不做二次读取，也不截断）。
/// </remarks>
internal sealed class RequestBodySnapshot
{
    private readonly byte[] _bytes;

    /// <summary>首次发送时内容上的全部头（<c>Content-Type</c> / <c>Content-Encoding</c> / <c>Content-Language</c> 等）。</summary>
    private readonly KeyValuePair<string, IEnumerable<string>>[] _headers;

    private RequestBodySnapshot(byte[] bytes, KeyValuePair<string, IEnumerable<string>>[] headers)
    {
        _bytes = bytes;
        _headers = headers;
    }

    /// <summary>用快照字节新建一份可直接发送的正文：内容头按首次发送的形态整体还原。</summary>
    /// <remarks>重建实例不能只还原 <c>Content-Type</c>：调用方自备正文上的 <c>Content-Encoding</c> / <c>Content-Language</c> 等
    /// 也是线上形态的一部分，漏掉后重放请求与首次请求不再等价。</remarks>
    public HttpContent CreateContent()
    {
        var content = new ByteArrayContent(_bytes);
        foreach (var header in _headers)
        {
            // 逐值重新写入：头值集合实例不跨内容共享。
            content.Headers.TryAddWithoutValidation(header.Key, header.Value);
        }

        return content;
    }

    /// <summary>读一份快照；超过 <paramref name="maxBytes"/> 时返回 <c>null</c>（不截断正文，调用方据此退成不可重放）。</summary>
    /// <param name="content">内存缓冲的白名单内容（调用方已按内核分类器确认）。</param>
    /// <param name="maxBytes">请求体上限；<c>null</c> 表示不限制。</param>
    /// <param name="cancellationToken">调用方的取消令牌。</param>
    public static async ValueTask<RequestBodySnapshot?> TryCreateAsync(
        HttpContent content,
        long? maxBytes,
        CancellationToken cancellationToken)
    {
        // 已知长度先判一次。
        if (maxBytes is long limit && content.Headers.ContentLength is long known && known > limit)
        {
            return null;
        }

        // 用 ReadAsByteArrayAsync 读取：内容自带缓冲，读一次后首次发送复用同一份缓冲，不产生第二次序列化。
        var bytes = await content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
        if (maxBytes is long limitAfterRead && bytes.Length > limitAfterRead)
        {
            return null;
        }

        // 头在读取之后再取：与正文同一次生效状态。
        return new RequestBodySnapshot(bytes, ContentHeaderCopy.Snapshot(content));
    }
}
