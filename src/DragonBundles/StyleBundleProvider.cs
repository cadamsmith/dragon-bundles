namespace DragonBundles;

// The source root comes from DI (one per app, ADR 0014); tests that construct a provider directly get one of its own.
sealed class StyleBundleProvider(
    IWebHostEnvironment env, BundlingOptions options, BundleSourceRoot? sourceRoot = null, ILogger<StyleBundleProvider>? logger = null)
    : BundleProvider<StyleBundle>(
        env, sourceRoot ?? new BundleSourceRoot(env, options), "/bundles/css/", logger ?? NullLogger<StyleBundleProvider>.Instance)
{
    protected override string ContentType => "text/css; charset=utf-8";
    protected override string Extension => "css";
    protected override StyleBundle Create(string name, List<string> sourceFiles) => new(name, sourceFiles);

    /// <summary>Registers a style bundle with its own <see cref="StyleBundleOptions"/>.</summary>
    public void Add(string name, StyleBundleOptions bundleOptions, params string[] files)
    {
        Func<string, bool> rebases = bundleOptions.RebasesUrlsIn();
        Add(name, files, (key, sources) =>
        {
            // A KeepUrlsIn entry that names none of the bundle's files is a typo: fail at startup, not by rebasing.
            foreach (string kept in bundleOptions.KeepUrlsIn)
            {
                if (!sources.Any(s => string.Equals(s, BundleAddress.ToRootRelative(kept), StringComparison.OrdinalIgnoreCase)))
                {
                    throw new ArgumentException(
                        $"Bundle '{name}': KeepUrlsIn lists '{kept}', which is not one of its source files ({string.Join(", ", sources)}).",
                        nameof(bundleOptions));
                }
            }

            return new StyleBundle(key, sources, rebases);
        });
    }

    protected override (string Content, string SourceMap) BuildContent(StyleBundle bundle, List<ParseFailure> failures)
    {
        string content = string.Join(ConcatenationToken, bundle.SourceFiles.Select(f =>
        {
            string source = Rebase(bundle, f, ReadSourceFile(bundle.Name, f));
            if (f.EndsWith(".min.css", StringComparison.OrdinalIgnoreCase))
            {
                return source;
            }

            // NUglify drops what it can't parse, which a browser might have understood: serve the file as written.
            UglifyResult result = Uglify.Css(source, options.StyleSettings);
            if (!result.HasErrors)
            {
                return result.Code;
            }

            failures.Add(new ParseFailure(f, [.. result.Errors.Where(e => e.IsError)]));
            return source;
        }));
        return (content, string.Empty);
    }

    // Relative url()s are rewritten relative to the bundle's URL (shared with net48), so they resolve under any
    // PathBase (#92, ADR 0007), unless the bundle keeps that file's urls as written (#123, ADR 0013).
    string Rebase(StyleBundle bundle, string sourceUrl, string content) =>
        bundle.RebasesUrlsIn(sourceUrl) ? CssUrlRebaser.Rebase(content, sourceUrl, BaseUrl(bundle.Name)) : content;
}
