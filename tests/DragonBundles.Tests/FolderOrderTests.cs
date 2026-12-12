using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.FileProviders;
using NSubstitute;

namespace DragonBundles.Tests;

// #106: a pattern serves a folder's files in the order System.Web served them (ADR 0018, ADR 0019), read from the same
// probe folders samples/Mvc5Site's live-host tests measure System.Web on (SystemWeb/LiveHost/FolderOrderTests). ASP.NET
// Core has no file sets, so a folder comes as System.Web lists it with FileSetOrderList cleared.
public class FolderOrderTests
{
    static string Mvc5Site()
    {
        DirectoryInfo? dir = new(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "DragonBundles.slnx")))
        {
            dir = dir.Parent;
        }

        return Path.Combine(dir!.FullName, "samples", "Mvc5Site");
    }

    static ScriptBundleProvider MakeProvider(string root)
    {
        IWebHostEnvironment env = Substitute.For<IWebHostEnvironment>();
        env.EnvironmentName.Returns(Environments.Development);
        env.WebRootPath.Returns(root);
        env.WebRootFileProvider.Returns(new NullFileProvider());
        return new ScriptBundleProvider(env, new BundlingOptions());
    }

    [Fact]
    public void AStarPattern_ListsTheFolderAsSystemWebDoes()
    {
        ScriptBundleProvider provider = MakeProvider(Mvc5Site());

        provider.Add("~/probes/wildcard", "~/Probes/order/*.js");

        // Ordinal, case-insensitive, and without x-vsdoc.js, which System.Web ignores.
        Assert.Equal(
            ["a-b.js", "a.b.js", "a10.js", "A2.js", "a9.js", "ab.js", "a_b.js", "B.js", "jquery-x.js"],
            provider.FindFiles("~/probes/wildcard")!.Select(f => f["~/Probes/order/".Length..]));
    }

    [Fact]
    public void ARecursivePattern_ListsEachFolderAsIncludeDirectoryDoes()
    {
        ScriptBundleProvider provider = MakeProvider(Mvc5Site());

        provider.Add("~/probes/deep", "~/Probes/deep/**/*.js");

        Assert.Equal(
            ["~/Probes/deep/z.js", "~/Probes/deep/a-y/y.js", "~/Probes/deep/a-y/n/n.js", "~/Probes/deep/a_x/x.js", "~/Probes/deep/B/b.js"],
            provider.FindFiles("~/probes/deep"));
    }

    [Fact]
    public void ARecursivePattern_OverOneLevel_AddsTheSubfolderAfterTheFolder()
    {
        ScriptBundleProvider provider = MakeProvider(Mvc5Site());

        provider.Add("~/probes/directory-deep", "~/Probes/order/**/*.js");

        Assert.Equal("~/Probes/order/sub/c.js", provider.FindFiles("~/probes/directory-deep")![^1]);
        Assert.Equal(10, provider.FindFiles("~/probes/directory-deep")!.Count);
    }

    [Theory]
    [InlineData("a.js", "sub/a.js", -1)]
    [InlineData("z.js", "a/a.js", -1)]
    [InlineData("a-y/n/n.js", "a_x/x.js", -1)]
    [InlineData("B/b.js", "a_x/x.js", 1)]
    [InlineData("A2.js", "a10.js", 1)]
    public void TheComparer_PutsAFoldersFilesFirst_ThenSubfoldersByName(string x, string y, int sign)
    {
        Assert.Equal(sign, Math.Sign(FolderOrder.Comparer.Compare(x, y)));
        Assert.Equal(-sign, Math.Sign(FolderOrder.Comparer.Compare(y, x)));
    }
}
