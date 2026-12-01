namespace DragonBundles;

/// <summary>
/// Formats bundle tags. TFM-neutral: the ASP.NET Core tag helpers and the net48 HTML helpers both render through it,
/// so the two targets emit the same markup.
/// </summary>
static class BundleTags
{
    /// <summary>A <c>&lt;link rel="stylesheet"&gt;</c> for <paramref name="url"/>.</summary>
    /// <param name="url">The stylesheet URL.</param>
    /// <param name="integrity">The SRI hash, or empty for none.</param>
    /// <param name="name">The bundle name, for <c>data-bundle</c>.</param>
    /// <param name="options">Which optional attributes to emit.</param>
    public static string Link(string url, string integrity, string name, BundlingOptions options) =>
        IsPlain(integrity, options)
            ? $"<link href=\"{url}\" rel=\"stylesheet\"/>"
            : $"<link rel=\"stylesheet\" href=\"{url}\"{Attributes(integrity, name, options)} />";

    /// <summary>A <c>&lt;script src&gt;</c> for <paramref name="url"/>.</summary>
    /// <param name="url">The script URL.</param>
    /// <param name="integrity">The SRI hash, or empty for none.</param>
    /// <param name="name">The bundle name, for <c>data-bundle</c>.</param>
    /// <param name="options">Which optional attributes to emit.</param>
    public static string Script(string url, string integrity, string name, BundlingOptions options) =>
        IsPlain(integrity, options)
            ? $"<script src=\"{url}\"></script>"
            : $"<script src=\"{url}\"{Attributes(integrity, name, options)}></script>";

    // With no optional attribute to emit, use System.Web.Optimization's own default tag formats
    // (Styles.DefaultTagFormat / Scripts.DefaultTagFormat), so a page moved off Styles.Render /
    // Scripts.Render renders byte-for-byte the same tags. See docs/decisions/0002-optional-tag-attributes.md.
    static bool IsPlain(string integrity, BundlingOptions options) =>
        !options.EmitDataBundle && (!options.EmitIntegrity || integrity.Length == 0);

    static string Attributes(string integrity, string name, BundlingOptions options)
    {
        string sri = options.EmitIntegrity && integrity.Length > 0
            ? $" integrity=\"{integrity}\" crossorigin=\"anonymous\""
            : string.Empty;
        string dataBundle = options.EmitDataBundle ? $" data-bundle=\"{name}\"" : string.Empty;
        return sri + dataBundle;
    }
}
