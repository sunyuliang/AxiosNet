using AxiosNet;
using AxiosNet.Tests.Infrastructure;

namespace AxiosNet.Tests.Governance;

/// <summary>
/// URL 长度上限（65519 字符）的边界：README 把它列为 <c>ERR_INVALID_URL</c> 的独立成因，
/// 因此上限两侧的行为与错误码都要可判定。
/// </summary>
public sealed class UrlLengthBoundaryTests
{
    /// <summary>恰好 65519 字符：合法，能正常发出。</summary>
    [Fact]
    public async Task LengthAtLimit_IsAccepted()
    {
        await using var server = TestHttpServer.Start(_ => TestJson.Response(new { ok = true }));
        using var client = new AxiosClient();

        // server.Url 形如 http://127.0.0.1:port/，补足到恰好 65519 字符。
        var prefix = server.Url;
        var url = prefix + new string('a', 65519 - prefix.Length);

        var response = await client.GetAsync(url);

        Assert.Equal(200, response.Status);
    }

    /// <summary>超出 1 个字符（65520）：必须是 <c>ERR_INVALID_URL</c>。</summary>
    [Fact]
    public async Task LengthOverLimit_IsInvalidUrl()
    {
        await using var server = TestHttpServer.Start(_ => TestJson.Response(new { ok = true }));
        using var client = new AxiosClient();

        var prefix = server.Url;
        var url = prefix + new string('a', 65520 - prefix.Length);

        var ex = await Assert.ThrowsAsync<AxiosException>(() => client.GetAsync(url));

        Assert.Equal(AxiosErrorCode.InvalidUrl, ex.ErrorCode);
    }
}
