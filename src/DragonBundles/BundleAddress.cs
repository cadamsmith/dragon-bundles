// Compiled into net48 too, which lacks the char overloads of StartsWith/EndsWith and string.Contains(string, StringComparison).
#pragma warning disable CA1865, CA2249

namespace DragonBundles;

/// <summary>
/// Where a bundle is served. TFM-neutral (compiled into net48 too, so it sticks to APIs .NET Framework has).
/// </summary>
/// <remarks>
/// A bundle name that starts with <c>~/</c> or <c>/</c> is the bundle's URL path itself, served as-is on both targets
/// (<c>"~/bundles/jquery"</c> → <c>/bundles/jquery</c>), so a migrated app keeps the URLs its
/// <c>BundleConfig</c> used. Any other name is served under the library's own prefix
/// (<c>/bundles/{css|js}/{name}.min.{css|js}</c> on ASP.NET Core, <c>~/bundles/{css|js}/{name}</c> on net48).
/// See docs/decisions/0006-bundle-names-that-are-paths.md.
/// </remarks>
static class BundleAddress
{
    /// <summary>Whether <paramref name="name"/> is a URL path rather than a plain name.</summary>
    public static bool IsPath(string name) =>
        name.StartsWith("~/", StringComparison.Ordinal) || name.StartsWith("/", StringComparison.Ordinal);

    /// <summary>The path relative to the site root: <c>"~/bundles/jquery"</c> and <c>"/bundles/jquery"</c> → <c>"/bundles/jquery"</c>.</summary>
    public static string ToRootRelative(string path) =>
        path.StartsWith("~/", StringComparison.Ordinal) ? path.Substring(1) : path;

    /// <summary>The app-relative virtual path System.Web expects: <c>"/bundles/jquery"</c> → <c>"~/bundles/jquery"</c>.</summary>
    public static string ToAppRelative(string path) =>
        path.StartsWith("/", StringComparison.Ordinal) ? "~" + path : path;

    /// <summary>Throws unless <paramref name="path"/> is a usable bundle URL path.</summary>
    public static void Validate(string path)
    {
        string rooted = ToRootRelative(path);
        if (rooted.Length < 2 || rooted.EndsWith("/", StringComparison.Ordinal) || rooted.IndexOf("//", StringComparison.Ordinal) >= 0
            || rooted.IndexOfAny(['?', '#', '\\', ' ']) >= 0)
        {
            throw new ArgumentException(
                $"Bundle path '{path}' must look like '~/bundles/jquery': at least one segment, no trailing '/', no query, fragment, backslash or space.",
                nameof(path));
        }
    }

    /// <summary>
    /// The script bundle's file name as the browser sees it, which its <c>sourceMappingURL</c> is relative to:
    /// <c>"{name}.min.js"</c> for a plain name, the last path segment for a path (<c>"~/bundles/jquery"</c> → <c>"jquery"</c>).
    /// The map is served next to the bundle at that name plus <c>.map</c>.
    /// </summary>
    public static string ScriptFileName(string name)
    {
        if (!IsPath(name))
        {
            return name + ".min.js";
        }

        string rooted = ToRootRelative(name);
        return rooted.Substring(rooted.LastIndexOf('/') + 1);
    }

    /// <summary>
    /// The URL that leads from <paramref name="fromDirectory"/> to the root-relative <paramref name="target"/>:
    /// <c>"/css/img/x.png"</c> seen from <c>"/bundles/css/"</c> is <c>"../../css/img/x.png"</c>. Used for URLs written
    /// into bundles (CSS <c>url()</c>s, source-map <c>sources</c>), so they resolve under any PathBase (ADR 0007).
    /// </summary>
    public static string MakeRelative(string target, string fromDirectory)
    {
        string[] to = target.TrimStart('/').Split('/');
        string[] from = fromDirectory.Trim('/').Split(['/'], StringSplitOptions.RemoveEmptyEntries);

        int common = 0;
        while (common < from.Length && common < to.Length - 1
               && string.Equals(from[common], to[common], StringComparison.Ordinal))
        {
            common++;
        }

        return string.Join("/", Enumerable.Repeat("..", from.Length - common).Concat(to.Skip(common)));
    }
}
