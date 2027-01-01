namespace DragonBundles;

// The source root comes from DI (one per app, ADR 0014); tests that construct a provider directly get one of its own.
sealed class ScriptBundleProvider(
    IWebHostEnvironment env, BundlingOptions options, BundleSourceRoot? sourceRoot = null, ILogger<ScriptBundleProvider>? logger = null)
    : BundleProvider<ScriptBundle>(
        env, sourceRoot ?? new BundleSourceRoot(env, options), "/bundles/js/", logger ?? NullLogger<ScriptBundleProvider>.Instance)
{
    protected override string ContentType => "text/javascript; charset=utf-8";
    protected override string Extension => "js";
    protected override string ConcatenationToken => ScriptMapMinifier.Separator;
    protected override ScriptBundle Create(string name, List<string> sourceFiles) => new(name, sourceFiles);

    /// <summary>Registers a script bundle with its own <see cref="ScriptBundleOptions"/>.</summary>
    public void Add(string name, ScriptBundleOptions bundleOptions, params string[] files)
    {
        bundleOptions.Validate(name);
        ScriptBundleOptions? cdn = string.IsNullOrEmpty(bundleOptions.CdnPath) ? null : bundleOptions.Snapshot();
        Add(name, files, (key, sources) => new ScriptBundle(key, sources, cdn));
    }

    /// <summary>The bundle's CDN settings, or <see langword="null"/> when it has none or no such bundle is registered.</summary>
    public ScriptBundleOptions? FindCdn(string name) => Find(name)?.Cdn;

    protected override (string Content, string SourceMap) BuildContent(ScriptBundle bundle, List<ParseFailure> failures)
    {
        // Map "sources" are written relative to the map (which sits next to the bundle), not root-relative, so devtools
        // finds them under any PathBase (ADR 0007). Pre-minified detection still sees the real file name.
        string bundleUrl = BaseUrl(bundle.Name);
        string bundleDirectory = bundleUrl[..(bundleUrl.LastIndexOf('/') + 1)];
        List<(string, string)> files =
            [.. bundle.SourceFiles.Select(sourceUrl =>
                (BundleAddress.MakeRelative(sourceUrl, bundleDirectory), ReadSourceFile(bundle.Name, sourceUrl)))];

        (string content, string? map) =
            ScriptMapMinifier.Minify(
                BundleAddress.ScriptFileName(bundle.Name), files, options.ScriptSettings, ConcatenationToken, options.EmitSourceMaps,
                (index, errors) =>
                {
                    failures.Add(new ParseFailure(bundle.SourceFiles[index], errors));
                    return string.Empty;
                });

        return (content, map ?? string.Empty);
    }
}
