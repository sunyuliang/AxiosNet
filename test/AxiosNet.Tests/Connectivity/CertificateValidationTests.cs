using System.Net;
using System.Net.Security;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using AxiosNet.Pooling;
using AxiosNet.Tests.Infrastructure;

namespace AxiosNet.Tests.Connectivity;

/// <summary>服务端证书校验：吊销策略落到 Handler、取值校验、兼容资产的能力边界。</summary>
public sealed class CertificateValidationTests
{
    // ===============================================================
    // 策略对象本身
    // ===============================================================

    [Fact]
    public void Defaults_DoNotChangeRuntimeBehaviour()
    {
        var validation = new CertificateValidationOptions();

        Assert.Equal(X509RevocationMode.NoCheck, validation.RevocationMode);
        Assert.Equal(X509RevocationFlag.ExcludeRoot, validation.RevocationFlag);
        Assert.True(validation.AllowAiaDownloads);
        Assert.True(validation.IsDefault);
    }

    [Fact]
    public void Clone_ProducesIndependentInstance()
    {
        var validation = new CertificateValidationOptions { RevocationMode = X509RevocationMode.Offline };

        var clone = validation.Clone();
        clone.RevocationMode = X509RevocationMode.Online;

        Assert.Equal(X509RevocationMode.Offline, validation.RevocationMode);
        Assert.False(validation.IsDefault);
    }

    [Fact]
    public void EqualsCore_ComparesEveryField()
    {
        var left = new CertificateValidationOptions
        {
            RevocationMode = X509RevocationMode.Online,
            RevocationFlag = X509RevocationFlag.EntireChain
        };
        var same = new CertificateValidationOptions
        {
            RevocationMode = X509RevocationMode.Online,
            RevocationFlag = X509RevocationFlag.EntireChain
        };

        Assert.True(left.EqualsCore(same));

        same.AllowAiaDownloads = false;
        Assert.False(left.EqualsCore(same));

        same.AllowAiaDownloads = true;
        same.RevocationFlag = X509RevocationFlag.EndCertificateOnly;
        Assert.False(left.EqualsCore(same));
    }

    // ===============================================================
    // 池选项 / 传输档的接线
    // ===============================================================

    [Fact]
    public void PoolOptions_Clone_DeepCopiesCertificateValidation()
    {
        var options = new ConnectionPoolOptions
        {
            CertificateValidation = new CertificateValidationOptions { RevocationMode = X509RevocationMode.Offline }
        };

        var clone = options.Clone();
        clone.CertificateValidation!.RevocationMode = X509RevocationMode.Online;

        Assert.Equal(X509RevocationMode.Offline, options.CertificateValidation!.RevocationMode);
    }

    [Fact]
    public void Transport_Clone_DeepCopiesCertificateValidation()
    {
        var transport = new ConnectionTransportOptions
        {
            CertificateValidation = new CertificateValidationOptions { RevocationMode = X509RevocationMode.Offline }
        };

        var clone = transport.Clone();
        clone.CertificateValidation!.RevocationMode = X509RevocationMode.Online;

        Assert.Equal(X509RevocationMode.Offline, transport.CertificateValidation!.RevocationMode);
    }

    [Fact]
    public void PoolOptions_ProjectDefaultTransport_CarriesCertificateValidation()
    {
        var validation = new CertificateValidationOptions { RevocationMode = X509RevocationMode.Offline };
        var options = new ConnectionPoolOptions { CertificateValidation = validation };

        var projected = options.ProjectDefaultTransport().CertificateValidation!;

        // 值带过去，但必须是副本：投影结果与 AddTransport 一样，不让调用方事后改写影响池内配置。
        Assert.NotSame(validation, projected);
        Assert.True(validation.EqualsCore(projected));

        projected.RevocationMode = X509RevocationMode.Online;
        Assert.Equal(X509RevocationMode.Offline, validation.RevocationMode);
    }

    [Fact]
    public void PoolOptions_EqualsCore_ComparesCertificateValidationByValue()
    {
        var left = new ConnectionPoolOptions
        {
            CertificateValidation = new CertificateValidationOptions { RevocationMode = X509RevocationMode.Online }
        };
        var right = new ConnectionPoolOptions
        {
            CertificateValidation = new CertificateValidationOptions { RevocationMode = X509RevocationMode.Online }
        };

        Assert.True(left.EqualsCore(right));

        right.CertificateValidation!.RevocationMode = X509RevocationMode.Offline;
        Assert.False(left.EqualsCore(right));

        right.CertificateValidation = null;
        Assert.False(left.EqualsCore(right));
    }

    [Fact]
    public void Transport_EqualsCore_ComparesCertificateValidationByValue()
    {
        var left = new ConnectionTransportOptions
        {
            CertificateValidation = new CertificateValidationOptions { RevocationFlag = X509RevocationFlag.EntireChain }
        };
        var right = new ConnectionTransportOptions
        {
            CertificateValidation = new CertificateValidationOptions { RevocationFlag = X509RevocationFlag.EntireChain }
        };

        Assert.True(left.EqualsCore(right));

        right.CertificateValidation!.RevocationFlag = X509RevocationFlag.ExcludeRoot;
        Assert.False(left.EqualsCore(right));
    }

    [Fact]
    public void PoolOptions_EqualsCore_TreatsBothNullAsEqual()
    {
        Assert.True(new ConnectionPoolOptions().EqualsCore(new ConnectionPoolOptions()));
    }

    [Fact]
    public void PoolOptions_EqualsCore_TreatsDefaultPolicyAsUnset()
    {
        // 全默认策略不落到 Handler（IsDefault），行为与不配完全相同，判等时不能当成「配了东西」。
        var unset = new ConnectionPoolOptions();
        var defaulted = new ConnectionPoolOptions { CertificateValidation = new CertificateValidationOptions() };

        Assert.True(unset.EqualsCore(defaulted));
        Assert.True(defaulted.EqualsCore(unset));
        Assert.True(defaulted.EqualsCore(new ConnectionPoolOptions
        {
            CertificateValidation = new CertificateValidationOptions()
        }));
    }

    [Fact]
    public void SharedPool_NullAndDefaultPolicy_AreNotAConflict()
    {
        // 回归：此前「一次不配、一次配全默认」会让 EnsureSameOptions 抛 ERR_BAD_OPTION_VALUE，
        // 而两份配置行为完全一致。共享池由 Release 回收，调用方不持有所有权。
        var key = "cert-validation-equivalence-" + Guid.NewGuid().ToString("N");

        try
        {
            var first = HttpConnectionPool.GetOrCreate(key, new ConnectionPoolOptions());
            var second = HttpConnectionPool.GetOrCreate(key, new ConnectionPoolOptions
            {
                CertificateValidation = new CertificateValidationOptions()
            });

            Assert.Same(first, second);
        }
        finally
        {
            HttpConnectionPool.Release(key);
        }
    }

    // ===============================================================
    // 取值校验
    // ===============================================================

    [Fact]
    public void InvalidRevocationMode_IsRejectedAtPoolCreation()
    {
        var ex = Assert.Throws<AxiosException>(() => new HttpConnectionPool(new ConnectionPoolOptions
        {
            CertificateValidation = new CertificateValidationOptions { RevocationMode = (X509RevocationMode)42 }
        }));

        Assert.Equal(AxiosException.ErrBadOptionValue, ex.Code);
        Assert.Contains("RevocationMode", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void InvalidRevocationFlag_IsRejectedAtPoolCreation()
    {
        var ex = Assert.Throws<AxiosException>(() => new HttpConnectionPool(new ConnectionPoolOptions
        {
            CertificateValidation = new CertificateValidationOptions { RevocationFlag = (X509RevocationFlag)42 }
        }));

        Assert.Equal(AxiosException.ErrBadOptionValue, ex.Code);
        Assert.Contains("RevocationFlag", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void InvalidTransportCertificateValidation_NamesTheProfileInMessage()
    {
        var options = new ConnectionPoolOptions()
            .AddTransport("egress-a", new ConnectionTransportOptions
            {
                CertificateValidation = new CertificateValidationOptions { RevocationMode = (X509RevocationMode)42 }
            });

        var ex = Assert.Throws<AxiosException>(() => new HttpConnectionPool(options));

        Assert.Equal(AxiosException.ErrBadOptionValue, ex.Code);
        Assert.Contains("Transports['egress-a']", ex.Message, StringComparison.Ordinal);
    }

    // ===============================================================
    // 落到 Handler
    // ===============================================================

    [Fact]
    public async Task DefaultPolicy_LeavesSslOptionsUntouched()
    {
        await using var server = TestHttpServer.Start(_ => TestJson.Response(new { ok = true }));

        SocketsHttpHandler? created = null;
        using var client = new AxiosClient(poolOptions: new ConnectionPoolOptions
        {
            // 只设默认策略：不应构造 SslOptions。
            CertificateValidation = new CertificateValidationOptions(),
            HandlerFactory = ctx =>
            {
                created = ctx.CreateDefaultHandler();
                return created;
            }
        });

        await client.GetAsync(server.Url + "x");

        // 全默认策略不写吊销相关项：SslOptions 的 getter 自己会惰性建一个实例，只能按值断言。
        var ssl = created!.SslOptions!;
        Assert.Equal(X509RevocationMode.NoCheck, ssl.CertificateRevocationCheckMode);
#if NET8_0_OR_GREATER
        Assert.Null(ssl.CertificateChainPolicy);
#else
        // net6.0 没有该属性：默认策略也不该装回调（回调只由非默认吊销策略或调用方提供）。
        Assert.Null(ssl.RemoteCertificateValidationCallback);
#endif
    }

#if NET8_0_OR_GREATER
    [Fact]
    public async Task RevocationPolicy_ReachesSslOptions()
    {
        await using var server = TestHttpServer.Start(_ => TestJson.Response(new { ok = true }));

        SocketsHttpHandler? created = null;
        using var client = new AxiosClient(poolOptions: new ConnectionPoolOptions
        {
            CertificateValidation = new CertificateValidationOptions
            {
                RevocationMode = X509RevocationMode.Offline,
                RevocationFlag = X509RevocationFlag.EntireChain,
                AllowAiaDownloads = false
            },
            HandlerFactory = ctx =>
            {
                created = ctx.CreateDefaultHandler();
                return created;
            }
        });

        await client.GetAsync(server.Url + "x");

        var ssl = created!.SslOptions!;

        // 链策略一非空就取代 CertificateRevocationCheckMode，库只赋策略、不再写那个属性。
        Assert.NotNull(ssl.CertificateChainPolicy);
        Assert.Equal(X509RevocationMode.Offline, ssl.CertificateChainPolicy!.RevocationMode);
        Assert.Equal(X509RevocationFlag.EntireChain, ssl.CertificateChainPolicy.RevocationFlag);
        Assert.True(ssl.CertificateChainPolicy.DisableCertificateDownloads);

        // 赋值 CertificateChainPolicy 会整体替换运行时策略：必须自带 serverAuth 用途，
        // 否则只有 codeSigning EKU 的证书也能通过 TLS 校验。
        Assert.Contains(
            ssl.CertificateChainPolicy.ApplicationPolicy.Cast<Oid>(),
            oid => oid.Value == "1.3.6.1.5.5.7.3.1");
    }

    [Fact]
    public void ChainPolicy_RejectsCodeSigningOnlyCertificate()
    {
        // 回归护栏：链策略漏掉 ApplicationPolicy 时，这张 codeSigning-only 证书会被当成合法 TLS 证书。
        using var codesignOnly = CreateSelfSignedCertificate(serverAuth: false);

        var policy = new CertificateValidationOptions { RevocationMode = X509RevocationMode.Offline }.ToChainPolicy();

        using var chain = new X509Chain();
        chain.ChainPolicy.RevocationMode = policy.RevocationMode;
        chain.ChainPolicy.RevocationFlag = policy.RevocationFlag;
        chain.ChainPolicy.VerificationFlags = policy.VerificationFlags;
        foreach (var oid in policy.ApplicationPolicy)
        {
            chain.ChainPolicy.ApplicationPolicy.Add(oid);
        }

        // 放进自定义信任根：此时 EKU 是唯一能拦住它的判据。
        chain.ChainPolicy.TrustMode = X509ChainTrustMode.CustomRootTrust;
        chain.ChainPolicy.CustomTrustStore.Add(codesignOnly);

        Assert.False(chain.Build(codesignOnly));
    }
#else
    [Fact]
    public async Task RevocationPolicy_ReachesSslOptionsThroughValidationCallback()
    {
        await using var server = TestHttpServer.Start(_ => TestJson.Response(new { ok = true }));

        SocketsHttpHandler? created = null;
        using var client = new AxiosClient(poolOptions: new ConnectionPoolOptions
        {
            CertificateValidation = new CertificateValidationOptions { RevocationMode = X509RevocationMode.Offline },
            HandlerFactory = ctx =>
            {
                created = ctx.CreateDefaultHandler();
                return created;
            }
        });

        await client.GetAsync(server.Url + "x");

        // net6.0 没有 CertificateChainPolicy：吊销策略只能通过回调补建链。
        Assert.NotNull(created!.SslOptions);
        var callback = created.SslOptions!.RemoteCertificateValidationCallback;
        Assert.NotNull(callback);

        // 运行时已判出的错误不补救：直接拒。
        Assert.False(callback(new object(), null, null, System.Net.Security.SslPolicyErrors.RemoteCertificateNameMismatch));

        // 回调真的在补建链：一张不在系统信任库里的自签证书必须被拒。
        // 把 Build 短路成 true、或删掉 errors / null 检查，这条都会红。
        using var selfSigned = CreateSelfSignedCertificate();
        Assert.False(callback(new object(), selfSigned, null, System.Net.Security.SslPolicyErrors.None));
    }
#endif

    [Fact]
    public async Task CallerCallback_TakesPrecedenceOverRevocationPolicy()
    {
        await using var server = TestHttpServer.Start(_ => TestJson.Response(new { ok = true }));

        RemoteCertificateValidationCallback callback = (_, _, _, _) => true;
        SocketsHttpHandler? created = null;
        using var client = new AxiosClient(poolOptions: new ConnectionPoolOptions
        {
            ServerCertificateCustomValidationCallback = callback,
            CertificateValidation = new CertificateValidationOptions { RevocationMode = X509RevocationMode.Offline },
            HandlerFactory = ctx =>
            {
                created = ctx.CreateDefaultHandler();
                return created;
            }
        });

        await client.GetAsync(server.Url + "x");

        // 调用方自带回调时完全接管：吊销策略不再叠加。
        Assert.Same(callback, created!.SslOptions!.RemoteCertificateValidationCallback);
    }

    // ===============================================================
    // 真实 TLS 握手：吊销检查开着也能连上可信证书
    // ===============================================================

#if NET8_0_OR_GREATER
    /// <summary>策略独立建链（无调用方回调）时握手仍能完成：自签证书经扩展钩子放进自定义信任根，信任链与吊销策略都参与。</summary>
    [Fact]
    public async Task OfflineRevocation_StillCompletesHandshake()
    {
        using var certificate = CreateSelfSignedCertificate();
        await using var server = TlsEchoServer.Start(certificate);

        using var client = new AxiosClient(poolOptions: new ConnectionPoolOptions
        {
            CertificateValidation = new CertificateValidationOptions { RevocationMode = X509RevocationMode.Offline },

            // 库在本钩子之前已赋好 CertificateChainPolicy（策略非默认），这里只换信任根。
            ConfigureSslOptions = ssl =>
            {
                var policy = ssl.CertificateChainPolicy!;
                policy.TrustMode = X509ChainTrustMode.CustomRootTrust;
                policy.CustomTrustStore.Add(certificate);
            }
        });

        var response = await client.GetAsync(server.Url);

        Assert.Equal(200, response.Status);
    }
#else
    /// <summary>调用方回调接管校验时握手能完成（net6.0 无 CertificateChainPolicy，策略本身在该路径上不叠加）。</summary>
    [Fact]
    public async Task CallerCallback_CompletesHandshakeWhenRevocationConfigured()
    {
        using var certificate = CreateSelfSignedCertificate();
        await using var server = TlsEchoServer.Start(certificate);

        using var client = new AxiosClient(poolOptions: new ConnectionPoolOptions
        {
            CertificateValidation = new CertificateValidationOptions { RevocationMode = X509RevocationMode.Offline },
            ServerCertificateCustomValidationCallback = (_, cert, _, _) => cert is not null
        });

        var response = await client.GetAsync(server.Url);

        Assert.Equal(200, response.Status);
    }
#endif

    [Fact]
    public async Task NameMismatch_StillFailsWithRevocationPolicyInstalled()
    {
        // 装了吊销策略不等于放松校验：证书 SAN 只有 DNS localhost，用 127.0.0.1 连必须失败。
        using var certificate = CreateSelfSignedCertificate(includeLoopbackAddress: false);
        await using var server = TlsEchoServer.Start(certificate);

        using var client = new AxiosClient(poolOptions: new ConnectionPoolOptions
        {
            CertificateValidation = new CertificateValidationOptions { RevocationMode = X509RevocationMode.Offline }
        });

        Func<Task> call = async () => await client.GetAsync(server.Url);
        var ex = await Assert.ThrowsAsync<AxiosException>(call);

        Assert.Equal(AxiosException.ErrNetwork, ex.Code);
    }

    // ===============================================================
    // 兼容资产的能力边界（只在 netstandard2.0 上有意义，兼容测试工程覆盖）
    // ===============================================================

    [Fact]
    public void AiaDownloadsDisabled_IsRejectedWhereItCannotWork()
    {
#if NET8_0_OR_GREATER
        using var pool = new HttpConnectionPool(new ConnectionPoolOptions
        {
            CertificateValidation = new CertificateValidationOptions { AllowAiaDownloads = false }
        });

        Assert.False(pool.Options.CertificateValidation!.AllowAiaDownloads);
#else
        // net6.0 没有 CertificateChainPolicy：AIA 下载发生在运行时那一轮建链，配了也拦不住，建池即拒。
        var ex = Assert.Throws<AxiosException>(() => new HttpConnectionPool(new ConnectionPoolOptions
        {
            CertificateValidation = new CertificateValidationOptions { AllowAiaDownloads = false }
        }));

        Assert.Equal(AxiosException.ErrBadOptionValue, ex.Code);
        Assert.Contains("AllowAiaDownloads", ex.Message, StringComparison.Ordinal);
#endif
    }

    /// <summary>自签 localhost 证书（SAN 含回环地址，Windows 需要 PFX 往返才拿得到可用私钥句柄）。</summary>
    /// <param name="serverAuth">true 给 serverAuth EKU（可用于 TLS）；false 给 codeSigning。</param>
    /// <param name="includeLoopbackAddress">true 时 SAN 含 127.0.0.1；false 只留 DNS localhost（用来造主机名不匹配）。</param>
    /// <returns>带私钥的证书。</returns>
    private static X509Certificate2 CreateSelfSignedCertificate(bool serverAuth = true, bool includeLoopbackAddress = true)
    {
        using var rsa = System.Security.Cryptography.RSA.Create(2048);
        var request = new System.Security.Cryptography.X509Certificates.CertificateRequest(
            "CN=localhost",
            rsa,
            System.Security.Cryptography.HashAlgorithmName.SHA256,
            System.Security.Cryptography.RSASignaturePadding.Pkcs1);

        var alternativeNames = new SubjectAlternativeNameBuilder();
        if (includeLoopbackAddress)
        {
            alternativeNames.AddIpAddress(IPAddress.Loopback);
        }

        alternativeNames.AddDnsName("localhost");
        request.CertificateExtensions.Add(alternativeNames.Build());

        // serverAuth（TLS 服务端）/ codeSigning：EKU 决定这张证书能不能用于 TLS。
        var usages = new OidCollection
        {
            new(serverAuth ? "1.3.6.1.5.5.7.3.1" : "1.3.6.1.5.5.7.3.3")
        };
        request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension(usages, critical: true));

        var certificate = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1));
        return new X509Certificate2(certificate.Export(X509ContentType.Pfx), (string?)null, X509KeyStorageFlags.Exportable);
    }

    /// <summary>只回一条固定 JSON 的最小 TLS 服务端：够验证握手完成即可。</summary>
    private sealed class TlsEchoServer : IAsyncDisposable
    {
        private const string Body = "{\"ok\":true}";

        private readonly System.Net.Sockets.TcpListener _listener;
        private readonly X509Certificate2 _certificate;
        private readonly CancellationTokenSource _cts = new();

        private TlsEchoServer(System.Net.Sockets.TcpListener listener, X509Certificate2 certificate)
        {
            _listener = listener;
            _certificate = certificate;
            Url = $"https://127.0.0.1:{((IPEndPoint)listener.LocalEndpoint).Port}/";
            _ = Task.Run(AcceptLoopAsync);
        }

        public string Url { get; }

        public static TlsEchoServer Start(X509Certificate2 certificate)
        {
            var listener = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            return new TlsEchoServer(listener, certificate);
        }

        private async Task AcceptLoopAsync()
        {
            while (!_cts.IsCancellationRequested)
            {
                System.Net.Sockets.TcpClient client;
                try
                {
                    client = await _listener.AcceptTcpClientAsync(_cts.Token);
                }
                catch
                {
                    return;
                }

                _ = Task.Run(() => HandleAsync(client));
            }
        }

        private async Task HandleAsync(System.Net.Sockets.TcpClient client)
        {
            using (client)
            {
                try
                {
                    var ssl = new SslStream(client.GetStream());
                    await using (ssl)
                    {
                        await ssl.AuthenticateAsServerAsync(new SslServerAuthenticationOptions
                        {
                            ServerCertificate = _certificate
                        });

                        // 读到请求行结束即可：用例只关心握手与状态码。
                        var buffer = new byte[1024];
                        var offset = 0;
                        while (offset < buffer.Length)
                        {
                            var read = await ssl.ReadAsync(buffer.AsMemory(offset));
                            if (read == 0 || buffer.AsSpan(0, offset + read).IndexOf("\r\n"u8) >= 0)
                            {
                                break;
                            }

                            offset += read;
                        }

                        var response = $"HTTP/1.1 200 OK\r\nContent-Length: {Body.Length}\r\nContent-Type: application/json\r\n\r\n{Body}";
                        await ssl.WriteAsync(System.Text.Encoding.ASCII.GetBytes(response));
                        await ssl.FlushAsync();
                    }
                }
                catch
                {
                    // 协商失败或客户端提前断开：用例只关心成功路径。
                }
            }
        }

        public ValueTask DisposeAsync()
        {
            try
            {
                _cts.Cancel();
                _listener.Stop();
            }
            catch
            {
                // ignore
            }

            _cts.Dispose();
            return ValueTask.CompletedTask;
        }
    }
}
