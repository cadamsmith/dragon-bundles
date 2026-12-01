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

    [Fact]
    public void NoIntegrityValue_WithDataBundleOff_IsPlain()
    {
        // Development tags have no hash: with data-bundle off they must still be the plain System.Web format.
        BundlingOptions options = Options(integrity: true, dataBundle: false);

        Assert.Equal("<link href=\"/css/a.css\" rel=\"stylesheet\"/>", BundleTags.Link("/css/a.css", string.Empty, "site", options));
        Assert.Equal("<script src=\"/js/a.js\"></script>", BundleTags.Script("/js/a.js", string.Empty, "app", options));
    }
}
