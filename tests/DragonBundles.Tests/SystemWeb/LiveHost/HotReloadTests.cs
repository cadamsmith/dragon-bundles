using System.Diagnostics;
using System.Text.RegularExpressions;

namespace DragonBundles.Tests.SystemWeb.LiveHost;

// #55: on classic ASP.NET, a changed source file invalidates the cached bundle (System.Web's file dependencies), so
// the next page gets a new ?v= and an integrity that matches the new bytes. No restart.
public class HotReloadTests(EditableSiteFixture site) : IClassFixture<EditableSiteFixture>
{
    static readonly Regex _app = new("<script src=\"(?<url>/bundles/js/app\\?v=[^\"]+)\" integrity=\"(?<sri>sha384-[^\"]+)\"");

    [Fact]
    public async Task EditingASourceFile_RebuildsTheBundle_WithAMatchingIntegrity()
    {
        Match before = _app.Match(site.Home.Text);
        Assert.True(before.Success);

        File.WriteAllText(Path.Combine(site.SitePath, "Scripts", "app.js"), "window.reloaded = 'yes, after an edit';\n");

        Match after = before;
        Stopwatch sw = Stopwatch.StartNew();
        while (sw.Elapsed < TimeSpan.FromSeconds(20) && after.Groups["url"].Value == before.Groups["url"].Value)
        {
            await Task.Delay(200);
            after = _app.Match(site.Host.Get("/").Text);
        }

        Assert.NotEqual(before.Groups["url"].Value, after.Groups["url"].Value);
        Mvc5Site.Testing.HostResponse bundle = site.Host.Get(after.Groups["url"].Value);
        Assert.Contains("after an edit", bundle.Text);
        Assert.Equal(after.Groups["sri"].Value, SriHash.Compute(bundle.Body));
    }

    static readonly Regex _theme = new("<link rel=\"stylesheet\" href=\"(?<url>/Content/theme\\?v=[^\"]+)\" integrity=\"(?<sri>sha384-[^\"]+)\"");

    // #144: a response System.Web sent for the bundle without ?v= was kept by ASP.NET's output cache and replayed at
    // the new ?v= after an edit, so the bytes no longer matched the page's integrity.
    [Fact]
    public async Task ARequestWithoutAVersion_DoesNotPinTheOldBuild()
    {
        Match before = _theme.Match(site.Home.Text);
        Assert.True(before.Success);
        Assert.Equal(200, site.Host.Get("/Content/theme").Status);

        File.AppendAllText(Path.Combine(site.SitePath, "Content", "css", "theme-1.2.0.css"), "\n.after-an-edit { color: red; }\n");

        Match after = before;
        Stopwatch sw = Stopwatch.StartNew();
        while (sw.Elapsed < TimeSpan.FromSeconds(20) && after.Groups["url"].Value == before.Groups["url"].Value)
        {
            await Task.Delay(200);
            after = _theme.Match(site.Host.Get("/").Text);
        }

        Assert.NotEqual(before.Groups["url"].Value, after.Groups["url"].Value);
        Mvc5Site.Testing.HostResponse bundle = site.Host.Get(after.Groups["url"].Value);
        Assert.Contains("after-an-edit", bundle.Text);
        Assert.Equal(after.Groups["sri"].Value, SriHash.Compute(bundle.Body));
    }

    static readonly Regex _dragon = new("src=\"(?<url>/bundles/dragon\\?v=[^\"]+)\" integrity=\"(?<sri>sha384-[^\"]+)\"");
    static readonly Regex _styles = new("href=\"(?<url>/Content/styles\\?v=[^\"]+)\" integrity=\"(?<sri>sha384-[^\"]+)\"");

    // ADR 0023: a file NUglify can't parse is served as written, after a comment, and the bundle's other files are minified.
    [Fact]
    public async Task ASyntaxError_ServesTheFileUnminified_WithAComment()
    {
        const string js = "function broken( { return 1 + ; }";
        const string css = ".odd { color: red; margin: ; }";
        File.WriteAllText(Path.Combine(site.SitePath, "Scripts", "dragon-1.9.0.js"), js);
        File.AppendAllText(Path.Combine(site.SitePath, "Content", "css", "base.css"), "\n" + css);

        await AssertServed(_dragon, js);
        await AssertServed(_styles, css);
    }

    async Task AssertServed(Regex tag, string source)
    {
        Mvc5Site.Testing.HostResponse? bundle = null;
        Match match = Match.Empty;
        Stopwatch sw = Stopwatch.StartNew();
        while (sw.Elapsed < TimeSpan.FromSeconds(20) && bundle?.Text.Contains(source) != true)
        {
            await Task.Delay(200);
            match = tag.Match(site.Host.Get("/").Text);
            Assert.True(match.Success);
            bundle = site.Host.Get(match.Groups["url"].Value);
        }

        Assert.Contains(source, bundle!.Text);
        Assert.Contains("/* DragonBundles: /", bundle.Text);
        Assert.Equal(match.Groups["sri"].Value, SriHash.Compute(bundle.Body));
    }
}
