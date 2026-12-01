using Mvc5Site.Testing;

namespace DragonBundles.Tests.SystemWeb.LiveHost;

// #55: with <compilation debug="true"> (optimizations off), the helpers fall back to System.Web's per-file tags:
// each source file individually, unminified, no SRI, as Styles.Render / Scripts.Render do.
public class DebugModeTests(DebugSiteFixture site) : IClassFixture<DebugSiteFixture>
{
    [Fact]
    public void Page_RendersOneTagPerSourceFile_WithoutIntegrity()
    {
        string html = site.Home.Text;

        Assert.Equal(200, site.Home.Status);
        Assert.Contains("<link href=\"/Content/css/base.css\" rel=\"stylesheet\"/>", html);
        Assert.Contains("<link href=\"/Content/css/layout.css\" rel=\"stylesheet\"/>", html);
        Assert.Contains("<script src=\"/Scripts/utils.js\"></script>", html);
        Assert.Contains("<script src=\"/Scripts/app.js\"></script>", html);
        Assert.DoesNotContain("integrity=", html);
        Assert.DoesNotContain("/bundles/css/site?v=", html);
    }

    [Fact]
    public void SourceFiles_AreServedAsWritten()
    {
        HostResponse css = site.Host.Get("/Content/css/layout.css");

        Assert.Equal(200, css.Status);
        Assert.Contains("url(../img/dragon.svg)", css.Text);
    }
}
