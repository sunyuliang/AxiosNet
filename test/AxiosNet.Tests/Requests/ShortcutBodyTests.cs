
using AxiosNet.Tests.Infrastructure;

namespace AxiosNet.Tests.Requests;

/// <summary>
/// 快捷方法泛型重载的「只交付正文」形态：每个动词 / 重载都落到管线上、空正文给 <c>default</c>、
/// 拦截器换响应与类型不匹配两条异常边界，以及流式正文的租约归还。
/// </summary>
[Collection(FacadeCollection.Name)]
public sealed class ShortcutBodyTests
{
    /// <summary>实例的 31 个正文重载：返回值就是 <see cref="Person"/>，请求方法与路径逐个对得上。</summary>
    [Fact]
    public async Task Client_EveryBodyOverload_ReturnsBodyAndSendsExpectedRequest()
    {
        await using var server = TestHttpServer.Start(_ => TestJson.Response(new Person("bob", 2)));
        using var client = new AxiosClient(new AxiosConfig { BaseAddress = server.Url });
        using var cts = new CancellationTokenSource();
        var payload = new Person("bob", 2);

        var results = new[]
        {
            await client.GetAsync<Person>("c/get"),
            await client.GetAsync<Person>("c/get-query", new { q = 1 }),
            await client.GetAsync<Person>("c/get-config", new AxiosConfig()),
            await client.GetAsync<Person>("c/get-token", cts.Token),
            await client.DeleteAsync<Person>("c/delete"),
            await client.DeleteAsync<Person>("c/delete-query", new { q = 2 }),
            await client.DeleteAsync<Person>("c/delete-config", new AxiosConfig()),
            await client.DeleteAsync<Person>("c/delete-token", cts.Token),
            await client.PostAsync<Person>("c/post", payload),
            await client.PostAsync<Person>("c/post-config", new AxiosConfig { Body = payload }),
            await client.PostAsync<Person>("c/post-token", cts.Token),
            await client.PutAsync<Person>("c/put", payload),
            await client.PutAsync<Person>("c/put-config", new AxiosConfig { Body = payload }),
            await client.PutAsync<Person>("c/put-token", cts.Token),
            await client.PatchAsync<Person>("c/patch", payload),
            await client.PatchAsync<Person>("c/patch-config", new AxiosConfig { Body = payload }),
            await client.PatchAsync<Person>("c/patch-token", cts.Token),
            await client.PostFormAsync<Person>("c/postform", new { a = 1 }),
            await client.PostFormAsync<Person>("c/postform-token", cts.Token),
            await client.PutFormAsync<Person>("c/putform", new { a = 2 }),
            await client.PutFormAsync<Person>("c/putform-token", cts.Token),
            await client.PatchFormAsync<Person>("c/patchform", new { a = 3 }),
            await client.PatchFormAsync<Person>("c/patchform-token", cts.Token),
        };

        Assert.All(results, person =>
        {
            Assert.Equal("bob", person.Name);
            Assert.Equal(2, person.Age);
        });

        // 不携带响应正文的动词（HEAD / OPTIONS）：只验证调用落到了管线上（HEAD 的正文为空）。
        _ = await client.HeadAsync<Person>("c/head");
        _ = await client.HeadAsync<Person>("c/head-query", new { q = 3 });
        _ = await client.HeadAsync<Person>("c/head-config", new AxiosConfig());
        _ = await client.HeadAsync<Person>("c/head-token", cts.Token);
        _ = await client.OptionsAsync<Person>("c/options");
        _ = await client.OptionsAsync<Person>("c/options-query", new { q = 4 });
        _ = await client.OptionsAsync<Person>("c/options-config", new AxiosConfig());
        _ = await client.OptionsAsync<Person>("c/options-token", cts.Token);

        var byPath = server.Received.ToDictionary(r => r.Path, r => r.Method);
        Assert.Equal("GET", byPath["/c/get"]);
        Assert.Equal("GET", byPath["/c/get-query"]);
        Assert.Equal("GET", byPath["/c/get-config"]);
        Assert.Equal("GET", byPath["/c/get-token"]);
        Assert.Equal("DELETE", byPath["/c/delete"]);
        Assert.Equal("DELETE", byPath["/c/delete-query"]);
        Assert.Equal("DELETE", byPath["/c/delete-config"]);
        Assert.Equal("DELETE", byPath["/c/delete-token"]);
        Assert.Equal("POST", byPath["/c/post"]);
        Assert.Equal("POST", byPath["/c/post-config"]);
        Assert.Equal("POST", byPath["/c/post-token"]);
        Assert.Equal("PUT", byPath["/c/put"]);
        Assert.Equal("PUT", byPath["/c/put-config"]);
        Assert.Equal("PUT", byPath["/c/put-token"]);
        Assert.Equal("PATCH", byPath["/c/patch"]);
        Assert.Equal("PATCH", byPath["/c/patch-config"]);
        Assert.Equal("PATCH", byPath["/c/patch-token"]);
        Assert.Equal("POST", byPath["/c/postform"]);
        Assert.Equal("POST", byPath["/c/postform-token"]);
        Assert.Equal("PUT", byPath["/c/putform"]);
        Assert.Equal("PUT", byPath["/c/putform-token"]);
        Assert.Equal("PATCH", byPath["/c/patchform"]);
        Assert.Equal("PATCH", byPath["/c/patchform-token"]);
        Assert.Equal("HEAD", byPath["/c/head"]);
        Assert.Equal("HEAD", byPath["/c/head-query"]);
        Assert.Equal("HEAD", byPath["/c/head-config"]);
        Assert.Equal("HEAD", byPath["/c/head-token"]);
        Assert.Equal("OPTIONS", byPath["/c/options"]);
        Assert.Equal("OPTIONS", byPath["/c/options-query"]);
        Assert.Equal("OPTIONS", byPath["/c/options-config"]);
        Assert.Equal("OPTIONS", byPath["/c/options-token"]);
        Assert.Equal("q=1", server.Received.Single(r => r.Path == "/c/get-query").Query);
        Assert.Equal("q=4", server.Received.Single(r => r.Path == "/c/options-query").Query);
    }

    /// <summary>静态门面的 24 个正文重载：都转发到全局默认实例并交付正文。</summary>
    [Fact]
    public async Task Facade_EveryBodyOverload_ReturnsBody()
    {
        await using var server = TestHttpServer.Start(_ => TestJson.Response(new Person("ann", 3)));
        Axios.Reset();
        try
        {
            Axios.Defaults.BaseAddress = server.Url;
            using var cts = new CancellationTokenSource();
            var payload = new Person("ann", 3);

            var results = new[]
            {
                await Axios.GetAsync<Person>("f/get"),
                await Axios.GetAsync<Person>("f/get-query", new { q = 1 }),
                await Axios.GetAsync<Person>("f/get-token", cts.Token),
                await Axios.DeleteAsync<Person>("f/delete"),
                await Axios.DeleteAsync<Person>("f/delete-query", new { q = 2 }),
                await Axios.DeleteAsync<Person>("f/delete-token", cts.Token),
                await Axios.PostAsync<Person>("f/post", payload),
                await Axios.PostAsync<Person>("f/post-token", cts.Token),
                await Axios.PutAsync<Person>("f/put", payload),
                await Axios.PutAsync<Person>("f/put-token", cts.Token),
                await Axios.PatchAsync<Person>("f/patch", payload),
                await Axios.PatchAsync<Person>("f/patch-token", cts.Token),
                await Axios.PostFormAsync<Person>("f/postform", new { a = 1 }),
                await Axios.PostFormAsync<Person>("f/postform-token", cts.Token),
                await Axios.PutFormAsync<Person>("f/putform", new { a = 2 }),
                await Axios.PutFormAsync<Person>("f/putform-token", cts.Token),
                await Axios.PatchFormAsync<Person>("f/patchform", new { a = 3 }),
                await Axios.PatchFormAsync<Person>("f/patchform-token", cts.Token),
            };

            Assert.All(results, person => Assert.Equal("ann", person.Name));

            _ = await Axios.HeadAsync<Person>("f/head");
            _ = await Axios.HeadAsync<Person>("f/head-query", new { q = 3 });
            _ = await Axios.HeadAsync<Person>("f/head-token", cts.Token);
            _ = await Axios.OptionsAsync<Person>("f/options");
            _ = await Axios.OptionsAsync<Person>("f/options-query", new { q = 4 });
            _ = await Axios.OptionsAsync<Person>("f/options-token", cts.Token);

            var paths = server.Received.Select(r => r.Path).ToHashSet();
            Assert.Contains("/f/get", paths);
            Assert.Contains("/f/get-query", paths);
            Assert.Contains("/f/get-token", paths);
            Assert.Contains("/f/delete", paths);
            Assert.Contains("/f/delete-query", paths);
            Assert.Contains("/f/delete-token", paths);
            Assert.Contains("/f/post", paths);
            Assert.Contains("/f/post-token", paths);
            Assert.Contains("/f/put", paths);
            Assert.Contains("/f/put-token", paths);
            Assert.Contains("/f/patch", paths);
            Assert.Contains("/f/patch-token", paths);
            Assert.Contains("/f/postform", paths);
            Assert.Contains("/f/postform-token", paths);
            Assert.Contains("/f/putform", paths);
            Assert.Contains("/f/putform-token", paths);
            Assert.Contains("/f/patchform", paths);
            Assert.Contains("/f/patchform-token", paths);
            Assert.Contains("/f/head", paths);
            Assert.Contains("/f/head-query", paths);
            Assert.Contains("/f/head-token", paths);
            Assert.Contains("/f/options", paths);
            Assert.Contains("/f/options-query", paths);
            Assert.Contains("/f/options-token", paths);
        }
        finally
        {
            Axios.Reset();
        }
    }

    /// <summary>空正文：引用类型返回 <c>null</c>，值类型返回 <c>default</c>（与声明式 <c>RequestAsync</c> 同口径）。</summary>
    [Fact]
    public async Task EmptyBody_ReturnsDefault()
    {
        await using var server = TestHttpServer.Start(_ => new TestResponse(204, Body: null));
        using var client = new AxiosClient(new AxiosConfig { BaseAddress = server.Url });

        Assert.Null(await client.GetAsync<Person>("empty/person"));
        Assert.Equal(0, await client.GetAsync<int>("empty/int"));
        Assert.Equal(string.Empty, await client.GetAsync<string>("empty/text", c => c.ResponseType = ResponseType.Text));
    }

    /// <summary>响应拦截器换掉响应对象：正文仍按复制路径交到调用方。</summary>
    [Fact]
    public async Task ResponseInterceptorReplacingResponse_StillReturnsBody()
    {
        await using var server = TestHttpServer.Start(_ => TestJson.Response(new Person("original", 1)));
        using var client = new AxiosClient(new AxiosConfig { BaseAddress = server.Url });
        var id = client.Interceptors.Response.Use((AxiosResponse response) => new AxiosResponse
        {
            Data = new Person("replaced", 9),
            Status = response.Status,
            Config = response.Config,
            Request = response.Request
        });

        try
        {
            var person = await client.GetAsync<Person>("replace");
            Assert.Equal("replaced", person.Name);
            Assert.Equal(9, person.Age);
        }
        finally
        {
            client.Interceptors.Response.Eject(id);
        }
    }

    /// <summary>泛型参数与响应形态不匹配：按错误模型抛 <c>ERR_BAD_RESPONSE</c>，异常里带着已成型响应。</summary>
    [Fact]
    public async Task IncompatibleTarget_ThrowsBadResponseWithResponse()
    {
        await using var server = TestHttpServer.Start(_ => TestJson.Response(new Person("bob", 2)));
        using var client = new AxiosClient(new AxiosConfig { BaseAddress = server.Url });

        var error = await Assert.ThrowsAsync<AxiosException>(() =>
            client.GetAsync<byte[]>("mismatch", c => c.ResponseType = ResponseType.Stream));

        Assert.Equal(AxiosException.ErrBadResponse, error.Code);
        Assert.NotNull(error.Response);
        Assert.All(client.Pool!.GetStatistics().Endpoints, endpoint => Assert.Equal(0, endpoint.ActiveLeases));
    }

    /// <summary>流式正文：正文流自己持有租约，直接返回流即可，释放流后租约归还。</summary>
    [Fact]
    public async Task StreamBody_DisposeReleasesLease()
    {
        await using var server = TestHttpServer.Start(_ => new TestResponse(
            200, "OK", new byte[1024], "application/octet-stream"));
        using var client = new AxiosClient(new AxiosConfig { BaseAddress = server.Url });

        var stream = await client.GetAsync<Stream>("stream", c => c.ResponseType = ResponseType.Stream);
        await stream.DisposeAsync();

        Assert.All(client.Pool!.GetStatistics().Endpoints, endpoint => Assert.Equal(0, endpoint.ActiveLeases));
    }

    /// <summary><c>dynamic</c> 正文：直接拿到可动态访问的成员。</summary>
    [Fact]
    public async Task DynamicBody_ReturnsDynamicObject()
    {
        await using var server = TestHttpServer.Start(_ => TestJson.Response(new { name = "dyn", age = 7 }));
        using var client = new AxiosClient(new AxiosConfig { BaseAddress = server.Url });

        dynamic body = await client.GetAsync<dynamic>("dynamic");

        Assert.Equal("dyn", (string)body.name);
        Assert.Equal(7, (int)body.age);
    }
}
