using Mvc5Site.Testing;

namespace DragonBundles.Tests.SystemWeb.LiveHost;

// #149: what System.Web.Optimization 1.1.3 does where nothing else pins it, for tools that translate a BundleConfig
// into explicit file lists: the order a folder's files come in, and an Include of a file that does not exist. The
// probe bundles are plain System.Web bundles (samples/Mvc5Site/Probes/ProbeBundles.cs). The names in Probes/order sort
// differently by ordinal, ordinal case-insensitive and culture-sensitive comparison; x-vsdoc.js is on the ignore list.
[Collection(LiveSiteGroup.Name)]
public class FolderOrderTests(LiveSiteFixture site)
{
    const string _order = "~/Probes/order/";

    // Ordinal, case-insensitive: '-' (45) < '.' (46) < digits < letters < '_' (95).
    internal static readonly string[] ByName =
        ["a-b.js", "a.b.js", "a10.js", "A2.js", "a9.js", "ab.js", "a_b.js", "B.js", "jquery-x.js"];

    internal static string[] Files(params string[] names) => [.. names.Select(n => _order + n)];

    /// <summary>The files, failing with the whole message when System.Web threw instead (xUnit cuts collections short).</summary>
    internal static string[] Resolved(InProcessHost host, string name)
    {
        string[] files = host.ResolvedFilesOrError(name);
        if (files.Length == 1 && !files[0].StartsWith("~/", StringComparison.Ordinal))
        {
            Assert.Fail($"{name}: {files[0]}");
        }

        return files;
    }

    internal static string[] JQueryFirst => Files(["jquery-x.js", .. ByName.Where(n => n != "jquery-x.js")]);

    [Fact]
    public void AStarPattern_ListsTheFolderByName_ThenTheFileSetsMoveJQueryFirst()
    {
        site.Host.Get("/");

        Assert.Equal(JQueryFirst, Resolved(site.Host, "~/probes/wildcard"));
    }

    [Fact]
    public void IncludeDirectory_ListsTheFolderAsAStarPatternDoes()
    {
        site.Host.Get("/");

        Assert.Equal(JQueryFirst, Resolved(site.Host, "~/probes/directory"));
    }

    [Fact]
    public void IncludeDirectory_WithSubdirectories_AddsTheirFiles()
    {
        site.Host.Get("/");

        Assert.Equal([.. JQueryFirst, _order + "sub/c.js"], Resolved(site.Host, "~/probes/directory-deep"));
    }

    [Fact]
    public void AnIdentityOrderer_ServesTheFolderListingAsItIs()
    {
        site.Host.Get("/");

        Assert.Equal(Files(ByName), Resolved(site.Host, "~/probes/listed-directory"));
    }

    // #106, ADR 0019: a folder's own files, then each subfolder by name (ordinal, case-insensitive) with its own
    // subfolders before the next. a-y sorts before a_x ('-' < '_'), and B after both, whatever the case.
    internal static readonly string[] Deep =
        ["~/Probes/deep/z.js", "~/Probes/deep/a-y/y.js", "~/Probes/deep/a-y/n/n.js", "~/Probes/deep/a_x/x.js", "~/Probes/deep/B/b.js"];

    [Fact]
    public void IncludeDirectory_WithSubdirectories_ListsEachFolderBeforeTheNext()
    {
        site.Host.Get("/");

        Assert.Equal(Deep, Resolved(site.Host, "~/probes/deep"));
    }

    [Fact]
    public void ARecursivePattern_ServesWhatIncludeDirectoryServes()
    {
        site.Host.Get("/");

        Assert.Null(site.Host.ProbeThrown("~/probes/deep-js"));
        Assert.Equal(Resolved(site.Host, "~/probes/deep"), Resolved(site.Host, "~/probes/deep-js"));
    }

    // IncludeDirectory takes no item transform: the pattern is one Include per folder, so a subfolder's url()s are
    // still rebased.
    [Fact]
    public void ARecursiveStylePattern_RebasesEachFilesUrls()
    {
        site.Host.Get("/");

        Assert.Null(site.Host.ProbeThrown("~/probes/deep-css"));
        Assert.Equal(["~/Probes/deep/z.css", "~/Probes/deep/a-y/y.css"], Resolved(site.Host, "~/probes/deep-css"));

        HostResponse bundle = site.Host.Get("/probes/deep-css");

        Assert.Equal(200, bundle.Status);
        Assert.Contains("deep/a-y/y.png)", bundle.Text);
        Assert.DoesNotContain("url(y.png)", bundle.Text);
    }

    [Theory]
    [InlineData("~/probes/missing", new[] { _order + "ab.js" })]
    [InlineData("~/probes/missing-version", new string[0])]
    public void AnIncludeOfNoFile_IsSkipped(string name, string[] files)
    {
        site.Host.Get("/");

        Assert.Null(site.Host.ProbeThrown(name));
        Assert.Equal(files, Resolved(site.Host, name));
    }
}

/// <summary>The sample with <c>FileSetOrderList</c> cleared before the probes register, as some BundleConfigs do.</summary>
public sealed class FileSetsClearedSiteFixture() : SiteCopyFixture(config => config.Replace(
    "<add key=\"webpages:Enabled\" value=\"false\" />",
    "<add key=\"webpages:Enabled\" value=\"false\" />\n    <add key=\"probes:clearFileSets\" value=\"true\" />"));

// #149: a BundleConfig that clears FileSetOrderList ("we will handle our own ordering").
public class FileSetsClearedTests(FileSetsClearedSiteFixture site) : IClassFixture<FileSetsClearedSiteFixture>
{
    [Theory]
    [InlineData("~/probes/wildcard")]
    [InlineData("~/probes/directory")]
    public void WithTheFileSetsCleared_AFolderIsServedAsListed(string name)
    {
        Assert.Equal(FolderOrderTests.Files(FolderOrderTests.ByName), FolderOrderTests.Resolved(site.Host, name));
    }
}
