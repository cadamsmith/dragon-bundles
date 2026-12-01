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
}
