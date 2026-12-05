using System.Text.RegularExpressions;

namespace DragonBundles;

/// <summary>
/// Resolves a <c>BundleConfig</c>-style <c>{version}</c> source pattern (<c>/Scripts/jquery-{version}.js</c>) the way
/// System.Web.Optimization does, so a registration copied from a <c>BundleConfig</c> serves the same files on ASP.NET
/// Core. On classic ASP.NET System.Web resolves the token itself. See
/// docs/decisions/0009-version-tokens-match-system-web.md.
/// </summary>
static class VersionPattern
{
    public const string Token = "{version}";

    // System.Web.Optimization's version expression: 2 to 4 dot-separated numbers, then an optional "-suffix" that
    // starts with a letter (jquery-3.0.0-beta1.js).
    const string _versionExpression = @"(\d+(\s*\.\s*\d+){1,3})(-[a-z][0-9a-z-]*)?";

    // Files System.Web never bundles, whatever matches them (BundleCollection's default ignore list).
    static readonly string[] _ignoredSuffixes = ["-vsdoc.js", ".intellisense.js"];

    public static bool IsVersionPattern(string pattern) => pattern.Contains(Token, StringComparison.Ordinal);

    /// <summary>
    /// The root-relative URLs of the files under <paramref name="webRootPath"/> that <paramref name="pattern"/>
    /// (root-relative, e.g. <c>/Scripts/jquery-{version}.js</c>) matches, in file name order.
    /// </summary>
    /// <exception cref="ArgumentException">The token is used more than once, outside the file name, or with <c>*</c>.</exception>
    /// <exception cref="FileNotFoundException">No file matches.</exception>
    public static List<string> Resolve(string bundleName, string webRootPath, string pattern)
    {
        int slash = pattern.LastIndexOf('/');
        string directory = pattern[..(slash + 1)];
        string fileName = pattern[(slash + 1)..];
        int token = fileName.IndexOf(Token, StringComparison.Ordinal);
        if (token < 0 || fileName.IndexOf(Token, token + 1, StringComparison.Ordinal) >= 0
            || pattern.Contains('*') || pattern.Contains('?'))
        {
            throw new ArgumentException(
                $"Bundle '{bundleName}': '{pattern}' must use {Token} once, in the file name, and no other wildcard.",
                nameof(pattern));
        }

        Regex match = new(
            "^" + Regex.Escape(fileName[..token]) + _versionExpression + Regex.Escape(fileName[(token + Token.Length)..]) + "$",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        string directoryPath = Path.Combine(webRootPath, directory.TrimStart('/'));
        List<string> result = Directory.Exists(directoryPath)
            ? [.. Directory.EnumerateFiles(directoryPath)
                .Select(Path.GetFileName)
                .OfType<string>()
                .Where(name => match.IsMatch(name)
                               && !_ignoredSuffixes.Any(s => name.EndsWith(s, StringComparison.OrdinalIgnoreCase)))
                .Order(StringComparer.OrdinalIgnoreCase)
                .Select(name => directory + name)]
            : [];

        if (result.Count == 0)
        {
            throw new FileNotFoundException(
                $"Bundle '{bundleName}': no source file matches '{pattern}'.", Path.Combine(directoryPath, fileName));
        }

        return result;
    }
}
