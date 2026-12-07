// Compiled into net48 too: sticks to APIs .NET Framework has.
namespace DragonBundles;

/// <summary>
/// Settings for one style bundle, passed to the <c>AddStyleBundle</c> overload that takes a configure callback. The
/// same type on ASP.NET Core and classic ASP.NET.
/// </summary>
public sealed class StyleBundleOptions
{
    /// <summary>
    /// Whether relative <c>url()</c>s are rewritten relative to the bundle's URL, so they point at the same files they
    /// did from the source stylesheet (ADR 0007). Default <see langword="true"/>.
    /// </summary>
    /// <remarks>
    /// Set it to <see langword="false"/> to serve every file's <c>url()</c>s exactly as written, as System.Web served a
    /// file included without <c>CssRewriteUrlTransform</c>. They then resolve against the bundle's folder, not the
    /// source file's, and in Development (per-file tags) against the source file's folder. See
    /// docs/decisions/0013-keep-css-urls.md.
    /// </remarks>
    public bool RebaseUrls { get; set; } = true;

    /// <summary>
    /// Source files whose <c>url()</c>s are served as written even though <see cref="RebaseUrls"/> is on: the files a
    /// <c>BundleConfig</c> included without <c>CssRewriteUrlTransform</c> when others in the same bundle had it.
    /// Written as in the file list (<c>~/Content/site.css</c> or <c>/Content/site.css</c>); a file a pattern matched is
    /// named by its own path. Matched without regard to case.
    /// </summary>
    public ICollection<string> KeepUrlsIn { get; } = new List<string>();

    /// <summary>A snapshot, taken at registration: whether a source file (root- or app-relative) gets its urls rebased.</summary>
    internal Func<string, bool> RebasesUrlsIn()
    {
        if (!RebaseUrls)
        {
            return _ => false;
        }

        HashSet<string> kept = new(KeepUrlsIn.Select(BundleAddress.ToRootRelative), StringComparer.OrdinalIgnoreCase);
        return file => !kept.Contains(BundleAddress.ToRootRelative(file));
    }
}
