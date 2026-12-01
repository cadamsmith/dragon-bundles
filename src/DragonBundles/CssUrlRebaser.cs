// Compiled into net48 too, which lacks the char overloads of StartsWith and string.Contains(char).
#pragma warning disable CA1865, CA1847, CA2249, SYSLIB1045

using System.Text.RegularExpressions;

namespace DragonBundles;

/// <summary>
/// Rewrites relative CSS <c>url()</c>s so they still point at the same files once the stylesheet is served from the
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

    /// <param name="css">The stylesheet's text.</param>
    /// <param name="sourceUrl">Where the stylesheet lives, root-relative (<c>/Content/css/site.css</c>).</param>
    /// <param name="bundleUrl">Where the bundle is served, root-relative, without <c>?v=</c> (<c>/bundles/css/site</c>).</param>
    public static string Rebase(string css, string sourceUrl, string bundleUrl)
    {
        string sourceDirectory = sourceUrl.Substring(0, sourceUrl.LastIndexOf('/') + 1);
        string bundleDirectory = bundleUrl.Substring(0, bundleUrl.LastIndexOf('/') + 1);
        return _url.Replace(css, m =>
        {
            string quote = m.Groups[1].Value;
            string url = m.Groups[2].Value;
            return "url(" + quote + RebaseUrl(url, sourceDirectory, bundleDirectory) + quote + ")";
        });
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
