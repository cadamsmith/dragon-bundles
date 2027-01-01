# 🐉 dragon-bundles: claude.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## commands

```bash
dotnet build                                        # build the solution
dotnet test                                         # run all tests
dotnet test --filter "FullyQualifiedName~StyleBundle"  # run a single test class
dotnet pack                                         # produce the NuGet .nupkg
dotnet format --verify-no-changes                   # CI rejects unformatted code
```

net48 tests and the browser checks (`eng/e2e/`) run on Windows only; see [docs/testing.md](docs/testing.md).

## architecture

DragonBundles is a multi-targeted NuGet library supporting two runtimes:

- **`net8.0` / `net10.0`** — ASP.NET Core. Bundles CSS/JS at startup and serves them through static file middleware via a custom `IFileProvider`. Both TFMs compile from the same source.
- **`net48`** — Classic ASP.NET (System.Web). Integrates with `System.Web.Optimization` as a drop-in, replacing WebGrease with NUglify.

The runtimes have separate implementations: `src/DragonBundles/` contains the ASP.NET Core one (net8.0 + net10.0), `src/DragonBundles/SystemWeb/` the net48 one. A handful of TFM-neutral helpers in `src/DragonBundles/` are compiled into both (listed under the internal types below). MSBuild ItemGroup conditions in the `.csproj` select the right set per TFM.

### public api surface — net8.0 / net10.0

Only nine types are public — everything else is `internal`:

- `IBundleConfigurator` — fluent interface for registering bundles (`AddStyleBundle`, `AddScriptBundle`)
- `BundlingExtensions` — `IServiceCollection.AddBundling(Action<BundlingOptions>?)` and `IApplicationBuilder.UseBundling(Action<IBundleConfigurator>)`
- `BundlingOptions` — global NUglify minification settings (`ScriptSettings` / `StyleSettings`), which optional tag attributes to emit (`EmitIntegrity`, `EmitDataBundle`), whether script bundles get source maps (`EmitSourceMaps`, #140), whether CDN copies are used (`UseCdn`, #139), `PreserveFileOrder` (net48 only; no effect on ASP.NET Core) and `SourceRoot` (ASP.NET Core only), configured via `AddBundling`
- `StyleTagHelper` — `<style-bundle name="...">` Razor tag helper (Razor sets its `ViewContext`, used for `PathBase`)
- `ScriptTagHelper` — `<script-bundle name="...">` Razor tag helper (same)
- `IBundleUrls` — `Script(name)` / `Style(name)`: a bundle's PathBase-prefixed `?v=` URL and integrity, from the same
  build the tag helpers use (`FindTag`); replaces `Scripts.Url` / `RenderFormat`. Singleton registered by `AddBundling`
  (which also registers `IHttpContextAccessor`, for `PathBase`); the internal implementation is `BundleUrls`. Unknown
  names throw ([ADR 0012](docs/decisions/0012-bundle-urls-service.md)).
- `BundleReference` — the record it returns (`Url`, `Integrity`; `ToString()` is the URL), plus `Files`: the bundle's
  resolved sources, app-relative, in order (`FindFiles`), to compare with net48's `ResolvedFiles`
  ([ADR 0017](docs/decisions/0017-resolved-bundle-files.md))
- `StyleBundleOptions` — per-bundle settings for the `AddStyleBundle(name, configure, files)` overload (a default
  interface member of `IBundleConfigurator`, so existing implementers still compile): `RebaseUrls` and `KeepUrlsIn`
  keep CSS `url()`s as written ([ADR 0013](docs/decisions/0013-keep-css-urls.md)). TFM-neutral, also public on net48.
- `ScriptBundleOptions` — per-bundle settings for the `AddScriptBundle(name, configure, files)` overload (also a
  default interface member): `CdnPath`, `CdnFallbackExpression`, `CdnIntegrity`, used when `BundlingOptions.UseCdn` is
  on ([ADR 0021](docs/decisions/0021-cdn-script-bundles.md)). TFM-neutral, also public on net48.

Both tag helpers throw (`BundleElementName.Require`) when `name` is missing or empty: Razor binds the element without
it and doesn't enforce `required`. At build time the **DB0001** analyzer (`src/DragonBundles.Analyzers`, netstandard2.0,
Roslyn 4.8, packed into `analyzers/dotnet/cs` of the same package) reports it from the Razor-generated C#
([ADR 0011](docs/decisions/0011-missing-bundle-name-fails.md)).

### internal type hierarchy — net8.0 / net10.0

```
Bundle (abstract)
├── StyleBundle
└── ScriptBundle

BundleBuild (record) — one immutable build: content, source map, version, integrity

BundleProvider<T> : IFileProvider, IDisposable (abstract)
├── StyleBundleProvider   — serves /bundles/css/*.min.css and path-named style bundles
└── ScriptBundleProvider  — serves /bundles/js/*.min.js (+ .map) and path-named script bundles (+ {path}.map)

StyleTagHelper : TagHelper   (sealed, no shared base)
ScriptTagHelper : TagHelper  (sealed, no shared base)

BundleConfigurator : IBundleConfigurator
```

TFM-neutral helpers, also compiled into net48 (explicit `Compile Include` in the `.csproj`; they stick to APIs .NET
Framework has): `BundlingOptions`, `StyleBundleOptions`, `ScriptBundleOptions`, `BundleAddress` (path names), `BundleTags` (tag markup), `CssUrlRebaser`,
`ScriptMapMinifier` + `DeferredSourceMap`, `SriHash`.

### request flow — net8.0 / net10.0

1. `AddBundling()` registers `StyleBundleProvider` and `ScriptBundleProvider` as singletons, sharing one `BundleSourceRoot`: the web root, or `BundlingOptions.SourceRoot` ([ADR 0014](docs/decisions/0014-bundle-source-root.md)). Sources are read, globbed, version-matched and watched there.
2. `UseBundling(configure)` runs the configure action (populating the providers), then calls `UseStaticFiles` with a `CompositeFileProvider` that layers the two bundle providers over `WebRootFileProvider`, a `BundleContentTypeProvider` (path-named bundles have no extension), and an `OnPrepareResponse` that sets the cache headers. With a `SourceRoot`, a `SourceFoldersFileProvider` comes last: it serves from that root only the top-level folders bundle sources live in and their CSS `url()`s point into, never `..` paths or directory listings.
3. At startup, `BundleProvider<T>.Add()` resolves glob patterns via `Microsoft.Extensions.FileSystemGlobbing`, in System.Web's folder order and ignore list (`FolderOrder`; `folder/**/*.js` is `IncludeDirectory` with subfolders, [ADR 0019](docs/decisions/0019-recursive-patterns-as-include-directory.md)), and `BundleConfig` `{version}` tokens via `VersionPattern` (System.Web's expression and ignore list; net48 leaves the token to System.Web) ([ADR 0009](docs/decisions/0009-version-tokens-match-system-web.md)), then in non-Development environments builds the bundle (`BuildContent()`) and publishes it as one immutable `BundleBuild` snapshot (content, source map, 8-char SHA-256 `Version`, `sha384-` `Integrity`, last-modified), swapped in with a single `Volatile.Write`. Missing source files throw `FileNotFoundException`.
4. In non-Development environments, `WatchBundle()` registers `IChangeToken` watchers on each source file. Changes are debounced (`RebuildDelay`, 100 ms). A rebuild publishes only if the sources were stable (same size and write time before and after the read) and non-empty; otherwise it retries, keeping the previous build served meanwhile, and logs an error when it runs out of attempts on a file it can't read ([ADR 0005](docs/decisions/0005-core-bundle-builds-are-published-atomically.md)).
5. Tag helpers use `Environments.Development` (not a custom string) to detect environment. In production they call `GetTag(name)`, which returns the `?v={Version}` URL and the integrity from **one** snapshot. Never read URL and integrity from separate snapshots. `UseBundling` sends `immutable` caching only when a request's `?v=` is the current build (`IsCurrentVersion`); otherwise `no-cache`.
6. Minified content is served in-memory via `BundleFileInfo : IFileInfo` — no files are written to disk.
7. In Development the tag helpers render one tag per source file (`GetDevelopmentUrls`), a listed `x.min.js` as the
   readable `x.js` next to it ([ADR 0020](docs/decisions/0020-development-tags-render-the-readable-file.md)).
   Nothing is published at startup; a request for a bundle URL (from `IBundleUrls`) or its map builds it
   on the spot (`CurrentBuild`), every time (ADR 0012).

### public api surface — net48

Every public net48 method is a classic `this` extension method, never a member of a C# 14 `extension` block: views are
compiled at runtime by an older C# compiler, and a static extension-block member can't be called on `Html` at all
([ADR 0001](docs/decisions/0001-net48-public-api-uses-classic-extension-methods.md)). `PublicApiShapeTests` enforces it.

Six types are public:

- `BundleCollectionExtensions` — `BundleCollection.AddStyleBundle(name, files...)` and `AddScriptBundle(name, files...)`, plus `ConfigureBundling(Action<BundlingOptions>)` for global settings (mirrors ASP.NET Core's `AddBundling`; options are held per-`BundleCollection` via a `ConditionalWeakTable` and read when each bundle is registered, so set them first). Registers bundles at `~/bundles/css/{name}` / `~/bundles/js/{name}`, or at the name itself when it is a path, with NUglify transforms. `ResolvedFiles(name)`: the files System.Web bundles, in order, app-relative, from the cached bundle response's `Files` during a request (`CachedBundleResponse`, shared with the SRI hash; ADR 0017).
- `HtmlHelperExtensions` — `@Html.StyleBundle(name)` and `@Html.ScriptBundle(name)`. When optimizations are enabled, hand-builds the bundle tag with `integrity="sha384-..." crossorigin="anonymous" data-bundle="{name}"` (matching the ASP.NET Core tag helpers); when off, falls back to `Styles.Render` / `Scripts.Render` (per-file tags, no SRI).
- `BundlingOptions` — shared, TFM-neutral minification settings type (also public on net10.0), configured here via `ConfigureBundling`.
- `StyleBundleOptions` — shared, TFM-neutral per-bundle settings, passed to the `AddStyleBundle(name, configure, files)` overload.
- `ScriptBundleOptions` — the same for `AddScriptBundle(name, configure, files)`: a CDN copy and fallback. Kept by
  DragonBundles per `Bundle` (not System.Web's `CdnPath`, which would turn `Scripts.Url` into the CDN URL) and rendered
  by `HtmlHelperExtensions` through `BundleTags.CdnScript` (ADR 0021).
- `PreApplicationStartCode` — `Start()`, named by the assembly's `PreApplicationStartMethod`, registers
  `BundleCachingModule`. Public only because ASP.NET requires it; `[EditorBrowsable(Never)]`, like System.Web.Mvc's
  ([ADR 0016](docs/decisions/0016-net48-bundle-responses-are-not-cached-by-the-server.md)).

Internal types:

- `ListedOrderOrderer : IBundleOrderer` — pass-through orderer used when `BundlingOptions.PreserveFileOrder` is on, bypassing `BundleCollection.FileSetOrderList` so net48 bundles in the listed order like ASP.NET Core ([ADR 0008](docs/decisions/0008-preserve-file-order.md)). Off by default. Note that System.Web also substitutes `x.min.js` for a listed `x.js` in release mode; that is documented, not changed.
- `RecursivePattern` — a `folder/**/pattern` source becomes one `Include(folder/pattern)` per folder with a match, in `IncludeDirectory`'s order, so each keeps the bundle's item transform (ADR 0019)
- `NUglifyStyleTransform : IBundleTransform` — replaces WebGrease's `CssMinify`
- `NUglifyScriptTransform : IBundleTransform` — replaces WebGrease's `JsMinify`; also generates the JS source map (see below)
- `RebaseCssUrlTransform : IItemTransform` — per-file CSS `url()` rewriting via the shared `CssUrlRebaser` (replaces System.Web's `CssRewriteUrlTransform`); passes a file through unchanged when its bundle keeps its urls (`StyleBundleOptions`)
- `BundleCachingModule : IHttpModule` — registered by `PreApplicationStartCode.Start()`. On a DragonBundles bundle response: `SetNoServerCaching()`, and `no-cache` without `?v=`.
  Otherwise ASP.NET's output cache kept a response per User-Agent and replayed it at a new `?v=` after an edit, which
  SRI then blocked ([ADR 0016](docs/decisions/0016-net48-bundle-responses-are-not-cached-by-the-server.md)).
- `CachedBundleResponse` — the bundle response System.Web has cached (`CacheLookup`, else build + `UpdateCache`), for the SRI hash and `ResolvedFiles` (ADR 0004)
- `SourceMapStore` — static in-memory map of bundle key (plain name, or app-relative path) → generated source-map JSON
- `SourceMapHandler : IHttpHandler`, with `SourceMapRouteHandler` (shared route `bundles/js/{name}.min.js.map`) and `FixedSourceMapRouteHandler` (one `{path}.map` route per path-named script bundle)

### minification

Uses **NUglify** (`Uglify.Css` / `Uglify.Js`) on both TFMs.

A file NUglify reports errors in is served as written, never as the code NUglify recovered, and reported: `ParseFailure` and its log message on ASP.NET Core, a `ParseErrorComment` before the file on net48 ([ADR 0023](docs/decisions/0023-unparsed-files-are-served-unminified.md)).

- net10.0: called at startup in each provider's `BuildContent()`, reading from `env.WebRootPath`. Also re-triggered by file watching (non-Development only).
- net48: called at request time by `System.Web.Optimization` via the `IBundleTransform` pipeline.

CSS files are preprocessed by `StyleBundleProvider.Rebase()` before concatenation (unless the bundle keeps that file's urls, ADR 0013): relative `url()` references (and `@import "x.css"`) are rewritten **relative to the bundle's URL** (not root-absolute) by the TFM-neutral `CssUrlRebaser`, so they resolve under any `PathBase`. net48 uses the same code via the `RebaseCssUrlTransform` item transform; never go back to System.Web's `CssRewriteUrlTransform`, which ignores IIS virtual directories. The tag helpers prefix `ViewContext.HttpContext.Request.PathBase` to every URL they render ([ADR 0007](docs/decisions/0007-pathbase-and-bundle-relative-css-urls.md)).

JS files are separated by a `;` on a line of its own (`ScriptMapMinifier.Separator`, both TFMs) to guard against ASI hazards at file boundaries. The line break before it matters: a `.min.js` can end in a `//` comment, which would swallow the `;`.

### JS source maps

Unless `BundlingOptions.EmitSourceMaps` is off (#140: then the same minified bytes with no comment, no map served, and
no net48 map routes), script bundles emit a V3 source map plus a trailing `//# sourceMappingURL=` comment on both TFMs, relative to the bundle: `{name}.min.js.map` for a plain name, `{last segment}.map` for a path name (`BundleAddress.ScriptFileName`). The map-generation logic (per-file minify loop, pre-minified passthrough with output-line tracking, single trailing `sourceMappingURL`) lives in the TFM-neutral `ScriptMapMinifier.Minify(...)`, sharing `DeferredSourceMap` — both files are compiled into the net48 target via explicit `Compile Include` (like `BundlingOptions.cs`).

- net10.0: `ScriptBundleProvider.BuildContent()` builds `(sourceUrl, content)` pairs from `env.WebRootPath`, with each source URL made **relative to the map** (so devtools finds it under a `PathBase`), and calls the helper; the map goes into the bundle's `BundleBuild` snapshot and is served in-memory next to the bundle.
- net48: `NUglifyScriptTransform` rebuilds the pairs from `BundleResponse.Files` (via `BundleFile.ApplyTransforms()` + `IncludedVirtualPath`) — the transform is handed already-concatenated content, so per-file info must come from `Files` — calls the helper, and stashes the map in the static in-memory `SourceMapStore`. Map sources are `VirtualPathUtility.ToAbsolute` paths, which include an IIS virtual directory. `AddScriptBundle` registers the shared `bundles/js/{name}.min.js.map` route once, plus one `{path}.map` route per path-named bundle, all inserted at index 0 under a lock; `SourceMapHandler` serves the stored map as `application/json` with non-immutable caching. When `BundleResponse.Files` is unavailable (e.g. a unit test setting `Content` directly), the transform falls back to minifying the combined content with no map.

### bundle addresses

A bundle name starting with `~/` or `/` is the bundle's URL path on both targets (`"~/bundles/jquery"` → `/bundles/jquery`, map at `/bundles/jquery.map`); other names are served under `/bundles/{css|js}/`. The rules live in the TFM-neutral `BundleAddress` (compiled into net48; sticks to APIs .NET Framework has). On ASP.NET Core, path bundles are indexed by root-relative path in `BundleProvider._bundlesByPath`, and `UseBundling`'s `BundleContentTypeProvider` supplies their content type. On net48, each path script bundle gets its own `{path}.map` route (`FixedSourceMapRouteHandler`) ([ADR 0006](docs/decisions/0006-bundle-names-that-are-paths.md)).

### tag formatting

Both TFMs render bundle tags through the TFM-neutral `BundleTags` (compiled into net48 via explicit `Compile Include`).
`EmitIntegrity` / `EmitDataBundle` on `BundlingOptions` control the optional attributes; with none to emit, tags use
System.Web.Optimization's `DefaultTagFormat` strings verbatim, and on net48 the helpers call `Styles.Render` /
`Scripts.Render` directly ([ADR 0002](docs/decisions/0002-optional-tag-attributes.md)).

### subresource integrity (SRI)

Both TFMs emit `integrity="sha384-<base64>" crossorigin="anonymous"` on production bundle tags. The `sha384-` computation lives in the TFM-neutral `SriHash.Compute(...)` (compiled into net48 via explicit `Compile Include`; uses `SHA384.HashData` on net8/net10 and `SHA384.Create().ComputeHash` on net48 behind `#if NET5_0_OR_GREATER` since the static API is .NET 5+).

- net10.0: `BundleBuild.From()` hashes the minified bytes once per build into both `Version` and `Integrity`; tag helpers stamp it via `GetTag()`.
- net48: `HtmlHelperExtensions` hashes the bytes the bundle handler serves. It resolves the URL first (`Styles.Url` / `Scripts.Url` build and cache the response), then reads that cached response (`CacheLookup`); only on a miss does it build one (`GenerateBundleResponse`, the full transform pipeline, so the hash covers the `sourceMappingURL` comment) and cache it (`UpdateCache`). The hash is memoised per response instance ([ADR 0004](docs/decisions/0004-net48-sri-from-the-cached-bundle-response.md)). Never call `GenerateBundleResponse` on every render: it doesn't consult the cache. Renders the tag through `BundleTags`. Falls back to `Styles.Render` / `Scripts.Render` when `BundleTable.EnableOptimizations` is false, the bundle is unregistered, or both optional attributes are off.

### tests

Tests live in `tests/DragonBundles.Tests/`. Internal types are exposed via `InternalsVisibleTo`. The project also multi-targets `net8.0;net10.0;net48` using the same conditional compile pattern as the main library.

**net8.0 / net10.0 tests** (root of `tests/DragonBundles.Tests/`):
- `StyleBundleProviderTests` / `ScriptBundleProviderTests` — provider logic, CSS rebasing, source maps, rebuilds (including mid-write files and snapshot consistency). Tests that write files use a per-test temp directory cleaned up via `IDisposable`.
- `StyleTagHelperTests` / `ScriptTagHelperTests` / `TagHelperOptionsTests` — tag helper HTML in Development (including the readable file for a listed `.min`, #105) and production, and the `BundlingOptions` they read from DI.
- `BundlingIntegrationTests` — `TestServer`: URLs, content types, minified content, cache headers (immutable only at the current `?v=`), static files passing through.
- `PathBundleTests` / `BundleAddressTests` — bundles named by a path (#79).
- `PathBaseTests` — `TestServer` behind `UsePathBase("/myapp")`: tags, bundles, rewritten CSS urls and map sources all resolve under the base (#92).
- `BundleTagsTests` — the `EmitIntegrity` × `EmitDataBundle` matrix, and the CDN markup (#139).
- `CssImportsTests` — the warning for an `@import` bundling turns off, and `@import "x.css"` rebasing (ADR 0007).
- `KeepCssUrlsTests` — `StyleBundleOptions.RebaseUrls` / `KeepUrlsIn` (#123).
- `SourceRootTests` / `SourceRootResolutionTests` / `SourceFoldersFileProviderTests` — `BundlingOptions.SourceRoot`: reading, the served allow-list, what stays private (#122).
- `BundleUrlsTests` / `DevelopmentBundleUrlsTests` — `IBundleUrls` under a PathBase: same URL and integrity as the tag
  helper, served bytes, Development builds on demand (#121).
- `MissingBundleNameTests` / `MissingBundleNameAnalyzerTests` — a tag without `name`: the render-time exception, and
  DB0001 from a real `dotnet build` of a throwaway Razor project (#120).
- `UnparsedFileTests` — sources NUglify can't parse: served as written, logged (ADR 0023).
- `ScriptMapMinifierTests` / `SriHashTests` — the shared helpers both TFMs use.
- `FolderOrderTests` — globs over `samples/Mvc5Site/Probes` resolve in the order the live host measured System.Web serving (#106).
- `SampleParityTests` — `samples/CoreSite/wwwroot` holds the same files as `samples/Mvc5Site`.

**net48 tests** (`tests/DragonBundles.Tests/SystemWeb/`):
- `NUglifyTransformTests` — `IBundleTransform` implementations (these hit the `Files == null` fallback, so the map path is covered by `ScriptMapMinifierTests` and the live host) plus `SourceMapStore` round-trip.
- `BundleCollectionExtensionsTests` — registration (names and paths), transforms, map routes, `PreserveFileOrder`. Uses a fresh `new BundleCollection()` per test (never `BundleTable.Bundles`).
- `BundleCachingModuleTests` — what the module changes on a bundle response (#144).
- `SourceMapServingTests` — the source-map handler (serve/404) and route registration, including from parallel callers.
- `HtmlHelperExtensionsTests` — the default tag shapes, and that plain tags equal System.Web.Optimization's `DefaultTagFormat`.
- `RebaseCssUrlTransformTests` — bundle-relative CSS urls.
- `RecursivePatternTests` — the `folder/**/pattern` shapes net48 refuses (#106).
- `PublicApiShapeTests` — calls each public helper through an instance (compile-time proof) and checks by reflection that every public method is a classic extension method.
- `LiveHost/` — `samples/Mvc5Site` on the real System.Web pipeline, in-process (`LiveSiteFixture`, `InProcessHost`): `LiveSiteTests` (tags, SRI against served bytes, CSS rebasing and kept urls, source maps, path bundles, file order, `.min` substitution, `{version}` tokens), `FolderOrderTests` and `FileSetsClearedTests` (System.Web's own folder order, subfolders included, and missing includes, from plain bundles in `samples/Mvc5Site/Probes`, and the DragonBundles `**` registrations that must match them; ADR 0018, ADR 0019), `RenderCostTests` (one build per bundle across renders), and on throwaway copies (`SiteCopyFixture`) `DebugModeTests` and `HotReloadTests`.

net48 tests compile on Mac but only run on Windows. CI runs them on a `windows-latest` GitHub Actions runner, then
precompiles the views of `samples/Mvc5Site` with `aspnet_compiler` (`eng/precompile-mvc5-sample.ps1`). The layers and
the reasons for each are in [docs/testing.md](docs/testing.md).

`samples/CoreSite` is the ASP.NET Core counterpart of `samples/Mvc5Site`. Keep their shared bundle registrations
identical, and keep `CoreSite/wwwroot/{Content,Scripts}` in step with the MVC sample's files: the `e2e-browser` CI job
(`eng/e2e/`) checks both in IIS, Kestrel and Chromium, compares their bundle URLs, and checks cache-busting (cache headers, and a
source edit moving only that bundle's `?v=`) on each. One Kestrel target runs CoreSite
with `--SourceRoot` pointing at `samples/Mvc5Site`, so the MVC sample's files double as a just-migrated app's. The user-facing guide built on
them is [docs/migration-walkthrough.md](docs/migration-walkthrough.md).

## target frameworks

`net8.0;net10.0;net48`, built with the .NET 11 SDK (`global.json`; [ADR 0015](docs/decisions/0015-build-on-the-dotnet-11-sdk.md)). The ASP.NET Core implementation compiles for both `net8.0` and `net10.0` from the same source; ASP.NET Core types come from the versionless `<FrameworkReference Include="Microsoft.AspNetCore.App" />` (net8.0 + net10.0). System.Web types come from `Microsoft.AspNet.Web.Optimization` and `Microsoft.AspNet.Mvc` NuGet packages (net48 only). `Microsoft.NETFramework.ReferenceAssemblies` enables cross-compilation of the net48 target on Mac.

The net48 package references are **floors** consumers inherit (MVC 5.0.0, Web.Optimization 1.1.3, Newtonsoft.Json
13.0.1, the last only to lift WebGrease's vulnerable transitive 5.0.4). Don't raise them, and don't accept Dependabot
bumps for them; Dependabot is configured to ignore them ([ADR 0003](docs/decisions/0003-net48-dependency-floors.md)).

Every project has a committed `packages.lock.json` and CI restores with `--locked-mode`: commit lock file changes with
any `PackageReference` change ([ADR 0010](docs/decisions/0010-locked-nuget-restore.md)).

## decisions

Non-obvious decisions and platform facts that shaped the code are recorded as ADRs in [docs/decisions/](docs/decisions/)
(`NNNN-short-title.md`: Context / Decision / Consequences / Date). Write one when you make such a choice, and link it
from the code it explains.
