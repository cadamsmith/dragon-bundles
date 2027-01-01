using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace DragonBundles.Tests;

// ADR 0007: a browser ignores an @import after any other rule, so bundling can turn one off.
public class CssImportsTests
{
    [Theory]
    [InlineData(".a { color: red }", "@import 'x.css';", true)]
    [InlineData(".a { color: red }", "/* note */ @charset 'utf-8'; @IMPORT url(x.css) screen; .b { }", true)]
    [InlineData(".a { color: red }", "@import url('https://fonts.example/css?family=A;B'); .b { }", true)]
    [InlineData("@import 'y.css';", "@import 'x.css';", false)]
    [InlineData("/* only a comment */", "@import 'x.css';", false)]
    [InlineData("@layer base, theme;", "@import 'x.css';", false)]
    [InlineData("@layer base { .a { } }", "@import 'x.css';", true)]
    [InlineData(".a { color: red }", "/* @import 'x.css'; */ .b { }", false)]
    [InlineData(".a { color: red }", ".b { } @import 'x.css';", false)] // ignored in the file itself too
    [InlineData("", "@import 'x.css';", false)]
    public void Ignored_IsAnImportAfterAnEarlierFilesRules(string first, string second, bool ignored) =>
        Assert.Equal(ignored ? ["/b.css"] : [], CssImports.Ignored([("/a.css", first), ("/b.css", second)]));

    [Theory]
    [InlineData("@import \"c.css\";", "@import \"../../css/sub/c.css\";")]
    [InlineData("@import '../c.css' print;", "@import '../../css/c.css' print;")]
    [InlineData("@import url(c.css);", "@import url(../../css/sub/c.css);")]
    [InlineData("@import \"/c.css\";", "@import \"/c.css\";")]
    [InlineData("@import \"https://cdn.example/c.css\";", "@import \"https://cdn.example/c.css\";")]
    public void Rebase_RewritesImports(string css, string expected) =>
        Assert.Equal(expected, CssUrlRebaser.Rebase(css, "/css/sub/b.css", "/bundles/css/site.min.css"));

    [Fact]
    public void RelativeTargets_IncludeImports() =>
        Assert.Equal(["/css/c.css"], CssUrlRebaser.RelativeTargets("@import '../c.css';", "/css/sub/b.css"));

    [Theory]
    [InlineData("Production")]
    [InlineData("Development")]
    public async Task UseBundling_WarnsAboutAnIgnoredImport(string environment)
    {
        string root = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());
        Directory.CreateDirectory(Path.Combine(root, "wwwroot"));
        try
        {
            await File.WriteAllTextAsync(Path.Combine(root, "wwwroot", "a.css"), ".a { color: red; }");
            await File.WriteAllTextAsync(Path.Combine(root, "wwwroot", "b.css"), "@import \"c.css\";");

            RecordingLogger<StyleBundleProvider> logger = new();
            WebApplicationBuilder builder = WebApplication.CreateBuilder(
                new WebApplicationOptions { EnvironmentName = environment, ContentRootPath = root });
            builder.WebHost.UseTestServer();
            builder.Services.AddSingleton<ILogger<StyleBundleProvider>>(logger);
            builder.Services.AddBundling();
            await using WebApplication app = builder.Build();
            app.UseBundling(bundles => bundles.AddStyleBundle("late", "/a.css", "/b.css").AddStyleBundle("first", "/b.css", "/a.css"));

            (LogLevel level, string message) = Assert.Single(logger.Entries);
            Assert.Equal(LogLevel.Warning, level);
            Assert.Contains("'late'", message, StringComparison.Ordinal);
            Assert.Contains("'/b.css'", message, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }
}
