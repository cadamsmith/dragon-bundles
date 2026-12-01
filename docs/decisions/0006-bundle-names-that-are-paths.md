# 0006: a bundle name that starts with `~/` or `/` is the bundle's URL

## Context

Bundle URLs were fixed by the library: `/bundles/{css|js}/{name}.min.{css|js}` on ASP.NET Core, and
`~/bundles/{css|js}/{name}` on net48 (#79). A legacy `BundleConfig` uses its own paths (`~/bundles/jquery`,
`~/Content/css`), so adopting DragonBundles changed every bundle URL. Moving to ASP.NET Core changed them again,
because the two targets didn't even agree with each other. Anything requesting those URLs directly broke: cached
HTML, other sites, tests, monitoring, and any old-versus-new response comparison.

The obvious API, an optional `path` parameter before `params string[] files`, would make existing calls such as
`AddScriptBundle("app", "/js/a.js", "/js/b.js")` bind to the new overload with `"/js/a.js"` as the path. That's a
silent breaking change.

## Decision

- **The name is the path when it looks like one.** A name starting with `~/` or `/` is served at exactly that URL
  path on both targets (`"~/bundles/jquery"` → `/bundles/jquery`). The view refers to it by the same string. That is
  how `BundleConfig` and `@Scripts.Render("~/bundles/jquery")` already work, so a migration copies the strings it has.
  Other names keep today's URLs. No new methods, no overload ambiguity, non-breaking.
- `~/x` and `/x` are the same bundle. Paths are validated at registration: at least one segment, no trailing `/`,
  no `//`, query, fragment, backslash or space.
- **Source maps sit next to the bundle**, at `{path}.map`. The bundle's `sourceMappingURL` is its last segment plus
  `.map` (`jquery.map`), which resolves there. `ScriptMapMinifier` now takes the bundle's *file name*
  (`BundleAddress.ScriptFileName`) rather than its name. Plain names produce `{name}.min.js.map` as before.
- **ASP.NET Core:** path bundles have no file extension, so `UseBundling` installs a content-type provider that asks
  the bundle providers first (`text/css`, `text/javascript`, `application/json` for maps). The immutable or no-cache
  decision (ADR 0005) applies to any path a provider serves, not just `/bundles/*`. Source file paths may use `~/` as
  in `BundleConfig`.
- **net48:** the bundle is registered at the path as its virtual path. Each path script bundle gets its own map route
  (`bundles/jquery.map` → `FixedSourceMapRouteHandler`), inserted at index 0 like the shared one.
- The shared rules live in `BundleAddress`, which is compiled into both targets.

## Consequences

- An app can keep every bundle URL through the whole migration. With `EmitIntegrity`/`EmitDataBundle` off
  (ADR 0002) it keeps the tag markup too.
- A path bundle on ASP.NET Core shadows a static file at the same path, because the bundle providers come first in
  the composite file provider. On net48, System.Web.Optimization handles the bundle path before static files, as it
  always did.
- Not covered: `{version}` wildcards, `IncludeDirectory` and `Bundle.config`; users list files explicitly. Ordering
  differs by target: net48 bundles are ordinary System.Web bundles, so `BundleCollection.FileSetOrderList` still
  reorders known files (jquery, reset, normalize...). ASP.NET Core keeps the listed order. The README tells users to
  list files in the order the legacy app served them.
- `PathBase` was still not prepended to bundle URLs on ASP.NET Core when this was written. Fixed since by [ADR 0007](0007-pathbase-and-bundle-relative-css-urls.md).
- Tests: `PathBundleTests` and `BundleAddressTests` (ASP.NET Core, TestServer), `BundleCollectionExtensionsTests`
  (net48 registration and map route), and `LiveSiteTests.PathBundle_*` (net48 on the real System.Web pipeline via
  `samples/Mvc5Site`).

## Date

2026-11-30
