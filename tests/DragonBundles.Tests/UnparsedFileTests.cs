using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Logging;
using NSubstitute;
using NUglify.JavaScript;

namespace DragonBundles.Tests;

// ADR 0023: NUglify returns code for a source it couldn't parse, which used to be served without a word.
public sealed class UnparsedFileTests : IDisposable
{
    const string _brokenJs = "function a( { return 1 + ; }";

    // Browsers skip the bad declaration and keep the rest.
    const string _oddCss = ".a { color: red; margin: ; }\n.b { color: blue; }";

    readonly string _webRoot = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());
    readonly IWebHostEnvironment _env = Substitute.For<IWebHostEnvironment>();
    readonly RecordingLogger<ScriptBundleProvider> _scriptLog = new();
    readonly RecordingLogger<StyleBundleProvider> _styleLog = new();

    public UnparsedFileTests()
    {
        Directory.CreateDirectory(_webRoot);
        _env.EnvironmentName.Returns(Environments.Production);
        _env.WebRootPath.Returns(_webRoot);
        _env.WebRootFileProvider.Returns(new NullFileProvider());
    }

    public void Dispose() => Directory.Delete(_webRoot, recursive: true);

    void Write(string name, string content) => File.WriteAllText(Path.Combine(_webRoot, name), content);

    static string Read(IFileInfo file)
    {
        using Stream stream = file.CreateReadStream();
        return new StreamReader(stream).ReadToEnd();
    }

    [Fact]
    public void AScript_IsServedAsWritten_AndLogged_AndTheOthersAreMinified()
    {
        Write("good.js", "var   good   =   1;");
        Write("broken.js", _brokenJs);
        Write("last.js", "var   last   =   2;");
        using ScriptBundleProvider provider = new(_env, new BundlingOptions(), logger: _scriptLog);

        provider.Add("app", "/good.js", "/broken.js", "/last.js");

        string content = Read(provider.GetFileInfo("/bundles/js/app.min.js"));
        Assert.Contains("var good=1", content, StringComparison.Ordinal);
        Assert.Contains(_brokenJs, content, StringComparison.Ordinal);
        Assert.Contains("var last=2", content, StringComparison.Ordinal);

        (LogLevel level, string message) = Assert.Single(_scriptLog.Entries);
        Assert.Equal(LogLevel.Error, level);
        Assert.Contains("'app'", message, StringComparison.Ordinal);
        Assert.Contains("'/broken.js'", message, StringComparison.Ordinal);
        Assert.Contains("Line 1", message, StringComparison.Ordinal);
    }

    [Fact]
    public void AStylesheet_IsServedAsWritten_AndLogged()
    {
        Write("good.css", ".g   {   color:   red;   }");
        Write("odd.css", _oddCss);
        using StyleBundleProvider provider = new(_env, new BundlingOptions(), logger: _styleLog);

        provider.Add("site", "/good.css", "/odd.css");

        string content = Read(provider.GetFileInfo("/bundles/css/site.min.css"));
        Assert.Contains(".g{color:", content, StringComparison.Ordinal);
        Assert.Contains(_oddCss, content, StringComparison.Ordinal);
        Assert.Contains("'/odd.css'", Assert.Single(_styleLog.Entries).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void FilesThatParse_LogNothing()
    {
        Write("good.js", "var good = 1;");
        using ScriptBundleProvider provider = new(_env, new BundlingOptions(), logger: _scriptLog);

        provider.Add("app", "/good.js");

        Assert.Empty(_scriptLog.Entries);
    }

    [Fact]
    public void ErrorsTheSettingsIgnore_DontCount()
    {
        Write("broken.js", _brokenJs);
        BundlingOptions options = new() { ScriptSettings = new CodeSettings { IgnoreAllErrors = true } };
        using ScriptBundleProvider provider = new(_env, options, logger: _scriptLog);

        provider.Add("app", "/broken.js");

        Assert.Empty(_scriptLog.Entries);
    }
}
