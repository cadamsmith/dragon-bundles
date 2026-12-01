namespace DragonBundles;

/// <summary>
/// Item transform for style bundles: rewrites each file's relative <c>url()</c>s relative to the bundle's URL with the
/// shared <see cref="CssUrlRebaser"/>, as ASP.NET Core does. Replaces System.Web's <c>CssRewriteUrlTransform</c>,
/// which writes root-absolute URLs that miss an IIS virtual directory (ADR 0007).
/// </summary>
sealed class RebaseCssUrlTransform(string bundleVirtualPath) : IItemTransform
{
    readonly string _bundleUrl = BundleAddress.ToRootRelative(bundleVirtualPath);

    public string Process(string includedVirtualPath, string input) =>
        CssUrlRebaser.Rebase(input, BundleAddress.ToRootRelative(includedVirtualPath), _bundleUrl);
}
