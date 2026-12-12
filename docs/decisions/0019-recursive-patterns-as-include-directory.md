# 0019: `folder/**/pattern` is `IncludeDirectory` with subfolders, on both targets

## Context

A `BundleConfig` writes `IncludeDirectory("~/Scripts/app", "*.js", true)`. DragonBundles registrations are file lists,
the same on both targets (#106):

- ASP.NET Core already took glob patterns, but sorted their matches by the whole path with .NET's culture-sensitive
  comparer. A folder's own files and its subfolders' came mixed together, in an order System.Web never served, and
  `x-vsdoc.js` and `x.intellisense.js` were served, which System.Web leaves out (ADR 0009, ADR 0018).
- On net48 each path goes to System.Web's `Include`, which takes `*` only in the file name. `IncludeDirectory` takes no
  `IItemTransform`, so a style bundle would lose its `url()` rebasing (ADR 0007, ADR 0013).

ADR 0018 measured one subfolder level. Siblings and deeper levels are pinned here with `samples/Mvc5Site/Probes/deep/`:
the sibling folders `a-y`, `a_x` and `B` sort differently by ordinal, ordinal case-insensitive and culture comparison,
and `a-y` has a subfolder `n`.

## Decision

- **`"~/Scripts/app/**/*.js"` stands for `IncludeDirectory("~/Scripts/app", "*.js", true)`** on both targets. Only that
  shape is portable: a folder with no wildcard, then `/**/`, then a file name pattern with `*` only. net48 throws
  `ArgumentException` at registration for anything else containing `/**/`. ASP.NET Core still takes any glob.
- **Order:** a folder's own files first, then each subfolder in turn, with its own subfolders before the next sibling.
  Names compare ordinal and case-insensitive. ASP.NET Core applies it to every glob (`FolderOrder.Comparer`), and
  leaves out the two ignored suffixes the live host has shown System.Web dropping: `-vsdoc.js` (ADR 0018) and
  `.intellisense.js` (ADR 0009). Whatever else System.Web's ignore list drops is not pinned.
- **On net48 the pattern becomes one `Include("folder/pattern")` per folder with a matching file**, in that order
  (`RecursivePattern`), each with the bundle's item transform. System.Web then orders and filters each folder itself.
  Folders are listed through `BundleTable.VirtualPathProvider` at registration.
- `FolderOrderTests` on the live host checks that System.Web's own `IncludeDirectory(..., true)` serves `Probes/deep` in
  this order, that the DragonBundles registration resolves to the same files, and that a recursive style bundle's
  `url()`s are rebased. The ASP.NET Core `FolderOrderTests` read the same folders.

## Consequences

- An ASP.NET Core glob may serve its files in a new order, so the bundle's `?v=` and integrity change once. Only
  names that differ in punctuation, case or digits against letters move; Quelvo, which writes explicit file lists,
  is not affected.
- On net48 a subfolder created after startup is bundled after the next restart. ASP.NET Core resolves every pattern
  at registration anyway.
- What System.Web does with a `.min.js` next to a file a folder pattern matches is not pinned here; ASP.NET Core leaves
  `.min.` files out of a glob, as before.
- A file in a folder System.Web's file sets name (`jquery-*`) still moves first on net48 unless `PreserveFileOrder` is
  on (ADR 0008).

## Date

2026-12-12
