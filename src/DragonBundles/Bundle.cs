namespace DragonBundles;

abstract class Bundle(string name, List<string> sourceFiles)
{
    BundleBuild _build = BundleBuild.Empty;

    public string Name { get; } = name;
    public List<string> SourceFiles { get; } = sourceFiles;

    /// <summary>
    /// The published build. Always replaced as a whole and never mutated, so a reader that takes it once sees the
    /// content, source map, version and integrity of one and the same build
    /// (docs/decisions/0005-core-bundle-builds-are-published-atomically.md).
    /// </summary>
    public BundleBuild Build
    {
        get => Volatile.Read(ref _build);
        set => Volatile.Write(ref _build, value);
    }
}

/// <summary>One immutable build of a bundle: what is served, and the hashes derived from exactly those bytes.</summary>
sealed record BundleBuild(string Content, string SourceMap, string Version, string Integrity, DateTimeOffset LastModified)
{
    public static BundleBuild Empty { get; } = new(string.Empty, string.Empty, string.Empty, string.Empty, DateTimeOffset.MinValue);

    /// <summary>
    /// Builds a snapshot from minified content: hashes the UTF-8 bytes once into both the 8-char cache-busting
    /// version and the SRI integrity.
    /// </summary>
    public static BundleBuild From(string content, string sourceMap)
    {
        if (content.Length == 0)
        {
            return Empty with { SourceMap = sourceMap, LastModified = DateTimeOffset.UtcNow };
        }

        byte[] bytes = Encoding.UTF8.GetBytes(content);
        string version = Convert.ToHexString(SHA256.HashData(bytes))[..8].ToLowerInvariant();
        return new BundleBuild(content, sourceMap, version, SriHash.Compute(bytes), DateTimeOffset.UtcNow);
    }
}
