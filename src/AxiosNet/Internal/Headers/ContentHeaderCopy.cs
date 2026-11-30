namespace AxiosNet.Internal.Headers;

/// <summary>
/// 内容外壳的公共装配：把内层内容的头复制到外壳，并回传内层声明的长度。
/// </summary>
internal static class ContentHeaderCopy
{
    /// <summary>复制头到 <paramref name="shell"/>，返回内层内容声明的 <c>Content-Length</c>（未知为 <c>null</c>）。</summary>
    public static long? CopyFrom(HttpContent inner, HttpContent shell)
    {
        foreach (var header in inner.Headers)
        {
            shell.Headers.TryAddWithoutValidation(header.Key, header.Value);
        }

        return inner.Headers.ContentLength;
    }

    /// <summary>把内容上的全部头取成可长期持有的快照（脱离原内容实例，可跨请求重建内容时复用）。</summary>
    public static KeyValuePair<string, IEnumerable<string>>[] Snapshot(HttpContent content)
    {
        var headers = new List<KeyValuePair<string, IEnumerable<string>>>();
        foreach (var header in content.Headers)
        {
            // 值集合就地物化成数组：原内容的头在发送收尾时会被释放。
            headers.Add(new KeyValuePair<string, IEnumerable<string>>(header.Key, [.. header.Value]));
        }

        return [.. headers];
    }
}
