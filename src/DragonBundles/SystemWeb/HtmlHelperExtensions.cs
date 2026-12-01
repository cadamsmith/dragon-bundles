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
    /// <param name="name">The bundle name passed to <c>AddStyleBundle</c>.</param>
    public static IHtmlString StyleBundle(this HtmlHelper helper, string name) =>
        Render($"~/bundles/css/{name}", name, css: true);

    /// <summary>Renders the JavaScript bundle registered under <paramref name="name"/>.</summary>
    /// <param name="helper">The view's <c>Html</c> helper.</param>
    /// <param name="name">The bundle name passed to <c>AddScriptBundle</c>.</param>
    public static IHtmlString ScriptBundle(this HtmlHelper helper, string name) =>
        Render($"~/bundles/js/{name}", name, css: false);

    static IHtmlString Render(string virtualPath, string name, bool css)
    {
        Bundle bundle = BundleTable.Bundles.GetBundleFor(virtualPath);

        // When optimizations are off (debug), System.Web serves individual unbundled files, so there
        // is no single bundle to hash — fall back to the framework's per-file rendering with no SRI.
        // Mirrors the ASP.NET Core tag helpers' Development branch.
        if (bundle is null || !BundleTable.EnableOptimizations)
        {
            return css ? Styles.Render(virtualPath) : Scripts.Render(virtualPath);
        }

        string integrity = ComputeIntegrity(bundle, virtualPath);
        string url = (css ? Styles.Url(virtualPath) : Scripts.Url(virtualPath)).ToHtmlString();
        return new MvcHtmlString(css ? BuildLinkTag(url, integrity, name) : BuildScriptTag(url, integrity, name));
    }

    // Hashes the post-transform bundle content — the exact bytes the bundle handler serves, including
    // the JS sourceMappingURL comment — so the SRI hash matches what the browser downloads.
    static string ComputeIntegrity(Bundle bundle, string virtualPath)
    {
        BundleContext context = new(new HttpContextWrapper(HttpContext.Current), BundleTable.Bundles, virtualPath);
        BundleResponse response = bundle.GenerateBundleResponse(context);
        return SriHash.Compute(response.Content);
    }

    // Attribute shape matches the ASP.NET Core tag helpers for parity.
    internal static string BuildLinkTag(string url, string integrity, string name) =>
        $"<link rel=\"stylesheet\" href=\"{url}\" integrity=\"{integrity}\" crossorigin=\"anonymous\" data-bundle=\"{name}\" />";

    internal static string BuildScriptTag(string url, string integrity, string name) =>
        $"<script src=\"{url}\" integrity=\"{integrity}\" crossorigin=\"anonymous\" data-bundle=\"{name}\"></script>";
}
