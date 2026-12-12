using System.Reflection;
using System.Runtime.CompilerServices;
using System.Web;
using System.Web.Mvc;
using System.Web.Optimization;

namespace DragonBundles.Tests.SystemWeb;

// Pins the shape of the net48 public API that legacy apps call. Views are compiled at runtime by an older C#
// compiler, which only understands classic `this` extension methods, so every public method must be one.
// See docs/decisions/0001-net48-public-api-uses-classic-extension-methods.md.
public class PublicApiShapeTests
{
    // Compile-time proof: these lambdas only build if the helpers can be called on an instance, exactly as a
    // view writes `@Html.StyleBundle("site")`. They are never invoked.
    static readonly Func<HtmlHelper<object>, IHtmlString> _style = html => html.StyleBundle("site");
    static readonly Func<HtmlHelper<object>, IHtmlString> _script = html => html.ScriptBundle("app");
    static readonly Func<BundleCollection, BundleCollection> _register = bundles => bundles
        .ConfigureBundling(_ => { })
        .AddStyleBundle("site", "~/Content/site.css")
        .AddStyleBundle("~/Content/css", o => o.RebaseUrls = false, "~/Content/site.css")
        .AddScriptBundle("app", "~/Scripts/app.js")
        .AddScriptBundle("~/bundles/jquery", o => o.CdnPath = "https://cdn.example/jquery.js", "~/Scripts/jquery.js");
    static readonly Func<BundleCollection, IReadOnlyList<string>> _files = bundles => bundles.ResolvedFiles("app");

    [Fact]
    public void HelpersAreCallableOnAnInstance()
    {
        Assert.NotNull(_style);
        Assert.NotNull(_script);
        Assert.NotNull(_register);
        Assert.NotNull(_files);
    }

    [Theory]
    [InlineData(typeof(HtmlHelperExtensions), nameof(HtmlHelperExtensions.StyleBundle), typeof(HtmlHelper))]
    [InlineData(typeof(HtmlHelperExtensions), nameof(HtmlHelperExtensions.ScriptBundle), typeof(HtmlHelper))]
    [InlineData(typeof(BundleCollectionExtensions), nameof(BundleCollectionExtensions.ConfigureBundling), typeof(BundleCollection))]
    [InlineData(typeof(BundleCollectionExtensions), nameof(BundleCollectionExtensions.AddStyleBundle), typeof(BundleCollection))]
    [InlineData(typeof(BundleCollectionExtensions), nameof(BundleCollectionExtensions.AddScriptBundle), typeof(BundleCollection))]
    [InlineData(typeof(BundleCollectionExtensions), nameof(BundleCollectionExtensions.ResolvedFiles), typeof(BundleCollection))]
    public void PublicMethodIsAClassicExtensionMethod(Type type, string name, Type receiver)
    {
        // Every overload (AddStyleBundle has two since #123, AddScriptBundle since #139).
        MethodInfo[] overloads = [.. type.GetMethods(BindingFlags.Public | BindingFlags.Static).Where(m => m.Name == name)];

        Assert.NotEmpty(overloads);
        Assert.All(overloads, method =>
        {
            Assert.True(method.IsDefined(typeof(ExtensionAttribute), inherit: false), $"{name} must be a `this` extension method.");
            Assert.Equal(receiver, method.GetParameters()[0].ParameterType);
        });
    }

    [Theory]
    [InlineData(typeof(HtmlHelperExtensions))]
    [InlineData(typeof(BundleCollectionExtensions))]
    public void EveryPublicMethodIsAClassicExtensionMethod(Type type)
    {
        MethodInfo[] methods = type.GetMethods(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly);

        Assert.NotEmpty(methods);
        Assert.All(methods, m => Assert.True(m.IsDefined(typeof(ExtensionAttribute), inherit: false), $"{m.Name} is not a `this` extension method."));
    }

    // #144: ASP.NET refuses to start an app whose PreApplicationStartMethod names a type or method that isn't public
    // and static, and every request then fails.
    [Fact]
    public void ThePreApplicationStartMethod_IsOneASPNETCanCall()
    {
        PreApplicationStartMethodAttribute start = typeof(PreApplicationStartCode).Assembly
            .GetCustomAttribute<PreApplicationStartMethodAttribute>()!;

        Assert.True(start.Type.IsPublic, $"{start.Type} must be public.");
        MethodInfo? method = start.Type.GetMethod(start.MethodName, BindingFlags.Public | BindingFlags.Static);
        Assert.NotNull(method);
        Assert.Empty(method!.GetParameters());
    }
}
