using System.Reflection;

namespace AxiosNet.Tests.Governance;

/// <summary>
/// <c>*Set</c> 标记同步护栏：每个设置分组的「可被单次请求覆盖的叶子」都必须在
/// <c>MergeFrom</c> 里有对应分支，否则该叶子写了不生效。
/// </summary>
/// <remarks>
/// 新增一个设置项要同步改六处（属性 setter / 字段 / MergeFrom / 外层 MergeScalar|MergeGroup / Clone / 读点），
/// 漏掉 <c>MergeFrom</c> 分支不会编译报错，只表现为「按请求写了不生效」。本类把这条纪律变成可执行断言。
/// <para>
/// 判定口径：分组里每个带 <c>XxxSet</c> 标记的叶子，源码中必须出现 <c>if (incoming.XxxSet)</c>。
/// 允许的例外只有 <see cref="OuterMergedLeaves"/> 里登记的那几项 —— 它们由
/// <c>AxiosClient.Config.MergeScalarSettings</c> / <c>MergeGroupSettings</c> 在外层按
/// <c>instanceSourced</c> 处理（不能用分组自己的 <c>MergeFrom</c>，否则库产出的配置会把实例值覆盖掉）。
/// </para>
/// </remarks>
public sealed class SetFlagMergeCoverageTests
{
    /// <summary>分组名 → 设置类型。</summary>
    private static readonly (string Name, Type Type)[] Groups =
    {
        ("Limits", typeof(AxiosConfig.LimitsSettings)),
        ("Serialization", typeof(AxiosConfig.SerializationSettings)),
        ("Transport", typeof(AxiosConfig.TransportSettings)),
        ("Observability", typeof(AxiosConfig.ObservabilitySettings)),
        ("Retry", typeof(AxiosConfig.RetrySettings)),
        ("Hedging", typeof(AxiosConfig.HedgingSettings)),
        ("Failover", typeof(AxiosConfig.FailoverSettings)),
        ("Circuit", typeof(AxiosConfig.CircuitSettings)),
        ("Idempotency", typeof(AxiosConfig.IdempotencySettings)),
    };

    /// <summary>
    /// 由外层（<c>AxiosClient.Config</c>）合并、因此不出现在分组自己 <c>MergeFrom</c> 里的叶子。
    /// 每一项都要有理由，否则就该搬回分组 <c>MergeFrom</c>。
    /// </summary>
    private static readonly Dictionary<string, string> OuterMergedLeaves = new(StringComparer.Ordinal)
    {
        // 格式化钩子：实例级默认值，库产出的配置不能搬它（MergeScalarSettings 判 instanceSourced）。
        ["Serialization.ValueText"] = "AxiosClient.Config.MergeScalarSettings：库产出的配置不搬钩子",

        // 协议协商两项：按请求合并，库产出的配置同样合并（MergeGroupSettings 直接判 *Set）。
        ["Transport.HttpVersion"] = "AxiosClient.Config.MergeGroupSettings：版本两项按 *Set 合并",
        ["Transport.VersionPolicy"] = "AxiosClient.Config.MergeGroupSettings：版本两项按 *Set 合并",
    };

    /// <summary>
    /// 每个分组的每个 <c>*Set</c> 标记，都必须在分组 <c>MergeFrom</c> 或外层合并里被消费。
    /// </summary>
    [Fact]
    public void EverySetFlagIsConsumedByMerge()
    {
        var root = FindRepositoryRoot();
        var configMerge = File.ReadAllText(Path.Combine(root, "src", "AxiosNet", "Client", "AxiosClient.Config.cs"));

        var missing = new List<string>();

        foreach (var (groupName, groupType) in Groups)
        {
            var file = Path.Combine(root, "src", "AxiosNet", "Client", "Configuration", $"AxiosConfig.{groupName}.cs");
            Assert.True(File.Exists(file), $"找不到分组源文件：{file}");

            var text = File.ReadAllText(file);

            // 分组里的每个 *Set 标记（含 `Xxx => _xxxSet` 形态）。
            var flags = groupType
                .GetProperties(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)
                .Where(p => p.Name.EndsWith("Set", StringComparison.Ordinal))
                .Select(p => p.Name)
                .ToArray();

            Assert.NotEmpty(flags);

            foreach (var flag in flags)
            {
                var leaf = flag[..^"Set".Length];

                // ① 分组自己的 MergeFrom 里有分支。
                if (text.Contains($"if (incoming.{flag})", StringComparison.Ordinal))
                {
                    continue;
                }

                // ② 或已登记为由外层合并。
                if (OuterMergedLeaves.ContainsKey($"{groupName}.{leaf}"))
                {
                    // 登记了就必须真的在外层有对应分支，否则是「假豁免」。
                    // 外层两种形态都要认：属性模式 `{ XxxSet: true }` 与直接判读 `perCall.XxxSet`。
                    Assert.True(
                        configMerge.Contains(flag, StringComparison.Ordinal),
                        $"{groupName}.{leaf} 在 OuterMergedLeaves 里登记为外层合并，但 AxiosClient.Config.cs 里找不到 {flag} 的消费点。");
                    continue;
                }

                missing.Add($"{groupName}.{leaf}（{flag}）：分组 MergeFrom 里没有 `if (incoming.{flag})` 分支");
            }
        }

        Assert.True(
            missing.Count == 0,
            "以下 *Set 标记没有任何合并消费点（按请求写了不生效，且不会编译报错）：\n"
            + string.Join("\n", missing));
    }

    /// <summary>
    /// 反向护栏：<c>MergeFrom</c> 里的每个 <c>if (incoming.XxxSet)</c> 都必须有对应的真实标记，
    /// 防止「标记改名了但 MergeFrom 还引用旧名」（这种会编译报错，但改名成同组另一个标记时会静默错）。
    /// </summary>
    [Fact]
    public void EveryMergeBranchTargetsARealFlag()
    {
        var root = FindRepositoryRoot();
        var problems = new List<string>();

        foreach (var (groupName, groupType) in Groups)
        {
            var file = Path.Combine(root, "src", "AxiosNet", "Client", "Configuration", $"AxiosConfig.{groupName}.cs");
            var text = File.ReadAllText(file);

            var flags = groupType
                .GetProperties(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)
                .Select(p => p.Name)
                .ToHashSet(StringComparer.Ordinal);

            foreach (var line in text.Split('\n'))
            {
                var trimmed = line.Trim();
                const string prefix = "if (incoming.";

                if (!trimmed.StartsWith(prefix, StringComparison.Ordinal))
                {
                    continue;
                }

                var end = trimmed.IndexOf(')', prefix.Length);
                if (end < 0)
                {
                    continue;
                }

                var flag = trimmed[prefix.Length..end];

                // 只有 `<标记>Set` 形态才是标记判定；`_bodySerializers is not null` 这类
                // 直接判空的分支不是标记，跳过（它不需要对应属性）。
                if (!flag.EndsWith("Set", StringComparison.Ordinal))
                {
                    continue;
                }

                if (!flags.Contains(flag))
                {
                    problems.Add($"{groupName}：MergeFrom 引用了不存在的标记 {flag}");
                }
            }
        }

        Assert.True(problems.Count == 0, string.Join("\n", problems));
    }

    /// <summary>
    /// 只有 <c>ObservabilitySettings</c> 提供 <c>ClearSetFlags</c>，其余分组的标记会随
    /// <c>Defaults.Clone()</c> 进入合并产物。本用例把这个既成事实固定下来 ——
    /// 若将来给别的分组也加了 <c>ClearSetFlags</c>，必须显式确认调用点，不能悄悄改变标记语义。
    /// </summary>
    /// <remarks>
    /// 现状是安全的：三个「零非合并读点」的标记（<c>MaxResponseBytesSet</c> / <c>MaxStreamFrameBytesSet</c> /
    /// <c>TextEncodingSet</c>）泄漏也无行为后果；有读点的两个（<c>MaxRequestBytesSet</c> / <c>AuthSet</c>）
    /// 依赖的正是「标记跟着生效配置走」这一语义。
    /// </remarks>
    [Fact]
    public void ClearSetFlagsExistsOnlyOnObservability()
    {
        var withClear = Groups
            .Where(g => g.Type
                .GetMethod("ClearSetFlags", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public) is not null)
            .Select(g => g.Name)
            .ToArray();

        Assert.Equal(new[] { "Observability" }, withClear);
    }

    /// <summary>从测试输出目录向上找仓库根（<c>AxiosNet.sln</c> 所在目录）。</summary>
    private static string FindRepositoryRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "AxiosNet.sln")))
            {
                return directory.FullName;
            }
        }

        throw new InvalidOperationException("找不到仓库根（AxiosNet.sln）。");
    }
}
