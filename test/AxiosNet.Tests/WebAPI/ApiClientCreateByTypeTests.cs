using AxiosNet.Metadata;
using AxiosNet.Tests.Infrastructure;
using AxiosNet.WebAPI;
using AxiosNet.WebAPI.Attributes;

namespace AxiosNet.Tests.WebAPI;

/// <summary>
/// <c>ApiClient.Create(Type)</c> 非泛型重载：与泛型重载同语义，但走运行时类型。
/// </summary>
/// <remarks>
/// 这条路径供 DI 等运行时场景使用，此前没有直接覆盖 —— 它的入参校验、声明校验与 AOT 失败分支
/// 与泛型重载是两份独立代码，泛型用例通过不代表这里通过。
/// <para>
/// 两个 AOT 用例会改写进程级 <see cref="RuntimeSupport.ForceNoDynamicCode"/>，
/// 因此整类进独占集合：否则并行跑的其他用例会看到「动态代码被关掉」的假象。
/// </para>
/// </remarks>
[Collection(GlobalSerializationCollection.Name)]
public sealed class ApiClientCreateByTypeTests
{
    [Fact]
    public void Create_NullType_Throws()
    {
        using var client = new ApiClient("http://127.0.0.1:1/");

        Assert.Throws<ArgumentNullException>(() => client.Create((Type)null!));
    }

    [Fact]
    public void Create_NonInterfaceType_ThrowsArgumentException()
    {
        using var client = new ApiClient("http://127.0.0.1:1/");

        var ex = Assert.Throws<ArgumentException>(() => client.Create(typeof(string)));

        Assert.Contains("interface", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Create_InvalidDeclaration_SurfacesAsBadOptionValue()
    {
        using var client = new ApiClient("http://127.0.0.1:1/");

        // 与泛型重载同一出口：声明期错误一律 AxiosException + ERR_BAD_OPTION_VALUE，原始异常进 Cause
        var ex = Assert.Throws<AxiosException>(() => client.Create(typeof(IUnroutedApi)));

        Assert.Equal(AxiosException.ErrBadOptionValue, ex.Code);
        Assert.IsType<InvalidOperationException>(ex.Cause);
    }

    [Fact]
    public void Create_ValidInterface_ReturnsWorkingProxy()
    {
        using var client = new ApiClient("http://127.0.0.1:1/");

        var api = client.Create(typeof(IWellFormedApi));

        Assert.IsAssignableFrom<IWellFormedApi>(api);
    }

    [Fact]
    public void Create_ReturnsFreshProxyPerCall_NotASharedSingleton()
    {
        using var client = new ApiClient("http://127.0.0.1:1/");

        var first = client.Create(typeof(IWellFormedApi));
        var second = client.Create(typeof(IWellFormedApi));

        // 代理持有当前 ApiClient；两次创建必须是两个实例（否则按接口持有一份的约定会失效）
        Assert.NotSame(first, second);
    }

    [Fact]
    public void Create_WhenDynamicCodeIsDisabled_ThrowsAotMetadataException()
    {
        RuntimeSupport.ForceNoDynamicCode = true;
        try
        {
            using var client = new ApiClient("http://127.0.0.1:1/");

            // 未生成元数据 + 无动态代码：必须报「缺元数据」而不是退回 DispatchProxy 后炸在别处
            var ex = Assert.Throws<AxiosAotMetadataException>(() => client.Create(typeof(IWellFormedApi)));

            Assert.Contains("IWellFormedApi", ex.Message);
        }
        finally
        {
            RuntimeSupport.ForceNoDynamicCode = false;
        }
    }

    [Fact]
    public void CreateGeneric_WhenDynamicCodeIsDisabled_ThrowsAotMetadataException()
    {
        RuntimeSupport.ForceNoDynamicCode = true;
        try
        {
            using var client = new ApiClient("http://127.0.0.1:1/");

            // 泛型重载的同一分支：两条路径各自独立，不能靠一条覆盖另一条
            Assert.Throws<AxiosAotMetadataException>(() => client.Create<IWellFormedApi>());
        }
        finally
        {
            RuntimeSupport.ForceNoDynamicCode = false;
        }
    }

    [Fact]
    public void CreateGeneric_NonInterfaceType_ThrowsArgumentException()
    {
        using var client = new ApiClient("http://127.0.0.1:1/");

        var ex = Assert.Throws<ArgumentException>(() => client.Create<Person>());

        Assert.Contains("interface", ex.Message, StringComparison.OrdinalIgnoreCase);
    }
}
