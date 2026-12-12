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

        // A CDN copy, with optimizations on, as System.Web rendered one (#139, ADR 0021). In debug, the local files.
        if (!css && bundle is not null && BundleTable.EnableOptimizations
            && (options.UseCdn || BundleTable.Bundles.UseCdn)
            && BundleCollectionExtensions.GetCdn(bundle) is { CdnPath: { Length: > 0 } cdnPath } cdn)
        {
            string localUrl = Scripts.Url(virtualPath).ToHtmlString();
            string localIntegrity = options.EmitIntegrity ? ComputeIntegrity(bundle, virtualPath) : string.Empty;
            (string cdnTag, string? fallback) = BundleTags.CdnScript(cdnPath, cdn.CdnIntegrity ?? string.Empty,
                cdn.CdnFallbackExpression ?? string.Empty, localUrl, localIntegrity, name, options);
            return new MvcHtmlString(fallback is null ? cdnTag : cdnTag + Environment.NewLine + fallback);
        }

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
    // From the cached response the bundle handler serves (ADR 0004).
    static string ComputeIntegrity(Bundle bundle, string virtualPath)
    {
        BundleResponse response = CachedBundleResponse.Get(bundle, BundleTable.Bundles, virtualPath, HttpContext.Current);
        return _integrity.GetValue(response, r => SriHash.Compute(r.Content));
    }
}
