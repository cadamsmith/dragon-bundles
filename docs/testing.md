# testing

How dragon-bundles is tested, and why each layer exists. Commands are in [CONTRIBUTING.md](../CONTRIBUTING.md).

## layers

| Layer | Where | Runs on | Catches |
|---|---|---|---|
| Unit tests, ASP.NET Core | `tests/DragonBundles.Tests/*.cs` | net8.0, net10.0 (any OS) | provider, tag helper and minifier logic |
| Razor build, ASP.NET Core | `MissingBundleNameAnalyzerTests` (`dotnet build` of a throwaway Razor project) | net8.0, net10.0 | the DB0001 analyzer against what the installed SDK's Razor generator really emits |
| Packaged analyzer on older SDKs | `eng/check-package-consumer.sh` (a throwaway app built against the packed `.nupkg` with `-warnaserror`), CI job `test-net10` | .NET 8 and .NET 10 SDKs (any OS) | an analyzer built against a newer Roslyn than those SDKs' compilers load (CS9057, #135), and DB0001 not firing from the package |
| End-to-end HTTP, ASP.NET Core | `BundlingIntegrationTests` (`TestServer`) | net8.0, net10.0 | URLs, content types, served bytes |
| Unit tests, classic ASP.NET | `tests/DragonBundles.Tests/SystemWeb/` | net48 (Windows) | transforms, registration, source-map handler, tag format |
| Public API shape, classic ASP.NET | `SystemWeb/PublicApiShapeTests.cs` | net48 (compiles anywhere, runs on Windows) | helpers that don't bind the way a view calls them |
| Live System.Web host, classic ASP.NET | `SystemWeb/LiveHost/` + `samples/Mvc5Site/Testing/InProcessHost.cs` | net48 (Windows) | rendering, SRI against served bytes, CSS url rebasing, source-map serving, bundle build counts |
| Live System.Web, debug mode and hot reload | `SystemWeb/LiveHost/DebugModeTests`, `HotReloadTests` (`SiteCopyFixture`) | net48 (Windows) | per-file tags with `debug="true"`; a source edit rebuilding the bundle with a matching SRI |
| Real hosts in a real browser | `eng/e2e/` (`start-iis.ps1`, `start-core.ps1`, `check.mjs`), CI job `e2e-browser` | Windows CI | IIS integrated mode, virtual directories / PathBase, SRI accepted by Chromium, CSS and scripts applied, source maps resolving as devtools does, same URLs on both targets, cache headers and `?v=` changes on a source edit |
| View precompilation, classic ASP.NET | `samples/Mvc5Site` + `eng/precompile-mvc5-sample.ps1` | Windows CI, at MVC 5.3.0 and at the 5.0.0 floor | views that don't compile against the public API with an old C# compiler, or against the oldest supported MVC |

## samples/Mvc5Site

A minimal MVC 5 application. `Global.asax.cs` registers bundles by plain name (`site`, `app`) and by path
(`~/Content/styles`, `~/bundles/styles`, `~/bundles/legacy`), `{version}` tokens (`~/bundles/dragon`, `~/Content/theme`),
plus net48-only demos of file ordering and `.min`
substitution. `Views/Home/Index.cshtml` renders them with `@Html.StyleBundle` / `@Html.ScriptBundle`.
`samples/CoreSite` is its ASP.NET Core counterpart, with the same shared registrations and the same static files. It is an SDK-style `net48` project that builds into
`bin\` (not `bin\<Configuration>\<tfm>\`) with every package assembly copied, so it has the layout IIS and
`aspnet_compiler` expect. It is part of the solution, so `dotnet build` builds it on every OS, but it is never packed.

`Web.config` deliberately registers **no Roslyn CodeDom provider**. Views therefore compile with the C# 5 compiler
that ships with .NET Framework, the oldest one a legacy app can use. If the public API compiles there, it compiles
everywhere. See [ADR 0001](decisions/0001-net48-public-api-uses-classic-extension-methods.md) for why this matters.

The sample's MVC version is the `MvcVersion` property (default 5.3.0). CI builds it a second time with
`-p:MvcVersion=5.0.0`, the library's floor ([ADR 0003](decisions/0003-net48-dependency-floors.md)). The precompile
script works on a temp copy of the site and points its `System.Web.Mvc` binding redirect at the version in `bin`.

To run the precompile check yourself on Windows:

```powershell
dotnet build
./eng/precompile-mvc5-sample.ps1
```

`aspnet_compiler` is what `MvcBuildViews` runs. It runs `PreApplicationStartMethod`s (which is how MVC registers the
Razor build provider) but not `Application_Start`, so it checks compilation only, not rendering.

## live System.Web host

`LiveSiteFixture` starts `samples/Mvc5Site` once per test run with
`ApplicationHost.CreateApplicationHost(typeof(InProcessHost), "/", sitePath)`. That gives a real ASP.NET application in
its own AppDomain inside the test process, with no IIS. `InProcessHost.Get(url)` pushes a request through
`HttpRuntime.ProcessRequest` with a capturing `SimpleWorkerRequest` and returns status, headers and the exact response
bytes.

So these tests exercise what unit tests can't:

- `Application_Start` registers the bundles.
- The view is compiled at runtime by ASP.NET.
- `BundleTable.EnableOptimizations` is on, because `Web.config` has `debug="false"`.
- System.Web.Optimization's own handler serves the bundle.

Notes:

- `InProcessHost` lives in the **site's** assembly, because ASP.NET loads the host type from the site's `bin`.
  `HostResponse` is `[Serializable]` so it crosses the AppDomain boundary.
- The pipeline is the classic one (`SimpleWorkerRequest`), not IIS integrated mode. Modules registered only under
  `system.webServer` don't run.
- `SimpleWorkerRequest` on its own splits a path at its first `/` into FilePath and PathInfo (`/Content/styles` becomes
  `/Content` + `/styles`). IIS doesn't, and System.Web.Optimization skips requests whose FilePath is a real directory,
  so a bundle at `~/Content/styles` returned 404 until the host reported paths whole, as IIS does. Keep that override.
- `InProcessHost.StartCountingBuilds` appends a counting transform to a bundle and evicts its cached response. Tests use
  it to count how often a bundle's transforms run (#81, [ADR 0004](decisions/0004-net48-sri-from-the-cached-bundle-response.md)).
- All live tests share one host through the `LiveSiteGroup` collection. They must not depend on each other's order.

## site copies

`SiteCopyFixture` copies `samples/Mvc5Site` (without `obj/`) to a temp folder and hosts the copy, optionally with a
transformed `Web.config`. `DebugSiteFixture` flips `debug="false"` to `"true"`. `EditableSiteFixture` lets a test
edit source files. Each copy is its own ASP.NET application, so it can't disturb the shared `LiveSiteFixture`.

## browser checks (eng/e2e)

The `e2e-browser` CI job builds in Release, then:

1. `start-iis.ps1` installs IIS with ASP.NET 4.x if needed, and hosts the MVC 5 sample in an integrated-pipeline app
   pool twice: at the root of `:8080`, and as the application `/legacyapp` under an empty site on `:8081`.
2. `start-core.ps1` runs the ASP.NET Core sample (Production) on `:5080`, on `:5081` with `--PathBase=/coreapp`, and
   on `:5082` with no `wwwroot` and `--SourceRoot` pointing at `samples/Mvc5Site` (a just-migrated app, ADR 0014).
3. `check.mjs` (Playwright, headless Chromium) opens each and fails on:
   - any console error or failed request (a rejected SRI hash is both);
   - scripts that didn't run (`window.dragonReady`), or CSS that didn't apply, including the image a rewritten
     `url()` points at;
   - a source map or map source that doesn't resolve the way devtools resolves it;
   - any `~/` bundle served at different paths by the two apps;
   - a bundle or source map without `charset=utf-8`, or with a different `Content-Type` on another target (#141);
   - a shared bundle built from different files, or in a different order, by the two apps (the pages list them, #124);
   - a target's `forbidden` paths (files under its source root that no bundle needs) not being 404s;
   - a bundle at its rendered `?v=` that a cache may not keep for a year (`max-age` on Core, `Expires` on System.Web;
     either passes), or one at a stale `?v=` or without one, or a source map, that a cache may keep without
     revalidating: after a rebuild it would serve old bytes the page's new integrity rejects (#142).
4. Then, on each target with a `touch` file (the source of `~/Content/theme` it reads), `check.mjs` appends a rule to
   that file and fails unless every such target soon renders a new `?v=` and integrity for `~/Content/theme` alone,
   serves the rule at the new URL with that integrity, and stops caching the old URL. It restores the file, and each
   target must render the original URL and integrity again: the version comes from the bytes, on both hosts. Don't run
   it against a working copy you are editing.

To run it locally against the Core sample:

```sh
dotnet build -c Release
cd samples/CoreSite && ASPNETCORE_ENVIRONMENT=Production dotnet bin/Release/net10.0/CoreSite.dll --urls http://localhost:5080 &
cd eng/e2e && npm ci && npx playwright install chromium
E2E_TARGETS='[{"name":"core","url":"http://localhost:5080/","touch":"samples/CoreSite/wwwroot/Content/css/theme-1.2.0.css"}]' node check.mjs
```

## packaged analyzer (eng/check-package-consumer.sh)

The repo builds with the newest SDK, whose compiler loads any analyzer, so `MissingBundleNameAnalyzerTests` can't
notice an analyzer that an older SDK refuses. This script restores the packed package into a new web app, pinned to an
older SDK by its own `global.json`, and builds it twice: a valid app must build with `-warnaserror`, and one with
`<script-bundle />` must fail with DB0001. To run it yourself, with that SDK installed:

```bash
dotnet pack src/DragonBundles/DragonBundles.csproj -c Release -o artifacts/package
eng/check-package-consumer.sh artifacts/package 8
```

## what is not covered yet

- Browsers other than Chromium.
- Hot reload on IIS itself. It is covered on the in-process System.Web host, which uses the same file-dependency
  cache, and on Kestrel through the provider tests.
