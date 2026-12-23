using System.Text;
using AxiosNet;

namespace AxiosNet.Tests.Governance;

/// <summary>
/// 短路响应的正文所有权：<see cref="AxiosShortCircuit.Body"/> 与 <see cref="AxiosShortCircuit.Data"/>
/// 每次调用都必须交付独立对象，同一份短路配置反复使用不会互相污染。
/// </summary>
public sealed class ShortCircuitOwnershipTests
{
    /// <summary><c>Body</c> 配 <c>ArrayBuffer</c>：两次调用拿到两个不同的字节数组，改一个不影响另一个。</summary>
    [Fact]
    public async Task ByteArrayBody_IsCopiedPerCall()
    {
        var payload = Encoding.UTF8.GetBytes("{\"id\":1}");
        var shortCircuit = new AxiosShortCircuit { Body = payload, ContentType = "application/json" };
        using var client = new AxiosClient();

        var first = (await client.GetFullAsync<byte[]>("any", c => c.ShortCircuit = shortCircuit)).Data;
        var second = (await client.GetFullAsync<byte[]>("any", c => c.ShortCircuit = shortCircuit)).Data;

        Assert.NotNull(first);
        Assert.NotNull(second);
        Assert.NotSame(first, second);
        Assert.NotSame(payload, first);
        Assert.Equal(payload, first);

        first![0] = (byte)'X';
        Assert.Equal(payload, second);
        Assert.Equal(Encoding.UTF8.GetBytes("{\"id\":1}"), payload);
    }

    /// <summary><c>Body</c> 配 <c>Stream</c>：每次都是新的、可独立读到底的流。</summary>
    [Fact]
    public async Task StreamBody_IsFreshPerCall()
    {
        var payload = Encoding.UTF8.GetBytes("stream-body");
        var shortCircuit = new AxiosShortCircuit { Body = payload, ContentType = "text/plain" };
        using var client = new AxiosClient();

        var firstResponse = await client.GetFullAsync<Stream>("any", c => c.ShortCircuit = shortCircuit);
        var secondResponse = await client.GetFullAsync<Stream>("any", c => c.ShortCircuit = shortCircuit);

        var first = firstResponse.Data;
        var second = secondResponse.Data;

        Assert.NotNull(first);
        Assert.NotNull(second);
        Assert.NotSame(first, second);

        await using (first)
        await using (second)
        {
            using var readerA = new StreamReader(first!, Encoding.UTF8);
            using var readerB = new StreamReader(second!, Encoding.UTF8);
            Assert.Equal("stream-body", await readerA.ReadToEndAsync());
            Assert.Equal("stream-body", await readerB.ReadToEndAsync());
        }
    }

    /// <summary><c>Data</c> 是已成型结果：原样交付，不复制、不解析。</summary>
    [Fact]
    public async Task DataPayload_IsDeliveredAsIs()
    {
        var stub = new List<string> { "a" };
        var shortCircuit = AxiosShortCircuit.From(stub);
        using var client = new AxiosClient();

        var first = (await client.GetFullAsync<List<string>>("any", c => c.ShortCircuit = shortCircuit)).Data;
        var second = (await client.GetFullAsync<List<string>>("any", c => c.ShortCircuit = shortCircuit)).Data;

        Assert.Same(stub, first);
        Assert.Same(stub, second);
    }
}
