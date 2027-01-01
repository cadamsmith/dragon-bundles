namespace DragonBundles;

/// <param name="env">The host environment (Development or not).</param>
/// <param name="sourceRoot">Where sources are read from: the web root, or <see cref="BundlingOptions.SourceRoot"/>.</param>
/// <param name="bundleDirectory">The URL folder plain-named bundles are served from.</param>
/// <param name="logger">Where problems with a bundle's sources are reported.</param>
abstract class BundleProvider<T>(IWebHostEnvironment env, BundleSourceRoot sourceRoot, string bundleDirectory, ILogger logger)
    : IFileProvider, IDisposable where T : Bundle
{
    // Rebuilds wait for source files to settle: a change event can arrive while the editor or deploy tool is
    // still writing, and reading then yields empty or truncated text, not an IOException. See ADR 0005.
    const int _maxRebuildAttempts = 20;

    readonly Dictionary<string, T> _bundles = [];

    // Bundles registered under a path name (#79), keyed by their root-relative URL path ("/bundles/jquery").
    readonly Dictionary<string, T> _bundlesByPath = new(StringComparer.OrdinalIgnoreCase);
    readonly bool _isDevelopment = env.IsEnvironment(Environments.Development);
    readonly IFileProvider _sourceFileProvider = sourceRoot.FileProvider;
    readonly string _sourceRootPath = sourceRoot.Path;

    readonly object _rebuildLock = new();
    readonly Dictionary<string, Timer> _rebuildTimers = [];
    readonly Dictionary<string, int> _rebuildAttempts = [];
    bool _disposed;

    protected abstract string Extension { get; }
    protected virtual string ConcatenationToken => Environment.NewLine;
    protected abstract T Create(string name, List<string> sourceFiles);

    /// <summary>Reads, concatenates and minifies the bundle's sources. Returns the content and its source map (or empty).
    /// A file NUglify can't parse goes in unminified and is added to <paramref name="failures"/> (ADR 0023).</summary>
    protected abstract (string Content, string SourceMap) BuildContent(T bundle, List<ParseFailure> failures);

    /// <summary>How long a source file must go unchanged before a rebuild reads it. Internal so tests can shorten it.</summary>
    internal TimeSpan RebuildDelay { get; set; } = TimeSpan.FromMilliseconds(100);

    public void Add(string name, params string[] files) => Add(name, files, Create);

    /// <summary>Registers a bundle that <paramref name="create"/> makes from its key and resolved source URLs.</summary>
    protected void Add(string name, string[] files, Func<string, List<string>, T> create)
    {
        string key = Key(name);
        if (BundleAddress.IsPath(name))
        {
            BundleAddress.Validate(name);
        }

        T bundle = create(key, ResolveSourceUrls(key, files));

        if (!_isDevelopment)
        {
            Publish(bundle);
            WatchBundle(bundle);
        }

        _bundles[key] = bundle;
        if (BundleAddress.IsPath(key))
        {
            _bundlesByPath[key] = bundle;
        }
    }

    // A path name is stored root-relative ("~/bundles/jquery" and "/bundles/jquery" are the same bundle);
    // a plain name as-is.
    static string Key(string name) => BundleAddress.IsPath(name) ? BundleAddress.ToRootRelative(name) : name;

    /// <summary>The bundle's URL path, without <c>?v=</c>.</summary>
    internal string BaseUrl(string key) => BundleAddress.IsPath(key) ? key : $"{bundleDirectory}{key}.min.{Extension}";

    // Builds the bundle and publishes the result in one reference assignment.
    void Publish(T bundle)
    {
        List<ParseFailure> failures = [];
        (string content, string sourceMap) = BuildContent(bundle, failures);
        bundle.Build = BundleBuild.From(content, sourceMap);
        logger.Report(bundle.Name, failures);
    }

    void WatchBundle(T bundle)
    {
        List<IChangeToken> tokens = [.. bundle.SourceFiles
            .Select(f => _sourceFileProvider.Watch(f.TrimStart('/')))];
        CompositeChangeToken composite = new(tokens);
        composite.RegisterChangeCallback(_ =>
        {
            WatchBundle(bundle);
            ScheduleRebuild(bundle, resetAttempts: true);
        }, null);
    }

    // Debounces: every change pushes the rebuild back by RebuildDelay, so a burst of writes yields one rebuild
    // after the last of them.
    void ScheduleRebuild(T bundle, bool resetAttempts)
    {
        lock (_rebuildLock)
        {
            if (_disposed)
            {
                return;
            }

            if (resetAttempts)
            {
                _rebuildAttempts[bundle.Name] = 0;
            }

            if (!_rebuildTimers.TryGetValue(bundle.Name, out Timer? timer))
            {
                timer = new Timer(_ => RebuildBundle(bundle));
                _rebuildTimers[bundle.Name] = timer;
            }

            timer.Change(RebuildDelay, Timeout.InfiniteTimeSpan);
        }
    }

    void RebuildBundle(T bundle)
    {
        lock (_rebuildLock)
        {
            if (_disposed)
            {
                return;
            }

            _rebuildAttempts.TryGetValue(bundle.Name, out int attempt);
            bool lastAttempt = attempt + 1 >= _maxRebuildAttempts;
            try
            {
                // Only publish a build whose sources were stable (same size and write time before and after the
                // read) and non-empty. Otherwise a write was in progress: keep serving the previous build and try
                // again shortly. A source that is still empty after every attempt is taken as really empty.
                string before = SourceFingerprint(bundle);
                List<ParseFailure> failures = [];
                (string content, string sourceMap) = BuildContent(bundle, failures);
                bool settled = before == SourceFingerprint(bundle) && (!AnySourceEmpty(bundle) || lastAttempt);
                if (settled)
                {
                    bundle.Build = BundleBuild.From(content, sourceMap);
                    logger.Report(bundle.Name, failures); // only for a published build, not a half-written file's
                    _rebuildAttempts[bundle.Name] = 0;
                    return;
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // Source file locked, mid-replace, or its permissions not set yet (UnauthorizedAccessException, which is
                // not an IOException). This runs on a timer thread, so an exception that escaped would end the process.
                if (lastAttempt)
                {
                    // Out of attempts: keep the previous build until the next change.
                    logger.RebuildAbandoned(e, bundle.Name, _maxRebuildAttempts);
                    _rebuildAttempts[bundle.Name] = 0;
                    return;
                }
            }

            _rebuildAttempts[bundle.Name] = attempt + 1;
        }

        ScheduleRebuild(bundle, resetAttempts: false);
    }

    string SourceFingerprint(T bundle) => string.Join("|", bundle.SourceFiles.Select(f =>
    {
        FileInfo file = new(SourcePath(f));
        return file.Exists ? $"{file.Length}:{file.LastWriteTimeUtc.Ticks}" : "missing";
    }));

    bool AnySourceEmpty(T bundle) => bundle.SourceFiles.Any(f =>
    {
        FileInfo file = new(SourcePath(f));
        return !file.Exists || file.Length == 0;
    });

    protected string SourcePath(string sourceUrl) => Path.Combine(_sourceRootPath, sourceUrl.TrimStart('/'));

    public string GetUrl(string name) => GetTag(name).Url;

    public string GetIntegrity(string name) => GetTag(name).Integrity;

    /// <summary>The URL (with <c>?v=</c>) and integrity of the bundle's current build, read from one snapshot.</summary>
    public (string Url, string Integrity) GetTag(string name)
    {
        string key = Key(name);
        return _bundles.TryGetValue(key, out T? bundle) ? Tag(key, bundle.Build) : (BaseUrl(key), string.Empty);
    }

    /// <summary>
    /// For <see cref="IBundleUrls"/>: the URL and integrity of a registered bundle, from one build, or
    /// <see langword="null"/> if no bundle has that name. Production reads the published build, as <see cref="GetTag"/>
    /// does. Development has none, so it builds the bundle now, the same build <see cref="GetFileInfo"/> serves
    /// (ADR 0012).
    /// </summary>
    public (string Url, string Integrity)? FindTag(string name)
    {
        string key = Key(name);
        return _bundles.TryGetValue(key, out T? bundle) ? Tag(key, CurrentBuild(bundle)) : null;
    }

    /// <summary>The bundle's resolved source files, app-relative (<c>~/Scripts/app.js</c>), in order; null for an unknown
    /// name. Resolved once, at registration, so every build reads the same list.</summary>
    public IReadOnlyList<string>? FindFiles(string name) =>
        _bundles.TryGetValue(Key(name), out T? bundle)
            ? [.. bundle.SourceFiles.Select(url => "~/" + url.TrimStart('/'))]
            : null;

    (string Url, string Integrity) Tag(string key, BundleBuild build)
    {
        string baseUrl = BaseUrl(key);
        return build.Version.Length > 0 ? ($"{baseUrl}?v={build.Version}", build.Integrity) : (baseUrl, string.Empty);
    }

    // Development publishes nothing (its pages use per-file tags), so a bundle URL requested there, from IBundleUrls,
    // is built on each request: always current, never cached (ADR 0012).
    BundleBuild CurrentBuild(T bundle)
    {
        if (!_isDevelopment)
        {
            return bundle.Build;
        }

        List<ParseFailure> failures = [];
        (string content, string sourceMap) = BuildContent(bundle, failures);
        logger.Report(bundle.Name, failures);
        return BundleBuild.From(content, sourceMap);
    }

    /// <summary>
    /// Whether <paramref name="version"/> (the request's <c>?v=</c>) is the current build of the bundle at
    /// <paramref name="subpath"/>. Only then may the response be cached as immutable.
    /// </summary>
    public bool IsCurrentVersion(string subpath, string? version)
    {
        if (string.IsNullOrEmpty(version) || ParseRequest(subpath) is not (string name, false))
        {
            return false;
        }

        return _bundles.TryGetValue(name, out T? bundle) && bundle.Build.Version == version;
    }

    public void Dispose()
    {
        lock (_rebuildLock)
        {
            _disposed = true;
            foreach (Timer timer in _rebuildTimers.Values)
            {
                timer.Dispose();
            }

            _rebuildTimers.Clear();
        }
    }

    protected string ReadSourceFile(string bundleName, string sourceUrl)
    {
        string path = SourcePath(sourceUrl);
        if (!File.Exists(path))
        {
            throw new FileNotFoundException(
                $"Bundle '{bundleName}': source file '{sourceUrl}' not found.", path);
        }
        return File.ReadAllText(path);
    }

    protected string ReadSourceFiles(Bundle bundle) =>
        string.Join(ConcatenationToken, bundle.SourceFiles.Select(f => ReadSourceFile(bundle.Name, f)));

    List<string> ResolveSourceUrls(string bundleName, string[] patterns)
    {
        List<string> result = [];
        foreach (string raw in patterns)
        {
            // Accept BundleConfig-style app-relative paths ("~/Scripts/app.js") as well as "/js/app.js".
            string pattern = raw.StartsWith("~/", StringComparison.Ordinal) ? raw[1..] : raw;
            if (VersionPattern.IsVersionPattern(pattern))
            {
                result.AddRange(VersionPattern.Resolve(bundleName, _sourceRootPath, pattern));
                continue;
            }

            if (!pattern.Contains('*') && !pattern.Contains('?'))
            {
                result.Add(pattern);
                continue;
            }

            Matcher matcher = new();
            matcher.AddInclude(pattern.TrimStart('/'));
            PatternMatchingResult matchResult = matcher.Execute(
                new DirectoryInfoWrapper(new DirectoryInfo(_sourceRootPath)));
            // In System.Web's order (ADR 0018, ADR 0019), which a culture-sensitive sort of whole paths isn't: names
            // ordinal and case-insensitive, a folder's own files before its subfolders'.
            result.AddRange(matchResult.Files
                .Select(f => f.Path.Replace('\\', '/'))
                .Where(f => !f.EndsWith(".map", StringComparison.OrdinalIgnoreCase)
                         && !f.Contains(".min.", StringComparison.OrdinalIgnoreCase)
                         && !FolderOrder.IsIgnored(f))
                .Order(FolderOrder.Comparer)
                .Select(f => "/" + f));
        }
        return result;
    }

    /// <summary>The bundle registered under <paramref name="name"/>, or <see langword="null"/>.</summary>
    protected T? Find(string name) => _bundles.TryGetValue(Key(name), out T? bundle) ? bundle : null;

    /// <summary>Every registered bundle, with its resolved source URLs.</summary>
    public IEnumerable<T> Bundles => _bundles.Values;

    public List<string> GetSourceUrls(string name) =>
        _bundles.TryGetValue(Key(name), out T? bundle) ? bundle.SourceFiles : [];

    /// <summary>
    /// The URLs Development renders a tag for, one per source file: as listed, except that a listed <c>x.min.js</c>
    /// (or <c>x.min.css</c>) is rendered as the <c>x.js</c> next to it, when there is one. A <c>BundleConfig</c> that
    /// listed <c>x.js</c> got <c>x.min.js</c> in Release and <c>x.js</c> in Debug; a registration that lists
    /// <c>x.min.js</c>, to serve the same bundle in production, still gets the readable file while debugging. Only the
    /// tags: the bundle itself, and <see cref="FindFiles"/>, keep the listed files (#105, ADR 0020).
    /// </summary>
    public IEnumerable<string> GetDevelopmentUrls(string name) => GetSourceUrls(name).Select(Readable);

    string Readable(string sourceUrl)
    {
        string minified = $".min.{Extension}";
        if (!sourceUrl.EndsWith(minified, StringComparison.OrdinalIgnoreCase))
        {
            return sourceUrl;
        }

        // Checked on each render, so an x.js added while the app runs is picked up.
        string readable = sourceUrl[..^minified.Length] + "." + Extension;
        return File.Exists(SourcePath(readable)) ? readable : sourceUrl;
    }

    /// <summary>
    /// The content type for a request this provider serves, or <see langword="null"/>. Needed because a bundle served
    /// at a path (<c>/bundles/jquery</c>) has no file extension to infer it from.
    /// </summary>
    // With the charset, as System.Web.Optimization sent bundles (#141): the bytes are UTF-8, and a classic script or a
    // stylesheet without one is decoded by the page's encoding instead, which garbles any non-ASCII text in it.
    public string? ContentTypeFor(string subpath) => ParseRequest(subpath) switch
    {
        (string name, bool isMap) when _bundles.ContainsKey(name) => isMap ? "application/json; charset=utf-8" : ContentType,
        _ => null,
    };

    protected abstract string ContentType { get; }

    public IFileInfo GetFileInfo(string subpath)
    {
        if (ParseRequest(subpath) is not (string name, bool isMap) || !_bundles.TryGetValue(name, out T? bundle))
        {
            return new NotFoundFileInfo(subpath);
        }

        // One snapshot per request: content, map and timestamp all come from the same build.
        BundleBuild build = CurrentBuild(bundle);
        if (isMap)
        {
            return build.SourceMap.Length > 0
                ? new BundleFileInfo(bundle.Name, build.SourceMap, build.LastModified)
                : new NotFoundFileInfo(subpath);
        }

        return new BundleFileInfo(bundle.Name, build.Content, build.LastModified);
    }

    // Requests are "{name}.min.{ext}" (the bundle) or "{name}.min.{ext}.map" (its source map). Strip the known
    // suffix rather than splitting on '.', so names with dots (e.g. "jquery.ui") resolve correctly.
    (string Name, bool IsMap)? ParseRequest(string subpath)
    {
        // A bundle served at a path: the path itself, or the path plus ".map" for its source map.
        if (_bundlesByPath.TryGetValue(subpath, out T? atPath))
        {
            return (atPath.Name, false);
        }

        if (subpath.EndsWith(".map", StringComparison.OrdinalIgnoreCase)
            && _bundlesByPath.TryGetValue(subpath[..^".map".Length], out T? mapOf))
        {
            return (mapOf.Name, true);
        }

        if (!subpath.StartsWith(bundleDirectory, StringComparison.Ordinal))
        {
            return null;
        }

        string fileName = subpath[bundleDirectory.Length..];
        string bundleSuffix = $".min.{Extension}";
        string mapSuffix = $"{bundleSuffix}.map";

        if (fileName.EndsWith(mapSuffix, StringComparison.Ordinal))
        {
            return (fileName[..^mapSuffix.Length], true);
        }

        return fileName.EndsWith(bundleSuffix, StringComparison.Ordinal) ? (fileName[..^bundleSuffix.Length], false) : null;
    }

    public IDirectoryContents GetDirectoryContents(string subpath) =>
        NotFoundDirectoryContents.Singleton;

    public IChangeToken Watch(string filter) =>
        NullChangeToken.Singleton;

    sealed class BundleFileInfo(string name, string content, DateTimeOffset lastModified) : IFileInfo
    {
        public bool Exists => true;
        public bool IsDirectory => false;
        public string Name => name;
        public string? PhysicalPath => null;
        public DateTimeOffset LastModified => lastModified;
        public long Length => Encoding.UTF8.GetByteCount(content);
        public Stream CreateReadStream() => new MemoryStream(Encoding.UTF8.GetBytes(content));
    }
}
