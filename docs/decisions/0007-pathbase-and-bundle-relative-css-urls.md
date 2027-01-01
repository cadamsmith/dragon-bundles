# 0007: tags honour PathBase; CSS urls are rebased relative to the bundle

## Context

An ASP.NET Core app under a virtual directory or `UsePathBase("/myapp")` serves everything one level down (#92). Two
things broke there:

1. The tag helpers rendered root-relative URLs (`/bundles/js/app.min.js`), so every bundle 404'd. In Development the
   per-file tags (`/js/a.js`) did too. Serving was fine: the static file middleware matches `Request.Path`, which
   already excludes `PathBase`.
2. CSS rebasing rewrote relative `url()`s to root-absolute paths (`url(/css/img/bg.png)`), so a bundle that *was*
   found still pointed its images and fonts at the site root. The PathBase can't be baked in when the bundle is
   built: it is a property of each request, and one app can be reached under several.

Legacy IIS apps commonly run under a virtual directory, so this hit the apps the library is for.

net48 had the same CSS problem, in System.Web's own code. `Styles.Url` includes the virtual directory, but
`CssRewriteUrlTransform` (which DragonBundles used) writes root-absolute URLs without it. The browser checks
(`eng/e2e`, IIS app at `/legacyapp`) showed `layout.css`'s image requested from `/Content/img/dragon.svg`, a 404,
instead of `/legacyapp/Content/img/dragon.svg`.

## Decision

- `StyleTagHelper` / `ScriptTagHelper` take Razor's `[ViewContext]` and prefix `Request.PathBase` to every URL they
  render: bundle and per-file tags, plain names and path bundles. Without a view context (unit tests), the prefix is
  empty.
- CSS `url()`s are rewritten **relative to the bundle's own URL**, on both targets, by the shared `CssUrlRebaser`. On
  net48 it runs as the `RebaseCssUrlTransform` item transform, replacing `CssRewriteUrlTransform`. For example: `url(img/bg.png)` in `/css/site.css`, bundled at
  `/bundles/css/site.min.css`, becomes `url(../../css/img/bg.png)`. The browser resolves it against the bundle's URL,
  so it lands on the right file under any PathBase, or none. URLs the source wrote as root-absolute, protocol-relative,
  with a scheme, or as a fragment are still left exactly as written.
- `@import "x.css"` is rewritten the same way as `@import url(x.css)` (added 2027-01-01). Bundling also turns off an
  `@import` whose file comes after another with CSS rules: browsers ignore an `@import` after any other rule, as they did in a System.Web
  bundle. `UseBundling` logs a warning that names the bundle and the file (`CssImports`). Moving the `@import` to the
  top of the bundle would change which rules win, compared with what System.Web served, so it isn't done. net48 has no
  logger, so it gets no warning.

## Consequences

- An app under a PathBase works with no configuration.
- Minified CSS now contains `../`-relative URLs instead of root-absolute ones. They resolve to the same files at the
  root, so the change is invisible unless something parses the bundle text.
- A source CSS file that hard-codes a root-absolute `url(/img/x.png)` still points at the site root under a PathBase.
  That is the author's URL and is left alone, as in Development.
- On ASP.NET Core, source-map `sources` are written relative to the map in the same way, so devtools finds them under a PathBase. On net48 they are `VirtualPathUtility.ToAbsolute` paths, which already include the virtual directory.
- Tests: `RebaseCssUrlTransformTests` (net48), the IIS `/legacyapp` and Kestrel `/coreapp` targets of the browser
  checks, `PathBaseTests` (TestServer behind `UsePathBase("/myapp")`: tags carry the prefix, the bundle is served, and
  the image URL inside it, resolved as a browser would, is served under `/myapp/`) and
  `StyleBundleProviderTests.MakeRelative_*` (each relative URL resolves back to its target).

## Date

2026-12-01
