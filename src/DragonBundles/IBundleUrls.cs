namespace DragonBundles;

/// <summary>
/// The URL of a registered bundle, for markup the tag helpers don't write: a script loader, inline JavaScript, or a
/// custom tag. Replaces <c>Scripts.Url</c>, <c>Styles.Url</c> and <c>Scripts.RenderFormat</c> /
/// <c>Styles.RenderFormat</c> from System.Web.Optimization. Registered by <c>AddBundling</c>; in a view,
/// <c>@inject DragonBundles.IBundleUrls Bundles</c>.
/// </summary>
/// <remarks>
/// The URL is the one the tag helpers render: under the current request's <c>PathBase</c>, with the build's
/// <c>?v=</c>, and with the integrity of that same build. In Development it is the bundle's URL too (not its source
/// files), built on demand. See docs/decisions/0012-bundle-urls-service.md.
/// </remarks>
public interface IBundleUrls
{
    /// <summary>The script bundle registered under <paramref name="name"/> with <c>AddScriptBundle</c>.</summary>
    /// <exception cref="InvalidOperationException">No script bundle has that name.</exception>
    BundleReference Script(string name);

    /// <summary>The style bundle registered under <paramref name="name"/> with <c>AddStyleBundle</c>.</summary>
    /// <exception cref="InvalidOperationException">No style bundle has that name.</exception>
    BundleReference Style(string name);
}

/// <summary>A bundle's URL and the Subresource Integrity value of the bytes served there.</summary>
/// <param name="Url">The URL to request: <c>PathBase</c>, bundle path and <c>?v=</c>, e.g. <c>/myapp/bundles/jquery?v=a1b2c3d4</c>.</param>
/// <param name="Integrity">
/// The <c>sha384-...</c> value for an <c>integrity</c> attribute, from the same build as <paramref name="Url"/>.
/// Empty for an empty bundle. Use it with <c>crossorigin="anonymous"</c>.
/// </param>
public sealed record BundleReference(string Url, string Integrity)
{
    /// <summary>
    /// The source files the bundle is built from, in the order they are bundled, app-relative as in a
    /// <c>BundleConfig</c> (<c>~/Scripts/app.js</c>): wildcards and <c>{version}</c> tokens resolved. Compare it with
    /// <c>BundleTable.Bundles.ResolvedFiles(name)</c> on the classic ASP.NET app to check a migrated bundle serves the
    /// same files in the same order (#124).
    /// </summary>
    public IReadOnlyList<string> Files { get; init; } = [];

    /// <summary>The URL, so <c>@Bundles.Script("~/bundles/jquery")</c> writes it, as <c>@Scripts.Url(...)</c> did.</summary>
    public override string ToString() => Url;
}

sealed class BundleUrls(ScriptBundleProvider scripts, StyleBundleProvider styles, IHttpContextAccessor http) : IBundleUrls
{
    public BundleReference Script(string name) =>
        Resolve(scripts.FindTag(name), scripts.FindFiles(name), name, "script", "AddScriptBundle");

    public BundleReference Style(string name) =>
        Resolve(styles.FindTag(name), styles.FindFiles(name), name, "style", "AddStyleBundle");

    BundleReference Resolve(
        (string Url, string Integrity)? tag, IReadOnlyList<string>? files, string name, string kind, string registerMethod)
    {
        if (tag is not (string url, string integrity))
        {
            throw new InvalidOperationException(
                $"No {kind} bundle named '{name}' is registered. Register it with {registerMethod} in UseBundling.");
        }

        // Outside a request (a background job, a test), there is no PathBase to add.
        string pathBase = http.HttpContext?.Request.PathBase.Value ?? string.Empty;
        return new BundleReference(pathBase + url, integrity) { Files = files ?? [] };
    }
}
