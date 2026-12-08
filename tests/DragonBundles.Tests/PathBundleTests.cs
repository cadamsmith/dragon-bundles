using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Razor.TagHelpers;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace DragonBundles.Tests;

// #79: a bundle name that is a path ("~/bundles/jquery") is served at exactly that URL, so an app moved from
// System.Web.Optimization keeps the bundle URLs its BundleConfig used.
public sealed class PathBundleFixture : IAsyncLifetime
{
    readonly string _webRoot = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());
    WebApplication? _app;

    public HttpClient Client { get; private set; } = null!;
    public IServiceProvider Services => _app!.Services;

    public async Task InitializeAsync()
    {
        Write("Content/site.css", "body   {   background: url(img/bg.png);   }");
        Write("Content/img/bg.png", "png");
        Write("Scripts/jquery.js", "function jq()   {   return 1;   }");
        Write("Scripts/app.js", "var   app   =   jq();");

        WebApplicationBuilder builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            EnvironmentName = Environments.Production,
            WebRootPath = _webRoot,
        });
        builder.WebHost.UseTestServer();
        builder.Services.AddBundling();

        _app = builder.Build();
        _app.UseBundling(bundles => bundles
            .AddStyleBundle("~/Content/css", "~/Content/site.css")
            .AddScriptBundle("~/bundles/jquery", "~/Scripts/jquery.js", "~/Scripts/app.js")
            .AddScriptBundle("/bundles/plain-rooted", "/Scripts/app.js")
            .AddScriptBundle("named", "/Scripts/app.js"));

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

    void Write(string relativePath, string content)
    {
        string full = Path.Combine(_webRoot, relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, content);
    }
}

public class PathBundleTests(PathBundleFixture fixture) : IClassFixture<PathBundleFixture>
{
    StyleBundleProvider Styles => fixture.Services.GetRequiredService<StyleBundleProvider>();
    ScriptBundleProvider Scripts => fixture.Services.GetRequiredService<ScriptBundleProvider>();

    [Fact]
    public void Url_IsThePathItself_WithAVersion()
    {
        Assert.Matches("^/Content/css\\?v=[0-9a-f]{8}$", Styles.GetUrl("~/Content/css"));
        Assert.Matches("^/bundles/jquery\\?v=[0-9a-f]{8}$", Scripts.GetUrl("~/bundles/jquery"));
        Assert.Matches("^/bundles/plain-rooted\\?v=[0-9a-f]{8}$", Scripts.GetUrl("/bundles/plain-rooted"));
    }

    [Fact]
    public void TildeAndRootedSpellings_NameTheSameBundle()
    {
        Assert.Equal(Scripts.GetTag("~/bundles/jquery"), Scripts.GetTag("/bundles/jquery"));
    }

    [Fact]
    public void PlainNames_KeepTheirUsualUrl()
    {
        Assert.Matches("^/bundles/js/named\\.min\\.js\\?v=[0-9a-f]{8}$", Scripts.GetUrl("named"));
    }

    [Fact]
    public async Task StyleBundle_IsServedAtItsPath_AsCss_WithRebasedUrls()
    {
        HttpResponseMessage response = await fixture.Client.GetAsync(Styles.GetUrl("~/Content/css"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/css", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("utf-8", response.Content.Headers.ContentType?.CharSet);
        Assert.Equal("public, max-age=31536000, immutable", response.Headers.CacheControl?.ToString());
        Assert.Contains("url(img/bg.png)", await response.Content.ReadAsStringAsync()); // relative to /Content/css
    }

    [Fact]
    public async Task ScriptBundle_IsServedAtItsPath_AsJavaScript_WithAMapNextToIt()
    {
        HttpResponseMessage response = await fixture.Client.GetAsync(Scripts.GetUrl("~/bundles/jquery"));
        string js = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/javascript", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("utf-8", response.Content.Headers.ContentType?.CharSet);
        Assert.EndsWith("//# sourceMappingURL=jquery.map", js.TrimEnd());

        // "jquery.map" relative to /bundles/jquery is /bundles/jquery.map.
        HttpResponseMessage map = await fixture.Client.GetAsync("/bundles/jquery.map");
        Assert.Equal(HttpStatusCode.OK, map.StatusCode);
        Assert.Equal("application/json", map.Content.Headers.ContentType?.MediaType);
        Assert.Equal("utf-8", map.Content.Headers.ContentType?.CharSet);
        using JsonDocument doc = JsonDocument.Parse(await map.Content.ReadAsStringAsync());
        Assert.Equal("jquery", doc.RootElement.GetProperty("file").GetString());
        string[] sources = [.. doc.RootElement.GetProperty("sources").EnumerateArray().Select(e => e.GetString()!)];
        Assert.Equal(["../Scripts/jquery.js", "../Scripts/app.js"], sources);  // relative to /bundles/jquery.map
    }

    [Fact]
    public async Task Integrity_MatchesServedBytes()
    {
        (string url, string integrity) = Scripts.GetTag("~/bundles/jquery");
        byte[] bytes = await fixture.Client.GetByteArrayAsync(url);

        Assert.Equal(SriHash.Compute(bytes), integrity);
    }

    [Fact]
    public async Task UnknownPath_IsNotFound()
    {
        Assert.Equal(HttpStatusCode.NotFound, (await fixture.Client.GetAsync("/bundles/nope")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await fixture.Client.GetAsync("/Content/css.map")).StatusCode);
    }

    [Fact]
    public void TagHelper_RendersThePath()
    {
        IWebHostEnvironmentAccessor env = new(fixture.Services);
        ScriptTagHelper helper = new(fixture.Services, env.Environment) { Name = "~/bundles/jquery" };
        TagHelperOutput output = new("script-bundle", [], (_, _) => Task.FromResult<TagHelperContent>(new DefaultTagHelperContent()));

        helper.Process(new TagHelperContext([], new Dictionary<object, object>(), "id"), output);

        Assert.Matches(
            "^<script src=\"/bundles/jquery\\?v=[0-9a-f]{8}\" integrity=\"sha384-[^\"]+\" crossorigin=\"anonymous\" data-bundle=\"~/bundles/jquery\"></script>\n$",
            output.Content.GetContent());
    }

    sealed class IWebHostEnvironmentAccessor(IServiceProvider services)
    {
        public Microsoft.AspNetCore.Hosting.IWebHostEnvironment Environment { get; } =
            services.GetRequiredService<Microsoft.AspNetCore.Hosting.IWebHostEnvironment>();
    }
}

public class BundleAddressTests
{
    [Theory]
    [InlineData("~/bundles/jquery", true)]
    [InlineData("/bundles/jquery", true)]
    [InlineData("jquery", false)]
    [InlineData("jquery.ui", false)]
    public void IsPath(string name, bool expected) => Assert.Equal(expected, BundleAddress.IsPath(name));

    [Theory]
    [InlineData("app", "app.min.js")]
    [InlineData("~/bundles/jquery", "jquery")]
    [InlineData("/bundles/jquery.ui", "jquery.ui")]
    public void ScriptFileName(string name, string expected) => Assert.Equal(expected, BundleAddress.ScriptFileName(name));

    [Theory]
    [InlineData("~/")]
    [InlineData("/")]
    [InlineData("~/bundles/")]
    [InlineData("~/bundles//jquery")]
    [InlineData("~/bundles/jquery?x=1")]
    [InlineData("~/bundles/jquery#x")]
    [InlineData("~/bundles/my jquery")]
    public void Validate_RejectsUnusablePaths(string path) =>
        Assert.Throws<ArgumentException>(() => BundleAddress.Validate(path));
}
