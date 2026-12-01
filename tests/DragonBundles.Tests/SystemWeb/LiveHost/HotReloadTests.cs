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
}
