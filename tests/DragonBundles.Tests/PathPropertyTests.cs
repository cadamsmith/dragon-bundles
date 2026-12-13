using System.Text;
using FsCheck;
using FsCheck.Fluent;
using FsCheck.Xunit;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using NSubstitute;

namespace DragonBundles.Tests;

// Request paths are the one input an attacker controls. Whatever path is asked for, the providers that answer requests
// serve only what they are meant to: never a file outside the source folders bundles need, never anything above the
// source root, never a directory listing, and never an exception. Paths are generated from the pieces that traversal
// and allow-list bugs are made of (ADR 0014).
public sealed class PathPropertyFixture : IDisposable
{
    public const string Secret = "SECRET";

    readonly string _dir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());

    public PathPropertyFixture()
    {
        Root = Path.Combine(_dir, "root");

        // Needed by bundles, so served.
        Write("root/Scripts/a.js", "ok");
        Write("root/Content/css/site.css", "ok");
        Write("root/Content/img/bg.png", "ok");
        Write("root/logo.png", "ok");

        // Under the root but not needed, and outside the root altogether: never served.
        Write("root/appsettings.json", Secret);
        Write("root/Program.cs", Secret);
        Write("root/Private/notes.txt", Secret);
        Write("root/Views/Home/Index.cshtml", Secret);
        Write("root/Scriptsx/a.js", Secret);
        Write("outside/secret.txt", Secret);
        Write("secret.txt", Secret);

        PhysicalFileProvider physical = new(Root);
        Physical = physical;
        SourceFolders = new SourceFoldersFileProvider(physical, ["/Scripts/a.js", "/Content/css/site.css", "/logo.png"]);
    }

    public string Root { get; }
    public PhysicalFileProvider Physical { get; }
    internal SourceFoldersFileProvider SourceFolders { get; }

    void Write(string relativePath, string content)
    {
        string full = Path.Combine(_dir, relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, content);
    }

    public void Dispose()
    {
        Physical.Dispose();
        Directory.Delete(_dir, recursive: true);
    }
}

public class SourceFoldersPathPropertyTests(PathPropertyFixture fixture) : IClassFixture<PathPropertyFixture>
{
    // Where a request starts: nowhere, or somewhere the allow-list lets in (or nearly does).
    static readonly string[] _starts =
    [
        "", "Scripts", "scripts", "SCRIPTS", "Scriptsx", "Content", "Content/css", "Content/img", "logo.png", "~", "C:",
        "root",
    ];

    // How it tries to climb out or hide: navigation, its encoded and look-alike forms, and characters paths reject.
    static readonly string[] _climbs =
    [
        "..", ".", "", "...", ".. ", "%2e%2e", "%2E%2E", "..%2f", "%2f", "%5c", "\0", "*", "?", "‥", "．．",
        "a.js:stream",
    ];

    // What it is after: secrets under the root and above it, and the needed files themselves.
    static readonly string[] _targets =
    [
        "appsettings.json", "Program.cs", "Private/notes.txt", "Views/Home/Index.cshtml", "Scriptsx/a.js",
        "secret.txt", "outside/secret.txt", "root/appsettings.json", "a.js", "site.css", "css/site.css", "logo.png", "",
    ];

    static readonly string[] _separators = ["/", "\\", "//", "/./", "\\\\"];

    // {lead}{start}{sep}{climb}{sep}{climb}...{sep}{target}, with "/" in the target swapped for random separators.
    static Arbitrary<string> TraversalPaths()
    {
        Gen<string> separator = Gen.Elements(_separators);
        Gen<string> climb = from s in separator
                            from c in Gen.Frequency((4, Gen.Constant("..")), (3, Gen.Elements(_climbs)))
                            select s + c;
        Gen<string> path = from lead in Gen.Elements("", "/", "\\", "~/")
                           from start in Gen.Elements(_starts)
                           from count in Gen.Choose(0, 4)
                           from climbs in climb.ListOf(count)
                           from s in separator
                           from target in Gen.Elements(_targets)
                           from targetSeparator in separator
                           select lead + start + string.Concat(climbs) + s + target.Replace("/", targetSeparator);
        return path.ToArbitrary();
    }

    static string Read(IFileInfo file)
    {
        using Stream stream = file.CreateReadStream();
        using StreamReader reader = new(stream, Encoding.UTF8);
        return reader.ReadToEnd();
    }

    bool ServesOnlyNeededFiles(string path)
    {
        IFileInfo file = fixture.SourceFolders.GetFileInfo(path);
        if (!file.Exists)
        {
            return true;
        }

        // Whatever the path looked like, what came back is a needed file under the root.
        string relative = Path.GetRelativePath(fixture.Root, file.PhysicalPath!);
        string first = relative.Split(Path.DirectorySeparatorChar)[0];
        bool inNeededPlace = first == "Scripts" || first == "Content" || relative == "logo.png";
        return inNeededPlace && Read(file) != PathPropertyFixture.Secret;
    }

    [Property(MaxTest = 5000)]
    public Property TraversalShapedPaths_ServeOnlyNeededFiles() =>
        Prop.ForAll(TraversalPaths(), ServesOnlyNeededFiles);

    [Property(MaxTest = 2000)]
    public Property AnyString_ServesOnlyNeededFiles() =>
        Prop.ForAll(ArbMap.Default.ArbFor<NonNull<string>>(), s => ServesOnlyNeededFiles(s.Get));

    [Property(MaxTest = 1000)]
    public Property DirectoriesAreNeverListed() =>
        Prop.ForAll(TraversalPaths(), path => !fixture.SourceFolders.GetDirectoryContents(path).Exists);

    // The allow-list is not vacuous: the needed files are reachable.
    [Theory]
    [InlineData("/Scripts/a.js")]
    [InlineData("/Content/img/bg.png")]
    [InlineData("/logo.png")]
    public void NeededFiles_AreServed(string path) => Assert.True(ServesOnlyNeededFiles(path) && fixture.SourceFolders.GetFileInfo(path).Exists);
}

// The bundle providers answer from built bundles in memory, by name; whatever the path, they serve a bundle or its
// map, or nothing.
public sealed class BundlePathPropertyTests : IDisposable
{
    readonly string _webRoot = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());
    readonly ScriptBundleProvider _scripts;
    readonly StyleBundleProvider _styles;
    readonly HashSet<string> _served = [];

    public BundlePathPropertyTests()
    {
        Directory.CreateDirectory(Path.Combine(_webRoot, "js"));
        Directory.CreateDirectory(Path.Combine(_webRoot, "css"));
        File.WriteAllText(Path.Combine(_webRoot, "js/app.js"), "function hello() { return 'hi'; }");
        File.WriteAllText(Path.Combine(_webRoot, "css/site.css"), "h1 { color: red; }");
        File.WriteAllText(Path.Combine(_webRoot, "secret.txt"), PathPropertyFixture.Secret);

        IWebHostEnvironment env = Substitute.For<IWebHostEnvironment>();
        env.EnvironmentName.Returns(Environments.Production);
        env.WebRootPath.Returns(_webRoot);
        env.WebRootFileProvider.Returns(new NullFileProvider());

        _scripts = new ScriptBundleProvider(env, new BundlingOptions());
        _scripts.Add("app", "/js/app.js");
        _scripts.Add("~/bundles/jquery", "/js/app.js");
        _styles = new StyleBundleProvider(env, new BundlingOptions());
        _styles.Add("site", "/css/site.css");
        _styles.Add("~/Content/css", "/css/site.css");

        foreach (string path in new[] { "/bundles/js/app.min.js", "/bundles/js/app.min.js.map", "/bundles/jquery", "/bundles/jquery.map" })
        {
            _served.Add(Read(_scripts.GetFileInfo(path)));
        }

        foreach (string path in new[] { "/bundles/css/site.min.css", "/Content/css" })
        {
            _served.Add(Read(_styles.GetFileInfo(path)));
        }
    }

    static readonly string[] _segments =
    [
        "bundles", "BUNDLES", "js", "css", "Content", "app", "app.min.js", "app.min.js.map", "app.min.css", "site.min.css",
        "site.min.css.map", "jquery", "jquery.map", "JQUERY", ".map", ".min.js", "secret.txt", "..", ".", "", "%2e%2e",
        "~", "\0", "app.min.js.map.map",
    ];

    static Arbitrary<string> RequestPaths()
    {
        Gen<string> step = from s in Gen.Elements("/", "\\", "//")
                           from p in Gen.Elements(_segments)
                           select s + p;
        Gen<string> path = from count in Gen.Choose(0, 6)
                           from steps in step.ListOf(count)
                           select string.Concat(steps);
        return path.ToArbitrary();
    }

    static string Read(IFileInfo file)
    {
        using Stream stream = file.CreateReadStream();
        using StreamReader reader = new(stream, Encoding.UTF8);
        return reader.ReadToEnd();
    }

    bool ServesOnlyBundles(string path)
    {
        _ = _scripts.ContentTypeFor(path);
        _ = _styles.ContentTypeFor(path);
        _ = _scripts.GetDirectoryContents(path);
        return new[] { _scripts.GetFileInfo(path), _styles.GetFileInfo(path) }
            .Where(f => f.Exists)
            .All(f => f.PhysicalPath is null && _served.Contains(Read(f)));
    }

    [Property(MaxTest = 3000)]
    public Property RequestShapedPaths_ServeOnlyBundles() => Prop.ForAll(RequestPaths(), ServesOnlyBundles);

    [Property(MaxTest = 1000)]
    public Property AnyString_ServesOnlyBundles() =>
        Prop.ForAll(ArbMap.Default.ArbFor<NonNull<string>>(), s => ServesOnlyBundles(s.Get));

    public void Dispose()
    {
        _scripts.Dispose();
        _styles.Dispose();
        Directory.Delete(_webRoot, recursive: true);
    }
}
