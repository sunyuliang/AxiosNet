using System.Security.Cryptography.X509Certificates;

namespace AxiosNet.Pooling;

/// <summary>服务端证书的吊销检查与链构建策略（TLS 握手时生效，每条新连接付一次代价）。</summary>
/// <remarks>
/// 不设置时沿用运行时默认：只做信任链 / 主机名 / 有效期校验，<b>不查吊销</b>（<see cref="X509RevocationMode.NoCheck"/>）。
/// <see cref="X509RevocationMode.Online"/> 取不到 CRL / OCSP 时直接判失败（运行时 fail-closed），浏览器则放过。
/// CRL 下载不走 <see cref="ConnectionPoolOptions.Proxy"/>，需要代理才能出网的环境会卡到超时。
/// </remarks>
/// <example>
/// <code>
/// var pool = new HttpConnectionPool(new ConnectionPoolOptions
/// {
///     CertificateValidation = new CertificateValidationOptions
///     {
///         RevocationMode = X509RevocationMode.Online,
///         RevocationFlag = X509RevocationFlag.ExcludeRoot
///     }
/// });
/// </code>
/// </example>
public sealed class CertificateValidationOptions
{
    /// <summary>吊销检查方式（默认 <see cref="X509RevocationMode.NoCheck"/>）：<c>Online</c> 联网查 CRL / OCSP，<c>Offline</c> 只读本地缓存。</summary>
    public X509RevocationMode RevocationMode { get; set; } = X509RevocationMode.NoCheck;

    /// <summary>检查链上哪些证书的吊销状态（默认 <see cref="X509RevocationFlag.ExcludeRoot"/>：根证书通常不发布 CRL）。</summary>
    public X509RevocationFlag RevocationFlag { get; set; } = X509RevocationFlag.ExcludeRoot;

    /// <summary>链不完整时是否按证书里的 AIA 地址下载中间证书（默认 <c>true</c>，与运行时默认一致）。</summary>
    /// <remarks>只有 net8.0 能关：net6.0 / netstandard2.0 的吊销检查在验证回调里补建链，而运行时那一轮建链已按 AIA 取过中间证书，设为 <c>false</c> 会在建池时以 <c>ERR_BAD_OPTION_VALUE</c> 拒绝。</remarks>
    public bool AllowAiaDownloads { get; set; } = true;

    /// <summary>复制一份独立实例。</summary>
    internal CertificateValidationOptions Clone() => (CertificateValidationOptions)MemberwiseClone();

    /// <summary>两份策略是否等价（逐项值比较）。</summary>
    /// <param name="other">对照策略。</param>
    /// <returns>三项全部相等返回 <c>true</c>。</returns>
    internal bool EqualsCore(CertificateValidationOptions other)
        => RevocationMode == other.RevocationMode
           && RevocationFlag == other.RevocationFlag
           && AllowAiaDownloads == other.AllowAiaDownloads;

    /// <summary>是否全为默认值：默认值不落到 Handler，保持运行时原有行为。</summary>
    internal bool IsDefault
        => RevocationMode == X509RevocationMode.NoCheck
           && RevocationFlag == X509RevocationFlag.ExcludeRoot
           && AllowAiaDownloads;

#if NET8_0_OR_GREATER
    /// <summary>投影成链策略（net8.0 的 <c>SslClientAuthenticationOptions.CertificateChainPolicy</c> 用它）。</summary>
    /// <remarks>
    /// 必须显式补 <c>ApplicationPolicy</c>：赋值 <c>CertificateChainPolicy</c> 会<b>整体替换</b>运行时的链策略，
    /// 空策略等于不校验证书用途（只有 codeSigning EKU 的证书也能通过），所以这里固定要求 serverAuth。
    /// </remarks>
    /// <returns>新的链策略实例，调用方可安全改写。</returns>
    internal X509ChainPolicy ToChainPolicy()
    {
        var policy = new X509ChainPolicy
        {
            RevocationMode = RevocationMode,
            RevocationFlag = RevocationFlag,
            DisableCertificateDownloads = !AllowAiaDownloads
        };

        policy.ApplicationPolicy.Add(new System.Security.Cryptography.Oid(ServerAuthenticationOid));
        return policy;
    }

    /// <summary>TLS 服务端认证用途（<c>id-kp-serverAuth</c>）：链策略必须要求它。</summary>
    private const string ServerAuthenticationOid = "1.3.6.1.5.5.7.3.1";
#endif
}
