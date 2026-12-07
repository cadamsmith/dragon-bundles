namespace DragonBundles.Tests.SystemWeb;

// The net48 style-bundle item transform: url()s relative to the bundle's URL, so they resolve under an IIS virtual
// directory too (System.Web's CssRewriteUrlTransform wrote root-absolute ones that didn't). ADR 0007.
public class RebaseCssUrlTransformTests
{
    [Theory]
    [InlineData("~/bundles/css/site", "url(../img/dragon.svg)", "url(../../Content/img/dragon.svg)")]
    [InlineData("~/Content/styles", "url(../img/dragon.svg)", "url(img/dragon.svg)")]
    [InlineData("~/bundles/styles", "url('../img/dragon.svg')", "url('../Content/img/dragon.svg')")]
    [InlineData("~/bundles/css/site", "url(/img/root.png)", "url(/img/root.png)")]
    [InlineData("~/bundles/css/site", "url(https://cdn.example.com/x.png)", "url(https://cdn.example.com/x.png)")]
    [InlineData("~/bundles/css/site", "url(data:image/png;base64,AAAA)", "url(data:image/png;base64,AAAA)")]
    public void Process_RewritesRelativeToTheBundle(string bundlePath, string input, string expected)
    {
        RebaseCssUrlTransform transform = new(bundlePath);

        Assert.Equal(expected, transform.Process("~/Content/css/layout.css", input));
    }

    // #123: a file the bundle keeps as written (StyleBundleOptions) passes through, as without CssRewriteUrlTransform.
    [Theory]
    [InlineData("~/Content/css/layout.css", "url(../img/dragon.svg)")]
    [InlineData("~/Content/css/base.css", "url(../../Content/img/dragon.svg)")]
    public void Process_KeepsTheUrlsOfAKeptFile(string file, string expected)
    {
        StyleBundleOptions options = new();
        options.KeepUrlsIn.Add("~/content/css/LAYOUT.css");
        RebaseCssUrlTransform transform = new("~/bundles/css/site", options.RebasesUrlsIn());

        Assert.Equal(expected, transform.Process(file, "url(../img/dragon.svg)"));
    }

    [Fact]
    public void Process_WithRebaseUrlsOff_KeepsEveryUrl()
    {
        RebaseCssUrlTransform transform = new("~/bundles/css/site", new StyleBundleOptions { RebaseUrls = false }.RebasesUrlsIn());

        Assert.Equal("url(../img/dragon.svg)", transform.Process("~/Content/css/layout.css", "url(../img/dragon.svg)"));
    }
}
