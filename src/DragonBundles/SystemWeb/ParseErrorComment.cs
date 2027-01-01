using System.Text;

namespace DragonBundles;

/// <summary>
/// The comment in front of a source NUglify couldn't parse, which is served unminified (ADR 0023). classic ASP.NET has no
/// logger to report to, and System.Web.Optimization's own minifiers reported their errors this way.
/// </summary>
static class ParseErrorComment
{
    /// <param name="sourceUrl">The file, or <see langword="null"/> when only the whole bundle's text is known.</param>
    /// <param name="errors">What NUglify reported; warnings are left out.</param>
    public static string For(string? sourceUrl, IEnumerable<UglifyError> errors)
    {
        StringBuilder text = new();
        text.Append("DragonBundles: ").Append(sourceUrl ?? "this bundle").Append(" is served unminified, because NUglify can't parse it.\n");
        foreach (UglifyError error in errors.Where(e => e.IsError))
        {
            text.Append('(').Append(error.StartLine).Append(',').Append(error.StartColumn).Append("): ")
                .Append(error.ErrorCode).Append(' ').Append(error.Message).Append('\n');
        }

        // A message can quote the source: don't let it end the comment.
        return "/* " + text.ToString().Replace("*/", "* /") + "*/\n";
    }
}
