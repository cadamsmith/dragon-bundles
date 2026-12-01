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
}
