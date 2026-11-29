using AxiosNet.Internal.Spec;

namespace AxiosNet.Tests.Governance;

/// <summary>
/// 接口继承链排序规则的边界：反射期与源生成期共用这份实现，
/// 数组后缀与排序键一旦在两路径上分叉，菱形继承里的静态头 / 授权层就会选错。
/// </summary>
public sealed class InterfaceChainOrderingTests
{
    /// <summary>不同秩的数组必须得到不同后缀，否则 <c>T[]</c> 与 <c>T[,]</c> 会算成同一个键。</summary>
    [Theory]
    [InlineData(1, "[]")]
    [InlineData(2, "[,]")]
    [InlineData(3, "[,,]")]
    public void ArraySuffix_EncodesRank(int rank, string expected)
        => Assert.Equal(expected, InterfaceChainOrdering.ArraySuffix(rank));

    /// <summary>秩 &lt;= 1 都归一成 <c>[]</c>（0 / 负数不是合法秩，取同一形态）。</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void ArraySuffix_NonPositiveRank_FallsBackToSingleDim(int rank)
        => Assert.Equal("[]", InterfaceChainOrdering.ArraySuffix(rank));

    /// <summary>非泛型：键就是定义名。</summary>
    [Fact]
    public void SortKey_WithoutArguments_IsDefinitionName()
        => Assert.Equal("Ns.IFoo", InterfaceChainOrdering.SortKey("Ns.IFoo", Array.Empty<string>()));

    /// <summary>泛型：实参按 <c>|</c> 追加，顺序必须保留（实参顺序换位置要算出不同的键）。</summary>
    [Fact]
    public void SortKey_WithArguments_AppendsInOrder()
    {
        Assert.Equal("Ns.IFoo`2|A|B", InterfaceChainOrdering.SortKey("Ns.IFoo`2", new[] { "A", "B" }));
        Assert.NotEqual(
            InterfaceChainOrdering.SortKey("Ns.IFoo`2", new[] { "A", "B" }),
            InterfaceChainOrdering.SortKey("Ns.IFoo`2", new[] { "B", "A" }));
    }

    /// <summary>依赖接口多的排前面。</summary>
    [Fact]
    public void Compare_DeeperFirst()
        => Assert.True(InterfaceChainOrdering.Compare(3, "A", 1, "B") < 0);

    /// <summary>同层按序数升序。</summary>
    [Fact]
    public void Compare_SameDepth_ByOrdinalKey()
        => Assert.True(InterfaceChainOrdering.Compare(2, "A", 2, "B") < 0);

    /// <summary>完全相同：返回 0。</summary>
    [Fact]
    public void Compare_Identical_IsZero()
        => Assert.Equal(0, InterfaceChainOrdering.Compare(2, "A", 2, "A"));
}
