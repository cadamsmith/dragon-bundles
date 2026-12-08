using System.Web;
using System.Web.Optimization;
using NSubstitute;

namespace DragonBundles.Tests.SystemWeb;

// #144: what BundleCachingModule changes on a bundle response. The live host checks the headers it leads to.
public class BundleCachingModuleTests
{
    static Bundle DragonBundle()
    {
        BundleCollection bundles = [];
        bundles.AddScriptBundle("app", "~/Scripts/app.js");
        return bundles.GetBundleFor("~/bundles/js/app");
    }

    [Fact]
    public void AtItsVersion_TheServerDoesNotKeepIt_AndCachesMayStill()
    {
        HttpCachePolicyBase cache = Substitute.For<HttpCachePolicyBase>();

        BundleCachingModule.Apply(DragonBundle(), "abc", cache);

        cache.Received(1).SetNoServerCaching();
        cache.DidNotReceive().SetCacheability(Arg.Any<HttpCacheability>());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void WithoutAVersion_EveryCacheMustRevalidate(string? version)
    {
        HttpCachePolicyBase cache = Substitute.For<HttpCachePolicyBase>();

        BundleCachingModule.Apply(DragonBundle(), version, cache);

        cache.Received(1).SetNoServerCaching();
        cache.Received(1).SetCacheability(HttpCacheability.NoCache);
    }

    [Fact]
    public void ABundleTheAppBuiltItself_KeepsSystemWebsCaching()
    {
        HttpCachePolicyBase cache = Substitute.For<HttpCachePolicyBase>();

        BundleCachingModule.Apply(new ScriptBundle("~/bundles/own").Include("~/Scripts/app.js"), null, cache);

        Assert.Empty(cache.ReceivedCalls());
    }

    [Fact]
    public void NotABundle_IsLeftAlone()
    {
        HttpCachePolicyBase cache = Substitute.For<HttpCachePolicyBase>();

        BundleCachingModule.Apply(null, null, cache);

        Assert.Empty(cache.ReceivedCalls());
    }
}
