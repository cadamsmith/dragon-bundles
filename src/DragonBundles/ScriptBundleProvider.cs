namespace DragonBundles;

sealed class ScriptBundleProvider(IWebHostEnvironment env, BundlingOptions options) : BundleProvider<ScriptBundle>(env, "/bundles/js/")
{
    protected override string ContentType => "text/javascript";
    protected override string Extension => "js";
    protected override string ConcatenationToken => ";" + Environment.NewLine;
    protected override ScriptBundle Create(string name, List<string> sourceFiles) => new(name, sourceFiles);

    protected override (string Content, string SourceMap) BuildContent(ScriptBundle bundle)
    {
        // Map "sources" are written relative to the map (which sits next to the bundle), not root-relative, so devtools
        // finds them under any PathBase (ADR 0007). Pre-minified detection still sees the real file name.
        string bundleUrl = BaseUrl(bundle.Name);
        string bundleDirectory = bundleUrl[..(bundleUrl.LastIndexOf('/') + 1)];
        List<(string, string)> files =
            [.. bundle.SourceFiles.Select(sourceUrl =>
                (BundleAddress.MakeRelative(sourceUrl, bundleDirectory), ReadSourceFile(bundle.Name, sourceUrl)))];

        (string content, string? map) =
            ScriptMapMinifier.Minify(BundleAddress.ScriptFileName(bundle.Name), files, options.ScriptSettings, ConcatenationToken);

        return (content, map ?? string.Empty);
    }
}
