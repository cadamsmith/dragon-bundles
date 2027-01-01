using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Logging;
using NSubstitute;
using NUglify.JavaScript;

namespace DragonBundles.Tests;

public class ScriptBundleProviderTests : IDisposable
{
    readonly string _webRoot = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());

    public ScriptBundleProviderTests() => Directory.CreateDirectory(_webRoot);
    public void Dispose() => Directory.Delete(_webRoot, recursive: true);

    ScriptBundleProvider MakeProvider(string envName, BundlingOptions? options = null)
    {
        IWebHostEnvironment? env = Substitute.For<IWebHostEnvironment>();
        env.EnvironmentName.Returns(envName);
        env.WebRootPath.Returns(_webRoot);
        env.WebRootFileProvider.Returns(new NullFileProvider());
        return new ScriptBundleProvider(env, options ?? new BundlingOptions());
    }

    void WriteJsFile(string relativePath, string content)
    {
        string full = Path.Combine(_webRoot, relativePath.TrimStart('/'));
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, content);
    }

    [Fact]
    public void Add_InProduction_MinifiesBundle()
    {
        WriteJsFile("/js/app.js", "function   hello()   {   return   'hi';   }");
        ScriptBundleProvider provider = MakeProvider(Environments.Production);

        provider.Add("app", "/js/app.js");

        IFileInfo fileInfo = provider.GetFileInfo("/bundles/js/app.min.js");
        using Stream stream = fileInfo.CreateReadStream();
        string content = new StreamReader(stream).ReadToEnd();
        Assert.NotEmpty(content);
        Assert.DoesNotContain("   ", content);
    }

    [Fact]
    public void InDevelopment_TheBundleUrl_IsBuiltWhenRequested_AndReflectsEdits()
    {
        // Development pages use per-file tags; the bundle URL is only reached through IBundleUrls (#121, ADR 0012),
        // and is built on each request so it is never stale.
        WriteJsFile("/js/app.js", "function hello() { return 'hi'; }");
        ScriptBundleProvider provider = MakeProvider(Environments.Development);

        provider.Add("app", "/js/app.js");

        Assert.StartsWith("function hello(){return\"hi\"}", Read(provider.GetFileInfo("/bundles/js/app.min.js")), StringComparison.Ordinal);

        WriteJsFile("/js/app.js", "function bye() { return 'bye'; }");
        Assert.StartsWith("function bye(){return\"bye\"}", Read(provider.GetFileInfo("/bundles/js/app.min.js")), StringComparison.Ordinal);
        Assert.Matches("^/bundles/js/app\\.min\\.js\\?v=[0-9a-f]{8}$", provider.FindTag("app")!.Value.Url);
    }

    static string Read(IFileInfo file)
    {
        using Stream stream = file.CreateReadStream();
        return new StreamReader(stream).ReadToEnd();
    }

    [Fact]
    public void Add_InProduction_SeparatesJsFilesWithSemicolon()
    {
        // Without a `;` between files, ASI rules let a leading `(` on the next file
        // be parsed as a call against the previous statement's value.
        WriteJsFile("/js/a.js", "var a = 1");
        WriteJsFile("/js/b.js", "(function () { window.b = 2 })()");
        ScriptBundleProvider provider = MakeProvider(Environments.Production);

        provider.Add("app", "/js/a.js", "/js/b.js");

        IFileInfo fileInfo = provider.GetFileInfo("/bundles/js/app.min.js");
        using Stream stream = fileInfo.CreateReadStream();
        string content = new StreamReader(stream).ReadToEnd();

        Assert.Contains("a=1;", content);
        Assert.DoesNotContain("a=1(", content);
    }

    [Fact]
    public void GetUrl_WhenNoBundleRegistered_ReturnsBasePath()
    {
        ScriptBundleProvider provider = MakeProvider(Environments.Production);
        Assert.Equal("/bundles/js/app.min.js", provider.GetUrl("app"));
    }

    [Fact]
    public void GetUrl_InProduction_IncludesVersionQueryString()
    {
        WriteJsFile("/js/app.js", "var x = 1;");
        ScriptBundleProvider provider = MakeProvider(Environments.Production);
        provider.Add("app", "/js/app.js");

        string url = provider.GetUrl("app");
        Assert.StartsWith("/bundles/js/app.min.js?v=", url);
    }

    [Fact]
    public void GetUrl_InDevelopment_DoesNotIncludeVersion()
    {
        ScriptBundleProvider provider = MakeProvider(Environments.Development);
        provider.Add("app", "/js/app.js");

        Assert.Equal("/bundles/js/app.min.js", provider.GetUrl("app"));
    }

    [Fact]
    public void Add_InProduction_ThrowsWhenSourceFileNotFound()
    {
        ScriptBundleProvider provider = MakeProvider(Environments.Production);
        Assert.Throws<FileNotFoundException>(() => provider.Add("app", "/js/missing.js"));
    }

    [Fact]
    public void Add_WithGlobPattern_ExpandsToMatchingFiles()
    {
        WriteJsFile("/js/a.js", "var a = 1;");
        WriteJsFile("/js/b.js", "var b = 2;");
        ScriptBundleProvider provider = MakeProvider(Environments.Development);

        provider.Add("app", "/js/*.js");

        Assert.Equal(["/js/a.js", "/js/b.js"], provider.GetSourceUrls("app"));
    }

    [Fact]
    public void Add_InProduction_WithGlobPattern_MinifiesAllMatchingFiles()
    {
        WriteJsFile("/js/a.js", "function hello() { return 'hi'; }");
        WriteJsFile("/js/b.js", "var x = 1;");
        ScriptBundleProvider provider = MakeProvider(Environments.Production);

        provider.Add("app", "/js/*.js");

        IFileInfo fileInfo = provider.GetFileInfo("/bundles/js/app.min.js");
        using Stream stream = fileInfo.CreateReadStream();
        string content = new StreamReader(stream).ReadToEnd();
        Assert.Contains("hello", content);
        Assert.Contains("x=1", content);
    }

    // #124: FindFiles lists what the bundle reads, after {version} and wildcards, in order, app-relative.
    [Fact]
    public void FindFiles_ListsTheResolvedSources_InBundleOrder()
    {
        WriteJsFile("/Scripts/jquery-3.7.1.js", "var a = 1;");
        WriteJsFile("/Scripts/app/b.js", "var b = 1;");
        WriteJsFile("/Scripts/app/a.js", "var c = 1;");
        ScriptBundleProvider provider = MakeProvider(Environments.Production);

        provider.Add("~/bundles/app", "~/Scripts/jquery-{version}.js", "/Scripts/app/*.js");

        Assert.Equal(["~/Scripts/jquery-3.7.1.js", "~/Scripts/app/a.js", "~/Scripts/app/b.js"], provider.FindFiles("~/bundles/app"));
        Assert.Null(provider.FindFiles("nope"));
    }

    // #106: BundleConfig's {version} token, resolved as System.Web resolves it (ADR 0009).
    [Fact]
    public void Add_WithVersionToken_MatchesVersionedFiles()
    {
        WriteJsFile("/Scripts/jquery-3.7.1.js", "var a = 1;");
        ScriptBundleProvider provider = MakeProvider(Environments.Development);

        provider.Add("~/bundles/jquery", "~/Scripts/jquery-{version}.js");

        Assert.Equal(["/Scripts/jquery-3.7.1.js"], provider.GetSourceUrls("~/bundles/jquery"));
    }

    [Fact]
    public void Add_WithVersionToken_IncludesEveryMatchingVersion_InFileNameOrder()
    {
        WriteJsFile("/Scripts/jquery-1.9.0.js", "var a = 1;");
        WriteJsFile("/Scripts/jquery-1.10.0.js", "var b = 1;");
        WriteJsFile("/Scripts/jquery-2.0.0-beta1.js", "var c = 1;");
        ScriptBundleProvider provider = MakeProvider(Environments.Development);

        provider.Add("app", "/Scripts/jquery-{version}.js");

        Assert.Equal(
            ["/Scripts/jquery-1.10.0.js", "/Scripts/jquery-1.9.0.js", "/Scripts/jquery-2.0.0-beta1.js"],
            provider.GetSourceUrls("app"));
    }

    [Theory]
    [InlineData("jquery-3.7.1.min.js")]
    [InlineData("jquery-3.7.1.slim.js")]
    [InlineData("jquery-3.7.1.intellisense.js")]
    [InlineData("jquery-3.7.1-vsdoc.js")]
    [InlineData("jquery-ui-1.13.2.js")]
    [InlineData("jquery-migrate-3.4.1.js")]
    [InlineData("jquery-3.js")]
    [InlineData("jquery-3.7.1.js.map")]
    public void Add_WithVersionToken_SkipsFilesThatAreNotThatVersionedFile(string other)
    {
        WriteJsFile("/Scripts/jquery-3.7.1.js", "var a = 1;");
        WriteJsFile("/Scripts/" + other, "var x = 1;");
        ScriptBundleProvider provider = MakeProvider(Environments.Development);

        provider.Add("app", "/Scripts/jquery-{version}.js");

        Assert.Equal(["/Scripts/jquery-3.7.1.js"], provider.GetSourceUrls("app"));
    }

    [Fact]
    public void Add_WithVersionToken_ThrowsWhenNothingMatches()
    {
        WriteJsFile("/Scripts/jquery-ui-1.13.2.js", "var a = 1;");
        ScriptBundleProvider provider = MakeProvider(Environments.Production);

        Assert.Throws<FileNotFoundException>(() => provider.Add("app", "/Scripts/jquery-{version}.js"));
        Assert.Throws<FileNotFoundException>(() => provider.Add("app", "/Missing/jquery-{version}.js"));
    }

    [Theory]
    [InlineData("/Scripts/{version}/jquery.js")]
    [InlineData("/Scripts/jquery-{version}-{version}.js")]
    [InlineData("/Scripts/jquery-{version}*.js")]
    public void Add_WithVersionToken_RejectsUnsupportedPatterns(string pattern)
    {
        ScriptBundleProvider provider = MakeProvider(Environments.Development);

        Assert.Throws<ArgumentException>(() => provider.Add("app", pattern));
    }

    [Fact]
    public void Add_InProduction_WithVersionToken_BundlesTheMatchedFile()
    {
        WriteJsFile("/Scripts/jquery-3.7.1.js", "function   jq()   {   return   'jq';   }");
        ScriptBundleProvider provider = MakeProvider(Environments.Production);

        provider.Add("~/bundles/jquery", "~/Scripts/jquery-{version}.js");

        string content = ReadFileInfo(provider.GetFileInfo("/bundles/jquery"));
        Assert.Contains("\"jq\"", content);
    }

    [Fact]
    public void Add_WithGlobPattern_ExcludesPreMinifiedFiles()
    {
        WriteJsFile("/js/a.js", "var a = 1;");
        WriteJsFile("/js/a.min.js", "var a=1;");
        ScriptBundleProvider provider = MakeProvider(Environments.Development);

        provider.Add("app", "/js/*.js");

        Assert.Equal(["/js/a.js"], provider.GetSourceUrls("app"));
    }

    [Fact]
    public void Add_WithGlobPattern_ExcludesSourceMaps()
    {
        WriteJsFile("/js/a.js", "var a = 1;");
        WriteJsFile("/js/a.js.map", "{}");
        ScriptBundleProvider provider = MakeProvider(Environments.Development);

        provider.Add("app", "/js/*");

        Assert.DoesNotContain("/js/a.js.map", provider.GetSourceUrls("app"));
    }

    [Fact]
    public void Add_InProduction_PassesPreMinifiedLiteralThroughVerbatim()
    {
        string preMinified = "function hello(){return\"hi\";}var x=1;";
        WriteJsFile("/js/app.min.js", preMinified);
        ScriptBundleProvider provider = MakeProvider(Environments.Production);

        provider.Add("app", "/js/app.min.js");

        IFileInfo fileInfo = provider.GetFileInfo("/bundles/js/app.min.js");
        using Stream stream = fileInfo.CreateReadStream();
        string content = new StreamReader(stream).ReadToEnd();
        Assert.Equal(preMinified, content);
    }

    [Fact]
    public void Add_InProduction_MixedBundle_MinifiesNonPreMinifiedAndPreservesOrder()
    {
        WriteJsFile("/js/a.js", "var   a   =   1;");
        WriteJsFile("/js/b.min.js", "var b=2;");
        WriteJsFile("/js/c.js", "var   c   =   3;");
        ScriptBundleProvider provider = MakeProvider(Environments.Production);

        provider.Add("app", "/js/a.js", "/js/b.min.js", "/js/c.js");

        IFileInfo fileInfo = provider.GetFileInfo("/bundles/js/app.min.js");
        using Stream stream = fileInfo.CreateReadStream();
        string content = new StreamReader(stream).ReadToEnd();

        int posA = content.IndexOf("a=", StringComparison.Ordinal);
        int posB = content.IndexOf("b=2", StringComparison.Ordinal);
        int posC = content.IndexOf("c=", StringComparison.Ordinal);

        Assert.True(posA >= 0);
        Assert.True(posB >= 0);
        Assert.True(posC >= 0);
        Assert.True(posA < posB && posB < posC);
        Assert.Contains("b=2", content);
    }

    static string ReadFileInfo(IFileInfo fileInfo)
    {
        using Stream stream = fileInfo.CreateReadStream();
        return new StreamReader(stream).ReadToEnd();
    }

    [Fact]
    public void Add_InProduction_PreservesImportantComments_WhenScriptSettingEnabled()
    {
        WriteJsFile("/js/app.js", "/*! license */\nfunction f() { return 1; }");
        BundlingOptions options = new();
        options.ScriptSettings.PreserveImportantComments = true;
        ScriptBundleProvider provider = MakeProvider(Environments.Production, options);

        provider.Add("app", "/js/app.js");

        Assert.Contains("/*! license */", ReadFileInfo(provider.GetFileInfo("/bundles/js/app.min.js")));
    }

    [Fact]
    public void Add_InProduction_StripsImportantComments_WhenScriptSettingDisabled()
    {
        WriteJsFile("/js/app.js", "/*! license */\nfunction f() { return 1; }");
        BundlingOptions options = new();
        options.ScriptSettings.PreserveImportantComments = false;
        ScriptBundleProvider provider = MakeProvider(Environments.Production, options);

        provider.Add("app", "/js/app.js");

        Assert.DoesNotContain("/*! license */", ReadFileInfo(provider.GetFileInfo("/bundles/js/app.min.js")));
    }

    [Fact]
    public void GetFileInfo_ResolvesBundleNameContainingDot()
    {
        WriteJsFile("/js/jquery.ui.js", "var x = 1;");
        ScriptBundleProvider provider = MakeProvider(Environments.Production);

        provider.Add("jquery.ui", "/js/jquery.ui.js");

        Assert.True(provider.GetFileInfo("/bundles/js/jquery.ui.min.js").Exists);
        Assert.True(provider.GetFileInfo("/bundles/js/jquery.ui.min.js.map").Exists);
    }

    [Fact]
    public void GetFileInfo_ReturnsNotFound_ForUnrecognizedSuffix()
    {
        WriteJsFile("/js/app.js", "var x = 1;");
        ScriptBundleProvider provider = MakeProvider(Environments.Production);
        provider.Add("app", "/js/app.js");

        Assert.False(provider.GetFileInfo("/bundles/js/app.js").Exists);
    }

    [Fact]
    public void Add_InProduction_AppendsSourceMappingUrlComment()
    {
        WriteJsFile("/js/app.js", "function hello() { return 'hi'; }");
        ScriptBundleProvider provider = MakeProvider(Environments.Production);

        provider.Add("app", "/js/app.js");

        string content = ReadFileInfo(provider.GetFileInfo("/bundles/js/app.min.js"));
        Assert.EndsWith("//# sourceMappingURL=app.min.js.map", content.TrimEnd());
    }

    // #140: EmitSourceMaps off serves the same minified files, with no comment and no map.
    [Fact]
    public void WithoutSourceMaps_TheBundleHasNoCommentAndNoMap()
    {
        WriteJsFile("/js/a.js", "function alpha(name) { return 'hello ' + name; }");
        WriteJsFile("/js/b.js", "function beta(x) { return x * 2; }");
        ScriptBundleProvider withMaps = MakeProvider(Environments.Production);
        ScriptBundleProvider withoutMaps = MakeProvider(Environments.Production, new BundlingOptions { EmitSourceMaps = false });

        withMaps.Add("app", "/js/a.js", "/js/b.js");
        withoutMaps.Add("app", "/js/a.js", "/js/b.js");

        string mapped = ReadFileInfo(withMaps.GetFileInfo("/bundles/js/app.min.js"));
        string unmapped = ReadFileInfo(withoutMaps.GetFileInfo("/bundles/js/app.min.js"));
        Assert.DoesNotContain("sourceMappingURL", unmapped);
        Assert.Equal(mapped[..mapped.LastIndexOf("//# sourceMappingURL=", StringComparison.Ordinal)].TrimEnd(), unmapped);
        Assert.False(withoutMaps.GetFileInfo("/bundles/js/app.min.js.map").Exists);
    }

    [Fact]
    public void Add_InProduction_ServesValidSourceMap()
    {
        WriteJsFile("/js/app.js", "function hello() { return 'hi'; }");
        ScriptBundleProvider provider = MakeProvider(Environments.Production);

        provider.Add("app", "/js/app.js");

        IFileInfo mapInfo = provider.GetFileInfo("/bundles/js/app.min.js.map");
        Assert.True(mapInfo.Exists);

        using JsonDocument doc = JsonDocument.Parse(ReadFileInfo(mapInfo));
        JsonElement root = doc.RootElement;
        Assert.Equal(3, root.GetProperty("version").GetInt32());
        Assert.NotEmpty(root.GetProperty("mappings").GetString()!);
    }

    [Fact]
    public void Add_InProduction_MultiFile_SourceMapListsAllSources()
    {
        WriteJsFile("/js/a.js", "function alpha(name) { return 'hello ' + name; }");
        WriteJsFile("/js/b.js", "function beta(x) { return x * 2; }");
        ScriptBundleProvider provider = MakeProvider(Environments.Production);

        provider.Add("app", "/js/a.js", "/js/b.js");

        using JsonDocument doc = JsonDocument.Parse(ReadFileInfo(provider.GetFileInfo("/bundles/js/app.min.js.map")));
        List<string> sources = [.. doc.RootElement.GetProperty("sources").EnumerateArray().Select(s => s.GetString()!)];
        // Relative to the map at /bundles/js/app.min.js.map, so they resolve under a PathBase too.
        Assert.Contains("../../js/a.js", sources);
        Assert.Contains("../../js/b.js", sources);
    }

    [Fact]
    public void Add_InProduction_SourceMap_MapsEachFileToItsGeneratedLine()
    {
        // Guards the multi-file output-offset logic: top-level function names are preserved by
        // NUglify, so each source's mappings must land on the generated line that actually
        // contains that file's code. If the offset tracking regresses, file b collapses onto
        // file a's line and this fails.
        WriteJsFile("/js/a.js", "function alpha(name) { return 'hello ' + name; }");
        WriteJsFile("/js/b.js", "function beta(x) { return x * 2; }");
        ScriptBundleProvider provider = MakeProvider(Environments.Production);

        provider.Add("app", "/js/a.js", "/js/b.js");

        string[] generatedLines = ReadFileInfo(provider.GetFileInfo("/bundles/js/app.min.js")).Split('\n');
        using JsonDocument doc = JsonDocument.Parse(ReadFileInfo(provider.GetFileInfo("/bundles/js/app.min.js.map")));
        string[] sources = [.. doc.RootElement.GetProperty("sources").EnumerateArray().Select(s => s.GetString()!)];
        List<Segment> segments = DecodeMappings(doc.RootElement.GetProperty("mappings").GetString()!);

        Segment first = segments[0];
        Assert.Equal(0, first.GenLine);
        Assert.Equal(0, first.GenCol);
        Assert.Equal("../../js/a.js", sources[first.SrcIndex]);
        Assert.Equal(0, first.SrcLine);

        int aGenLine = segments.First(s => sources[s.SrcIndex] == "../../js/a.js").GenLine;
        int bGenLine = segments.First(s => sources[s.SrcIndex] == "../../js/b.js").GenLine;
        Assert.Contains("alpha", generatedLines[aGenLine]);
        Assert.Contains("beta", generatedLines[bGenLine]);
        Assert.True(aGenLine < bGenLine);
    }

    readonly record struct Segment(int GenLine, int GenCol, int SrcIndex, int SrcLine, int SrcCol);

    // Decodes the VLQ `mappings` field into absolute segments that carry source references.
    static List<Segment> DecodeMappings(string mappings)
    {
        List<Segment> result = [];
        int genLine = 0, srcIndex = 0, srcLine = 0, srcCol = 0;
        foreach (string lineGroup in mappings.Split(';'))
        {
            int genCol = 0;
            foreach (string segment in lineGroup.Split(','))
            {
                if (segment.Length == 0)
                {
                    continue;
                }

                List<int> values = DecodeVlq(segment);
                genCol += values[0];
                if (values.Count >= 4)
                {
                    srcIndex += values[1];
                    srcLine += values[2];
                    srcCol += values[3];
                    result.Add(new Segment(genLine, genCol, srcIndex, srcLine, srcCol));
                }
            }
            genLine++;
        }
        return result;
    }

    static List<int> DecodeVlq(string segment)
    {
        const string alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789+/";
        List<int> result = [];
        int shift = 0, value = 0;
        foreach (char c in segment)
        {
            int digit = alphabet.IndexOf(c);
            int continuation = digit & 32;
            digit &= 31;
            value += digit << shift;
            if (continuation != 0)
            {
                shift += 5;
            }
            else
            {
                bool negative = (value & 1) == 1;
                value >>= 1;
                result.Add(negative ? -value : value);
                value = 0;
                shift = 0;
            }
        }
        return result;
    }

    [Fact]
    public void InDevelopment_TheSourceMap_IsBuiltWhenRequested()
    {
        WriteJsFile("/js/app.js", "function hello() { return 'hi'; }");
        ScriptBundleProvider provider = MakeProvider(Environments.Development);

        provider.Add("app", "/js/app.js");

        Assert.Contains("\"sources\"", Read(provider.GetFileInfo("/bundles/js/app.min.js.map")), StringComparison.Ordinal);
    }

    [Fact]
    public void GetSourceUrls_ReturnsFiles_WhenBundleExists()
    {
        ScriptBundleProvider provider = MakeProvider(Environments.Development);
        provider.Add("app", "/js/a.js", "/js/b.js");

        List<string> urls = provider.GetSourceUrls("app");
        Assert.Equal(["/js/a.js", "/js/b.js"], urls);
    }

    [Fact]
    public void GetSourceUrls_ReturnsEmpty_WhenBundleNotFound()
    {
        ScriptBundleProvider provider = MakeProvider(Environments.Development);
        Assert.Empty(provider.GetSourceUrls("missing"));
    }

    [Fact]
    public void GetFileInfo_ReturnsFileInfo_WhenBundleExists()
    {
        WriteJsFile("/js/app.js", "var x=1;");
        ScriptBundleProvider provider = MakeProvider(Environments.Production);
        provider.Add("app", "/js/app.js");

        IFileInfo fileInfo = provider.GetFileInfo("/bundles/js/app.min.js");
        Assert.True(fileInfo.Exists);
        Assert.Equal("app", fileInfo.Name);
    }

    [Fact]
    public void GetFileInfo_ReturnsNotFound_WhenBundleNotFound()
    {
        ScriptBundleProvider provider = MakeProvider(Environments.Production);
        IFileInfo fileInfo = provider.GetFileInfo("/bundles/js/missing.min.js");
        Assert.False(fileInfo.Exists);
    }

    [Fact]
    public void GetFileInfo_ReturnsNotFound_WhenPathOutsideBundleDirectory()
    {
        ScriptBundleProvider provider = MakeProvider(Environments.Production);
        IFileInfo fileInfo = provider.GetFileInfo("/wwwroot/js/app.js");
        Assert.False(fileInfo.Exists);
    }

    [Fact]
    public async Task Add_InProduction_ReminifiesWhenSourceFileChanges()
    {
        WriteJsFile("/js/app.js", "var x = 1;");
        using PhysicalFileProvider fileProvider = new(_webRoot);

        IWebHostEnvironment env = Substitute.For<IWebHostEnvironment>();
        env.EnvironmentName.Returns(Environments.Production);
        env.WebRootPath.Returns(_webRoot);
        env.WebRootFileProvider.Returns(fileProvider);

        ScriptBundleProvider provider = new(env, new BundlingOptions());
        provider.Add("app", "/js/app.js");

        IFileInfo initial = provider.GetFileInfo("/bundles/js/app.min.js");
        await using Stream initialStream = initial.CreateReadStream();
        string initialContent = await new StreamReader(initialStream).ReadToEndAsync();

        WriteJsFile("/js/app.js", "var y = 2;");

        string updatedContent = initialContent;
        Stopwatch sw = Stopwatch.StartNew();
        while (sw.Elapsed.TotalSeconds < 5 && updatedContent == initialContent)
        {
            await Task.Delay(100);
            IFileInfo updated = provider.GetFileInfo("/bundles/js/app.min.js");
            await using Stream s = updated.CreateReadStream();
            updatedContent = await new StreamReader(s).ReadToEndAsync();
        }

        Assert.NotEqual(initialContent, updatedContent);
        Assert.Contains("y", updatedContent);
    }

    [Fact]
    public async Task RebuildBundle_UnderRapidConcurrentChanges_ConvergesWithoutCorruptionOrDeadlock()
    {
        WriteJsFile("/js/app.js", "var v = 0;");
        using PhysicalFileProvider fileProvider = new(_webRoot);

        IWebHostEnvironment env = Substitute.For<IWebHostEnvironment>();
        env.EnvironmentName.Returns(Environments.Production);
        env.WebRootPath.Returns(_webRoot);
        env.WebRootFileProvider.Returns(fileProvider);

        ScriptBundleProvider provider = new(env, new BundlingOptions());
        provider.Add("app", "/js/app.js");

        // A reader hammers the served bundle while rebuilds run. Builds are published as whole snapshots and only
        // from settled, non-empty sources, so every read must be a complete, valid bundle: never torn, never empty.
        using CancellationTokenSource cts = new();
        Exception? readerError = null;
        Task reader = Task.Run(() =>
        {
            try
            {
                while (!cts.Token.IsCancellationRequested)
                {
                    IFileInfo info = provider.GetFileInfo("/bundles/js/app.min.js");
                    using Stream stream = info.CreateReadStream();
                    string content = new StreamReader(stream).ReadToEnd();
                    Assert.StartsWith("var v=", content);
                }
            }
            catch (Exception ex)
            {
                readerError = ex;
            }
        });

        // Rapid successive source changes trigger overlapping rebuilds (serialized by _rebuildLock).
        const int finalValue = 40;
        for (int i = 1; i <= finalValue; i++)
        {
            WriteJsFile("/js/app.js", $"var v = {i};");
            await Task.Delay(5);
        }

        // A final settle write with no concurrent writer guarantees one last uncontended rebuild,
        // so an IOException swallowed mid-burst can't leave the bundle permanently stale.
        await Task.Delay(100);
        WriteJsFile("/js/app.js", $"var v = {finalValue};");

        string latest = string.Empty;
        Stopwatch sw = Stopwatch.StartNew();
        while (sw.Elapsed.TotalSeconds < 10)
        {
            IFileInfo info = provider.GetFileInfo("/bundles/js/app.min.js");
            using Stream stream = info.CreateReadStream();
            latest = new StreamReader(stream).ReadToEnd();
            if (latest.Contains($"var v={finalValue}"))
            {
                break;
            }
            await Task.Delay(50);
        }

        cts.Cancel();
        await reader;

        Assert.Null(readerError);                          // no torn read / exception under concurrency
        Assert.Contains($"var v={finalValue}", latest);    // converged to the final source (no missed rebuild)
    }

    // #82: a change event can fire while a file is still being written. Reading then gives empty or truncated text
    // (not an IOException); that must never be published.
    [Fact]
    public async Task Rebuild_WhileASourceIsEmptyMidWrite_KeepsServingThePreviousBuild()
    {
        WriteJsFile("/js/app.js", "var v = 1;");
        using PhysicalFileProvider fileProvider = new(_webRoot);
        IWebHostEnvironment env = Substitute.For<IWebHostEnvironment>();
        env.EnvironmentName.Returns(Environments.Production);
        env.WebRootPath.Returns(_webRoot);
        env.WebRootFileProvider.Returns(fileProvider);

        using ScriptBundleProvider provider = new(env, new BundlingOptions()) { RebuildDelay = TimeSpan.FromMilliseconds(30) };
        provider.Add("app", "/js/app.js");
        string Served()
        {
            using Stream stream = provider.GetFileInfo("/bundles/js/app.min.js").CreateReadStream();
            return new StreamReader(stream).ReadToEnd();
        }

        // The file sits empty (a writer truncated it and hasn't written yet) well past the rebuild delay.
        WriteJsFile("/js/app.js", string.Empty);
        Stopwatch sw = Stopwatch.StartNew();
        while (sw.ElapsedMilliseconds < 600)
        {
            Assert.StartsWith("var v=1", Served());
            await Task.Delay(10);
        }

        // The write completes: the next settled rebuild publishes it.
        WriteJsFile("/js/app.js", "var v = 2;");
        string latest = string.Empty;
        sw.Restart();
        while (sw.Elapsed.TotalSeconds < 10 && !(latest = Served()).StartsWith("var v=2", StringComparison.Ordinal))
        {
            await Task.Delay(20);
        }

        Assert.StartsWith("var v=2", latest);
    }

    // A deploy can leave a file without read permission for a moment. Reading it throws UnauthorizedAccessException, not an
    // IOException; from the rebuild's timer thread that ended the process.
    [Fact]
    public async Task Rebuild_WhenASourceIsUnreadable_KeepsThePreviousBuild_LogsIt_AndRecovers()
    {
        // Windows has no Unix file modes, and root reads any file.
        if (OperatingSystem.IsWindows() || Environment.UserName == "root")
        {
            return;
        }

        WriteJsFile("/js/app.js", "var v = 1;");
        using PhysicalFileProvider fileProvider = new(_webRoot);
        IWebHostEnvironment env = Substitute.For<IWebHostEnvironment>();
        env.EnvironmentName.Returns(Environments.Production);
        env.WebRootPath.Returns(_webRoot);
        env.WebRootFileProvider.Returns(fileProvider);

        RecordingLogger<ScriptBundleProvider> logger = new();
        using ScriptBundleProvider provider = new(env, new BundlingOptions(), logger: logger) { RebuildDelay = TimeSpan.FromMilliseconds(20) };
        provider.Add("app", "/js/app.js");

        string path = Path.Combine(_webRoot, "js", "app.js");
        File.SetUnixFileMode(path, UnixFileMode.UserWrite);
        WriteJsFile("/js/app.js", "var v = 2;");

        Stopwatch sw = Stopwatch.StartNew();
        while (sw.Elapsed.TotalSeconds < 20 && logger.Entries.IsEmpty)
        {
            Assert.StartsWith("var v=1", Read(provider.GetFileInfo("/bundles/js/app.min.js")), StringComparison.Ordinal);
            await Task.Delay(20);
        }

        Assert.Contains(logger.Entries, e => e.Level == LogLevel.Error && e.Message.Contains("'app'", StringComparison.Ordinal));

        File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        WriteJsFile("/js/app.js", "var v = 3;");
        string latest = string.Empty;
        sw.Restart();
        while (sw.Elapsed.TotalSeconds < 20 && !latest.StartsWith("var v=3", StringComparison.Ordinal))
        {
            await Task.Delay(20);
            latest = Read(provider.GetFileInfo("/bundles/js/app.min.js"));
        }

        Assert.StartsWith("var v=3", latest, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Rebuild_PublishesUrlIntegrityAndContentFromTheSameBuild()
    {
        WriteJsFile("/js/app.js", "var v = 1;");
        using PhysicalFileProvider fileProvider = new(_webRoot);
        IWebHostEnvironment env = Substitute.For<IWebHostEnvironment>();
        env.EnvironmentName.Returns(Environments.Production);
        env.WebRootPath.Returns(_webRoot);
        env.WebRootFileProvider.Returns(fileProvider);

        using ScriptBundleProvider provider = new(env, new BundlingOptions()) { RebuildDelay = TimeSpan.FromMilliseconds(30) };
        provider.Add("app", "/js/app.js");
        (string firstUrl, _) = provider.GetTag("app");

        WriteJsFile("/js/app.js", "var v = 2;");
        Stopwatch sw = Stopwatch.StartNew();
        while (sw.Elapsed.TotalSeconds < 10 && provider.GetTag("app").Url == firstUrl)
        {
            await Task.Delay(20);
        }

        (string url, string integrity) = provider.GetTag("app");
        using Stream stream = provider.GetFileInfo("/bundles/js/app.min.js").CreateReadStream();
        byte[] served = new BinaryReader(stream).ReadBytes((int)stream.Length);

        Assert.NotEqual(firstUrl, url);
        Assert.Equal(SriHash.Compute(served), integrity);
        Assert.EndsWith("?v=" + Convert.ToHexString(SHA256.HashData(served))[..8].ToLowerInvariant(), url);
        Assert.True(provider.IsCurrentVersion("/bundles/js/app.min.js", url[(url.IndexOf("?v=", StringComparison.Ordinal) + 3)..]));
        Assert.False(provider.IsCurrentVersion("/bundles/js/app.min.js", firstUrl[(firstUrl.IndexOf("?v=", StringComparison.Ordinal) + 3)..]));
    }
}
