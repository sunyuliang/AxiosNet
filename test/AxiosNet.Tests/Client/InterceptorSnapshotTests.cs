using AxiosNet.Interceptors;

namespace AxiosNet.Tests.Client;

/// <summary>拦截器快照缓存：正序与逆序各自成缓存，交替读取不会串味。</summary>
public sealed class InterceptorSnapshotTests
{
    /// <summary>两个方向交替读取：每次都拿到对应方向，而不是上一次留下的缓存。</summary>
    [Fact]
    public void Snapshot_AlternatingDirections_DoesNotReuseTheOtherDirection()
    {
        var store = new InterceptorStore<string>();
        store.Add(_ => "a");
        store.Add(_ => "b");

        // 交替两轮：第一轮各自重建，第二轮各自命中缓存。
        Assert.Equal(new[] { "a", "b" }, store.Snapshot());
        Assert.Equal(new[] { "b", "a" }, store.SnapshotReversed());
        Assert.Equal(new[] { "a", "b" }, store.Snapshot());
        Assert.Equal(new[] { "b", "a" }, store.SnapshotReversed());
    }

    /// <summary>注册新拦截器后，两个方向的缓存都必须失效。</summary>
    [Fact]
    public void Add_InvalidatesBothDirections()
    {
        var store = new InterceptorStore<string>();
        store.Add(_ => "a");
        Assert.Equal(new[] { "a" }, store.Snapshot());
        Assert.Equal(new[] { "a" }, store.SnapshotReversed());

        store.Add(_ => "b");

        Assert.Equal(new[] { "a", "b" }, store.Snapshot());
        Assert.Equal(new[] { "b", "a" }, store.SnapshotReversed());
    }
}
