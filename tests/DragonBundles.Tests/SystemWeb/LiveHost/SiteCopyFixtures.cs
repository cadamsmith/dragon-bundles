using System.Web.Hosting;
using Mvc5Site.Testing;

namespace DragonBundles.Tests.SystemWeb.LiveHost;

/// <summary>
/// Hosts a throwaway copy of samples/Mvc5Site, so a test can change its Web.config or edit its files without touching
/// the repo or the shared <see cref="LiveSiteFixture"/>. Each copy is its own ASP.NET application (own AppDomain).
/// </summary>
public abstract class SiteCopyFixture : IDisposable
{
    protected SiteCopyFixture(Func<string, string>? transformWebConfig = null)
    {
        SitePath = Path.Combine(Path.GetTempPath(), "dragon-bundles-site-" + Guid.NewGuid().ToString("N"));
        Copy(LiveSiteFixture.FindSite(), SitePath);

        if (transformWebConfig is not null)
        {
            string config = Path.Combine(SitePath, "Web.config");
            File.WriteAllText(config, transformWebConfig(File.ReadAllText(config)));
        }

        Host = (InProcessHost)ApplicationHost.CreateApplicationHost(typeof(InProcessHost), "/", SitePath);
        Home = Host.Get("/");
    }

    public string SitePath { get; }

    public InProcessHost Host { get; }

    public HostResponse Home { get; }

    static void Copy(string from, string to)
    {
        foreach (string dir in Directory.GetDirectories(from, "*", SearchOption.AllDirectories))
        {
            if (!dir.Contains(Path.DirectorySeparatorChar + "obj"))
            {
                Directory.CreateDirectory(dir.Replace(from, to));
            }
        }

        Directory.CreateDirectory(to);
        foreach (string file in Directory.GetFiles(from, "*", SearchOption.AllDirectories))
        {
            if (!file.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar))
            {
                File.Copy(file, file.Replace(from, to));
            }
        }
    }

    public void Dispose()
    {
        // The AppDomain may still hold files open; leave the temp copy for the OS to clean if deletion fails.
        try
        {
            Host.Shutdown();
            Directory.Delete(SitePath, recursive: true);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }

        GC.SuppressFinalize(this);
    }
}

/// <summary>The sample with <c>&lt;compilation debug="true"&gt;</c>: optimizations off, as in local development.</summary>
public sealed class DebugSiteFixture() : SiteCopyFixture(config => config.Replace("debug=\"false\"", "debug=\"true\""));

/// <summary>A release-mode copy whose source files the test may edit.</summary>
public sealed class EditableSiteFixture() : SiteCopyFixture();
