# 0012: bundle URLs on ASP.NET Core come from an injectable IBundleUrls

## Context

System.Web.Optimization had more than `Render`: `Scripts.Url("~/bundles/x")` / `Styles.Url` gave a bundle's versioned
URL (for script loaders and inline JS), and `Scripts.RenderFormat` / `Styles.RenderFormat` wrapped it in a custom tag
(#121). On ASP.NET Core, DragonBundles only had the two tag helpers, and the types that know a bundle's URL are
internal, so a migrated view had nothing to call. net48 still has `Scripts.Url`, which DragonBundles' registrations
feed, so this is ASP.NET Core only.

Things the replacement must get right:

- It must be the URL the tag helpers render: the request's `PathBase` (ADR 0007), the current build's `?v=`, and the
  integrity of that same build (ADR 0005). URL and integrity from two snapshots could disagree across a rebuild.
- In Development nothing is built at startup (pages use per-file tags), so the bundle URL served empty bytes. System.Web's
  `Scripts.Url` pointed at a working bundle in debug mode too, and a script loader given that URL needs real code.

## Decision

- A public interface `IBundleUrls`, registered as a singleton by `AddBundling`, with `Script(name)` and `Style(name)`
  returning `BundleReference(Url, Integrity)`. `BundleReference.ToString()` is the URL, so
  `@Bundles.Script("~/bundles/jquery")` replaces `@Scripts.Url("~/bundles/jquery")` as is. `RenderFormat` becomes
  markup written around `.Url` (and `.Integrity`), which needs no format-string API.
- A service rather than a tag helper: it works in views (`@inject`), controllers, minimal APIs and tag helpers of the
  app's own, and a `RenderFormat` format string is clearer as plain markup with the URL in it than as a tag helper
  attribute.
- `PathBase` comes from `IHttpContextAccessor`, which `AddBundling` now registers (`AddHttpContextAccessor`). The
  alternative, passing `HttpContext` to every call, makes the common view call noisier for a dependency that is cheap
  and that most apps already register. Outside a request there is no `PathBase` to add.
- URL and integrity come from one build via `BundleProvider.FindTag`, the same snapshot read as the tag helpers'
  `GetTag`.
- In Development, a bundle requested by URL (the bundle or its source map) is built on each request: always current,
  never cached. Production is unchanged.
- An unknown name throws `InvalidOperationException`, naming the bundle. A silent fallback URL would 404 at runtime.

## Consequences

- `AddBundling` registers `IHttpContextAccessor`. Apps that didn't have it now do.
- In Development the service returns the bundle URL, not one URL per source file as `RenderFormat` produced in debug
  mode. Code that needs per-file tags in Development should use the tag helpers.
- Requesting a bundle URL in Development reads and minifies its sources on each request. Only `IBundleUrls` and direct
  requests reach it; the tag helpers' per-file tags don't.
- The tag helpers still render a fallback URL for an unknown name. That is unchanged here.
- Tests: `BundleUrlsTests` (TestServer under `UsePathBase("/myapp")`: URL equals the tag helper's, integrity matches
  the served bytes, immutable caching, unknown names, outside a request) and `DevelopmentBundleUrlsTests`.

## Date

2026-12-06
