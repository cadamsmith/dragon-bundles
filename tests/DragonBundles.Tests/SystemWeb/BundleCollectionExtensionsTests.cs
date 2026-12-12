using System.Web;
using System.Web.Optimization;
using System.Web.Routing;
using NUglify.Css;
using NUglify.JavaScript;

namespace DragonBundles.Tests.SystemWeb;

public class BundleCollectionExtensionsTests
{
    static BundleCollection MakeBundles() => [];

    [Fact]
    public void AddStyleBundle_RegistersBundleWithCorrectVirtualPath()
    {
        BundleCollection bundles = MakeBundles();

        bundles.AddStyleBundle("css", "~/Content/site.css");

        Assert.NotNull(bundles.GetBundleFor("~/bundles/css/css"));
    }

    // #139, ADR 0021: CDN settings are kept by DragonBundles, not set as System.Web's own CdnPath, so Scripts.Url still
    // gives the local bundle's URL for the fallback and the SRI hash.
    [Fact]
    public void AddScriptBundle_WithACdnPath_KeepsItOutOfSystemWebsCdnPath()
    {
        ScriptBundleOptions? registered = null;
        BundleCollection bundles = MakeBundles().AddScriptBundle("~/bundles/jquery", o =>
        {
            o.CdnPath = "https://cdn.example/jquery.min.js";
            o.CdnFallbackExpression = "window.jQuery";
            registered = o;
        }, "~/Scripts/jquery.js");
        registered!.CdnPath = "changed later";

        Bundle bundle = bundles.GetBundleFor("~/bundles/jquery");
        Assert.Null(bundle.CdnPath);
        ScriptBundleOptions? cdn = BundleCollectionExtensions.GetCdn(bundle);
        Assert.Equal("https://cdn.example/jquery.min.js", cdn?.CdnPath);
        Assert.Equal("window.jQuery", cdn?.CdnFallbackExpression);
    }

    [Fact]
    public void AddScriptBundle_WithAFallbackButNoCdnPath_Throws()
    {
        Assert.Throws<ArgumentException>(() =>
            MakeBundles().AddScriptBundle("app", o => o.CdnFallbackExpression = "window.X", "~/Scripts/app.js"));
    }

    // #124: what the live host can't show. LiveSiteTests checks the lists System.Web resolves.
    [Fact]
    public void ResolvedFiles_OutsideARequest_Throws()
    {
        BundleCollection bundles = MakeBundles().AddScriptBundle("app", "~/Scripts/app.js");

        Assert.Throws<InvalidOperationException>(() => bundles.ResolvedFiles("app"));
    }

    [Theory]
    [InlineData("site", "names a style and a script bundle")]
    [InlineData("nope", "No bundle named 'nope'")]
    public void ResolvedFiles_ForANameItCantPick_Throws(string name, string message)
    {
        BundleCollection bundles = MakeBundles()
            .AddStyleBundle("site", "~/Content/site.css")
            .AddScriptBundle("site", "~/Scripts/site.js");
        HttpContext? previous = HttpContext.Current;
        HttpContext.Current = new HttpContext(new HttpRequest("", "http://localhost/", ""), new HttpResponse(TextWriter.Null));
        try
        {
            InvalidOperationException ex = Assert.Throws<InvalidOperationException>(() => bundles.ResolvedFiles(name));
            Assert.Contains(message, ex.Message);
        }
        finally
        {
            HttpContext.Current = previous;
        }
    }

    // #140: the script transform is told whether to write a map; ScriptMapMinifierTests covers what it then writes.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AddScriptBundle_PassesEmitSourceMaps_ToItsTransform(bool emit)
    {
        BundleCollection bundles = MakeBundles();

        bundles.ConfigureBundling(o => o.EmitSourceMaps = emit).AddScriptBundle("app", "~/Scripts/app.js");

        NUglifyScriptTransform transform = Assert.IsType<NUglifyScriptTransform>(
            Assert.Single(bundles.GetBundleFor("~/bundles/js/app")!.Transforms));
        Assert.Equal(emit, transform.EmitsSourceMap);
    }

    [Fact]
    public void AddStyleBundle_RegistersNUglifyTransform()
    {
        BundleCollection bundles = MakeBundles();

        bundles.AddStyleBundle("css", "~/Content/site.css");

        Bundle bundle = bundles.GetBundleFor("~/bundles/css/css");
        Assert.NotNull(bundle);
        Assert.Single(bundle!.Transforms);
        Assert.IsType<NUglifyStyleTransform>(bundle.Transforms[0]);
    }

    // #123: the options overload registers the same bundle, with the per-file decision in its item transform.
    [Fact]
    public void AddStyleBundle_WithOptions_RegistersTheBundle_AndAppliesThem()
    {
        BundleCollection bundles = MakeBundles();

        BundleCollection result = bundles.AddStyleBundle("~/Content/css", o => o.RebaseUrls = false, "~/Content/site.css");

        Assert.Same(bundles, result);
        Bundle bundle = bundles.GetBundleFor("~/Content/css");
        Assert.IsType<StyleBundle>(bundle);
        Assert.IsType<NUglifyStyleTransform>(Assert.Single(bundle.Transforms));
    }

    [Fact]
    public void AddStyleBundle_RegistersStyleBundleType()
    {
        BundleCollection bundles = MakeBundles();

        bundles.AddStyleBundle("theme", "~/Content/site.css", "~/Content/theme.css");

        Bundle bundle = bundles.GetBundleFor("~/bundles/css/theme");
        Assert.IsType<StyleBundle>(bundle);
    }

    [Fact]
    public void AddScriptBundle_RegistersBundleWithCorrectVirtualPath()
    {
        BundleCollection bundles = MakeBundles();

        bundles.AddScriptBundle("app", "~/Scripts/jquery.js");

        Assert.NotNull(bundles.GetBundleFor("~/bundles/js/app"));
    }

    [Fact]
    public void AddScriptBundle_RegistersNUglifyTransform()
    {
        BundleCollection bundles = MakeBundles();

        bundles.AddScriptBundle("app", "~/Scripts/jquery.js");

        Bundle bundle = bundles.GetBundleFor("~/bundles/js/app");
        Assert.NotNull(bundle);
        Assert.Single(bundle!.Transforms);
        Assert.IsType<NUglifyScriptTransform>(bundle.Transforms[0]);
    }

    [Fact]
    public void AddScriptBundle_RegistersScriptBundleType()
    {
        BundleCollection bundles = MakeBundles();

        bundles.AddScriptBundle("app", "~/Scripts/jquery.js", "~/Scripts/main.js");

        Bundle bundle = bundles.GetBundleFor("~/bundles/js/app");
        Assert.IsType<ScriptBundle>(bundle);
    }

    static string RunTransform(Bundle bundle, string content)
    {
        BundleResponse response = new() { Content = content };
        ((IBundleTransform)bundle.Transforms.Single()).Process(null!, response);
        return response.Content;
    }

    [Fact]
    public void ConfigureBundling_AppliesStyleSettingsToRegisteredBundle()
    {
        BundleCollection bundles = MakeBundles();

        bundles.ConfigureBundling(o => o.StyleSettings.CommentMode = CssComment.None);
        bundles.AddStyleBundle("css", "~/Content/site.css");

        string output = RunTransform(bundles.GetBundleFor("~/bundles/css/css")!, "/*! brand */\n.x { color: red; }");
        Assert.DoesNotContain("/*! brand */", output);
    }

    [Fact]
    public void ConfigureBundling_AppliesScriptSettingsToRegisteredBundle()
    {
        BundleCollection bundles = MakeBundles();

        bundles.ConfigureBundling(o => o.ScriptSettings.PreserveImportantComments = true);
        bundles.AddScriptBundle("app", "~/Scripts/app.js");

        string output = RunTransform(bundles.GetBundleFor("~/bundles/js/app")!, "/*! license */\nfunction f() { return 1; }");
        Assert.Contains("/*! license */", output);
    }

    [Fact]
    public void ConfigureBundling_DoesNotLeakAcrossCollections()
    {
        // Configure two collections with opposite settings; each must keep its own.
        const string source = "/*! license */\nfunction f() { return 1; }";

        BundleCollection keeps = MakeBundles();
        keeps.ConfigureBundling(o => o.ScriptSettings.PreserveImportantComments = true);
        keeps.AddScriptBundle("app", "~/Scripts/app.js");

        BundleCollection strips = MakeBundles();
        strips.ConfigureBundling(o => o.ScriptSettings.PreserveImportantComments = false);
        strips.AddScriptBundle("app", "~/Scripts/app.js");

        Assert.Contains("/*! license */", RunTransform(keeps.GetBundleFor("~/bundles/js/app")!, source));
        Assert.DoesNotContain("/*! license */", RunTransform(strips.GetBundleFor("~/bundles/js/app")!, source));
    }

    [Fact]
    public void ConfigureBundling_ReturnsSameBundleCollection()
    {
        BundleCollection bundles = MakeBundles();

        BundleCollection result = bundles.ConfigureBundling(o => o.ScriptSettings.TermSemicolons = true);

        Assert.Same(bundles, result);
    }

    [Fact]
    public void AddStyleBundle_ReturnsSameBundleCollection()
    {
        BundleCollection bundles = MakeBundles();

        BundleCollection result = bundles.AddStyleBundle("css", "~/Content/site.css");

        Assert.Same(bundles, result);
    }

    [Fact]
    public void AddScriptBundle_ReturnsSameBundleCollection()
    {
        BundleCollection bundles = MakeBundles();

        BundleCollection result = bundles.AddScriptBundle("app", "~/Scripts/main.js");

        Assert.Same(bundles, result);
    }

    // #79: a name that is a path is the bundle's virtual path.
    [Theory]
    [InlineData("~/Content/css", "~/Content/css")]
    [InlineData("/Content/site", "~/Content/site")]
    public void AddStyleBundle_WithAPath_RegistersAtThatPath(string name, string virtualPath)
    {
        BundleCollection bundles = MakeBundles();

        bundles.AddStyleBundle(name, "~/Content/site.css");

        Assert.IsType<StyleBundle>(bundles.GetBundleFor(virtualPath));
        Assert.Null(bundles.GetBundleFor("~/bundles/css" + virtualPath.Substring(1)));
    }

    [Fact]
    public void AddScriptBundle_WithAPath_RegistersAtThatPath_AndAMapRouteNextToIt()
    {
        BundleCollection bundles = MakeBundles();

        bundles.AddScriptBundle("~/bundles/jquery-path-test", "~/Scripts/jquery.js");

        Bundle bundle = bundles.GetBundleFor("~/bundles/jquery-path-test");
        Assert.IsType<ScriptBundle>(bundle);
        Assert.IsType<NUglifyScriptTransform>(Assert.Single(bundle.Transforms));

        using (RouteTable.Routes.GetReadLock())
        {
            Route route = Assert.Single(RouteTable.Routes.OfType<Route>(), r => r.Url == "bundles/jquery-path-test.map");
            Assert.Equal("~/bundles/jquery-path-test", Assert.IsType<FixedSourceMapRouteHandler>(route.RouteHandler).BundleKey);
        }
    }

    [Theory]
    [InlineData("~/bundles/")]
    [InlineData("~/bundles/a?b")]
    public void AddScriptBundle_WithAnUnusablePath_Throws(string path) =>
        Assert.Throws<ArgumentException>(() => MakeBundles().AddScriptBundle(path, "~/Scripts/a.js"));

    [Fact]
    public void ByDefault_BundlesKeepSystemWebsOrderer()
    {
        BundleCollection bundles = MakeBundles();

        bundles.AddScriptBundle("app", "~/Scripts/app.js").AddStyleBundle("site", "~/Content/site.css");

        Assert.IsNotType<ListedOrderOrderer>(bundles.GetBundleFor("~/bundles/js/app").Orderer);
        Assert.IsNotType<ListedOrderOrderer>(bundles.GetBundleFor("~/bundles/css/site").Orderer);
    }

    [Fact]
    public void PreserveFileOrder_GivesLaterBundlesTheListedOrderOrderer()
    {
        BundleCollection bundles = MakeBundles();

        bundles
            .AddScriptBundle("before", "~/Scripts/app.js")
            .ConfigureBundling(o => o.PreserveFileOrder = true)
            .AddScriptBundle("after", "~/Scripts/app.js")
            .AddStyleBundle("site", "~/Content/site.css");

        Assert.IsNotType<ListedOrderOrderer>(bundles.GetBundleFor("~/bundles/js/before").Orderer);
        Assert.IsType<ListedOrderOrderer>(bundles.GetBundleFor("~/bundles/js/after").Orderer);
        Assert.IsType<ListedOrderOrderer>(bundles.GetBundleFor("~/bundles/css/site").Orderer);
    }

    [Fact]
    public void ListedOrderOrderer_ReturnsFilesAsListed()
    {
        BundleFile[] files =
        [
            new("~/Scripts/app.js", new StubFile("/Scripts/app.js")),
            new("~/Scripts/jquery-3.7.1.js", new StubFile("/Scripts/jquery-3.7.1.js")),
        ];

        Assert.Equal(files, ListedOrderOrderer.Instance.OrderFiles(null!, files));
    }

    sealed class StubFile(string virtualPath) : System.Web.Hosting.VirtualFile(virtualPath)
    {
        public override Stream Open() => new MemoryStream();
    }
}
