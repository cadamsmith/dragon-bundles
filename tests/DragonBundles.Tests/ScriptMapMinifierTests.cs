using System.Text.Json;
using NUglify.JavaScript;

namespace DragonBundles.Tests;

// Locks the TFM-neutral contract of the shared minify/map helper. The classic ASP.NET transform
// relies on this exact behaviour but can only exercise it on a live host (Windows), so these
// host-independent tests are the primary guard for both runtimes.
public class ScriptMapMinifierTests
{
    static (string Content, string? Map) Minify(params (string, string)[] files) =>
        ScriptMapMinifier.Minify("app.min.js", files, new CodeSettings(), ScriptMapMinifier.Separator);

    [Fact]
    public void AppendsSourceMappingUrlComment_WhenMinified()
    {
        (string content, string? map) = Minify(("~/a.js", "function alpha(name) { return 'hi ' + name; }"));

        Assert.EndsWith("//# sourceMappingURL=app.min.js.map", content.TrimEnd());
        Assert.NotNull(map);
    }

    // #140: the bytes a bundle with a map has, less the comment.
    [Fact]
    public void WithoutAMap_TheContentIsTheSame_LessTheComment()
    {
        (string, string)[] files =
            [("~/a.js", "function alpha(name) { return 'hi ' + name; }"), ("~/b.js", "var b = 2;"), ("~/lib.min.js", "var c=3;")];

        (string mapped, _) = ScriptMapMinifier.Minify("app.min.js", files, new CodeSettings(), ScriptMapMinifier.Separator);
        (string unmapped, string? map) = ScriptMapMinifier.Minify("app.min.js", files, new CodeSettings(), ScriptMapMinifier.Separator, emitSourceMap: false);

        Assert.Null(map);
        Assert.Equal(mapped[..mapped.LastIndexOf("//# sourceMappingURL=", StringComparison.Ordinal)].TrimEnd(), unmapped);
    }

    [Fact]
    public void Map_ListsEverySource()
    {
        (_, string? map) = Minify(
            ("~/a.js", "function alpha(name) { return 'hi ' + name; }"),
            ("~/b.js", "function beta(x) { return x * 2; }"));

        using JsonDocument doc = JsonDocument.Parse(map!);
        List<string> sources = [.. doc.RootElement.GetProperty("sources").EnumerateArray().Select(s => s.GetString()!)];
        Assert.Contains("~/a.js", sources);
        Assert.Contains("~/b.js", sources);
    }

    [Fact]
    public void PreMinifiedFile_PassesThroughVerbatim()
    {
        const string preMinified = "var already=minified;";
        (string content, _) = Minify(("~/lib.min.js", preMinified));

        Assert.Contains(preMinified, content);
    }

    // A .min.js often ends in a source map comment with no line break. On the same line, the `;` was part of it, and the
    // next file's "(" called the library's value.
    [Fact]
    public void AFileEndingInAComment_IsStillSeparatedFromTheNext()
    {
        (string content, _) = Minify(
            ("~/lib.min.js", "var lib=function(){return function(){}}()\n//# sourceMappingURL=lib.min.js.map"),
            ("~/next.min.js", "(function(){})()"));

        string[] lines = content.Split(["\r\n", "\n"], StringSplitOptions.None);
        Assert.Equal(["var lib=function(){return function(){}}()", "//# sourceMappingURL=lib.min.js.map", ";", "(function(){})()"], lines);
    }

    [Fact]
    public void OnlyPreMinifiedFiles_ProduceNoMap()
    {
        (string content, string? map) = Minify(("~/lib.min.js", "var a=1;"), ("~/other.min.js", "var b=2;"));

        Assert.Null(map);
        Assert.DoesNotContain("sourceMappingURL", content);
    }

    // ADR 0023: the files around one that doesn't parse come out, and map, as if it were pre-minified.
    [Fact]
    public void AFileThatDoesNotParse_PassesThrough_WithTheMapAligned()
    {
        const string broken = "function a( {\n  return 1 + ;\n}";
        const string good = "function beta(x) { return x * 2; }";

        List<int> reported = [];
        (string content, string? map) = ScriptMapMinifier.Minify(
            "app.min.js", [("~/a.js", good), ("~/broken.js", broken), ("~/b.js", good)], new CodeSettings(), ScriptMapMinifier.Separator, emitSourceMap: true,
            (index, errors) =>
            {
                Assert.NotEmpty(errors);
                reported.Add(index);
                return "/* note\n*/\n";
            });
        (string expected, string? expectedMap) =
            Minify(("~/a.js", good), ("~/broken.min.js", "/* note\n*/\n" + broken), ("~/b.js", good));

        Assert.Equal([1], reported);
        Assert.Equal(expected, content);
        Assert.Equal(expectedMap, map);
    }
}
