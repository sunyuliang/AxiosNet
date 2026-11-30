using AxiosNet;

namespace AxiosNet.Tests.Governance;

/// <summary>
/// <c>AxiosDynamic</c> 作为 <c>IDictionary</c> 的契约边界：<c>CopyTo</c> 在目标数组装不下时
/// 必须按 BCL 惯例抛 <see cref="ArgumentException"/>，而不是越界异常。
/// </summary>
public sealed class DynamicDictionaryContractTests
{
    /// <summary>目标数组装不下：按 <c>ICollection&lt;T&gt;.CopyTo</c> 契约抛 ArgumentException。</summary>
    [Fact]
    public void CopyTo_WhenDestinationTooSmall_ThrowsArgumentException()
    {
        var dynamic = new AxiosDynamic();
        dynamic["a"] = 1;
        dynamic["b"] = 2;

        var tooSmall = new KeyValuePair<string, object?>[1];

        // ICollection<T>.CopyTo 的约定：装不下抛 ArgumentException（不是 IndexOutOfRangeException）。
        Assert.Throws<ArgumentException>(() => dynamic.CopyTo(tooSmall, 0));
    }

    /// <summary>负的起始下标同样要按契约拒绝。</summary>
    [Fact]
    public void CopyTo_WithNegativeIndex_ThrowsArgumentOutOfRange()
    {
        var dynamic = new AxiosDynamic();
        dynamic["a"] = 1;

        var array = new KeyValuePair<string, object?>[4];

        Assert.Throws<ArgumentOutOfRangeException>(() => dynamic.CopyTo(array, -1));
    }

    /// <summary>起始下标超出目标数组长度：按 <c>arrayIndex</c> 参数报错，不再复用「容量不足」那条（后者会把负数剩余容量写进消息）。</summary>
    [Fact]
    public void CopyTo_IndexBeyondLength_ReportsArrayIndexParameter()
    {
        var dynamic = new AxiosDynamic();

        var ex = Assert.Throws<ArgumentException>(() => dynamic.CopyTo(new KeyValuePair<string, object?>[0], 1));

        Assert.Equal("arrayIndex", ex.ParamName);
        Assert.DoesNotContain("-1", ex.Message, StringComparison.Ordinal);
    }

    /// <summary>正常拷贝：内容与顺序都要对得上。</summary>
    [Fact]
    public void CopyTo_WhenDestinationFits_CopiesAllPairs()
    {
        var dynamic = new AxiosDynamic();
        dynamic["a"] = 1;
        dynamic["b"] = 2;

        var array = new KeyValuePair<string, object?>[4];
        dynamic.CopyTo(array, 1);

        Assert.Equal("a", array[1].Key);
        Assert.Equal(1, array[1].Value);
        Assert.Equal("b", array[2].Key);
        Assert.Equal(2, array[2].Value);
    }
}
