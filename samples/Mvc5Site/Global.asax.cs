using System.Diagnostics.CodeAnalysis;
using System.Web;
using System.Web.Mvc;
using System.Web.Optimization;
using System.Web.Routing;
using DragonBundles;

namespace Mvc5Site
{
    public class MvcApplication : HttpApplication
    {
        [SuppressMessage("Performance", "CA1822", Justification = "ASP.NET binds Application_Start by name on the instance.")]
        protected void Application_Start()
        {
            RouteTable.Routes.MapRoute("Default", "{controller}/{action}", new { controller = "Home", action = "Index" });

            BundleTable.Bundles
                .AddStyleBundle("site", "~/Content/css/base.css", "~/Content/css/layout.css")
                .AddScriptBundle("app", "~/Scripts/utils.js", "~/Scripts/app.js")

                // Bundles at the paths a legacy BundleConfig used: served at exactly these URLs (#79).
                .AddStyleBundle("~/Content/styles", "~/Content/css/base.css", "~/Content/css/layout.css")
                .AddStyleBundle("~/bundles/styles", "~/Content/css/base.css", "~/Content/css/layout.css")
                .AddScriptBundle("~/bundles/legacy", "~/Scripts/utils.js", "~/Scripts/app.js")

                // File order (#93): System.Web moves jquery* first by default; PreserveFileOrder keeps the listed
                // order, as ASP.NET Core does. jquery-1.0.0.js is a stand-in, listed last in both.
                .AddScriptBundle("~/bundles/reordered", "~/Scripts/app.js", "~/Scripts/jquery-1.0.0.js")
                .ConfigureBundling(o => o.PreserveFileOrder = true)
                .AddScriptBundle("~/bundles/ordered", "~/Scripts/app.js", "~/Scripts/jquery-1.0.0.js")

                // lib.js has a lib.min.js next to it: documents which one System.Web serves in release mode.
                .AddScriptBundle("~/bundles/lib", "~/Scripts/lib.js")

                // A BundleConfig {version} token (#106): every dragon-x.y.z.js, but not the vsdoc, intellisense or
                // dragon-ui files next to them. ASP.NET Core must serve the same files in the same order.
                .AddScriptBundle("~/bundles/dragon", "~/Scripts/dragon-{version}.js")
                .AddStyleBundle("~/Content/theme", "~/Content/css/theme-{version}.css")

                // A file a BundleConfig included without CssRewriteUrlTransform (#123): its url()s are served exactly
                // as written, as System.Web served them, so from /bundles/ they miss the image. Not rendered on the
                // page for that reason; the tests and the browser check request it directly.
                .AddStyleBundle("~/bundles/kept-urls", o => o.RebaseUrls = false, "~/Content/css/layout.css");

            // System.Web's own bundles, pinning what it does with folders and missing files (#149).
            ProbeBundles.Register(BundleTable.Bundles);
        }
    }
}
