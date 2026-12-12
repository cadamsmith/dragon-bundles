using System.Text.RegularExpressions;
using System.Web.Hosting;

namespace DragonBundles;

/// <summary>
/// A source pattern with a <c>**</c> folder (<c>~/Scripts/app/**/*.js</c>): <c>IncludeDirectory(dir, pattern, true)</c>
/// written as ASP.NET Core writes it. System.Web takes no <c>**</c> and no item transform on
/// <c>IncludeDirectory</c>, so the pattern becomes one <c>Include(folder/pattern)</c> per folder that has a match, in the
/// order <c>IncludeDirectory</c> serves them, each with the bundle's item transform (CSS rebasing). See
/// docs/decisions/0019-recursive-patterns-as-include-directory.md.
/// </summary>
static class RecursivePattern
{
    const string _deep = "/**/";

    public static bool IsRecursive(string pattern) => pattern.IndexOf(_deep, StringComparison.Ordinal) >= 0;

    /// <summary>
    /// The folder patterns <paramref name="pattern"/> stands for, app-relative (<c>~/Scripts/app/*.js</c>,
    /// <c>~/Scripts/app/sub/*.js</c>): the folder first, then each subfolder and its own subfolders, by name, ordinal and
    /// case-insensitive. Folders with no matching file are left out. Resolved at registration: a folder added later is
    /// bundled after a restart.
    /// </summary>
    /// <exception cref="ArgumentException">The pattern is not <c>folder/**/file-pattern</c>.</exception>
    public static List<string> Expand(string bundleName, string pattern, VirtualPathProvider? files)
    {
        int deep = pattern.IndexOf(_deep, StringComparison.Ordinal);
        string folder = pattern.Substring(0, deep);
        string filePattern = pattern.Substring(deep + _deep.Length);
        if (folder.IndexOfAny(['*', '?', '{']) >= 0 || filePattern.IndexOfAny(['/', '?']) >= 0)
        {
            throw new ArgumentException(
                $"Bundle '{bundleName}': '{pattern}' must be a folder, then /**/, then a file name pattern, as IncludeDirectory takes them.",
                nameof(pattern));
        }

        if (files is null)
        {
            throw new InvalidOperationException(
                $"Bundle '{bundleName}': '{pattern}' is resolved from the site's files, and there is no VirtualPathProvider (BundleTable.VirtualPathProvider).");
        }

        Regex match = new(
            "^" + Regex.Escape(filePattern).Replace(@"\*", ".*") + "$",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        List<string> result = [];
        string appRelative = VirtualPathUtility.ToAppRelative(folder);
        if (files.DirectoryExists(appRelative))
        {
            Add(files.GetDirectory(appRelative), filePattern, match, result);
        }

        return result;
    }

    static void Add(VirtualDirectory directory, string filePattern, Regex match, List<string> result)
    {
        string path = VirtualPathUtility.AppendTrailingSlash(VirtualPathUtility.ToAppRelative(directory.VirtualPath));
        if (directory.Files.Cast<VirtualFile>().Any(f => match.IsMatch(f.Name)))
        {
            result.Add(path + filePattern);
        }

        foreach (VirtualDirectory sub in directory.Directories.Cast<VirtualDirectory>()
            .OrderBy(d => d.Name, StringComparer.OrdinalIgnoreCase))
        {
            Add(sub, filePattern, match, result);
        }
    }
}
