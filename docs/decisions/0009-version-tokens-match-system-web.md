# 0009: `{version}` tokens resolve on ASP.NET Core as System.Web resolves them

## Context

`BundleConfig` files rarely list library files by name. The stock MVC 5 template starts with
`Include("~/Scripts/jquery-{version}.js")`. Up to 0.5.x, ASP.NET Core took such a pattern as a literal path and threw
`FileNotFoundException` at startup, so a `BundleConfig` copied over failed on its first line (#106).

On net48 nothing was missing: DragonBundles passes each source path to System.Web's `Bundle.Include`, which resolves
the token itself. ASP.NET Core has to produce the same files, in the same order, from the same registration.

System.Web's behaviour, pinned on the real pipeline by `LiveSiteTests.VersionToken_*` against
`samples/Mvc5Site/Scripts/dragon-*.js`:

- The token matches a version of 2 to 4 dot-separated numbers, optionally followed by a `-suffix` that starts with a
  letter (`2.0.0-beta1`). Case-insensitive, whole file name. `jquery-{version}.js` does not match
  `jquery-3.7.1.min.js`, `jquery-3.7.1.slim.js`, `jquery-ui-1.13.2.js` or `jquery-3.js`.
- Every matching version is served, not only the newest, in file name order (`1.10.0` before `1.9.0`).
- `*-vsdoc.js` and `*.intellisense.js` are never served (the collection's default ignore list), although the first
  matches the expression.
- It works in style bundles too, through the `Include(path, IItemTransform)` overload `AddStyleBundle` uses.

## Decision

- ASP.NET Core resolves `{version}` in `VersionPattern`, with System.Web's expression and ignore list, ordering
  matches by file name (ordinal, case-insensitive). Literal paths and `*` globs keep their existing handling.
- The token must appear once, in the file name, with no other wildcard. Anything else throws `ArgumentException` at
  registration. (What System.Web does with such patterns is not tested here.)
- **A pattern that matches nothing throws `FileNotFoundException`**, as a missing literal file does: on the target an
  app is moving to, failing at startup is more useful than an empty bundle. (System.Web's behaviour here is not
  tested.)
- `IncludeDirectory` is not part of this decision.

## Consequences

- A `BundleConfig` line with `{version}` can be copied over unchanged; both targets serve the same files in the same
  order. The browser checks (`eng/e2e/check.mjs`) compare what `~/bundles/dragon` ran on IIS and on Kestrel.
- As with any registration on net48, a listed or matched `x.js` with an `x.min.js` next to it is served from the
  `.min.js` in release mode, while ASP.NET Core serves `x.js` (ADR 0008, #105).
- ASP.NET Core resolves patterns once, at registration. A new version file dropped in later is picked up on the next
  restart; edits to matched files still rebuild the bundle.
- Two versions of a library in one folder means both are served, on both targets. That is System.Web's behaviour, and
  an app moving over should already be serving what it intends to.

## Date

2026-12-04
