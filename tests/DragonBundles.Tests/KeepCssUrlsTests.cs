using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.FileProviders;
using NSubstitute;

namespace DragonBundles.Tests;

// #123: StyleBundleOptions.RebaseUrls / KeepUrlsIn serve url()s as written, as System.Web served a file included
// without CssRewriteUrlTransform. ADR 0013.
public sealed class KeepCssUrlsTests : IDisposable
{
    readonly string _webRoot = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());

    public KeepCssUrlsTests()
    {
        Write("/Content/css/a.css", "a { background: url(../img/a.png); }");
        Write("/Content/css/b.css", "b { background: url(../img/b.png); }");
        Write("/Content/vendor/theme-1.0.0.css", "c { background: url(img/c.png); }");
    }

    public void Dispose() => Directory.Delete(_webRoot, recursive: true);

    void Write(string path, string content)
    {
        string full = Path.Combine(_webRoot, path.TrimStart('/'));
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, content);
    }

    StyleBundleProvider Provider()
    {
        IWebHostEnvironment env = Substitute.For<IWebHostEnvironment>();
        env.EnvironmentName.Returns(Environments.Production);
        env.WebRootPath.Returns(_webRoot);
        env.WebRootFileProvider.Returns(new NullFileProvider());
        return new StyleBundleProvider(env, new BundlingOptions());
    }

    static string Css(StyleBundleProvider provider, string url)
    {
        using Stream stream = provider.GetFileInfo(url).CreateReadStream();
        return new StreamReader(stream).ReadToEnd();
    }

    static StyleBundleOptions Options(bool rebase = true, params string[] keep)
    {
        StyleBundleOptions options = new() { RebaseUrls = rebase };
        foreach (string file in keep)
        {
            options.KeepUrlsIn.Add(file);
        }

        return options;
    }

    [Fact]
    public void ByDefault_UrlsAreRebased()
    {
        StyleBundleProvider provider = Provider();
        provider.Add("~/bundles/css", Options(), "~/Content/css/a.css");

        Assert.Contains("url(../Content/img/a.png)", Css(provider, "/bundles/css"));
    }

    [Fact]
    public void RebaseUrlsOff_ServesEveryUrlAsWritten()
    {
        StyleBundleProvider provider = Provider();
        provider.Add("~/bundles/css", Options(rebase: false), "~/Content/css/a.css", "~/Content/css/b.css");

        string css = Css(provider, "/bundles/css");
        Assert.Contains("url(../img/a.png)", css);
        Assert.Contains("url(../img/b.png)", css);
    }

    [Theory]
    [InlineData("~/Content/css/a.css")]
    [InlineData("/Content/css/a.css")]
    [InlineData("~/content/CSS/A.css")]
    public void KeepUrlsIn_KeepsThatFile_AndRebasesTheOthers(string kept)
    {
        StyleBundleProvider provider = Provider();
        provider.Add("~/bundles/css", Options(true, kept), "~/Content/css/a.css", "~/Content/css/b.css");

        string css = Css(provider, "/bundles/css");
        Assert.Contains("url(../img/a.png)", css);
        Assert.Contains("url(../Content/img/b.png)", css);
    }

    [Fact]
    public void KeepUrlsIn_NamesAFileAPatternMatched()
    {
        StyleBundleProvider provider = Provider();
        provider.Add("~/bundles/css", Options(true, "~/Content/vendor/theme-1.0.0.css"),
            "~/Content/css/*.css", "~/Content/vendor/theme-{version}.css");

        string css = Css(provider, "/bundles/css");
        Assert.Contains("url(img/c.png)", css);
        Assert.Contains("url(../Content/img/a.png)", css);
    }

    [Fact]
    public void KeepUrlsIn_AFileNotInTheBundle_Throws()
    {
        ArgumentException ex = Assert.Throws<ArgumentException>(
            () => Provider().Add("~/bundles/css", Options(true, "~/Content/css/typo.css"), "~/Content/css/a.css"));

        Assert.Contains("KeepUrlsIn lists '~/Content/css/typo.css'", ex.Message);
    }

    [Fact]
    public void ThroughTheConfigurator_TheCallbackSetsTheOptions()
    {
        StyleBundleProvider styles = Provider();
        IWebHostEnvironment env = Substitute.For<IWebHostEnvironment>();
        env.WebRootPath.Returns(_webRoot);
        IBundleConfigurator configurator = new BundleConfigurator(styles, new ScriptBundleProvider(env, new BundlingOptions()));

        configurator.AddStyleBundle("legacy", o => o.RebaseUrls = false, "~/Content/css/a.css");

        Assert.Contains("url(../img/a.png)", Css(styles, "/bundles/css/legacy.min.css"));
    }

    // A default interface member, so an implementation of IBundleConfigurator from before it existed still compiles.
    [Fact]
    public void AnOlderImplementation_StillCompiles_AndSaysItDoesNotSupportIt()
    {
        IBundleConfigurator configurator = new OlderConfigurator();

        Assert.Throws<NotSupportedException>(() => configurator.AddStyleBundle("x", _ => { }, "a.css"));
    }

    sealed class OlderConfigurator : IBundleConfigurator
    {
        public IBundleConfigurator AddStyleBundle(string name, params string[] files) => this;
        public IBundleConfigurator AddScriptBundle(string name, params string[] files) => this;
    }
}
