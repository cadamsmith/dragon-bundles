using DragonBundles;

WebApplicationBuilder builder = WebApplication.CreateBuilder(args);
builder.Services.AddControllersWithViews();
// Optional, to read bundle sources from outside wwwroot (#122): --SourceRoot=../Mvc5Site --webroot=no-wwwroot serves
// the MVC 5 sample's own Scripts/ and Content/, as in an app that was just migrated and hasn't moved them yet.
builder.Services.AddBundling(o => o.SourceRoot = builder.Configuration["SourceRoot"]);

WebApplication app = builder.Build();

// Clickjacking protection, as samples/Mvc5Site's Web.config sends it.
app.Use((context, next) =>
{
    context.Response.Headers.XFrameOptions = "SAMEORIGIN";
    return next();
});

// Optional, to run the site under a virtual directory: --PathBase=/coreapp
string? pathBase = app.Configuration["PathBase"];
if (!string.IsNullOrEmpty(pathBase))
{
    app.UsePathBase(pathBase);
}

// The same registrations as samples/Mvc5Site/Global.asax.cs, word for word (minus the net48-only ordering and
// .min demos).
app.UseBundling(bundles => bundles
    .AddStyleBundle("site", "~/Content/css/base.css", "~/Content/css/layout.css")
    .AddScriptBundle("app", "~/Scripts/utils.js", "~/Scripts/app.js")
    .AddStyleBundle("~/Content/styles", "~/Content/css/base.css", "~/Content/css/layout.css")
    .AddStyleBundle("~/bundles/styles", "~/Content/css/base.css", "~/Content/css/layout.css")
    .AddScriptBundle("~/bundles/legacy", "~/Scripts/utils.js", "~/Scripts/app.js")
    .AddScriptBundle("~/bundles/dragon", "~/Scripts/dragon-{version}.js")
    .AddStyleBundle("~/Content/theme", "~/Content/css/theme-{version}.css")
    .AddStyleBundle("~/bundles/kept-urls", o => o.RebaseUrls = false, "~/Content/css/layout.css"));

app.UseRouting();
app.MapControllerRoute("Default", "{controller=Home}/{action=Index}");

app.Run();
