using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.AspNetCore.Razor.TagHelpers;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace DragonBundles.Tests;

// #92: an app under a virtual directory / UsePathBase("/myapp") must render bundle URLs under its PathBase, and the
// URLs rewritten inside CSS bundles must resolve there too.
public sealed class PathBaseFixture : IAsyncLifetime
{
    readonly string _webRoot = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());
    WebApplication? _app;

    public HttpClient Client { get; private set; } = null!;
    public IServiceProvider Services => _app!.Services;

    public async Task InitializeAsync()
    {
        Directory.CreateDirectory(Path.Combine(_webRoot, "css", "img"));
        Directory.CreateDirectory(Path.Combine(_webRoot, "js"));
        File.WriteAllText(Path.Combine(_webRoot, "css", "site.css"), "body { background: url(img/bg.png); }");
        File.WriteAllText(Path.Combine(_webRoot, "css", "img", "bg.png"), "png");
        File.WriteAllText(Path.Combine(_webRoot, "js", "app.js"), "var app = 1;");

        WebApplicationBuilder builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            EnvironmentName = Environments.Production,
            WebRootPath = _webRoot,
        });
        builder.WebHost.UseTestServer();
        builder.Services.AddBundling();

        _app = builder.Build();
        _app.UsePathBase("/myapp");
        _app.UseBundling(bundles => bundles
            .AddStyleBundle("site", "/css/site.css")
            .AddStyleBundle("~/Content/css", "/css/site.css")
            .AddScriptBundle("app", "/js/app.js"));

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
}

public class PathBaseTests(PathBaseFixture fixture) : IClassFixture<PathBaseFixture>
{
    static ViewContext ViewContextUnder(string pathBase)
    {
        DefaultHttpContext http = new();
        http.Request.PathBase = pathBase;
        return new ViewContext { HttpContext = http, RouteData = new RouteData(), ActionDescriptor = new ActionDescriptor() };
    }

    static string Render(TagHelper helper)
    {
        TagHelperOutput output = new("x", [], (_, _) => Task.FromResult<TagHelperContent>(new DefaultTagHelperContent()));
        helper.Process(new TagHelperContext([], new Dictionary<object, object>(), "id"), output);
        return output.Content.GetContent();
    }

    IWebHostEnvironment Env => fixture.Services.GetRequiredService<IWebHostEnvironment>();

    [Theory]
    [InlineData("site", "/myapp/bundles/css/site.min.css?v=")]
    [InlineData("~/Content/css", "/myapp/Content/css?v=")]
    public void StyleTag_IsUnderThePathBase(string name, string expectedPrefix)
    {
        string html = Render(new StyleTagHelper(fixture.Services, Env) { Name = name, ViewContext = ViewContextUnder("/myapp") });

        Assert.Contains($"href=\"{expectedPrefix}", html);
    }

    [Fact]
    public void ScriptTag_IsUnderThePathBase()
    {
        string html = Render(new ScriptTagHelper(fixture.Services, Env) { Name = "app", ViewContext = ViewContextUnder("/myapp") });

        Assert.Contains("src=\"/myapp/bundles/js/app.min.js?v=", html);
    }

    [Fact]
    public void Tag_WithoutAPathBase_IsRootRelative()
    {
        string html = Render(new ScriptTagHelper(fixture.Services, Env) { Name = "app", ViewContext = ViewContextUnder(string.Empty) });

        Assert.Contains("src=\"/bundles/js/app.min.js?v=", html);
    }

    [Theory]
    [InlineData("site")]
    [InlineData("~/Content/css")]
    public async Task Bundle_AndTheImageItsCssPointsAt_AreServedUnderThePathBase(string name)
    {
        string href = Render(new StyleTagHelper(fixture.Services, Env) { Name = name, ViewContext = ViewContextUnder("/myapp") });
        string url = href[(href.IndexOf("href=\"", StringComparison.Ordinal) + 6)..];
        url = url[..url.IndexOf('"')];

        HttpResponseMessage bundle = await fixture.Client.GetAsync(url);
        Assert.Equal(HttpStatusCode.OK, bundle.StatusCode);
        string css = await bundle.Content.ReadAsStringAsync();

        // Resolve the rewritten url() the way a browser does: relative to the bundle's own URL.
        string imageRef = css[(css.IndexOf("url(", StringComparison.Ordinal) + 4)..];
        imageRef = imageRef[..imageRef.IndexOf(')')];
        Uri image = new(new Uri(fixture.Client.BaseAddress!, url), imageRef);

        Assert.StartsWith("/myapp/", image.AbsolutePath, StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.OK, (await fixture.Client.GetAsync(image)).StatusCode);
    }

    [Fact]
    public async Task SourceMapSources_ResolveUnderThePathBase()
    {
        Uri mapUrl = new(fixture.Client.BaseAddress!, "/myapp/bundles/js/app.min.js.map");
        string map = await fixture.Client.GetStringAsync(mapUrl);

        using System.Text.Json.JsonDocument doc = System.Text.Json.JsonDocument.Parse(map);
        foreach (System.Text.Json.JsonElement source in doc.RootElement.GetProperty("sources").EnumerateArray())
        {
            Uri resolved = new(mapUrl, source.GetString());   // as devtools resolves it
            Assert.StartsWith("/myapp/", resolved.AbsolutePath, StringComparison.Ordinal);
            Assert.Equal(HttpStatusCode.OK, (await fixture.Client.GetAsync(resolved)).StatusCode);
        }
    }
}
