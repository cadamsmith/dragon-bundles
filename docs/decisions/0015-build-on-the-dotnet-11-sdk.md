# 0015: build on the .NET 11 SDK; target frameworks unchanged

## Context

.NET 11 shipped on 2026-11-10 (runtime 11.0.0, SDK 11.0.100, per the official release index). SourceLink had been held
on 10.0.x because 11.x belongs with the .NET 11 SDK (#104). The SDK and the target frameworks are separate choices:
the SDK only builds, and the targets decide what consumers get.

## Decision

- `global.json` pins SDK 11.0.100 (`rollForward: latestMinor`), and `Microsoft.SourceLink.GitHub` is 11.0.100. CI,
  CodeQL and release install `11.0.x` next to the 8.0 and 10.0 runtimes the tests run on. Dependabot no longer holds
  back SourceLink majors.
- The target frameworks stay `net8.0;net10.0;net48` for 0.7.0. Adding `net11.0`, and dropping `net8.0` (out of support
  since November 2026), are package changes for a later release.
- SourceLink 11 lists `System.IO.Hashing` 11 as a package dependency, but its MSBuild tasks load their own copy from
  `tools/`. As a package it is only an unused compile reference, and it warns that it doesn't support `net8.0`. The
  library references it with `ExcludeAssets="all" PrivateAssets="all"`, which removes the reference and the warning;
  SourceLink still writes its JSON for every target.
- CI and release pack `src/DragonBundles/DragonBundles.csproj` instead of the solution: SDK 11 warns for each
  non-packable project in a solution-wide pack.

## Consequences

- Contributors need the .NET 11 SDK, plus the .NET 8 and .NET 10 runtimes for the tests.
- The package is unchanged for consumers: the same targets and the same dependencies, and nothing of
  `System.IO.Hashing`.
- The DB0001 analyzer reads Razor-generated code (ADR 0011). `MissingBundleNameAnalyzerTests` builds a real Razor
  project with the installed SDK, so it covers SDK 11's generator, and passes.

## Date

2026-12-06
