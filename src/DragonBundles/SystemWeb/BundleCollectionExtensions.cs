using System.Runtime.CompilerServices;
using System.Web.Routing;

namespace DragonBundles;

/// <summary>Extension methods for registering DragonBundles with <c>System.Web.Optimization</c>.</summary>
public static class BundleCollectionExtensions
{
    // Options are associated with a specific BundleCollection instance rather than held statically,
    // so configuration doesn't leak across collections (mirrors the per-container options on
    // ASP.NET Core). Configure before registering bundles.
    static readonly ConditionalWeakTable<BundleCollection, BundlingOptions> _optionsTable = new();

    static readonly ConditionalWeakTable<Bundle, ScriptBundleOptions> _cdn = new();

    /// <summary>The CDN settings a script bundle was registered with, or <see langword="null"/> (#139).</summary>
    internal static ScriptBundleOptions? GetCdn(Bundle bundle) => _cdn.TryGetValue(bundle, out ScriptBundleOptions? cdn) ? cdn : null;

    // The options configured for a collection; HtmlHelperExtensions reads BundleTable.Bundles' to render tags.
    internal static BundlingOptions GetOptions(BundleCollection bundles) => _optionsTable.GetOrCreateValue(bundles);

    // Classic `this` extension methods, not a C# 14 `extension` block: the net48 public API is consumed by older
    // compilers (see docs/decisions/0001-net48-public-api-uses-classic-extension-methods.md).

    /// <summary>Configures NUglify minification settings applied to all bundles registered on this collection.</summary>
    /// <param name="bundles">The bundle collection (usually <c>BundleTable.Bundles</c>).</param>
    /// <param name="configure">Callback to configure <see cref="BundlingOptions"/>.</param>
    public static BundleCollection ConfigureBundling(this BundleCollection bundles, Action<BundlingOptions> configure)
    {
        configure(_optionsTable.GetOrCreateValue(bundles));
        return bundles;
    }

    /// <summary>The virtual path a bundle is registered at: the name itself when it is a path (#79), otherwise under
    /// <c>~/bundles/css/</c> or <c>~/bundles/js/</c>.</summary>
    internal static string VirtualPath(string name, bool css) =>
        BundleAddress.IsPath(name)
            ? BundleAddress.ToAppRelative(name)
            : (css ? "~/bundles/css/" : "~/bundles/js/") + name;

    /// <summary>Registers a CSS bundle using NUglify minification.</summary>
    /// <param name="bundles">The bundle collection (usually <c>BundleTable.Bundles</c>).</param>
    /// <param name="name">
    /// Bundle name, served at <c>~/bundles/css/{name}</c>; or a path such as <c>~/Content/css</c>, served at exactly
    /// that path (the URL a <c>BundleConfig</c> used).
    /// </param>
    /// <param name="files">Source file virtual paths (e.g. <c>~/Content/site.css</c>).</param>
    public static BundleCollection AddStyleBundle(this BundleCollection bundles, string name, params string[] files) =>
        AddStyleBundle(bundles, name, _ => { }, files);

    /// <summary>Registers a CSS bundle with settings of its own, such as keeping its <c>url()</c>s as written.</summary>
    /// <param name="bundles">The bundle collection (usually <c>BundleTable.Bundles</c>).</param>
    /// <param name="name">Bundle name or path, as for the other overload.</param>
    /// <param name="configure">Sets the bundle's <see cref="StyleBundleOptions"/>.</param>
    /// <param name="files">Source file virtual paths (e.g. <c>~/Content/site.css</c>).</param>
    public static BundleCollection AddStyleBundle(this BundleCollection bundles, string name,
        Action<StyleBundleOptions> configure, params string[] files)
    {
        StyleBundleOptions bundleOptions = new();
        configure(bundleOptions);

        StyleBundle bundle = new(Register(name, css: true));
        ApplyOrdering(bundle, _optionsTable.GetOrCreateValue(bundles));
        bundle.Transforms.Clear();
        bundle.Transforms.Add(new NUglifyStyleTransform(_optionsTable.GetOrCreateValue(bundles).StyleSettings));

        // One transform for every file: it decides per file, including each file a wildcard or {version} matched
        // (ADR 0013). System.Web resolves those lazily, so KeepUrlsIn can't be checked against them here.
        RebaseCssUrlTransform rebase = new(bundle.Path, bundleOptions.RebasesUrlsIn());
        foreach (string file in Sources(name, files))
        {
            bundle.Include(file, rebase);
        }

        bundles.Add(bundle);
        return bundles;
    }

    /// <summary>Registers a JavaScript bundle using NUglify minification.</summary>
    /// <param name="bundles">The bundle collection (usually <c>BundleTable.Bundles</c>).</param>
    /// <param name="name">
    /// Bundle name, served at <c>~/bundles/js/{name}</c>; or a path such as <c>~/bundles/jquery</c>, served at exactly
    /// that path, with its source map at <c>{path}.map</c>.
    /// </param>
    /// <param name="files">Source file virtual paths (e.g. <c>~/Scripts/app.js</c>).</param>
    public static BundleCollection AddScriptBundle(this BundleCollection bundles, string name, params string[] files) =>
        AddScriptBundle(bundles, name, _ => { }, files);

    /// <summary>Registers a JavaScript bundle with settings of its own, such as a CDN copy to load instead.</summary>
    /// <param name="bundles">The bundle collection (usually <c>BundleTable.Bundles</c>).</param>
    /// <param name="name">Bundle name or path, as for the other overload.</param>
    /// <param name="configure">Sets the bundle's <see cref="ScriptBundleOptions"/>.</param>
    /// <param name="files">Source file virtual paths (e.g. <c>~/Scripts/app.js</c>).</param>
    public static BundleCollection AddScriptBundle(this BundleCollection bundles, string name,
        Action<ScriptBundleOptions> configure, params string[] files)
    {
        ScriptBundleOptions bundleOptions = new();
        configure(bundleOptions);
        bundleOptions.Validate(name);

        string virtualPath = Register(name, css: false);
        BundlingOptions options = _optionsTable.GetOrCreateValue(bundles);
        ScriptBundle bundle = new(virtualPath);
        ApplyOrdering(bundle, options);
        bundle.Transforms.Clear();
        string mapKey = BundleAddress.IsPath(name) ? virtualPath : name;
        bundle.Transforms.Add(new NUglifyScriptTransform(mapKey, options.ScriptSettings, options.EmitSourceMaps));
        foreach (string file in Sources(name, files))
        {
            bundle.Include(file);
        }

        bundles.Add(bundle);

        // Not System.Web's own Bundle.CdnPath: with UseCdn on, Scripts.Url would return the CDN's URL, and the fallback
        // and the SRI hash need the local bundle's (ADR 0021). HtmlHelperExtensions renders the CDN tags.
        if (!string.IsNullOrEmpty(bundleOptions.CdnPath))
        {
            _cdn.Add(bundle, bundleOptions.Snapshot());
        }

        if (!options.EmitSourceMaps)
        {
            // No map to serve (#140). The shared route may exist for another collection's bundles; it 404s for this
            // one, which stores no map.
        }
        else if (BundleAddress.IsPath(name))
        {
            EnsurePathSourceMapRoute(virtualPath);
        }
        else
        {
            EnsureSourceMapRoute();
        }

        return bundles;
    }

    /// <summary>
    /// The source files System.Web.Optimization bundles for <paramref name="name"/>, in the order it bundles them,
    /// app-relative (<c>~/Scripts/app.js</c>): after its file ordering (unless <c>PreserveFileOrder</c>), wildcards,
    /// <c>{version}</c> tokens and, with optimizations on, a <c>.min.js</c> it serves in place of a listed file. Compare
    /// it with <c>BundleReference.Files</c> from <c>IBundleUrls</c> on ASP.NET Core (#124).
    /// </summary>
    /// <param name="bundles">The bundle collection (usually <c>BundleTable.Bundles</c>).</param>
    /// <param name="name">
    /// The name or path the bundle was registered with. A plain name used for both a style and a script bundle is
    /// ambiguous: pass the bundle's path instead (<c>~/bundles/css/{name}</c> or <c>~/bundles/js/{name}</c>).
    /// </param>
    /// <exception cref="InvalidOperationException">Called outside a request, or no bundle has that name.</exception>
    public static IReadOnlyList<string> ResolvedFiles(this BundleCollection bundles, string name)
    {
        HttpContext context = HttpContext.Current
            ?? throw new InvalidOperationException("ResolvedFiles resolves files as a request would: call it during one.");
        Bundle bundle = FindBundle(bundles, name);

        // The files of the response the bundle handler serves, the ones its transforms minified. Bundle.EnumerateFiles
        // is too early: it lists files before System.Web orders them and substitutes .min files. VirtualFile is the file
        // read, not the one listed.
        BundleResponse response = CachedBundleResponse.Get(bundle, bundles, bundle.Path, context);
        return [.. response.Files.Select(f => VirtualPathUtility.ToAppRelative(f.VirtualFile.VirtualPath))];
    }

    static Bundle FindBundle(BundleCollection bundles, string name)
    {
        if (BundleAddress.IsPath(name))
        {
            return bundles.GetBundleFor(BundleAddress.ToAppRelative(name)) ?? throw UnknownBundle(name);
        }

        Bundle? style = bundles.GetBundleFor(VirtualPath(name, css: true));
        Bundle? script = bundles.GetBundleFor(VirtualPath(name, css: false));
        if (style is not null && script is not null)
        {
            throw new InvalidOperationException(
                $"'{name}' names a style and a script bundle: pass \"{VirtualPath(name, css: true)}\" or \"{VirtualPath(name, css: false)}\".");
        }

        return style ?? script ?? throw UnknownBundle(name);
    }

    // A "folder/**/*.js" pattern, as ASP.NET Core writes IncludeDirectory with subfolders, becomes one Include per
    // folder (#106, ADR 0019); anything else goes to System.Web as written.
    static IEnumerable<string> Sources(string name, string[] files) =>
        files.SelectMany(f => RecursivePattern.IsRecursive(f)
            ? RecursivePattern.Expand(name, f, BundleTable.VirtualPathProvider)
            : [f]);

    static InvalidOperationException UnknownBundle(string name) =>
        new($"No bundle named '{name}' is registered. Register it with AddStyleBundle or AddScriptBundle.");

    // PreserveFileOrder (#93): replace the default orderer, which applies BundleCollection.FileSetOrderList, with
    // one that keeps the listed order. See docs/decisions/0008-preserve-file-order.md.
    static void ApplyOrdering(Bundle bundle, BundlingOptions options)
    {
        if (options.PreserveFileOrder)
        {
            bundle.Orderer = ListedOrderOrderer.Instance;
        }
    }

    static string Register(string name, bool css)
    {
        if (BundleAddress.IsPath(name))
        {
            BundleAddress.Validate(name);
        }

        return VirtualPath(name, css);
    }

    static readonly object _sourceMapRouteLock = new();
    static bool _sourceMapRouteRegistered;
    static readonly HashSet<string> _pathSourceMapRoutes = new(StringComparer.OrdinalIgnoreCase);

    // One route per script bundle served at a path: "{path}.map" (e.g. bundles/jquery.map), which is where the
    // bundle's `//# sourceMappingURL=jquery.map` comment resolves. Inserted at index 0, like the shared route.
    static void EnsurePathSourceMapRoute(string virtualPath)
    {
        lock (_sourceMapRouteLock)
        {
            if (!_pathSourceMapRoutes.Add(virtualPath))
            {
                return;
            }

            string url = BundleAddress.ToRootRelative(virtualPath).TrimStart('/') + ".map";
            Route route = new(url, new FixedSourceMapRouteHandler(virtualPath));
            using (RouteTable.Routes.GetWriteLock())
            {
                RouteTable.Routes.Insert(0, route);
            }
        }
    }

    // Registers a single route that serves every JS bundle's source map at
    // `bundles/js/{name}.min.js.map` — the path the browser resolves from the bundle's
    // `//# sourceMappingURL={name}.min.js.map` comment. Inserted at index 0 so it is matched before
    // a catch-all MVC route (which would otherwise bind it as controller=bundles/action=js).
    //
    // The flag is set only after the route is in the table, under a lock, so no caller can return from
    // AddScriptBundle before the route exists. (A compare-exchange that set the flag first let a concurrent
    // caller return early and see an empty route table.)
    static void EnsureSourceMapRoute()
    {
        lock (_sourceMapRouteLock)
        {
            if (_sourceMapRouteRegistered)
            {
                return;
            }

            Route route = new("bundles/js/{name}.min.js.map", new SourceMapRouteHandler());
            using (RouteTable.Routes.GetWriteLock())
            {
                RouteTable.Routes.Insert(0, route);
            }

            _sourceMapRouteRegistered = true;
        }
    }
}
