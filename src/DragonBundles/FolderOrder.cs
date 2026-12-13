namespace DragonBundles;

/// <summary>
/// The order and filter System.Web.Optimization applies to a folder's files, from a <c>*</c> pattern or
/// <c>IncludeDirectory</c>, so a pattern serves the same files in the same order on ASP.NET Core. Measured on the real
/// pipeline: docs/decisions/0018-system-web-folder-order-and-missing-includes.md and
/// docs/decisions/0019-recursive-patterns-as-include-directory.md.
/// </summary>
static class FolderOrder
{
    // Files System.Web never bundles, whatever matches them (BundleCollection's default ignore list).
    static readonly string[] _ignoredSuffixes = ["-vsdoc.js", ".intellisense.js"];

    /// <summary>Whether System.Web leaves the file out of any pattern that matches it.</summary>
    public static bool IsIgnored(string fileName) =>
        _ignoredSuffixes.Any(s => fileName.EndsWith(s, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Compares two paths relative to the same folder (<c>a.js</c>, <c>sub/b.js</c>): a folder's own files first, then
    /// its subfolders, one after another, each with its own subfolders before the next; names in ordinal,
    /// case-insensitive order.
    /// </summary>
    public static IComparer<string> Comparer { get; } = Comparer<string>.Create(Compare);

    static int Compare(string? x, string? y)
    {
        string[] a = (x ?? string.Empty).Split('/');
        string[] b = (y ?? string.Empty).Split('/');
        for (int i = 0; i < Math.Min(a.Length, b.Length); i++)
        {
            bool aIsFile = i == a.Length - 1;
            bool bIsFile = i == b.Length - 1;
            if (aIsFile != bIsFile)
            {
                return aIsFile ? -1 : 1;
            }

            int byName = StringComparer.OrdinalIgnoreCase.Compare(a[i], b[i]);
            if (byName != 0)
            {
                return byName;
            }
        }

        return a.Length.CompareTo(b.Length);
    }
}
