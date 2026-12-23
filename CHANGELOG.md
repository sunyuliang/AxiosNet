# Changelog

本项目的所有重要变更记录在此文件。

格式基于 [Keep a Changelog](https://keepachangelog.com/)。版本号沿用 [Semantic Versioning](https://semver.org/) 的 `主.次.修订` 形式，但 **`1.x` 内允许带破坏性变更**：破坏性项单独写进「Changed (Breaking)」并在 `docs/breaking-changes-*.md` 给出迁移对照，**不发 2.0**——这个库的实际使用面小、迭代快，一次迁移文档比一个没人敢跳的大版本号更有用。

> **说明：本文件从 `1.5.0` 起建立，此前版本未追述。** 更早的历史（`1.4.x` 及以前）请以 git 提交历史为准；`1.x → 1.5` 的完整迁移对照见 [`docs/breaking-changes-1.5.md`](docs/breaking-changes-1.5.md)（英文：[`docs/breaking-changes-1.5.en.md`](docs/breaking-changes-1.5.en.md)），`1.7 → 1.8` 见 [`docs/breaking-changes-1.8.md`](docs/breaking-changes-1.8.md)（英文：[`docs/breaking-changes-1.8.en.md`](docs/breaking-changes-1.8.en.md)），`1.8 → 1.9` 见 [`docs/breaking-changes-1.9.md`](docs/breaking-changes-1.9.md)（英文：[`docs/breaking-changes-1.9.en.md`](docs/breaking-changes-1.9.en.md)）。每个条目只记录能从版本 tag 与对应提交中取证的改动。

## [Unreleased]

### Changed (Breaking)

- 泛型快捷方法默认只交付正文：`GetAsync<T>` / `PostAsync<T>` 等十个动词的泛型重载（`AxiosClient` 与 `Axios` 门面，实例 31 + 31、门面 24 + 24 个）现在返回 `Task<T>`，正文为空时返回 `default(T)`；要状态码 / 响应头 / 请求消息改用新增的 `XxxFullAsync<T>`（返回 `Task<AxiosResponse<T>>`）。非泛型 `GetAsync(url)` 与通用入口 `RequestAsync` / `RequestFullAsync` 不变。迁移见 [`docs/breaking-changes-1.9.md`](docs/breaking-changes-1.9.md)（英文：[`docs/breaking-changes-1.9.en.md`](docs/breaking-changes-1.9.en.md)）。

### Fixed

- `[Format]` JSON 桥（`AxiosJsonFormat.ApplyTo`）在读取方向把转换失败统一包成 `JsonException`：目标类型既没有字符串转换器、`Convert.ChangeType` 也转不动时，此前会漏出裸 `InvalidCastException` / `FormatException`，按 `catch (JsonException)` 处理反序列化失败的调用方接不到。异常类型与同方法内「非字符串 token」的抛错一致，原始异常保留在 `InnerException`。
- `RetryPolicy.GetDelay` 在退避数值极大（大 `BackoffFactor` 乘上较后尝试序号）时，此前先把毫秒数交给 `TimeSpan.FromMilliseconds` 再夹到 `MaxDelay`，超出 `TimeSpan` 可表示范围会抛裸 `OverflowException`；现在先在 double 域与 `MaxDelay` 比较，超限直接返回上限。
- `application/x-www-form-urlencoded` 正文展平过程中字段名 / 值格式化回调或取值抛错时，此前只处理了环与文件部件两类已知失败，已装入的 `FormFile` / 流会泄漏；现在其余异常同样先回收成员里的流与文件内容再上抛。
- `AxiosContent.Register` 与 `Unregister` 并发时，注册计数可能短暂回到 0 而跳过 `Lookup` 的扫描，导致刚注册的序列化器被当成未注册；计数改为在入表前预增，消除该可见性窗口。
- 拦截器快照缓存的数组与方向此前分开读写，`Snapshot()` / `SnapshotReversed()` 与 `Add` / `Eject` / `Clear` 并发时可能拿到方向相反的旧数组；快照数组与方向现在作为同一个不可变对象发布。
- 声明式 `[Multipart]` 的 HEAD / OPTIONS 请求（请求模型与接口代理）在没有可发部件（全部部件为 `null`）时仍会继承实例默认的 `Defaults.Body`；现在与其它 HEAD / OPTIONS 声明同口径，不继承默认正文，方法自身有部件时照常发送。
- `validateStatus` 委托抛出的异常在短路响应（含缓存命中）与缓存 304 复验两条路径此前漏出裸异常，未按统一错误模型归一；现在与网络路径同口径转为 `ERR_BAD_RESPONSE` 的 `AxiosException`（`Cause` 保留原异常）。
- 缓存策略的 `Vary` 解析此前未按注释承诺去重：重复的字段名（含大小写不同的同名字段）原样留在 `AxiosCacheEntryPolicy.Vary` 中，现在只保留首次出现。
- 备用端点冷却到期时刻此前直接做 `now + ticks` 加法：`Failover.Cooldown` / `MaxCooldown` 设成极大值（如 `TimeSpan.MaxValue`）时溢出为负数，端点进入冷却后立刻被判定可用；现在饱和到 `long.MaxValue`。
- `AxiosConfig.Clone` 对 `Params` / `Body` 的可变字典隔离此前只覆盖少数固定字典类型，`Hashtable`、`OrderedDictionary`、`Dictionary<string, int>`、`Dictionary<int, string>` 等与调用方共享同一实例，请求在途改写会改掉本次查询串 / 请求体；现在 `OrderedDictionary` 保持类型与顺序、`Hashtable` 等 `ICloneable` 字典按原类型克隆，其余退化成按字符串键的 `Dictionary<string, object?>`。
- 连接池 `Prewarm` 与 `Dispose` 并发时，候选节点可能在关闭遍历完成后仍被发布进字典（驱逐计时器已释放，节点泄漏）；现在发布前在锁内复核关闭标志，关闭后到达的候选节点立即释放并抛 `ObjectDisposedException`。
- `ResponseReader` 在声明长度读满后的探测读把解压流的 `InvalidDataException` 归成 `ERR_NETWORK`，与普通读取路径解压失败报 `ERR_BAD_RESPONSE` 不一致；现在让该异常冒泡由外层统一归口。

### Changed

- `AxiosHeaders` 批量 `Set(IEnumerable<KeyValuePair<string, string?>>)` 改为按最终长度上界一次分配数组后原地应用，去掉 `List` 缓冲 + `ToArray` 的双分配；只有批次真的删掉条目时才裁剪一次。

## [1.8.2] - 2026-12-01

### Added

- 请求构造链扩展 `AxiosConfigExtensions`（25 个方法）：`new AxiosConfig().WithUrl(..).WithBearer(..).WithBody(..)` 链完直接交给发送入口，不必先 `new` 再逐行赋值。覆盖 url / method / 头 / 凭据 / 查询 / 正文 / 媒体类型 / 超时与总预算 / 取消 / 响应类型 / 正文上限 / 重试 / 熔断 / 幂等键，每项都有对应的 `Without*` 或 `With*Policy` 用来压住实例默认值。
- 服务端证书校验的 `CertificateValidationOptions`（`RevocationMode` / `RevocationFlag` / `AllowAiaDownloads`），挂在 `ConnectionPoolOptions.CertificateValidation` 与 `ConnectionTransportOptions.CertificateValidation` 上：给服务端证书补吊销检查（CRL / OCSP）。默认 `NoCheck`，与运行时原有行为一致；设 `Online` 即接近浏览器的校验口径。net8.0 直接落到 `SslClientAuthenticationOptions.CertificateChainPolicy`；net6.0 与 netstandard2.0 在验证回调里重建链，`AllowAiaDownloads = false` 在这两个目标上无法生效（AIA 下载发生在运行时那一轮建链），建池时报 `ERR_BAD_OPTION_VALUE` —— 能关 AIA 下载的只有 net8.0。
  链策略固定带 `serverAuth` 用途：赋值 `CertificateChainPolicy` 会整体替换运行时策略，漏掉它等于放开证书用途校验。

### Fixed

- HEAD / OPTIONS 不再把实例默认正文发出去：`HeadAsync` / `OptionsAsync` 的 `(string, AxiosConfig)` 重载与声明式 `[Head]` / `[Options]` 此前会继承 `Defaults.Body`，与同名的 lambda 重载不一致；正文属于默认段（`Defaults` 本体、未改动的 `Clone()` 副本、没写过正文的配置）时压制，写在按请求配置上的正文（包括从默认值派生后重写的）仍然发送。接口代理（`Create<T>()`）这条路同样压制：`[Head]` / `[Options]` 方法没绑正文时不再继承实例默认值，方法自己声明了正文（`[Body]` 或未标注参数）则照常发送。
- 把实例默认值（或其 `Clone()` 副本）当按请求配置传回时，`Serialization.TransformRequest` / `TransformResponse` 不再执行两遍：合并层按「派生自本实例默认值」识别继承段，此前只认库自己组装的配置。
- 401 重放保留调用方自备正文上的全部内容头：此前快照只还原 `Content-Type`，`Content-Encoding` / `Content-Language` 等随重放丢失，服务端会把压缩体当原文读。
- 响应拦截器在 `onRejected` 里返回同一个兜底响应实例时，第二次请求不再静默交付 `null`：失败分支此前会改写那个响应的 `Data`，而它属于调用方，第一次报错就把它永久改坏，第二次 `DataCast` 看到 `null` 直接放行。
- 嵌套重试预算在外层拒绝时退还内层令牌，与 `Refund()` 既有注释「预算套预算时内层一起退」一致；此前外层拒绝后内层额度被白白吃掉。
- `AxiosDynamic.CopyTo` 在起始下标超出目标数组长度时，改按 `arrayIndex` 参数报错：此前复用「容量不足」那条判定，`ParamName` 指向 `array`、消息里还会出现 `-1` 这类负数剩余容量。异常类型不变（仍是 `ArgumentException`）。

## [1.8.1] - 2026-11-27

### Added

- `AxiosClient.Pooled` / `AxiosClient.WithHandler` / `AxiosClient.WithSharedPool` 三个具名工厂，等价于对应的构造函数重载。

### Changed (Breaking)

- `AxiosResponse.RawBody` 是原始正文的唯一来源，`RawText` 由它按 charset 派生（首次读取才解码）：错误响应、短路 / 缓存命中与 `byte[]` 形态的 `Data` 不需要 `Observability.CaptureRawResponseBody` 就有 `RawBody`，成功响应打开该开关后 `RawText` 也可读。此前 `RawText` 只服务错误体、`RawBody` 只受开关控制，两者不可能同时有值。错误响应的字节超过 64 KB 时只留文本。迁移：不再能用 `RawBody is null` 判断「没开开关」，该判断请读 `Config.Observability.CaptureRawResponseBody`。

### Fixed

- 修复优化相关问题。

## [1.8.0] - 2026-11-23

### Added

- `ApiClient.RequestFullAsync<TResponse>` / `AxiosClientDeclarativeExtensions.RequestFullAsync<TResponse>`（各两个重载）：交付完整响应（状态码 / 响应头 / 请求消息 / 正文），与 `RequestAsync` 共用同一套装配与授权。

### Changed (Breaking)

- 声明式默认只交付正文：`RequestAsync` 返回 `Task<TResponse>`（此前 `Task<AxiosResponse<TResponse>>`），正文为空时返回 `default(TResponse)`，与接口式 `Task<T>` 形态一致；读响应元数据改用 `RequestFullAsync`。`RequestStreamAsync` 不变。
- 快捷方法第二个参数的语义只看动词：`GetAsync` / `DeleteAsync` / `HeadAsync` / `OptionsAsync` 的第二个参数改为查询参数（参数名 `data` → `query`，写入 `Params`），读动词要发正文改写 `c => c.Body = ...`；`Stream` / `HttpContent` 落在查询参数位置抛 `ERR_BAD_OPTION_VALUE`。
- `RootBodyAttribute` 删除，`[Body]` 用两种构造形态区分正文位置：无参 `[Body]` 是整份正文（原样发送、独占），`[Body("名")]` 是聚合正文里的一个键。`BodyAttribute.Name` 改为 `string?`（`null` 表示整份正文）；`RequestModelMemberBuilder.RootBody()` / `InterfaceParameterBuilder.RootBody()` 删除，改用无参 `Body()`。迁移对照见 [`docs/breaking-changes-1.8.md`](docs/breaking-changes-1.8.md)。
- 正文形态不再由「正文来源个数」决定：此前单个正文来源原样发送、出现第二个才合并（`[RootBody]` 还会展开结构化值的属性），现在只看值自身——无参 `[Body]` 永远原样发送，其它来源永远按键聚合。无参 `[Body]` 与任何其它正文来源写在一起改在构建期报错（请求模型由 `AXA017` 在编译期报；接口式由绑定构建器在 `Create<T>()` 时按同一句错误报 `ERR_BAD_OPTION_VALUE`），错误消息给出「换通道」与「改成键」两条出路。

### Changed

- OpenAPI 生成器把必填的内联对象请求体（JSON / 表单媒体类型）直接展开成请求类上的正文键 `[Body("wire")]`（接口式是参数），不再生成只包一层的 `Body` 类型；`$ref` 共享组件、`additionalProperties`、可选正文、键名仅大小写不同、XML / 自定义媒体类型仍保留单个 `[Body]` 成员。
- 接口式示例的复合参数统一标 `[Body]`，正文不再多包一层参数名，与模型式示例对齐；`DemoApiServer` 相应去掉 `payload` 解包。绑定规则本身未变。

## [1.7.2] - 2026-11-21

### Added

- `[Body("名")]`：显式指定聚合正文的键名，优先级高于 `[JsonPropertyName]`；省略或空白时回退 `[JsonPropertyName]`、再回退成员名。`[RootBody]` 不接受名字（它描述的是整个正文，不是某一个键）。

### Changed

- OpenAPI 生成器不再把工具版本与文档版本写进生成文件的头注释（现在是 `// Generated by axiosnet-gen from "文档标题". Do not edit.`）：同目录的 `axiosnet-gen.manifest.json` 仍记录 `generator` 版本，`--version` 输出不变。重新生成已有产物时只会看到这一行注释变化。

### Changed (Breaking)

- 声明式元数据的公开签名（源码兼容、二进制不兼容，重编译即可）：
  - `BodyAttribute()` → `BodyAttribute(string name = "")`，并新增只读属性 `Name`；
  - `InterfaceParameterBuilder.Body()` / `RequestModelMemberBuilder.Body()` → `Body(string? name = null)`；
  - `RequestModelMemberBuilder.FieldName(string)` → `FieldName(string, bool nameFromAttribute = true)`：显式调用即视为显式命名，聚合正文不再套命名策略（此前按「字段名与成员名是否相同」推断）。
- 声明式 API 的默认参数绑定改为**只看 HTTP 方法、不看成员类型**：
  - POST / PUT / PATCH 上的全部未标注属性 / 参数按键名聚合成**一个对象**作为请求体；1 个成员也加壳（`{ "page": 2 }`）。键名 `[Body("名")]` 优先，其次 `[JsonPropertyName]`，否则成员名（接口式为参数名）；只有成员名才套 `PropertyNamingPolicy`（默认 camelCase）；多个成员键名重复在构建期报错。此前只有「恰好 1 个非标量成员」才被推断为正文，且正文是该值本身、不加壳。
  - GET / HEAD / OPTIONS / DELETE 及其它方法上的未标注成员保持 Query（与是否标注 `[RootBody]` 无关）；显式 `[RootBody]` 独占正文时原样发送、不加壳。
  - `[Body]` 的语义改为「聚合正文里的一个键」：可标注多个，可与 `[Query]` / `[Header]` / `[Path]` 同用，重复键在构建期报错；任何 HTTP 方法上都强制进正文。
  - 新的 `[RootBody]` 承接原来 `[Body]` 的整份正文语义：独占正文时原样发送；与 `[Body]` / 未标注成员（以及其它 `[RootBody]`）一起时合并到同一层（`[RootBody]` 结构化值展开属性、其余值按键写入，`[Body]` / 未标注成员按键写入），重复键报错。与 `[Multipart]` 互斥。旧的 `[Body]` 原始正文写法需迁移为 `[RootBody]`。
  - 排除默认正文：`[Query]` 把成员拉回查询串，`[Header]` / `[HeaderCollection]` / `[Path]` 换通道，`[ApiIgnore]` 完全不发。
  - 默认正文支持 JSON 与 `application/x-www-form-urlencoded`；multipart 请改用 `[Multipart]`，XML / 自定义序列化器请给成员显式标 `[RootBody]`（否则构建期给出明确错误）。
  - net6.0 的 System.Text.Json 不支持 `DateOnly` / `TimeOnly`：默认正文包含这类成员时会像显式 `[RootBody]` 一样在序列化阶段报错。

### Fixed

- `Cache-Control` 的引号状态机不再让畸形头值吞掉后续指令：此前遇到未闭合引号会把后面的内容整段当成引号内的值，`max-age=60, x="a,b, no-store` 里的 `no-store` 因此被丢掉，本不该落库的响应被缓存了下来（`Server` / `Intersection` 模式下可复现）。现在引号不成对时退回「按所有逗号切分」逐条识别；未闭合引号之后（含其内）的新鲜期指令（`max-age` / `s-maxage` / `stale-*`）一律不采信，引号之前的指令本身可信、照常生效，因此畸形头值既吞不掉 `no-store`，也延长不了缓存寿命。合法引号内的逗号照旧豁免，`quoted-pair`（`\"` / `\\`）按转义处理并在取值时解开（取值含反斜杠的扩展指令会看到差异）。
- `MemoryCacheStore` 覆盖同一个键时同样受 `MaxBytes` 约束：此前「覆盖已有键不增加条目数，满了也放行」让同一个键换成超大正文直接把占用推过上限（`ApproximateBytes` 可达上限的数倍），此后新键因容量不足被静默拒收、缓存退化成只读。现在覆盖前先退回旧条目的字节再按新尺寸重新判容量，放不下就保留旧条目。
- 流式响应的包装流被释放后，读 / 写 / Flush 一律抛 `ObjectDisposedException`（消息为「响应流已释放」）：此前用同一个调用方令牌读第二次会命中已释放的链接源，抛出「The CancellationTokenSource has been disposed」这类内部实现细节（`TimeoutStream` 把链接源缓存了下来，`OnReleased` 已释放它）；预算在构造时即耗尽的流此前报成 `ECONNABORTED`，普通路径则可能静默读回 0。现在释放位在 `OnReleased` 里先置位，三条入口都先判释放态。
- net6.0 上聚合正文里的 `DateOnly` / `TimeOnly` 成员改由库直接报错（`NotSupportedException`，消息指出改法与升级路径），请求不发出：此前结局取决于消费方实际加载的 System.Text.Json 版本——6.x 报错、7.x 起静默写成 `2026-10-22` 一类的字符串，与「在序列化阶段报错」的承诺不符。成员显式标了 `[Format]`、或实例钩子 `Serialization.ValueText` 给出文本形态时照旧按文本写出（线上形态由调用方选定）。net8.0 行为不变。
- 声明式默认正文（`[Body]` / 未标注成员 / 多个 `[RootBody]` 合并出来的那个对象）的行为校准：
  - 键顺序＝声明顺序，`[Body]` 不再被整段提前到 `[RootBody]` 之前；
  - 成员没有 `[Format]` 时照样走实例钩子 `Serialization.ValueText`，集合成员逐元素问钩子、钩子不处理的元素按声明类型写出；
  - AOT 下成员类型没进 `JsonTypeInfo` 图时，标量按 System.Text.Json 默认形态写出，只有结构化类型才报缺元数据（`decimal` 之类的标量成员不再整条请求失败）。
- 表单形态的合并正文按**线上形态**（百分号编码之后）比较键名：非 ASCII 键名不再绕过重复键检查、把两个同名键发出去。
- 合并正文装配失败时，错误消息给的是键名而不是内部类型名，并按 `FormFile` 契约回收成员里的流 / 文件内容。
- 合并成对象的正文装不下文件部件：`Stream` / `FormFile` / `HttpContent` 成员一旦需要合并到同一层就在构建期报错并指向 `[Multipart]`（此前直到序列化阶段才失败）。
- 显式声明的键名不再被 JSON 命名策略二次改写：`[JsonPropertyName("Id")]` 与属性名完全相同时，此前会被转成 `id`，与响应侧（同一特性按 `Id` 反序列化）不一致；`[Body]` / `[RootBody]` / 未标注成员三条通路现在统一按「声明来自特性」判定，不再靠「字段名 != 成员名」的字符串比较反推。
- `[Body]` 与 `[RootBody]` 标在同一个成员上时在构建期报错：此前会把这个值同时展开一次、再按键写一次，正文翻倍且可能自相矛盾。
- 仅大小写不同的正文键只在 **JSON 通道**于构建期报错：表单（`application/x-www-form-urlencoded`）的键名由接收端解释，此前不分通道一律拒绝，带 `[BodyContentType("application/x-www-form-urlencoded")]` 的合法表单直接发不出去（`[Body("a")]` 与 `[Body("A")]` 是两个字段）。
- 结构化 `[RootBody]` 展开后的键按大小写不敏感判重（JSON 通道）：两个 `[RootBody]` 各自类型内部合法、展开到同一层才撞的 `Tag` / `tag`，此前静默发出两个键，而服务端大小写不敏感时后者覆盖前者。
- multipart 部件名空白时回退属性名：`[JsonPropertyName("")]` 与 `FieldName("")` 此前得到空部件名，直到运行期才报「缺少字段名」；`FieldName("")` 同时按未命名处理（不再跳过 JSON 命名策略）。
- 合并正文的报错文案不再把显式 `[Body("名")]` 说成「未标注成员按键名聚合」：multipart 与自定义序列化器两条分支都改说「合并正文（[Body] 按键名写入 / 未标注成员按键名聚合）」。
- `[JsonPropertyName(null)]` 在 JIT 与 AOT 下判定一致：此前反射侧按「特性存在」、生成器按「取到名字」判定是否显式命名，同一个模型在两种宿主下会发出不同键名。

## [1.7.1] - 2026-11-18

### Changed

- `Warmup()` 预热失败后不再永久置「已预热」：静态首用或 `HttpConnectionPool.Prewarm` 抛异常时回滚实例标记，下一次调用重新尝试。此前失败一次之后每次调用都静默返回 `false`，调用方既拿不到重试机会、也看不到失败原因（`WarmupTests` 已固化「容量恢复后能预热成功」）。
- 源生成器的类名与 hint 名换形态：哈希从 32 位改成 64 位（16 位十六进制），请求模型与接口代理的前缀截到 64 字符、对象形状截到 48 字符。32 位哈希在类型名多时有撞车余地，撞了就是 `AddSource` 抛 `ArgumentException`——用户看到的是「生成器崩溃」而不是「我的类型名冲突」。把生成产物提交进版本库的用户会看到一次全量重命名。
- OpenAPI 生成器：字段名里的 BMP 外字母（如 CJK 扩展 B 区）转义成 `_uXXXXX` 再进标识符。C# 标识符只接受 BMP 码位，直接写代理对会让生成的模型编译不过（CS1056）；字段原名仍由 `JsonPropertyName` 保留，序列化行为不变。
- 单飞（`SingleFlight`）的跟随者直接跟随在途的那一轮，不再先创建一个注定落选的领导者；在途登记改为按「键 + 实例」移除，换任期间不会摘掉新上位的领导者。

### Fixed

- `OnSendingRequest` 钩子把正文换成另一份时，头隔离外壳不再无人释放；钩子对内容头的改写也不会叠到下一次尝试或另一条对冲分支上（正文所有权现在是显式契约，由 `SendingRequestHookTests` 守着重试重放）。
- 表单百分号编码按 `Encoding.GetBytes` 实际写入的字节数切片，不再按预算的字节数。
- 增量生成管线的值相等数组：`default` 实例与 `Empty` 现在哈希一致（此前两者相等但哈希不同，等于每次编译都判「变了」）。

## [1.7.0] - 2026-11-17

### Added

- 预热入口，用来摊掉首条请求的固定成本：`HttpConnectionPool.Prewarm(uri, transport?)` 预建指定 origin 的节点（Handler 与 `HttpClient`），`AxiosClient.Warmup()` / `Axios.Warmup()` 额外跑热静态首用（JSON 选项校验与转换器、响应解码器、状态文案与媒体类型判定）并按 `Defaults.BaseAddress` 预建节点。两者都**只建节点、不建连**——TCP 仍然由第一条真正的请求建立。
  - 「预热过」记在**实例**上：`Warmup()` 第二次调用返回 `false` 且不再执行；`Axios.Reset()` 换掉默认实例后标记随之重置。`Prewarm` 幂等（节点已在时只是一次哈希查找），同样受 `MaxEndpointCount` 与空闲驱逐约束。（`Unreleased` 起：预热抛异常会回滚标记，下一次调用重新尝试。）
  - `Warmup()` 的基地址必须是绝对 URI，否则抛 `ERR_BAD_OPTION_VALUE`（不静默跳过）；已释放的实例与请求同一口径抛 `ERR_CANCELED`，池已释放后 `Prewarm` 抛 `ObjectDisposedException`。
- 观测实现可整套替换：新增 `IAxiosTelemetrySink`、`AxiosTelemetrySink`（全空实现的基类）与观测句柄 `AxiosRequestTrace`，赋 `AxiosTelemetry.Sink` 即接管 span / 指标 / 事件三路输出，内置那套**同时停用**（不是叠加）；赋 `AxiosTelemetrySink.Off` 则彻底关掉。此前 `AxiosTelemetry` 是静态类，包外只能按 `ActivitySource` / `Meter` 名字订阅再自行翻译，既接不进公司自己的管道，也关不掉内置的那套。默认行为不变（`Sink` 默认指向内置实现）。
  - 可替换实现是第三方代码，它违约抛异常时**只丢掉那一次观测，不改写请求结果**：派发统一经 `AxiosTelemetry.Dispatch` 的护栏，`finally` 里的收尾异常不再把一条 200 换成观测异常、也不再盖掉真正的失败原因；在途请求计数照常归零（否则 `Dispose()` 永远等不到 0，池与 Handler 一直不释放）——`EnterRequest` 抛了就不补 `ExitRequest`，水位不会变负。
  - `IsEnabled` 的管辖范围写明：只管请求级生命周期（开句柄 / 成功 / 失败上报），缓存、重试、闸门、池与租约这些事件不看它；要整体静音用 `AxiosTelemetrySink.Off`。
- 源生成器新增两条编译期诊断：`AXA016`（路由模板里的 `{name}` 没有任何成员用 `[Path]` 绑定，名字比对大小写不敏感）与 `AXA017`（`[RootBody]` 与 `[Multipart]` 同用）。二者此前只在运行期由绑定构建器报错。
- 缓存条目可导出与重建：新增 `AxiosShortCircuit.Restore(...)`，供自定义 `IAxiosCacheStore` 从自己的存储格式重建条目；新增只读视图 `MultiValueHeaderValues` / `CachedAt` / `CachedAge`，用于把多值响应头、落库时刻与落库龄期写进自己的存储格式。此前这三项在包外读写不到，自建 Redis / 共享缓存会静默丢失多条 `Set-Cookie` / `Vary` 的全部值、`ETag` / `Last-Modified` 的优先来源，以及 `Age` 的推进。
- 新增 `AxiosResponse<T>.DataOrThrow()`：正文为空时抛 `AxiosException(ERR_BAD_RESPONSE)`（消息带期望的类型名，异常带 `Config` / `Response`），用于替代 `Data!` —— 后者遇到空正文会退化成不带请求上下文的 `NullReferenceException`。空正文合法时继续用 `Data`。
- 反射缓存（对象形状 / 属性元数据）新增条目上限：条目数达到 `ClearThreshold`（目标上限的 2 倍：形状 4096 条、属性元数据 8192 条）时整体清空。此前这两份缓存以 `Type` / `PropertyInfo` 为强引用键、没有任何上限，插件或可回收 `AssemblyLoadContext` 场景下会把已卸载程序集的类型一直挂在字典里，`Unload()` 永不生效。阈值取 2 倍而不是目标上限本身，是为了避开「工作集略超上限 → 每来一个新条目就清一次表 → 之后每条都要重新反射构建」的稳态重算：一次清空的 O(n) 摊到随后再插入的 n 条上，摊还约为每插入一次。清空后旧类型的强引用消失，程序集随即可回收。

### Changed (Breaking)

- 实例级选项独立成 `AxiosClientOptions`：代理 / 凭据 / Cookie / 重定向次数 / 连接池 / 并发容量这七项决定连接层与闸门的形态，构造实例时定型，所以从 `AxiosConfig` 上移除（`Transport.Proxy` / `Credentials` / `WithCredentials` / `MaxRedirects` / `Pool`、`Resilience.Concurrency.MaxInFlight` / `MaxQueue`），改为构造参数 `new AxiosClient(defaults, options)`；`Axios.Create` 的三个重载同步加 `AxiosClientOptions? options`。写错位置现在是**编译错误**，不再等到发请求时抛 `ERR_BAD_OPTION_VALUE`；带 `*Set` 标记的运行期守卫、闸门容量不一致的报错一并删除。
  - 容量类的非法值（`MaxInFlight` / `MaxQueue` 为 0 或负数）改在**构造期**报错；`MaxRedirects` 为负同样在构造期报错。
  - 新增**只读**快照 `AxiosClient.Options`：已回填连接池的实际生效值（代理 / 凭据 / 重定向 / Cookie / 池选项），读到就是真实行为；构造结束时冻结，之后赋值**抛 `ERR_BAD_OPTION_VALUE`**（此前是「静默改了不生效」——那和本项「写错位置要立刻报错」的立论自相矛盾）。
  - `MaxQueue` 必须与 `MaxInFlight` 同时给：没有闸门就没有队列，只写排队深度现在构造期报错，不再静默忽略。
  - `AxiosClientOptions.Clone()` 转为公开：容器 / 门面是「先登记、后惰性创建」，登记时留一份副本，避免两者之间被改。
  - 闸门容量在**构造期定稿**：闸门仍是首个受限请求才创建，但容量取构造时的 `MaxInFlight` / `MaxQueue`。否则「构造后改这两项」会变成「没发过请求的实例上生效、发过的实例上不生效」——同一次赋值两种结果，最难排查。
  - 按请求可变的另一半保持不变：`Transport.Profile` / `MaxRate` / `HttpVersion` / `VersionPolicy`、`Resilience.Concurrency.QueueTimeout`、`Timeout` 等仍在 `AxiosConfig` 上。
  - 包装入口同步加 `options`，否则这些能力从容器 / 声明式入口根本够不到：`AddAxiosClient(configure, options, pipeline)`、`AddApiClient(baseAddress, configureDefaults, options, configure)`、`AddApiClient(name, baseAddress, configureDefaults, options, configure)`、`new ApiClient(baseAddress, configureDefaults, options)`。`options` 都插在「配置」之后、「管线 / 门面配置」之前，按位置传旧参数会编译失败（类型不同，不会静默错位）。
- 跨终端资源从「一格槽位」改为可登记多个：`AxiosAttemptContext.Slot` → `Lease`，`WithSlot(IDisposable?)` → `WithLease(IDisposable)`（`null` 直接抛 `ArgumentNullException` —— 它是「悄悄丢掉前一个租约」的入口）。登记改为**追加**而不是覆盖，释放走登记顺序的逆序；`AxiosAttemptResult.SlotTransferred` 随之改名 `LeasesTransferred`，含义扩成「上下文里登记的租约全部已随正文转交」。此前一次尝试只能携带一个跨终端资源，闸门槽位与流式正文的所有权凭证只能靠一个布尔区分主人，第二个资源（审计会话、外部租约、批处理句柄）无处安放，抢同一格就会泄漏前一个。
  - 常见路径零分配不变：只有一个租约（绝大多数请求就是闸门槽位）时直接裸放，登记第二个才合成链表节点。
  - 释放时**收集全部失败**再抛：只有一个失败按原样重抛（类型与堆栈保留），多个失败抛 `AggregateException`。此前 `try/finally` 链里后一个异常会盖掉前一个，「谁还漏着」这条线索直接消失。

### Changed

- 响应 `Content-Type` 改为**按需解析**：装配响应时只留原始头值（不复制字符串、不构造 `MediaTypeHeaderValue`），媒体类型与字符集在第一次读 `Config.Response.MediaType` / `CharSet`、或正文转换真正用到它们时才拆一次并缓存；引号、转义、多值等形态回落 BCL 解析，结果与 `MediaTypeHeaderValue.TryParse` 逐字一致。字节（`byte[]` / `arraybuffer`）与流式响应一次都不解析，`Content-Type` 缺失 / 非法的判定口径不变。要读正文的响应仍需主值与字符集两段子串（文本、标量、强类型业务对象都一样：UTF-8 字节判定要看字符集），省下的是每条响应一整个媒体类型对象图（256 B；要读正文时换成 88 B 子串）。对外契约不变。
- 快捷方法的 `data` 位置现在拦住「放错位置的参数」：把 `AxiosConfig` 传进 `data` 抛 `ERR_BAD_OPTION_VALUE`（消息指路 `RequestAsync(config)`），与原有的 `CancellationToken` 护栏同一口径。此前 `object? data` 会把配置对象当正文：静态门面 `Axios.GetAsync(url, config)`（门面没有 `(url, config)` 形态）与表单动词 `PostFormAsync(url, config)` 都能编译，结果要么把配置序列化进正文，要么退化成 `ERR_BAD_REQUEST`「正文序列化失败」——错误码与真实原因无关，而同一行代码在 `AxiosClient` 上走的却是配置形态。**重载数量不变**：把 `(url, config)` 或 `(url, ct)` 删掉会让这两类错用从「明确报错」退化成「静默把配置 / 令牌当正文发出去」，护栏只能加在现有重载内部，不靠删重载来消除歧义。
- `AxiosException.Message` 对非 2xx 响应追加请求方法与 URL（默认剥 query / userinfo / fragment）与尝试序号，便于开了重试 / 换端点 / 对冲后定位打到哪个端点、第几次尝试；前缀 `Request failed with status code {status}` 保持不变。路径段本身不脱敏，凭据放在 path 里的接口需自行脱敏（见 README「错误处理」）。
- 声明式装配失败的消息补上「哪一步、哪个字段」：`Request could not be built from 'UserRequest' (query parameter 'UserRequest.Page'): ...`。此前路径 / 查询 / 请求头取值或格式化抛错时只有一句底层消息，`targetName` 只到模型名；现在字典映射还带上键名（如 `UserRequest.Extra[boom]`）。错误码仍是 `ERR_BAD_REQUEST`，`Cause` 仍是该字段上真正抛出的原始异常，未多包一层。
- 请求模型**声明非法**改走统一出口：`ApiClient.RequestAsync` / `GetUri` / `RequestStreamAsync` 现在抛 `AxiosException(ERR_BAD_OPTION_VALUE)`，原始异常在 `Cause`。此前是裸 `InvalidOperationException`（且发生在 `BuildConfig` 之前，不受绑定错误那条出口保护），`catch (AxiosException)` 抓不到。`AxiosAotMetadataException` 例外，仍原样抛出（专供「源生成器没启用」，调用方可能专门捕获）。
- 请求体压缩不再多复制一份成品：压缩后直接引用缓冲区有效段（此前是 `MemoryStream.ToArray()`），压缩期间的峰值从「缓冲区 + 成品」两份降到一份。配置与线上字节不变。
- `ApiClient.Create<T>()` / `Create(Type)` 的接口声明校验改走统一出口：接口定义非法（缺路由、多个正文、`[Part]` 未配 `[Multipart]`、`[Stream]` 用在非流式方法、参数重名…）现在抛 `AxiosException(ERR_BAD_OPTION_VALUE)`，原始异常在 `Cause`。此前是裸 `InvalidOperationException` —— 同一类「声明写错」，模型式 `catch (AxiosException)` 抓得住、接口式会漏。`AxiosAotMetadataException` 仍原样抛出。
- 非 2xx 消息的请求上下文补齐到**全部**分支：`MaxRedirects = 0`（`ERR_BAD_REQUEST`）与重定向超限（`ERR_TOO_MANY_REDIRECTS`）此前只有状态码与调参提示，现在同样带方法 / URL / 尝试序号 —— 这两类正是开了换端点 / 对冲后最需要定位「打到哪个端点」的场合。
- 仓库源码的语言版本固定为 **C# 12**（每个项目显式 `<LangVersion>12.0</LangVersion>`，此前是 `latest`）：此前源码里有依赖 C# 14 隐式 span 转换与 C# 13 `async` 内 `ref` 局部变量的写法，用 .NET SDK 8 / 9 或另一套 Roslyn 编译会失败。现在 .NET SDK 8.0 及以上都能构建。对外 API 与产物行为不变。


## [1.6.0] - 2026-11-13

### Added

- 原始响应正文捕获：新增 `AxiosResponse.RawText` / `AxiosResponse.RawBody`，以及 `Observability.OnRawResponse` 回调，可在日志、错误或拦截器里拿到服务端返回的原始响应文本 / 字节。
- 支持 .NET Standard 2.0：多目标扩展为 `netstandard2.0;net6.0;net8.0`（`netstandard2.0` 目标不做裁剪 / AOT 标注）。

### Changed

- 强化错误模型：`AxiosException` 携带响应正文等上下文（`ResponseBody` 等价于 `Response.RawText`），并补充错误模型相关测试与 `ResponseReader` 优化。

### Fixed

- 修复 `netstandard2.0` 目标下的兼容性缺陷，以及源生成器模块初始化（`ModuleInitializerShim`）相关问题。

## [1.5.1] - 2026-11-09

### Changed

- 简化授权 / 凭据管理：调整 `ApiCredential` 与凭据提供方适配，移除内部 `AuthorizationHeader`，凭据到 `Authorization` 头的映射统一收敛到内核完成。

### Fixed

- 修复 CI 上因时序调度过长导致的测试用例假失败（仅涉及测试）。

## [1.5.0] - 2026-11-07

### Changed (Breaking)

- 配置面重构：`Callbacks` → `Observability` 加顶层 `ValidateStatus`；`Connection` → `Transport`；`Cache` → `Caching`；`Data` → `Body`；顶层 `Retry` / `Circuit` / `Hedging` / `Failover` / `Idempotency` / `TotalTimeout` 等治理项统一收敛到 `Resilience.*`。
- 凭据模型统一为 `Transport.Auth = AxiosCredential.Basic / Bearer / Header / Provider`，一个请求只取一种形态；显式 `Authorization` 头与凭据并存等冲突改报 `ERR_BAD_OPTION_VALUE`。
- 若干行为收紧：401 重放的正文范围、流式读取消改为 `ERR_CANCELED`、重定向超限改用独立错误码 `ERR_TOO_MANY_REDIRECTS` 等。

### Added

- 新增 `Axios.Create(baseAddress)` 与 `client.Create<T>()` 便捷入口。

> 这是 `1.x → 1.5` 的一次较大破坏性重构，完整的迁移对照见 [`docs/breaking-changes-1.5.md`](docs/breaking-changes-1.5.md)。
