# 0004: net48 SRI comes from the cached bundle response

## Context

On net48, `@Html.StyleBundle` / `@Html.ScriptBundle` hash the bundle's bytes for the `integrity` attribute. They did it
with `Bundle.GenerateBundleResponse(context)` on every render.

In System.Web.Optimization 1.1.3 that method only *builds* a response: it reads the files and runs every transform
(for us, NUglify minification plus the JS source map). Caching is a separate pair of hooks, `Bundle.CacheLookup` and
`Bundle.UpdateCache`, which the bundle handler and `Styles.Url` / `Scripts.Url` use. So each page view rebuilt every
bundle on the page, even though the identical response was already cached (#81).

Measured on the real System.Web pipeline (`RenderCostTests`, in-process host): three renders plus one bundle request
built the bundle **4** times. Only the first build was needed.

## Decision

- Resolve the URL first (`Styles.Url` / `Scripts.Url`), which builds and caches the response if needed. Then read the
  integrity from `bundle.CacheLookup(context)`; only if that misses, build with `GenerateBundleResponse` and store it
  with `UpdateCache`, as the framework itself does.
- Memoise the hash per `BundleResponse` instance in a `ConditionalWeakTable`. A rebuilt bundle (file change, cache
  eviction) is a new instance, so its hash is recomputed. Old entries go when the old response is collected.

## Consequences

- One build per bundle per cache lifetime, shared by the page render and the bundle handler. The hash is computed
  once per build, not per render.
- The hash always comes from the same cached response the handler serves, so `integrity` and the served bytes cannot
  drift apart. `LiveSiteTests.Integrity_MatchesTheBytesTheBundleHandlerServes` checks this end to end.
- Relies on `CacheLookup` / `UpdateCache` being public virtuals of `Bundle`, as they are in 1.1.x (the floor, ADR 0003).

## Date

2026-11-30
