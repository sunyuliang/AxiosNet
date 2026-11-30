using AxiosNet;

namespace AxiosNet.Simple.Examples;

/// <summary>42. 请求构造链：<see cref="AxiosConfigExtensions"/> 就地装饰、一次提交，与实例默认值的继承关系。</summary>
public sealed class FluentConfigExample : IExample
{
    /// <summary>带实例默认头的客户端：配置固定，首次运行创建后跨运行复用。</summary>
    private static AxiosClient? _http;

    /// <summary>实例默认挂着重试的客户端：用来演示 <c>WithoutRetry</c> 能压住它。</summary>
    private static AxiosClient? _retrying;

    public int Number => 42;

    public string Title => "请求构造链：WithUrl / WithHeader / WithBearer / WithQuery / WithRetry / 一次提交";

    /// <summary>示例入口：请求构造链：WithUrl / WithHeader / WithBearer / WithQuery / WithRetry / 一次提交。</summary>
    public async Task RunAsync(ExampleContext context)
    {
        SampleConsole.Section(Number, Title);

        var http = _http ??= new AxiosClient(new AxiosConfig
        {
            BaseAddress = context.BaseUrl,
            Headers = { ["X-Client"] = "fluent-sample" }
        });

        // 1) 先拼再看：GetUri 只组装 URL，链上填的 Params 立刻可验证，不发请求
        var config = new AxiosConfig()
            .WithUrl("search")
            .WithQuery("q", "axios net")
            .WithQuery("page", 2);

        Console.WriteLine($"  getUri: {http.GetUri(config)}");

        // 2) 一次提交：地址 / 方法 / 头 / 令牌 / 查询串 / 超时全在链上，最后交给 RequestAsync
        var secure = await http.RequestAsync<string>(new AxiosConfig()
            .WithUrl("secure")
            .WithHeader("X-Trace", "trace-1")
            .WithBearer("demo-token")
            .WithTimeout(TimeSpan.FromSeconds(5))
            .WithResponseType(ResponseType.Text));

        Console.WriteLine($"  一次提交: status={secure.Status}, data={secure.Data}");

        // 3) 实例默认头 + 链上删头：WithoutHeader 在合并之后执行，能删掉宿主实例上的同名默认头
        var dropped = await http.RequestAsync<System.Text.Json.JsonElement>(new AxiosConfig()
            .WithUrl("headers")
            .WithoutHeader("X-Client"));

        Console.WriteLine($"  删掉实例默认头: x-client={(dropped.Data.TryGetProperty("x-client", out _) ? "仍在" : "已删除")}");

        // 4) 体积上限也是链上一环：8 MB 响应在读到上限时被拒
        try
        {
            await http.RequestAsync<byte[]>(new AxiosConfig()
                .WithUrl("big")
                .WithResponseType(ResponseType.ArrayBuffer)
                .WithMaxResponseBytes(1024 * 1024));
            Console.WriteLine("  [意外] 8 MB 响应没有被拦截");
        }
        catch (AxiosException ex)
        {
            Console.WriteLine($"  超限被拒: code={ex.Code}");
        }

        // 5) 链上重试：WithRetry 装的是指数退避策略，只对幂等方法生效
        var tag = Guid.NewGuid().ToString("N")[..8];
        var retried = await http.RequestAsync<System.Text.Json.JsonElement>(new AxiosConfig()
            .WithUrl("flaky")
            .WithQuery("fail", 2)
            .WithQuery("tag", tag)
            .WithRetry(3, TimeSpan.FromMilliseconds(50)));

        Console.WriteLine($"  链上重试后成功: status={retried.Status}, attempt={retried.Data.GetProperty("attempt").GetInt32()}");

        // 6) 反方向：实例默认挂了重试，链上用 WithoutRetry 压住它 —— 同样的端点第一次就失败
        var retrying = _retrying ??= new AxiosClient(
            new AxiosConfig { BaseAddress = context.BaseUrl }
                .WithRetry(3, TimeSpan.FromMilliseconds(50)));

        try
        {
            await retrying.RequestAsync<System.Text.Json.JsonElement>(new AxiosConfig()
                .WithUrl("flaky")
                .WithQuery("fail", 2)
                .WithQuery("tag", tag + "-plain")
                .WithoutRetry());

            Console.WriteLine("  [意外] WithoutRetry 没有压住实例默认策略");
        }
        catch (AxiosException ex)
        {
            Console.WriteLine($"  WithoutRetry 压住实例默认: status={ex.Status}，attempt=1（只发了一次）");
        }
    }
}
