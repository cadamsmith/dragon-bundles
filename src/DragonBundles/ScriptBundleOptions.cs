// Compiled into net48 too: sticks to APIs .NET Framework has.
namespace DragonBundles;

/// <summary>
/// Settings for one script bundle, passed to the <c>AddScriptBundle</c> overload that takes a configure callback. The
/// same type on ASP.NET Core and classic ASP.NET.
/// </summary>
public sealed class ScriptBundleOptions
{
    /// <summary>
    /// A copy of the bundle on a CDN, as System.Web.Optimization's <c>new ScriptBundle(path, cdnPath)</c> named it.
    /// Outside Development (with optimizations on, on classic ASP.NET), and only when <see cref="BundlingOptions.UseCdn"/>
    /// is on, the page loads it in place of the local bundle. Default <see langword="null"/>: none.
    /// </summary>
    public string? CdnPath { get; set; }

    /// <summary>
    /// A script expression that is falsy when the CDN copy did not load, such as <c>window.jQuery</c>: the page then
    /// writes a tag for the local bundle, as System.Web's <c>CdnFallbackExpression</c> did. Needs
    /// <see cref="CdnPath"/>. Default <see langword="null"/>: no fallback.
    /// </summary>
    public string? CdnFallbackExpression { get; set; }

    /// <summary>
    /// The SRI hash of the CDN copy (<c>sha384-...</c>), as the CDN publishes it. When set, and
    /// <see cref="BundlingOptions.EmitIntegrity"/> is on, the CDN tag carries it with <c>crossorigin="anonymous"</c>:
    /// the browser then refuses a CDN copy that doesn't match, and the fallback loads the local bundle. System.Web had
    /// no such setting. Default <see langword="null"/>.
    /// </summary>
    public string? CdnIntegrity { get; set; }

    /// <summary>A copy, taken at registration: changing the options object afterwards changes nothing.</summary>
    internal ScriptBundleOptions Snapshot() => new()
    {
        CdnPath = CdnPath,
        CdnFallbackExpression = CdnFallbackExpression,
        CdnIntegrity = CdnIntegrity,
    };

    /// <summary>The settings checked, at registration.</summary>
    internal void Validate(string bundleName)
    {
        if (string.IsNullOrEmpty(CdnPath) && (!string.IsNullOrEmpty(CdnFallbackExpression) || !string.IsNullOrEmpty(CdnIntegrity)))
        {
            throw new ArgumentException(
                $"Bundle '{bundleName}': CdnFallbackExpression and CdnIntegrity need a CdnPath.", nameof(CdnPath));
        }
    }
}
