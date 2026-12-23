using AxiosNet;
using AxiosNet.Tests.Infrastructure;

namespace AxiosNet.Tests.Governance;

/// <summary>
/// 响应拦截器返回<b>同一个</b>兜底响应实例时的重复可用性。
/// </summary>
/// <remarks>
/// 静态兜底是常见写法（拦截器里 <c>return _fallback;</c>），
/// 所以兜底对象在「类型不匹配报错」之后不能被库改坏——否则下一次请求会静默交付 null。
/// </remarks>
public sealed class ResponseInterceptorSharedFallbackTests
{
    /// <summary>同一个兜底实例连用两次：两次都必须报同样的类型不匹配，不能第二次静默成功。</summary>
    [Fact]
    public async Task SharedFallback_KeepsFailingOnEveryCall()
    {
        await using var server = TestHttpServer.Start(_ => new TestResponse(500));
        using var client = new AxiosClient();

        // 兜底给的是字符串，调用方要的是模型：DataCast 只做类型转换，必然报 ERR_BAD_RESPONSE。
        var shared = new AxiosResponse { Status = 200, Data = "not-a-model" };
        client.Interceptors.Response.Use(
            (AxiosResponse response) => response,
            (Exception _) => shared);

        var first = await Assert.ThrowsAsync<AxiosException>(() => client.GetFullAsync<FallbackModel>(server.Url + "boom"));
        var second = await Assert.ThrowsAsync<AxiosException>(() => client.GetFullAsync<FallbackModel>(server.Url + "boom"));

        Assert.Equal(AxiosErrorCode.BadResponse, first.ErrorCode);
        Assert.Equal(AxiosErrorCode.BadResponse, second.ErrorCode);

        // 兜底对象本身不能被库改写。
        Assert.Equal("not-a-model", shared.Data);
    }

    /// <summary>兜底模型。</summary>
    private sealed class FallbackModel
    {
        /// <summary>标识。</summary>
        public int Id { get; set; }
    }
}
