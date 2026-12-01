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

& $compiler -v /Mvc5Site -p $site -errorstack $Output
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
