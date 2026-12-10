# 0018: What System.Web serves for a folder's files and for an Include of no file

## Context

A tool that moves a `BundleConfig` to explicit file lists (Quelvo writes DragonBundles registrations; #149) must know
what System.Web.Optimization 1.1.3 served. Two behaviours were not pinned by any test:

- the order of a folder's files, from a `*` pattern or `IncludeDirectory`, with the default orderer, an identity
  orderer, or `FileSetOrderList` cleared;
- an `Include` of a file that does not exist, and a `{version}` that matches nothing (ADR 0009 left that open).

.NET Framework's culture-sensitive sort and an ordinal case-insensitive sort disagree on punctuation, and scripts
depend on their order. A guess here breaks pages with no error.

## Decision

Pin them on the real pipeline, with probes in the sample that stay out of the shared bundles:

- `samples/Mvc5Site/Probes/ProbeBundles.cs` registers plain System.Web `Bundle`s (no transforms, so no WebGrease) over
  `Probes/order/`. That folder's file names sort differently by ordinal, ordinal case-insensitive and culture
  comparison. It is outside `Content/` and `Scripts/`, so samples/CoreSite's parity is unaffected.
- `FolderOrderTests` reads them through `ResolvedFiles` (ADR 0017) on the live host. `FileSetsClearedTests` does the
  same on a site copy whose `Web.config` switch clears `FileSetOrderList` before the probes register.

What System.Web does (Windows CI, ASP.NET's in-process `ApplicationHost`, NTFS):

- **A folder's files come in ordinal, case-insensitive name order:** `a-b.js`, `a.b.js`, `a10.js`, `A2.js`, `a9.js`,
  `ab.js`, `a_b.js`, `B.js`, `jquery-x.js`. It's the same for `Include("~/Probes/order/*.js")` and
  `IncludeDirectory("~/Probes/order", "*.js")`. A culture-sensitive sort would put `a_b.js` before the digits and
  `a-b.js` next to `ab.js`. The ignore list still applies (`x-vsdoc.js` is not served).
- **The default orderer then moves the file sets first** (`jquery-x.js` matches `jquery-*`). Everything else keeps the
  listing's order.
- **With an identity orderer, or `FileSetOrderList` cleared, the folder is served in the listing's order.**
- **`IncludeDirectory(..., searchSubdirectories: true)`** serves the folder's own files first, then the subfolder's.
- **An `Include` of a file that does not exist is skipped:** nothing throws, at registration or when the bundle is
  built, and the other files are served. A `{version}` that matches nothing gives an empty bundle.

## Consequences

- These are System.Web facts only. DragonBundles still doesn't support `IncludeDirectory` on ASP.NET Core (#106), and
  there a missing file or an unmatched `{version}` still throws at startup (ADR 0009). Failing loudly is still the
  better default on the target, and a translator that wants System.Web's output lists only the files that exist.
- The probes can't tell whether System.Web sorts the files itself or takes the file system's order. Both are NTFS on
  Windows CI, so a legacy site on another file system isn't covered.
- The probe bundles are registered in the sample's `Application_Start`. They aren't rendered and aren't in the e2e
  comparison.

## Date

2026-12-10
