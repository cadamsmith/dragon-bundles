using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Razor.TagHelpers;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace DragonBundles.Tests;

// The tag helpers read BundlingOptions from DI (registered by AddBundling) to decide which attributes to emit.
public class TagHelperOptionsTests : IDisposable
{
    readonly string _webRoot = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());

    public TagHelperOptionsTests()
    {
        Directory.CreateDirectory(Path.Combine(_webRoot, "css"));
        Directory.CreateDirectory(Path.Combine(_webRoot, "js"));
        File.WriteAllText(Path.Combine(_webRoot, "css", "a.css"), "body { color: red; }");
        File.WriteAllText(Path.Combine(_webRoot, "js", "a.js"), "var a = 1;");
    }

    public void Dispose() => Directory.Delete(_webRoot, recursive: true);

    string Render(string envName, BundlingOptions? options, bool css)
    {
        IWebHostEnvironment env = Substitute.For<IWebHostEnvironment>();
        env.EnvironmentName.Returns(envName);
        env.WebRootPath.Returns(_webRoot);

        BundlingOptions effective = options ?? new();
        ServiceCollection services = new();
        if (options is not null)
        {
            services.AddSingleton(options);
        }

        TagHelper helper;
        if (css)
        {
            StyleBundleProvider provider = new(env, effective);
            provider.Add("site", "/css/a.css");
            helper = new StyleTagHelper(services.AddSingleton(provider).BuildServiceProvider(), env) { Name = "site" };
        }
        else
        {
            ScriptBundleProvider provider = new(env, effective);
            provider.Add("app", "/js/a.js");
            helper = new ScriptTagHelper(services.AddSingleton(provider).BuildServiceProvider(), env) { Name = "app" };
        }

        TagHelperContext context = new([], new Dictionary<object, object>(), Guid.NewGuid().ToString());
        TagHelperOutput output = new("x", [], (_, _) => Task.FromResult<TagHelperContent>(new DefaultTagHelperContent()));
        helper.Process(context, output);
        return output.Content.GetContent();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Production_WithoutRegisteredOptions_EmitsAllAttributes(bool css)
    {
        string html = Render(Environments.Production, options: null, css);

        Assert.Contains("integrity=\"sha384-", html);
        Assert.Contains("crossorigin=\"anonymous\"", html);
        Assert.Contains("data-bundle=", html);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Production_IntegrityOff_OmitsIntegrityAndCrossorigin(bool css)
    {
        string html = Render(Environments.Production, new() { EmitIntegrity = false }, css);

        Assert.DoesNotContain("integrity=", html);
        Assert.DoesNotContain("crossorigin=", html);
        Assert.Contains("data-bundle=", html);
    }

    [Fact]
    public void Production_AllOff_RendersSystemWebOptimizationTags()
    {
        BundlingOptions plain = new() { EmitIntegrity = false, EmitDataBundle = false };

        Assert.Matches("^<link href=\"/bundles/css/site\\.min\\.css\\?v=[0-9a-f]{8}\" rel=\"stylesheet\"/>\n$", Render(Environments.Production, plain, css: true));
        Assert.Matches("^<script src=\"/bundles/js/app\\.min\\.js\\?v=[0-9a-f]{8}\"></script>\n$", Render(Environments.Production, plain, css: false));
    }

    [Fact]
    public void Development_DataBundleOff_RendersPlainPerFileTags()
    {
        BundlingOptions options = new() { EmitDataBundle = false };

        Assert.Equal("<link href=\"/css/a.css\" rel=\"stylesheet\"/>", Render(Environments.Development, options, css: true));
        Assert.Equal("<script src=\"/js/a.js\"></script>", Render(Environments.Development, options, css: false));
    }
}
