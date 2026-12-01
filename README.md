# 🐉 dragon-bundles

Modern CSS and JavaScript bundling and minification for **both** ASP.NET Core and classic ASP.NET (System.Web) — with one consistent API that makes migrating between them painless.

In development, source files are served individually for easy debugging. In production, they are concatenated, minified via [NUglify](https://github.com/trullock/NUglify), and served as a single fingerprinted file.

## why dragon-bundles

- **A migration bridge.** Bundle names, registration shape and bundle URLs stay the same across .NET Framework and .NET Core. Register a bundle at the path your `BundleConfig` already uses (`"~/bundles/jquery"`) and it is served at exactly that URL on both. Modernize a legacy MVC5 app one step at a time without rewriting your view layer or breaking anything that requests the old URLs.
- **Kills WebGrease on classic ASP.NET.** `System.Web.Optimization` still ships the abandoned WebGrease minifier, which struggles with modern CSS/JS. DragonBundles drops in [NUglify](https://github.com/trullock/NUglify) as a replacement with no other code changes.
- **Secure by default.** Production bundles are emitted with a [Subresource Integrity](https://developer.mozilla.org/en-US/docs/Web/Security/Subresource_Integrity) hash and `crossorigin` attribute automatically.
- **Zero build step, zero files on disk.** Bundles are built in-memory at startup and served through the pipeline. No node, no webpack, no generated artifacts to commit.
- **Automatic cache busting and hot reload.** Outside Development, content-hash `?v=` suffixes update whenever sources change, and source files are watched and re-minified without a restart.

<div>

<pre>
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
</pre>

</div>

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
| served at | `/bundles/jquery?v=...` | `/bundles/jquery?v=...` |
| source map | `/bundles/jquery.map` | `/bundles/jquery.map` |

- **A name that starts with `~/` or `/` is the bundle's URL.** `"~/bundles/jquery"` and `"/bundles/jquery"` are the
  same bundle. Any other name (`"site"`) is served under the library's own prefix instead:
  `/bundles/css/site.min.css` on ASP.NET Core, `/bundles/css/site` on classic ASP.NET.
- Source files can be written as `BundleConfig` writes them (`~/Scripts/app.js`) on both targets. On ASP.NET Core they
  are read from `wwwroot`, so move `Scripts/` and `Content/` there with the same folder names.
- Only the registration and rendering calls change. Pages, other sites and tests that request the bundle URLs keep
  working.
- To keep the markup identical too, turn off the extra tag attributes (see [tag attributes](#tag-attributes)).

Not supported: `{version}` tokens and `IncludeDirectory`; list the files explicitly instead.

Two System.Web behaviours can make the same registration serve different bytes on the two targets:

- **Order.** On classic ASP.NET, System.Web reorders known files (`jquery*`, `modernizr*`, `reset.css`,
  `normalize.css`... go first). ASP.NET Core bundles exactly in the listed order. Turn the reordering off so both match:

  ```csharp
  BundleTable.Bundles.ConfigureBundling(o => o.PreserveFileOrder = true);   // before registering bundles
  ```

- **`.min` files.** In release mode, a listed `lib.js` with a `lib.min.js` next to it is served from `lib.min.js` on
  classic ASP.NET. ASP.NET Core serves the file you list, so list `lib.min.js` explicitly if that's what was served.

The safe order of moves: on the legacy app, list files in the order System.Web served them, list the `.min.js` files it
substituted, turn on `PreserveFileOrder`, and check nothing changed. Then move to ASP.NET Core with the same
registrations.

A full step-by-step guide, with the two sample apps CI checks in a real browser, is in
[docs/migration-walkthrough.md](docs/migration-walkthrough.md).

## feature parity

Both builds share one API and produce the same production output shape (fingerprinted, minified, SRI-protected bundles). Where a capability is inherited from the host framework rather than implemented by DragonBundles, that's noted.

| Feature | classic ASP.NET (net48) | ASP.NET Core (net8 / net10) |
|---|---|---|
| Registration API | `AddStyleBundle` / `AddScriptBundle` | `AddStyleBundle` / `AddScriptBundle` |
| Rendering API | `@Html.StyleBundle` / `@Html.ScriptBundle` | `<style-bundle>` / `<script-bundle>` tag helpers |
| Minifier | NUglify (replaces WebGrease) | NUglify |
| Global minification settings | `ConfigureBundling` | `AddBundling` |
| Dev vs. prod switch | `BundleTable.EnableOptimizations` | `IWebHostEnvironment` (Development) |
| Minification timing | request time, cached by System.Web | startup |
| Content-hash cache busting (`?v=`) | ✓ (System.Web) | ✓ |
| Subresource Integrity + `crossorigin` (optional) | ✓ | ✓ |
| JS source maps | ✓ | ✓ |
| ASI-safe JS concatenation | ✓ | ✓ |
| CSS relative `url()` rebasing | ✓ (`CssRewriteUrlTransform`) | ✓ (custom rebasing) |
| Hot reload on source change | ✓ (System.Web cache invalidation) | ✓ (file watcher, non-Development) |
| Glob patterns in file lists | System.Web native wildcards | ✓ recursive (`**`) |
| Files written to disk | none | none |

## classic asp.net / system.web (.net framework 4.8)

DragonBundles integrates with `System.Web.Optimization` as a drop-in upgrade, replacing the default WebGrease minifier with NUglify.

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

In Razor views, add `@using DragonBundles` (or add it to `Web.config`), then:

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

Script bundles emit a [source map](https://developer.mozilla.org/en-US/docs/Glossary/Source_map) referenced from the minified file (`//# sourceMappingURL={name}.min.js.map`) and served at `~/bundles/js/{name}.min.js.map`, so browser devtools resolve the bundle back to the original source files — parity with the ASP.NET Core target. `AddScriptBundle` registers the route that serves it, so no extra wiring is needed.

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

In **Development**, each source file gets its own tag:

```html
<link rel="stylesheet" href="/css/base.css" data-bundle="site" />
<link rel="stylesheet" href="/css/layout.css" data-bundle="site" />
```

In **Production**, a single minified bundle is rendered with a [Subresource Integrity](https://developer.mozilla.org/en-US/docs/Web/Security/Subresource_Integrity) hash:

```html
<link rel="stylesheet" href="/bundles/css/site.min.css?v=a1b2c3d4" integrity="sha384-..." crossorigin="anonymous" data-bundle="site" />
```

The `?v=...` suffix is a content hash for cache busting, updated automatically whenever source files change. The `integrity` attribute is a SHA-384 hash of the bundle bytes the browser uses to verify the response wasn't tampered with.

Script bundles also emit a [source map](https://developer.mozilla.org/en-US/docs/Glossary/Source_map) (`app.min.js.map`) referenced from the minified file, so browser devtools resolve the minified bundle back to the original source files.

Bundles are minified at startup and served in-memory — no files are written to disk. In non-Development environments, source files are watched for changes and re-minified automatically without a restart.

Bundle responses at their current `?v=` are cached as `public, max-age=31536000, immutable`. Any other URL (no `?v=`,
or one from before a rebuild) is sent `no-cache`, so a cache never keeps stale bytes. Rebuilds wait for source files to
finish being written, and a page always gets a URL and integrity hash from the same build.

Relative `url()` references in CSS files are rewritten relative to the bundle's URL before minification, so stylesheets from different directories compose correctly, including when the app runs under a virtual directory or `UsePathBase`. The tag helpers also prefix the request's `PathBase`.

Source file paths accept glob patterns:

```csharp
bundles.AddStyleBundle("site", "/css/**/*.css");
```

Missing source files throw `FileNotFoundException` at startup.

### configuring minification

Pass a callback to `AddBundling` to control NUglify's minification of all bundles via
[`CodeSettings`](https://github.com/trullock/NUglify) (scripts) and `CssSettings` (styles):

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

## requirements

| Target | Runtime |
|---|---|
| `net8.0` | .NET 8, ASP.NET Core |
| `net10.0` | .NET 10, ASP.NET Core |
| `net48` | .NET Framework 4.8, ASP.NET MVC 5.0 or later, System.Web.Optimization 1.1.3 or later |
