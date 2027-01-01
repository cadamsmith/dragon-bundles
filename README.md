# 🐉 dragon-bundles

[![NuGet](https://img.shields.io/nuget/v/DragonBundles.svg)](https://www.nuget.org/packages/DragonBundles)
[![CI](https://github.com/cadamsmith/dragon-bundles/actions/workflows/ci.yml/badge.svg)](https://github.com/cadamsmith/dragon-bundles/actions/workflows/ci.yml)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/cadamsmith/dragon-bundles/blob/main/LICENSE)
[![OpenSSF Scorecard](https://api.scorecard.dev/projects/github.com/cadamsmith/dragon-bundles/badge)](https://scorecard.dev/viewer/?uri=github.com/cadamsmith/dragon-bundles)
[![OpenSSF Best Practices](https://www.bestpractices.dev/projects/17596/badge)](https://www.bestpractices.dev/projects/17596)

CSS and JavaScript bundling and minification for **both** classic ASP.NET (System.Web, .NET Framework 4.8) and
ASP.NET Core, with the same registration API and the same bundle URLs on both.

- **Move an MVC 5 app to ASP.NET Core without changing a bundle URL.** Register each bundle at the path your
  `BundleConfig` already uses (`"~/bundles/jquery"`) and it is served at exactly that URL on both frameworks, before,
  during and after the migration. Only the registration and rendering calls change. The
  [step-by-step walkthrough](https://github.com/cadamsmith/dragon-bundles/blob/main/docs/migration-walkthrough.md) is
  built on two sample apps that CI checks in a real browser, on IIS and Kestrel, on every commit.
- **Replace WebGrease on .NET Framework today.** `System.Web.Optimization` still minifies with the abandoned WebGrease,
  which fails on modern CSS and JS (custom properties, `clamp()`, arrow functions, `?.`, `??`...). DragonBundles plugs
  [NUglify](https://github.com/jbest84/NUglify) into `System.Web.Optimization` instead; your bundles keep their paths.
  See the [minifier comparison](https://github.com/cadamsmith/dragon-bundles/blob/main/bench/MinifyComparison/README.md).

Also:

- **Subresource Integrity by default:** production tags carry an `integrity` hash of the exact bytes served.
- **No build step, no files on disk:** bundles are built in memory and served through the pipeline. No node, no
  webpack, no generated artifacts.
- **Cache busting and hot reload:** content-hash `?v=` URLs with long-lived caching; a changed source file gets a new
  bundle and a new `?v=`, with no restart.
- **JS source maps** on both frameworks, and correct URLs under an IIS virtual directory or `UsePathBase`.

```text
                                                       ____________
                                 (`-..________....---''  ____..._.-`
                                  \\`._______.._,.---'''     ,'
                                  ; )`.      __..-'`-.      /
                                 / /     _.-' _,.;;._ `-._,'
                                / /   ,-' _.-'  //   ``--._``._
                              ,','_.-' ,-' _.- (( =-    -. `-._`-._____
                            ,;.''__..-'   _..--.\\.--'````--.._``-.`-._`.
             _          |\,' .-''        ```-'`---'`-...__,._  ``-.`-.`-.`.
  _     _.-,'(__)\__)\-'' `     ___  .          `     \      `--._
,',)---' /|)          `     `      ``-.   `     /     /     `     `-.
\_____--.  '`  `               __..-.  \     . (   < _...-----..._   `.
 \_,--..__. \\ .-`.\----'';``,..-.__ \  \      ,`_. `.,-'`--'`---''`.  )
           `.\`.\  `_.-..' ,'   _,-..'  /..,-''(, ,' ; ( _______`___..'__
                   ((,(,__(    ((,(,__,'  ``'-- `'`.(\  `.,..______   SSt
                                                      ``--------..._``--.__
```

## installation

```
dotnet add package DragonBundles
```

## migrating from system.web to asp.net core

This is what DragonBundles is built for. Give each bundle the path your `BundleConfig` already uses, and its URL
stays the same before, during and after the move:

```csharp
// BundleConfig.cs today (System.Web.Optimization)
bundles.Add(new ScriptBundle("~/bundles/jquery").Include("~/Scripts/jquery-3.7.1.js"));
bundles.Add(new StyleBundle("~/Content/css").Include("~/Content/bootstrap.css", "~/Content/site.css"));
```

| | classic ASP.NET (net48) | ASP.NET Core (net8 / net10) |
|---|---|---|
| register | `bundles.AddScriptBundle("~/bundles/jquery", "~/Scripts/jquery-3.7.1.js")` | `bundles.AddScriptBundle("~/bundles/jquery", "~/Scripts/jquery-3.7.1.js")` |
| render | `@Html.ScriptBundle("~/bundles/jquery")` | `<script-bundle name="~/bundles/jquery">` |
| URL only | `@Scripts.Url("~/bundles/jquery")` | `@Bundles.Script("~/bundles/jquery")` (`IBundleUrls`) |
| served at | `/bundles/jquery?v=...` | `/bundles/jquery?v=...` |
| source map | `/bundles/jquery.map` | `/bundles/jquery.map` |

- **A name that starts with `~/` or `/` is the bundle's URL.** `"~/bundles/jquery"` and `"/bundles/jquery"` are the
  same bundle. Any other name (`"site"`) is served under the library's own prefix instead:
  `/bundles/css/site.min.css` on ASP.NET Core, `/bundles/css/site` on classic ASP.NET.
- Source files can be written as `BundleConfig` writes them (`~/Scripts/app.js`) on both targets. On ASP.NET Core they
  are read from `wwwroot`: move `Scripts/` and `Content/` there with the same folder names, or leave them where they
  are for now with `o.SourceRoot = "."` (see [source root](https://github.com/cadamsmith/dragon-bundles#source-root)).
- Only the registration and rendering calls change. Pages, other sites and tests that request the bundle URLs keep
  working.
- To keep the markup identical too, turn off the extra tag attributes (see [tag attributes](https://github.com/cadamsmith/dragon-bundles#tag-attributes)).

`{version}` tokens work on both targets and match the same files: `"~/Scripts/jquery-{version}.js"` serves every
`jquery-x.y.z.js` in `Scripts/` (not `.min`, `-vsdoc` or `.intellisense` files). So do `*` patterns, in the order
System.Web served a folder's files. `IncludeDirectory("~/Scripts/app", "*.js", true)` is written
`"~/Scripts/app/**/*.js"`: the folder's own files, then each subfolder's, by name. Without subfolders, it is
`"~/Scripts/app/*.js"`.

Two System.Web behaviours can make the same registration serve different bytes on the two targets:

- **Order.** On classic ASP.NET, System.Web reorders known files (`jquery*`, `modernizr*`, `reset.css`,
  `normalize.css`... go first). ASP.NET Core bundles exactly in the listed order. Turn the reordering off so both match:

  ```csharp
  BundleTable.Bundles.ConfigureBundling(o => o.PreserveFileOrder = true);   // before registering bundles
  ```

- **CSS `url()`s.** DragonBundles rewrites relative `url()`s so they point where they did from the source file.
  System.Web only did that for files included with `CssRewriteUrlTransform`. To keep a file's `url()`s as System.Web
  served them, register it with `o => o.RebaseUrls = false` or `o.KeepUrlsIn.Add(file)` (see
  [asp.net core usage](https://github.com/cadamsmith/dragon-bundles#usage-1)).

- **`.min` files.** In release mode, a listed `lib.js` with a `lib.min.js` next to it is served from `lib.min.js` on
  classic ASP.NET. ASP.NET Core serves the file you list, so list `lib.min.js` explicitly if that's what was served.
  In Development, the tag helpers still render the readable `lib.js` next to a listed `lib.min.js`, as debug mode did.

The safe order of moves: on the legacy app, list files in the order System.Web served them, list the `.min.js` files it
substituted, turn on `PreserveFileOrder`, and check nothing changed. Then move to ASP.NET Core with the same
registrations.

To check a moved bundle is built from the same files, in the same order, compare the two lists (app-relative, such as
`~/Scripts/app.js`). The bytes will differ anyway, since the minifier and CSS url rewriting changed:

```csharp
// classic ASP.NET, during a request: the files System.Web actually bundles (its ordering, .min substitution, {version})
IReadOnlyList<string> before = BundleTable.Bundles.ResolvedFiles("~/bundles/jquery");

// ASP.NET Core
IReadOnlyList<string> after = bundleUrls.Script("~/bundles/jquery").Files;   // IBundleUrls
```

A full step-by-step guide, with the two sample apps CI checks in a real browser, is in
[docs/migration-walkthrough.md](https://github.com/cadamsmith/dragon-bundles/blob/main/docs/migration-walkthrough.md).

## feature parity

Both builds share one API and produce the same production output shape (fingerprinted, minified, SRI-protected bundles). Where a capability is inherited from the host framework rather than implemented by DragonBundles, that's noted.

| Feature | classic ASP.NET (net48) | ASP.NET Core (net8 / net10) |
|---|---|---|
| Registration API | `AddStyleBundle` / `AddScriptBundle` | `AddStyleBundle` / `AddScriptBundle` |
| Rendering API | `@Html.StyleBundle` / `@Html.ScriptBundle` | `<style-bundle>` / `<script-bundle>` tag helpers |
| Bundle URL in code | `Scripts.Url` / `Styles.Url` (System.Web) | `IBundleUrls` |
| Minifier | NUglify (replaces WebGrease) | NUglify |
| Global minification settings | `ConfigureBundling` | `AddBundling` |
| Dev vs. prod switch | `BundleTable.EnableOptimizations` | `IWebHostEnvironment` (Development) |
| Minification timing | request time, cached by System.Web | startup |
| Content-hash cache busting (`?v=`) | ✓ (System.Web) | ✓ |
| Subresource Integrity + `crossorigin` (optional) | ✓ | ✓ |
| JS source maps (optional) | ✓ | ✓ |
| ASI-safe JS concatenation | ✓ | ✓ |
| Bundles served at legacy paths (`~/bundles/jquery`) | ✓ | ✓ |
| Works under a virtual directory / `UsePathBase` | ✓ | ✓ |
| CSS relative `url()` rebasing | ✓ (opt out per bundle or file) | ✓ (opt out per bundle or file) |
| Hot reload on source change | ✓ (System.Web cache invalidation) | ✓ (file watcher, non-Development) |
| CDN copy with a local fallback | ✓ (`UseCdn`, scripts) | ✓ (`UseCdn`, scripts) |
| Glob patterns in file lists | System.Web native wildcards | ✓ recursive (`**`) |
| Bundle in the listed file order | opt-in (`PreserveFileOrder`) | always |
| Files written to disk | none | none |

## classic asp.net / system.web (.net framework 4.8)

DragonBundles registers ordinary `System.Web.Optimization` bundles, with NUglify in place of WebGrease and its own
CSS url rewriting, so the framework's bundle handler, caching and `?v=` versioning keep working.

### setup

In `BundleConfig.cs`:

```csharp
using DragonBundles;

public static void RegisterBundles(BundleCollection bundles)
{
    bundles.AddStyleBundle("site", "~/Content/base.css", "~/Content/layout.css");
    bundles.AddScriptBundle("app", "~/Scripts/utils.js", "~/Scripts/app.js");
}
```

### usage

In Razor views, add `@using DragonBundles` (or add `DragonBundles` to the namespaces in `Views/Web.config`), then:

```cshtml
<head>
    @Html.StyleBundle("site")
</head>
<body>
    ...
    @Html.ScriptBundle("app")
</body>
```

Dev/prod rendering is controlled by `BundleTable.EnableOptimizations` — individual files in debug, single bundle in release, matching standard `System.Web.Optimization` behavior.

Script bundles emit a [source map](https://developer.mozilla.org/en-US/docs/Glossary/Source_map) next to the bundle (`~/bundles/js/{name}.min.js.map`, or `{path}.map` for a bundle named by a path), referenced from the minified file, so browser devtools resolve the bundle back to the original source files. `AddScriptBundle` registers the route that serves it, so no extra wiring is needed.

When optimizations are enabled, `@Html.StyleBundle` / `@Html.ScriptBundle` render the bundle tag with a [Subresource Integrity](https://developer.mozilla.org/en-US/docs/Web/Security/Subresource_Integrity) hash and `crossorigin="anonymous"` (`integrity="sha384-..."` over the exact served bytes) — matching the ASP.NET Core tag helpers. In debug (optimizations off), they fall back to plain per-file tags with no SRI. The hash assumes bundles are served as UTF-8 (the default); a non-UTF-8 `<globalization responseEncoding>` would change the served bytes and break the integrity check.

To control NUglify's output, call `ConfigureBundling` before registering bundles — the same
global model as ASP.NET Core's `AddBundling`:

```csharp
using NUglify.Css;

bundles.ConfigureBundling(o =>
{
    o.ScriptSettings.PreserveImportantComments = true;
    o.StyleSettings.CommentMode = CssComment.None;
});
```

## asp.net core (.net 8 / .net 10)

### setup

In `Program.cs`:

```csharp
builder.Services.AddBundling();

// ...

app.UseBundling(bundles =>
{
    bundles
        .AddStyleBundle("site", "/css/base.css", "/css/layout.css")
        .AddScriptBundle("app", "/js/utils.js", "/js/app.js");
});
```

In `_ViewImports.cshtml`:

```cshtml
@addTagHelper *, DragonBundles
```

### usage

```cshtml
<head>
    <style-bundle name="site"></style-bundle>
</head>
<body>
    ...
    <script-bundle name="app"></script-bundle>
</body>
```

`name` is required. An element without it fails the build with **DB0001**, which names the view and the element; a
view compiled at runtime throws when it renders instead.

In **Development**, each source file gets its own tag:

```html
<link rel="stylesheet" href="/css/base.css" data-bundle="site" />
<link rel="stylesheet" href="/css/layout.css" data-bundle="site" />
```

A listed `x.min.js` or `x.min.css` with an `x.js` or `x.css` next to it gets a tag for the readable file instead. The
bundle itself is still built from the files you list.

In **Production**, a single minified bundle is rendered with a [Subresource Integrity](https://developer.mozilla.org/en-US/docs/Web/Security/Subresource_Integrity) hash:

```html
<link rel="stylesheet" href="/bundles/css/site.min.css?v=a1b2c3d4" integrity="sha384-..." crossorigin="anonymous" data-bundle="site" />
```

The `?v=...` suffix is a content hash for cache busting, updated automatically whenever source files change. The `integrity` attribute is a SHA-384 hash of the bundle bytes the browser uses to verify the response wasn't tampered with.

Script bundles also emit a [source map](https://developer.mozilla.org/en-US/docs/Glossary/Source_map) next to the bundle (`app.min.js.map`, or `{path}.map` for a bundle named by a path), referenced from the minified file, so browser devtools resolve the minified bundle back to the original source files.

Bundles are minified at startup and served in-memory — no files are written to disk. In non-Development environments, source files are watched for changes and re-minified automatically without a restart.

Bundle responses at their current `?v=` are cached as `public, max-age=31536000, immutable`. Any other URL (no `?v=`,
or one from before a rebuild) is sent `no-cache`, so a cache never keeps stale bytes. Rebuilds wait for source files to
finish being written, and a page always gets a URL and integrity hash from the same build.

Relative `url()` references in CSS files are rewritten relative to the bundle's URL before minification, so stylesheets from different directories compose correctly, including when the app runs under a virtual directory or `UsePathBase`. The tag helpers also prefix the request's `PathBase`.

A browser ignores an `@import` that comes after any other CSS rule, so in a bundle it only works in the files before the
first rule. On ASP.NET Core, a warning at startup names a file whose `@import` is lost that way. List the imported
stylesheet in the bundle instead.

To serve a stylesheet's `url()`s exactly as written instead, as System.Web did for a file included without
`CssRewriteUrlTransform`, set it per bundle or per file (same API on classic ASP.NET):

```csharp
bundles
    .AddStyleBundle("~/Content/css", o => o.RebaseUrls = false, "~/Content/bootstrap.css", "~/Content/site.css")
    .AddStyleBundle("~/Content/vendor", o => o.KeepUrlsIn.Add("~/Content/legacy.css"),
        "~/Content/legacy.css", "~/Content/font-awesome.css");   // only legacy.css is kept as written
```

A kept `url()` resolves against the bundle's URL, so it reaches a different file in Development, where each
stylesheet is served from its own URL.

### bundle URLs in code

For markup the tag helpers don't write (a script loader, inline JS, a custom tag), inject `IBundleUrls`. It replaces
`Scripts.Url` / `Styles.Url` and `RenderFormat`:

```cshtml
@inject DragonBundles.IBundleUrls Bundles

<script>loadScript("@Bundles.Script("~/bundles/jquery")");</script>

@{ DragonBundles.BundleReference css = Bundles.Style("~/Content/css"); }
<link rel="preload" as="style" href="@css.Url" integrity="@css.Integrity" crossorigin="anonymous" />
```

The URL is the one the tag helpers render: under the request's `PathBase`, with the current build's `?v=`, and
`Integrity` comes from the same build. An unknown name throws. In Development it is still the bundle's URL (built on
each request), not one per source file.

Source file paths accept glob patterns:

```csharp
bundles.AddStyleBundle("site", "/css/**/*.css");
```

Matches come in System.Web's order: a folder's own files, then each subfolder's, names compared ordinal and
case-insensitive. `-vsdoc.js`, `.intellisense.js`, `.min.` and `.map` files are left out.

Outside Development, a missing source file throws `FileNotFoundException` at startup. In Development, files aren't
read at startup, so a missing one shows up as a 404 for its per-file tag.

### source root

Sources are read from `wwwroot` by default. An app that still has its legacy `Scripts/` and `Content/` at the project
root can read them from there:

```csharp
builder.Services.AddBundling(o => o.SourceRoot = ".");   // relative to the content root, or absolute
```

`UseBundling` then also serves, after `wwwroot`, the top-level folders of that root the bundles need: the ones their
source files are in (Development renders a tag per file) and the ones their CSS `url()`s point into, such as `fonts/`.
Nothing else under it is served, so `appsettings.json`, views and code stay private. `dotnet publish` only copies
`wwwroot`, so include the folders:

```xml
<ItemGroup>
  <Content Include="Scripts\**;Content\**;fonts\**" CopyToPublishDirectory="PreserveNewest" />
</ItemGroup>
```

Moving the folders to `wwwroot` later, and dropping the option, changes no URL. Classic ASP.NET ignores `SourceRoot`.

### configuring minification

Pass a callback to `AddBundling` to control NUglify's minification of all bundles via
[`CodeSettings`](https://github.com/jbest84/NUglify) (scripts) and `CssSettings` (styles):

```csharp
using NUglify.Css;

builder.Services.AddBundling(o =>
{
    o.ScriptSettings.PreserveImportantComments = true;
    o.StyleSettings.CommentMode = CssComment.None;
});
```

## tag attributes

Production tags carry `integrity`, `crossorigin="anonymous"` and `data-bundle="{name}"` by default. Turn them off
with the same options call that configures minification:

```csharp
// ASP.NET Core
builder.Services.AddBundling(o =>
{
    o.EmitIntegrity = false;   // drops integrity + crossorigin
    o.EmitDataBundle = false;  // drops data-bundle
});

// classic ASP.NET
BundleTable.Bundles.ConfigureBundling(o =>
{
    o.EmitIntegrity = false;
    o.EmitDataBundle = false;
});
```

With both off, tags are exactly what `@Styles.Render` / `@Scripts.Render` emit
(`<link href="..." rel="stylesheet"/>` and `<script src="..."></script>`), so pages keep their markup when you move off
`System.Web.Optimization`.

## cdn copies

A script bundle can name a copy on a CDN, as System.Web's `new ScriptBundle(path, cdnPath)` did, and a script
expression that is falsy when that copy didn't load:

```csharp
// ASP.NET Core
builder.Services.AddBundling(o => o.UseCdn = true);
app.UseBundling(bundles => bundles.AddScriptBundle("~/bundles/jquery", o =>
{
    o.CdnPath = "https://code.jquery.com/jquery-3.7.1.min.js";
    o.CdnFallbackExpression = "window.jQuery";
    o.CdnIntegrity = "sha384-...";   // optional: the hash the CDN publishes
}, "~/Scripts/jquery-3.7.1.min.js"));

// classic ASP.NET: the same overload on BundleTable.Bundles, with ConfigureBundling(o => o.UseCdn = true)
```

Outside Development (with optimizations on, on classic ASP.NET), the tag loads the CDN copy, then the local bundle if
the expression is falsy:

```html
<script src="https://code.jquery.com/jquery-3.7.1.min.js"></script>
<script>(window.jQuery)||document.write('<script src="/bundles/jquery?v=..."><\/script>');</script>
```

That is `Scripts.Render`'s markup with the tag attributes off. With them on, the CDN tag carries `CdnIntegrity` and the
local tag the bundle's own `integrity`. In Development, the local files are rendered. Without `UseCdn`, the CDN path is
ignored, as System.Web ignored it.

## source maps

Script bundles come with a source map by default, which lets anyone with browser devtools read the original source
files. System.Web.Optimization served none. To stop publishing them:

```csharp
builder.Services.AddBundling(o => o.EmitSourceMaps = false);                 // ASP.NET Core
BundleTable.Bundles.ConfigureBundling(o => o.EmitSourceMaps = false);        // classic ASP.NET, before registering bundles
```

Script bundles then end without the `//# sourceMappingURL=` comment, and no map is served. The rest of each bundle is
unchanged, but its bytes, and so its `?v=` and `integrity`, change once.

## requirements

| Target | Runtime |
|---|---|
| `net8.0` | .NET 8, ASP.NET Core |
| `net10.0` | .NET 10, ASP.NET Core |
| `net48` | .NET Framework 4.8, ASP.NET MVC 5.0 or later, System.Web.Optimization 1.1.3 or later |

## verifying a package

Each [GitHub release](https://github.com/cadamsmith/dragon-bundles/releases) carries the `.nupkg` and its SLSA Build
Level 3 provenance, built and signed by [`build-package.yml`](.github/workflows/build-package.yml)
([ADR 0022](docs/decisions/0022-signed-release-provenance.md)). Check a package downloaded from the release with the
GitHub CLI:

```bash
gh attestation verify DragonBundles.0.9.0.nupkg --repo cadamsmith/dragon-bundles \
  --signer-workflow cadamsmith/dragon-bundles/.github/workflows/build-package.yml
```

The copy on nuget.org won't pass this check: nuget.org adds its own repository signature, `.signature.p7s`, which
changes the file's hash. NuGet verifies that signature when it installs a package, and `dotnet nuget verify --all
DragonBundles.0.9.0.nupkg` checks it by hand. Apart from `.signature.p7s`, the two copies have the same contents.
