# 0016: net48 bundle responses are never cached by the server, and revalidated without `?v=`

## Context

System.Web.Optimization 1.1.3 sends every bundle response as `Cache-Control: public`, with an `Expires` a year ahead
and `Vary: User-Agent`, whatever the request's `?v=`, except a stale `?v=`, which it sends `no-cache`.

A public response with an expiry is one ASP.NET's output cache may keep on the server. The e2e checks on IIS (#142,
#144) showed what that does: after a request for `/Content/theme` without `?v=`, the server kept that response for the
requesting User-Agent, and later replayed it for the same User-Agent at `/Content/theme?v=<new>`, after a source edit
had rebuilt the bundle. The `Expires` of the replayed response dated from before the edit. The page named the new
build and its integrity; Chromium got the old bytes and blocked the stylesheet. A client with another User-Agent got
the new bytes. The live-host test `HotReloadTests.ARequestWithoutAVersion_DoesNotPinTheOldBuild` reproduces it on the
in-process host.

Stock System.Web has the same behaviour; without SRI the page just keeps the old CSS or script. With the `integrity`
DragonBundles adds, the bundle is blocked. A request without `?v=` is enough to start it: a hand-written link, a
crawler, a CDN or monitor probing the URL.

On ASP.NET Core, a bundle without `?v=` (or at a stale one) is sent `no-cache` (ADR 0005), and nothing is cached on the
server.

## Decision

An `IHttpModule`, `BundleCachingModule`, runs after the handler on each request for a bundle DragonBundles registered
(one with its NUglify transform; bundles the app built itself are left alone), and:

- calls `SetNoServerCaching()`, so no bundle response is kept by the output cache;
- sets `no-cache` when the request has no `?v=`, as ASP.NET Core does.

The response at the current `?v=` keeps System.Web's `public` and year-long `Expires`, so browsers and CDNs still
cache it. The module is registered with `HttpApplication.RegisterModule` from the assembly's
`PreApplicationStartMethod`, so apps need no `Web.config` change. That API is in .NET Framework 4.5 and later: no new
package.

ASP.NET only calls a public static method on a public type: with an internal one, the app fails to start and every
request is a 500. So the net48 assembly gets a fifth public type, `PreApplicationStartCode` with `Start()`, hidden with
`[EditorBrowsable(Never)]`, the pattern System.Web.Mvc uses. It is not an extension method (ADR 0001 is about what views
call; nothing calls this). `PublicApiShapeTests.ThePreApplicationStartMethod_IsOneASPNETCanCall` checks it.

## Consequences

- The server builds nothing more: the bundle response itself is still cached by System.Web.Optimization (in
  `HttpRuntime.Cache`, invalidated by file changes, ADR 0004). Only the replayed HTTP response is gone.
- Every app with DragonBundles in `bin` runs the module, also for requests that aren't bundles: one `GetBundleFor`
  lookup each, skipped when no bundle is registered.
- A URL without `?v=` is revalidated on both targets. The e2e job checks it on IIS and Kestrel.

## Date

2026-12-08
