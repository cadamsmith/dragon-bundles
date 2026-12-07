using System.Diagnostics;
using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Razor.TagHelpers;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using NSubstitute;

namespace DragonBundles.Tests;

// #122: BundlingOptions.SourceRoot. A just-migrated MVC 5 app keeps Scripts/ and Content/ at the project root, next to
// appsettings.json and its code; bundles must be read from there, and only the folders they need served. ADR 0014.
public abstract class SourceRootFixture(string environment) : IAsyncLifetime
{
    readonly string _contentRoot = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());
    WebApplication? _app;

    public HttpClient Client { get; private set; } = null!;
    public IServiceProvider Services => _app!.Services;

    public async Task InitializeAsync()
    {
        Write("Scripts/app.js", "function hello()   {   return 'hi';   }");
        Write("Scripts/jquery-1.2.3.js", "var jq   =   1;");
        Write("Content/site.css", "h1 { background: url(img/bg.png); } @font-face { src: url('../fonts/f.woff?#iefix'); }");
        Write("Content/img/bg.png", "png");
        Write("fonts/f.woff", "woff");
        // Kept as written (#134): the browser resolves its url() from the bundle's folder (/Content/), not the file's.
        Write("Content/theme/site.css", "body { background: url(../img/leaf.png); }");
        Write("img/leaf.png", "png");
        Write("appsettings.json", "{ \"Secret\": \"s3cr3t\" }");
        Write("Program.cs", "// code");
        Write("Views/Home/Index.cshtml", "view");
        Write("Private/notes.txt", "private");
        Write("wwwroot/Content/moved.txt", "from wwwroot");
        Write("wwwroot/Scripts/app.js", "// the wwwroot copy");

        WebApplicationBuilder builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            EnvironmentName = environment,
            ContentRootPath = _contentRoot,
        });
        builder.WebHost.UseTestServer();
        builder.Services.AddBundling(o => o.SourceRoot = ".");

        _app = builder.Build();
        _app.UsePathBase("/myapp");
        _app.UseBundling(bundles => bundles
            .AddScriptBundle("~/bundles/app", "~/Scripts/app.js", "~/Scripts/jquery-{version}.js")
            .AddStyleBundle("~/Content/css", "~/Content/site.css")
            .AddStyleBundle("~/Content/theme-css", o => o.RebaseUrls = false, "~/Content/theme/site.css"));

        await _app.StartAsync();
        Client = _app.GetTestClient();
    }

    void Write(string path, string content)
    {
        string full = Path.Combine(_contentRoot, path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, content);
    }

    public async Task DisposeAsync()
    {
        Client.Dispose();
        if (_app != null)
        {
            await _app.DisposeAsync();
        }

        Directory.Delete(_contentRoot, recursive: true);
    }

    public string Render(string name, bool script)
    {
        IWebHostEnvironment env = Services.GetRequiredService<IWebHostEnvironment>();
        Microsoft.AspNetCore.Http.DefaultHttpContext http = new();
        http.Request.PathBase = "/myapp";
        ViewContext view = new() { HttpContext = http, RouteData = new RouteData(), ActionDescriptor = new ActionDescriptor() };
        TagHelper helper = script
            ? new ScriptTagHelper(Services, env) { Name = name, ViewContext = view }
            : new StyleTagHelper(Services, env) { Name = name, ViewContext = view };
        TagHelperOutput output = new("x", [], (_, _) => Task.FromResult<TagHelperContent>(new DefaultTagHelperContent()));
        helper.Process(new TagHelperContext([], new Dictionary<object, object>(), "id"), output);
        return output.Content.GetContent();
    }

    public static IEnumerable<string> Urls(string html, string attribute) =>
        html.Split(attribute + "=\"").Skip(1).Select(s => s[..s.IndexOf('"')]);
}

public sealed class ProductionSourceRootFixture() : SourceRootFixture(Environments.Production);

public sealed class DevelopmentSourceRootFixture() : SourceRootFixture(Environments.Development);

public class SourceRootTests(ProductionSourceRootFixture fixture) : IClassFixture<ProductionSourceRootFixture>
{
    [Fact]
    public async Task Bundles_AreBuiltFromTheSourceRoot_IncludingVersionTokens()
    {
        string url = SourceRootFixture.Urls(fixture.Render("~/bundles/app", script: true), "src").Single();
        string js = await fixture.Client.GetStringAsync(url);

        Assert.Contains("function hello(){return\"hi\"}", js, StringComparison.Ordinal);
        Assert.Contains("var jq=1", js, StringComparison.Ordinal);
        Assert.DoesNotContain("wwwroot copy", js, StringComparison.Ordinal);
    }

    // CSS url()s point at files under the source root; they must be served, fonts in their own top-level folder too.
    [Theory]
    [InlineData("/myapp/Content/img/bg.png")]
    [InlineData("/myapp/fonts/f.woff")]
    [InlineData("/myapp/Scripts/jquery-1.2.3.js")]
    public async Task WhatTheBundlesNeed_IsServed(string url) =>
        Assert.Equal(HttpStatusCode.OK, (await fixture.Client.GetAsync(url)).StatusCode);

    [Fact]
    public async Task TheBundlesCssUrls_ResolveToServedFiles()
    {
        string bundleUrl = SourceRootFixture.Urls(fixture.Render("~/Content/css", script: false), "href").Single();
        string css = await fixture.Client.GetStringAsync(bundleUrl);
        Uri bundle = new(fixture.Client.BaseAddress!, bundleUrl);

        foreach (string target in new[] { "url(img/bg.png)", "url('../fonts/f.woff?#iefix')" })
        {
            Assert.Contains(target, css, StringComparison.Ordinal);
            Uri resolved = new(bundle, target[4..^1].Trim('\''));
            Assert.Equal(HttpStatusCode.OK, (await fixture.Client.GetAsync(resolved)).StatusCode);
        }
    }

    // #134: a kept url() is resolved by the browser from the bundle's URL, so that folder must be served too.
    [Fact]
    public async Task AKeptCssUrl_ResolvesToAServedFile()
    {
        string bundleUrl = SourceRootFixture.Urls(fixture.Render("~/Content/theme-css", script: false), "href").Single();
        string css = await fixture.Client.GetStringAsync(bundleUrl);
        Assert.Contains("url(../img/leaf.png)", css, StringComparison.Ordinal);

        Uri resolved = new(new Uri(fixture.Client.BaseAddress!, bundleUrl), "../img/leaf.png");
        Assert.Equal("/myapp/img/leaf.png", resolved.AbsolutePath);
        Assert.Equal(HttpStatusCode.OK, (await fixture.Client.GetAsync(resolved)).StatusCode);
    }

    [Theory]
    [InlineData("/myapp/appsettings.json")]
    [InlineData("/myapp/Program.cs")]
    [InlineData("/myapp/Views/Home/Index.cshtml")]
    [InlineData("/myapp/Private/notes.txt")]
    [InlineData("/myapp/Scripts/../appsettings.json")]
    [InlineData("/myapp/Scripts/%2E%2E/appsettings.json")]
    [InlineData("/myapp/Content/")]
    public async Task NothingElseUnderTheSourceRoot_IsServed(string url) =>
        Assert.Equal(HttpStatusCode.NotFound, (await fixture.Client.GetAsync(url)).StatusCode);

    [Fact]
    public async Task TheWebRoot_IsStillServed_AndWinsOverTheSourceRoot()
    {
        Assert.Equal("from wwwroot", await fixture.Client.GetStringAsync("/myapp/Content/moved.txt"));
        Assert.Equal("// the wwwroot copy", await fixture.Client.GetStringAsync("/myapp/Scripts/app.js"));
    }
}

public class DevelopmentSourceRootTests(DevelopmentSourceRootFixture fixture) : IClassFixture<DevelopmentSourceRootFixture>
{
    // Development renders one tag per source file; each must be served from the source root (or the web root).
    [Fact]
    public async Task EveryPerFileTag_IsServed()
    {
        List<string> urls =
        [
            .. SourceRootFixture.Urls(fixture.Render("~/bundles/app", script: true), "src"),
            .. SourceRootFixture.Urls(fixture.Render("~/Content/css", script: false), "href"),
        ];

        Assert.Equal(["/myapp/Scripts/app.js", "/myapp/Scripts/jquery-1.2.3.js", "/myapp/Content/site.css"], urls);
        foreach (string url in urls)
        {
            Assert.Equal(HttpStatusCode.OK, (await fixture.Client.GetAsync(url)).StatusCode);
        }
    }
}

public sealed class SourceRootResolutionTests : IDisposable
{
    readonly string _contentRoot = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());

    public SourceRootResolutionTests() => Directory.CreateDirectory(Path.Combine(_contentRoot, "legacy", "Scripts"));

    public void Dispose() => Directory.Delete(_contentRoot, recursive: true);

    IWebHostEnvironment Env()
    {
        IWebHostEnvironment env = Substitute.For<IWebHostEnvironment>();
        env.EnvironmentName.Returns(Environments.Production);
        env.ContentRootPath.Returns(_contentRoot);
        env.WebRootPath.Returns(Path.Combine(_contentRoot, "wwwroot"));
        env.WebRootFileProvider.Returns(new NullFileProvider());
        return env;
    }

    [Fact]
    public void ARelativeRoot_IsUnderTheContentRoot()
    {
        using BundleSourceRoot root = new(Env(), new BundlingOptions { SourceRoot = "legacy" });

        Assert.Equal(Path.Combine(_contentRoot, "legacy"), root.Path);
        Assert.False(root.IsWebRoot);
    }

    [Fact]
    public void AnAbsoluteRoot_IsUsedAsIs()
    {
        string absolute = Path.Combine(_contentRoot, "legacy");
        using BundleSourceRoot root = new(Env(), new BundlingOptions { SourceRoot = absolute });

        Assert.Equal(absolute, root.Path);
    }

    [Fact]
    public void WithoutOne_TheWebRootIsUsed()
    {
        using BundleSourceRoot root = new(Env(), new BundlingOptions());

        Assert.True(root.IsWebRoot);
        Assert.Equal(Path.Combine(_contentRoot, "wwwroot"), root.Path);
    }

    [Fact]
    public void AMissingRoot_Throws()
    {
        DirectoryNotFoundException ex = Assert.Throws<DirectoryNotFoundException>(
            () => new BundleSourceRoot(Env(), new BundlingOptions { SourceRoot = "nope" }));

        Assert.Contains("SourceRoot 'nope'", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AMissingSourceFile_ThrowsAtRegistration_NamingIt()
    {
        BundlingOptions options = new() { SourceRoot = "legacy" };
        using ScriptBundleProvider provider = new(Env(), options);

        FileNotFoundException ex = Assert.Throws<FileNotFoundException>(() => provider.Add("app", "~/Scripts/missing.js"));
        Assert.Equal(Path.Combine(_contentRoot, "legacy", "Scripts", "missing.js"), ex.FileName);
    }

    [Fact]
    public async Task ASourceEdit_RebuildsTheBundle()
    {
        string file = Path.Combine(_contentRoot, "legacy", "Scripts", "app.js");
        File.WriteAllText(file, "var x = 1;");
        BundlingOptions options = new() { SourceRoot = "legacy" };
        using BundleSourceRoot root = new(Env(), options);
        using ScriptBundleProvider provider = new(Env(), options, root) { RebuildDelay = TimeSpan.FromMilliseconds(30) };
        provider.Add("app", "~/Scripts/app.js");
        string before = provider.GetTag("app").Url;

        File.WriteAllText(file, "var y = 2;");

        Stopwatch sw = Stopwatch.StartNew();
        while (sw.Elapsed.TotalSeconds < 10 && provider.GetTag("app").Url == before)
        {
            await Task.Delay(50);
        }

        Assert.NotEqual(before, provider.GetTag("app").Url);
    }
}

// The allow-list on its own: folders and root-level files from the needed paths, no navigation.
public class SourceFoldersFileProviderTests
{
    static readonly SourceFoldersFileProvider _provider = new(new StubProvider(), ["/Scripts/a.js", "/Content/css/site.css", "/logo.png"]);

    [Theory]
    [InlineData("/Scripts/a.js", true)]
    [InlineData("/Scripts/other.js", true)]
    [InlineData("/Content/img/x.png", true)]
    [InlineData("/logo.png", true)]
    [InlineData("/appsettings.json", false)]
    [InlineData("/Views/x.cshtml", false)]
    [InlineData("/Scripts/../appsettings.json", false)]
    [InlineData("/Scripts\\..\\appsettings.json", false)]
    public void OnlyNeededFoldersAndFiles_AreReachable(string path, bool served) =>
        Assert.Equal(served, _provider.GetFileInfo(path).Exists);

    [Fact]
    public void DirectoriesAreNeverListed() => Assert.False(_provider.GetDirectoryContents("/Scripts").Exists);

    sealed class StubProvider : IFileProvider
    {
        public IFileInfo GetFileInfo(string subpath) => Substitute.For<IFileInfo>().Configure(f => f.Exists.Returns(true));
        public IDirectoryContents GetDirectoryContents(string subpath) => Substitute.For<IDirectoryContents>();
        public Microsoft.Extensions.Primitives.IChangeToken Watch(string filter) => Microsoft.Extensions.FileProviders.NullChangeToken.Singleton;
    }
}

static class SubstituteExtensions
{
    public static T Configure<T>(this T substitute, Action<T> configure)
    {
        configure(substitute);
        return substitute;
    }
}
