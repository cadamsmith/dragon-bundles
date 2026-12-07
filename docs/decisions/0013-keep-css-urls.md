# 0013: style bundles can keep their url()s as written, per bundle or per file

## Context

DragonBundles rewrites every relative CSS `url()` relative to the bundle's URL (ADR 0007), so it points at the file it
pointed at from the source stylesheet. System.Web only did that for files included with `CssRewriteUrlTransform`; any
other file was served unchanged, so its `url()`s resolved against the bundle URL's folder (#123). When the bundle's
folder differs from the stylesheet's, the same registration resolves images and fonts to different URLs on
System.Web and on DragonBundles. The rewrite usually fixes a legacy bug, but a migration should only change behaviour
when asked to.

A `BundleConfig` decides this per file: `Include(file, new CssRewriteUrlTransform())` for some files, plain `Include`
for others, in the same bundle.

## Decision

- A TFM-neutral `StyleBundleOptions` (compiled into net48 too) with `RebaseUrls` (default `true`) and `KeepUrlsIn`
  (source files served as written although `RebaseUrls` is on). `RebaseUrls = false` covers the common case of a
  bundle that never used `CssRewriteUrlTransform`; `KeepUrlsIn` covers a mixed bundle.
- Both targets get the same overload, `AddStyleBundle(name, configure, params files)`. On net48 it is a classic
  extension method (ADR 0001); on ASP.NET Core it is a default interface member of `IBundleConfigurator`, so an existing
  implementation of the public interface still compiles (and throws `NotSupportedException` if called). The callback
  comes before `params files` so the file list stays as in the other overload, in any C# version.
- The decision is made per **resolved** file: on ASP.NET Core when the bundle is built, on net48 inside the item
  transform, which System.Web calls once per file a wildcard or `{version}` matched. `KeepUrlsIn` names those files by
  their own paths, `~/` or `/`, ignoring case.
- On ASP.NET Core a `KeepUrlsIn` entry that names none of the bundle's files throws at startup. net48 can't check it at
  registration: System.Web resolves the files lazily, per request.

## Consequences

- A migrated app can serve each stylesheet's `url()`s exactly as System.Web did. Rebasing stays the default.
- A kept `url()` resolves against the bundle's URL in production but against the stylesheet's own URL in Development
  (per-file tags), so the two can load different images. System.Web's debug mode diverged the same way.
- Kept `url()`s get none of ADR 0007's PathBase safety beyond what the author wrote: relative ones still work under a
  PathBase, root-absolute ones don't.
- Tests: `KeepCssUrlsTests` (ASP.NET Core), `RebaseCssUrlTransformTests` and `BundleCollectionExtensionsTests`
  (net48), `LiveSiteTests.StyleBundle_WithRebaseUrlsOff_ServesUrlsAsWritten` (System.Web), and the browser check
  compares `~/bundles/kept-urls` across IIS and Kestrel. Rebased, that bundle would read
  `url(../Content/img/dragon.svg)` rather than `url(../img/dragon.svg)`.

## Date

2026-12-06
