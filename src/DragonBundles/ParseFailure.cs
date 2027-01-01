namespace DragonBundles;

/// <summary>A source file NUglify couldn't parse, which its bundle therefore serves unminified (ADR 0023).</summary>
/// <param name="SourceUrl">The file.</param>
/// <param name="Errors">NUglify's errors, at least one.</param>
sealed record ParseFailure(string SourceUrl, IReadOnlyList<UglifyError> Errors);

static partial class ParseFailureLog
{
    public static void Report(this ILogger logger, string bundle, IEnumerable<ParseFailure> failures)
    {
        foreach (ParseFailure failure in failures)
        {
            UglifyError first = failure.Errors[0];
            logger.ServedUnminified(
                bundle, failure.SourceUrl, first.StartLine, first.StartColumn, first.ErrorCode, first.Message, failure.Errors.Count);
        }
    }

    [LoggerMessage(2, LogLevel.Error,
        "Bundle '{Bundle}' serves '{Source}' unminified: NUglify can't parse it. Line {Line}, column {Column}: {Code} {Error} ({Count} errors in all)")]
    static partial void ServedUnminified(
        this ILogger logger, string bundle, string source, int line, int column, string code, string error, int count);
}
