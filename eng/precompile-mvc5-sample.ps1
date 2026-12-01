# Precompiles every view of samples/Mvc5Site with aspnet_compiler, the same compiler MvcBuildViews uses.
# Fails if any view does not compile against the net48 public API. Windows only.
# Build the solution first (dotnet build) so samples/Mvc5Site/bin is populated.
param(
    [string]$Output = (Join-Path ([System.IO.Path]::GetTempPath()) 'dragon-bundles-precompiled')
)

$ErrorActionPreference = 'Stop'
$site = Resolve-Path (Join-Path $PSScriptRoot '..\samples\Mvc5Site')
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\aspnet_compiler.exe'

if (-not (Test-Path (Join-Path $site 'bin\DragonBundles.dll'))) {
    throw "samples/Mvc5Site/bin is empty: run 'dotnet build' first."
}

if (Test-Path $Output) { Remove-Item $Output -Recurse -Force }

# Work on a copy, so the repo's Web.config is never rewritten.
$work = Join-Path ([System.IO.Path]::GetTempPath()) 'dragon-bundles-site'
if (Test-Path $work) { Remove-Item $work -Recurse -Force }
Copy-Item $site $work -Recurse
Remove-Item (Join-Path $work 'obj') -Recurse -Force -ErrorAction SilentlyContinue

# Point the System.Web.Mvc binding redirect at the version actually in bin, as NuGet would in a real app.
# The sample is built against more than one MVC version (MvcVersion), and the library against its floor.
$mvc = [System.Reflection.AssemblyName]::GetAssemblyName((Join-Path $work 'bin\System.Web.Mvc.dll')).Version.ToString()
$config = Join-Path $work 'Web.config'
[xml]$xml = Get-Content $config
$ns = @{ b = 'urn:schemas-microsoft-com:asm.v1' }
$redirect = Select-Xml -Xml $xml -Namespace $ns -XPath "//b:dependentAssembly[b:assemblyIdentity/@name='System.Web.Mvc']/b:bindingRedirect"
$redirect.Node.newVersion = $mvc
$xml.Save($config)
Write-Host "System.Web.Mvc in bin: $mvc"

& $compiler -v /Mvc5Site -p $work -errorstack $Output
if ($LASTEXITCODE -ne 0) {
    throw "aspnet_compiler failed with exit code $LASTEXITCODE"
}

# aspnet_compiler succeeds silently if it never picked up the Razor build provider; make sure the view was
# actually compiled (each compiled page leaves a <page>.<hash>.compiled marker in bin).
$compiled = Get-ChildItem (Join-Path $Output 'bin') -Filter 'index.cshtml.*.compiled'
if (-not $compiled) {
    throw "Views/Home/Index.cshtml was not compiled: no index.cshtml.*.compiled in $Output\bin"
}

Write-Host "Precompiled samples/Mvc5Site into $Output ($($compiled.Count) view marker(s) found)"
