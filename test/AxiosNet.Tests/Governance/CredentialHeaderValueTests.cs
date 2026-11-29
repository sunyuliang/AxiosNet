using AxiosNet;
using AxiosNet.Tests.Infrastructure;

namespace AxiosNet.Tests.Governance;

/// <summary>
/// <c>Transport.Auth</c> 完整头值形态的边界：库要原样发出，不能因为解析方案名而改写调用方的头值。
/// </summary>
/// <remarks>
/// <see cref="AxiosCredential"/> 的 <c>Scheme</c> 用「第一个空格」截方案名，
/// 因此带前导空格、纯令牌、多段值这几种形态都要实测「线上头值 = 调用方给的值」。
/// </remarks>
public sealed class CredentialHeaderValueTests
{
    /// <summary>完整头值原样发出（多段值不被截断）。</summary>
    [Theory]
    [InlineData("Bearer abc")]
    [InlineData("Bearer a b c")]
    [InlineData("Custom")]
    [InlineData("Bearer  double-space")]
    public async Task FullHeaderValue_IsSentVerbatim(string headerValue)
    {
        await using var server = TestHttpServer.Start(_ => TestJson.Response(new { ok = true }));
        using var client = new AxiosClient();

        await client.GetAsync(server.Url + "x", c => c.Transport.Auth = AxiosCredential.Header(headerValue));

        Assert.Single(server.Received);
        Assert.Equal(headerValue, server.Received[0].Headers["authorization"]);
    }

    /// <summary>空白头值在构造期就被拒（不发出半截头）。</summary>
    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void BlankHeaderValue_IsRejectedAtConstruction(string headerValue)
    {
        Assert.Throws<ArgumentException>(() => AxiosCredential.Header(headerValue));
    }
}
