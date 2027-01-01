// Compiled into net48 too, which lacks the char overloads of StartsWith and string.Contains(char).
#pragma warning disable CA1865, CA1847, CA2249, SYSLIB1045

using System.Text.RegularExpressions;

namespace DragonBundles;

/// <summary>
/// Rewrites relative CSS <c>url()</c>s, and <c>@import "x.css"</c>, so they still point at the same files once the stylesheet is served from the
/// bundle's URL. TFM-neutral: both targets use it, so they emit the same CSS (ADR 0007).
/// </summary>
/// <remarks>
/// URLs are made relative to the <em>bundle's</em> URL, never root-absolute, so they resolve under any application
/// path: an ASP.NET Core PathBase or an IIS virtual directory. (System.Web's own <c>CssRewriteUrlTransform</c> writes
/// root-absolute URLs that ignore the virtual directory.) Root-absolute, protocol-relative, scheme and fragment URLs
/// in the source are left exactly as written.
/// </remarks>
static class CssUrlRebaser
{
    static readonly Regex _url = new(@"url\(\s*(['""]?)([^'""\)\s]+)\1\s*\)", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    // @import "x.css": a url without url(). The url() form is matched above.
    static readonly Regex _import = new(@"(@import\s*)(['""])([^'""\r\n]+)\2",
        RegexOptions.Compiled | RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

    /// <param name="css">The stylesheet's text.</param>
    /// <param name="sourceUrl">Where the stylesheet lives, root-relative (<c>/Content/css/site.css</c>).</param>
    /// <param name="bundleUrl">Where the bundle is served, root-relative, without <c>?v=</c> (<c>/bundles/css/site</c>).</param>
    public static string Rebase(string css, string sourceUrl, string bundleUrl)
    {
        string sourceDirectory = sourceUrl.Substring(0, sourceUrl.LastIndexOf('/') + 1);
        string bundleDirectory = bundleUrl.Substring(0, bundleUrl.LastIndexOf('/') + 1);
        string rebased = _url.Replace(css, m =>
        {
            string quote = m.Groups[1].Value;
            string url = m.Groups[2].Value;
            return "url(" + quote + RebaseUrl(url, sourceDirectory, bundleDirectory) + quote + ")";
        });
        return _import.Replace(rebased, m =>
        {
            string quote = m.Groups[2].Value;
            return m.Groups[1].Value + quote + RebaseUrl(m.Groups[3].Value, sourceDirectory, bundleDirectory) + quote;
        });
    }

    /// <summary>
    /// The root-relative files the stylesheet's relative <c>url()</c>s and <c>@import</c>s point at, without query or fragment:
    /// <c>url(../fonts/a.woff?#iefix)</c> in <c>/Content/site.css</c> is <c>/fonts/a.woff</c>.
    /// </summary>
    public static IEnumerable<string> RelativeTargets(string css, string sourceUrl)
    {
        string sourceDirectory = sourceUrl.Substring(0, sourceUrl.LastIndexOf('/') + 1);
        IEnumerable<string> urls = _url.Matches(css).Cast<Match>().Select(m => m.Groups[2].Value)
            .Concat(_import.Matches(css).Cast<Match>().Select(m => m.Groups[3].Value));
        foreach (string url in urls)
        {
            if (url.Length == 0 || url.StartsWith("/", StringComparison.Ordinal) || url.StartsWith("#", StringComparison.Ordinal)
                || url.IndexOf(':') >= 0)
            {
                continue;
            }

            int end = url.IndexOfAny(['?', '#']);
            yield return NormalizePath(sourceDirectory + (end >= 0 ? url.Substring(0, end) : url));
        }
    }

    static string RebaseUrl(string url, string sourceDirectory, string bundleDirectory)
    {
        if (url.Length == 0 || url.StartsWith("/", StringComparison.Ordinal) || url.StartsWith("#", StringComparison.Ordinal)
            || url.IndexOf(':') >= 0)
        {
            return url;
        }

        return BundleAddress.MakeRelative(NormalizePath(sourceDirectory + url), bundleDirectory);
    }

    static string NormalizePath(string path)
    {
        List<string> segments = [];
        foreach (string segment in path.Split('/'))
        {
            if (segment == "..")
            {
                if (segments.Count > 1)
                {
                    segments.RemoveAt(segments.Count - 1);
                }
            }
            else if (segment != ".")
            {
                segments.Add(segment);
            }
        }

        return string.Join("/", segments);
    }
}
