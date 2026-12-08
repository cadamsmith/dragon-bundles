using System.Net;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Razor.TagHelpers;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace DragonBundles.Tests;

// #121: IBundleUrls, the replacement for Scripts.Url / Styles.RenderFormat. An app under UsePathBase("/myapp") with an
// endpoint that returns what the service gives for a request.
public abstract class BundleUrlsFixture(string environment) : IAsyncLifetime
{
    readonly string _webRoot = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());
    WebApplication? _app;

    public HttpClient Client { get; private set; } = null!;
    public IServiceProvider Services => _app!.Services;

    public async Task InitializeAsync()
    {
        Directory.CreateDirectory(Path.Combine(_webRoot, "js"));
        Directory.CreateDirectory(Path.Combine(_webRoot, "css"));
        File.WriteAllText(Path.Combine(_webRoot, "js", "a.js"), "function hello()   {   return 'hi';   }");
        File.WriteAllText(Path.Combine(_webRoot, "css", "a.css"), "body   {   color:   red;   }");

        WebApplicationBuilder builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            EnvironmentName = environment,
            WebRootPath = _webRoot,
        });
        builder.WebHost.UseTestServer();
        builder.Services.AddBundling();

        _app = builder.Build();
        _app.UsePathBase("/myapp");
        _app.UseBundling(bundles => bundles
            .AddScriptBundle("~/bundles/site", "~/js/a.js")
            .AddScriptBundle("app", "/js/a.js")
            .AddStyleBundle("~/Content/css", "~/css/a.css"));
        _app.UseRouting();
        _app.MapGet("/script", (IBundleUrls bundles, string name) => bundles.Script(name).ToString());
        _app.MapGet("/script-integrity", (IBundleUrls bundles, string name) => bundles.Script(name).Integrity);
        _app.MapGet("/style", (IBundleUrls bundles, string name) => bundles.Style(name).Url);

        await _app.StartAsync();
        Client = _app.GetTestClient();
    }

    public async Task DisposeAsync()
    {
        Client.Dispose();
        if (_app != null)
        {
            await _app.DisposeAsync();
        }

        Directory.Delete(_webRoot, recursive: true);
    }

    public Task<string> Get(string what, string name) =>
        Client.GetStringAsync($"/myapp/{what}?name={Uri.EscapeDataString(name)}");
}

public sealed class ProductionBundleUrlsFixture() : BundleUrlsFixture(Environments.Production);

public sealed class DevelopmentBundleUrlsFixture() : BundleUrlsFixture(Environments.Development);

public class BundleUrlsTests(ProductionBundleUrlsFixture fixture) : IClassFixture<ProductionBundleUrlsFixture>
{
    static ViewContext ViewContextUnder(string pathBase)
    {
        DefaultHttpContext http = new();
        http.Request.PathBase = pathBase;
        return new ViewContext { HttpContext = http, RouteData = new RouteData(), ActionDescriptor = new ActionDescriptor() };
    }

    [Theory]
    [InlineData("~/bundles/site", "^/myapp/bundles/site\\?v=[0-9a-f]{8}$")]
    [InlineData("/bundles/site", "^/myapp/bundles/site\\?v=[0-9a-f]{8}$")]
    [InlineData("app", "^/myapp/bundles/js/app\\.min\\.js\\?v=[0-9a-f]{8}$")]
    public async Task Script_IsThePathBasePrefixedVersionedUrl(string name, string pattern) =>
        Assert.Matches(pattern, await fixture.Get("script", name));

    [Fact]
    public async Task Style_IsThePathBasePrefixedVersionedUrl() =>
        Assert.Matches("^/myapp/Content/css\\?v=[0-9a-f]{8}$", await fixture.Get("style", "~/Content/css"));

    [Fact]
    public async Task UrlAndIntegrity_AreWhatTheTagHelperRenders()
    {
        IWebHostEnvironment env = fixture.Services.GetRequiredService<IWebHostEnvironment>();
        ScriptTagHelper helper = new(fixture.Services, env) { Name = "~/bundles/site", ViewContext = ViewContextUnder("/myapp") };
        TagHelperOutput output = new("script-bundle", [],
            (_, _) => Task.FromResult<TagHelperContent>(new DefaultTagHelperContent()));
        helper.Process(new TagHelperContext([], new Dictionary<object, object>(), "id"), output);
        string tag = output.Content.GetContent();

        Assert.Contains($"src=\"{await fixture.Get("script", "~/bundles/site")}\"", tag);
        Assert.Contains($"integrity=\"{await fixture.Get("script-integrity", "~/bundles/site")}\"", tag);
    }

    [Fact]
    public async Task Integrity_MatchesTheServedBytes()
    {
        byte[] served = await fixture.Client.GetByteArrayAsync(await fixture.Get("script", "app"));

        Assert.Equal($"sha384-{Convert.ToBase64String(SHA384.HashData(served))}", await fixture.Get("script-integrity", "app"));
    }

    [Fact]
    public async Task TheUrl_IsServedAsImmutable()
    {
        HttpResponseMessage response = await fixture.Client.GetAsync(await fixture.Get("script", "app"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("immutable", response.Headers.CacheControl!.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void AnUnknownName_Throws()
    {
        IBundleUrls urls = fixture.Services.GetRequiredService<IBundleUrls>();

        InvalidOperationException ex = Assert.Throws<InvalidOperationException>(() => urls.Script("~/bundles/nope"));
        Assert.Contains("No script bundle named '~/bundles/nope'", ex.Message);
        Assert.Throws<InvalidOperationException>(() => urls.Style("app"));
    }

    // #124: the files a migrated bundle is built from, to compare with ResolvedFiles on the classic ASP.NET app.
    [Fact]
    public void Files_AreTheSourcesAppRelative()
    {
        IBundleUrls urls = fixture.Services.GetRequiredService<IBundleUrls>();

        Assert.Equal(["~/js/a.js"], urls.Script("app").Files);
        Assert.Equal(["~/js/a.js"], urls.Script("~/bundles/site").Files);
        Assert.Equal(["~/css/a.css"], urls.Style("~/Content/css").Files);
    }

    [Fact]
    public void OutsideARequest_ThereIsNoPathBase() =>
        Assert.Matches("^/bundles/js/app\\.min\\.js\\?v=", fixture.Services.GetRequiredService<IBundleUrls>().Script("app").Url);
}

// System.Web's Scripts.Url pointed at a working bundle in debug mode too, so Development builds the bundle on demand.
public class DevelopmentBundleUrlsTests(DevelopmentBundleUrlsFixture fixture) : IClassFixture<DevelopmentBundleUrlsFixture>
{
    [Fact]
    public async Task TheUrl_IsVersioned_AndServesTheMinifiedBundle()
    {
        string url = await fixture.Get("script", "~/bundles/site");
        Assert.Matches("^/myapp/bundles/site\\?v=[0-9a-f]{8}$", url);

        HttpResponseMessage response = await fixture.Client.GetAsync(url);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        string body = await response.Content.ReadAsStringAsync();
        Assert.StartsWith("function hello(){return\"hi\"}", body, StringComparison.Ordinal);
        Assert.Equal($"sha384-{Convert.ToBase64String(SHA384.HashData(await response.Content.ReadAsByteArrayAsync()))}",
            await fixture.Get("script-integrity", "~/bundles/site"));
    }

    [Fact]
    public async Task TheStyleUrl_ServesTheBundle()
    {
        string css = await fixture.Client.GetStringAsync(await fixture.Get("style", "~/Content/css"));

        Assert.Equal("body{color:#f00}", css);
    }
}
