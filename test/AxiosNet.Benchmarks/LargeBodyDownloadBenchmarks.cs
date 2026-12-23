using System.ComponentModel;
using AxiosNet.Benchmarks.Infrastructure;
using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Order;

namespace AxiosNet.Benchmarks;

/// <summary>
/// 大正文下载（真实回环 socket）：量缓冲下载的拷贝次数与内存峰值，以及流式下载是否真的不落内存。预期 Allocated ≈ 1× 载荷；<c>Ratio</c> 相对 <c>HttpClient_Download_Buffered</c>，吞吐 = 1 / Ratio。
/// </summary>
[Description("大正文下载（回环 socket）：1 / 8 / 32MB，缓冲成 byte[] vs 流式读完")]
[BenchmarkGroup("回环 socket（数字含 TCP 往返与线程池调度）", "绝对值随机器负载摆，能下结论的是比值", Order = 1)]
[BenchmarkHint("缓冲下载 Allocated ≈ 1× 载荷（两条路径都是），流式下载应远小于载荷；8MB 是响应预分配边界")]
[MemoryDiagnoser]
[Orderer(SummaryOrderPolicy.FastestToSlowest)]
[HideColumns("Job")]
// 不能 sealed：BDN 会派生基准类来拦截调用。
public class LargeBodyDownloadBenchmarks
{
    /// <summary>正文大小（MB）。8MB 是 <c>ResponseReader</c> 预分配信任上限。</summary>
    [Params(1, 8, 32)]
    public int Megabytes { get; set; }

    // 回环服务器：把 Megabytes 档位的正文整块吐出去。
    private LoopbackHttpServer _server = null!;
    // 被测客户端；用绝对 URL，不吃 BaseAddress 拼接成本。
    private AxiosClient _axios = null!;
    // 基线客户端，handler 与库默认连接池对齐。
    private HttpClient _http = null!;
    // 两侧共用的下载地址：地址字符串只拼一次。
    private string _url = null!;

    /// <summary>按档位生成正文并起服务器；两侧都用绝对 URL，避免把基地址拼接算进任何一侧。</summary>
    [GlobalSetup]
    public void Setup()
    {
        var payload = Payloads.Large(Megabytes * 1024 * 1024);
        _server = LoopbackHttpServer.Start(payload, "application/octet-stream");
        _url = _server.Url + "download";

        _axios = new AxiosClient();
        _http = new HttpClient(ComparableHttpClientHandler.Create());
    }

    /// <summary>先释放客户端再停服务器，避免残留连接在关闭时抛异常。</summary>
    [GlobalCleanup]
    public async Task CleanupAsync()
    {
        _axios.Dispose();
        _http.Dispose();
        await _server.DisposeAsync().ConfigureAwait(false);
    }

    /// <summary>基线：裸 HttpClient 把正文读成 byte[]。</summary>
    [Benchmark(Baseline = true)]
    public async Task<int> HttpClient_Download_Buffered()
    {
        var data = await _http.GetByteArrayAsync(_url).ConfigureAwait(false);
        return data.Length;
    }

    /// <summary>库侧缓冲路径：预检上限 → 精确预分配 / 段式累积 → 交出 byte[]。</summary>
    [Benchmark]
    public async Task<int> AxiosNet_Download_Buffered()
    {
        var response = await _axios.GetFullAsync<byte[]>(_url).ConfigureAwait(false);
        return response.Data!.Length;
    }

    /// <summary>基线：裸 HttpClient 取响应流后直接拷进 <see cref="Stream.Null"/>，不落内存。</summary>
    [Benchmark]
    public async Task HttpClient_Download_Stream()
    {
        using var stream = await _http.GetStreamAsync(_url).ConfigureAwait(false);
        await stream.CopyToAsync(Stream.Null).ConfigureAwait(false);
    }

    /// <summary>库侧流式路径：<c>GetAsync&lt;Stream&gt;</c> 自动按流交付，只付读缓冲。</summary>
    [Benchmark]
    public async Task AxiosNet_Download_Stream()
    {
        var response = await _axios.GetFullAsync<Stream>(_url).ConfigureAwait(false);
        await using var stream = response.Data!;
        await stream.CopyToAsync(Stream.Null).ConfigureAwait(false);
    }
}
