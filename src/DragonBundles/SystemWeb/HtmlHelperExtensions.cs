using System.Runtime.CompilerServices;

namespace DragonBundles;

/// <summary>Extension methods for rendering DragonBundles in ASP.NET MVC Razor views.</summary>
/// <remarks>
/// Classic <c>this</c> extension methods on purpose, not a C# 14 <c>extension</c> block: MVC 5 compiles views at
/// runtime with an older C# compiler, and a static member of an extension block cannot be called on an instance
/// (<c>@Html.StyleBundle</c>) at all. See docs/decisions/0001-net48-public-api-uses-classic-extension-methods.md.
/// </remarks>
public static class HtmlHelperExtensions
{
    /// <summary>Renders the CSS bundle registered under <paramref name="name"/>.</summary>
    /// <param name="helper">The view's <c>Html</c> helper.</param>
    /// <param name="name">The bundle name (or path) passed to <c>AddStyleBundle</c>.</param>
    public static IHtmlString StyleBundle(this HtmlHelper helper, string name) =>
        Render(BundleCollectionExtensions.VirtualPath(name, css: true), name, css: true);

    /// <summary>Renders the JavaScript bundle registered under <paramref name="name"/>.</summary>
    /// <param name="helper">The view's <c>Html</c> helper.</param>
    /// <param name="name">The bundle name (or path) passed to <c>AddScriptBundle</c>.</param>
    public static IHtmlString ScriptBundle(this HtmlHelper helper, string name) =>
        Render(BundleCollectionExtensions.VirtualPath(name, css: false), name, css: false);

    static IHtmlString Render(string virtualPath, string name, bool css)
    {
        Bundle bundle = BundleTable.Bundles.GetBundleFor(virtualPath);
        BundlingOptions options = BundleCollectionExtensions.GetOptions(BundleTable.Bundles);

        // When optimizations are off (debug), System.Web serves individual unbundled files, so there
        // is no single bundle to hash — fall back to the framework's per-file rendering with no SRI.
        // With every optional attribute turned off, the framework's own tag is exactly what we want
        // too, and skipping the hash saves work (docs/decisions/0002-optional-tag-attributes.md).
        if (bundle is null || !BundleTable.EnableOptimizations || (!options.EmitIntegrity && !options.EmitDataBundle))
        {
            return css ? Styles.Render(virtualPath) : Scripts.Render(virtualPath);
        }

        // Styles.Url / Scripts.Url build the bundle (if it isn't cached yet) to compute ?v=, and cache the response;
        // resolve the URL first so the integrity below reads that same cached response.
        string url = (css ? Styles.Url(virtualPath) : Scripts.Url(virtualPath)).ToHtmlString();
        string integrity = options.EmitIntegrity ? ComputeIntegrity(bundle, virtualPath) : string.Empty;
        return new MvcHtmlString(css
            ? BundleTags.Link(url, integrity, name, options)
            : BundleTags.Script(url, integrity, name, options));
    }

    // SRI hash per cached response. A rebuilt bundle is a new BundleResponse instance, so it gets a new hash; the
    // old entry goes when the old response is collected.
    static readonly ConditionalWeakTable<BundleResponse, string> _integrity = new();

    // Hashes the post-transform bundle content — the exact bytes the bundle handler serves, including the JS
    // sourceMappingURL comment — so the SRI hash matches what the browser downloads.
    //
    // Reads the response System.Web.Optimization has cached (the same one its bundle handler serves) and only
    // builds and caches one when there is none. Bundle.GenerateBundleResponse alone never consults the cache, so
    // calling it on every render re-read, re-minified and re-mapped the bundle on every page view (#81,
    // docs/decisions/0004-net48-sri-from-the-cached-bundle-response.md).
    static string ComputeIntegrity(Bundle bundle, string virtualPath)
    {
        BundleContext context = new(new HttpContextWrapper(HttpContext.Current), BundleTable.Bundles, virtualPath);
        BundleResponse? response = bundle.CacheLookup(context);
        if (response is null)
        {
            response = bundle.GenerateBundleResponse(context);
            bundle.UpdateCache(context, response);
        }

        return _integrity.GetValue(response, r => SriHash.Compute(r.Content));
    }
}
