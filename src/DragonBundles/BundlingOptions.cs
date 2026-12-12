using NUglify.Css;
using NUglify.JavaScript;

namespace DragonBundles;

/// <summary>
/// Global settings for bundles: NUglify minification and the attributes rendered on bundle tags. On ASP.NET Core,
/// configure via
/// <c>AddBundling</c>; on classic ASP.NET, via <c>BundleCollection.ConfigureBundling</c>.
/// </summary>
public sealed class BundlingOptions
{
    /// <summary>NUglify settings applied when minifying script bundles.</summary>
    public CodeSettings ScriptSettings { get; set; } = new();

    /// <summary>NUglify settings applied when minifying style bundles.</summary>
    public CssSettings StyleSettings { get; set; } = new();

    /// <summary>
    /// Whether production bundle tags carry <c>integrity="sha384-..."</c> and <c>crossorigin="anonymous"</c>.
    /// Default <see langword="true"/>.
    /// </summary>
    public bool EmitIntegrity { get; set; } = true;

    /// <summary>Whether bundle tags carry <c>data-bundle="{name}"</c>. Default <see langword="true"/>.</summary>
    /// <remarks>
    /// With both this and <see cref="EmitIntegrity"/> off, tags use the exact formats of
    /// <c>Styles.Render</c> / <c>Scripts.Render</c>, so a page migrated off System.Web.Optimization renders the
    /// same markup.
    /// </remarks>
    public bool EmitDataBundle { get; set; } = true;

    /// <summary>
    /// Whether script bundles get a source map: a <c>//# sourceMappingURL=</c> comment at the end of the bundle, and the
    /// map served next to it, which lets the browser's dev tools show and fetch the original source files. Default
    /// <see langword="true"/>. System.Web.Optimization served no maps, so turn this off for a site that shouldn't
    /// publish its sources. Changing it changes the bundle's bytes, so its <c>?v=</c> and integrity too. On classic
    /// ASP.NET, applies to bundles registered after it is set.
    /// </summary>
    public bool EmitSourceMaps { get; set; } = true;

    /// <summary>
    /// Whether a script bundle with a <see cref="ScriptBundleOptions.CdnPath"/> is loaded from the CDN, as
    /// System.Web.Optimization's <c>BundleCollection.UseCdn</c> did. Default <see langword="false"/>: the CDN path is
    /// ignored. Applies outside Development (with optimizations on, on classic ASP.NET, where
    /// <c>BundleTable.Bundles.UseCdn = true</c> turns it on too).
    /// </summary>
    public bool UseCdn { get; set; }

    /// <summary>
    /// classic ASP.NET only: bundle files in exactly the order they are listed. Default <see langword="false"/>, which
    /// keeps System.Web.Optimization's own ordering (<c>BundleCollection.FileSetOrderList</c> moves files such as
    /// <c>jquery*</c> and <c>reset.css</c> first). ASP.NET Core always uses the listed order, so turning this on makes
    /// the two targets bundle the same files the same way. Applies to bundles registered after it is set.
    /// </summary>
    public bool PreserveFileOrder { get; set; }

    /// <summary>
    /// ASP.NET Core only: the folder bundle sources are read from, instead of the web root (<c>wwwroot</c>). Absolute,
    /// or relative to the content root: <c>"."</c> is the project folder, where a just-migrated MVC 5 app still keeps
    /// <c>Scripts/</c> and <c>Content/</c>. Default <see langword="null"/>: the web root.
    /// </summary>
    /// <remarks>
    /// <c>UseBundling</c> then also serves, as static files, the top-level folders of that root that bundles need: the
    /// ones their source files are in (for Development's per-file tags) and the ones their CSS <c>url()</c>s point into
    /// (images, fonts). Nothing else under it is served. <c>dotnet publish</c> doesn't copy those folders unless the
    /// project includes them as content. See docs/decisions/0014-bundle-source-root.md.
    /// </remarks>
    public string? SourceRoot { get; set; }
}
