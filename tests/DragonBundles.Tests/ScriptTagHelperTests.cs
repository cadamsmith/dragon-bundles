using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Razor.TagHelpers;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace DragonBundles.Tests;

public class ScriptTagHelperTests : IDisposable
{
    readonly string _webRoot = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());

    public ScriptTagHelperTests() => Directory.CreateDirectory(_webRoot);
    public void Dispose() => Directory.Delete(_webRoot, recursive: true);

    void WriteJsFile(string relativePath, string content)
    {
        string full = Path.Combine(_webRoot, relativePath.TrimStart('/'));
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, content);
    }

    TagHelperOutput MakeTagHelper(string envName, string bundleName, params string[] sourceFiles)
    {
        IWebHostEnvironment? env = Substitute.For<IWebHostEnvironment>();
        env.EnvironmentName.Returns(envName);
        env.WebRootPath.Returns(_webRoot);

        ScriptBundleProvider provider = new(env, new BundlingOptions());
        if (sourceFiles.Length > 0)
        {
            provider.Add(bundleName, sourceFiles);
        }

        IServiceProvider services = new ServiceCollection()
            .AddSingleton(provider)
            .BuildServiceProvider();

        ScriptTagHelper helper = new(services, env) { Name = bundleName };
        TagHelperContext context = new([], new Dictionary<object, object>(), Guid.NewGuid().ToString());
        TagHelperOutput output = new("script-bundle", [], (_, _) => Task.FromResult<TagHelperContent>(new DefaultTagHelperContent()));

        helper.Process(context, output);
        return output;
    }

    // #139, ADR 0021: a bundle registered with a CDN copy.
    string RenderCdnBundle(string envName, bool useCdn)
    {
        WriteJsFile("/Scripts/jquery.js", "var jq = 1;");
        IWebHostEnvironment env = Substitute.For<IWebHostEnvironment>();
        env.EnvironmentName.Returns(envName);
        env.WebRootPath.Returns(_webRoot);
        BundlingOptions options = new() { UseCdn = useCdn, EmitIntegrity = false, EmitDataBundle = false };
        ScriptBundleProvider provider = new(env, options);
        provider.Add("~/bundles/jquery", new ScriptBundleOptions
        {
            CdnPath = "https://cdn.example/jquery.min.js",
            CdnFallbackExpression = "window.jQuery",
        }, "~/Scripts/jquery.js");

        IServiceProvider services = new ServiceCollection().AddSingleton(provider).AddSingleton(options).BuildServiceProvider();
        ScriptTagHelper helper = new(services, env) { Name = "~/bundles/jquery" };
        TagHelperOutput output = new("script-bundle", [], (_, _) => Task.FromResult<TagHelperContent>(new DefaultTagHelperContent()));
        helper.Process(new TagHelperContext([], new Dictionary<object, object>(), "id"), output);
        return output.Content.GetContent();
    }

    [Fact]
    public void Process_InProduction_WithUseCdn_RendersTheCdnTag_ThenTheLocalBundleAsItsFallback()
    {
        string html = RenderCdnBundle(Environments.Production, useCdn: true);

        Assert.Matches(
            "^<script src=\"https://cdn.example/jquery.min.js\"></script>\n"
            + @"<script>\(window\.jQuery\)\|\|document\.write\('<script src=""/bundles/jquery\?v=[0-9a-f]{8}""><\\/script>'\);</script>\n$",
            html);
    }

    [Fact]
    public void Process_InProduction_WithoutUseCdn_RendersTheLocalBundle()
    {
        string html = RenderCdnBundle(Environments.Production, useCdn: false);

        Assert.DoesNotContain("cdn.example", html);
        Assert.StartsWith("<script src=\"/bundles/jquery?v=", html);
    }

    [Fact]
    public void Process_InDevelopment_WithUseCdn_RendersTheLocalFiles()
    {
        Assert.Equal("<script src=\"/Scripts/jquery.js\"></script>", RenderCdnBundle(Environments.Development, useCdn: true));
    }

    [Theory]
    [InlineData(null, "window.jQuery", null)]
    [InlineData(null, null, "sha384-CDN")]
    public void Add_WithCdnSettingsButNoCdnPath_Throws(string? path, string? fallback, string? integrity)
    {
        IWebHostEnvironment env = Substitute.For<IWebHostEnvironment>();
        env.EnvironmentName.Returns(Environments.Development);
        env.WebRootPath.Returns(_webRoot);
        ScriptBundleProvider provider = new(env, new BundlingOptions());

        Assert.Throws<ArgumentException>(() => provider.Add("app",
            new ScriptBundleOptions { CdnPath = path, CdnFallbackExpression = fallback, CdnIntegrity = integrity }, "/js/a.js"));
    }

    [Fact]
    public void Process_InDevelopment_RendersIndividualScriptTags()
    {
        TagHelperOutput output = MakeTagHelper(Environments.Development, "app", "/js/a.js", "/js/b.js");
        string? html = output.Content.GetContent();

        Assert.Contains("src=\"/js/a.js\"", html);
        Assert.Contains("src=\"/js/b.js\"", html);
        Assert.DoesNotContain(".min.js", html);
    }

    // #105, ADR 0020: a registration lists x.min.js to serve System.Web's Release bundle; Development still renders the
    // readable x.js, as the BundleConfig's Debug mode did.
    [Fact]
    public void Process_InDevelopment_RendersTheReadableFile_NextToAListedMinFile()
    {
        WriteJsFile("/js/lib.js", "var lib = 1;");
        WriteJsFile("/js/lib.min.js", "var lib=1;");
        WriteJsFile("/js/only.min.js", "var o=1;");

        string? html = MakeTagHelper(Environments.Development, "app", "/js/lib.min.js", "/js/only.min.js").Content.GetContent();

        Assert.Contains("src=\"/js/lib.js\"", html);
        Assert.DoesNotContain("/js/lib.min.js", html);
        Assert.Contains("src=\"/js/only.min.js\"", html);
    }

    [Fact]
    public void Process_InProduction_BundlesTheListedMinFile()
    {
        WriteJsFile("/js/lib.js", "var readable = 1;");
        WriteJsFile("/js/lib.min.js", "var minified=1;");
        IWebHostEnvironment env = Substitute.For<IWebHostEnvironment>();
        env.EnvironmentName.Returns(Environments.Production);
        env.WebRootPath.Returns(_webRoot);
        ScriptBundleProvider provider = new(env, new BundlingOptions());

        provider.Add("app", "/js/lib.min.js");

        Assert.Equal(["~/js/lib.min.js"], provider.FindFiles("app"));
        using StreamReader reader = new(provider.GetFileInfo("/bundles/js/app.min.js").CreateReadStream());
        Assert.Contains("minified", reader.ReadToEnd(), StringComparison.Ordinal);
    }

    [Fact]
    public void Process_InProduction_RendersSingleBundleTag()
    {
        WriteJsFile("/js/a.js", "var x=1;");
        TagHelperOutput output = MakeTagHelper(Environments.Production, "app", "/js/a.js");
        string? html = output.Content.GetContent();

        Assert.Contains("src=\"/bundles/js/app.min.js?v=", html);
        Assert.Single(html.Split("<script", StringSplitOptions.RemoveEmptyEntries));
    }

    [Fact]
    public void Process_SuppressesOriginalTag()
    {
        TagHelperOutput output = MakeTagHelper(Environments.Production, "app");
        Assert.Null(output.TagName);
    }

    [Fact]
    public void Process_InDevelopment_IncludesBundleAttribute()
    {
        TagHelperOutput output = MakeTagHelper(Environments.Development, "app", "/js/a.js");
        Assert.Contains("data-bundle=\"app\"", output.Content.GetContent());
    }

    [Fact]
    public void Process_InProduction_EmitsIntegrityAndCrossoriginAttributes()
    {
        WriteJsFile("/js/a.js", "var x=1;");
        TagHelperOutput output = MakeTagHelper(Environments.Production, "app", "/js/a.js");
        string? html = output.Content.GetContent();

        Assert.Contains("integrity=\"sha384-", html);
        Assert.Contains("crossorigin=\"anonymous\"", html);
    }

    [Fact]
    public void Process_InDevelopment_DoesNotEmitIntegrityAttributes()
    {
        TagHelperOutput output = MakeTagHelper(Environments.Development, "app", "/js/a.js", "/js/b.js");
        string? html = output.Content.GetContent();

        Assert.DoesNotContain("integrity=", html);
        Assert.DoesNotContain("crossorigin=", html);
    }
}
