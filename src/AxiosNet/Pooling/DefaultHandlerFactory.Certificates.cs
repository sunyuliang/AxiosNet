#if !NET8_0_OR_GREATER
using System.Net.Security;
using System.Security.Cryptography.X509Certificates;

namespace AxiosNet.Pooling;

internal static partial class DefaultHandlerFactory
{
    /// <summary>把吊销策略包成校验回调：信任链 / 主机名仍交给运行时判定，只在其通过后补一次带吊销策略的建链。</summary>
    /// <remarks>
    /// net8.0 用 <c>SslClientAuthenticationOptions.CertificateChainPolicy</c> 原生生效，不走这里；
    /// net6.0 没有该属性，netstandard2.0 的 <c>HttpClientHandler</c> 连 <c>SslOptions</c> 都没有，两者都在回调里补。
    /// </remarks>
    /// <param name="validation">吊销与链策略。</param>
    /// <returns>可直接挂到 <c>RemoteCertificateValidationCallback</c> 的回调。</returns>
    internal static RemoteCertificateValidationCallback ComposeRevocationCheck(CertificateValidationOptions validation)
        => (_, certificate, existingChain, errors) =>
        {
            // 运行时已判过链与主机名：有错就拒，不做「重建一条链把错抹掉」的补救。
            if (errors != SslPolicyErrors.None || certificate is null)
            {
                return false;
            }

            // 回调参数的声明类型是 X509Certificate：对端给的实例不一定是 X509Certificate2，缺这个兜底会把合法证书判死。
            var leaf = certificate as X509Certificate2;
            using var copy = leaf is null ? new X509Certificate2(certificate) : null;
            leaf ??= copy!;

            using var chain = new X509Chain();

            // 运行时给的链里已有中间证书：放进 ExtraStore，避免本机 AIA 缓存缺失时重建失败。
            if (existingChain is not null)
            {
                for (var i = 1; i < existingChain.ChainElements.Count; i++)
                {
                    chain.ChainPolicy.ExtraStore.Add(existingChain.ChainElements[i].Certificate);
                }
            }

            chain.ChainPolicy.RevocationMode = validation.RevocationMode;
            chain.ChainPolicy.RevocationFlag = validation.RevocationFlag;
            chain.ChainPolicy.VerificationFlags = X509VerificationFlags.NoFlag;
#if !NETSTANDARD2_0
            chain.ChainPolicy.DisableCertificateDownloads = !validation.AllowAiaDownloads;
#endif
            return chain.Build(leaf);
        };
}
#endif
