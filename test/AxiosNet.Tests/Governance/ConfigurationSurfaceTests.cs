using System.Globalization;
using System.Reflection;
using System.Text.RegularExpressions;
using AxiosNet.Cache;

namespace AxiosNet.Tests.Governance;

/// <summary>
/// 配置面计数护栏：README「配置」一节的分组表与汇总行必须与代码里的真实叶子数一致。
/// </summary>
/// <remarks>
/// 汇总行（<c>13 + 3 + 9 + 17 + 5 + 7 + 11</c>）与分组表是同一件事的两种写法，手改一处就会自相矛盾。
/// 这里用反射数叶子、读 README 原文比对，两边任一处改错都会红。
/// </remarks>
public sealed class ConfigurationSurfaceTests
{
    /// <summary>分组入口属性名：它们是通往子对象的门，本身不是可配置叶子。</summary>
    private static readonly string[] GroupEntries =
    {
        "Limits",
        "Serialization",
        "Resilience",
        "Transport",
        "Observability",
        "Caching",
    };

    /// <summary>汇总行里的七个加数：<c>顶层 + Limits + Serialization + Resilience + Transport + Observability + Caching</c>。</summary>
    private static readonly Regex AddendsPattern = new(
        @"(?:个叶子（|leaves in total \()(?<addends>\d+(?:\s*\+\s*\d+){6})",
        RegexOptions.CultureInvariant);

    /// <summary>汇总行里的合计值（中英文两式）。</summary>
    private static readonly Regex TotalPattern = new(
        @"(?<total>\d+)\s*(?:个叶子（|leaves in total \()",
        RegexOptions.CultureInvariant);

    /// <summary>缓存分组的叶子数单独一句（中英文两式）。</summary>
    private static readonly Regex CacheLeavesPattern = new(
        @"另有\s*(?<count>\d+)\s*个叶子|hold\s+(?<count>\d+)\s+leaves",
        RegexOptions.CultureInvariant);

    /// <summary>代码里的叶子数与 README 声明的加数、合计、缓存子项逐项一致。</summary>
    [Fact]
    public void DeclaredLeafCountsMatchReflection()
    {
        var actual = new[]
        {
            CountTopLevelLeaves(),
            CountLeaves(typeof(AxiosConfig.LimitsSettings)),
            CountLeaves(typeof(AxiosConfig.SerializationSettings)),
            CountLeaves(typeof(AxiosConfig.ResilienceSettings)),
            CountLeaves(typeof(AxiosConfig.TransportSettings)),
            CountLeaves(typeof(AxiosConfig.ObservabilitySettings)),
            CountLeaves(typeof(AxiosCacheOptions)),
        };

        foreach (var readme in new[] { "README.md", "README.en.md" })
        {
            var text = File.ReadAllText(Path.Combine(RepositoryRoot(), readme));

            Assert.Equal(actual, ParseAddends(text, readme));
            Assert.Equal(actual.Sum(), ParseTotal(text, readme));
            Assert.Equal(actual[6], ParseCacheLeaves(text, readme));
        }
    }

    /// <summary>顶层可配置叶子：可写、且不是六个分组入口。</summary>
    private static int CountTopLevelLeaves()
        => typeof(AxiosConfig)
            .GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Count(property => IsLeaf(property) && !GroupEntries.Contains(property.Name, StringComparer.Ordinal));

    /// <summary>数一个设置对象的可配置叶子；遇到嵌套门面（治理组的六个子对象）递归下去。</summary>
    /// <remarks>
    /// 门面本身可能是只读的（<see cref="AxiosConfig.ResilienceSettings.Concurrency"/> 没有公开 setter，
    /// 只能逐叶子赋值），所以先判门面再判可写，不能拿 <see cref="IsLeaf"/> 做前置过滤。
    /// </remarks>
    private static int CountLeaves(Type settings)
        => settings
            .GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(property => property.GetIndexParameters().Length == 0)
            .Sum(property => IsNestedFacade(property.PropertyType) ? CountLeaves(property.PropertyType)
                : IsLeaf(property) ? 1
                : 0);

    /// <summary>可配置叶子：非索引器且 setter 公开（<c>init</c> 也是公开 setter，不影响判定）。</summary>
    private static bool IsLeaf(PropertyInfo property)
        => property.GetIndexParameters().Length == 0 && property.SetMethod is { IsPublic: true };

    /// <summary>嵌套门面：声明在 <see cref="AxiosConfig"/> 里、只用来分组的设置类（<c>RetrySettings</c> 等）。</summary>
    private static bool IsNestedFacade(Type type)
        => type.IsClass && type.DeclaringType == typeof(AxiosConfig);

    /// <summary>从汇总行取七个加数。</summary>
    private static int[] ParseAddends(string text, string readme)
    {
        var match = AddendsPattern.Match(text);

        Assert.True(match.Success, $"{readme} 里找不到叶子数汇总行（形如 13 + 3 + 9 + …）。");

        return match.Groups["addends"].Value
            .Split('+')
            .Select(part => int.Parse(part.Trim(), CultureInfo.InvariantCulture))
            .ToArray();
    }

    /// <summary>从汇总行取合计值。</summary>
    private static int ParseTotal(string text, string readme)
    {
        var match = TotalPattern.Match(text);

        Assert.True(match.Success, $"{readme} 里找不到叶子数合计（形如「71 个叶子」）。");

        return int.Parse(match.Groups["total"].Value, CultureInfo.InvariantCulture);
    }

    /// <summary>取缓存分组单独声明的叶子数。</summary>
    private static int ParseCacheLeaves(string text, string readme)
    {
        var match = CacheLeavesPattern.Match(text);

        Assert.True(match.Success, $"{readme} 里找不到缓存分组的叶子数（形如「另有 11 个叶子」）。");

        return int.Parse(match.Groups["count"].Value, CultureInfo.InvariantCulture);
    }

    /// <summary>从输出目录向上找仓库根（<c>AxiosNet.sln</c> 所在目录）。</summary>
    private static string RepositoryRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "AxiosNet.sln")))
            {
                return directory.FullName;
            }
        }

        throw new InvalidOperationException("找不到仓库根（AxiosNet.sln），无法读取 README。");
    }
}
