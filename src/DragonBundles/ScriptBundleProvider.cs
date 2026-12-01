namespace DragonBundles;

sealed class ScriptBundleProvider(IWebHostEnvironment env, BundlingOptions options) : BundleProvider<ScriptBundle>(env, "/bundles/js/")
{
    protected override string ContentType => "text/javascript";
    protected override string Extension => "js";
    protected override string ConcatenationToken => ";" + Environment.NewLine;
    protected override ScriptBundle Create(string name, List<string> sourceFiles) => new(name, sourceFiles);

    protected override (string Content, string SourceMap) BuildContent(ScriptBundle bundle)
    {
        List<(string, string)> files =
            [.. bundle.SourceFiles.Select(sourceUrl => (sourceUrl, ReadSourceFile(bundle.Name, sourceUrl)))];

        (string content, string? map) =
            ScriptMapMinifier.Minify(BundleAddress.ScriptFileName(bundle.Name), files, options.ScriptSettings, ConcatenationToken);

        return (content, map ?? string.Empty);
    }
}
