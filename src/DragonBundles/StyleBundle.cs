namespace DragonBundles;

// rebasesUrlsIn: whether a source file's relative url()s are rebased (#123, ADR 0013).
sealed class StyleBundle(string name, List<string> sourceFiles, Func<string, bool> rebasesUrlsIn) : Bundle(name, sourceFiles)
{
    public StyleBundle(string name, List<string> sourceFiles) : this(name, sourceFiles, _ => true)
    {
    }

    public Func<string, bool> RebasesUrlsIn { get; } = rebasesUrlsIn;
}
