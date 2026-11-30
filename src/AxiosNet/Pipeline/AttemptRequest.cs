namespace AxiosNet.Pipeline;

/// <summary>
/// 一次尝试要发送的请求：要么是模板本身（首次尝试），要么是按模板复制出来的副本（重试 / 换端点 / 对冲）。
/// </summary>
/// <remarks>
/// 复制出来的请求与模板<b>共享同一个正文实例</b>（<see cref="Attempt.CloneRequest"/> 只搬引用）。
/// 因此释放副本前必须先摘下正文，否则会把模板的正文一起释放掉 —— 后续尝试将拿不到可发送的正文。
/// 这条所有权纪律固定在本类型里，不再由三处调用点各自手写。
/// </remarks>
internal readonly struct AttemptRequest : IDisposable
{
    /// <summary>要发送的请求。</summary>
    private readonly HttpRequestMessage _request;

    /// <summary>是否为模板本身（<c>true</c> 时不释放，模板归调用方）。</summary>
    private readonly bool _isTemplate;

    /// <summary>包住一条请求。</summary>
    /// <param name="request">要发送的请求。</param>
    /// <param name="isTemplate">是否为模板本身。</param>
    private AttemptRequest(HttpRequestMessage request, bool isTemplate)
    {
        _request = request;
        _isTemplate = isTemplate;
    }

    /// <summary>本次尝试使用的请求（首次尝试返回模板本身）。</summary>
    public HttpRequestMessage Request => _request;

    /// <summary>取首次尝试的请求：直接用模板，不复制。</summary>
    /// <param name="template">请求模板。</param>
    /// <returns>包住模板的尝试请求（<see cref="Dispose"/> 不释放模板）。</returns>
    public static AttemptRequest FromTemplate(HttpRequestMessage template) => new(template, isTemplate: true);

    /// <summary>按模板复制一条请求；<paramref name="uri"/> 非 <c>null</c> 时替换目标地址。</summary>
    /// <param name="template">请求模板（模板本身不能再发）。</param>
    /// <param name="uri">替换后的目标地址；<c>null</c> 表示沿用模板地址。</param>
    /// <returns>包住副本的尝试请求（<see cref="Dispose"/> 会释放副本并保住共享正文）。</returns>
    public static AttemptRequest Clone(HttpRequestMessage template, Uri? uri = null)
        => new(Attempt.CloneRequest(template, uri), isTemplate: false);

    /// <summary>
    /// 释放本次尝试的请求：模板不动；副本先摘下正文（正文与模板共享）再释放。
    /// </summary>
    public void Dispose()
    {
        if (_isTemplate || _request is null)
        {
            return;
        }

        // 正文是共享的，只释放请求本身。
        _request.Content = null;
        _request.Dispose();
    }
}
