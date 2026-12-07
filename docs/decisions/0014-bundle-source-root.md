# 0014: bundle sources can be read from outside wwwroot, and only what bundles need is served

## Context

On ASP.NET Core, bundle sources were read from the web root (`wwwroot`). A just-migrated MVC 5 app still has
`Scripts/` and `Content/` at the project root, so outside Development it threw `FileNotFoundException` at startup until
the files moved (#122). The move is a separate step that a migration tool can't always do in the same change.

Bundles aren't the only thing that needs those files:

- In Development the tag helpers render one tag per source file, and those URLs are served as static files.
- In every environment, CSS `url()`s point at images and fonts next to the stylesheets, or in a sibling folder: the
  MVC 5 template's `Content/bootstrap.css` points at `../fonts/`, a top-level folder with no bundle source in it.

Serving the project folder as static files would expose `appsettings.json`, code and views. IIS served the legacy app's
folder too, but behind request filtering and handler mappings ASP.NET Core doesn't have.

## Decision

- `BundlingOptions.SourceRoot` (ASP.NET Core only; no effect on net48): an absolute path, or one relative to the
  content root (`"."`). It replaces the web root for reading, globbing, `{version}` tokens and change watching. A path
  that doesn't exist throws at startup. Its files are read through one `BundleSourceRoot` singleton shared by both
  providers, so there is one file watcher.
- `UseBundling` then also serves files from that root, after the bundles and `wwwroot` (a file moved to `wwwroot` wins).
  `SourceFoldersFileProvider` serves only an allow-list worked out at startup:
  - the top-level folder of every resolved bundle source (`/Scripts`, `/Content`);
  - the top-level folder of every file a style source's relative `url()` points at (`/fonts`), resolved from the
    stylesheet's folder. For a file whose urls the bundle keeps as written (ADR 0013), also resolved from the
    bundle's URL, where the browser requests them in production (#134);
  - a root-level file in either list, alone.

  It refuses any path with `..`, `\` or `:`, and it never lists directories. `PhysicalFileProvider`'s default
  exclusions (dot-files, hidden and system files) apply.
- A path, not an `IFileProvider`: reads, globbing (`DirectoryInfoWrapper`), `{version}` resolution and rebuild
  fingerprints are all path-based. An arbitrary provider would mean rewriting each of them, and could hold content
  that is unsafe to serve.

## Consequences

- A migrated app with `o.SourceRoot = "."` starts, and its bundles, Development tags, images and fonts all work, before
  `Scripts/` and `Content/` move. Moving them to `wwwroot` later and removing the option changes no URL.
- Everything in a served top-level folder is reachable, as it was on IIS. A bundle source placed in a folder holding
  other files (say `Views/`) would expose that folder.
- A stylesheet's `url()` folders are read at startup. A `url()` into a new top-level folder, added while the app runs,
  is served after a restart.
- `dotnet publish` copies no `.js` or `.css` outside `wwwroot`, so the app must include them:
  `<Content Include="Scripts\**;Content\**;fonts\**" CopyToPublishDirectory="PreserveNewest" />`. Without it the
  published app throws `FileNotFoundException` at startup, naming the file.
- Tests: `SourceRootTests` (TestServer: bundles, served folders, what isn't served including traversal, `wwwroot`
  precedence, Development tags), `SourceRootResolutionTests`, `SourceFoldersFileProviderTests`. The browser check runs
  `samples/CoreSite` on `:5082` with `--SourceRoot` pointing at `samples/Mvc5Site` and no `wwwroot`, and asserts that
  `Web.config`, `Global.asax.cs`, a view and the `bin/` DLL are 404s.

## Date

2026-12-06
