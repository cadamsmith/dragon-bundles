# Runs samples/CoreSite on Kestrel (Production) twice, for eng/e2e/check.mjs:
#   http://localhost:5080/          at the root
#   http://localhost:5081/coreapp/  under UsePathBase("/coreapp")
# Build the solution in Release first.
$ErrorActionPreference = 'Stop'
$root = Resolve-Path (Join-Path $PSScriptRoot '..\..\samples\CoreSite')
$dll = Join-Path $root 'bin\Release\net10.0\CoreSite.dll'
$env:ASPNETCORE_ENVIRONMENT = 'Production'

Start-Process dotnet -ArgumentList "`"$dll`" --contentRoot `"$root`" --urls http://localhost:5080" -WorkingDirectory $root
Start-Process dotnet -ArgumentList "`"$dll`" --contentRoot `"$root`" --urls http://localhost:5081 --PathBase=/coreapp" -WorkingDirectory $root

foreach ($url in 'http://localhost:5080/', 'http://localhost:5081/coreapp/') {
    $ok = $false
    for ($i = 0; $i -lt 60 -and -not $ok; $i++) {
        try { $ok = (Invoke-WebRequest -Uri $url -UseBasicParsing -TimeoutSec 10).StatusCode -eq 200 }
        catch { Start-Sleep -Seconds 1 }
    }
    if (-not $ok) { throw "Kestrel did not serve $url" }
    Write-Host "Kestrel is serving $url"
}
