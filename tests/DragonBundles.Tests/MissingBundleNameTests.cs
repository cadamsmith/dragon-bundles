using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Razor.TagHelpers;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace DragonBundles.Tests;

// #120: Razor binds <script-bundle>/<style-bundle> without a name and doesn't enforce `required`, so a missing name
// must fail loudly at render time.
public class MissingBundleNameTests
{
    static readonly ServiceProvider _services = Services();

    static ServiceProvider Services()
    {
        IWebHostEnvironment env = Substitute.For<IWebHostEnvironment>();
        env.EnvironmentName.Returns(Environments.Production);
        env.WebRootPath.Returns(Path.GetTempPath());
        return new ServiceCollection()
            .AddSingleton(new ScriptBundleProvider(env, new BundlingOptions()))
            .AddSingleton(new StyleBundleProvider(env, new BundlingOptions()))
            .AddSingleton(env)
            .BuildServiceProvider();
    }

    static IWebHostEnvironment Env => _services.GetRequiredService<IWebHostEnvironment>();

    static ViewContext InView(string path) => new() { ExecutingFilePath = path };

    static InvalidOperationException Render(TagHelper helper, params TagHelperAttribute[] unbound)
    {
        TagHelperOutput output = new("x", [.. unbound],
            (_, _) => Task.FromResult<TagHelperContent>(new DefaultTagHelperContent()));
        return Assert.Throws<InvalidOperationException>(
            () => helper.Process(new TagHelperContext([], new Dictionary<object, object>(), "id"), output));
    }

    [Fact]
    public void ScriptBundle_WithoutAName_ThrowsNamingTheViewAndElement()
    {
        InvalidOperationException ex = Render(
            new ScriptTagHelper(_services, Env) { ViewContext = InView("/Views/Shared/_Layout.cshtml") });

        Assert.Contains("<script-bundle> in /Views/Shared/_Layout.cshtml has no name attribute", ex.Message);
        Assert.Contains("AddScriptBundle", ex.Message);
    }

    [Fact]
    public void StyleBundle_WithoutAName_ThrowsNamingTheViewAndElement()
    {
        InvalidOperationException ex = Render(
            new StyleTagHelper(_services, Env) { ViewContext = InView("/Views/Home/Index.cshtml") });

        Assert.Contains("<style-bundle> in /Views/Home/Index.cshtml has no name attribute", ex.Message);
        Assert.Contains("AddStyleBundle", ex.Message);
    }

    [Fact]
    public void MisspeltNameAttribute_IsShownInTheMessage()
    {
        InvalidOperationException ex = Render(
            new ScriptTagHelper(_services, Env) { ViewContext = InView("/Views/Shared/_Layout.cshtml") },
            new TagHelperAttribute("nam", "~/bundles/site"));

        Assert.Contains("Its other attributes: nam.", ex.Message);
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    public void EmptyName_Throws(string name)
    {
        InvalidOperationException ex = Render(new StyleTagHelper(_services, Env) { Name = name });

        Assert.Contains("<style-bundle> has an empty name attribute", ex.Message);
    }

    [Fact]
    public void WithoutAViewContext_TheMessageStillNamesTheElement()
    {
        InvalidOperationException ex = Render(new ScriptTagHelper(_services, Env));

        Assert.StartsWith("<script-bundle> has no name attribute.", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Development_AlsoThrows()
    {
        IWebHostEnvironment dev = Substitute.For<IWebHostEnvironment>();
        dev.EnvironmentName.Returns(Environments.Development);

        Render(new ScriptTagHelper(_services, dev));
    }
}
