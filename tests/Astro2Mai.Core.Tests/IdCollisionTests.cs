using Astro2Mai.Core.Metadata;
using Xunit;

namespace Astro2Mai.Core.Tests;

/// <summary>
/// Covers the collision matrix required for safe IDs: full song id AND asset base id (%10000), across
/// standard / DX / utage, so audio/jacket/movie filenames (all keyed by the base id) never clash.
/// </summary>
public class IdCollisionTests
{
    [Theory]
    [InlineData(7001, 7001)]     // standard: base == id
    [InlineData(17001, 7001)]    // DX: base = id-10000
    [InlineData(107001, 7001)]   // utage: base = id%10000
    [InlineData(161852, 1852)]   // real utage sample
    public void AssetBaseDerivation(int id, int expectedBase)
        => Assert.Equal(expectedBase, IdAllocator.AssetBaseOf(id));

    [Fact]
    public void DxOccupiesBase_BlocksStandardSharingIt()
    {
        var a = new IdAllocator(new[] { 17001 });          // DX 17001 → asset base 7001
        Assert.False(a.IsFree(7001), "standard 7001 shares asset base 7001 with DX 17001");
        Assert.False(a.IsFree(107001), "utage 107001 also shares base 7001");
        Assert.False(a.IsFree(17001), "exact full-id clash");
        Assert.True(a.IsFree(7002));
    }

    [Fact]
    public void StandardOccupiesBase_BlocksDxSharingIt()
    {
        var a = new IdAllocator(new[] { 7005 });            // standard 7005 → base 7005
        Assert.False(a.IsFree(17005), "DX 17005 shares asset base 7005 with standard 7005");
        Assert.True(a.IsFree(17006));
    }

    [Fact]
    public void UtageOccupiesBase_BlocksStandardAndDx()
    {
        var a = new IdAllocator(new[] { 107007 });          // utage → base 7007
        Assert.False(a.IsFree(7007));
        Assert.False(a.IsFree(17007));
    }

    [Fact]
    public void AllocationSkipsBothFullIdAndBaseCollisions()
    {
        // 7000 used (standard), 17001 used (DX→base 7001), 107002 used (utage→base 7002).
        var a = new IdAllocator(new[] { 7000, 17001, 107002 });
        var std = a.Allocate(ChartKind.Standard, 7000, 7999);
        Assert.Equal(7003, std.MusicId);   // 7000/7001/7002 all blocked by base collisions
        Assert.Equal(7003, std.BaseId);

        var a2 = new IdAllocator(new[] { 7000, 17001, 107002 });
        var dx = a2.Allocate(ChartKind.Dx, 7000, 7999);
        Assert.Equal(17003, dx.MusicId);
        Assert.Equal(7003, dx.BaseId);
    }

    [Fact]
    public void ScanUnionSimulatesMultiplePackages()
    {
        // Simulate ids from official + custom + another staged package feeding one allocator.
        var official = new[] { 11078, 100018 };
        var existingCustom = new[] { 7000 };
        var otherStaged = new[] { 17001 };
        var all = new HashSet<int>(official);
        all.UnionWith(existingCustom);
        all.UnionWith(otherStaged);
        var a = new IdAllocator(all);
        var pick = a.Allocate(ChartKind.Standard, 7000, 7999);
        Assert.NotEqual(7000, pick.MusicId);            // existing custom
        Assert.NotEqual(7001, pick.MusicId);            // base of otherStaged DX 17001
        Assert.True(a.IsFree(pick.MusicId) is false || pick.BaseId == 7002); // first truly-free base
        Assert.Equal(7002, pick.BaseId);
    }
}
