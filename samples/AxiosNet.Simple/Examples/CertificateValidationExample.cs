using System.Security.Cryptography.X509Certificates;
using AxiosNet;
using AxiosNet.Pooling;

namespace AxiosNet.Simple.Examples;

/// <summary>43. 服务端证书校验：吊销检查（CRL / OCSP）与链构建策略，按档可配。</summary>
public sealed class CertificateValidationExample : IExample
{
    public int Number => 43;

    public string Title => "服务端证书校验：吊销检查（CRL / OCSP）与链构建策略";

    /// <summary>示例入口：服务端证书校验：吊销检查（CRL / OCSP）与链构建策略。</summary>
    public async Task RunAsync(ExampleContext context)
    {
        SampleConsole.Section(Number, Title);

        var baseUrl = context.BaseUrl;

        // 默认：只校信任链 / 主机名 / 有效期，不查吊销（与运行时默认一致）。
        var byDefault = new CertificateValidationOptions();
        Console.WriteLine("  [1] 不配置（默认）");
        Console.WriteLine($"      RevocationMode={byDefault.RevocationMode}，RevocationFlag={byDefault.RevocationFlag}，AllowAiaDownloads={byDefault.AllowAiaDownloads}");
        Console.WriteLine("      信任链 / 主机名 / 有效期本来就在校验：失败会以 ERR_NETWORK 报出，Cause 里是 AuthenticationException");

        // 打开吊销检查：Online 联网查 CRL / OCSP，取不到就判失败（运行时 fail-closed，浏览器会放过）。
        using (var online = new AxiosClient(poolOptions: new ConnectionPoolOptions
        {
            CertificateValidation = new CertificateValidationOptions
            {
                RevocationMode = X509RevocationMode.Online,
                RevocationFlag = X509RevocationFlag.ExcludeRoot
            }
        }))
        {
            Console.WriteLine("  [2] RevocationMode = Online（像浏览器一样查吊销）");
            Console.WriteLine("      本示例的演示服务器是明文 http://，握手根本不发生，所以这里只演示配置形状：");

            try
            {
                var response = await online.GetAsync(baseUrl + "users/1");
                Console.WriteLine($"      http 目标：status={response.Status}（明文没有 TLS，吊销策略不参与）");
            }
            catch (AxiosException ex)
            {
                Console.WriteLine($"      失败：{ex.Code} — {ex.Message}");
            }
        }

        // 命名传输档各配一份：某个合作方站点需要严格吊销检查，其它站点保持默认。
        var options = new ConnectionPoolOptions()
            .AddTransport("strict", new ConnectionTransportOptions
            {
                CertificateValidation = new CertificateValidationOptions
                {
                    RevocationMode = X509RevocationMode.Online,
                    RevocationFlag = X509RevocationFlag.EntireChain
                }
            })
            .AddTransport("relaxed", new ConnectionTransportOptions
            {
                CertificateValidation = new CertificateValidationOptions
                {
                    RevocationMode = X509RevocationMode.NoCheck
                }
            });

        using (var pool = new HttpConnectionPool(options))
        using (var client = new AxiosClient(pool: pool))
        {
            Console.WriteLine("  [3] 按档配：同一池里 strict 查吊销、relaxed 不查");

            await client.GetAsync(baseUrl + "users/1", c => c.Transport.Profile = "strict");
            await client.GetAsync(baseUrl + "users/1", c => c.Transport.Profile = "relaxed");
            Console.WriteLine($"      两个档各发一次：节点数 = {pool.GetStatistics().EndpointCount}（期望 2）");
        }

        // 取值非法不会静默放过：建池时就报 ERR_BAD_OPTION_VALUE。
        try
        {
            _ = new HttpConnectionPool(new ConnectionPoolOptions
            {
                CertificateValidation = new CertificateValidationOptions { RevocationMode = (X509RevocationMode)99 }
            });
            Console.WriteLine("  [4] [意外] 非法 RevocationMode 竟然被接受");
        }
        catch (AxiosException ex)
        {
            Console.WriteLine($"  [4] 非法取值：{ex.Code} — 建池时就拦下，不会等到握手才发现「以为开了吊销检查」");
        }

        Console.WriteLine();
        Console.WriteLine("  要点：");
        Console.WriteLine("    · 默认什么都不用配：信任链、主机名（SAN）、有效期本来就由运行时校验，失败归一为 ERR_NETWORK");
        Console.WriteLine("    · 要「像浏览器一样」再补一条：CertificateValidation.RevocationMode = Online（查 CRL / OCSP）");
        Console.WriteLine("    · .NET 是 fail-closed：CRL 取不到就判失败；浏览器是 soft-fail 会放过。内网 / 离线环境先确认站点发布了 CRLDP");
        Console.WriteLine("    · CRL 下载不走 ConnectionPoolOptions.Proxy，也不受 ConnectTimeout 约束：需要代理才能出网时会卡到平台默认超时");
        Console.WriteLine("    · 代价只付在建连时：连接池复用连接，不会每个请求都查一次");
        Console.WriteLine("    · 只想要本地缓存、不想联网，用 RevocationMode = Offline");
        Console.WriteLine("    · 命名传输档可以各配一份：对某个合作方严格、对其它站点保持默认");
        Console.WriteLine("    · 自己写 ServerCertificateCustomValidationCallback 就完全接管：吊销策略不再叠加");
        Console.WriteLine("    · netstandard2.0 兼容资产没有 SslClientAuthenticationOptions，吊销检查走手工建链；AllowAiaDownloads = false 在该资产上不可用（建池时报错）");
    }
}
