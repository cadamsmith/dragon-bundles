# 0008: `PreserveFileOrder` makes net48 bundle in the listed order (opt-in)

## Context

The same registration could produce different bundles on the two targets (#93):

- **net48:** DragonBundles registers ordinary System.Web bundles, whose default orderer applies
  `BundleCollection.FileSetOrderList`. That moves files such as `reset.css`, `normalize.css`, `jquery*` and
  `modernizr*` first, whatever order they were listed in.
- **ASP.NET Core:** files are bundled exactly in the listed order.

Verified on the real System.Web pipeline (`LiveSiteTests.ByDefault_SystemWebMovesJQueryFirst`): a bundle listing
`app.js, jquery-1.0.0.js` is served with jQuery first. A script that depends on the order fails only at runtime, the
hardest kind of migration break to catch.

A second System.Web behaviour changes *which* bytes are served. With optimizations on, a listed `lib.js` that has a
`lib.min.js` next to it is served from `lib.min.js` (`BundleCollection.FileExtensionReplacementList`); verified by
`LiveSiteTests.InReleaseMode_SystemWebServesTheMinFileNextToAListedFile`. ASP.NET Core serves the file that is listed.

## Decision

- `BundlingOptions.PreserveFileOrder` (default `false`). On net48, bundles registered after it is set get a
  pass-through orderer (`ListedOrderOrderer`), so the listed order is served. On ASP.NET Core it has no effect: the
  listed order is the only behaviour.
- **Opt-in, not the default.** An app adopting DragonBundles on net48 should first get exactly the bytes it served
  before. Changing the order there is a decision the app makes, after checking.
- The `.min` substitution is **documented, not changed**. Matching it on ASP.NET Core, or switching it off on net48,
  would be a separate decision. The migration guidance is to list the `.min.js` file explicitly when that is what the
  legacy app served.

Whether listed order should become the net48 default in a future major version is left open for the owner.

## Consequences

- The migration path is: on the legacy app, list files in the order System.Web actually served them, turn on
  `PreserveFileOrder`, check nothing changed, then move to ASP.NET Core with identical registrations.
- `ConfigureBundling` options are read when each bundle is registered. Bundles registered before
  `PreserveFileOrder` is set keep System.Web's ordering, so set it first.
- Tests: `BundleCollectionExtensionsTests` (orderer assignment, before and after the option; pass-through order) and
  three `LiveSiteTests` on the real pipeline (default reordering, preserved order, `.min` substitution).

## Date

2026-12-01
