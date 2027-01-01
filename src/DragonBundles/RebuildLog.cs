namespace DragonBundles;

/// <summary>What the rebuild after a source change logs.</summary>
static partial class RebuildLog
{
    [LoggerMessage(1, LogLevel.Error,
        "Bundle '{Bundle}' was not rebuilt: a source file could not be read after {Attempts} attempts. The previous build is still served, until a source file changes again.")]
    public static partial void RebuildAbandoned(this ILogger logger, Exception exception, string bundle, int attempts);
}
