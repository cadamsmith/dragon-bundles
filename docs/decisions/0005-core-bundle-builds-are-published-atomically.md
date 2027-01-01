# 0005: ASP.NET Core bundle builds are published atomically, from settled sources

## Context

Outside Development, the ASP.NET Core target watches each bundle's source files and rebuilds when one changes. 0.4.x
had three problems with that path (#82):

1. **Torn reads.** Content, source map, version and integrity were four separate fields, updated one at a time while
   requests read them without a lock. The tag helpers also read the URL (`?v=`) and the integrity in two calls. A
   request could pair one build's bytes with another build's hash.
2. **Wrong bytes cached for a year.** Every `/bundles/*` response (except maps) was sent with
   `Cache-Control: public, max-age=31536000, immutable`, whatever its `?v=`. The file provider never sees the query,
   so a page rendered just before a rebuild, requesting the old `?v=` just after, got the *new* bytes. A browser or CDN
   then kept them under the old URL for a year, and the old integrity didn't match them, so the browser blocked them.
3. **Half-written files published.** A change event can fire while the file is still being written. Reading it then
   returns empty or truncated text, not an `IOException`, so the rebuild published an empty bundle. CI caught it: the
   concurrency stress test saw a script bundle that was only `//# sourceMappingURL=app.min.js.map`.

## Decision

- **One immutable snapshot per build.** `BundleBuild` (a record: content, source map, version, integrity,
  last-modified) is built off to the side and published with a single `Volatile.Write`. Every reader takes it once per
  request: `GetFileInfo`, and the tag helpers through `GetTag(name)`, which returns URL and integrity together.
- **Immutable caching only for the current version.** A bundle response is `immutable` only when its `?v=` equals the
  current build's version (`IsCurrentVersion`). With no `?v=`, a stale one, or a source map, it gets `no-cache`
  (revalidate). We don't keep old builds around to serve stale `?v=`s: the window is a production hot edit, and
  revalidation makes it heal on the next request instead of being pinned for a year.
- **Rebuilds wait for files to settle.** Change events are debounced by `RebuildDelay` (100 ms), so a burst of writes
  gives one rebuild. A build is published only if every source's size and write time are the same before and after
  the read, and none is empty. Otherwise it retries after another delay, up to 20 attempts. A source still empty after
  every attempt is taken as really empty. Until a build is published, the previous one keeps being served.
- **An unreadable source never stops the app.** A rebuild runs on a timer thread, where an escaped exception ends the
  process. A source that can't be read, whether locked or missing (`IOException`) or denied by its permissions
  (`UnauthorizedAccessException`, added 2027-01-01), is retried the same way. After the last attempt the error is
  logged and the previous build stays until the next change.

## Consequences

- Content, map, `?v=` and integrity can never disagree within a request.
- **Behaviour change:** a bundle requested *without* `?v=` (e.g. hand-written `<script src="/bundles/js/app.min.js">`)
  is now `no-cache` instead of `immutable`. That is correct, because that URL's bytes do change, but it means more
  revalidation requests for such references. The tag helpers always emit `?v=`.
- A source change shows up after about 100 ms instead of immediately.
- `BundleProvider` is `IDisposable` (its debounce timers). DI disposes the singletons at shutdown.
- Tests: `Rebuild_WhileASourceIsEmptyMidWrite_KeepsServingThePreviousBuild`,
  `Rebuild_PublishesUrlIntegrityAndContentFromTheSameBuild`, the stricter concurrency stress test (every read must be a
  complete bundle, never empty), and `Bundle_WithoutTheCurrentVersion_MustRevalidate`.

## Date

2026-11-30
