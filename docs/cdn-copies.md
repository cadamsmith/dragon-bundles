# cdn copies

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
