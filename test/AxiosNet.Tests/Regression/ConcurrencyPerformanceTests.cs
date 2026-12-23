
using AxiosNet.Pooling;
using AxiosNet.Tests.Infrastructure;
using System.Diagnostics;
using System.Net;
using Xunit.Abstractions;

namespace AxiosNet.Tests.Regression;

/// <summary>
/// 并发吞吐下限：与 <c>HttpClient</c> 的配对比值。
/// <para>
/// 判定口径：本用例的噪声是<b>单侧向下</b>的 —— 核调度、功耗策略、并行集合抢 CPU
/// 都只会把某一轮压低，不会凭空抬高两侧的比值。所以「最好一轮」接近被测库的真实能力，中位用来拦整体退化；
/// 两者都卡同一条硬下限（Release 85% / Debug 75%），不拿单轮抖动当回归。
/// </para>
/// <para>
/// <b>自适应预热、独占进程、排在整套用例之前</b>：判的是配对比值，两侧的编译状态就必须可比 ——
/// <c>HttpClient</c> 在共享框架里是 ReadyToRun，进程一起来就是优化代码；本库是普通 IL，要先跑 Tier0、
/// 再等分层编译换成 Tier1 + PGO。这层爬坡按时钟推进：机器越慢越忙，固定时长的预热里换掉的比例越少，
/// 测到的就是编译进度而不是代码（同机同构建实测前两轮仍停在爬坡段平台，第 3 轮才进入稳态）。
/// 所以预热不拍固定秒数，而是按「配对比值进入稳定带」自适应收敛；另外它独占进程、排在整套用例之前
/// 逐 TFM 串行（见 build-nuget.yml）。
/// </para>
/// <para>
/// <b>CPU 份额只做诊断，不参与折算</b>：<see cref="PairResult.CpuShare"/> 是整个进程（两侧客户端 + 同进程服务端）
/// 的占用，不是某一侧的。两侧在同一窗口、同一 CPU 预算下并行，原始配对比值已经把 CPU 竞争算进去了；
/// 再按进程份额放大，等于假设「CPU 紧张只伤 AxiosNet、HttpClient 不吃 CPU」，会算出 120%+ 这种不可能的结果。
/// 所以判定直接用原始比值卡硬下限（Release 85% / Debug 75%），CPU 份额只随报告打印，用于判断这一轮是否被外部负载挤压。
/// </para>
/// <para>
/// <b>判不了就不判</b>：进程没拿到它要的 CPU 时，比值既证明不了快也证明不了慢（整套用例一起跑时实测只有 24% 的
/// CPU 份额，最好一轮从独占时的 93% 掉到 75%）。所以「没达标」时先看 <see cref="JudgeableCpuShare"/> 与预热是否收敛：
/// 够不着就只把数字打出来、不做断言；达标本来就不用解释。真回归交给 CI 的独占进程判定（见 build-nuget.yml）。
/// </para>
/// </summary>
[Collection(PerformanceCollection.Name)]
public sealed class ConcurrencyPerformanceTests
{
    /// <summary>Debug 也跑：Release 硬下限 85%，Debug 硬下限 75%（能力线与中位同一口径）。</summary>
    [Fact]
    public async Task AxiosNet_ConcurrentThroughput_ReachesMinimumRatioOfHttpClient()
    {
        await using var server = PerfHttpServer.Start();
        var url = server.Url;

        using var axios = new AxiosClient();
        using var http = new HttpClient(CreateComparableHandler());

        var axiosSend = SendAxiosAsync(axios);
        var httpSend = SendHttpAsync(http);

        // 预热：两侧同时跑，直到配对比值进入稳定带（建连 + 分层编译落地），不计入判定轮。
        var warmup = await WarmUpAsync(axiosSend, httpSend, url);

        var log = new List<string>();
        var ratios = new List<double>();
        var cpuShares = new List<double>();
        var failedRequests = 0;
        string? firstFailure = null;

        for (var round = 1; round <= Rounds; round++)
        {
            var result = await MeasurePairAsync(axiosSend, httpSend, url, Window, Concurrency);

            failedRequests += result.Errors;
            firstFailure ??= result.FirstError?.ToString();

            Assert.True(
                result.AxiosCompleted > 200 && result.HttpCompleted > 200,
                $"第 {round} 轮请求量异常偏低（AxiosNet {result.AxiosCompleted} 个 / "
                + $"HttpClient {result.HttpCompleted} 个），压测环境不可用，比值没有意义。");

            var ratio = result.AxiosRps / result.HttpRps;
            ratios.Add(ratio);
            cpuShares.Add(result.CpuShare);
            log.Add(
                $"  第 {round} 轮：AxiosNet {result.AxiosRps:N0} req/s，"
                + $"HttpClient {result.HttpRps:N0} req/s，比值 {ratio:P1}，"
                + $"整进程 CPU 占用 {result.CpuShare:P0}");
        }

        var medianRatio = Median(ratios);
        var bestRatio = ratios.Max();
        var medianCpuShare = Median(cpuShares);
        var report = string.Join(Environment.NewLine, log);

        // 通过时也打印每轮的绝对吞吐与比值。
        var build = IsOptimizedBuild ? "Release" : "Debug";
        _output.WriteLine(
            $"AxiosNet 并发吞吐 vs HttpClient [{build}]（每侧 {Concurrency} 并发 × {Window.TotalSeconds:0.#}s × {Rounds} 轮，"
            + $"服务器侧共回复 {server.Requests:N0} 个请求）：");
        _output.WriteLine($"  {warmup.Describe()}");
        _output.WriteLine(report);
        _output.WriteLine($"  {DescribeEnvironment()}");
        _output.WriteLine(
            $"  配对比值 最好 {bestRatio:P1} / 中位 {medianRatio:P1} / 最差 {ratios.Min():P1}"
            + $"（整进程 CPU 份额中位 {medianCpuShare:P0}，仅作诊断）"
            + $"—— {build} 硬下限 {AbilityRatio:P0}，能力线与中位同一口径"
            + (IsOptimizedBuild ? string.Empty : "；Debug 下被测库是未优化 IL，这批数字不可与 Release 并列比较"));

        Assert.True(
            failedRequests == 0,
            $"压测窗口内出现 {failedRequests} 个失败请求，吞吐数字不可信。首个异常：{firstFailure}"
            + Environment.NewLine + report);

        // 前置：只有「没达标」才需要解释是谁的问题。达标时不必看环境，直接过。
        // 没达标又要归因于环境，前提是这一轮的 CPU 真是「我们要的那份」——否则量的是别人。
        if ((bestRatio < AbilityRatio || medianRatio < MedianFloorRatio)
            && (medianCpuShare < JudgeableCpuShare || warmup.Truncated))
        {
            _output.WriteLine(
                $"  未判定：进程只拿到 {medianCpuShare:P0} 的 CPU（门槛 {JudgeableCpuShare:P0}）"
                + (warmup.Truncated ? $"，且预热 {warmup.Windows} 个窗口仍未收敛" : string.Empty)
                + $" —— 配对比值 {ratios.Min():P1}~{bestRatio:P1} 在这个状态下不构成回归证据。"
                + Environment.NewLine
                + "  要判定请让它独占进程：dotnet test --filter \"FullyQualifiedName~ConcurrencyPerformanceTests\"");
            return;
        }

        // ① 能力：5 轮里必须有一轮达到能力线。噪声只向下，取最好一轮才是「这库能跑多快」的估计。
        Assert.True(
            bestRatio >= AbilityRatio,
            $"并发吞吐未达到 HttpClient 的 {AbilityRatio:P0}（{Rounds} 轮最好一轮 {bestRatio:P1}，"
            + $"中位 {medianRatio:P1} / 最差 {ratios.Min():P1}，整进程 CPU 份额中位 {medianCpuShare:P0}）。"
            + $"配置 [{build}]：每侧 {Concurrency} 并发 × {Window.TotalSeconds:0.#}s × {Rounds} 轮，"
            + $"预热 {warmup.Windows} 个窗口，两侧 handler 功能逐项对齐、服务器回环直连、无请求体。"
            + Environment.NewLine + report
            + Environment.NewLine + $"  {DescribeEnvironment()}"
            + Environment.NewLine
            + "排查方向：热路径新增了反射 / 每请求白分配 / 同步等待 / 重复配置合并。"
            + (IsOptimizedBuild
                ? string.Empty
                : Environment.NewLine + "注意：Debug 下被测库是未优化 IL，75% 能力线是该配置下的硬下限。"));

        // ② 趋势：中位低于地板说明「每一轮都慢」，不是某一轮被抢了 CPU。这条拦住「靠一轮侥幸过线」，
        //    也把「整体退化 10 个点」和「某轮抖动 10 个点」分开报。
        Assert.True(
            medianRatio >= MedianFloorRatio,
            $"配对比值中位 {medianRatio:P1} 低于地板 {MedianFloorRatio:P0}：这不是单轮噪声（最好一轮 {bestRatio:P1}），"
            + $"是整体退化 —— {Rounds} 轮里过半都没跑到 HttpClient 的 {MedianFloorRatio:P0}。"
            + Environment.NewLine + report);
    }

    /// <summary>每侧并发请求数（在飞请求是它的两倍）。</summary>
    private const int Concurrency = 8;

    /// <summary>每轮测量时长。</summary>
    private static readonly TimeSpan Window = TimeSpan.FromSeconds(1);

    /// <summary>
    /// 预热窗口：与测量窗口同长，逐窗判断比值是否已稳定。1 秒是判定轮的口径；换更长的窗口只会更钝，
    /// 看不出分层编译的进度。
    /// </summary>
    private static readonly TimeSpan WarmupWindow = TimeSpan.FromSeconds(1);

    /// <summary>
    /// 最少预热窗数：Tier0 平台期与稳态在单窗上分不出来 —— 实测前两轮比值可以一直平在爬坡段的平台，
    /// 之后才跳到稳态。只跑 2~3 个窗口会把平台期误判成「已稳态」，4 秒足够跨过去。
    /// </summary>
    private const int MinWarmupWindows = 4;

    /// <summary>稳态度量取最近 3 个窗口的极差（见 <see cref="WarmupStableBand"/>）。</summary>
    private const int StableWarmupWindows = 3;

    /// <summary>
    /// 稳定带宽度：最近 3 窗的配对比值极差 ≤ 3 个百分点。稳态下相邻窗实测差值 ≤ 2.6 个点，
    /// 而爬坡段每个窗口涨 7~15 个点，这条线把两者分得开。
    /// </summary>
    private const double WarmupStableBand = 0.03;

    /// <summary>
    /// 预热上限：10 个窗口。超过它仍在爬坡说明 runner 被压得太狠，再等只是把测试拖长；
    /// 后面 5 轮的「取最好一轮」还能兜住。
    /// </summary>
    private const int MaxWarmupWindows = 10;

    /// <summary>
    /// 轮数：5 轮。原为 3 轮 —— 多跑两轮是为了让「至少一轮没被调度打偏」的概率足够高
    /// （这台机器实测整轮偏低约 3 成，3 轮里 1 轮干净经常等不到）。多付约 2 秒。
    /// </summary>
    private const int Rounds = 5;

    /// <summary>
    /// 能力线：判定用 <b>最好一轮</b>。Release 必须 ≥ HttpClient 的 85%，Debug 75%。
    /// </summary>
#if DEBUG
    private const double AbilityRatio = 0.75;

#else
    private const double AbilityRatio = 0.85;

#endif

    /// <summary>
    /// 中位地板：判定用 <b>中位数</b>，与能力线同一硬下限（Release 85% / Debug 75%）。
    /// 低于它说明过半轮次都没跑到 —— 整体退化，不是单轮噪声。
    /// </summary>
#if DEBUG
    private const double MedianFloorRatio = 0.75;

#else
    private const double MedianFloorRatio = 0.85;

#endif

    /// <summary>被测库是否经过优化（Release）；Debug 用 75% 硬下限。</summary>
#if DEBUG
    private const bool IsOptimizedBuild = false;

#else
    private const bool IsOptimizedBuild = true;

#endif

    private readonly ITestOutputHelper _output;

    public ConcurrencyPerformanceTests(ITestOutputHelper output) => _output = output;

    /// <summary>
    /// 判定门槛：判定轮里本进程实际吃到的 CPU 占比（占全部核，取中位）不得低于 35%。
    /// 实测（18 核 / Release / 每侧 8 并发）：独占时 41%~43%，比值稳定在 89%~93%；
    /// 整套用例一起跑被挤到 24% 时，同一份代码的比值掉到 63%~75% —— 那个区间里量不出快慢。
    /// 门槛取在两组实测中间。
    /// </summary>
    private const double JudgeableCpuShare = 0.35;

    /// <summary>与 AxiosNet 默认连接池逐项对齐的 Handler：否则测的是两个库的默认值差异。</summary>
    private static SocketsHttpHandler CreateComparableHandler()
    {
        var defaults = new ConnectionPoolOptions();
        return new SocketsHttpHandler
        {
            MaxConnectionsPerServer = defaults.MaxConnectionsPerServer,
            PooledConnectionLifetime = defaults.PooledConnectionLifetime,
            PooledConnectionIdleTimeout = defaults.PooledConnectionIdleTimeout,
            ConnectTimeout = defaults.ConnectTimeout,
            AllowAutoRedirect = defaults.AllowAutoRedirect,
            MaxAutomaticRedirections = defaults.MaxAutomaticRedirections,
            AutomaticDecompression = defaults.AutomaticDecompression
                ? defaults.Decompression
                : DecompressionMethods.None,
            UseCookies = defaults.UseCookies,
            UseProxy = defaults.Proxy is not null
        };
    }

    private static Func<string, CancellationToken, Task> SendAxiosAsync(AxiosClient client)
        => async (url, token) =>
        {
            var response = await client.GetFullAsync<string>(url, token).ConfigureAwait(false);
            if (response.Status != 200 || response.Data is null)
            {
                throw new InvalidOperationException($"AxiosNet 响应异常：status={response.Status}。");
            }
        };

    private static Func<string, CancellationToken, Task> SendHttpAsync(HttpClient client)
        => async (url, token) =>
        {
            // 与 GetFullAsync<string> 对等的工作量：拿到响应并把正文读成字符串。
            var text = await client.GetStringAsync(url, token).ConfigureAwait(false);
            if (text.Length == 0)
            {
                throw new InvalidOperationException("HttpClient 响应正文为空。");
            }
        };

    /// <summary>
    /// 自适应预热：逐窗测量，直到最近 <see cref="StableWarmupWindows"/> 个窗口的配对比值都落在
    /// <see cref="WarmupStableBand"/> 带内（且至少跑满 <see cref="MinWarmupWindows"/> 个窗口），
    /// 才交给判定轮。固定秒数的问题在于分层编译按时钟推进：慢机器上同样几秒只换掉一部分 Tier1。
    /// </summary>
    private static async Task<WarmupReport> WarmUpAsync(
        Func<string, CancellationToken, Task> axiosSend,
        Func<string, CancellationToken, Task> httpSend,
        string url)
    {
        var recent = new Queue<double>(StableWarmupWindows);
        var trajectory = new List<double>(MaxWarmupWindows);

        for (var window = 1; window <= MaxWarmupWindows; window++)
        {
            var result = await MeasurePairAsync(axiosSend, httpSend, url, WarmupWindow, Concurrency)
                .ConfigureAwait(false);

            // 有失败请求或一侧没跑起来时比值不可信，清空判据重新累积。
            if (result.Errors > 0 || result.HttpCompleted == 0)
            {
                recent.Clear();
                continue;
            }

            var ratio = result.AxiosRps / result.HttpRps;
            trajectory.Add(ratio);
            recent.Enqueue(ratio);
            if (recent.Count > StableWarmupWindows)
            {
                recent.Dequeue();
            }

            if (window >= MinWarmupWindows
                && recent.Count == StableWarmupWindows
                && recent.Max() - recent.Min() <= WarmupStableBand)
            {
                return new WarmupReport(window, trajectory, Truncated: false);
            }
        }

        return new WarmupReport(MaxWarmupWindows, trajectory, Truncated: true);
    }

    /// <summary>
    /// 两侧各 <paramref name="perSide"/> 个常驻 worker，在<b>同一窗口内同时</b>跑请求，返回两侧吞吐。
    /// <para>
    /// 窗口结束用「置停止位 + 等在途请求自然收尾」而不是取消令牌：取消会把十几条连接打成异常关闭，
    /// 下一轮得重新建连，被污染的是下一次测量。
    /// </para>
    /// </summary>
    private static async Task<PairResult> MeasurePairAsync(
        Func<string, CancellationToken, Task> axiosSend,
        Func<string, CancellationToken, Task> httpSend,
        string url,
        TimeSpan window,
        int perSide)
    {
        CollectGarbage();

        var stop = 0;
        long axiosCompleted = 0;
        long httpCompleted = 0;
        var errors = 0;
        Exception? firstError = null;

        // 兜底：任何实现卡死都不许把测试进程挂住
        using var guard = new CancellationTokenSource(TimeSpan.FromSeconds(60));

        var workers = new Task[perSide * 2];
        using var process = Process.GetCurrentProcess();
        var cpuBefore = process.TotalProcessorTime;
        var clock = Stopwatch.StartNew();
        for (var i = 0; i < workers.Length; i++)
        {
            // 奇偶交替分配：两侧 worker 在同一个线程池上交错排队，不偏向任何一方
            var isAxios = i % 2 == 0;
            workers[i] = Task.Run(async () =>
            {
                while (Volatile.Read(ref stop) == 0)
                {
                    try
                    {
                        await (isAxios ? axiosSend(url, guard.Token) : httpSend(url, guard.Token))
                            .ConfigureAwait(false);
                    }
                    catch (Exception ex)
                    {
                        Interlocked.Increment(ref errors);
                        Interlocked.CompareExchange(ref firstError, ex, null);
                        return;
                    }

                    if (isAxios)
                    {
                        Interlocked.Increment(ref axiosCompleted);
                    }
                    else
                    {
                        Interlocked.Increment(ref httpCompleted);
                    }
                }
            });
        }

        await Task.Delay(window).ConfigureAwait(false);
        var seconds = clock.Elapsed.TotalSeconds;
        Volatile.Write(ref stop, 1);
        await Task.WhenAll(workers).ConfigureAwait(false);

        // 本进程在这一窗里实际吃到的 CPU 时间 ÷ 墙钟 ÷ 核数：外界抢 CPU 时这个数会掉下来，
        // 而比值本身看不出来（两侧一起变慢，比值不变；抢得不均匀时才变形）。
        process.Refresh();
        var cpuShare = (process.TotalProcessorTime - cpuBefore).TotalSeconds / seconds / Environment.ProcessorCount;

        return new PairResult(
            axiosCompleted / seconds,
            httpCompleted / seconds,
            axiosCompleted,
            httpCompleted,
            errors,
            firstError,
            cpuShare);
    }

    /// <summary>中位数：奇数个取正中间，偶数个取中间两个的均值。</summary>
    private static double Median(List<double> values)
    {
        var sorted = values.OrderBy(x => x).ToList();
        return sorted.Count % 2 == 1
            ? sorted[sorted.Count / 2]
            : (sorted[sorted.Count / 2 - 1] + sorted[sorted.Count / 2]) / 2;
    }

    /// <summary>
    /// 环境快照：线程池规模与 GC 次数。判的是配对比值，而比值对「线程池已被前序用例撑大」极其敏感
    /// （线程数远大于核数时，每次 await 续延都可能换核，库侧续延比 HttpClient 多，吃亏更多），
    /// 失败时必须能一眼看出当时是什么环境。
    /// </summary>
    private static string DescribeEnvironment()
    {
        ThreadPool.GetMinThreads(out var minWorker, out var minIo);
        ThreadPool.GetMaxThreads(out var maxWorker, out _);
        return $"环境：CPU {Environment.ProcessorCount} 核，线程池 {ThreadPool.ThreadCount} 线程"
            + $"（min {minWorker}/{minIo}，max {maxWorker}），"
            + $"GC 0/1/2 代 {GC.CollectionCount(0)}/{GC.CollectionCount(1)}/{GC.CollectionCount(2)}";
    }

    /// <summary>每轮前各压一次 GC：让两侧都从同一个干净堆起跑，谁都不背对方的垃圾。</summary>
    private static void CollectGarbage()
    {
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
    }

    private readonly record struct PairResult(
        double AxiosRps,
        double HttpRps,
        long AxiosCompleted,
        long HttpCompleted,
        int Errors,
        Exception? FirstError,
        double CpuShare);

    /// <summary>预热结果：跑了几个窗口、每窗比值、是否撞到上限。</summary>
    private readonly record struct WarmupReport(int Windows, IReadOnlyList<double> Ratios, bool Truncated)
    {
        public string Describe()
        {
            var trajectory = string.Join(" → ", Ratios.Select(r => r.ToString("P1")));
            return Truncated
                ? $"预热 {Windows} 个窗口仍在爬坡（机器负载不稳），按当前状态开测：{trajectory}"
                : $"预热 {Windows} 个窗口后比值进入 ±{WarmupStableBand * 100:0} 点带：{trajectory}";
        }
    }
}
