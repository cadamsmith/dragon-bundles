namespace DragonBundles;

/// <param name="name">The bundle's key.</param>
/// <param name="sourceFiles">Its resolved source URLs.</param>
/// <param name="cdn">Its CDN copy and fallback, or <see langword="null"/> (#139, ADR 0021).</param>
sealed class ScriptBundle(string name, List<string> sourceFiles, ScriptBundleOptions? cdn = null) : Bundle(name, sourceFiles)
{
    public ScriptBundleOptions? Cdn { get; } = cdn;
}
