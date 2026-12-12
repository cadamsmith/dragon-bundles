namespace DragonBundles.Tests;

public class BundleTagsTests
{
    const string _css = "/bundles/css/site.min.css?v=1";
    const string _js = "/bundles/js/app.min.js?v=1";
    const string _sri = "sha384-ZZZ";

    static BundlingOptions Options(bool integrity, bool dataBundle) =>
        new() { EmitIntegrity = integrity, EmitDataBundle = dataBundle };

    [Theory]
    [InlineData(true, true, "<link rel=\"stylesheet\" href=\"" + _css + "\" integrity=\"" + _sri + "\" crossorigin=\"anonymous\" data-bundle=\"site\" />")]
    [InlineData(false, true, "<link rel=\"stylesheet\" href=\"" + _css + "\" data-bundle=\"site\" />")]
    [InlineData(true, false, "<link rel=\"stylesheet\" href=\"" + _css + "\" integrity=\"" + _sri + "\" crossorigin=\"anonymous\" />")]
    [InlineData(false, false, "<link href=\"" + _css + "\" rel=\"stylesheet\"/>")]
    public void Link_HonoursOptions(bool integrity, bool dataBundle, string expected) =>
        Assert.Equal(expected, BundleTags.Link(_css, _sri, "site", Options(integrity, dataBundle)));

    [Theory]
    [InlineData(true, true, "<script src=\"" + _js + "\" integrity=\"" + _sri + "\" crossorigin=\"anonymous\" data-bundle=\"app\"></script>")]
    [InlineData(false, true, "<script src=\"" + _js + "\" data-bundle=\"app\"></script>")]
    [InlineData(true, false, "<script src=\"" + _js + "\" integrity=\"" + _sri + "\" crossorigin=\"anonymous\"></script>")]
    [InlineData(false, false, "<script src=\"" + _js + "\"></script>")]
    public void Script_HonoursOptions(bool integrity, bool dataBundle, string expected) =>
        Assert.Equal(expected, BundleTags.Script(_js, _sri, "app", Options(integrity, dataBundle)));

    // #139, ADR 0021: with no optional attribute, byte for byte what System.Web.Optimization 1.1.3's Scripts.Render
    // wrote for a CDN bundle with a fallback expression (its format string, read from the assembly by Quelvo ADR 0111).
    [Fact]
    public void CdnScript_WithNoOptionalAttributes_IsSystemWebsMarkup()
    {
        (string cdn, string? fallback) = BundleTags.CdnScript("https://cdn.example/jquery.min.js", "sha384-CDN", "window.jQuery",
            "/bundles/jquery?v=1", _sri, "~/bundles/jquery", Options(integrity: false, dataBundle: false));

        Assert.Equal("<script src=\"https://cdn.example/jquery.min.js\"></script>", cdn);
        Assert.Equal("<script>(window.jQuery)||document.write('<script src=\"/bundles/jquery?v=1\"><\\/script>');</script>", fallback);
    }

    [Fact]
    public void CdnScript_WithTheOptionalAttributes_PutsEachHashOnItsOwnTag()
    {
        (string cdn, string? fallback) = BundleTags.CdnScript("https://cdn.example/jquery.min.js", "sha384-CDN", "window.jQuery",
            "/bundles/jquery?v=1", _sri, "jq", Options(integrity: true, dataBundle: true));

        Assert.Equal("<script src=\"https://cdn.example/jquery.min.js\" integrity=\"sha384-CDN\" crossorigin=\"anonymous\" data-bundle=\"jq\"></script>", cdn);
        Assert.Equal(
            "<script>(window.jQuery)||document.write('<script src=\"/bundles/jquery?v=1\" integrity=\"" + _sri + "\" crossorigin=\"anonymous\" data-bundle=\"jq\"><\\/script>');</script>",
            fallback);
    }

    [Fact]
    public void CdnScript_WithoutACdnHash_HasNoIntegrityOnTheCdnTag()
    {
        (string cdn, _) = BundleTags.CdnScript("https://cdn.example/x.js", string.Empty, "window.X", "/b?v=1", _sri, "x",
            Options(integrity: true, dataBundle: false));

        Assert.Equal("<script src=\"https://cdn.example/x.js\"></script>", cdn);
    }

    [Fact]
    public void CdnScript_WithoutAFallbackExpression_IsTheCdnTagAlone()
    {
        (_, string? fallback) = BundleTags.CdnScript("https://cdn.example/x.js", string.Empty, string.Empty, "/b?v=1", _sri, "x",
            Options(integrity: true, dataBundle: true));

        Assert.Null(fallback);
    }

    [Fact]
    public void CdnScript_EscapesTheLocalTagForItsScriptString()
    {
        (_, string? fallback) = BundleTags.CdnScript("https://cdn.example/x.js", string.Empty, "window.X", "/b?v=1", string.Empty,
            "it's", Options(integrity: false, dataBundle: true));

        Assert.Equal("<script>(window.X)||document.write('<script src=\"/b?v=1\" data-bundle=\"it\\'s\"><\\/script>');</script>", fallback);
    }

    [Fact]
    public void NoIntegrityValue_WithDataBundleOff_IsPlain()
    {
        // Development tags have no hash: with data-bundle off they must still be the plain System.Web format.
        BundlingOptions options = Options(integrity: true, dataBundle: false);

        Assert.Equal("<link href=\"/css/a.css\" rel=\"stylesheet\"/>", BundleTags.Link("/css/a.css", string.Empty, "site", options));
        Assert.Equal("<script src=\"/js/a.js\"></script>", BundleTags.Script("/js/a.js", string.Empty, "app", options));
    }
}
