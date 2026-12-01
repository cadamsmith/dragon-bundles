# testing

How dragon-bundles is tested, and why each layer exists. Commands are in [CONTRIBUTING.md](../CONTRIBUTING.md).

## layers

| Layer | Where | Runs on | Catches |
|---|---|---|---|
| Unit tests, ASP.NET Core | `tests/DragonBundles.Tests/*.cs` | net8.0, net10.0 (any OS) | provider, tag helper and minifier logic |
| End-to-end HTTP, ASP.NET Core | `BundlingIntegrationTests` (`TestServer`) | net8.0, net10.0 | URLs, content types, served bytes |
| Unit tests, classic ASP.NET | `tests/DragonBundles.Tests/SystemWeb/` | net48 (Windows) | transforms, registration, source-map handler, tag format |
| Public API shape, classic ASP.NET | `SystemWeb/PublicApiShapeTests.cs` | net48 (compiles anywhere, runs on Windows) | helpers that don't bind the way a view calls them |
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

## what is not covered yet

- Rendering on a live System.Web pipeline (SRI hashes, `?v=`, source-map serving) runs only on a real host; #55 tracks it.
