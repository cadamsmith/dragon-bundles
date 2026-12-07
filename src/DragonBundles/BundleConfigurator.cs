namespace DragonBundles;

sealed class BundleConfigurator(StyleBundleProvider styleProvider, ScriptBundleProvider scriptProvider)
    : IBundleConfigurator
{
    public IBundleConfigurator AddStyleBundle(string name, params string[] files)
    {
        styleProvider.Add(name, files);
        return this;
    }

    public IBundleConfigurator AddStyleBundle(string name, Action<StyleBundleOptions> configure, params string[] files)
    {
        StyleBundleOptions options = new();
        configure(options);
        styleProvider.Add(name, options, files);
        return this;
    }

    public IBundleConfigurator AddScriptBundle(string name, params string[] files)
    {
        scriptProvider.Add(name, files);
        return this;
    }
}
