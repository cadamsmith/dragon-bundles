using System.Web.Hosting;
using Mvc5Site.Testing;

namespace DragonBundles.Tests.SystemWeb.LiveHost;

/// <summary>
/// Starts samples/Mvc5Site once per test run on the real System.Web pipeline, in its own AppDomain, with no IIS.
/// Windows only, like every net48 test. See docs/testing.md.
/// </summary>
public sealed class LiveSiteFixture
{
    public LiveSiteFixture()
    {
        string sitePath = FindSite();
        Host = (InProcessHost)ApplicationHost.CreateApplicationHost(typeof(InProcessHost), "/", sitePath);

        // The first request starts the application (Application_Start registers the bundles).
        Home = Host.Get("/");
    }

    public InProcessHost Host { get; }

    /// <summary>The first response for "/", captured while the application started.</summary>
    public HostResponse Home { get; }

    internal static string FindSite()
    {
        DirectoryInfo? dir = new(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "DragonBundles.slnx")))
        {
            dir = dir.Parent;
        }

        if (dir is null)
        {
            throw new InvalidOperationException("Could not find the repository root (DragonBundles.slnx) above " + AppContext.BaseDirectory);
        }

        string site = Path.Combine(dir.FullName, "samples", "Mvc5Site");
        if (!File.Exists(Path.Combine(site, "bin", "Mvc5Site.dll")))
        {
            throw new InvalidOperationException("samples/Mvc5Site is not built: run 'dotnet build' first.");
        }

        return site;
    }
}

[CollectionDefinition(Name)]
public sealed class LiveSiteGroup : ICollectionFixture<LiveSiteFixture>
{
    public const string Name = "live System.Web site";
}
