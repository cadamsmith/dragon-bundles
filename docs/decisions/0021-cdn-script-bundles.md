# 0021: A script bundle's CDN copy is a registration setting, rendered as System.Web rendered it

## Context

System.Web.Optimization let a bundle name a copy on a CDN: `new ScriptBundle("~/bundles/jquery", cdnPath)`, with
`bundles.UseCdn = true` and `bundle.CdnFallbackExpression = "window.jQuery"`. With optimizations on, `Scripts.Render`
wrote the CDN tag, then a script that writes the local bundle's tag when the expression is falsy (#139). Its 1.1.3
format string:

```html
<script src="{cdnPath}"></script>
<script>({fallbackExpression})||document.write('<script src="{bundleUrl}"><\/script>');</script>
```

DragonBundles had no equivalent. Quelvo, which translates `BundleConfig`s, wrote that markup into the view by hand
(its ADR 0111), with `@Bundles.Script(...)` for the fallback URL.

## Decision

- **A registration setting, on both targets:** `AddScriptBundle(name, o => { o.CdnPath = ...; o.CdnFallbackExpression
  = ...; }, files)` (`ScriptBundleOptions`, TFM-neutral), and a global `BundlingOptions.UseCdn`, off by default as
  `BundleCollection.UseCdn` was. A `BundleConfig` translates line by line.
- **Scripts only.** System.Web also took a CDN path on a style bundle (a `<link>`, no fallback); no app Quelvo has seen
  uses one, and Quelvo refuses it.
- **When:** production on ASP.NET Core, optimizations on on classic ASP.NET, and `UseCdn`. Otherwise the local tags,
  per file in Development, as System.Web rendered them in debug mode.
- **Markup (`BundleTags.CdnScript`) follows ADR 0002.** With `EmitIntegrity` and `EmitDataBundle` off, it is
  System.Web's, byte for byte. With them on, the local tag inside the fallback carries the bundle's own `integrity`,
  `crossorigin` and `data-bundle`, as the plain local tag would, escaped for the single-quoted script string.
- **`ScriptBundleOptions.CdnIntegrity`**, optional: the CDN copy's hash, as the CDN publishes it. With `EmitIntegrity`
  on, the CDN tag carries it with `crossorigin="anonymous"`. DragonBundles can't compute it: that would mean fetching
  the CDN at startup.
- **net48 keeps the settings itself** (a `ConditionalWeakTable` per `Bundle`), not in System.Web's `Bundle.CdnPath`:
  with that set and `UseCdn` on, `Scripts.Url` returns the CDN's URL, and the fallback and the SRI hash need the local
  bundle's. `HtmlHelperExtensions` renders the CDN tags through `BundleTags`, also with `BundleTable.Bundles.UseCdn`
  set, as a legacy `BundleConfig` sets it.
- `CdnFallbackExpression` or `CdnIntegrity` without a `CdnPath` throws `ArgumentException` at registration.

## Consequences

- A bad `CdnIntegrity`, or a CDN that sends no CORS headers, makes the browser refuse the CDN copy. The fallback then
  loads the local bundle, so the page still works, but always from the local bundle.
- `IBundleUrls` is unchanged: it gives the local bundle's URL, which is the fallback's.
- The fallback expression is written into the page as given; it is the app's code, not user input.
- net48 rendering of the CDN tags is covered by the shared `BundleTags` tests, not the live host.

## Date

2026-12-12
