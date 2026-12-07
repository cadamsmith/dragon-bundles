namespace DragonBundles;

/// <summary>
/// The <c>name</c> of a <c>&lt;script-bundle&gt;</c> or <c>&lt;style-bundle&gt;</c>, checked at render time. Razor
/// binds the element whether or not it has a <c>name</c>, and doesn't enforce C#'s <c>required</c> on tag helper
/// properties, so a missing name would otherwise render nothing (#120, ADR 0011).
/// </summary>
static class BundleElementName
{
    public static string Require(string? name, string element, string registerMethod, ViewContext? viewContext,
        TagHelperOutput output)
    {
        if (!string.IsNullOrWhiteSpace(name))
        {
            return name;
        }

        string where = viewContext?.ExecutingFilePath is { Length: > 0 } path ? $" in {path}" : string.Empty;
        string problem = name is null ? "has no name attribute" : "has an empty name attribute";

        // A misspelt "name" is left unbound, so it is among the output's attributes: show it.
        string others = output.Attributes.Count > 0
            ? $" Its other attributes: {string.Join(", ", output.Attributes.Select(a => a.Name))}."
            : string.Empty;

        throw new InvalidOperationException(
            $"<{element}>{where} {problem}.{others} Set name to a bundle registered with {registerMethod}, " +
            $"e.g. <{element} name=\"~/bundles/site\" />.");
    }
}
