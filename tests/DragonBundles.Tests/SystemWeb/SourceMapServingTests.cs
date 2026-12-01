using System.Web;
using System.Web.Optimization;
using System.Web.Routing;

namespace DragonBundles.Tests.SystemWeb;

// Covers the net48-specific source-map serving glue that does NOT need a hosting environment:
// the handler (built over a hand-constructed HttpContext) and the route AddScriptBundle registers.
// The transform's Files->pairs path (BundleFile.ApplyTransforms / VirtualPathUtility.ToAbsolute)
// needs a live host and is left to ScriptMapMinifierTests + manual verification.
public class SourceMapServingTests
{
    static HttpContext MakeContext(out StringWriter body)
    {
        body = new StringWriter();
        return new HttpContext(
            new HttpRequest("map", "http://localhost/bundles/js/app.min.js.map", ""),
            new HttpResponse(body));
    }

    [Fact]
    public void Handler_ServesStoredMapAsJson()
    {
        SourceMapStore.Set("serve-bundle", "{\"version\":3,\"sources\":[\"/Scripts/app.js\"]}");
        HttpContext context = MakeContext(out StringWriter body);

        new SourceMapHandler("serve-bundle").ProcessRequest(context);
        context.Response.Flush();

        Assert.Equal("application/json", context.Response.ContentType);
        Assert.Contains("\"version\":3", body.ToString());
    }

    [Fact]
    public void Handler_Returns404_WhenMapNotStored()
    {
        HttpContext context = MakeContext(out _);

        new SourceMapHandler("never-stored-bundle").ProcessRequest(context);

        Assert.Equal(404, context.Response.StatusCode);
    }

    [Fact]
    public void AddScriptBundle_RegistersMapRouteAheadOfOtherRoutes()
    {
        BundleCollection bundles = [];

        bundles.AddScriptBundle("app", "~/Scripts/app.js");

        // Registered once and inserted at the front, so a catch-all MVC route can't shadow it. Only other source-map
        // routes (one per bundle served at a path, also inserted at the front) may come before it. Other test classes
        // call AddScriptBundle in parallel; the route must exist as soon as any call returns.
        using (RouteTable.Routes.GetReadLock())
        {
            List<RouteBase> routes = [.. RouteTable.Routes];
            Route route = Assert.Single(routes.OfType<Route>(), r => r.Url == "bundles/js/{name}.min.js.map");
            Assert.IsType<SourceMapRouteHandler>(route.RouteHandler);
            Assert.All(
                routes.Take(routes.IndexOf(route)),
                r => Assert.IsType<FixedSourceMapRouteHandler>(Assert.IsType<Route>(r).RouteHandler));
        }
    }

    [Fact]
    public void AddScriptBundle_FromManyThreads_RouteExistsWhenEachCallReturns()
    {
        // Every caller must see the route once its own AddScriptBundle returns, however the calls interleave.
        Parallel.For(0, 32, i =>
        {
            BundleCollection bundles = [];
            bundles.AddScriptBundle("app" + i, "~/Scripts/app.js");

            using (RouteTable.Routes.GetReadLock())
            {
                Assert.Contains(RouteTable.Routes.OfType<Route>(), r => r.Url == "bundles/js/{name}.min.js.map");
            }
        });

        Assert.Single(RouteTable.Routes.OfType<Route>(), r => r.Url == "bundles/js/{name}.min.js.map");
    }
}
