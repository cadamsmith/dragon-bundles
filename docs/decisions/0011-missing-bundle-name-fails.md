# 0011: a bundle tag helper without a name fails the build, and throws if rendered

## Context

`<script-bundle nam="~/bundles/site" />` compiled and rendered nothing (#120). Two platform facts:

- Razor binds a tag helper to its element whether or not the element has the helper's attributes, unless
  `HtmlTargetElement.Attributes` lists them.
- Razor doesn't enforce C#'s `required` on tag helper properties. The generated code creates the helper with
  `CreateTagHelper<T>()` and assigns each attribute present, so `required string Name` was simply never set.

Adding `Attributes = "name"` to `HtmlTargetElement` would only change where it goes silent: the element would no longer
be bound and would be written to the page as an unknown `<script-bundle>` tag.

## Decision

- **At render time**, both tag helpers throw `InvalidOperationException` when `name` is missing, empty or whitespace.
  The message names the element and the view (`ViewContext.ExecutingFilePath`, so a layout or partial is named, not
  the page), and lists the element's other attributes, where a misspelt `name` shows up.
  `Name` is now `string?`, without `required`, since nothing enforced it.
- **At build time**, the package ships a Roslyn analyzer, **DB0001** (error), in `analyzers/dotnet/cs`
  (`src/DragonBundles.Analyzers`, netstandard2.0 and Roslyn 4.8 so the .NET 8 SDK can load it). It reads the C# the
  Razor source generator emits: after each `CreateTagHelper<ScriptTagHelper>()` / `<StyleTagHelper>()`, an assignment
  to `Name` must come before `__tagHelperRunner.RunAsync`. The diagnostic names the view and which element of its kind
  it is ("the 2nd `<script-bundle>` in /Views/Shared/_Layout.cshtml"). Razor emits that code under `#line hidden`, so
  the diagnostic's location is the generated `.g.cs` file, not the `.cshtml` line.
- If the generated code doesn't have that shape (a future SDK's Razor generator), the analyzer reports nothing rather
  than guess; the render-time exception still applies.

## Consequences

- A missing name fails `dotnet build` for views compiled at build time, which is the default.
- Views compiled at runtime (`AddRazorRuntimeCompilation`), or Razor that isn't compiled by the project's build, never
  run the analyzer. They get the exception on first render.
- The analyzer relies on an implementation detail of the Razor generator. `MissingBundleNameAnalyzerTests` builds a
  real Razor project with the installed SDK on every test run, so a change in that shape shows up as a failing test,
  and an SDK update (#104) re-checks it.
- The Roslyn 4.8 reference is a ceiling for every SDK the package supports: an analyzer built against a newer
  compiler is skipped with warning CS9057 by an older SDK, which loses DB0001 and fails any build with
  `TreatWarningsAsErrors`. 0.7.0 shipped that way after a Dependabot bump (#135). Dependabot now ignores
  `Microsoft.CodeAnalysis.*`, and CI builds a consumer app against the packed package with the .NET 8 and .NET 10 SDKs
  (`eng/check-package-consumer.sh`).
- Unknown bundle names (a `name` that was never registered) are not covered here.

## Date

2026-12-06
