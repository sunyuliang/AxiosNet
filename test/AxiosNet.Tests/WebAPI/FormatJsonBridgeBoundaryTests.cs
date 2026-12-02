#if NET8_0_OR_GREATER
using System.Text.Json;
using AxiosNet.WebAPI.Serialization;

namespace AxiosNet.Tests.WebAPI;

/// <summary>
/// <c>[Format]</c> JSON 桥的转换器边界：非字符串 token 的拒绝、null 的写入、
/// 以及「格式化函数返回 null」时回落到通道默认规则。
/// </summary>
/// <remarks>
/// 桥只在 net7+ 存在（依赖 <c>JsonTypeInfo.Properties</c> 的属性级改写），
/// 因此整文件按 TFM 守卫；用例走公开入口 <see cref="AxiosJsonFormat.ApplyTo"/>，
/// 不直接实例化内部转换器 —— 断言的是用户实际能观察到的序列化行为。
/// </remarks>
public sealed class FormatJsonBridgeBoundaryTests
{
    [Theory]
    [InlineData("123")]
    [InlineData("true")]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("{}")]
    public void Read_NonStringToken_ThrowsJsonException(string rawJson)
    {
        var options = AxiosJsonFormat.ApplyTo(new JsonSerializerOptions(JsonSerializerDefaults.Web));
        var json = $$"""{"when":{{rawJson}}}""";

        // 桥的契约是「只接受字符串」：数字 / 布尔 / 数组 / 对象都要显式失败，
        // 不能静默转成默认值（那会让格式化声明形同虚设）
        var ex = Assert.Throws<JsonException>(
            () => JsonSerializer.Deserialize<BridgePayload>(json, options));

        Assert.Contains("Format", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Read_JsonNull_IsNotTreatedAsNonString()
    {
        var options = AxiosJsonFormat.ApplyTo(new JsonSerializerOptions(JsonSerializerDefaults.Web));

        // null 与「非字符串 token」是两条不同的路径：可空成员必须能读回 null
        var back = JsonSerializer.Deserialize<NullableBridgePayload>("""{"when":null}""", options);

        Assert.NotNull(back);
        Assert.Null(back.When);
    }

    [Fact]
    public void Write_NullValue_WritesJsonNull()
    {
        var options = AxiosJsonFormat.ApplyTo(new JsonSerializerOptions(JsonSerializerDefaults.Web));

        var json = JsonSerializer.Serialize(new NullableBridgePayload { When = null }, options);

        // 写 null 必须是字面量 null，不能变成空字符串（那会把「没有值」和「空值」混为一谈）
        Assert.Equal("""{"when":null}""", json);
    }

    [Fact]
    public void Write_FormattedValue_UsesTheDeclaredFormat()
    {
        var options = AxiosJsonFormat.ApplyTo(new JsonSerializerOptions(JsonSerializerDefaults.Web));

        var json = JsonSerializer.Serialize(
            new BridgePayload { When = new DateTime(2024, 3, 5, 0, 0, 0, DateTimeKind.Utc) },
            options);

        Assert.Equal("""{"when":"2024-03-05"}""", json);
    }

    [Fact]
    public void Read_StringValue_RoundTripsThroughTheSameFormat()
    {
        var options = AxiosJsonFormat.ApplyTo(new JsonSerializerOptions(JsonSerializerDefaults.Web));
        var original = new BridgePayload { When = new DateTime(2024, 3, 5, 0, 0, 0, DateTimeKind.Utc) };

        var json = JsonSerializer.Serialize(original, options);
        var back = JsonSerializer.Deserialize<BridgePayload>(json, options)!;

        Assert.Equal(original.When, back.When);
    }

    [Fact]
    public void ApplyTo_DoesNotMutateTheSourceOptions()
    {
        var source = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        var before = source.TypeInfoResolver;

        var bridged = AxiosJsonFormat.ApplyTo(source);

        // 返回的是新选项：调用方手里的原实例不能被偷偷挂上桥
        Assert.NotSame(source, bridged);
        Assert.Same(before, source.TypeInfoResolver);
    }

    [Fact]
    public void ApplyTo_WithoutArgument_TargetsTheGlobalOptions()
    {
        var bridged = AxiosJsonFormat.ApplyTo();

        // null 表示「在 AxiosJson.Options 之上叠加」，返回的仍是新实例
        Assert.NotSame(AxiosJson.Options, bridged);
        Assert.NotNull(bridged.TypeInfoResolver);
    }

    [Fact]
    public void Read_StringMember_PassesThroughWithoutConverterRoundTrip()
    {
        var options = AxiosJsonFormat.ApplyTo(new JsonSerializerOptions(JsonSerializerDefaults.Web));

        // string 目标类型走直通：读回来必须与原文逐字相同（不能再过一遍 TypeConverter 改变大小写）
        var back = JsonSerializer.Deserialize<StringBridgePayload>("""{"text":"AbC"}""", options);

        Assert.Equal("AbC", back?.Text);
    }

    [Fact]
    public void Write_StringMember_UsesTheDeclaredFormatter()
    {
        var options = AxiosJsonFormat.ApplyTo(new JsonSerializerOptions(JsonSerializerDefaults.Web));

        var json = JsonSerializer.Serialize(new StringBridgePayload { Text = "abc" }, options);

        Assert.Equal("""{"text":"ABC"}""", json);
    }

    [Fact]
    public void Write_StringMemberNull_FallsBackToJsonNull()
    {
        var options = AxiosJsonFormat.ApplyTo(new JsonSerializerOptions(JsonSerializerDefaults.Web));

        // 引用类型的 null 由序列化器直接写 null，不进转换器：这是契约的一部分，不能变成空字符串
        var json = JsonSerializer.Serialize(new StringBridgePayload { Text = null }, options);

        Assert.Equal("""{"text":null}""", json);
    }

    [Fact]
    public void Read_TargetWithoutStringConverter_FallsBackToChangeType()
    {
        var options = AxiosJsonFormat.ApplyTo(new JsonSerializerOptions(JsonSerializerDefaults.Web));

        // 没有字符串转换器时走 Convert.ChangeType：这里注定失败（自定义结构体无法从 string 转换），
        // 关键是它必须作为 JsonException 暴露出来，而不是静默给默认值
        Assert.ThrowsAny<JsonException>(
            () => JsonSerializer.Deserialize<FallbackBridgePayload>("""{"value":"7"}""", options));
    }

    [Fact]
    public void Write_TargetWithoutStringConverter_UsesTheDeclaredFormatter()
    {
        var options = AxiosJsonFormat.ApplyTo(new JsonSerializerOptions(JsonSerializerDefaults.Web));

        var json = JsonSerializer.Serialize(new FallbackBridgePayload { Value = new OpaqueValue { Raw = 7 } }, options);

        Assert.Equal("""{"value":"7"}""", json);
    }

    [Fact]
    public void Write_FormatterReturnsNull_FallsBackToChannelDefault()
    {
        var options = AxiosJsonFormat.ApplyTo(new JsonSerializerOptions(JsonSerializerDefaults.Web));

        // 委托返回 null 表示「本次不处理」：回落通道默认规则（不变文化），而不是抛异常或递归回本转换器
        var json = JsonSerializer.Serialize(new NullFormatterPayload { Value = 42 }, options);

        Assert.Equal("""{"value":"42"}""", json);
    }

    public sealed class BridgePayload
    {
        [AxiosNet.WebAPI.Attributes.Format("yyyy-MM-dd")]
        public DateTime When { get; set; }
    }

    /// <summary>格式化函数恒返回 <c>null</c> 的载荷：验证「回落」分支写空串而不是抛异常或递归。</summary>
    public sealed class NullFormatterPayload
    {
        [AxiosNet.WebAPI.Attributes.Format(typeof(NullFormatter), nameof(NullFormatter.Never))]
        public int Value { get; set; }
    }

    /// <summary>恒返回 <c>null</c> 的格式化函数。</summary>
    public static class NullFormatter
    {
        /// <summary>本次不处理：始终返回 <c>null</c>。</summary>
        public static string? Never(object? value, AxiosNet.Metadata.ValueTextChannel channel) => null;
    }

    public sealed class NullableBridgePayload
    {
        [AxiosNet.WebAPI.Attributes.Format("yyyy-MM-dd")]
        public DateTime? When { get; set; }
    }

    /// <summary><c>string</c> 成员：读取走「直通」而不是 TypeConverter（否则会把原文再转一遍）。</summary>
    public sealed class StringBridgePayload
    {
        [AxiosNet.WebAPI.Attributes.Format(typeof(StringBridgeFormatters), nameof(StringBridgeFormatters.Upper))]
        public string? Text { get; set; }
    }

    /// <summary>引用类型成员 + 自定义格式化：写方向由委托决定，读方向按字符串直通。</summary>
    public static class StringBridgeFormatters
    {
        /// <summary>转大写；入参为 <c>null</c> 时返回 <c>null</c> 表示回落默认规则。</summary>
        public static string? Upper(object? value, AxiosNet.Metadata.ValueTextChannel channel)
            => value is string text ? text.ToUpperInvariant() : null;
    }

    /// <summary>
    /// 目标类型既不能从字符串转换、也不是 <c>string</c>：读取回落到 <c>Convert.ChangeType</c>。
    /// 这里用一个只实现 <c>IFormattable</c> 的自定义结构体，<c>TypeDescriptor</c> 没有它的字符串转换器。
    /// </summary>
    public sealed class FallbackBridgePayload
    {
        [AxiosNet.WebAPI.Attributes.Format(typeof(FallbackFormatters), nameof(FallbackFormatters.Render))]
        public OpaqueValue Value { get; set; }
    }

    /// <summary>只实现 <see cref="IFormattable"/> 的值类型：没有任何字符串转换器。</summary>
    public readonly struct OpaqueValue : IFormattable
    {
        /// <summary>承载的数值。</summary>
        public int Raw { get; init; }

        /// <inheritdoc />
        public string ToString(string? format, IFormatProvider? formatProvider)
            => Raw.ToString(formatProvider);
    }

    /// <summary><see cref="OpaqueValue"/> 的格式化函数。</summary>
    public static class FallbackFormatters
    {
        /// <summary>输出承载的数值。</summary>
        public static string? Render(object? value, AxiosNet.Metadata.ValueTextChannel channel)
            => value is OpaqueValue opaque ? opaque.Raw.ToString(System.Globalization.CultureInfo.InvariantCulture) : null;
    }
}
#endif
