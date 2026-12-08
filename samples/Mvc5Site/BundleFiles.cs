using System.Linq;
using System.Web;
using System.Web.Optimization;
using DragonBundles;

namespace Mvc5Site
{
    /// <summary>
    /// The files System.Web bundles for each bundle samples/CoreSite also registers, as JSON, so eng/e2e/check.mjs can
    /// compare them with the ASP.NET Core sample's (#124). The page writes it into a script element.
    /// </summary>
    public static class BundleFiles
    {
        // The same names, in the same order, as samples/CoreSite/Views/Home/Index.cshtml. "site" and "app" are each
        // only a style or only a script bundle, so the plain name is enough.
        static readonly string[] _shared =
        {
            "site", "app", "~/Content/styles", "~/bundles/styles", "~/bundles/legacy", "~/bundles/dragon",
            "~/Content/theme", "~/bundles/kept-urls",
        };

        public static IHtmlString Json() => new HtmlString("{" + string.Join(",", _shared.Select(name =>
            Quote(name) + ":[" + string.Join(",", BundleTable.Bundles.ResolvedFiles(name).Select(Quote)) + "]")) + "}");

        static string Quote(string value) => HttpUtility.JavaScriptStringEncode(value, addDoubleQuotes: true);
    }
}
