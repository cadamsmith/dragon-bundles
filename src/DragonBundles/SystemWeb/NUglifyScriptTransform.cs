namespace DragonBundles;

// bundleName is the name passed to AddScriptBundle: a plain name, or an app-relative path ("~/bundles/jquery", #79).
// It keys the stored source map; BundleAddress.ScriptFileName derives the map's file name from it.
// emitSourceMap is BundlingOptions.EmitSourceMaps (#140): off, no map is stored and the bundle carries no comment.
sealed class NUglifyScriptTransform(string bundleName, CodeSettings? settings = null, bool emitSourceMap = true) : IBundleTransform
{
    // Match the ASP.NET Core target's ASI-safe token so both runtimes concatenate identically.
    static readonly string _concatenationToken = ScriptMapMinifier.Separator;

    readonly CodeSettings _settings = settings ?? new CodeSettings();

    internal bool EmitsSourceMap => emitSourceMap;

    public void Process(BundleContext context, BundleResponse response)
    {
        List<(string, string)>? files = ReadFiles(response);

        if (files is null || files.Count == 0)
        {
            // No per-file information available (e.g. a unit test that sets Content directly with
            // no Files). Minify the already-concatenated content; there is nothing to map.
            UglifyResult result = Uglify.Js(response.Content, _settings);
            response.Content = result.HasErrors
                ? ParseErrorComment.For(null, result.Errors) + response.Content
                : result.Code;
        }
        else
        {
            (string content, string? map) =
                ScriptMapMinifier.Minify(BundleAddress.ScriptFileName(bundleName), files, _settings, _concatenationToken, emitSourceMap,
                    (index, errors) => ParseErrorComment.For(files[index].Item1, errors));

            response.Content = content;
            if (map is not null)
            {
                SourceMapStore.Set(bundleName, map);
            }
        }

        response.ContentType = "text/javascript";
    }

    // Re-reads each included file (applying any item transforms) alongside its virtual path, so the
    // bundle can be re-minified per file with source-map offsets — System.Web hands the transform
    // the already-concatenated blob, which has lost the file boundaries a map needs.
    static List<(string, string)>? ReadFiles(BundleResponse response)
    {
        if (response.Files is null)
        {
            return null;
        }

        List<(string, string)> files = [];
        foreach (BundleFile file in response.Files)
        {
            // IncludedVirtualPath is app-relative (e.g. "~/Scripts/app.js"); "~" is meaningless to a
            // browser, so make it web-absolute ("/Scripts/app.js") — matching the ASP.NET Core map's
            // source style — so devtools can actually fetch the original file from static content.
            string sourceUrl = VirtualPathUtility.ToAbsolute(file.IncludedVirtualPath);
            files.Add((sourceUrl, file.ApplyTransforms()));
        }

        return files;
    }
}
