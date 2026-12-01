# 0002: optional tag attributes, and the plain format matches System.Web.Optimization

## Context

Production bundle tags always carried `integrity`, `crossorigin` and `data-bundle`. That is a good default, but an app
moving from `System.Web.Optimization`'s `@Styles.Render` / `@Scripts.Render` then renders different markup than before.
That breaks snapshot tests of rendered HTML and any old-versus-new page comparison during a migration (#80).

`System.Web.Optimization` renders tags from two public, settable format strings:

| | `DefaultTagFormat` |
|---|---|
| `Styles` | `<link href="{0}" rel="stylesheet"/>` |
| `Scripts` | `<script src="{0}"></script>` |

Note the attribute order and the missing space before `/>` on the link: dragon-bundles' own tags put `rel` first and
self-close with ` />`, so "drop the extra attributes" is not enough to match.

## Decision

- `BundlingOptions` gets `EmitIntegrity` (integrity + crossorigin) and `EmitDataBundle`, both default `true`
  (non-breaking). They are set the same way as the minifier settings: `AddBundling(o => ...)` on ASP.NET Core,
  `BundleTable.Bundles.ConfigureBundling(o => ...)` on net48.
- Tag formatting moves into the TFM-neutral `BundleTags`, compiled into both targets, so both render identical markup.
- When a tag has **no optional attribute to emit**, `BundleTags` uses the two `DefaultTagFormat` strings above verbatim.
  On net48 the helpers go further and call `Styles.Render` / `Scripts.Render` directly, so the output is the
  framework's own (including any app-customised `DefaultTagFormat`) and no SRI hash is computed.
- On ASP.NET Core the plain format is a constant: it matches System.Web's *default*. An app that customised
  `DefaultTagFormat` needs its own tag markup.

## Consequences

- With both options off, a page moved from `@Styles.Render("~/bundles/x")` to dragon-bundles renders the same tag shape;
  only the URL can differ (see #79 for keeping URLs).
- net48 Development (optimizations off) tags never had `data-bundle`, because they come from `Styles.Render`; Core
  Development tags have it unless `EmitDataBundle` is off. That asymmetry predates this change.
- Covered by `BundleTagsTests` (full option matrix, any OS), `TagHelperOptionsTests` (options read from DI) and
  `SystemWeb/HtmlHelperExtensionsTests` (plain tags equal `DefaultTagFormat` at runtime on net48).

## Date

2026-11-30
