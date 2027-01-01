namespace DragonBundles;

sealed class NUglifyStyleTransform(CssSettings? settings = null) : IBundleTransform
{
    readonly CssSettings _settings = settings ?? new CssSettings();

    public void Process(BundleContext context, BundleResponse response)
    {
        UglifyResult result = Uglify.Css(response.Content, _settings);
        response.Content = result.HasErrors ? MinifyEachFile(response, result) : result.Code;
        response.ContentType = "text/css";
    }

    // Only reached when the bundle as a whole doesn't parse: minify its files one by one, and serve the ones that don't
    // parse as written (ADR 0023).
    string MinifyEachFile(BundleResponse response, UglifyResult whole)
    {
        List<BundleFile> files = [.. response.Files ?? []];
        return files.Count == 0
            ? ParseErrorComment.For(null, whole.Errors) + response.Content
            : string.Join(Environment.NewLine, files.Select(file =>
            {
                string source = file.ApplyTransforms();
                UglifyResult result = Uglify.Css(source, _settings);
                return result.HasErrors
                    ? ParseErrorComment.For(VirtualPathUtility.ToAbsolute(file.IncludedVirtualPath), result.Errors) + source
                    : result.Code;
            }));
    }
}
