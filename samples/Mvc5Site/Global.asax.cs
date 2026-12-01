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
                .AddScriptBundle("~/bundles/legacy", "~/Scripts/utils.js", "~/Scripts/app.js");
        }
    }
}
