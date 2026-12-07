using System.Diagnostics;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.FileProviders;
using NSubstitute;
using NUglify.Css;

namespace DragonBundles.Tests;

public class StyleBundleProviderTests : IDisposable
{
    readonly string _webRoot = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());

    public StyleBundleProviderTests() => Directory.CreateDirectory(_webRoot);
    public void Dispose() => Directory.Delete(_webRoot, recursive: true);

    StyleBundleProvider MakeProvider(string envName, BundlingOptions? options = null)
    {
        IWebHostEnvironment? env = Substitute.For<IWebHostEnvironment>();
        env.EnvironmentName.Returns(envName);
        env.WebRootPath.Returns(_webRoot);
        env.WebRootFileProvider.Returns(new NullFileProvider());
        return new StyleBundleProvider(env, options ?? new BundlingOptions());
    }

    void WriteCssFile(string relativePath, string content)
    {
        string full = Path.Combine(_webRoot, relativePath.TrimStart('/'));
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, content);
    }

    static string ReadFileInfo(IFileInfo fileInfo)
    {
        using Stream stream = fileInfo.CreateReadStream();
        return new StreamReader(stream).ReadToEnd();
    }

    [Fact]
    public void Add_InProduction_PreservesImportantComments_WhenStyleSettingIsImportant()
    {
        WriteCssFile("/css/site.css", "/*! brand */\n.x { color: red; }");
        BundlingOptions options = new();
        options.StyleSettings.CommentMode = CssComment.Important;
        StyleBundleProvider provider = MakeProvider(Environments.Production, options);

        provider.Add("site", "/css/site.css");

        Assert.Contains("/*! brand */", ReadFileInfo(provider.GetFileInfo("/bundles/css/site.min.css")));
    }

    [Fact]
    public void Add_InProduction_StripsComments_WhenStyleSettingIsNone()
    {
        WriteCssFile("/css/site.css", "/*! brand */\n.x { color: red; }");
        BundlingOptions options = new();
        options.StyleSettings.CommentMode = CssComment.None;
        StyleBundleProvider provider = MakeProvider(Environments.Production, options);

        provider.Add("site", "/css/site.css");

        Assert.DoesNotContain("/*! brand */", ReadFileInfo(provider.GetFileInfo("/bundles/css/site.min.css")));
    }

    [Fact]
    public void GetFileInfo_ResolvesBundleNameContainingDot()
    {
        WriteCssFile("/css/bootstrap.grid.css", ".x { color: red; }");
        StyleBundleProvider provider = MakeProvider(Environments.Production);

        provider.Add("bootstrap.grid", "/css/bootstrap.grid.css");

        Assert.True(provider.GetFileInfo("/bundles/css/bootstrap.grid.min.css").Exists);
    }

    [Fact]
    public void Add_InProduction_DoesNotGenerateSourceMap()
    {
        WriteCssFile("/css/site.css", "body { color: red; }");
        StyleBundleProvider provider = MakeProvider(Environments.Production);

        provider.Add("site", "/css/site.css");

        Assert.False(provider.GetFileInfo("/bundles/css/site.min.css.map").Exists);
    }

    [Fact]
    public void Add_InProduction_MinifiesBundle()
    {
        WriteCssFile("/css/site.css", "body   {   color:   red;   }");
        StyleBundleProvider provider = MakeProvider(Environments.Production);

        provider.Add("site", "/css/site.css");

        List<string> bundle = provider.GetSourceUrls("site");
        Assert.NotEmpty(bundle);

        IFileInfo fileInfo = provider.GetFileInfo("/bundles/css/site.min.css");
        using Stream stream = fileInfo.CreateReadStream();
        string content = new StreamReader(stream).ReadToEnd();
        Assert.NotEmpty(content);
        Assert.DoesNotContain("   ", content);
    }

    [Fact]
    public void InDevelopment_TheBundleUrl_IsBuiltWhenRequested()
    {
        WriteCssFile("/css/site.css", "body { color: red; }");
        StyleBundleProvider provider = MakeProvider(Environments.Development);

        provider.Add("site", "/css/site.css");

        IFileInfo fileInfo = provider.GetFileInfo("/bundles/css/site.min.css");
        using Stream stream = fileInfo.CreateReadStream();
        string content = new StreamReader(stream).ReadToEnd();
        Assert.Equal("body{color:#f00}", content);
    }

    [Fact]
    public void GetUrl_WhenNoBundleRegistered_ReturnsBasePath()
    {
        StyleBundleProvider provider = MakeProvider(Environments.Production);
        Assert.Equal("/bundles/css/site.min.css", provider.GetUrl("site"));
    }

    [Fact]
    public void GetUrl_InProduction_IncludesVersionQueryString()
    {
        WriteCssFile("/css/site.css", "body { color: red; }");
        StyleBundleProvider provider = MakeProvider(Environments.Production);
        provider.Add("site", "/css/site.css");

        string url = provider.GetUrl("site");
        Assert.StartsWith("/bundles/css/site.min.css?v=", url);
    }

    [Fact]
    public void GetUrl_InDevelopment_DoesNotIncludeVersion()
    {
        StyleBundleProvider provider = MakeProvider(Environments.Development);
        provider.Add("site", "/css/site.css");

        Assert.Equal("/bundles/css/site.min.css", provider.GetUrl("site"));
    }

    [Fact]
    public void Add_InProduction_ThrowsWhenSourceFileNotFound()
    {
        StyleBundleProvider provider = MakeProvider(Environments.Production);
        Assert.Throws<FileNotFoundException>(() => provider.Add("site", "/css/missing.css"));
    }

    [Fact]
    public void Add_WithGlobPattern_ExpandsToMatchingFiles()
    {
        WriteCssFile("/css/a.css", "body {}");
        WriteCssFile("/css/b.css", "h1 {}");
        StyleBundleProvider provider = MakeProvider(Environments.Development);

        provider.Add("site", "/css/*.css");

        Assert.Equal(["/css/a.css", "/css/b.css"], provider.GetSourceUrls("site"));
    }

    [Fact]
    public void Add_InProduction_WithGlobPattern_MinifiesAllMatchingFiles()
    {
        WriteCssFile("/css/a.css", "body { color: red; }");
        WriteCssFile("/css/b.css", "h1 { font-size: 24px; }");
        StyleBundleProvider provider = MakeProvider(Environments.Production);

        provider.Add("site", "/css/*.css");

        IFileInfo fileInfo = provider.GetFileInfo("/bundles/css/site.min.css");
        using Stream stream = fileInfo.CreateReadStream();
        string content = new StreamReader(stream).ReadToEnd();
        Assert.Contains("color", content);
        Assert.Contains("font-size", content);
    }

    [Fact]
    public void Add_WithGlobPattern_ExcludesPreMinifiedFiles()
    {
        WriteCssFile("/css/a.css", "body {}");
        WriteCssFile("/css/a.min.css", "body{}");
        StyleBundleProvider provider = MakeProvider(Environments.Development);

        provider.Add("site", "/css/*.css");

        Assert.Equal(["/css/a.css"], provider.GetSourceUrls("site"));
    }

    [Fact]
    public void Add_WithGlobPattern_ExcludesSourceMaps()
    {
        WriteCssFile("/css/a.css", "body {}");
        WriteCssFile("/css/a.css.map", "{}");
        StyleBundleProvider provider = MakeProvider(Environments.Development);

        provider.Add("site", "/css/*");

        Assert.DoesNotContain("/css/a.css.map", provider.GetSourceUrls("site"));
    }

    [Fact]
    public void Add_InProduction_PassesPreMinifiedLiteralThroughVerbatim()
    {
        string preMinified = "body{color:red}h1{font-size:24px}";
        WriteCssFile("/css/site.min.css", preMinified);
        StyleBundleProvider provider = MakeProvider(Environments.Production);

        provider.Add("site", "/css/site.min.css");

        IFileInfo fileInfo = provider.GetFileInfo("/bundles/css/site.min.css");
        using Stream stream = fileInfo.CreateReadStream();
        string content = new StreamReader(stream).ReadToEnd();
        Assert.Equal(preMinified, content);
    }

    [Fact]
    public void Add_InProduction_MixedBundle_MinifiesNonPreMinifiedAndPreservesOrder()
    {
        WriteCssFile("/css/a.css", "body   {   color:   red;   }");
        WriteCssFile("/css/b.min.css", "h1{font-size:24px}");
        WriteCssFile("/css/c.css", "p   {   margin:   0;   }");
        StyleBundleProvider provider = MakeProvider(Environments.Production);

        provider.Add("site", "/css/a.css", "/css/b.min.css", "/css/c.css");

        IFileInfo fileInfo = provider.GetFileInfo("/bundles/css/site.min.css");
        using Stream stream = fileInfo.CreateReadStream();
        string content = new StreamReader(stream).ReadToEnd();

        int posA = content.IndexOf("color", StringComparison.Ordinal);
        int posB = content.IndexOf("h1{font-size:24px}", StringComparison.Ordinal);
        int posC = content.IndexOf("margin", StringComparison.Ordinal);

        Assert.True(posA >= 0);
        Assert.True(posB >= 0);
        Assert.True(posC >= 0);
        Assert.True(posA < posB && posB < posC);
        Assert.Contains("h1{font-size:24px}", content);
    }

    [Fact]
    public void GetSourceUrls_ReturnsFiles_WhenBundleExists()
    {
        StyleBundleProvider provider = MakeProvider(Environments.Development);
        provider.Add("site", "/css/a.css", "/css/b.css");

        List<string> urls = provider.GetSourceUrls("site");
        Assert.Equal(["/css/a.css", "/css/b.css"], urls);
    }

    [Fact]
    public void GetSourceUrls_ReturnsEmpty_WhenBundleNotFound()
    {
        StyleBundleProvider provider = MakeProvider(Environments.Development);
        Assert.Empty(provider.GetSourceUrls("missing"));
    }

    [Fact]
    public void GetFileInfo_ReturnsFileInfo_WhenBundleExists()
    {
        WriteCssFile("/css/site.css", "body{}");
        StyleBundleProvider provider = MakeProvider(Environments.Production);
        provider.Add("site", "/css/site.css");

        IFileInfo fileInfo = provider.GetFileInfo("/bundles/css/site.min.css");
        Assert.True(fileInfo.Exists);
        Assert.Equal("site", fileInfo.Name);
    }

    [Fact]
    public void GetFileInfo_ReturnsNotFound_WhenBundleNotFound()
    {
        StyleBundleProvider provider = MakeProvider(Environments.Production);
        IFileInfo fileInfo = provider.GetFileInfo("/bundles/css/missing.min.css");
        Assert.False(fileInfo.Exists);
    }

    [Fact]
    public void GetFileInfo_ReturnsNotFound_WhenPathOutsideBundleDirectory()
    {
        StyleBundleProvider provider = MakeProvider(Environments.Production);
        IFileInfo fileInfo = provider.GetFileInfo("/wwwroot/css/site.css");
        Assert.False(fileInfo.Exists);
    }

    [Fact]
    public void Add_InProduction_RewritesRelativeUrlToAbsolute()
    {
        WriteCssFile("/css/site.css", "body { background: url(images/bg.png); }");
        StyleBundleProvider provider = MakeProvider(Environments.Production);
        provider.Add("site", "/css/site.css");

        IFileInfo fileInfo = provider.GetFileInfo("/bundles/css/site.min.css");
        using Stream stream = fileInfo.CreateReadStream();
        string content = new StreamReader(stream).ReadToEnd();
        // Relative to the bundle at /bundles/css/, so it also resolves under a PathBase (#92).
        Assert.Contains("url(../../css/images/bg.png)", content);
    }

    [Fact]
    public void Add_InProduction_RewritesParentDirectoryUrl()
    {
        WriteCssFile("/css/theme/buttons.css", "a { background: url(../images/arrow.png); }");
        StyleBundleProvider provider = MakeProvider(Environments.Production);
        provider.Add("theme", "/css/theme/buttons.css");

        IFileInfo fileInfo = provider.GetFileInfo("/bundles/css/theme.min.css");
        using Stream stream = fileInfo.CreateReadStream();
        string content = new StreamReader(stream).ReadToEnd();
        Assert.Contains("url(../../css/images/arrow.png)", content);
    }

    [Fact]
    public void Add_InProduction_RewritesUrlsPerSourceFile()
    {
        WriteCssFile("/css/a.css", "body { background: url(a-bg.png); }");
        WriteCssFile("/img/b.css", "h1 { background: url(b-bg.png); }");
        StyleBundleProvider provider = MakeProvider(Environments.Production);
        provider.Add("site", "/css/a.css", "/img/b.css");

        IFileInfo fileInfo = provider.GetFileInfo("/bundles/css/site.min.css");
        using Stream stream = fileInfo.CreateReadStream();
        string content = new StreamReader(stream).ReadToEnd();
        Assert.Contains("url(../../css/a-bg.png)", content);
        Assert.Contains("url(../../img/b-bg.png)", content);
    }

    [Fact]
    public void Add_InProduction_DoesNotRewriteAbsoluteUrl()
    {
        WriteCssFile("/css/site.css", "body { background: url(/images/bg.png); }");
        StyleBundleProvider provider = MakeProvider(Environments.Production);
        provider.Add("site", "/css/site.css");

        IFileInfo fileInfo = provider.GetFileInfo("/bundles/css/site.min.css");
        using Stream stream = fileInfo.CreateReadStream();
        string content = new StreamReader(stream).ReadToEnd();
        Assert.Contains("/images/bg.png", content);
        Assert.DoesNotContain("/css/images/bg.png", content);
    }

    [Fact]
    public void Add_InProduction_DoesNotRewriteProtocolRelativeUrl()
    {
        WriteCssFile("/css/site.css", "body { background: url(//cdn.example.com/bg.png); }");
        StyleBundleProvider provider = MakeProvider(Environments.Production);
        provider.Add("site", "/css/site.css");

        IFileInfo fileInfo = provider.GetFileInfo("/bundles/css/site.min.css");
        using Stream stream = fileInfo.CreateReadStream();
        string content = new StreamReader(stream).ReadToEnd();
        Assert.Contains("//cdn.example.com/bg.png", content);
    }

    [Fact]
    public void Add_InProduction_DoesNotRewriteExternalUrl()
    {
        WriteCssFile("/css/site.css", "body { background: url(https://cdn.example.com/bg.png); }");
        StyleBundleProvider provider = MakeProvider(Environments.Production);
        provider.Add("site", "/css/site.css");

        IFileInfo fileInfo = provider.GetFileInfo("/bundles/css/site.min.css");
        using Stream stream = fileInfo.CreateReadStream();
        string content = new StreamReader(stream).ReadToEnd();
        Assert.Contains("https://cdn.example.com/bg.png", content);
    }

    [Fact]
    public void Add_InProduction_DoesNotRewriteDataUrl()
    {
        WriteCssFile("/css/site.css", "body { background: url(data:image/png;base64,abc); }");
        StyleBundleProvider provider = MakeProvider(Environments.Production);
        provider.Add("site", "/css/site.css");

        IFileInfo fileInfo = provider.GetFileInfo("/bundles/css/site.min.css");
        using Stream stream = fileInfo.CreateReadStream();
        string content = new StreamReader(stream).ReadToEnd();
        Assert.Contains("data:image/png;base64,abc", content);
    }

    [Fact]
    public void Add_InProduction_DoesNotRewriteFragmentUrl()
    {
        WriteCssFile("/css/site.css", "mask { mask: url(#myMask); }");
        StyleBundleProvider provider = MakeProvider(Environments.Production);
        provider.Add("site", "/css/site.css");

        IFileInfo fileInfo = provider.GetFileInfo("/bundles/css/site.min.css");
        using Stream stream = fileInfo.CreateReadStream();
        string content = new StreamReader(stream).ReadToEnd();
        Assert.Contains("#myMask", content);
    }

    [Fact]
    public async Task Add_InProduction_ReminifiesWhenSourceFileChanges()
    {
        WriteCssFile("/css/site.css", "body { color: red; }");
        using PhysicalFileProvider fileProvider = new(_webRoot);

        IWebHostEnvironment env = Substitute.For<IWebHostEnvironment>();
        env.EnvironmentName.Returns(Environments.Production);
        env.WebRootPath.Returns(_webRoot);
        env.WebRootFileProvider.Returns(fileProvider);

        StyleBundleProvider provider = new(env, new BundlingOptions());
        provider.Add("site", "/css/site.css");

        IFileInfo initial = provider.GetFileInfo("/bundles/css/site.min.css");
        await using Stream initialStream = initial.CreateReadStream();
        string initialContent = await new StreamReader(initialStream).ReadToEndAsync();

        WriteCssFile("/css/site.css", "h1 { font-size: 42px; }");

        string updatedContent = initialContent;
        Stopwatch sw = Stopwatch.StartNew();
        while (sw.Elapsed.TotalSeconds < 5 && updatedContent == initialContent)
        {
            await Task.Delay(100);
            IFileInfo updated = provider.GetFileInfo("/bundles/css/site.min.css");
            await using Stream s = updated.CreateReadStream();
            updatedContent = await new StreamReader(s).ReadToEndAsync();
        }

        Assert.NotEqual(initialContent, updatedContent);
        Assert.Contains("42px", updatedContent);
    }

    [Theory]
    [InlineData("/css/img/x.png", "/bundles/css/", "../../css/img/x.png")]
    [InlineData("/Content/img/x.png", "/Content/", "img/x.png")]
    [InlineData("/Content/img/x.png", "/bundles/", "../Content/img/x.png")]
    [InlineData("/x.png", "/bundles/css/", "../../x.png")]
    [InlineData("/fonts/a.eot?#iefix", "/bundles/css/", "../../fonts/a.eot?#iefix")]
    public void MakeRelative_ResolvesBackToTheTarget(string target, string from, string expected)
    {
        string relative = BundleAddress.MakeRelative(target, from);

        Assert.Equal(expected, relative);
        Assert.Equal(target, new Uri(new Uri("http://h" + from), relative).PathAndQuery + new Uri(new Uri("http://h" + from), relative).Fragment);
    }

    [Fact]
    public void Add_PathBundle_RebasesRelativeToThePath()
    {
        WriteCssFile("/Content/site.css", "body { background: url(img/bg.png); }");
        StyleBundleProvider provider = MakeProvider(Environments.Production);
        provider.Add("~/Content/css", "~/Content/site.css");

        using Stream stream = provider.GetFileInfo("/Content/css").CreateReadStream();
        Assert.Contains("url(img/bg.png)", new StreamReader(stream).ReadToEnd());
    }
}
