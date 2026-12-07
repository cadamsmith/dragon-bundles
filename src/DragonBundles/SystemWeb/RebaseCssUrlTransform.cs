namespace DragonBundles;

/// <summary>
/// Item transform for style bundles: rewrites each file's relative <c>url()</c>s relative to the bundle's URL with the
/// shared <see cref="CssUrlRebaser"/>, as ASP.NET Core does. Replaces System.Web's <c>CssRewriteUrlTransform</c>,
/// which writes root-absolute URLs that miss an IIS virtual directory (ADR 0007). A file the bundle keeps as written
/// (<see cref="StyleBundleOptions"/>, ADR 0013) passes through unchanged.
/// </summary>
sealed class RebaseCssUrlTransform(string bundleVirtualPath, Func<string, bool> rebasesUrlsIn) : IItemTransform
{
    readonly string _bundleUrl = BundleAddress.ToRootRelative(bundleVirtualPath);

    public RebaseCssUrlTransform(string bundleVirtualPath) : this(bundleVirtualPath, _ => true)
    {
    }

    public string Process(string includedVirtualPath, string input) =>
        rebasesUrlsIn(includedVirtualPath)
            ? CssUrlRebaser.Rebase(input, BundleAddress.ToRootRelative(includedVirtualPath), _bundleUrl)
            : input;
}
