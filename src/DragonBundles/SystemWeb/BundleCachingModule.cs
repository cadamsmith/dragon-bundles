using System.ComponentModel;

[assembly: PreApplicationStartMethod(typeof(DragonBundles.PreApplicationStartCode), nameof(DragonBundles.PreApplicationStartCode.Start))]

namespace DragonBundles;

/// <summary>Runs before a classic ASP.NET app starts. Not meant to be called: ASP.NET calls it, because DragonBundles is
/// in the app's <c>bin</c>.</summary>
/// <remarks>Public because ASP.NET requires it of a <see cref="PreApplicationStartMethodAttribute"/> type, as with
/// System.Web.Mvc's <c>PreApplicationStartCode</c> (ADR 0016).</remarks>
[EditorBrowsable(EditorBrowsableState.Never)]
public static class PreApplicationStartCode
{
    /// <summary>Registers the module that sets how bundle responses are cached (#144). Modules can only be added before
    /// the app starts.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public static void Start() => HttpApplication.RegisterModule(typeof(BundleCachingModule));
}

/// <summary>
/// Adjusts the caching System.Web.Optimization sets on a DragonBundles bundle response (#144): never kept by the server,
/// and revalidated by every cache when requested without <c>?v=</c>. See
/// docs/decisions/0016-net48-bundle-responses-are-not-cached-by-the-server.md.
/// </summary>
sealed class BundleCachingModule : IHttpModule
{
    public void Init(HttpApplication application) =>
        application.PostRequestHandlerExecute += (sender, _) =>
        {
            HttpContext context = ((HttpApplication)sender).Context;
            Bundle? bundle = BundleTable.Bundles.Count == 0
                ? null
                : BundleTable.Bundles.GetBundleFor(context.Request.AppRelativeCurrentExecutionFilePath);
            Apply(bundle, context.Request.QueryString["v"], new HttpCachePolicyWrapper(context.Response.Cache));
        };

    public void Dispose()
    {
    }

    internal static void Apply(Bundle? bundle, string? version, HttpCachePolicyBase cache)
    {
        if (bundle is null || !IsDragonBundle(bundle))
        {
            return;
        }

        // System.Web sends a bundle as public, varied by User-Agent, which lets ASP.NET's output cache keep it per
        // User-Agent under its path. A response kept from a request without ?v= was then replayed at every ?v=, also
        // after a source edit: the page named the new build and the browser got the old one, so SRI blocked it.
        cache.SetNoServerCaching();

        // The URL without ?v= serves whatever the current build is, so a browser or CDN must not keep it either (on
        // ASP.NET Core it is no-cache too). A stale ?v= is already sent no-cache by System.Web.
        if (string.IsNullOrEmpty(version))
        {
            cache.SetCacheability(HttpCacheability.NoCache);
        }
    }

    // Only bundles DragonBundles registered: a bundle the app built itself keeps System.Web's behaviour.
    static bool IsDragonBundle(Bundle bundle) =>
        bundle.Transforms.Any(t => t is NUglifyStyleTransform or NUglifyScriptTransform);
}
