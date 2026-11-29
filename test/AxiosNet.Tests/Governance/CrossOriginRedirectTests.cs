using AxiosNet;
using AxiosNet.Tests.Infrastructure;

namespace AxiosNet.Tests.Governance;

/// <summary>
/// 跨源重定向的凭据泄漏面：<c>Authorization</c> 只能发给最初的目标源。
/// </summary>
/// <remarks>
/// 这里锁的是安全默认：源 A 收到 302 指向源 B 时，源 B 不得看到源 A 的凭据。
/// 两台 <see cref="TestHttpServer"/> 端口不同，即两个 origin。
/// </remarks>
public sealed class CrossOriginRedirectTests
{
    /// <summary>跨源 302：第二跳（另一 origin）拿不到 <c>Authorization</c>。</summary>
    [Fact]
    public async Task Authorization_IsNotForwarded_ToAnotherOrigin()
    {
        await using var sink = TestHttpServer.Start(_ => TestJson.Response(new { ok = true }));
        await using var origin = TestHttpServer.Start(_ => new TestResponse(
            302,
            Headers: new Dictionary<string, string> { ["Location"] = sink.Url + "final" },
            Body: Array.Empty<byte>()));

        using var client = new AxiosClient();
        await client.GetAsync(origin.Url + "start", c => c.Transport.Auth = AxiosCredential.Basic("user", "secret"));

        Assert.Single(origin.Received);
        Assert.True(
            origin.Received[0].Headers.TryGetValue("authorization", out var originAuth),
            $"初始请求没带 Authorization，实际头：{string.Join(", ", origin.Received[0].Headers.Keys)}");
        Assert.Equal(TestJson.BasicAuth("user", "secret"), originAuth);

        Assert.Single(sink.Received);
        var leaked = sink.Received[0].Headers.TryGetValue("authorization", out var leakedValue);
        Assert.False(
            leaked,
            $"跨源重定向把 Authorization 带到了另一 origin：{leakedValue}");
    }

    /// <summary>同源 302：凭据是否保留属 BCL 口径，这里只记录，不锁死。</summary>
    [Fact]
    public async Task Authorization_SameOriginRedirect_IsObserved()
    {
        await using var server = TestHttpServer.Start(req => req.Path switch
        {
            "/start" => new TestResponse(
                302,
                Headers: new Dictionary<string, string> { ["Location"] = "/final" },
                Body: Array.Empty<byte>()),
            _ => TestJson.Response(new { ok = true })
        });

        using var client = new AxiosClient();
        await client.GetAsync(server.Url + "start", c => c.Transport.Auth = AxiosCredential.Basic("user", "secret"));

        Assert.Equal(2, server.Received.Count);
        // BCL 在跟随重定向时剥离 Authorization，同源也不例外；记录实际值以免将来静默变化。
        Assert.False(server.Received[1].Headers.ContainsKey("authorization"));
    }
}
