# migration walkthrough: System.Web.Optimization → DragonBundles → ASP.NET Core

How to move an ASP.NET MVC 5 app's bundles to ASP.NET Core without changing a single bundle URL. The two samples in
this repo are the before and after, and CI checks them in a real browser on every change:

| | app | host in CI |
|---|---|---|
| before | [`samples/Mvc5Site`](../samples/Mvc5Site) (MVC 5, .NET Framework 4.8) | IIS, integrated pipeline, at `/` and under a virtual directory |
| after | [`samples/CoreSite`](../samples/CoreSite) (ASP.NET Core, .NET 10) | Kestrel, at `/` and under `UsePathBase` |

The browser check ([`eng/e2e/check.mjs`](../eng/e2e/check.mjs)) asserts that both serve every path-named bundle at
the same path, with working SRI, CSS, scripts and source maps.

The steps split into two halves. **Steps 1–4 happen on the legacy app**, which keeps running on .NET Framework the
whole time, so you can deploy and verify after each one. **Steps 5–7 are the move itself**, and only the registration
and rendering syntax changes.

## 1. Start from what the app serves today

A typical `App_Start/BundleConfig.cs`:

```csharp
bundles.Add(new ScriptBundle("~/bundles/jquery").Include("~/Scripts/jquery-{version}.js"));
bundles.Add(new StyleBundle("~/Content/css").Include("~/Content/bootstrap.css", "~/Content/site.css"));
```

Before changing anything, write down for each bundle the files System.Web **actually serves, in the order it serves
them**. Request the bundle URL with optimizations on, or open it in devtools. Two System.Web behaviours make that
differ from what `BundleConfig` says:

- `{version}` and other wildcards expand to whatever files match. Two versions of a library in `Scripts/` means both
  are served, on both targets.
- With optimizations on, files are **reordered** (`jquery*`, `modernizr*`, `reset.css`, `normalize.css`... first), and
  a listed `x.js` with an `x.min.js` next to it is served **from `x.min.js`**. Both are verified in this repo's live
  tests (`LiveSiteTests`).

## 2. Install DragonBundles on the legacy app

```
dotnet add package DragonBundles
```

The package's net48 dependencies start at MVC 5.0 and System.Web.Optimization 1.1.3, so an MVC 5 app needs no other
upgrades ([ADR 0003](decisions/0003-net48-dependency-floors.md)).

## 3. Re-register each bundle under the same path

```csharp
using DragonBundles;

public static void RegisterBundles(BundleCollection bundles)
{
    bundles.ConfigureBundling(o =>
    {
        o.PreserveFileOrder = true;  // serve files in the order listed below, as ASP.NET Core will
        o.EmitIntegrity = false;     // optional: keep today's markup exactly; turn back on later
        o.EmitDataBundle = false;
    });

    // Same paths as before, files listed exactly as step 1 found them served.
    bundles.AddScriptBundle("~/bundles/jquery", "~/Scripts/jquery-{version}.min.js");
    bundles.AddStyleBundle("~/Content/css", "~/Content/bootstrap.css", "~/Content/site.css");
}
```

- A name starting with `~/` is the bundle's URL ([ADR 0006](decisions/0006-bundle-names-that-are-paths.md)).
- `{version}` tokens work as in `BundleConfig`, and match the same files on ASP.NET Core
  ([ADR 0009](decisions/0009-version-tokens-match-system-web.md)). If System.Web was serving a `.min.js` in place of
  the matched file, as it does for `jquery-{version}.js` in release mode, write the `.min` into the pattern
  (`jquery-{version}.min.js`) so both targets serve the same bytes.
- `ConfigureBundling` applies to bundles registered after it, so call it first.

## 4. Render with the DragonBundles helpers, and verify

In views (add `DragonBundles` to `Views/Web.config`'s namespaces, or `@using DragonBundles`):

```cshtml
@Styles.Render("~/Content/css")      →   @Html.StyleBundle("~/Content/css")
@Scripts.Render("~/bundles/jquery")  →   @Html.ScriptBundle("~/bundles/jquery")
```

Deploy and compare with step 1. With both attribute options off, the tags are `Styles.Render`'s and
`Scripts.Render`'s own ([ADR 0002](decisions/0002-optional-tag-attributes.md)). The bundle URLs are the same paths.
The bundle *bytes* differ, for two reasons. NUglify replaces WebGrease as the minifier. And DragonBundles rewrites
relative CSS `url()`s relative to the bundle, which a legacy `BundleConfig` may not have done (or did with
`CssRewriteUrlTransform`, which breaks under a virtual directory). Check that images and fonts still load. The files and their order are the same.

To serve a stylesheet exactly as before instead, keep its `url()`s as written: for a bundle that never used
`CssRewriteUrlTransform`, `bundles.AddStyleBundle("~/Content/css", o => o.RebaseUrls = false, ...)`; for single files
in a mixed bundle, `o => o.KeepUrlsIn.Add("~/Content/site.css")`. The same call works on ASP.NET Core in step 6
([ADR 0013](decisions/0013-keep-css-urls.md)). A kept `url()` resolves against the bundle's URL in production and
against the file's own URL in debug mode, as it did on System.Web.

This is a good place to stop for a while: the legacy app now runs on the same bundle definitions it will have on
ASP.NET Core, and it can minify modern CSS/JS that WebGrease rejected.

## 5. Move the static files, or point at them

ASP.NET Core serves from `wwwroot`. Move `Content/` and `Scripts/` there **with the same folder names**, so
`~/Content/site.css` still names the same file (see `samples/CoreSite/wwwroot`).

Or leave them where they are for now and set `o.SourceRoot = "."` in step 6: bundles are read from the project folder,
and the folders they need (sources, and what their CSS `url()`s point at, such as `fonts/`) are served from there. No
other file in the project folder is served. For `dotnet publish`, add
`<Content Include="Scripts\**;Content\**;fonts\**" CopyToPublishDirectory="PreserveNewest" />` to the project. CI
runs `samples/CoreSite` this way against `samples/Mvc5Site`'s own folders ([ADR 0014](decisions/0014-bundle-source-root.md)).
The move to `wwwroot` can then come later, without changing a URL.

## 6. Register the same bundles in `Program.cs`

```csharp
builder.Services.AddBundling(o =>
{
    o.EmitIntegrity = false;   // only if you turned it off in step 3
    o.EmitDataBundle = false;
    o.SourceRoot = ".";        // only if Scripts/ and Content/ stayed at the project root in step 5
});

app.UseBundling(bundles => bundles
    .AddScriptBundle("~/bundles/jquery", "~/Scripts/jquery-3.7.1.min.js")
    .AddStyleBundle("~/Content/css", "~/Content/bootstrap.css", "~/Content/site.css"));
```

The file lists are copied unchanged. `PreserveFileOrder` isn't needed: ASP.NET Core always bundles in the listed
order.

## 7. Render with the tag helpers

`_ViewImports.cshtml`: `@addTagHelper *, DragonBundles`

```cshtml
@Html.StyleBundle("~/Content/css")      →   <style-bundle name="~/Content/css" />
@Html.ScriptBundle("~/bundles/jquery")  →   <script-bundle name="~/bundles/jquery" />
```

Calls that only need the URL go through `IBundleUrls` (`@inject DragonBundles.IBundleUrls Bundles`):

```cshtml
@Scripts.Url("~/bundles/jquery")                               →   @Bundles.Script("~/bundles/jquery")
@Scripts.RenderFormat("<script src=\"{0}\" defer></script>",
                      "~/bundles/jquery")                       →   <script src="@Bundles.Script("~/bundles/jquery")" defer></script>
```

`Bundles.Script(...).Integrity` is the SRI value for the same build, if the custom tag should carry one. In
Development the service returns the bundle URL; `RenderFormat` repeated the format once per file there
([ADR 0012](decisions/0012-bundle-urls-service.md)).

A converted tag whose `name` got lost or misspelt fails the build with **DB0001**, naming the view and the element
([ADR 0011](decisions/0011-missing-bundle-name-fails.md)).

The bundles are served at the same URLs (`/Content/css?v=...`, `/bundles/jquery?v=...`). Source maps sit next to
them (`/bundles/jquery.map`), and everything works under a virtual directory or `UsePathBase`
([ADR 0007](decisions/0007-pathbase-and-bundle-relative-css-urls.md)).

## what to check after the move

- Every page loads its bundles: no 404s, no SRI errors in the console. `eng/e2e/check.mjs` does this for the samples;
  point it at your own pages the same way (`E2E_TARGETS`).
- Pages that rely on script order still work. With `PreserveFileOrder` on since step 3, the order didn't change in
  this step.
- Anything outside the app that requested bundle URLs (other sites, monitoring, cached HTML) still gets 200s.
