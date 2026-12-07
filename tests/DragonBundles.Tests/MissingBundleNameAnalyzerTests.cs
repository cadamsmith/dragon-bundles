using System.Diagnostics;

namespace DragonBundles.Tests;

// #120, DB0001: builds a real Razor project against the built library and analyzer, so the check runs against the
// code the installed SDK's Razor generator actually emits (its shape is an implementation detail of the SDK).
public sealed class RazorBuildFixture : IDisposable
{
    readonly string _dir = Path.Combine(Path.GetTempPath(), "dragonbundles-db0001-" + Guid.NewGuid().ToString("N"));

    public RazorBuildFixture()
    {
        string library = typeof(ScriptTagHelper).Assembly.Location;
        string analyzer = Path.Combine(AppContext.BaseDirectory, "DragonBundles.Analyzers.dll");
        string tfm = $"net{Environment.Version.Major}.0";

        Write("Site.csproj", $"""
            <Project Sdk="Microsoft.NET.Sdk.Web">
              <PropertyGroup>
                <TargetFramework>{tfm}</TargetFramework>
                <ImplicitUsings>enable</ImplicitUsings>
              </PropertyGroup>
              <ItemGroup>
                <Reference Include="DragonBundles" HintPath="{library}" />
                <Analyzer Include="{analyzer}" />
              </ItemGroup>
            </Project>
            """);
        Write("Program.cs", "WebApplication.CreateBuilder(args).Build().Run();");
        Write("Views/_ViewImports.cshtml", "@addTagHelper *, DragonBundles");
        Write("Views/Shared/_Layout.cshtml", """
            <html>
            <head>
                <style-bundle name="~/Content/css" />
                <style-bundle />
            </head>
            <body>
                @RenderBody()
                <script-bundle name="~/bundles/jquery" />
                <script-bundle nam="~/bundles/site" />
            </body>
            </html>
            """);
        Write("Views/Home/Index.cshtml", """
            <script-bundle name="@("~/bundles/" + "page")" />
            <!script-bundle />
            """);

        ProcessStartInfo start = new("dotnet", ["build", "-nodeReuse:false", "-p:UseSharedCompilation=false", "-clp:NoSummary"])
        {
            WorkingDirectory = _dir,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };

        // The test host may carry MSBuild settings of the outer build; the nested build must find its own SDK.
        foreach (string key in start.Environment.Keys.Where(k => k.StartsWith("MSBUILD", StringComparison.OrdinalIgnoreCase)).ToList())
        {
            start.Environment.Remove(key);
        }

        using Process process = Process.Start(start)!;
        Task<string> error = process.StandardError.ReadToEndAsync();
        Output = process.StandardOutput.ReadToEnd() + error.Result;
        process.WaitForExit();
        ExitCode = process.ExitCode;
    }

    public string Output { get; }
    public int ExitCode { get; }

    public IReadOnlyList<string> Diagnostics => [.. Output.Split('\n')
        .Where(l => l.Contains("DB0001", StringComparison.Ordinal))
        .Select(l => l[l.IndexOf("DB0001", StringComparison.Ordinal)..].Trim())
        .Distinct()];

    void Write(string path, string content)
    {
        string full = Path.Combine(_dir, path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, content);
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_dir, recursive: true);
        }
        catch (IOException)
        {
            // A build server may still hold a file; the temp directory is cleaned up eventually.
        }
    }
}

public class MissingBundleNameAnalyzerTests(RazorBuildFixture build) : IClassFixture<RazorBuildFixture>
{
    [Fact]
    public void TheBuildFails() => Assert.True(build.ExitCode != 0, build.Output);

    [Fact]
    public void AStyleBundleWithoutAName_IsAnError_NamingTheViewAndWhichElement() =>
        Assert.Contains(build.Diagnostics, d => d.StartsWith(
            "DB0001: The 2nd <style-bundle> in /Views/Shared/_Layout.cshtml has no name attribute. " +
            "Set name to a bundle registered with AddStyleBundle.", StringComparison.Ordinal));

    [Fact]
    public void AMisspeltName_IsAnError() =>
        Assert.Contains(build.Diagnostics, d => d.StartsWith(
            "DB0001: The 2nd <script-bundle> in /Views/Shared/_Layout.cshtml has no name attribute. " +
            "Set name to a bundle registered with AddScriptBundle.", StringComparison.Ordinal));

    // Literal and expression names pass, and an element opted out of tag helpers (<!script-bundle>) isn't bound.
    [Fact]
    public void NothingElseIsReported() => Assert.Equal(2, build.Diagnostics.Count);
}
