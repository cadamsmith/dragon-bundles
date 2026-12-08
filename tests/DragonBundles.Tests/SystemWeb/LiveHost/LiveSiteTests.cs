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

        // Relative to /bundles/css/site, so it resolves under an IIS virtual directory too (ADR 0007).
        Assert.Contains("url(../../Content/img/dragon.svg)", css);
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
    static readonly Regex _pathScript = new("<script src=\"(?<url>/bundles/legacy\\?v=[^\"]+)\" integrity=\"(?<sri>sha384-[^\"]+)\" crossorigin=\"anonymous\" data-bundle=\"~/bundles/legacy\"></script>");

    // "~/Content/styles" sits under a real folder (Content/), "~/bundles/styles" doesn't: both must work, as
    // "~/Content/css" does in the MVC 5 project template.
    [Theory]
    [InlineData("~/Content/styles", true)]
    [InlineData("~/bundles/styles", true)]
    [InlineData("~/bundles/legacy", false)]
    public void PathBundle_IsServedAtItsPath_WithMatchingIntegrity(string name, bool css)
    {
        string path = Regex.Escape(name.TrimStart('~'));
        Regex pattern = css
            ? new("<link rel=\"stylesheet\" href=\"(?<url>" + path + "\\?v=[^\"]+)\" integrity=\"(?<sri>sha384-[^\"]+)\"")
            : new("<script src=\"(?<url>" + path + "\\?v=[^\"]+)\" integrity=\"(?<sri>sha384-[^\"]+)\"");
        Match tag = pattern.Match(Page().Text);
        Assert.True(tag.Success, $"no tag for {name}");

        HostResponse bundle = site.Host.Get(tag.Groups["url"].Value);

        Assert.True(bundle.Status == 200, $"{tag.Groups["url"].Value}: {bundle.Status} {Describe(bundle)}");
        Assert.Equal(tag.Groups["sri"].Value, SriHash.Compute(bundle.Body));
    }

    // #141: System.Web states the charset of every bundle and map; ASP.NET Core matches it, and the e2e job compares
    // the two.
    [Theory]
    [InlineData(true, "text/css; charset=utf-8")]
    [InlineData(false, "text/javascript; charset=utf-8")]
    public void ABundle_IsServedWithItsCharset(bool css, string contentType)
    {
        Match tag = (css ? _link : _script).Match(Page().Text);

        HostResponse bundle = site.Host.Get(tag.Groups["url"].Value);

        Assert.Equal(contentType, bundle.Headers["Content-Type"]);
    }

    [Fact]
    public void ASourceMap_IsServedWithItsCharset()
    {
        Page();

        HostResponse map = site.Host.Get("/bundles/js/app.min.js.map");

        Assert.Equal("application/json; charset=utf-8", map.Headers["Content-Type"]);
    }

    // #124: the files System.Web actually bundles, as it orders, substitutes and resolves them.
    [Theory]
    [InlineData("app", new[] { "~/Scripts/utils.js", "~/Scripts/app.js" })]
    [InlineData("~/bundles/reordered", new[] { "~/Scripts/jquery-1.0.0.js", "~/Scripts/app.js" })]
    [InlineData("~/bundles/ordered", new[] { "~/Scripts/app.js", "~/Scripts/jquery-1.0.0.js" })]
    [InlineData("~/bundles/lib", new[] { "~/Scripts/lib.min.js" })]
    [InlineData("~/Content/theme", new[] { "~/Content/css/theme-1.2.0.css" })]
    public void ResolvedFiles_AreWhatSystemWebBundles(string name, string[] files)
    {
        Page();

        Assert.Equal(files, site.Host.ResolvedFiles(name));
    }

    // #144: only the rendered ?v= may be kept; without one, every cache must revalidate, as on ASP.NET Core.
    [Fact]
    public void ABundle_IsCacheableAtItsVersion_AndRevalidatedWithoutOne()
    {
        Match tag = _script.Match(Page().Text);

        HostResponse current = site.Host.Get(tag.Groups["url"].Value);
        HostResponse unversioned = site.Host.Get("/bundles/js/app");

        Assert.Equal("public", current.Headers["Cache-Control"]);
        Assert.True(unversioned.Status == 200, Describe(unversioned));
        Assert.Contains("no-cache", unversioned.Headers["Cache-Control"], StringComparison.Ordinal);
    }

    static string Describe(HostResponse response) =>
        string.Join("; ", response.Headers.Select(h => $"{h.Key}: {h.Value}"))
        + " | " + new string([.. response.Text.Take(400)]);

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

    // #93: same files, same listed order (app.js, then jquery-1.0.0.js).
    [Fact]
    public void ByDefault_SystemWebMovesJQueryFirst()
    {
        HostResponse bundle = site.Host.Get("/bundles/reordered");

        Assert.Equal(200, bundle.Status);
        Assert.StartsWith("var jqueryLoaded", bundle.Text, StringComparison.Ordinal);
    }

    [Fact]
    public void WithPreserveFileOrder_TheListedOrderIsServed()
    {
        HostResponse bundle = site.Host.Get("/bundles/ordered");

        Assert.Equal(200, bundle.Status);
        Assert.StartsWith("document.addEventListener", bundle.Text, StringComparison.Ordinal);
        Assert.True(
            bundle.Text.IndexOf("document.addEventListener", StringComparison.Ordinal) < bundle.Text.IndexOf("jqueryLoaded", StringComparison.Ordinal));
    }

    // Documents a System.Web behaviour migrations must know about: with optimizations on, a listed "lib.js" that
    // has a "lib.min.js" next to it is served from lib.min.js (BundleCollection.FileExtensionReplacementList).
    // ASP.NET Core serves the file that is listed. See README "migrating" and ADR 0008.
    [Fact]
    public void InReleaseMode_SystemWebServesTheMinFileNextToAListedFile()
    {
        HostResponse bundle = site.Host.Get("/bundles/lib");

        Assert.Equal(200, bundle.Status);
        Assert.Contains("\"min\"", bundle.Text);
        Assert.DoesNotContain("\"full\"", bundle.Text);
    }

    // #106: what System.Web serves for a BundleConfig {version} token, through DragonBundles' own Include calls.
    // ASP.NET Core's VersionPattern must match it (ADR 0009); the browser checks compare the two sites.
    [Fact]
    public void VersionToken_ServesEveryMatchingVersion_InFileNameOrder()
    {
        HostResponse bundle = site.Host.Get("/bundles/dragon");

        Assert.Equal(200, bundle.Status);
        int v1_10 = bundle.Text.IndexOf("\"1.10.0\"", StringComparison.Ordinal);
        int v1_9 = bundle.Text.IndexOf("\"1.9.0\"", StringComparison.Ordinal);
        int v2 = bundle.Text.IndexOf("\"2.0.0-beta1\"", StringComparison.Ordinal);
        Assert.True(v1_10 >= 0 && v1_9 > v1_10 && v2 > v1_9, $"unexpected files or order: {bundle.Text}");
    }

    [Theory]
    [InlineData("vsdoc")]
    [InlineData("intellisense")]
    [InlineData("dragon-ui")]
    public void VersionToken_SkipsFilesThatAreNotThatVersionedFile(string marker)
    {
        HostResponse bundle = site.Host.Get("/bundles/dragon");

        Assert.Equal(200, bundle.Status);
        Assert.DoesNotContain("\"" + marker + "\"", bundle.Text);
    }

    [Fact]
    public void VersionToken_WorksInAStyleBundle()
    {
        HostResponse bundle = site.Host.Get("/Content/theme");

        Assert.Equal(200, bundle.Status);
        Assert.Contains(".dragon-theme", bundle.Text);
    }

    // #123: a style bundle registered with RebaseUrls = false serves url()s exactly as written, as System.Web served a
    // file included without CssRewriteUrlTransform. Rebased, this one would read url(../Content/img/dragon.svg).
    [Fact]
    public void StyleBundle_WithRebaseUrlsOff_ServesUrlsAsWritten()
    {
        HostResponse bundle = site.Host.Get("/bundles/kept-urls");

        Assert.Equal(200, bundle.Status);
        Assert.Contains("url(../img/dragon.svg)", bundle.Text);
    }
}
