namespace DragonBundles;

sealed class StyleBundleProvider(IWebHostEnvironment env, BundlingOptions options) : BundleProvider<StyleBundle>(env, "/bundles/css/")
{
    protected override string ContentType => "text/css";
    protected override string Extension => "css";
    protected override StyleBundle Create(string name, List<string> sourceFiles) => new(name, sourceFiles);

    protected override (string Content, string SourceMap) BuildContent(StyleBundle bundle)
    {
        string content = string.Join(ConcatenationToken, bundle.SourceFiles.Select(f =>
        {
            string source = ReadSourceFile(bundle.Name, f);
            return f.EndsWith(".min.css", StringComparison.OrdinalIgnoreCase)
                ? source
                : Uglify.Css(source, options.StyleSettings).Code;
        }));
        return (content, string.Empty);
    }

    // Relative url()s are rewritten relative to the bundle's URL (shared with net48), so they resolve under any
    // PathBase (#92, ADR 0007).
    protected override string TransformFileContent(string content, string sourceUrl, string bundleUrl) =>
        CssUrlRebaser.Rebase(content, sourceUrl, bundleUrl);
}
