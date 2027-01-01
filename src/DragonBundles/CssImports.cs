namespace DragonBundles;

/// <summary>
/// Finds <c>@import</c>s that bundling turns off: a browser ignores one that comes after any other rule, so in a bundle
/// only the files before the first rule can import (ADR 0007).
/// </summary>
static partial class CssImports
{
    // What may come before an @import: comments, @charset, statement @layers and other @imports.
    [GeneratedRegex(@"\G(?:\s+|/\*.*?\*/|@(?:charset|import|layer)\b(?>""[^""]*""|'[^']*'|url\([^)]*\)|[^;{}""'])*;)", RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.CultureInvariant)]
    private static partial Regex Preamble();

    [GeneratedRegex(@"/\*.*?\*/", RegexOptions.Singleline | RegexOptions.CultureInvariant)]
    private static partial Regex Comment();

    /// <summary>The <paramref name="files"/>, in bundle order, that import at their top after an earlier file's rules.</summary>
    public static IEnumerable<string> Ignored(IEnumerable<(string Url, string Css)> files)
    {
        bool afterRules = false;
        foreach ((string url, string css) in files)
        {
            int end = 0;
            for (Match m = Preamble().Match(css); m.Success; m = m.NextMatch())
            {
                end = m.Index + m.Length;
            }

            if (afterRules && Comment().Replace(css[..end], string.Empty).Contains("@import", StringComparison.OrdinalIgnoreCase))
            {
                yield return url;
            }

            afterRules |= end < css.Length;
        }
    }

    [LoggerMessage(3, LogLevel.Warning,
        "Bundle '{Bundle}': the @import in '{Source}' has no effect in the bundle, because the files before it have CSS rules and browsers ignore a later @import. List the imported stylesheet as a file of the bundle instead.")]
    public static partial void ImportIgnored(this ILogger logger, string bundle, string source);
}
