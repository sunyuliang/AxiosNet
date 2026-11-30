using System.Net;
using System.Net.Http.Headers;
using System.Text;
using AxiosNet.Internal.Support;
using AxiosNet.Pipeline;
using AxiosNet.Retry;

namespace AxiosNet.Tests.Pipelines;

/// <summary>
/// 尝试请求的所有权：重试 / 换端点 / 对冲复制出来的请求与模板<b>共享同一份正文</b>，
/// 释放副本前必须先摘下正文，否则后续尝试拿不到可发送的正文。
/// </summary>
/// <remarks>
/// 库自己造的正文（<c>ByteArrayContent</c> 等）在 <c>Dispose</c> 之后仍能序列化，
/// 「漏摘正文」在普通用例里看不出来；这里用「释放后不再可用」的正文，让这条纪律变成可观察的断言。
/// 自定义 <c>HttpContent</c> 过不了公开入口的可重放校验（<c>RetryBody.EnsureReplayableContent</c>），
/// 所以用例直接挂在重试中间件上。
/// </remarks>
public sealed class AttemptRequestOwnershipTests
{
    /// <summary>重试期间共享正文必须始终挂在请求上、且从未被释放（三次尝试都验）。</summary>
    [Fact]
    public async Task Retry_KeepsSharedBodyUsableAcrossAttempts()
    {
        var content = new DisposableSensitiveContent("payload");
        using var template = new HttpRequestMessage(HttpMethod.Post, "http://example.test/a") { Content = content };

        var config = new AxiosConfig
        {
            Resilience =
            {
                AllowUnsafeRetry = true,
                Retry = { Policy = new RetryPolicy(2, TimeSpan.Zero) }
            }
        };

        var ctx = AxiosAttemptContext.From(config, template.RequestUri!, null, null, null, TotalTimeoutBudget.None, null);

        var attempts = 0;
        var handler = Attempt.Retry((request, _) =>
        {
            // 每次尝试拿到的都是同一份正文，且此前没有任何一次尝试把它放掉过。
            Assert.Same(content, request.Content);
            Assert.Equal(0, content.DisposeCount);

            if (++attempts < 3)
            {
                throw AxiosException.Network(config, request, new HttpRequestException("boom"));
            }

            return new ValueTask<AxiosAttemptResult>(new AxiosAttemptResult(new AxiosResponse { Status = 200 }));
        });

        var result = await handler(template, ctx);

        Assert.Equal(200, result.Response.Status);
        Assert.Equal(3, attempts);
        Assert.Equal(0, content.DisposeCount);
    }

    /// <summary>模板本身释放时不动它；副本释放时只释放自己，正文仍然可用。</summary>
    [Fact]
    public void FromTemplateAndClone_KeepSharedBodyAlive()
    {
        var content = new DisposableSensitiveContent("payload");
        using var template = new HttpRequestMessage(HttpMethod.Post, "http://example.test/a") { Content = content };

        using (var fromTemplate = AttemptRequest.FromTemplate(template))
        {
            Assert.Same(template, fromTemplate.Request);
        }

        Assert.Equal(0, content.DisposeCount);

        using (var clone = AttemptRequest.Clone(template))
        {
            Assert.NotSame(template, clone.Request);
            Assert.Same(content, clone.Request.Content);
        }

        Assert.Equal(0, content.DisposeCount);
        Assert.Same(content, template.Content);
    }

    /// <summary>
    /// 三处调用点都走 <see cref="AttemptRequest"/> 这个唯一出口，
    /// 源码里不再出现手写的「先摘正文再释放」配对 —— 否则新分支会漏掉这条纪律。
    /// </summary>
    [Fact]
    public void ThreeCallSites_DelegateToAttemptRequest()
    {
        var root = FindRepositoryRoot();
        var files = new[]
        {
            "src/AxiosNet/Pipeline/Attempt.cs",
            "src/AxiosNet/Pipeline/Attempt.Failover.cs",
            "src/AxiosNet/Pipeline/Attempt.Hedging.cs"
        };

        foreach (var relative in files)
        {
            var path = Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar));
            Assert.True(File.Exists(path), $"找不到源文件：{path}");

            var text = File.ReadAllText(path);

            Assert.Contains("AttemptRequest.", text, StringComparison.Ordinal);
            Assert.DoesNotContain("request.Content = null;", text, StringComparison.Ordinal);
            Assert.DoesNotContain("request.Dispose();", text, StringComparison.Ordinal);
        }
    }

    /// <summary>从测试输出目录向上找仓库根。</summary>
    private static string FindRepositoryRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "AxiosNet.sln")))
            {
                return directory.FullName;
            }
        }

        throw new InvalidOperationException($"从 {AppContext.BaseDirectory} 向上找不到仓库根。");
    }

    /// <summary>被释放之后不再可用的正文：把「漏摘正文」从隐性泄漏变成可见失败。</summary>
    private sealed class DisposableSensitiveContent : HttpContent
    {
        private readonly byte[] _payload;

        public DisposableSensitiveContent(string text)
        {
            _payload = Encoding.UTF8.GetBytes(text);
            Headers.ContentType = new MediaTypeHeaderValue("text/plain");
        }

        /// <summary>被释放的次数。</summary>
        public int DisposeCount { get; private set; }

        protected override async Task SerializeToStreamAsync(Stream stream, TransportContext? context)
        {
            if (DisposeCount > 0)
            {
                throw new ObjectDisposedException(
                    nameof(DisposableSensitiveContent), "共享正文在两次尝试之间被释放了");
            }

            await stream.WriteAsync(_payload, 0, _payload.Length).ConfigureAwait(false);
        }

        protected override bool TryComputeLength(out long length)
        {
            length = _payload.Length;
            return true;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                DisposeCount++;
            }

            base.Dispose(disposing);
        }
    }
}
