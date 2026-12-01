# 0003: net48 dependency floors

## Context

NuGet treats a package's dependency versions as minimums. The net48 target referenced `Microsoft.AspNet.Mvc` 5.3.0 and
`Newtonsoft.Json` 13.0.4, so installing DragonBundles forced an app still on MVC 5.0 to 5.2.x onto 5.3.0 (and its
binding redirects) first (#83). For a library whose job is to make a legacy app easier to move, that is backwards.

What the code needs:

- **MVC**: only `HtmlHelper`, `MvcHtmlString` and `IHtmlString`, all in MVC 5.0.0. The library builds against it.
- **System.Web.Optimization**: 1.1.3, the last 1.1.x release (2014). Every MVC 5 template since VS 2013 Update 1 ships it.
- **Newtonsoft.Json**: not used directly. `System.Web.Optimization` → `WebGrease` 1.5.2 → `Newtonsoft.Json` 5.0.4,
  which has a known high-severity advisory (GHSA-5crp-9r3c-p9vr, fixed in 13.0.1). The direct reference exists only to
  lift that transitive dependency out of the vulnerable range.

## Decision

- Floors: `Microsoft.AspNet.Mvc` **5.0.0**, `Microsoft.AspNet.Web.Optimization` **1.1.3**, `Newtonsoft.Json`
  **13.0.1** (the lowest fixed version, not the latest).
- Dependabot ignores these three packages: a version bump there is a breaking change for consumers, not routine
  maintenance. Security advisories still surface through Dependabot alerts; raise a floor only for one.
- The test project and `samples/Mvc5Site` reference the newest MVC (5.3.0) by default. CI also builds the sample with
  `-p:MvcVersion=5.0.0` and precompiles its views, so both ends of the supported range are exercised.
  `eng/precompile-mvc5-sample.ps1` rewrites the sample's `System.Web.Mvc` binding redirect to whatever version is in
  `bin`, as NuGet would in a real app.

## Consequences

- An MVC 5.0+ app can add DragonBundles without upgrading MVC; an app on a newer MVC keeps its own version (NuGet picks
  the highest requested), with the usual `System.Web.Mvc` binding redirect.
- Apps on `Newtonsoft.Json` below 13.0.1 are still moved up to it. That is intentional.
- Raising a floor needs a new ADR or an update to this one.

## Date

2026-11-30
