# 0020: Development tags render the readable file next to a listed `.min` file

## Context

With optimizations on, System.Web serves a listed `lib.js` from a `lib.min.js` next to it
(`BundleCollection.FileExtensionReplacementList`, pinned by `LiveSiteTests.InReleaseMode_SystemWebServesTheMinFileNextToAListedFile`).
ASP.NET Core serves the file that is listed (ADR 0008). To serve the same bundle in production, the migration guide,
and Quelvo's `BundleConfig` codemod (its ADR 0077), list `lib.min.js`.

In Development, the tag helpers render one tag per listed file. A migrated app then debugged against `lib.min.js`,
where its `BundleConfig`, which listed `lib.js`, gave the readable file in debug mode (#105).

## Decision

- **In Development, a listed `x.min.js` (`x.min.css` in a style bundle) is rendered as the `x.js` (`x.css`) next to
  it, when that file exists** (`BundleProvider.GetDevelopmentUrls`). With no readable file next to it, the listed file
  is rendered. Checked on each render.
- **Only the per-file tags change.** The bundle built from the files (production, and the on-demand Development build
  behind `IBundleUrls`) and `BundleReference.Files` keep the listed files, so `Files` still compares like for like with
  net48's `ResolvedFiles` (ADR 0017).
- On by default, no option: a Development page is for debugging, and the readable file is the same code.
- net48 is unchanged. Its per-file tags in debug mode come from System.Web (`Styles.Render` / `Scripts.Render`).

## Consequences

- An app that keeps different code in `x.js` and `x.min.js` debugs against `x.js`. That was also true of its
  `BundleConfig` in debug mode.
- What System.Web itself renders in debug mode for a listed `x.min.js` is not pinned here.
- A Release-mode parity option (substituting `x.min.js` on ASP.NET Core, or turning substitution off on net48) is not
  part of this decision.

## Date

2026-12-12
