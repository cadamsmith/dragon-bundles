# changelog

## 0.9.2 (2027-01-02)

### changed
- **NUglify 1.24.4 (was 1.24.2), now the minimum on every target.** It fixes JavaScript that came out broken:
  `export var y = x` became a syntax error without NUglify reporting one, and a default value in a destructured arrow
  function parameter could be lost. It also no longer overflows the stack, which ended the process, on a very long chain
  of calls or operators. Such a file is now served as written and reported, like any other NUglify can't parse. (ADR 0023)

## 0.9.1 (2027-01-01)

### fixed
- **ASP.NET Core: an unreadable source file no longer stops the app.** When a watched file changed and couldn't be read
  for lack of permission, as a deploy can leave it for a moment, the exception ended the process. The rebuild now tries
  again, keeps serving the previous build, and logs an error if the file stays unreadable. (ADR 0005)

- **A source file NUglify can't parse is served as written, and reported**, on both targets. It used to be served as
  whatever NUglify recovered from it, which could be broken where the source wasn't, without a word. ASP.NET Core logs
  an error with the bundle, the file, the line and the reason; classic ASP.NET puts the errors in a comment before the
  file. (ADR 0023)

- **The `;` between script files is no longer swallowed by a comment.** A `.min.js` that ends in
  `//# sourceMappingURL=...` with no line break made it part of the comment, and a next file starting with `(` could then
  fail with "is not a function".

- **`@import "x.css"` is rebased** like `@import url(x.css)`, so it reaches the same file from the bundle's URL. (ADR 0007)

### added
- **ASP.NET Core: a warning at startup for an `@import` that bundling turns off**, because files with CSS rules come
  before it. (ADR 0007)

### changed
- **Each script bundle of more than one file gets a new `?v=` and integrity once**, because the `;` between files is now
  on a line of its own.
- NUglify 1.24.2 (was 1.24.1), now the minimum on every target. It fixes four denial-of-service advisories in its
  parsers: GHSA-xmgc-98m5-7vmj, GHSA-f9f9-x7c2-v569, GHSA-mhq9-xcjj-f2fg and GHSA-2xjv-8xqc-fjh7.

## 0.9.0 (2026-12-12)

### added
- **`IncludeDirectory` with subfolders, on both targets:** `"~/Scripts/app/**/*.js"` serves what
  `IncludeDirectory("~/Scripts/app", "*.js", true)` did, in the same order: the folder's own files, then each
  subfolder's. On classic ASP.NET a style bundle's `url()`s are still rebased, which `IncludeDirectory` itself can't do.
  (#106, ADR 0019)

- **A script bundle's CDN copy, with the local bundle as its fallback**, as System.Web's `UseCdn`, `CdnPath` and
  `CdnFallbackExpression` gave it, on both targets: `AddScriptBundle(name, o => { o.CdnPath = ...;
  o.CdnFallbackExpression = "window.jQuery"; }, files)` with `UseCdn` on in the bundling options. With the tag
  attributes off, the markup is `Scripts.Render`'s; with them on, the fallback's tag carries the bundle's integrity, and
  the CDN tag the optional `CdnIntegrity`. (#139, ADR 0021)

- **Signed build provenance for each release.** The GitHub release carries the `.nupkg` and its SLSA Build Level 3
  provenance, built and signed by a reusable workflow. Check a downloaded package with
  `gh attestation verify DragonBundles.0.9.0.nupkg --repo cadamsmith/dragon-bundles --signer-workflow
  cadamsmith/dragon-bundles/.github/workflows/build-package.yml`. (ADR 0022)

### changed
- **ASP.NET Core: glob patterns serve files in System.Web's order**, names compared ordinal and case-insensitive with a
  folder's own files before its subfolders', and leave out `-vsdoc.js` and `.intellisense.js` files, as System.Web did.
  A glob whose files sorted differently before serves them in the new order, so its `?v=` and integrity change once.
  (#106, ADR 0019)

- **ASP.NET Core, Development: a listed `x.min.js` renders as the `x.js` next to it**, and `x.min.css` as `x.css`,
  when that file exists. A registration that lists the `.min` file, to serve the bundle System.Web served in release
  mode, now gets the readable file while debugging, as the `BundleConfig` did. Only the per-file tags change: the
  bundle, its `?v=` and `BundleReference.Files` keep the listed files. (#105, ADR 0020)

## 0.8.0 (2026-12-08)

### added
- **Each bundle's resolved source files, on both targets**, to check a migrated bundle is built from the same files
  in the same order (its bytes differ anyway: NUglify replaces WebGrease). On ASP.NET Core, `Files` on the
  `BundleReference` that `IBundleUrls` returns; on classic ASP.NET, `BundleTable.Bundles.ResolvedFiles(name)` during a
  request, which asks System.Web, so its file ordering, `.min` substitution and `{version}` matches show. Both list
  app-relative paths (`~/Scripts/app.js`). (#124, ADR 0017)

- **`BundlingOptions.EmitSourceMaps`**, on by default. Off, script bundles carry no `//# sourceMappingURL=` comment and
  no map is served, so a site stops publishing its original sources, as System.Web.Optimization never did. The rest of
  each bundle is unchanged, but its `?v=` and integrity change once. (#140)

### fixed
- **Classic ASP.NET: a bundle edited on a running site is no longer blocked by the browser.** System.Web sends bundles
  public and varied by User-Agent, so ASP.NET's output cache kept the response to a request without `?v=` (a
  hand-written link, a crawler, a monitor) and replayed it at the new `?v=` after a source edit: the page named the new
  build and its integrity, the browser got the old bytes and refused them. Bundle responses are no longer cached on
  the server, and a bundle requested without `?v=` is sent `no-cache`, as on ASP.NET Core. This adds a public type,
  `PreApplicationStartCode`, hidden from IntelliSense, which ASP.NET calls at startup to register the module that does
  it: no `Web.config` change. (#144, ADR 0016)

- **ASP.NET Core: bundles and source maps state `charset=utf-8`**, as System.Web.Optimization's did. Without it, a page
  that isn't UTF-8 decoded any non-ASCII text in a bundle wrongly. (#141)

### build
- The browser checks now cover caching on IIS and Kestrel (the rendered `?v=`, a stale or missing one, a source edit
  and its revert), `Content-Type`s, and each shared bundle's resolved files, compared across hosts. (#142)

## 0.7.1 (2026-12-06)

### fixed
- **The DB0001 analyzer loads on the .NET 8 and .NET 10 SDKs.** 0.7.0 built it against Roslyn 5.12, so those
  SDKs skipped it with warning CS9057: a bundle tag without a `name` failed only at render time, and a project with
  `TreatWarningsAsErrors` stopped building. It is back on Roslyn 4.8. (#135)

- **ASP.NET Core, `SourceRoot` with kept CSS urls:** an image or font that a kept (`RebaseUrls = false` or `KeepUrlsIn`)
  stylesheet's `url()` points at is served, also when it is in a folder outside the stylesheet's own top-level
  folder. `UseBundling` worked out the folders to serve from each stylesheet's own folder, but the browser resolves a
  kept `url()` from the bundle's URL, so `url(../img/leaf.png)` in `Content/theme/site.css`, bundled as
  `~/Content/css`, was a 404 at `/img/leaf.png`. Kept files now add the folders resolved from both places. (#134)

## 0.7.0 (2026-12-06)

### added
- **`IBundleUrls` on ASP.NET Core**, the replacement for `Scripts.Url`, `Styles.Url` and `RenderFormat`.
  `@inject DragonBundles.IBundleUrls Bundles`, then `@Bundles.Script("~/bundles/jquery")` writes the URL the tag helper
  would use: under the request's `PathBase`, with `?v=`. `.Integrity` gives the SRI value of the same build. An unknown
  name throws. `AddBundling` now registers `IHttpContextAccessor`. (#121, ADR 0012)

- **Keep CSS `url()`s as written**, per bundle or per file, on both targets:
  `AddStyleBundle("~/Content/css", o => o.RebaseUrls = false, files...)`, or `o.KeepUrlsIn.Add("~/Content/x.css")`
  for some files only. This serves a stylesheet as System.Web served a file included without
  `CssRewriteUrlTransform`. Rebasing stays the default. On ASP.NET Core a `KeepUrlsIn` entry that isn't one of the
  bundle's files throws at startup. (#123, ADR 0013)

- **`BundlingOptions.SourceRoot` (ASP.NET Core):** read bundle sources from a folder other than `wwwroot`, such as the
  project folder (`o.SourceRoot = "."`), where a just-migrated MVC 5 app still keeps `Scripts/` and `Content/`.
  `UseBundling` also serves the folders those bundles need (their sources, for Development's per-file tags, and the
  folders their CSS `url()`s point into, such as `fonts/`) and nothing else under that root. For `dotnet publish`, add
  the folders as content. (#122, ADR 0014)

### fixed
- **ASP.NET Core, Development:** a bundle requested by its URL (now possible through `IBundleUrls`) is built on each
  request. It used to be served empty. (#121)

### changed
- **A `<script-bundle>` or `<style-bundle>` without a `name` fails.** Razor compiled it silently (it doesn't enforce
  `required` on tag helper properties). Now the build fails with **DB0001**, which names the view and the element,
  from an analyzer that ships in the package. A view compiled at runtime instead throws `InvalidOperationException`
  on render, with the same details. `ScriptTagHelper.Name` and `StyleTagHelper.Name` are `string?` and no longer
  `required`. (#120, ADR 0011)

### build
- Built with the .NET 11 SDK and SourceLink 11. The package's target frameworks and dependencies are unchanged.
  (#104, ADR 0015)

## 0.6.0 (2026-12-05)

### added
- **`{version}` tokens on ASP.NET Core.** A `BundleConfig` line such as `"~/Scripts/jquery-{version}.js"` can be
  copied over unchanged: ASP.NET Core matches the same files as System.Web, in the same order (every matching version;
  not `.min`, `-vsdoc` or `.intellisense` files). A pattern that matches nothing throws at startup. Classic ASP.NET
  already resolved the token. (#106, ADR 0009)

## 0.5.2 (2026-12-01)

### fixed
- The dragon art in the README renders on nuget.org. It was a raw HTML `<pre>` block, which nuget.org shows as escaped
  text; it is now a fenced code block.

## 0.5.1 (2026-12-01)

Docs and package metadata only; the library is unchanged from 0.5.0.

### changed
- The package description and tags on nuget.org cover both uses: moving an MVC 5 app to ASP.NET Core without changing
  a bundle URL, and replacing WebGrease on .NET Framework. (#108)
- The README shown on nuget.org leads with those two uses, has NuGet, CI and license badges, and uses absolute links so
  they work there. Stale statements in it are corrected. (#108, #109)

## 0.5.0 (2026-12-01)

### added
- **Bundles keep their URLs across the migration.** A bundle name that starts with `~/` or `/` is the bundle's URL
  on both targets: `AddScriptBundle("~/bundles/jquery", ...)` is served at `/bundles/jquery`, with its source map at
  `/bundles/jquery.map`. Plain names keep their URLs. (#79, ADR 0006)
- `BundlingOptions.EmitIntegrity` and `EmitDataBundle` (default `true`). With both off, tags are exactly
  `Styles.Render` / `Scripts.Render`'s. (#80, ADR 0002)
- `BundlingOptions.PreserveFileOrder` (classic ASP.NET, opt-in): bundle files in the listed order instead of
  System.Web's `FileSetOrderList` order, as ASP.NET Core does. (#93, ADR 0008)
- ASP.NET Core accepts `BundleConfig`-style `~/` source paths (`~/Scripts/app.js`).
- The ASP.NET Core tag helpers have a `ViewContext` property, which Razor sets; they use it for `PathBase`.
- [Migration walkthrough](docs/migration-walkthrough.md), with before and after sample apps that CI checks in IIS,
  Kestrel and Chromium.

### fixed
- **Virtual directories / `UsePathBase` on ASP.NET Core:** tags now include the request's `PathBase`. CSS `url()`s and
  source-map `sources` are written relative to the bundle, so they resolve under any base path. (#92, ADR 0007)
- **IIS virtual directories on classic ASP.NET:** CSS `url()`s in bundles missed the virtual directory (System.Web's
  `CssRewriteUrlTransform` writes root-absolute URLs). Style bundles now use the same bundle-relative rewriting as
  ASP.NET Core. (ADR 0007)
- **classic ASP.NET performance:** rendering a bundle tag no longer rebuilds (re-minifies and re-maps) the bundle on
  every page view; the SRI hash comes from System.Web's cached response. (#81, ADR 0004)
- **ASP.NET Core rebuilds** are published as one snapshot, so content, `?v=` and integrity always agree. A file still
  being written is no longer published (an empty bundle could go live). (#82, ADR 0005)
- The source-map route on classic ASP.NET is registered before it is reported as registered (a race between parallel
  registrations). (#86)

### changed
- **ASP.NET Core:** a bundle requested at anything but its current `?v=` (including no `?v=`) is sent
  `Cache-Control: no-cache` instead of `immutable`, so caches can't keep stale bytes. Tags always emit `?v=`. (#82)
- Bundled CSS contains `../`-relative `url()`s instead of root-absolute ones, and source maps list sources relative to
  the map. Both resolve to the same files. (#92)
- classic ASP.NET dependency floors lowered: `Microsoft.AspNet.Mvc` 5.0.0 (was 5.3.0), `Newtonsoft.Json` 13.0.1 (was
  13.0.4). (#83, ADR 0003)
- NUglify 1.24.1 (was 1.22.0), now the minimum on every target. Its parser fixes are covered by the browser checks.
  (#98)

## 0.4.1

### fixed
- `@Html.StyleBundle` / `@Html.ScriptBundle` didn't compile (CS0176). Every classic ASP.NET public method is now a
  classic `this` extension method. (#78, ADR 0001)

### added
- net8.0 target, JS source maps and SRI on classic ASP.NET (shipped after 0.4.0, released with this fix).
