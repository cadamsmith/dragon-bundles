namespace DragonBundles.Tests.SystemWeb.LiveHost;

// #81: rendering a bundle tag must not rebuild (re-minify, re-map) the bundle. The SRI hash has to come from the
// same cached response the bundle handler serves.
[Collection(LiveSiteGroup.Name)]
public class RenderCostTests(LiveSiteFixture site)
{
    [Theory]
    [InlineData("~/bundles/css/site")]
    [InlineData("~/bundles/js/app")]
    public void RepeatedRendersAndBundleRequests_BuildTheBundleOnce(string bundlePath)
    {
        site.Host.StartCountingBuilds(bundlePath);

        string page = string.Empty;
        for (int i = 0; i < 3; i++)
        {
            page = site.Host.Get("/").Text;
        }

        string url = bundlePath.TrimStart('~');
        int start = page.IndexOf(url + "?v=", StringComparison.Ordinal);
        Assert.True(start >= 0, $"no tag for {url}");
        string href = page.Substring(start, page.IndexOf('"', start) - start);
        Assert.Equal(200, site.Host.Get(href).Status);

        Assert.Equal(1, site.Host.BuildCount(bundlePath));
    }
}
