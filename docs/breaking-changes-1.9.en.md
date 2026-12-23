# AxiosNet 1.9 breaking changes

This is the **1.8 → 1.9** migration reference for callers upgrading from `AxiosNet` 1.8.x to 1.9.x; it matches the public surface shipped since 1.9.0.

There is a single change, and it removes a layer rather than adds one: generic shortcut methods deliver the body by default, matching the `RequestAsync` / `RequestFullAsync` split introduced for declarative calls in 1.8.

## 1. Generic shortcut methods deliver the body by default

The generic shortcut overloads of the ten verbs (`GetAsync<T>` / `PostAsync<T>` and so on, on both `AxiosClient` and the static `Axios` facade) now return `Task<T>`: you get the body directly, or `default(T)` when the body is empty. For the status code / response headers / request message use the new `XxxFullAsync<T>`, which returns `Task<AxiosResponse<T>>`.

| 1.8 | 1.9 |
| --- | --- |
| `Task<AxiosResponse<T>> GetAsync<T>(…)` | `Task<T> GetAsync<T>(…)` |
| — | `Task<AxiosResponse<T>> GetFullAsync<T>(…)` (new) |
| `var user = (await http.GetAsync<User>("users/1")).Data!;` | `var user = await http.GetAsync<User>("users/1");` |
| `var rsp = await http.GetAsync<User>("users/1");` (reads `rsp.Status` / `rsp.Headers` / `rsp.Request`) | `var rsp = await http.GetFullAsync<User>("users/1");` |

All ten verbs are covered: `Get` / `Delete` / `Head` / `Options` / `Post` / `Put` / `Patch` / `PostForm` / `PutForm` / `PatchForm`. Every argument shape — `(url, configure, ct)`, `(url, query / data, configure, ct)`, `(url, config)`, `(url, ct)` — is split into the two forms (31 body overloads + 31 full-response overloads on the client; 24 + 24 on the facade).

| Verb | Body (default) | Full response (new) |
| --- | --- | --- |
| GET | `GetAsync<T>` | `GetFullAsync<T>` |
| DELETE | `DeleteAsync<T>` | `DeleteFullAsync<T>` |
| HEAD | `HeadAsync<T>` | `HeadFullAsync<T>` |
| OPTIONS | `OptionsAsync<T>` | `OptionsFullAsync<T>` |
| POST | `PostAsync<T>` | `PostFullAsync<T>` |
| PUT | `PutAsync<T>` | `PutFullAsync<T>` |
| PATCH | `PatchAsync<T>` | `PatchFullAsync<T>` |
| form POST | `PostFormAsync<T>` | `PostFormFullAsync<T>` |
| form PUT | `PutFormAsync<T>` | `PutFormFullAsync<T>` |
| form PATCH | `PatchFormAsync<T>` | `PatchFormFullAsync<T>` |

- The non-generic `GetAsync(url)` and friends are unchanged: they still return `AxiosResponse` (`Data` is `JsonElement` / `byte[]` / raw text).
- The generic entry points `RequestAsync(config)` / `RequestAsync<T>(config)` / `RequestAsync<T>(Action)` are unchanged (since 1.8 `RequestAsync` returns the body and `RequestFullAsync` returns the full response).
- Empty body: `GetAsync<T>` returns `default(T)`; to tell "empty body" apart use `GetFullAsync<T>` (`Data` is `null`) or `DataOrThrow()`.
- Streaming bodies: `GetAsync<Stream>` returns the stream directly and disposing it returns the pool lease; use `GetFullAsync<Stream>` when you need response headers (such as `Content-Disposition`).
- A type mismatch (an interceptor replaced the response and `Data` is not `T`) still throws `ERR_BAD_RESPONSE` with `Response` attached, and a streaming body is still disposed.
- The source generator's call-site detection (`AxiosCallNames`) now recognises the ten `*FullAsync` names as well.

Bulk migration: rename `XxxAsync<T>(` to `XxxFullAsync<T>(` to restore the 1.8 behaviour; for calls that only need the body, drop `.Data!` and rename back to `XxxAsync<T>(`.
