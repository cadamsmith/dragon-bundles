using System.Text;
using NUglify;
using NUglify.JavaScript;

namespace DragonBundles;

/// <summary>
/// Minifies an ordered set of JavaScript source files into a single bundle sharing one V3 source
/// map. TFM-neutral so both the ASP.NET Core provider (startup minification) and the classic
/// ASP.NET <c>IBundleTransform</c> (request-time minification) produce byte-identical output.
/// Pre-minified <c>.min.js</c> inputs pass through verbatim while the map's output-line counter is
/// kept aligned, so their offsets stay correct in the combined bundle.
/// </summary>
static class ScriptMapMinifier
{
    /// <summary>
    /// What both targets put between a bundle's files. The <c>;</c> keeps a file that starts with <c>(</c> from being a
    /// call on the previous file's last value. It gets a line of its own: after a <c>.min.js</c> that ends in
    /// <c>//# sourceMappingURL=...</c> with no line break, it would be part of that comment.
    /// </summary>
    public static readonly string Separator = Environment.NewLine + ";" + Environment.NewLine;

    /// <summary>
    /// Minifies <paramref name="files"/> (in order) into one bundle.
    /// </summary>
    /// <remarks>
    /// With <c>emitSourceMap</c> <see langword="false"/> (<c>BundlingOptions.EmitSourceMaps</c> off, #140): the same
    /// minified files, joined the same way, with no map and no comment, so the original sources aren't published.
    /// A file NUglify can't parse goes in as written, like a pre-minified one: what NUglify makes of it can be broken
    /// where the source wasn't (ADR 0023). <c>onUnparsed</c> gets its index and the errors, and returns text to put before
    /// it, or an empty string.
    /// </remarks>
    /// <returns>
    /// The minified bundle content — with a trailing <c>//# sourceMappingURL={bundleFileName}.map</c>
    /// comment when at least one file produced mappings — and the map JSON, or <c>null</c> when no
    /// file was minified (a bundle of only pre-minified files carries no map) or no map was asked for.
    /// </returns>
    public static (string Content, string? Map) Minify(
        string bundleFileName,
        IReadOnlyList<(string SourceUrl, string Content)> files,
        CodeSettings settings,
        string concatenationToken,
        bool emitSourceMap = true,
        Func<int, IReadOnlyList<UglifyError>, string>? onUnparsed = null)
    {
        // Minifying records mappings as it goes, and a failed file's can't be taken back, so start over without it.
        // Each pass rules out one more file; a bundle whose files all parse, nearly every one, takes one pass.
        Dictionary<int, string> unparsed = [];
        while (true)
        {
            if (TryMinify(bundleFileName, files, settings, concatenationToken, emitSourceMap, unparsed, out (int Index, UglifyError[] Errors) failed)
                is { } bundle)
            {
                return bundle;
            }

            unparsed[failed.Index] = onUnparsed?.Invoke(failed.Index, failed.Errors) ?? string.Empty;
        }
    }

    // unparsed: the files to pass through as written, by index, each with the text to put before it.
    // Returns null, and the file, when another one doesn't parse.
    static (string Content, string? Map)? TryMinify(
        string bundleFileName,
        IReadOnlyList<(string SourceUrl, string Content)> files,
        CodeSettings settings,
        string concatenationToken,
        bool emitSourceMap,
        Dictionary<int, string> unparsed,
        out (int Index, UglifyError[] Errors) failed)
    {
        failed = default;

        // bundleFileName is the bundle's last URL segment (BundleAddress.ScriptFileName): "app.min.js", or
        // "jquery" for a bundle served at a path. The map sits next to it, and the comment is relative to it.
        string mapFileName = $"{bundleFileName}.map";

        StringWriter mapWriter = new();
        V3SourceMap inner = new(mapWriter) { MakePathsRelative = false };
        DeferredSourceMap sourceMap = new(inner);
        sourceMap.StartPackage(bundleFileName, mapFileName);

        CodeSettings mapSettings = settings.Clone();
        if (emitSourceMap)
        {
            mapSettings.SymbolsMap = sourceMap;
        }

        StringBuilder output = new();
        bool hasMappings = false;
        for (int i = 0; i < files.Count; i++)
        {
            string sourceUrl = files[i].SourceUrl;
            string content = files[i].Content;

            bool isUnparsed = unparsed.TryGetValue(i, out string? prefix);
            if (isUnparsed)
            {
                output.Append(prefix);
                NotifyNewLines(sourceMap, prefix!);
            }

            if (isUnparsed || sourceUrl.EndsWith(".min.js", StringComparison.OrdinalIgnoreCase))
            {
                // Pre-minified, or not parsed: pass through verbatim (no mappings), but keep the map's output
                // line counter aligned by notifying it of every newline we append.
                output.Append(content);
                NotifyNewLines(sourceMap, content);
            }
            else
            {
                UglifyResult minified = Uglify.Js(content, sourceUrl, mapSettings);
                if (minified.HasErrors)
                {
                    failed = (i, [.. minified.Errors.Where(e => e.IsError)]);
                    return null;
                }

                output.Append(minified.Code);
                hasMappings = true;
            }

            if (i < files.Count - 1)
            {
                output.Append(concatenationToken);
                NotifyNewLines(sourceMap, concatenationToken);
            }
        }

        sourceMap.EndPackage();
        sourceMap.Dispose(); // flushes the map JSON to mapWriter

        // Only attach a map when at least one file was actually minified; a bundle of only
        // pre-minified files has no mappings and must pass through verbatim.
        string result = output.ToString();
        string? map = null;
        if (hasMappings && emitSourceMap)
        {
            result += Environment.NewLine + "//# sourceMappingURL=" + mapFileName;
            map = mapWriter.ToString();
        }

        return (result, map);
    }

    static void NotifyNewLines(DeferredSourceMap sourceMap, string text)
    {
        foreach (char c in text)
        {
            if (c == '\n')
            {
                sourceMap.NewLineInsertedInOutput();
            }
        }
    }
}
