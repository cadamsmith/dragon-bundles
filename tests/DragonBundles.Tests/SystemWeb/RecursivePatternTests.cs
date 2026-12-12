using System.Web.Optimization;

namespace DragonBundles.Tests.SystemWeb;

// #106, ADR 0019: what a "folder/**/file-pattern" registration refuses. What it serves is measured on the live host
// (LiveHost/FolderOrderTests), where System.Web has the site's files.
public class RecursivePatternTests
{
    [Theory]
    [InlineData("~/Scripts/**/sub/*.js")]
    [InlineData("~/Scripts/*/**/*.js")]
    [InlineData("~/Scripts/**/a?.js")]
    public void APatternIncludeDirectoryCantTake_Throws(string pattern)
    {
        ArgumentException thrown = Assert.Throws<ArgumentException>(() => new BundleCollection().AddScriptBundle("app", pattern));

        Assert.Contains("then /**/, then a file name pattern", thrown.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void OutsideASite_ThereAreNoFilesToResolveItFrom()
    {
        Assert.Throws<InvalidOperationException>(() => new BundleCollection().AddStyleBundle("site", "~/Content/**/*.css"));
    }

    [Theory]
    [InlineData("~/Scripts/**/*.js", true)]
    [InlineData("~/Scripts/*.js", false)]
    [InlineData("~/Scripts/app.js", false)]
    public void OnlyAStarStarFolder_IsRecursive(string pattern, bool recursive)
    {
        Assert.Equal(recursive, RecursivePattern.IsRecursive(pattern));
    }
}
