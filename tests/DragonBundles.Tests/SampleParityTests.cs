namespace DragonBundles.Tests;

// samples/CoreSite is the "after" of samples/Mvc5Site (docs/migration-walkthrough.md): its wwwroot must hold the
// same Content/ and Scripts/ files, byte for byte, or the browser checks would compare different sites.
public class SampleParityTests
{
    static string Samples()
    {
        DirectoryInfo? dir = new(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "DragonBundles.slnx")))
        {
            dir = dir.Parent;
        }

        return Path.Combine(dir!.FullName, "samples");
    }

    public static TheoryData<string> CoreSiteFiles()
    {
        string wwwroot = Path.Combine(Samples(), "CoreSite", "wwwroot");
        TheoryData<string> files = [];
        foreach (string file in Directory.GetFiles(wwwroot, "*", SearchOption.AllDirectories))
        {
            files.Add(Path.GetRelativePath(wwwroot, file).Replace('\\', '/'));
        }

        return files;
    }

    [Theory]
    [MemberData(nameof(CoreSiteFiles))]
    public void CoreSiteFile_MatchesTheMvc5SiteFile(string relativePath)
    {
        string core = Path.Combine(Samples(), "CoreSite", "wwwroot", relativePath);
        string mvc = Path.Combine(Samples(), "Mvc5Site", relativePath);

        Assert.True(File.Exists(mvc), $"samples/Mvc5Site/{relativePath} is missing");
        Assert.Equal(File.ReadAllBytes(mvc), File.ReadAllBytes(core));
    }
}
