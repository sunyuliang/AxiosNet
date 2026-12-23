
namespace AxiosNet;

// AxiosClient 的快捷方法层：与 axios.get/post/put/patch/delete/head/options 及 *Form 一一对应，只负责组装 AxiosConfig。
public sealed partial class AxiosClient
{
// 快捷方法（与 axios.get/post/put/patch/delete/head/options 对齐）

    /// <summary>对应 axios.get，返回非泛型响应。</summary>
    public Task<AxiosResponse> GetAsync(string url, Action<AxiosConfig>? configure = null, CancellationToken cancellationToken = default)
        => SendAsync(Shortcut(url, HttpMethod.Get, configure, cancellationToken), null);

    /// <summary>对应 axios.get，返回完整响应（状态码 / 响应头 / 请求消息 / 正文），Data 反序列化为 <typeparamref name="T"/>。</summary>
    public Task<AxiosResponse<T>> GetFullAsync<T>(string url, Action<AxiosConfig>? configure = null, CancellationToken cancellationToken = default)
        => SendTypedAsync<T>(Shortcut(url, HttpMethod.Get, configure, cancellationToken));

    /// <summary>对应 axios.get，只交付正文：正文为空时返回 <c>default</c>，要完整响应用 <c>GetFullAsync&lt;T&gt;</c>。</summary>
    public Task<T> GetAsync<T>(string url, Action<AxiosConfig>? configure = null, CancellationToken cancellationToken = default)
        => SendDataAsync<T>(Shortcut(url, HttpMethod.Get, configure, cancellationToken));

    /// <summary>GET 携带查询参数：query 收匿名对象 / 字典 / 查询串，展平与转义规则同 <see cref="AxiosConfig.Params"/>。</summary>
    public Task<AxiosResponse> GetAsync(string url, object? query, Action<AxiosConfig>? configure = null, CancellationToken cancellationToken = default)
        => SendAsync(Shortcut(url, HttpMethod.Get, configure, cancellationToken, query: query, queryProvided: true), null);

    /// <summary>GET 携带查询参数：query 收匿名对象 / 字典 / 查询串，展平与转义规则同 <see cref="AxiosConfig.Params"/>。返回完整响应（状态码 / 响应头 / 请求消息 / 正文），Data 反序列化为 <typeparamref name="T"/>。</summary>
    public Task<AxiosResponse<T>> GetFullAsync<T>(string url, object? query, Action<AxiosConfig>? configure = null, CancellationToken cancellationToken = default)
        => SendTypedAsync<T>(Shortcut(url, HttpMethod.Get, configure, cancellationToken, query: query, queryProvided: true));

    /// <summary>GET 携带查询参数：query 收匿名对象 / 字典 / 查询串，展平与转义规则同 <see cref="AxiosConfig.Params"/>。只交付正文：正文为空时返回 <c>default</c>，要完整响应用 <c>GetFullAsync&lt;T&gt;</c>。</summary>
    public Task<T> GetAsync<T>(string url, object? query, Action<AxiosConfig>? configure = null, CancellationToken cancellationToken = default)
        => SendDataAsync<T>(Shortcut(url, HttpMethod.Get, configure, cancellationToken, query: query, queryProvided: true));

    /// <summary>对应 axios.get，用调用方传入的配置发送（url / method 以参数为准），返回非泛型响应。</summary>
    public Task<AxiosResponse> GetAsync(string url, AxiosConfig config)
        => SendAsync(WithUrl(config, url, HttpMethod.Get), null);

    /// <summary>对应 axios.get，用调用方传入的配置发送（url / method 以参数为准），返回完整响应（状态码 / 响应头 / 请求消息 / 正文），Data 反序列化为 <typeparamref name="T"/>。</summary>
    public Task<AxiosResponse<T>> GetFullAsync<T>(string url, AxiosConfig config)
        => SendTypedAsync<T>(WithUrl(config, url, HttpMethod.Get));

    /// <summary>对应 axios.get，用调用方传入的配置发送（url / method 以参数为准），只交付正文：正文为空时返回 <c>default</c>，要完整响应用 <c>GetFullAsync&lt;T&gt;</c>。</summary>
    public Task<T> GetAsync<T>(string url, AxiosConfig config)
        => SendDataAsync<T>(WithUrl(config, url, HttpMethod.Get));

    /// <summary>对应 axios.delete，返回非泛型响应。</summary>
    public Task<AxiosResponse> DeleteAsync(string url, Action<AxiosConfig>? configure = null, CancellationToken cancellationToken = default)
        => SendAsync(Shortcut(url, HttpMethod.Delete, configure, cancellationToken), null);

    /// <summary>对应 axios.delete，返回完整响应（状态码 / 响应头 / 请求消息 / 正文），Data 反序列化为 <typeparamref name="T"/>。</summary>
    public Task<AxiosResponse<T>> DeleteFullAsync<T>(string url, Action<AxiosConfig>? configure = null, CancellationToken cancellationToken = default)
        => SendTypedAsync<T>(Shortcut(url, HttpMethod.Delete, configure, cancellationToken));

    /// <summary>对应 axios.delete，只交付正文：正文为空时返回 <c>default</c>，要完整响应用 <c>DeleteFullAsync&lt;T&gt;</c>。</summary>
    public Task<T> DeleteAsync<T>(string url, Action<AxiosConfig>? configure = null, CancellationToken cancellationToken = default)
        => SendDataAsync<T>(Shortcut(url, HttpMethod.Delete, configure, cancellationToken));

    /// <summary>DELETE 携带查询参数：query 收匿名对象 / 字典 / 查询串，展平与转义规则同 <see cref="AxiosConfig.Params"/>。</summary>
    public Task<AxiosResponse> DeleteAsync(string url, object? query, Action<AxiosConfig>? configure = null, CancellationToken cancellationToken = default)
        => SendAsync(Shortcut(url, HttpMethod.Delete, configure, cancellationToken, query: query, queryProvided: true), null);

    /// <summary>DELETE 携带查询参数：query 收匿名对象 / 字典 / 查询串，展平与转义规则同 <see cref="AxiosConfig.Params"/>。返回完整响应（状态码 / 响应头 / 请求消息 / 正文），Data 反序列化为 <typeparamref name="T"/>。</summary>
    public Task<AxiosResponse<T>> DeleteFullAsync<T>(string url, object? query, Action<AxiosConfig>? configure = null, CancellationToken cancellationToken = default)
        => SendTypedAsync<T>(Shortcut(url, HttpMethod.Delete, configure, cancellationToken, query: query, queryProvided: true));

    /// <summary>DELETE 携带查询参数：query 收匿名对象 / 字典 / 查询串，展平与转义规则同 <see cref="AxiosConfig.Params"/>。只交付正文：正文为空时返回 <c>default</c>，要完整响应用 <c>DeleteFullAsync&lt;T&gt;</c>。</summary>
    public Task<T> DeleteAsync<T>(string url, object? query, Action<AxiosConfig>? configure = null, CancellationToken cancellationToken = default)
        => SendDataAsync<T>(Shortcut(url, HttpMethod.Delete, configure, cancellationToken, query: query, queryProvided: true));

    /// <summary>对应 axios.delete，用调用方传入的配置发送（url / method 以参数为准），返回非泛型响应。</summary>
    public Task<AxiosResponse> DeleteAsync(string url, AxiosConfig config)
        => SendAsync(WithUrl(config, url, HttpMethod.Delete), null);

    /// <summary>对应 axios.delete，用调用方传入的配置发送（url / method 以参数为准），返回完整响应（状态码 / 响应头 / 请求消息 / 正文），Data 反序列化为 <typeparamref name="T"/>。</summary>
    public Task<AxiosResponse<T>> DeleteFullAsync<T>(string url, AxiosConfig config)
        => SendTypedAsync<T>(WithUrl(config, url, HttpMethod.Delete));

    /// <summary>对应 axios.delete，用调用方传入的配置发送（url / method 以参数为准），只交付正文：正文为空时返回 <c>default</c>，要完整响应用 <c>DeleteFullAsync&lt;T&gt;</c>。</summary>
    public Task<T> DeleteAsync<T>(string url, AxiosConfig config)
        => SendDataAsync<T>(WithUrl(config, url, HttpMethod.Delete));

    /// <summary>对应 axios.head，返回非泛型响应。</summary>
    public Task<AxiosResponse> HeadAsync(string url, Action<AxiosConfig>? configure = null, CancellationToken cancellationToken = default)
        => SendAsync(Shortcut(url, HttpMethod.Head, configure, cancellationToken, suppressBody: true), null);

    /// <summary>对应 axios.head，返回完整响应（状态码 / 响应头 / 请求消息 / 正文），Data 反序列化为 <typeparamref name="T"/>。</summary>
    public Task<AxiosResponse<T>> HeadFullAsync<T>(string url, Action<AxiosConfig>? configure = null, CancellationToken cancellationToken = default)
        => SendTypedAsync<T>(Shortcut(url, HttpMethod.Head, configure, cancellationToken, suppressBody: true));

    /// <summary>对应 axios.head，只交付正文：正文为空时返回 <c>default</c>，要完整响应用 <c>HeadFullAsync&lt;T&gt;</c>。</summary>
    public Task<T> HeadAsync<T>(string url, Action<AxiosConfig>? configure = null, CancellationToken cancellationToken = default)
        => SendDataAsync<T>(Shortcut(url, HttpMethod.Head, configure, cancellationToken, suppressBody: true));

    /// <summary>HEAD 携带查询参数：query 收匿名对象 / 字典 / 查询串，展平与转义规则同 <see cref="AxiosConfig.Params"/>。</summary>
    public Task<AxiosResponse> HeadAsync(string url, object? query, Action<AxiosConfig>? configure = null, CancellationToken cancellationToken = default)
        => SendAsync(Shortcut(url, HttpMethod.Head, configure, cancellationToken, query: query, queryProvided: true, suppressBody: true), null);

    /// <summary>HEAD 携带查询参数：query 收匿名对象 / 字典 / 查询串，展平与转义规则同 <see cref="AxiosConfig.Params"/>。返回完整响应（状态码 / 响应头 / 请求消息 / 正文），Data 反序列化为 <typeparamref name="T"/>。</summary>
    public Task<AxiosResponse<T>> HeadFullAsync<T>(string url, object? query, Action<AxiosConfig>? configure = null, CancellationToken cancellationToken = default)
        => SendTypedAsync<T>(Shortcut(url, HttpMethod.Head, configure, cancellationToken, query: query, queryProvided: true, suppressBody: true));

    /// <summary>HEAD 携带查询参数：query 收匿名对象 / 字典 / 查询串，展平与转义规则同 <see cref="AxiosConfig.Params"/>。只交付正文：正文为空时返回 <c>default</c>，要完整响应用 <c>HeadFullAsync&lt;T&gt;</c>。</summary>
    public Task<T> HeadAsync<T>(string url, object? query, Action<AxiosConfig>? configure = null, CancellationToken cancellationToken = default)
        => SendDataAsync<T>(Shortcut(url, HttpMethod.Head, configure, cancellationToken, query: query, queryProvided: true, suppressBody: true));

    /// <summary>对应 axios.head，用调用方传入的配置发送（url / method 以参数为准），返回非泛型响应。</summary>
    public Task<AxiosResponse> HeadAsync(string url, AxiosConfig config)
        => SendAsync(WithUrl(config, url, HttpMethod.Head, suppressBody: true), null);

    /// <summary>对应 axios.head，用调用方传入的配置发送（url / method 以参数为准），返回完整响应（状态码 / 响应头 / 请求消息 / 正文），Data 反序列化为 <typeparamref name="T"/>。</summary>
    public Task<AxiosResponse<T>> HeadFullAsync<T>(string url, AxiosConfig config)
        => SendTypedAsync<T>(WithUrl(config, url, HttpMethod.Head, suppressBody: true));

    /// <summary>对应 axios.head，用调用方传入的配置发送（url / method 以参数为准），只交付正文：正文为空时返回 <c>default</c>，要完整响应用 <c>HeadFullAsync&lt;T&gt;</c>。</summary>
    public Task<T> HeadAsync<T>(string url, AxiosConfig config)
        => SendDataAsync<T>(WithUrl(config, url, HttpMethod.Head, suppressBody: true));

    /// <summary>对应 axios.options，返回非泛型响应。</summary>
    public Task<AxiosResponse> OptionsAsync(string url, Action<AxiosConfig>? configure = null, CancellationToken cancellationToken = default)
        => SendAsync(Shortcut(url, HttpMethod.Options, configure, cancellationToken, suppressBody: true), null);

    /// <summary>对应 axios.options，返回完整响应（状态码 / 响应头 / 请求消息 / 正文），Data 反序列化为 <typeparamref name="T"/>。</summary>
    public Task<AxiosResponse<T>> OptionsFullAsync<T>(string url, Action<AxiosConfig>? configure = null, CancellationToken cancellationToken = default)
        => SendTypedAsync<T>(Shortcut(url, HttpMethod.Options, configure, cancellationToken, suppressBody: true));

    /// <summary>对应 axios.options，只交付正文：正文为空时返回 <c>default</c>，要完整响应用 <c>OptionsFullAsync&lt;T&gt;</c>。</summary>
    public Task<T> OptionsAsync<T>(string url, Action<AxiosConfig>? configure = null, CancellationToken cancellationToken = default)
        => SendDataAsync<T>(Shortcut(url, HttpMethod.Options, configure, cancellationToken, suppressBody: true));

    /// <summary>OPTIONS 携带查询参数：query 收匿名对象 / 字典 / 查询串，展平与转义规则同 <see cref="AxiosConfig.Params"/>。</summary>
    public Task<AxiosResponse> OptionsAsync(string url, object? query, Action<AxiosConfig>? configure = null, CancellationToken cancellationToken = default)
        => SendAsync(Shortcut(url, HttpMethod.Options, configure, cancellationToken, query: query, queryProvided: true, suppressBody: true), null);

    /// <summary>OPTIONS 携带查询参数：query 收匿名对象 / 字典 / 查询串，展平与转义规则同 <see cref="AxiosConfig.Params"/>。返回完整响应（状态码 / 响应头 / 请求消息 / 正文），Data 反序列化为 <typeparamref name="T"/>。</summary>
    public Task<AxiosResponse<T>> OptionsFullAsync<T>(string url, object? query, Action<AxiosConfig>? configure = null, CancellationToken cancellationToken = default)
        => SendTypedAsync<T>(Shortcut(url, HttpMethod.Options, configure, cancellationToken, query: query, queryProvided: true, suppressBody: true));

    /// <summary>OPTIONS 携带查询参数：query 收匿名对象 / 字典 / 查询串，展平与转义规则同 <see cref="AxiosConfig.Params"/>。只交付正文：正文为空时返回 <c>default</c>，要完整响应用 <c>OptionsFullAsync&lt;T&gt;</c>。</summary>
    public Task<T> OptionsAsync<T>(string url, object? query, Action<AxiosConfig>? configure = null, CancellationToken cancellationToken = default)
        => SendDataAsync<T>(Shortcut(url, HttpMethod.Options, configure, cancellationToken, query: query, queryProvided: true, suppressBody: true));

    /// <summary>对应 axios.options，用调用方传入的配置发送（url / method 以参数为准），返回非泛型响应。</summary>
    public Task<AxiosResponse> OptionsAsync(string url, AxiosConfig config)
        => SendAsync(WithUrl(config, url, HttpMethod.Options, suppressBody: true), null);

    /// <summary>对应 axios.options，用调用方传入的配置发送（url / method 以参数为准），返回完整响应（状态码 / 响应头 / 请求消息 / 正文），Data 反序列化为 <typeparamref name="T"/>。</summary>
    public Task<AxiosResponse<T>> OptionsFullAsync<T>(string url, AxiosConfig config)
        => SendTypedAsync<T>(WithUrl(config, url, HttpMethod.Options, suppressBody: true));

    /// <summary>对应 axios.options，用调用方传入的配置发送（url / method 以参数为准），只交付正文：正文为空时返回 <c>default</c>，要完整响应用 <c>OptionsFullAsync&lt;T&gt;</c>。</summary>
    public Task<T> OptionsAsync<T>(string url, AxiosConfig config)
        => SendDataAsync<T>(WithUrl(config, url, HttpMethod.Options, suppressBody: true));

    /// <summary>对应 axios.post 携带请求体，返回非泛型响应。</summary>
    public Task<AxiosResponse> PostAsync(string url, object? data = null, Action<AxiosConfig>? configure = null, CancellationToken cancellationToken = default)
        => SendAsync(Shortcut(url, HttpMethod.Post, configure, cancellationToken, data, bodyProvided: true), null);

    /// <summary>对应 axios.post 携带请求体，返回完整响应（状态码 / 响应头 / 请求消息 / 正文），Data 反序列化为 <typeparamref name="T"/>。</summary>
    public Task<AxiosResponse<T>> PostFullAsync<T>(string url, object? data = null, Action<AxiosConfig>? configure = null, CancellationToken cancellationToken = default)
        => SendTypedAsync<T>(Shortcut(url, HttpMethod.Post, configure, cancellationToken, data, bodyProvided: true));

    /// <summary>对应 axios.post 携带请求体，只交付正文：正文为空时返回 <c>default</c>，要完整响应用 <c>PostFullAsync&lt;T&gt;</c>。</summary>
    public Task<T> PostAsync<T>(string url, object? data = null, Action<AxiosConfig>? configure = null, CancellationToken cancellationToken = default)
        => SendDataAsync<T>(Shortcut(url, HttpMethod.Post, configure, cancellationToken, data, bodyProvided: true));

    /// <summary>对应 axios.post，用调用方传入的配置发送（url / method 以参数为准），返回非泛型响应。</summary>
    public Task<AxiosResponse> PostAsync(string url, AxiosConfig config)
        => SendAsync(WithUrl(config, url, HttpMethod.Post), null);

    /// <summary>对应 axios.post，用调用方传入的配置发送（url / method 以参数为准），返回完整响应（状态码 / 响应头 / 请求消息 / 正文），Data 反序列化为 <typeparamref name="T"/>。</summary>
    public Task<AxiosResponse<T>> PostFullAsync<T>(string url, AxiosConfig config)
        => SendTypedAsync<T>(WithUrl(config, url, HttpMethod.Post));

    /// <summary>对应 axios.post，用调用方传入的配置发送（url / method 以参数为准），只交付正文：正文为空时返回 <c>default</c>，要完整响应用 <c>PostFullAsync&lt;T&gt;</c>。</summary>
    public Task<T> PostAsync<T>(string url, AxiosConfig config)
        => SendDataAsync<T>(WithUrl(config, url, HttpMethod.Post));

    /// <summary>对应 axios.put 携带请求体，返回非泛型响应。</summary>
    public Task<AxiosResponse> PutAsync(string url, object? data = null, Action<AxiosConfig>? configure = null, CancellationToken cancellationToken = default)
        => SendAsync(Shortcut(url, HttpMethod.Put, configure, cancellationToken, data, bodyProvided: true), null);

    /// <summary>对应 axios.put 携带请求体，返回完整响应（状态码 / 响应头 / 请求消息 / 正文），Data 反序列化为 <typeparamref name="T"/>。</summary>
    public Task<AxiosResponse<T>> PutFullAsync<T>(string url, object? data = null, Action<AxiosConfig>? configure = null, CancellationToken cancellationToken = default)
        => SendTypedAsync<T>(Shortcut(url, HttpMethod.Put, configure, cancellationToken, data, bodyProvided: true));

    /// <summary>对应 axios.put 携带请求体，只交付正文：正文为空时返回 <c>default</c>，要完整响应用 <c>PutFullAsync&lt;T&gt;</c>。</summary>
    public Task<T> PutAsync<T>(string url, object? data = null, Action<AxiosConfig>? configure = null, CancellationToken cancellationToken = default)
        => SendDataAsync<T>(Shortcut(url, HttpMethod.Put, configure, cancellationToken, data, bodyProvided: true));

    /// <summary>对应 axios.put，用调用方传入的配置发送（url / method 以参数为准），返回非泛型响应。</summary>
    public Task<AxiosResponse> PutAsync(string url, AxiosConfig config)
        => SendAsync(WithUrl(config, url, HttpMethod.Put), null);

    /// <summary>对应 axios.put，用调用方传入的配置发送（url / method 以参数为准），返回完整响应（状态码 / 响应头 / 请求消息 / 正文），Data 反序列化为 <typeparamref name="T"/>。</summary>
    public Task<AxiosResponse<T>> PutFullAsync<T>(string url, AxiosConfig config)
        => SendTypedAsync<T>(WithUrl(config, url, HttpMethod.Put));

    /// <summary>对应 axios.put，用调用方传入的配置发送（url / method 以参数为准），只交付正文：正文为空时返回 <c>default</c>，要完整响应用 <c>PutFullAsync&lt;T&gt;</c>。</summary>
    public Task<T> PutAsync<T>(string url, AxiosConfig config)
        => SendDataAsync<T>(WithUrl(config, url, HttpMethod.Put));

    /// <summary>对应 axios.patch 携带请求体，返回非泛型响应。</summary>
    public Task<AxiosResponse> PatchAsync(string url, object? data = null, Action<AxiosConfig>? configure = null, CancellationToken cancellationToken = default)
        => SendAsync(Shortcut(url, PlatformCompat.PatchMethod, configure, cancellationToken, data, bodyProvided: true), null);

    /// <summary>对应 axios.patch 携带请求体，返回完整响应（状态码 / 响应头 / 请求消息 / 正文），Data 反序列化为 <typeparamref name="T"/>。</summary>
    public Task<AxiosResponse<T>> PatchFullAsync<T>(string url, object? data = null, Action<AxiosConfig>? configure = null, CancellationToken cancellationToken = default)
        => SendTypedAsync<T>(Shortcut(url, PlatformCompat.PatchMethod, configure, cancellationToken, data, bodyProvided: true));

    /// <summary>对应 axios.patch 携带请求体，只交付正文：正文为空时返回 <c>default</c>，要完整响应用 <c>PatchFullAsync&lt;T&gt;</c>。</summary>
    public Task<T> PatchAsync<T>(string url, object? data = null, Action<AxiosConfig>? configure = null, CancellationToken cancellationToken = default)
        => SendDataAsync<T>(Shortcut(url, PlatformCompat.PatchMethod, configure, cancellationToken, data, bodyProvided: true));

    /// <summary>对应 axios.patch，用调用方传入的配置发送（url / method 以参数为准），返回非泛型响应。</summary>
    public Task<AxiosResponse> PatchAsync(string url, AxiosConfig config)
        => SendAsync(WithUrl(config, url, PlatformCompat.PatchMethod), null);

    /// <summary>对应 axios.patch，用调用方传入的配置发送（url / method 以参数为准），返回完整响应（状态码 / 响应头 / 请求消息 / 正文），Data 反序列化为 <typeparamref name="T"/>。</summary>
    public Task<AxiosResponse<T>> PatchFullAsync<T>(string url, AxiosConfig config)
        => SendTypedAsync<T>(WithUrl(config, url, PlatformCompat.PatchMethod));

    /// <summary>对应 axios.patch，用调用方传入的配置发送（url / method 以参数为准），只交付正文：正文为空时返回 <c>default</c>，要完整响应用 <c>PatchFullAsync&lt;T&gt;</c>。</summary>
    public Task<T> PatchAsync<T>(string url, AxiosConfig config)
        => SendDataAsync<T>(WithUrl(config, url, PlatformCompat.PatchMethod));

// 表单快捷方法（对应 axios postForm / putForm / patchForm）

    /// <summary>对应 axios postForm：默认按 multipart/form-data 发送（字段 + FormFile 文件部件）。</summary>
    public Task<AxiosResponse> PostFormAsync(string url, object? data = null, Action<AxiosConfig>? configure = null, CancellationToken cancellationToken = default)
        => SendAsync(FormShortcut(url, HttpMethod.Post, configure, cancellationToken, data, bodyProvided: true), null);

    /// <summary>对应 axios postForm。返回完整响应（状态码 / 响应头 / 请求消息 / 正文），Data 反序列化为 <typeparamref name="T"/>。</summary>
    public Task<AxiosResponse<T>> PostFormFullAsync<T>(string url, object? data = null, Action<AxiosConfig>? configure = null, CancellationToken cancellationToken = default)
        => SendTypedAsync<T>(FormShortcut(url, HttpMethod.Post, configure, cancellationToken, data, bodyProvided: true));

    /// <summary>对应 axios postForm。只交付正文：正文为空时返回 <c>default</c>，要完整响应用 <c>PostFormFullAsync&lt;T&gt;</c>。</summary>
    public Task<T> PostFormAsync<T>(string url, object? data = null, Action<AxiosConfig>? configure = null, CancellationToken cancellationToken = default)
        => SendDataAsync<T>(FormShortcut(url, HttpMethod.Post, configure, cancellationToken, data, bodyProvided: true));

    /// <summary>对应 axios putForm。</summary>
    public Task<AxiosResponse> PutFormAsync(string url, object? data = null, Action<AxiosConfig>? configure = null, CancellationToken cancellationToken = default)
        => SendAsync(FormShortcut(url, HttpMethod.Put, configure, cancellationToken, data, bodyProvided: true), null);

    /// <summary>对应 axios putForm。返回完整响应（状态码 / 响应头 / 请求消息 / 正文），Data 反序列化为 <typeparamref name="T"/>。</summary>
    public Task<AxiosResponse<T>> PutFormFullAsync<T>(string url, object? data = null, Action<AxiosConfig>? configure = null, CancellationToken cancellationToken = default)
        => SendTypedAsync<T>(FormShortcut(url, HttpMethod.Put, configure, cancellationToken, data, bodyProvided: true));

    /// <summary>对应 axios putForm。只交付正文：正文为空时返回 <c>default</c>，要完整响应用 <c>PutFormFullAsync&lt;T&gt;</c>。</summary>
    public Task<T> PutFormAsync<T>(string url, object? data = null, Action<AxiosConfig>? configure = null, CancellationToken cancellationToken = default)
        => SendDataAsync<T>(FormShortcut(url, HttpMethod.Put, configure, cancellationToken, data, bodyProvided: true));

    /// <summary>对应 axios patchForm。</summary>
    public Task<AxiosResponse> PatchFormAsync(string url, object? data = null, Action<AxiosConfig>? configure = null, CancellationToken cancellationToken = default)
        => SendAsync(FormShortcut(url, PlatformCompat.PatchMethod, configure, cancellationToken, data, bodyProvided: true), null);

    /// <summary>对应 axios patchForm。返回完整响应（状态码 / 响应头 / 请求消息 / 正文），Data 反序列化为 <typeparamref name="T"/>。</summary>
    public Task<AxiosResponse<T>> PatchFormFullAsync<T>(string url, object? data = null, Action<AxiosConfig>? configure = null, CancellationToken cancellationToken = default)
        => SendTypedAsync<T>(FormShortcut(url, PlatformCompat.PatchMethod, configure, cancellationToken, data, bodyProvided: true));

    /// <summary>对应 axios patchForm。只交付正文：正文为空时返回 <c>default</c>，要完整响应用 <c>PatchFormFullAsync&lt;T&gt;</c>。</summary>
    public Task<T> PatchFormAsync<T>(string url, object? data = null, Action<AxiosConfig>? configure = null, CancellationToken cancellationToken = default)
        => SendDataAsync<T>(FormShortcut(url, PlatformCompat.PatchMethod, configure, cancellationToken, data, bodyProvided: true));

// CancellationToken 显式重载（令牌不再走 data 参数）。

    /// <summary>对应 axios.get 的显式取消令牌重载（令牌不作请求体），返回非泛型响应。</summary>
    public Task<AxiosResponse> GetAsync(string url, CancellationToken cancellationToken)
        => SendAsync(Shortcut(url, HttpMethod.Get, null, cancellationToken, tokenProvided: true), null);

    /// <summary>对应 axios.get 的显式取消令牌重载（令牌不作请求体），返回完整响应（状态码 / 响应头 / 请求消息 / 正文），Data 反序列化为 <typeparamref name="T"/>。</summary>
    public Task<AxiosResponse<T>> GetFullAsync<T>(string url, CancellationToken cancellationToken)
        => SendTypedAsync<T>(Shortcut(url, HttpMethod.Get, null, cancellationToken, tokenProvided: true));

    /// <summary>对应 axios.get 的显式取消令牌重载（令牌不作请求体），只交付正文：正文为空时返回 <c>default</c>，要完整响应用 <c>GetFullAsync&lt;T&gt;</c>。</summary>
    public Task<T> GetAsync<T>(string url, CancellationToken cancellationToken)
        => SendDataAsync<T>(Shortcut(url, HttpMethod.Get, null, cancellationToken, tokenProvided: true));

    /// <summary>对应 axios.delete 的显式取消令牌重载（令牌不作请求体），返回非泛型响应。</summary>
    public Task<AxiosResponse> DeleteAsync(string url, CancellationToken cancellationToken)
        => SendAsync(Shortcut(url, HttpMethod.Delete, null, cancellationToken, tokenProvided: true), null);

    /// <summary>对应 axios.delete 的显式取消令牌重载（令牌不作请求体），返回完整响应（状态码 / 响应头 / 请求消息 / 正文），Data 反序列化为 <typeparamref name="T"/>。</summary>
    public Task<AxiosResponse<T>> DeleteFullAsync<T>(string url, CancellationToken cancellationToken)
        => SendTypedAsync<T>(Shortcut(url, HttpMethod.Delete, null, cancellationToken, tokenProvided: true));

    /// <summary>对应 axios.delete 的显式取消令牌重载（令牌不作请求体），只交付正文：正文为空时返回 <c>default</c>，要完整响应用 <c>DeleteFullAsync&lt;T&gt;</c>。</summary>
    public Task<T> DeleteAsync<T>(string url, CancellationToken cancellationToken)
        => SendDataAsync<T>(Shortcut(url, HttpMethod.Delete, null, cancellationToken, tokenProvided: true));

    /// <summary>对应 axios.head 的显式取消令牌重载（令牌不作请求体），返回非泛型响应。</summary>
    public Task<AxiosResponse> HeadAsync(string url, CancellationToken cancellationToken)
        => SendAsync(Shortcut(url, HttpMethod.Head, null, cancellationToken, tokenProvided: true, suppressBody: true), null);

    /// <summary>对应 axios.head 的显式取消令牌重载（令牌不作请求体），返回完整响应（状态码 / 响应头 / 请求消息 / 正文），Data 反序列化为 <typeparamref name="T"/>。</summary>
    public Task<AxiosResponse<T>> HeadFullAsync<T>(string url, CancellationToken cancellationToken)
        => SendTypedAsync<T>(Shortcut(url, HttpMethod.Head, null, cancellationToken, tokenProvided: true, suppressBody: true));

    /// <summary>对应 axios.head 的显式取消令牌重载（令牌不作请求体），只交付正文：正文为空时返回 <c>default</c>，要完整响应用 <c>HeadFullAsync&lt;T&gt;</c>。</summary>
    public Task<T> HeadAsync<T>(string url, CancellationToken cancellationToken)
        => SendDataAsync<T>(Shortcut(url, HttpMethod.Head, null, cancellationToken, tokenProvided: true, suppressBody: true));

    /// <summary>对应 axios.options 的显式取消令牌重载（令牌不作请求体），返回非泛型响应。</summary>
    public Task<AxiosResponse> OptionsAsync(string url, CancellationToken cancellationToken)
        => SendAsync(Shortcut(url, HttpMethod.Options, null, cancellationToken, tokenProvided: true, suppressBody: true), null);

    /// <summary>对应 axios.options 的显式取消令牌重载（令牌不作请求体），返回完整响应（状态码 / 响应头 / 请求消息 / 正文），Data 反序列化为 <typeparamref name="T"/>。</summary>
    public Task<AxiosResponse<T>> OptionsFullAsync<T>(string url, CancellationToken cancellationToken)
        => SendTypedAsync<T>(Shortcut(url, HttpMethod.Options, null, cancellationToken, tokenProvided: true, suppressBody: true));

    /// <summary>对应 axios.options 的显式取消令牌重载（令牌不作请求体），只交付正文：正文为空时返回 <c>default</c>，要完整响应用 <c>OptionsFullAsync&lt;T&gt;</c>。</summary>
    public Task<T> OptionsAsync<T>(string url, CancellationToken cancellationToken)
        => SendDataAsync<T>(Shortcut(url, HttpMethod.Options, null, cancellationToken, tokenProvided: true, suppressBody: true));

    /// <summary>对应 axios.post 的显式取消令牌重载（令牌不作请求体），返回非泛型响应。</summary>
    public Task<AxiosResponse> PostAsync(string url, CancellationToken cancellationToken)
        => SendAsync(Shortcut(url, HttpMethod.Post, null, cancellationToken, tokenProvided: true), null);

    /// <summary>对应 axios.post 的显式取消令牌重载（令牌不作请求体），返回完整响应（状态码 / 响应头 / 请求消息 / 正文），Data 反序列化为 <typeparamref name="T"/>。</summary>
    public Task<AxiosResponse<T>> PostFullAsync<T>(string url, CancellationToken cancellationToken)
        => SendTypedAsync<T>(Shortcut(url, HttpMethod.Post, null, cancellationToken, tokenProvided: true));

    /// <summary>对应 axios.post 的显式取消令牌重载（令牌不作请求体），只交付正文：正文为空时返回 <c>default</c>，要完整响应用 <c>PostFullAsync&lt;T&gt;</c>。</summary>
    public Task<T> PostAsync<T>(string url, CancellationToken cancellationToken)
        => SendDataAsync<T>(Shortcut(url, HttpMethod.Post, null, cancellationToken, tokenProvided: true));

    /// <summary>对应 axios.put 的显式取消令牌重载（令牌不作请求体），返回非泛型响应。</summary>
    public Task<AxiosResponse> PutAsync(string url, CancellationToken cancellationToken)
        => SendAsync(Shortcut(url, HttpMethod.Put, null, cancellationToken, tokenProvided: true), null);

    /// <summary>对应 axios.put 的显式取消令牌重载（令牌不作请求体），返回完整响应（状态码 / 响应头 / 请求消息 / 正文），Data 反序列化为 <typeparamref name="T"/>。</summary>
    public Task<AxiosResponse<T>> PutFullAsync<T>(string url, CancellationToken cancellationToken)
        => SendTypedAsync<T>(Shortcut(url, HttpMethod.Put, null, cancellationToken, tokenProvided: true));

    /// <summary>对应 axios.put 的显式取消令牌重载（令牌不作请求体），只交付正文：正文为空时返回 <c>default</c>，要完整响应用 <c>PutFullAsync&lt;T&gt;</c>。</summary>
    public Task<T> PutAsync<T>(string url, CancellationToken cancellationToken)
        => SendDataAsync<T>(Shortcut(url, HttpMethod.Put, null, cancellationToken, tokenProvided: true));

    /// <summary>对应 axios.patch 的显式取消令牌重载（令牌不作请求体），返回非泛型响应。</summary>
    public Task<AxiosResponse> PatchAsync(string url, CancellationToken cancellationToken)
        => SendAsync(Shortcut(url, PlatformCompat.PatchMethod, null, cancellationToken, tokenProvided: true), null);

    /// <summary>对应 axios.patch 的显式取消令牌重载（令牌不作请求体），返回完整响应（状态码 / 响应头 / 请求消息 / 正文），Data 反序列化为 <typeparamref name="T"/>。</summary>
    public Task<AxiosResponse<T>> PatchFullAsync<T>(string url, CancellationToken cancellationToken)
        => SendTypedAsync<T>(Shortcut(url, PlatformCompat.PatchMethod, null, cancellationToken, tokenProvided: true));

    /// <summary>对应 axios.patch 的显式取消令牌重载（令牌不作请求体），只交付正文：正文为空时返回 <c>default</c>，要完整响应用 <c>PatchFullAsync&lt;T&gt;</c>。</summary>
    public Task<T> PatchAsync<T>(string url, CancellationToken cancellationToken)
        => SendDataAsync<T>(Shortcut(url, PlatformCompat.PatchMethod, null, cancellationToken, tokenProvided: true));

    /// <summary>对应 axios.postForm 的显式取消令牌重载（令牌不作请求体），返回非泛型响应。</summary>
    public Task<AxiosResponse> PostFormAsync(string url, CancellationToken cancellationToken)
        => SendAsync(FormShortcut(url, HttpMethod.Post, null, cancellationToken, null, bodyProvided: true), null);

    /// <summary>对应 axios.postForm 的显式取消令牌重载（令牌不作请求体），返回完整响应（状态码 / 响应头 / 请求消息 / 正文），Data 反序列化为 <typeparamref name="T"/>。</summary>
    public Task<AxiosResponse<T>> PostFormFullAsync<T>(string url, CancellationToken cancellationToken)
        => SendTypedAsync<T>(FormShortcut(url, HttpMethod.Post, null, cancellationToken, null, bodyProvided: true));

    /// <summary>对应 axios.postForm 的显式取消令牌重载（令牌不作请求体），只交付正文：正文为空时返回 <c>default</c>，要完整响应用 <c>PostFormFullAsync&lt;T&gt;</c>。</summary>
    public Task<T> PostFormAsync<T>(string url, CancellationToken cancellationToken)
        => SendDataAsync<T>(FormShortcut(url, HttpMethod.Post, null, cancellationToken, null, bodyProvided: true));

    /// <summary>对应 axios.putForm 的显式取消令牌重载（令牌不作请求体），返回非泛型响应。</summary>
    public Task<AxiosResponse> PutFormAsync(string url, CancellationToken cancellationToken)
        => SendAsync(FormShortcut(url, HttpMethod.Put, null, cancellationToken, null, bodyProvided: true), null);

    /// <summary>对应 axios.putForm 的显式取消令牌重载（令牌不作请求体），返回完整响应（状态码 / 响应头 / 请求消息 / 正文），Data 反序列化为 <typeparamref name="T"/>。</summary>
    public Task<AxiosResponse<T>> PutFormFullAsync<T>(string url, CancellationToken cancellationToken)
        => SendTypedAsync<T>(FormShortcut(url, HttpMethod.Put, null, cancellationToken, null, bodyProvided: true));

    /// <summary>对应 axios.putForm 的显式取消令牌重载（令牌不作请求体），只交付正文：正文为空时返回 <c>default</c>，要完整响应用 <c>PutFormFullAsync&lt;T&gt;</c>。</summary>
    public Task<T> PutFormAsync<T>(string url, CancellationToken cancellationToken)
        => SendDataAsync<T>(FormShortcut(url, HttpMethod.Put, null, cancellationToken, null, bodyProvided: true));

    /// <summary>对应 axios.patchForm 的显式取消令牌重载（令牌不作请求体），返回非泛型响应。</summary>
    public Task<AxiosResponse> PatchFormAsync(string url, CancellationToken cancellationToken)
        => SendAsync(FormShortcut(url, PlatformCompat.PatchMethod, null, cancellationToken, null, bodyProvided: true), null);

    /// <summary>对应 axios.patchForm 的显式取消令牌重载（令牌不作请求体），返回完整响应（状态码 / 响应头 / 请求消息 / 正文），Data 反序列化为 <typeparamref name="T"/>。</summary>
    public Task<AxiosResponse<T>> PatchFormFullAsync<T>(string url, CancellationToken cancellationToken)
        => SendTypedAsync<T>(FormShortcut(url, PlatformCompat.PatchMethod, null, cancellationToken, null, bodyProvided: true));

    /// <summary>对应 axios.patchForm 的显式取消令牌重载（令牌不作请求体），只交付正文：正文为空时返回 <c>default</c>，要完整响应用 <c>PatchFormFullAsync&lt;T&gt;</c>。</summary>
    public Task<T> PatchFormAsync<T>(string url, CancellationToken cancellationToken)
        => SendDataAsync<T>(FormShortcut(url, PlatformCompat.PatchMethod, null, cancellationToken, null, bodyProvided: true));

    /// <summary>表单快捷方法入口：默认 multipart/form-data，实例默认已是表单编码时保留实例值。</summary>
    private AxiosConfig FormShortcut(
        string url,
        HttpMethod method,
        Action<AxiosConfig>? configure,
        CancellationToken cancellationToken,
        object? data,
        bool bodyProvided = false)
        => Shortcut(url, method, configure, cancellationToken, data, AxiosContentType.MultipartFormData, bodyProvided: bodyProvided);

    /// <summary>按目标类型跑一次请求并交付正文；空正文返回 <c>default</c>。</summary>
    /// <remarks>与 <see cref="SendTypedAsync{T}(AxiosConfig)"/> 各直接 await 管线一次，不互相转调：多一层 await 每请求多造一个 Task。</remarks>
    private async Task<T> SendDataAsync<T>(AxiosConfig config)
    {
        // 响应对象按目标类型预先造好，由管线就地填充。
        var typed = new AxiosResponse<T>();
        var response = await SendAsyncCore(config, typeof(T), typed).ConfigureAwait(false);
        return CompleteTyped(typed, response).Data!;
    }

    /// <summary>按目标类型跑一次请求：预造强类型响应让管线就地填充；拦截器换掉响应对象时改走复制路径。</summary>
    /// <remarks>直接消费管线的 <c>ValueTask</c>（只 await 一次）：经公开入口会多一次 <c>AsTask()</c>，每请求多造一个 <see cref="Task{TResult}"/>。</remarks>
    private async Task<AxiosResponse<T>> SendTypedAsync<T>(AxiosConfig config)
    {
        // 响应对象按目标类型预先造好，由管线就地填充。
        var typed = new AxiosResponse<T>();
        var response = await SendAsyncCore(config, typeof(T), typed).ConfigureAwait(false);
        return CompleteTyped(typed, response);
    }

    /// <summary>把管线交回的响应收尾成 <typeparamref name="T"/> 响应：拦截器换对象时走复制，Data 类型不匹配时按错误模型释放正文并抛出。</summary>
    /// <param name="typed">预造的强类型响应，管线就地填充的那份。</param>
    /// <param name="response">管线实际交回的响应（拦截器可能换成了另一个对象）。</param>
    private static AxiosResponse<T> CompleteTyped<T>(AxiosResponse<T> typed, AxiosResponse response)
    {
        // 拦截器换掉了响应对象：走复制这条路径。
        if (!ReferenceEquals(response, typed))
        {
            return AsTyped<T>(response);
        }

        // Data 必须是 T：不匹配时报 ERR_BAD_RESPONSE。
        try
        {
            DataCast.EnsureCompatible<T>(typed.RawData, typed.Config, typed.Request);
        }
        catch (Exception ex)
        {
            // 响应已经成型（状态码 / 头 / 请求都在）：按 AxiosException.Response 的契约把它带进错误里。
            if (ex is AxiosException axios && axios.Response is null)
            {
                axios.Response = typed;
            }

            // 正文交不到调用方手里：流式正文必须在此释放，短路响应（Request == null）除外。
            if (typed.Request is not null)
            {
                (typed.RawData as IDisposable)?.Dispose();
            }

            typed.RawData = null;
            throw;
        }

        return typed;
    }

    /// <summary>把拦截器换回来的非泛型响应复制成 <typeparamref name="T"/>。</summary>
    /// <remarks>
    /// <paramref name="response"/> 由拦截器创建，所有权属于调用方：失败路径只能释放流式正文，不能改写它的字段。
    /// 拦截器复用同一个兜底实例时尤其重要——把 <c>Data</c> 置空会让下一次请求静默交付 <c>null</c>。
    /// </remarks>
    private static AxiosResponse<T> AsTyped<T>(AxiosResponse response)
    {
        try
        {
            return response.AsTyped<T>();
        }
        catch (Exception ex)
        {
            // 响应已经成型：类型不匹配同样属于「有响应」的解析失败，错误里要能读到状态码与响应头。
            if (ex is AxiosException axios && axios.Response is null)
            {
                axios.Response = response;
            }

            // 泛型参数与 responseType 不匹配（如 stream + GetAsync<byte[]>）：流式正文必须在此释放，短路响应除外。
            if (response.Request is not null)
            {
                (response.Data as IDisposable)?.Dispose();
            }

            throw;
        }
    }

    /// <summary>
    /// 组装一次快捷调用的<b>生效配置</b>：在实例默认值的副本上填写本次请求项，并标记 <see cref="AxiosConfig.EffectiveMerged"/>。
    /// <paramref name="bodyProvided"/> / <paramref name="tokenProvided"/> 区分「参数没给」与「给了 null / None」。
    /// </summary>
    private AxiosConfig Shortcut(
        string url,
        HttpMethod method,
        Action<AxiosConfig>? configure,
        CancellationToken cancellationToken,
        object? data = null,
        string? defaultContentType = null,
        bool bodyProvided = false,
        bool? tokenProvided = null,
        object? query = null,
        bool queryProvided = false,
        bool suppressBody = false)
    {
        var config = NewEffectiveConfig();

        // url 必填：null / 空白直接报错，要请求 baseAddress 请显式传 "/"。
        if (string.IsNullOrWhiteSpace(url))
        {
            throw AxiosException.InvalidUrl(url ?? string.Empty, config, message: "url 不能为 null 或空白：快捷方法的第一个参数是必填的请求地址" + "（要请求 baseAddress 本身请显式传 \"/\"）。");
        }

        config.Url = url;
        config.Method = method;

        // 表单快捷方法：configure > 方法默认 > 实例默认值；实例默认已是表单编码时保留。
        if (defaultContentType is not null && !IsFormContentType(config.ContentType))
        {
            config.ContentType = defaultContentType;
        }

        // 显式给令牌（含 None）时写回；没给令牌时以「可取消」为界。
        if (tokenProvided ?? cancellationToken.CanBeCanceled)
        {
            config.CancellationToken = cancellationToken;
        }

        if (bodyProvided)
        {
            // 令牌 / 配置落到 data 上时直接报错：两者都是参数放错位置。
            if (data is CancellationToken)
            {
                throw AxiosException.InvalidOption("CancellationToken 不能作为请求体传入，请使用 cancellationToken 参数。", config);
            }

            if (data is AxiosConfig)
            {
                throw AxiosException.InvalidOption(
                    "AxiosConfig 不能作为请求体传入。要按预先造好的配置发送请用 RequestAsync(config)"
                    + "（实例上另有 XxxAsync(url, config) 重载）；要在快捷方法里改配置请用 configure 参数。",
                    config);
            }

            // 显式 data（含 null）一律写回：null 表示「本次没有正文」，与通用入口写 Body = null 同义。
            config.Body = data;
        }

        // 不携带正文的方法（HEAD / OPTIONS）：不继承实例默认的 Body；configure 里显式写 Body 仍然生效。
        if (suppressBody)
        {
            config.Body = null;
        }

        if (queryProvided)
        {
            EnsureQueryPosition(query, config);

            // 显式 query（含 null）一律写回：null 表示「本次没有查询参数」，摘掉实例默认值。
            config.Params = query;
        }

        configure?.Invoke(config);
        ApplyRemoveHeaders(config);

        return config;
    }

    /// <summary>查询参数位置只接受能展平成键值的值：令牌 / 配置对象 / 请求体形态都算参数放错位置。</summary>
    /// <param name="query">调用方传在查询参数位置上的值。</param>
    /// <param name="config">本次请求的配置，写入异常上下文。</param>
    /// <exception cref="AxiosException">值不能作查询参数（<c>ERR_BAD_OPTION_VALUE</c>）。</exception>
    private static void EnsureQueryPosition(object? query, AxiosConfig config)
    {
        switch (query)
        {
            case CancellationToken:
                throw AxiosException.InvalidOption("CancellationToken 不能作为查询参数传入，请使用 cancellationToken 参数。", config);
            case AxiosConfig:
                throw AxiosException.InvalidOption(
                    "AxiosConfig 不能作为查询参数传入。要按预先造好的配置发送请用 XxxAsync(url, config) 重载；"
                    + "要在快捷方法里改配置请用 configure 参数。",
                    config);
            case Stream:
            case HttpContent:
                throw AxiosException.InvalidOption(
                    "Stream / HttpContent 不能作为查询参数传入：GET / DELETE / HEAD / OPTIONS 的第二个参数是查询参数；"
                    + "要发请求体请在 configure 参数里设置 config.Body。",
                    config);
        }
    }

    /// <summary>本次请求生效配置的起点：实例默认值的副本，已标记 <see cref="AxiosConfig.EffectiveMerged"/>。声明式门面共用这条起点。</summary>
    internal AxiosConfig NewEffectiveConfig()
    {
        var config = Defaults.Clone();
        config.EffectiveMerged = true;

        // 与 MergeConfig 同一口径：继承来的 *Set 标记不算调用方显式写过。
        config.ObservabilityOrNull?.ClearSetFlags();

        // 记下继承来的 transform 段长度：合并层只对这一段去重。
        config.TransformInheritedRequest = Defaults.TransformRequestCount;
        config.TransformInheritedResponse = Defaults.TransformResponseCount;
        return config;
    }

    /// <summary>按 <see cref="AxiosConfig.RemoveHeaders"/> 删头，必须在 configure 写完头之后执行。</summary>
    internal static void ApplyRemoveHeaders(AxiosConfig config)    {
        if (config.HasHeaders && config.RemoveHeadersSnapshot is { } removeHeaders)
        {
            foreach (var name in removeHeaders)
            {
                config.Headers.Delete(name);
            }
        }
    }

    /// <summary>媒体类型是否已是表单编码（<c>application/x-www-form-urlencoded</c> 或 <c>multipart/form-data</c>，后者可带 <c>boundary</c> 等参数）。</summary>
    private static bool IsFormContentType(string contentType)
        => MediaTypes.Is(contentType, AxiosContentType.FormUrlEncoded)
            || MediaTypes.Is(contentType, AxiosContentType.MultipartFormData);

    /// <summary>把 url/method 填进调用方传入的配置，交给管线按常规路径合并到实例默认值。</summary>
    /// <param name="config">调用方配置；<c>null</c> 表示未传，按普通快捷路径处理。</param>
    /// <param name="url">本次请求地址。</param>
    /// <param name="method">本次请求方法。</param>
    /// <param name="suppressBody">不携带正文的方法（HEAD / OPTIONS）：正文来自实例默认段（<see cref="Defaults"/> 本体、未改动的克隆、或没写过正文的配置）时不发出去，写在按请求配置上的正文照常发送。</param>
    private AxiosConfig WithUrl(AxiosConfig? config, string url, HttpMethod method, bool suppressBody = false)
    {
        // null 表示未传配置，按普通快捷路径处理。
        if (config is null)
        {
            return Shortcut(url, method, null, default, suppressBody: suppressBody);
        }

        // 与快捷方法同一套校验：url 为 null / 空白直接报错。
        if (string.IsNullOrWhiteSpace(url))
        {
            throw AxiosException.InvalidUrl(url ?? string.Empty, config, message: "url 不能为 null 或空白：快捷方法的第一个参数是必填的请求地址" + "（要请求 baseAddress 本身请显式传 \"/\"）。");
        }

        // 不就地修改调用方传入的 config；Clone() 同时清掉 EffectiveMerged。
        // 这份副本只是换了 url/method，正文归属仍是调用方那份的（Clone 会把正文重新标成既定值，这里还原）。
        var bodyInherited = config.BodyInherited;
        var copy = config.Clone();
        copy.BodyInherited = bodyInherited;
        copy.Url = url;
        copy.Method = method;

        // 与 Shortcut 同一口径：正文属于实例默认段时不带出去。
        if (suppressBody && IsInheritedBody(config, copy))
        {
            copy.Body = null;
        }

        return copy;
    }

    /// <summary>判断配置里的正文是否整体属于实例默认段（默认值本体 / 未改动的克隆 / 没写过正文的配置）。</summary>
    /// <param name="source">调用方传入的原始配置。</param>
    /// <param name="copy">已填好 url / method 的副本，正文归属已还原为来源那份的。</param>
    /// <returns><c>true</c> 表示正文来自默认段，不携带正文的方法不应发出去。</returns>
    private bool IsInheritedBody(AxiosConfig source, AxiosConfig copy)
        => ReferenceEquals(source, Defaults)
            || !copy.BodySet
            || (copy.BodyInherited && ReferenceEquals(copy.DefaultsOrigin, _defaultsOrigin));
}
