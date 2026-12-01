# testing

How dragon-bundles is tested, and why each layer exists. Commands are in [CONTRIBUTING.md](../CONTRIBUTING.md).

## layers

| Layer | Where | Runs on | Catches |
|---|---|---|---|
| Unit tests, ASP.NET Core | `tests/DragonBundles.Tests/*.cs` | net8.0, net10.0 (any OS) | provider, tag helper and minifier logic |
| End-to-end HTTP, ASP.NET Core | `BundlingIntegrationTests` (`TestServer`) | net8.0, net10.0 | URLs, content types, served bytes |
| Unit tests, classic ASP.NET | `tests/DragonBundles.Tests/SystemWeb/` | net48 (Windows) | transforms, registration, source-map handler, tag format |
| Public API shape, classic ASP.NET | `SystemWeb/PublicApiShapeTests.cs` | net48 (compiles anywhere, runs on Windows) | helpers that don't bind the way a view calls them |
| Live System.Web host, classic ASP.NET | `SystemWeb/LiveHost/` + `samples/Mvc5Site/Testing/InProcessHost.cs` | net48 (Windows) | rendering, SRI against served bytes, CSS url rebasing, source-map serving, bundle build counts |
| View precompilation, classic ASP.NET | `samples/Mvc5Site` + `eng/precompile-mvc5-sample.ps1` | Windows CI, at MVC 5.3.0 and at the 5.0.0 floor | views that don't compile against the public API with an old C# compiler, or against the oldest supported MVC |

## samples/Mvc5Site

A minimal MVC 5 application: `Global.asax.cs` registers one style and one script bundle, and `Views/Home/Index.cshtml`
renders them with `@Html.StyleBundle` / `@Html.ScriptBundle`. It is an SDK-style `net48` project that builds into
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

## what is not covered yet

- IIS integrated-mode specifics, and a real browser checking the SRI and source maps. #55 tracks the rest of the
  end-to-end checklist.
