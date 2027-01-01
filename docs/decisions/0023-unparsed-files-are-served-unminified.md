# 0023: a file NUglify can't parse is served unminified, and reported

## Context

NUglify returns code even for a source it couldn't parse, and puts the errors in its result. Nothing read them: a script
with a syntax error was served as the broken text NUglify recovered (`function a(){1+}`), with a valid `?v=` and
integrity and no word anywhere.

It isn't only broken files. Of the 4,734 unminified scripts and stylesheets in the legacy apps of
[quelvo-corpus](https://github.com/cadamsmith/quelvo-corpus), NUglify 1.24.1 reports errors in 7. One is valid JavaScript (Umbraco's block list
controller); five are stylesheets with a slip a browser skips over, such as a stray token. Those sites work.

System.Web.Optimization's minifiers served the whole bundle unminified when they found errors, with the errors in a
comment at the top.

## Decision

- **The file is served as written**, like a `.min` one. The bundle's other files are still minified, and mapped.
- **ASP.NET Core logs an error** for each such file when a build is published: the bundle, the file, NUglify's first
  error with its line and column, and how many there are. At startup, after an edit, and for a bundle URL requested in
  Development.
- **classic ASP.NET puts the errors in a comment before the file**, as System.Web did at the top of the bundle. It has no
  logger to write to. A style bundle is still minified as a whole, and file by file only when that fails.
- **It doesn't throw at startup.** That would stop a migrated app that worked on System.Web, over a file browsers accept.
- **An edit that adds a syntax error is published too**, by the same rule. Keeping the last good build instead would
  freeze a bundle with a file NUglify never parses: no later edit would show.
- NUglify's `IgnoreErrorList` and `IgnoreAllErrors`, on `ScriptSettings` and `StyleSettings`, still decide what counts as
  an error.

## Consequences

- A script that really is broken still breaks its bundle in the browser, as it did on System.Web, but now it is reported.
- A stylesheet with an unclosed brace swallows the rules of the files after it, as on System.Web; NUglify used to close
  it.
- The unminified file's comments and formatting are public.
- Tests: `UnparsedFileTests` (ASP.NET Core), `ScriptMapMinifierTests`, and `NUglifyTransformTests` and
  `HotReloadTests.ASyntaxError_ServesTheFileUnminified_WithAComment` (net48).

## Date

2027-01-01
