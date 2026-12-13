namespace DragonBundles;

/// <summary>Fluent interface for registering CSS and JavaScript bundles.</summary>
public interface IBundleConfigurator
{
    /// <summary>Registers a CSS bundle.</summary>
    /// <param name="name">Bundle name. Served at <c>/bundles/css/{name}.min.css</c> in production.</param>
    /// <param name="files">Source file paths relative to the web root. Glob patterns are supported.</param>
    IBundleConfigurator AddStyleBundle(string name, params string[] files);

    /// <summary>Registers a CSS bundle with settings of its own, such as keeping its <c>url()</c>s as written.</summary>
    /// <param name="name">Bundle name. Served at <c>/bundles/css/{name}.min.css</c> in production.</param>
    /// <param name="configure">Sets the bundle's <see cref="StyleBundleOptions"/>.</param>
    /// <param name="files">Source file paths relative to the web root. Glob patterns are supported.</param>
    /// <remarks>
    /// A default member, so a class of your own that implements this interface still compiles; it throws
    /// <see cref="NotSupportedException"/> unless that class overrides it.
    /// </remarks>
    IBundleConfigurator AddStyleBundle(string name, Action<StyleBundleOptions> configure, params string[] files) =>
        throw new NotSupportedException($"{GetType().Name} does not implement AddStyleBundle with StyleBundleOptions.");

    /// <summary>Registers a JavaScript bundle.</summary>
    /// <param name="name">Bundle name. Served at <c>/bundles/js/{name}.min.js</c> in production.</param>
    /// <param name="files">Source file paths relative to the web root. Glob patterns are supported.</param>
    IBundleConfigurator AddScriptBundle(string name, params string[] files);

    /// <summary>Registers a JavaScript bundle with settings of its own, such as a CDN copy to load instead.</summary>
    /// <param name="name">Bundle name. Served at <c>/bundles/js/{name}.min.js</c> in production.</param>
    /// <param name="configure">Sets the bundle's <see cref="ScriptBundleOptions"/>.</param>
    /// <param name="files">Source file paths relative to the web root. Glob patterns are supported.</param>
    /// <remarks>
    /// A default member, so a class of your own that implements this interface still compiles; it throws
    /// <see cref="NotSupportedException"/> unless that class overrides it.
    /// </remarks>
    IBundleConfigurator AddScriptBundle(string name, Action<ScriptBundleOptions> configure, params string[] files) =>
        throw new NotSupportedException($"{GetType().Name} does not implement AddScriptBundle with ScriptBundleOptions.");
}
