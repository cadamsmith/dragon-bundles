namespace DragonBundles;

/// <summary>
/// The response System.Web.Optimization has cached for a bundle, the one its bundle handler serves, built and cached
/// only when there is none. <c>Bundle.GenerateBundleResponse</c> alone never consults the cache, so calling it on every
/// render rebuilt the bundle each time (#81, docs/decisions/0004-net48-sri-from-the-cached-bundle-response.md).
/// </summary>
static class CachedBundleResponse
{
    public static BundleResponse Get(Bundle bundle, BundleCollection bundles, string virtualPath, HttpContext httpContext)
    {
        BundleContext context = new(new HttpContextWrapper(httpContext), bundles, virtualPath);
        BundleResponse? response = bundle.CacheLookup(context);
        if (response is null)
        {
            response = bundle.GenerateBundleResponse(context);
            bundle.UpdateCache(context, response);
        }

        return response;
    }
}
