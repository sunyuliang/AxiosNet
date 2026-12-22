using AxiosNet.Metadata;

namespace AxiosNet.WebAPI.Internal.Binding;

/// <summary>
/// 声明式请求的配置装配器：请求模型、接口代理、生成期字面量快路共用同一份写入顺序。
/// 绑定来源与调用方钩子由入口传入，本类只决定「先写什么、后写什么」。
/// </summary>
internal static class DeclarativeConfigAssembler
{
    /// <summary>装配配置：起点 → URL / 查询 / 正文 → 声明级编码 → 请求头 → 收尾。</summary>
    /// <typeparam name="TState">调用方钩子的状态（按值传递，不分配闭包）。</typeparam>
    /// <param name="axios">底层客户端（取实例默认值与格式化钩子）。</param>
    /// <param name="method">HTTP 方法。</param>
    /// <param name="targetName">错误消息里的声明名。</param>
    /// <param name="target">绑定取值目标：请求模型实例或接口实参数组。</param>
    /// <param name="plan">绑定计划。</param>
    /// <param name="pathTemplate">路径模板。</param>
    /// <param name="isMultipart">正文是否由 multipart 部件装配。</param>
    /// <param name="partBindings">multipart 部件绑定。</param>
    /// <param name="declaredContentType">声明级媒体类型；<c>null</c> 表示未声明。</param>
    /// <param name="declaredCollectionFormat">声明级查询集合格式；<c>null</c> 表示未声明。</param>
    /// <param name="cancellationToken">外部取消令牌（仅可取消时写入）。</param>
    /// <param name="failureMapper">内核构造失败的改判器；<c>null</c> 表示不改判。</param>
    /// <param name="hookState">调用方钩子的状态。</param>
    /// <param name="hook">绑定完成后的调用方钩子；<c>null</c> 表示没有。</param>
    public static AxiosConfig Build<TState>(
        AxiosClient axios,
        HttpMethod method,
        string targetName,
        object target,
        BindingPlan plan,
        string pathTemplate,
        bool isMultipart,
        PartBinding[] partBindings,
        string? declaredContentType,
        AxiosCollectionFormat? declaredCollectionFormat,
        CancellationToken cancellationToken,
        Func<AxiosException, AxiosException>? failureMapper,
        TState hookState,
        Action<TState, AxiosConfig>? hook)
    {
        var formatter = axios.Defaults.Serialization.ValueText;
        var config = axios.NewEffectiveConfig();
        config.Method = method;

        // 声明式装配失败统一归 ERR_BAD_REQUEST（路径 / 查询 / 头 / 正文同口径）。
        config.Url = BindingErrors.Run(
            config,
            targetName,
            (plan, pathTemplate, target, formatter),
            static state => state.plan.ResolveUrl(state.pathTemplate, state.target, state.formatter));

        // 无查询参数时不写：显式 null 表示摘掉实例默认值。
        if (BindingErrors.Run(
                config,
                targetName,
                (plan, target, formatter),
                static state => state.plan.ResolveQuery(state.target, state.formatter)) is { } query)
        {
            config.Params = query;
        }

        if (isMultipart)
        {
            if (BindingErrors.Run(
                    config,
                    targetName,
                    (partBindings, target, targetName),
                    static state => MultipartFormAssembler.Build(state.targetName, state.partBindings, state.target)) is { } multipart)
            {
                config.Body = multipart;
            }
            else if (method == HttpMethod.Head || method == HttpMethod.Options)
            {
                // 不携带正文的方法：multipart 没有可发部件时不继承实例默认的 Body。
                config.Body = null;
            }
        }
        else if (BindingErrors.Run(
                     config,
                     targetName,
                     (plan, target, formatter),
                     static state => state.plan.ResolveBodyValue(state.target, state.formatter)) is { } body)
        {
            config.Body = body;
        }
        else if (method == HttpMethod.Head || method == HttpMethod.Options)
        {
            // 不携带正文的方法：没绑正文时不继承实例默认的 Body（与快捷方法同口径），钩子里显式写仍生效。
            config.Body = null;
        }

        // 声明级编码是默认值，可被后续钩子覆盖。
        if (declaredContentType is not null)
        {
            config.ContentType = declaredContentType;
        }

        if (declaredCollectionFormat is { } collectionFormat)
        {
            config.Serialization.CollectionFormat = collectionFormat;
        }

        // 声明级静态头先写，参数 / 属性上的头覆盖同名项。
        BindingErrors.Run(
            config,
            targetName,
            (plan, config),
            static state => state.plan.ApplyStaticHeaders(state.config));

        BindingErrors.Run(
            config,
            targetName,
            (plan, target, config, formatter),
            static state => state.plan.ApplyHeaders(state.target, state.config, state.formatter));

        return Finish(config, targetName, isMultipart, cancellationToken, formatter, failureMapper, hookState, hook);
    }

    /// <summary>生成期字面量快路：字面量路由与整份正文直接写入（不经过绑定计划），再走同一收尾。</summary>
    /// <param name="axios">底层客户端（取实例默认值与格式化钩子）。</param>
    /// <param name="method">HTTP 方法。</param>
    /// <param name="targetName">错误消息里的声明名。</param>
    /// <param name="pathTemplate">字面量路径模板。</param>
    /// <param name="rootBody">整份正文的原始值。</param>
    /// <param name="cancellationToken">外部取消令牌（仅可取消时写入）。</param>
    /// <param name="failureMapper">内核构造失败的改判器；<c>null</c> 表示不改判。</param>
    public static AxiosConfig BuildLiteral(
        AxiosClient axios,
        HttpMethod method,
        string targetName,
        string pathTemplate,
        object? rootBody,
        CancellationToken cancellationToken,
        Func<AxiosException, AxiosException>? failureMapper)
    {
        var formatter = axios.Defaults.Serialization.ValueText;
        var config = axios.NewEffectiveConfig();
        config.Method = method;
        config.Url = pathTemplate;

        // 正文与通用路径同口径：格式化失败归装配失败（ERR_BAD_REQUEST），不把用户钩子的异常原样抛出。
        config.Body = BindingErrors.Run(
            config,
            targetName,
            (rootBody, formatter),
            static state => BindingPlan.ResolveRootValue(state.rootBody, format: null, state.formatter));

        return Finish(config, targetName, isMultipart: false, cancellationToken, formatter, failureMapper, hookState: default(object?), hook: null);
    }

    /// <summary>收尾顺序：取消令牌 → 调用方钩子 → 格式化钩子不可变校验 → multipart 默认媒体类型 → 删头 → 装配失败改判器。</summary>
    /// <typeparam name="TState">调用方钩子的状态。</typeparam>
    /// <param name="config">已写入绑定项的配置。</param>
    /// <param name="targetName">错误消息里的声明名。</param>
    /// <param name="isMultipart">是否 multipart 声明（未显式设置媒体类型时写默认值）。</param>
    /// <param name="cancellationToken">外部取消令牌（仅可取消时写入）。</param>
    /// <param name="formatter">本次生效的格式化钩子。</param>
    /// <param name="failureMapper">内核构造失败的改判器；<c>null</c> 表示不改判。</param>
    /// <param name="hookState">调用方钩子的状态。</param>
    /// <param name="hook">调用方钩子；<c>null</c> 表示没有。</param>
    private static AxiosConfig Finish<TState>(
        AxiosConfig config,
        string targetName,
        bool isMultipart,
        CancellationToken cancellationToken,
        Func<object?, ValueTextChannel, string?>? formatter,
        Func<AxiosException, AxiosException>? failureMapper,
        TState hookState,
        Action<TState, AxiosConfig>? hook)
    {
        // 仅在调用方传入可取消的令牌时才写入：None 会覆盖实例默认令牌。
        if (cancellationToken.CanBeCanceled)
        {
            config.CancellationToken = cancellationToken;
        }

        hook?.Invoke(hookState, config);

        // 绑定期后再改 ValueText 会让 URL / 头 / 正文分属两个钩子，直接报错。
        if (!ReferenceEquals(config.Serialization.ValueText, formatter))
        {
            throw AxiosException.InvalidOption(
                $"请求模型 {targetName} 在绑定期之后修改了 Serialization.ValueText：路径 / 查询 / 请求头 / 正文已按原钩子定型，改了不会重算。"
                + "请把钩子设在客户端实例默认值上（AxiosClient.Defaults.Serialization.ValueText）；"
                + "直接调用（GetAsync / PostAsync 等）的按请求配置不受此限制。",
                config);
        }

        // [Multipart] 声明：Content-Type 由库设定；钩子或实例默认显式设置过则保留。
        if (isMultipart && !config.ContentTypeSet)
        {
            config.ContentType = AxiosContentType.MultipartFormData;
        }

        // 顺序与快捷方法一致：先写完头，再执行删头。
        AxiosClient.ApplyRemoveHeaders(config);

        // 本次请求的装配失败改判器：内核在请求成型阶段抛错时用它换成 ERR_BAD_REQUEST。
        config.ConstructionFailureMap = failureMapper;
        return config;
    }
}
