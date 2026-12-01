namespace DragonBundles.Tests.SystemWeb;

// Host-free coverage of the tags the net48 helpers render through BundleTags (compiled into both targets).
// Emitting them at render time needs BundleTable + HttpContext (a live host). The full option matrix is
// covered by BundleTagsTests on net8/net10; these pin the defaults on net48 itself.
public class HtmlHelperExtensionsTests
{
    [Fact]
    public void Link_ByDefault_EmitsStylesheetWithIntegrityCrossoriginAndDataBundle()
    {
        string tag = BundleTags.Link("/bundles/css/site?v=abc123", "sha384-ZZZ", "site", new BundlingOptions());

        Assert.Equal(
            "<link rel=\"stylesheet\" href=\"/bundles/css/site?v=abc123\" integrity=\"sha384-ZZZ\" crossorigin=\"anonymous\" data-bundle=\"site\" />",
            tag);
    }

    [Fact]
    public void Script_ByDefault_EmitsScriptWithIntegrityCrossoriginAndDataBundle()
    {
        string tag = BundleTags.Script("/bundles/js/app?v=abc123", "sha384-ZZZ", "app", new BundlingOptions());

        Assert.Equal(
            "<script src=\"/bundles/js/app?v=abc123\" integrity=\"sha384-ZZZ\" crossorigin=\"anonymous\" data-bundle=\"app\"></script>",
            tag);
    }

    [Fact]
    public void PlainTags_MatchSystemWebOptimizationDefaultTagFormats()
    {
        BundlingOptions plain = new() { EmitIntegrity = false, EmitDataBundle = false };

        Assert.Equal(
            string.Format(System.Globalization.CultureInfo.InvariantCulture, System.Web.Optimization.Styles.DefaultTagFormat, "/bundles/css/site?v=1"),
            BundleTags.Link("/bundles/css/site?v=1", "sha384-ZZZ", "site", plain));
        Assert.Equal(
            string.Format(System.Globalization.CultureInfo.InvariantCulture, System.Web.Optimization.Scripts.DefaultTagFormat, "/bundles/js/app?v=1"),
            BundleTags.Script("/bundles/js/app?v=1", "sha384-ZZZ", "app", plain));
    }
}
