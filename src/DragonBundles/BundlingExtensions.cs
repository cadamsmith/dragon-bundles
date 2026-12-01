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
        services.AddSingleton<StyleBundleProvider>();
        services.AddSingleton<ScriptBundleProvider>();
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

        configure(new BundleConfigurator(styles, scripts));

        FileExtensionContentTypeProvider contentTypeProvider = new();
        contentTypeProvider.Mappings[".map"] = "application/json";

        app.UseStaticFiles(new StaticFileOptions
        {
            FileProvider = new CompositeFileProvider(styles, scripts, webEnv.WebRootFileProvider),
            ContentTypeProvider = contentTypeProvider,
            OnPrepareResponse = ctx =>
            {
                // Only a bundle requested at its current ?v= may be cached as immutable: that URL will never
                // serve other bytes. Anything else (no ?v=, a stale ?v= from a page rendered before a rebuild,
                // a source map, which is named after the bundle) must be revalidated, or a cache would keep
                // the wrong bytes for a year. See docs/decisions/0005-core-bundle-builds-are-published-atomically.md.
                string path = ctx.Context.Request.Path.Value ?? string.Empty;
                string? version = ctx.Context.Request.Query["v"];
                if (!webEnv.IsDevelopment() && ctx.Context.Request.Path.StartsWithSegments("/bundles"))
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
}
