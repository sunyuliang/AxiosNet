# AxiosNet 1.9 破坏性变更

本文是 **1.8 → 1.9** 的迁移对照，适用于从 `AxiosNet` 1.8.x 升级到 1.9.x 的调用方；内容与 1.9.0 起发布的公共面一致。

变化只有一处，朝「少写一层」的方向走：泛型快捷方法默认只交付正文，与 1.8 声明式层的 `RequestAsync` / `RequestFullAsync` 对齐。

## 1. 泛型快捷方法默认只交付正文

`GetAsync<T>` / `PostAsync<T>` 等十个动词的泛型快捷重载（`AxiosClient` 与静态门面 `Axios`）现在返回 `Task<T>`：直接拿到正文，正文为空时返回 `default(T)`。要状态码 / 响应头 / 请求消息，改用新增的 `XxxFullAsync<T>`，返回 `Task<AxiosResponse<T>>`。

| 1.8 | 1.9 |
| --- | --- |
| `Task<AxiosResponse<T>> GetAsync<T>(…)` | `Task<T> GetAsync<T>(…)` |
| — | `Task<AxiosResponse<T>> GetFullAsync<T>(…)`（新增） |
| `var user = (await http.GetAsync<User>("users/1")).Data!;` | `var user = await http.GetAsync<User>("users/1");` |
| `var rsp = await http.GetAsync<User>("users/1");`（读 `rsp.Status` / `rsp.Headers` / `rsp.Request`） | `var rsp = await http.GetFullAsync<User>("users/1");` |

覆盖全部十个动词：`Get` / `Delete` / `Head` / `Options` / `Post` / `Put` / `Patch` / `PostForm` / `PutForm` / `PatchForm`。每个动词的 `(url, configure, ct)`、`(url, query / data, configure, ct)`、`(url, config)`、`(url, ct)` 形态都同步拆成两份（实例 31 个正文重载 + 31 个完整响应重载；门面 24 + 24）。

| 动词 | 正文（默认） | 完整响应（新增） |
| --- | --- | --- |
| GET | `GetAsync<T>` | `GetFullAsync<T>` |
| DELETE | `DeleteAsync<T>` | `DeleteFullAsync<T>` |
| HEAD | `HeadAsync<T>` | `HeadFullAsync<T>` |
| OPTIONS | `OptionsAsync<T>` | `OptionsFullAsync<T>` |
| POST | `PostAsync<T>` | `PostFullAsync<T>` |
| PUT | `PutAsync<T>` | `PutFullAsync<T>` |
| PATCH | `PatchAsync<T>` | `PatchFullAsync<T>` |
| 表单 POST | `PostFormAsync<T>` | `PostFormFullAsync<T>` |
| 表单 PUT | `PutFormAsync<T>` | `PutFormFullAsync<T>` |
| 表单 PATCH | `PatchFormAsync<T>` | `PatchFormFullAsync<T>` |

- 非泛型 `GetAsync(url)` 等不变，仍返回 `AxiosResponse`（`Data` 是 `JsonElement` / `byte[]` / 原文）。
- 通用入口 `RequestAsync(config)` / `RequestAsync<T>(config)` / `RequestAsync<T>(Action)` 不变（1.8 起就是 `RequestAsync` 返正文、`RequestFullAsync` 返完整响应）。
- 空正文：`GetAsync<T>` 返回 `default(T)`；要区分「空正文」用 `GetFullAsync<T>`（`Data` 为 `null`）或 `DataOrThrow()`。
- 流式正文：`GetAsync<Stream>` 直接返回流，释放流即归还连接租约；要读响应头（如 `Content-Disposition`）用 `GetFullAsync<Stream>`。
- 类型不匹配（拦截器换回来的响应 `Data` 不是 `T`）仍抛 `ERR_BAD_RESPONSE`，异常带 `Response`，流式正文照常释放。
- 源生成器的调用点识别（`AxiosCallNames`）同步加入十个 `*FullAsync` 名称。

批量迁移：把 `XxxAsync<T>(` 改成 `XxxFullAsync<T>(` 即恢复 1.8 行为；只需要正文的调用去掉 `.Data!` 改回 `XxxAsync<T>(` 即可。
