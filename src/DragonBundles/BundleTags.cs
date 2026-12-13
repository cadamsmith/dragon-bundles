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

    /// <summary>
    /// A CDN script bundle's tags, as System.Web.Optimization 1.1.3's <c>Scripts.Render</c> wrote them with
    /// <c>UseCdn</c>: the CDN copy, then, with a fallback expression, a script that writes the local bundle's tag when
    /// the expression is falsy. With no optional attribute to emit, byte for byte System.Web's; with them, the CDN tag
    /// carries <paramref name="cdnIntegrity"/> and the local tag the bundle's own attributes (ADR 0021).
    /// </summary>
    /// <param name="cdnPath">The CDN copy's URL.</param>
    /// <param name="cdnIntegrity">The CDN copy's SRI hash, or empty for none.</param>
    /// <param name="fallbackExpression">The expression that is falsy when the CDN copy didn't load, or empty for no fallback.</param>
    /// <param name="url">The local bundle's URL.</param>
    /// <param name="integrity">The local bundle's SRI hash, or empty for none.</param>
    /// <param name="name">The bundle name, for <c>data-bundle</c>.</param>
    /// <param name="options">Which optional attributes to emit.</param>
    /// <returns>The CDN tag, and the fallback script or <see langword="null"/>.</returns>
    public static (string Cdn, string? Fallback) CdnScript(string cdnPath, string cdnIntegrity, string fallbackExpression,
        string url, string integrity, string name, BundlingOptions options)
    {
        string cdn = Script(cdnPath, cdnIntegrity, name, options);
        if (fallbackExpression.Length == 0)
        {
            return (cdn, null);
        }

        // The local tag goes in a single-quoted script string: escape what would end the string, and "</" so the
        // parser doesn't take it for the end of this <script> (System.Web wrote "<\/script>").
        string local = Script(url, integrity, name, options)
            .Replace("\\", "\\\\")
            .Replace("'", "\\'")
            .Replace("</", "<\\/");
        return (cdn, $"<script>({fallbackExpression})||document.write('{local}');</script>");
    }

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
