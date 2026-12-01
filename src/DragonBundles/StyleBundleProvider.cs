namespace DragonBundles;

sealed partial class StyleBundleProvider(IWebHostEnvironment env, BundlingOptions options) : BundleProvider<StyleBundle>(env, "/bundles/css/")
{
    [GeneratedRegex(@"url\(\s*(['""]?)([^'""\)\s]+)\1\s*\)")]
    private static partial Regex UrlPattern();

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

    // Relative url()s are rewritten relative to the *bundle's* URL, not made root-absolute: the bundle is served from
    // a different directory than its sources, and an app under a PathBase ("/myapp") serves everything one level
    // down, which a root-absolute "/css/img/x.png" would miss (#92). Root-absolute, protocol and fragment URLs in the
    // source are left exactly as written.
    protected override string TransformFileContent(string content, string sourceUrl, string bundleUrl)
    {
        string sourceDirectory = sourceUrl[..sourceUrl.LastIndexOf('/')] + "/";
        string bundleDirectory = bundleUrl[..bundleUrl.LastIndexOf('/')] + "/";
        return UrlPattern().Replace(content, m =>
        {
            string quote = m.Groups[1].Value;
            string url = m.Groups[2].Value;
            return $"url({quote}{RebaseUrl(url, sourceDirectory, bundleDirectory)}{quote})";
        });
    }

    static string RebaseUrl(string url, string sourceDirectory, string bundleDirectory)
    {
        if (string.IsNullOrEmpty(url) || url.StartsWith('/') || url.StartsWith('#') || url.Contains(':'))
        {
            return url;
        }

        return MakeRelative(NormalizePath(sourceDirectory + url), bundleDirectory);
    }

    // "/css/img/x.png" seen from "/bundles/css/" is "../../css/img/x.png".
    internal static string MakeRelative(string target, string fromDirectory)
    {
        string[] to = target.TrimStart('/').Split('/');
        string[] from = fromDirectory.Trim('/').Split('/', StringSplitOptions.RemoveEmptyEntries);

        int common = 0;
        while (common < from.Length && common < to.Length - 1
               && string.Equals(from[common], to[common], StringComparison.Ordinal))
        {
            common++;
        }

        IEnumerable<string> ups = Enumerable.Repeat("..", from.Length - common);
        return string.Join('/', ups.Concat(to.Skip(common)));
    }

    static string NormalizePath(string path)
    {
        List<string> segments = [];
        foreach (string segment in path.Split('/'))
        {
            if (segment == "..")
            {
                if (segments.Count > 1)
                {
                    segments.RemoveAt(segments.Count - 1);
                }
            }
            else if (segment != ".")
            {
                segments.Add(segment);
            }
        }

        return string.Join('/', segments);
    }
}
