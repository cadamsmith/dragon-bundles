using System.Diagnostics.CodeAnalysis;
using Microsoft.AspNetCore.StaticFiles;

namespace DragonBundles;

/// <summary>Extension methods for registering DragonBundles with ASP.NET Core.</summary>
public static class BundlingExtensions
{
    /// <summary>Registers DragonBundles services with the dependency injection container.</summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configure">Optional callback to configure minification settings (see <see cref="BundlingOptions"/>).</param>
    public static IServiceCollection AddBundling(this IServiceCollection services, Action<BundlingOptions>? configure = null)
    {
        BundlingOptions options = new();
        configure?.Invoke(options);

        services.AddSingleton(options);
        services.AddSingleton<BundleSourceRoot>();
        services.AddSingleton<StyleBundleProvider>();
        services.AddSingleton<ScriptBundleProvider>();

        // IBundleUrls prefixes the current request's PathBase, read through the accessor (ADR 0012).
        services.AddHttpContextAccessor();
        services.AddSingleton<IBundleUrls, BundleUrls>();
        return services;
    }

    /// <summary>
    /// Configures bundles and adds the DragonBundles static file middleware.
    /// In non-Development environments, bundles are minified at startup and re-minified automatically when source files change.
    /// </summary>
    public static IApplicationBuilder UseBundling(this IApplicationBuilder app, Action<IBundleConfigurator> configure)
    {
        StyleBundleProvider styles = app.ApplicationServices.GetRequiredService<StyleBundleProvider>();
        ScriptBundleProvider scripts = app.ApplicationServices.GetRequiredService<ScriptBundleProvider>();
        IWebHostEnvironment webEnv = app.ApplicationServices.GetRequiredService<IWebHostEnvironment>();

        BundleSourceRoot sourceRoot = app.ApplicationServices.GetRequiredService<BundleSourceRoot>();

        configure(new BundleConfigurator(styles, scripts));
        WarnAboutIgnoredImports(
            styles, sourceRoot, app.ApplicationServices.GetService<ILogger<StyleBundleProvider>>() ?? NullLogger<StyleBundleProvider>.Instance);

        // Sources read from outside the web root (BundlingOptions.SourceRoot) are served too, but only the folders the
        // bundles need, after wwwroot, so a file moved there wins (ADR 0014).
        List<IFileProvider> fileProviders = [styles, scripts, webEnv.WebRootFileProvider];
        if (!sourceRoot.IsWebRoot)
        {
            fileProviders.Add(new SourceFoldersFileProvider(sourceRoot.FileProvider, NeededPaths(styles, scripts, sourceRoot)));
        }

        FileExtensionContentTypeProvider extensions = new();
        extensions.Mappings[".map"] = "application/json";
        BundleContentTypeProvider contentTypeProvider = new(styles, scripts, extensions);

        app.UseStaticFiles(new StaticFileOptions
        {
            FileProvider = new CompositeFileProvider(fileProviders),
            ContentTypeProvider = contentTypeProvider,
            OnPrepareResponse = ctx =>
            {
                // Only a bundle requested at its current ?v= may be cached as immutable: that URL will never
                // serve other bytes. Anything else (no ?v=, a stale ?v= from a page rendered before a rebuild,
                // a source map, which is named after the bundle) must be revalidated, or a cache would keep
                // the wrong bytes for a year. See docs/decisions/0005-core-bundle-builds-are-published-atomically.md.
                string path = ctx.Context.Request.Path.Value ?? string.Empty;
                string? version = ctx.Context.Request.Query["v"];
                // Bundles served at a path (#79) can live anywhere, so ask the providers rather than test a prefix;
                // plain static files are left alone.
                bool isBundle = styles.ContentTypeFor(path) is not null || scripts.ContentTypeFor(path) is not null;
                if (!webEnv.IsDevelopment() && isBundle)
                {
                    bool current = styles.IsCurrentVersion(path, version) || scripts.IsCurrentVersion(path, version);
                    ctx.Context.Response.Headers.CacheControl = current
                        ? "public, max-age=31536000, immutable"
                        : "no-cache";
                }
            }
        });

        return app;
    }

    // In Development too, where each file has its own tag and its @import still works: that's where it is best noticed.
    static void WarnAboutIgnoredImports(StyleBundleProvider styles, BundleSourceRoot root, ILogger logger)
    {
        foreach (StyleBundle bundle in styles.Bundles)
        {
            IEnumerable<(string, string)> files = bundle.SourceFiles
                .Select(url => (Url: url, Path: Path.Combine(root.Path, url.TrimStart('/'))))
                .Where(f => File.Exists(f.Path))
                .Select(f => (f.Url, File.ReadAllText(f.Path)));
            foreach (string source in CssImports.Ignored(files))
            {
                logger.ImportIgnored(bundle.Name, source);
            }
        }
    }

    // What a page that uses the bundles requests from the source root: every source file, and every file a style
    // source's relative url() points at. A stylesheet that can't be read yet (Development) contributes only itself.
    // A url() is resolved from the stylesheet's folder, where a rebased one points and where Development's per-file
    // tag serves it from. One the bundle keeps as written is also resolved from the bundle's URL, where the browser
    // requests it in production (#134, ADR 0014).
    static IEnumerable<string> NeededPaths(StyleBundleProvider styles, ScriptBundleProvider scripts, BundleSourceRoot root)
    {
        IEnumerable<string> sources = styles.Bundles.Concat<Bundle>(scripts.Bundles).SelectMany(b => b.SourceFiles)
            .Select(url => "/" + url.TrimStart('/'));
        IEnumerable<string> cssTargets = styles.Bundles.SelectMany(b => b.SourceFiles.SelectMany(url =>
        {
            string path = Path.Combine(root.Path, url.TrimStart('/'));
            if (!File.Exists(path))
            {
                return [];
            }

            string css = File.ReadAllText(path);
            IEnumerable<string> targets = CssUrlRebaser.RelativeTargets(css, url);
            return b.RebasesUrlsIn(url) ? targets : targets.Concat(CssUrlRebaser.RelativeTargets(css, styles.BaseUrl(b.Name)));
        }));
        return sources.Concat(cssTargets);
    }

    // Bundles first (a bundle served at a path such as /bundles/jquery has no extension), then file extensions.
    sealed class BundleContentTypeProvider(
        StyleBundleProvider styles, ScriptBundleProvider scripts, IContentTypeProvider extensions) : IContentTypeProvider
    {
        public bool TryGetContentType(string subpath, [MaybeNullWhen(false)] out string contentType)
        {
            contentType = styles.ContentTypeFor(subpath) ?? scripts.ContentTypeFor(subpath);
            return contentType is not null || extensions.TryGetContentType(subpath, out contentType);
        }
    }
}
