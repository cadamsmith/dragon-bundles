# decisions

One file per decision that isn't obvious from the code: `NNNN-short-title.md`, numbered in order, with four sections:
**Context**, **Decision**, **Consequences**, **Date**.

Write one when a choice was made for a reason a future contributor could miss, or when a platform fact (how
System.Web, ASP.NET Core or a compiler actually behaves) shaped the code. Link the ADR from the code it explains.

| # | Decision |
|---|---|
| [0001](0001-net48-public-api-uses-classic-extension-methods.md) | The net48 public API uses classic `this` extension methods, not C# 14 `extension` blocks |
| [0002](0002-optional-tag-attributes.md) | Optional `integrity`/`crossorigin`/`data-bundle`; the plain format matches System.Web.Optimization |
| [0003](0003-net48-dependency-floors.md) | net48 dependency floors: MVC 5.0.0, Web.Optimization 1.1.3, Newtonsoft.Json 13.0.1 |
| [0004](0004-net48-sri-from-the-cached-bundle-response.md) | net48 SRI is read from the cached bundle response, not rebuilt per render |
| [0005](0005-core-bundle-builds-are-published-atomically.md) | ASP.NET Core bundle builds are immutable snapshots published from settled sources; immutable caching only at the current `?v=` |
| [0006](0006-bundle-names-that-are-paths.md) | A bundle name starting with `~/` or `/` is the bundle's URL, on both targets |
| [0007](0007-pathbase-and-bundle-relative-css-urls.md) | Tags honour `PathBase`; CSS `url()`s are rebased relative to the bundle's URL |
| [0008](0008-preserve-file-order.md) | Opt-in `PreserveFileOrder` makes net48 bundle in the listed order; `.min` substitution documented |
| [0009](0009-version-tokens-match-system-web.md) | `{version}` tokens resolve on ASP.NET Core as System.Web resolves them |
| [0010](0010-locked-nuget-restore.md) | CI restores NuGet packages in locked mode from committed `packages.lock.json` files |
| [0011](0011-missing-bundle-name-fails.md) | A bundle tag helper without a `name` fails the build (DB0001) and throws if rendered |
| [0012](0012-bundle-urls-service.md) | ASP.NET Core bundle URLs come from an injectable `IBundleUrls` (replaces `Scripts.Url` / `RenderFormat`) |
| [0013](0013-keep-css-urls.md) | Style bundles can keep `url()`s as written (`RebaseUrls`, `KeepUrlsIn`), per bundle or per file, on both targets |
| [0014](0014-bundle-source-root.md) | ASP.NET Core can read bundle sources from outside `wwwroot` (`SourceRoot`), serving only the folders bundles need |
| [0015](0015-build-on-the-dotnet-11-sdk.md) | Build on the .NET 11 SDK and SourceLink 11; targets stay `net8.0;net10.0;net48` |
| [0016](0016-net48-bundle-responses-are-not-cached-by-the-server.md) | net48 bundle responses are never cached by the server, and revalidated without `?v=` |
| [0017](0017-resolved-bundle-files.md) | Each bundle's resolved source files are an API on both targets (`BundleReference.Files`, `ResolvedFiles`), not an endpoint |
| [0018](0018-system-web-folder-order-and-missing-includes.md) | System.Web serves a folder's files (`*`, `IncludeDirectory`) in ordinal case-insensitive name order, file sets first unless cleared, and skips an `Include` of no file; pinned by live-host probes |
| [0019](0019-recursive-patterns-as-include-directory.md) | `folder/**/pattern` is `IncludeDirectory` with subfolders on both targets; globs serve files in System.Web's folder order and ignore list |
| [0020](0020-development-tags-render-the-readable-file.md) | ASP.NET Core Development tags render the readable `x.js` next to a listed `x.min.js`; the bundle and `Files` keep the listed file |
| [0021](0021-cdn-script-bundles.md) | A script bundle's CDN copy and fallback are registration settings (`ScriptBundleOptions`, `UseCdn`), rendered as System.Web did unless the optional attributes are on |
| [0022](0022-signed-release-provenance.md) | Releases attach the `.nupkg` and its SLSA Build Level 3 provenance, built and attested by the reusable `build-package.yml`; `GITHUB_TOKEN` stays read-only |
| [0023](0023-unparsed-files-are-served-unminified.md) | A file NUglify can't parse is served unminified and reported: logged on ASP.NET Core, in a comment on net48 |
