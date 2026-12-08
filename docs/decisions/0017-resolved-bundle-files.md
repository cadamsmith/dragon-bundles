# 0017: each bundle's resolved source files are an API on both targets, not an endpoint

## Context

After a migration, a bundle's bytes always differ between the two targets: NUglify replaces WebGrease, and CSS urls
are rebased differently. What should match is which files a bundle is built from, and in what order. Quelvo's replay
of a migrated app against its legacy version could only accept every bundle body as different (#124).

The two targets decide that list differently. On net48, System.Web.Optimization decides it at request time: its
orderer (`FileSetOrderList`, unless `PreserveFileOrder`, ADR 0008), wildcards, `{version}` tokens, and, with
optimizations on, a `.min.js` it reads in place of a listed file. On ASP.NET Core, the provider resolves globs and
`{version}` tokens once, at registration, and always keeps the listed order.

## Decision

- **API only.** No endpoint serves the list: it would publish the app's file layout, and a replay tool can call the
  API from code it adds to the app.
- **ASP.NET Core:** `BundleReference.Files`, from `IBundleUrls.Script(name)` / `Style(name)` (ADR 0012), an init
  property so the record's constructor and deconstruction are unchanged.
- **net48:** `BundleCollection.ResolvedFiles(name)`, a classic extension method (ADR 0001). It returns the `Files` of
  the bundle response System.Web has cached, the one its handler serves (built and cached if there is none, as in
  ADR 0004), as each file's `VirtualFile.VirtualPath`: the file read, not the one listed. `Bundle.EnumerateFiles`
  looked like the API for this but isn't: it lists the files before System.Web orders them and substitutes `.min`
  files, which the live-host tests showed. It needs a request,
  because System.Web resolves files through one; outside a request it throws. A plain name registered as both a style
  and a script bundle is ambiguous and throws, naming the two paths to pass instead.
- **App-relative paths** on both (`~/Scripts/app.js`), as a `BundleConfig` writes them, so lists from apps at
  different `PathBase`s or virtual directories compare directly.

## Consequences

- The e2e job compares the lists of every bundle both samples register, IIS against Kestrel: the samples write them
  into the page.
- The live-host tests pin what System.Web resolves: its ordering, `PreserveFileOrder`, `.min` substitution, and
  `{version}`.

## Date

2026-12-08
