# 🐉 dragon-bundles: claude.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## commands

```bash
dotnet build                                        # build the solution
dotnet test                                         # run all tests
dotnet test --filter "FullyQualifiedName~StyleBundle"  # run a single test class
dotnet pack                                         # produce the NuGet .nupkg
```

## architecture

DragonBundles is a multi-targeted NuGet library supporting two runtimes:

- **`net8.0` / `net10.0`** — ASP.NET Core. Bundles CSS/JS at startup and serves them through static file middleware via a custom `IFileProvider`. Both TFMs compile from the same source.
- **`net48`** — Classic ASP.NET (System.Web). Integrates with `System.Web.Optimization` as a drop-in, replacing WebGrease with NUglify.

The runtimes have entirely separate source files. `src/DragonBundles/` contains the ASP.NET Core implementation (net8.0 + net10.0); `src/DragonBundles/SystemWeb/` contains the net48 implementation. MSBuild ItemGroup conditions in the `.csproj` select the right set per TFM.

### public api surface — net10.0

Only five types are public — everything else is `internal`:

- `IBundleConfigurator` — fluent interface for registering bundles (`AddStyleBundle`, `AddScriptBundle`)
- `BundlingExtensions` — `IServiceCollection.AddBundling(Action<BundlingOptions>?)` and `IApplicationBuilder.UseBundling(Action<IBundleConfigurator>)`
- `BundlingOptions` — global NUglify minification settings (`ScriptSettings` / `StyleSettings`) and which optional tag attributes to emit (`EmitIntegrity`, `EmitDataBundle`), configured via `AddBundling`
- `StyleTagHelper` — `<style-bundle name="...">` Razor tag helper
- `ScriptTagHelper` — `<script-bundle name="...">` Razor tag helper

### internal type hierarchy — net10.0

```
Bundle (abstract)
├── StyleBundle
└── ScriptBundle

BundleProvider<T> : IFileProvider (abstract)
├── StyleBundleProvider   — serves /bundles/css/*.min.css
└── ScriptBundleProvider  — serves /bundles/js/*.min.js

StyleTagHelper : TagHelper   (sealed, no shared base)
ScriptTagHelper : TagHelper  (sealed, no shared base)

BundleConfigurator : IBundleConfigurator
```

### request flow — net10.0

1. `AddBundling()` registers `StyleBundleProvider` and `ScriptBundleProvider` as singletons.
2. `UseBundling(configure)` runs the configure action (populating the providers), then calls `UseStaticFiles` with a `CompositeFileProvider` that layers the two bundle providers over `WebRootFileProvider`.
3. At startup, `BundleProvider<T>.Add()` resolves glob patterns via `Microsoft.Extensions.FileSystemGlobbing`, then in non-Development environments builds the bundle (`BuildContent()`) and publishes it as one immutable `BundleBuild` snapshot (content, source map, 8-char SHA-256 `Version`, `sha384-` `Integrity`, last-modified), swapped in with a single `Volatile.Write`. Missing source files throw `FileNotFoundException`.
4. In non-Development environments, `WatchBundle()` registers `IChangeToken` watchers on each source file. Changes are debounced (`RebuildDelay`, 100 ms). A rebuild publishes only if the sources were stable (same size and write time before and after the read) and non-empty; otherwise it retries, keeping the previous build served meanwhile ([ADR 0005](docs/decisions/0005-core-bundle-builds-are-published-atomically.md)).
5. Tag helpers use `Environments.Development` (not a custom string) to detect environment. In production they call `GetTag(name)`, which returns the `?v={Version}` URL and the integrity from **one** snapshot. Never read URL and integrity from separate snapshots. `UseBundling` sends `immutable` caching only when a request's `?v=` is the current build (`IsCurrentVersion`); otherwise `no-cache`.
6. Minified content is served in-memory via `BundleFileInfo : IFileInfo` — no files are written to disk.

### public api surface — net48

Every public net48 method is a classic `this` extension method, never a member of a C# 14 `extension` block: views are
compiled at runtime by an older C# compiler, and a static extension-block member can't be called on `Html` at all
([ADR 0001](docs/decisions/0001-net48-public-api-uses-classic-extension-methods.md)). `PublicApiShapeTests` enforces it.

Three types are public:

- `BundleCollectionExtensions` — `BundleCollection.AddStyleBundle(name, files...)` and `AddScriptBundle(name, files...)`, plus `ConfigureBundling(Action<BundlingOptions>)` for global NUglify settings (mirrors ASP.NET Core's `AddBundling`; options are held per-`BundleCollection` via a `ConditionalWeakTable` and read when bundles are registered). Registers bundles at `~/bundles/css/{name}` and `~/bundles/js/{name}` with NUglify transforms.
- `HtmlHelperExtensions` — `@Html.StyleBundle(name)` and `@Html.ScriptBundle(name)`. When optimizations are enabled, hand-builds the bundle tag with `integrity="sha384-..." crossorigin="anonymous" data-bundle="{name}"` (matching the ASP.NET Core tag helpers); when off, falls back to `Styles.Render` / `Scripts.Render` (per-file tags, no SRI).
- `BundlingOptions` — shared, TFM-neutral minification settings type (also public on net10.0), configured here via `ConfigureBundling`.

Internal types:

- `ListedOrderOrderer : IBundleOrderer` — pass-through orderer used when `BundlingOptions.PreserveFileOrder` is on, bypassing `BundleCollection.FileSetOrderList` so net48 bundles in the listed order like ASP.NET Core ([ADR 0008](docs/decisions/0008-preserve-file-order.md)). Off by default. Note that System.Web also substitutes `x.min.js` for a listed `x.js` in release mode; that is documented, not changed.
- `NUglifyStyleTransform : IBundleTransform` — replaces WebGrease's `CssMinify`
- `NUglifyScriptTransform : IBundleTransform` — replaces WebGrease's `JsMinify`; also generates the JS source map (see below)
- `SourceMapStore` — static in-memory map of bundle name → generated source-map JSON
- `SourceMapHandler : IHttpHandler` / `SourceMapRouteHandler : IRouteHandler` — serve the stored map at `bundles/js/{name}.min.js.map`

### minification

Uses **NUglify** (`Uglify.Css` / `Uglify.Js`) on both TFMs.

- net10.0: called at startup in each provider's `BuildContent()`, reading from `env.WebRootPath`. Also re-triggered by file watching (non-Development only).
- net48: called at request time by `System.Web.Optimization` via the `IBundleTransform` pipeline.

CSS files are preprocessed by `StyleBundleProvider.TransformFileContent()` before concatenation: relative `url()` references are rewritten **relative to the bundle's URL** (not root-absolute) by the TFM-neutral `CssUrlRebaser`, so they resolve under any `PathBase`. net48 uses the same code via the `RebaseCssUrlTransform` item transform; never go back to System.Web's `CssRewriteUrlTransform`, which ignores IIS virtual directories. The tag helpers prefix `ViewContext.HttpContext.Request.PathBase` to every URL they render ([ADR 0007](docs/decisions/0007-pathbase-and-bundle-relative-css-urls.md)).

JS files are separated by `";" + Environment.NewLine` before concatenation (`ScriptBundleProvider.ConcatenationToken`) to guard against ASI hazards at file boundaries.

### JS source maps

Script bundles emit a V3 source map plus a trailing `//# sourceMappingURL={name}.min.js.map` comment on both TFMs. The map-generation logic (per-file minify loop, pre-minified passthrough with output-line tracking, single trailing `sourceMappingURL`) lives in the TFM-neutral `ScriptMapMinifier.Minify(...)`, sharing `DeferredSourceMap` — both files are compiled into the net48 target via explicit `Compile Include` (like `BundlingOptions.cs`).

- net10.0: `ScriptBundleProvider.BuildContent()` builds `(sourceUrl, content)` pairs from `env.WebRootPath` and calls the helper; the map goes into the bundle's `BundleBuild` snapshot and is served in-memory at `{name}.min.js.map`.
- net48: `NUglifyScriptTransform` rebuilds the pairs from `BundleResponse.Files` (via `BundleFile.ApplyTransforms()` + `IncludedVirtualPath`) — the transform is handed already-concatenated content, so per-file info must come from `Files` — calls the helper, and stashes the map in the static in-memory `SourceMapStore` keyed by bundle name. `AddScriptBundle` registers one `System.Web.Routing.Route` (inserted at index 0, once) mapping `bundles/js/{name}.min.js.map` to `SourceMapHandler`, which serves the stored map as `application/json` with non-immutable caching. When `BundleResponse.Files` is unavailable (e.g. a unit test setting `Content` directly), the transform falls back to minifying the combined content with no map.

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
- net48: `HtmlHelperExtensions` hashes the served bytes at render time — `bundle.GenerateBundleResponse(context).Content`, which runs the full transform pipeline (so the hash covers the JS `sourceMappingURL` comment). It reads the response System.Web.Optimization has cached (`CacheLookup`), and builds and caches one (`UpdateCache`) only on a miss; the hash is memoised per response ([ADR 0004](docs/decisions/0004-net48-sri-from-the-cached-bundle-response.md)). Renders the tag through `BundleTags`. Falls back to `Styles.Render` / `Scripts.Render` when `BundleTable.EnableOptimizations` is false, the bundle is unregistered, or both optional attributes are off.

### tests

Tests live in `tests/DragonBundles.Tests/`. Internal types are exposed via `InternalsVisibleTo`. The project also multi-targets `net8.0;net10.0;net48` using the same conditional compile pattern as the main library.

**net10.0 tests** (root of `tests/DragonBundles.Tests/`):
- `StyleBundleProviderTests` / `ScriptBundleProviderTests` — provider logic. Tests that write files use a per-test temp directory cleaned up via `IDisposable`.
- `StyleTagHelperTests` / `ScriptTagHelperTests` — tag helper HTML output in dev vs production. Use real `TagHelperContext`/`TagHelperOutput` — no mocking needed.
- `BundlingIntegrationTests` — end-to-end HTTP tests using `TestServer` via `BundlingTestFixture` (`IClassFixture`). Verifies bundles are served at the correct URLs with correct content types and minified content; also confirms static files still pass through the `CompositeFileProvider`.
- `ScriptMapMinifierTests` — host-independent contract for the shared `ScriptMapMinifier` (sourceMappingURL append, per-source listing, pre-minified passthrough, no-map when all inputs are pre-minified). Primary local guard for source-map behavior on both TFMs since the net48 transform's map path only runs on a live host.
- `BundleTagsTests` — the full `EmitIntegrity` × `EmitDataBundle` matrix for both tag kinds.
- `TagHelperOptionsTests` — the tag helpers read `BundlingOptions` from DI and honour it in Development and production.
- `SriHashTests` — host-independent contract for the shared `SriHash` (`sha384-<base64>`, matches an independent SHA-384, deterministic/content-sensitive). Guards the SRI algorithm for both TFMs.

**net48 tests** (`tests/DragonBundles.Tests/SystemWeb/`):
- `NUglifyTransformTests` — `IBundleTransform` implementations (these hit the `Files == null` fallback, so the map path is covered by `ScriptMapMinifierTests`, not here) plus `SourceMapStore` round-trip. Uses a real `BundleResponse` with `null` context (transforms don't access context).
- `BundleCollectionExtensionsTests` — verifies virtual path registration and NUglify transform wiring via `GetBundleFor()`. Uses a fresh `new BundleCollection()` per test (never `BundleTable.Bundles`).
- `SourceMapServingTests` — host-free coverage of the source-map handler (serve/404) and the route `AddScriptBundle` registers.
- `HtmlHelperExtensionsTests` — the default tag shapes on net48, and that plain tags equal System.Web.Optimization's `DefaultTagFormat`. The render-time integrity computation needs a live host.

- `LiveHost/LiveSiteTests` / `LiveHost/RenderCostTests` — run `samples/Mvc5Site` in-process on the real System.Web pipeline (`LiveSiteFixture`, `InProcessHost`): rendered tags, SRI against served bytes, CSS rebasing, source maps, and one build per bundle across renders.
- `PublicApiShapeTests` — calls each public helper through an instance (compile-time proof) and checks by reflection that every public method is a classic extension method.

net48 tests compile on Mac but only run on Windows. CI runs them on a `windows-latest` GitHub Actions runner, then
precompiles the views of `samples/Mvc5Site` with `aspnet_compiler` (`eng/precompile-mvc5-sample.ps1`). The layers and
the reasons for each are in [docs/testing.md](docs/testing.md).

`samples/CoreSite` is the ASP.NET Core counterpart of `samples/Mvc5Site`. Keep their shared bundle registrations
identical, and keep `CoreSite/wwwroot/{Content,Scripts}` in step with the MVC sample's files: the `e2e-browser` CI job
(`eng/e2e/`) checks both in IIS, Kestrel and Chromium and compares their bundle URLs. The user-facing guide built on
them is [docs/migration-walkthrough.md](docs/migration-walkthrough.md).

## decisions

Non-obvious decisions and platform facts that shaped the code are recorded as ADRs in [docs/decisions/](docs/decisions/)
(`NNNN-short-title.md`: Context / Decision / Consequences / Date). Write one when you make such a choice, and link it
from the code it explains.

### target frameworks

`net8.0;net10.0;net48`. The ASP.NET Core implementation compiles for both `net8.0` and `net10.0` from the same source; ASP.NET Core types come from the versionless `<FrameworkReference Include="Microsoft.AspNetCore.App" />` (net8.0 + net10.0). System.Web types come from `Microsoft.AspNet.Web.Optimization` and `Microsoft.AspNet.Mvc` NuGet packages (net48 only). `Microsoft.NETFramework.ReferenceAssemblies` enables cross-compilation of the net48 target on Mac.

The net48 package references are **floors** consumers inherit (MVC 5.0.0, Web.Optimization 1.1.3, Newtonsoft.Json
13.0.1, the last only to lift WebGrease's vulnerable transitive 5.0.4). Don't raise them, and don't accept Dependabot
bumps for them; Dependabot is configured to ignore them ([ADR 0003](docs/decisions/0003-net48-dependency-floors.md)).
