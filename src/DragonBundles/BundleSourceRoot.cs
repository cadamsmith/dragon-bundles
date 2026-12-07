namespace DragonBundles;

/// <summary>
/// Where bundle sources are read from: the web root, or <see cref="BundlingOptions.SourceRoot"/> (#122, ADR 0014).
/// One per app (a DI singleton), so both providers share its file watcher.
/// </summary>
sealed class BundleSourceRoot : IDisposable
{
    readonly PhysicalFileProvider? _owned;

    public BundleSourceRoot(IWebHostEnvironment env, BundlingOptions options)
    {
        if (string.IsNullOrEmpty(options.SourceRoot))
        {
            Path = env.WebRootPath;
            FileProvider = env.WebRootFileProvider;
            IsWebRoot = true;
            return;
        }

        string full = System.IO.Path.GetFullPath(options.SourceRoot, env.ContentRootPath);
        if (!Directory.Exists(full))
        {
            throw new DirectoryNotFoundException(
                $"BundlingOptions.SourceRoot '{options.SourceRoot}' is '{full}', which does not exist.");
        }

        Path = full;
        _owned = new PhysicalFileProvider(full);
        FileProvider = _owned;
    }

    /// <summary>The root's physical path.</summary>
    public string Path { get; }

    /// <summary>Reads and watches files under the root.</summary>
    public IFileProvider FileProvider { get; }

    /// <summary>Whether this is the web root, which the app serves anyway.</summary>
    public bool IsWebRoot { get; }

    public void Dispose() => _owned?.Dispose();
}

/// <summary>
/// Serves, from the source root, only the top-level folders (and root-level files) that bundles need: their source files,
/// for Development's per-file tags, and what their CSS <c>url()</c>s point at. Nothing else under the root, such as
/// <c>appsettings.json</c> or code, is reachable (ADR 0014).
/// </summary>
sealed class SourceFoldersFileProvider(IFileProvider root, IEnumerable<string> neededPaths) : IFileProvider
{
    readonly HashSet<string> _folders = [.. neededPaths.Where(p => p.IndexOf('/', 1) > 0).Select(p => p[1..p.IndexOf('/', 1)])];
    readonly HashSet<string> _files = [.. neededPaths.Where(p => p.IndexOf('/', 1) < 0)];

    public IReadOnlyCollection<string> Folders => _folders;

    public IFileInfo GetFileInfo(string subpath)
    {
        string path = "/" + subpath.TrimStart('/');

        // "/Scripts/../appsettings.json" stays under the root, so PhysicalFileProvider would serve it: refuse any
        // navigation outright.
        if (path.Contains("..", StringComparison.Ordinal) || path.Contains('\\', StringComparison.Ordinal)
            || path.Contains(':', StringComparison.Ordinal))
        {
            return new NotFoundFileInfo(subpath);
        }

        int slash = path.IndexOf('/', 1);
        bool needed = slash > 0 ? _folders.Contains(path[1..slash]) : _files.Contains(path);
        return needed ? root.GetFileInfo(path) : new NotFoundFileInfo(subpath);
    }

    public IDirectoryContents GetDirectoryContents(string subpath) => NotFoundDirectoryContents.Singleton;

    public IChangeToken Watch(string filter) => NullChangeToken.Singleton;
}
