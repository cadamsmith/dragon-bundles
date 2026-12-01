using System.Text.RegularExpressions;
using Mvc5Site.Testing;

namespace DragonBundles.Tests.SystemWeb.LiveHost;

// End-to-end on the real System.Web pipeline: Application_Start registers the bundles, the MVC view renders
// @Html.StyleBundle / @Html.ScriptBundle (compiled at runtime by ASP.NET), and System.Web.Optimization serves the
// bundles. Optimizations are on because the site's Web.config has <compilation debug="false">.
[Collection(LiveSiteGroup.Name)]
public class LiveSiteTests(LiveSiteFixture site)
{
    static readonly Regex _link = new("<link rel=\"stylesheet\" href=\"(?<url>/bundles/css/site\\?v=[^\"]+)\" integrity=\"(?<sri>sha384-[^\"]+)\" crossorigin=\"anonymous\" data-bundle=\"site\" />");
    static readonly Regex _script = new("<script src=\"(?<url>/bundles/js/app\\?v=[^\"]+)\" integrity=\"(?<sri>sha384-[^\"]+)\" crossorigin=\"anonymous\" data-bundle=\"app\"></script>");

    HostResponse Page()
    {
        HostResponse page = site.Host.Get("/");
        Assert.Equal(200, page.Status);
        return page;
    }

    [Fact]
    public void FirstRequest_RendersBothBundleTags()
    {
        Assert.Equal(200, site.Home.Status);
        Assert.Matches(_link, site.Home.Text);
        Assert.Matches(_script, site.Home.Text);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Integrity_MatchesTheBytesTheBundleHandlerServes(bool css)
    {
        Match tag = (css ? _link : _script).Match(Page().Text);
        Assert.True(tag.Success, "bundle tag not found");

        HostResponse bundle = site.Host.Get(tag.Groups["url"].Value);

        Assert.Equal(200, bundle.Status);
        Assert.NotEmpty(bundle.Body);
        Assert.Equal(tag.Groups["sri"].Value, SriHash.Compute(bundle.Body));
    }

    [Fact]
    public void StyleBundle_IsMinifiedAndRebasesRelativeUrls()
    {
        Match tag = _link.Match(Page().Text);
        string css = site.Host.Get(tag.Groups["url"].Value).Text;

        Assert.Contains("/Content/img/dragon.svg", css);
        Assert.DoesNotContain("../img/dragon.svg", css);
        Assert.DoesNotContain("/* relative", css);
    }

    [Fact]
    public void ScriptBundle_PointsAtASourceMapThatIsServed()
    {
        Match tag = _script.Match(Page().Text);
        string js = site.Host.Get(tag.Groups["url"].Value).Text;
        Assert.EndsWith("//# sourceMappingURL=app.min.js.map", js.TrimEnd());

        HostResponse map = site.Host.Get("/bundles/js/app.min.js.map");

        Assert.Equal(200, map.Status);
        Assert.StartsWith("application/json", map.Headers["Content-Type"], StringComparison.Ordinal);
        Assert.Contains("/Scripts/utils.js", map.Text);
        Assert.Contains("/Scripts/app.js", map.Text);
    }

    // #79: bundles named by a path are served at exactly that path on System.Web too.
    static readonly Regex _pathLink = new("<link rel=\"stylesheet\" href=\"(?<url>/Content/styles\\?v=[^\"]+)\" integrity=\"(?<sri>sha384-[^\"]+)\" crossorigin=\"anonymous\" data-bundle=\"~/Content/styles\" />");
    static readonly Regex _pathScript = new("<script src=\"(?<url>/bundles/legacy\\?v=[^\"]+)\" integrity=\"(?<sri>sha384-[^\"]+)\" crossorigin=\"anonymous\" data-bundle=\"~/bundles/legacy\"></script>");

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void PathBundle_IsServedAtItsPath_WithMatchingIntegrity(bool css)
    {
        Match tag = (css ? _pathLink : _pathScript).Match(Page().Text);
        Assert.True(tag.Success, "path bundle tag not found");

        HostResponse bundle = site.Host.Get(tag.Groups["url"].Value);

        Assert.Equal(200, bundle.Status);
        Assert.Equal(tag.Groups["sri"].Value, SriHash.Compute(bundle.Body));
    }

    [Fact]
    public void PathScriptBundle_ServesItsSourceMapNextToIt()
    {
        Match tag = _pathScript.Match(Page().Text);
        string js = site.Host.Get(tag.Groups["url"].Value).Text;
        Assert.EndsWith("//# sourceMappingURL=legacy.map", js.TrimEnd());

        HostResponse map = site.Host.Get("/bundles/legacy.map");

        Assert.Equal(200, map.Status);
        Assert.StartsWith("application/json", map.Headers["Content-Type"], StringComparison.Ordinal);
        Assert.Contains("/Scripts/utils.js", map.Text);
    }
}
