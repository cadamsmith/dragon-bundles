# Hosts samples/Mvc5Site in IIS (integrated pipeline, .NET 4.x) twice, for eng/e2e/check.mjs:
#   http://localhost:8080/            the site at a root
#   http://localhost:8081/legacyapp/  the site as an application under a virtual directory
# Installs IIS if needed. Windows (Server) only; meant for CI. Build the solution in Release first.
# Run it with Windows PowerShell 5.1 (powershell.exe): pwsh 7 has no IIS: drive.
param(
    [string]$Source = (Join-Path $PSScriptRoot '..\..\samples\Mvc5Site')
)

$ErrorActionPreference = 'Stop'

if (-not (Get-WindowsFeature -Name Web-Asp-Net45).Installed) {
    Write-Host 'Installing IIS with ASP.NET 4.x...'
    Install-WindowsFeature -Name Web-Server, Web-Asp-Net45 | Out-Null
}
Import-Module WebAdministration

# Copy the site (without obj/) to a folder IIS can read.
$site = 'C:\dragon-e2e\site'
$empty = 'C:\dragon-e2e\empty'
Remove-Item 'C:\dragon-e2e' -Recurse -Force -ErrorAction SilentlyContinue
New-Item -ItemType Directory -Path $site, $empty | Out-Null
Copy-Item (Join-Path (Resolve-Path $Source) '*') $site -Recurse -Exclude 'obj'
Remove-Item (Join-Path $site 'obj') -Recurse -Force -ErrorAction SilentlyContinue
& icacls 'C:\dragon-e2e' /grant 'IIS_IUSRS:(OI)(CI)RX' /T /Q | Out-Null

if (-not (Test-Path IIS:\AppPools\dragon)) { New-WebAppPool -Name dragon | Out-Null }
Set-ItemProperty IIS:\AppPools\dragon -Name managedRuntimeVersion -Value 'v4.0'
Set-ItemProperty IIS:\AppPools\dragon -Name managedPipelineMode -Value 'Integrated'

# Site 1: the app at the root.
New-Website -Name dragon-root -Port 8080 -PhysicalPath $site -ApplicationPool dragon -Force | Out-Null

# Site 2: an empty root with the app at /legacyapp, so the app inherits no other Web.config.
New-Website -Name dragon-vdir -Port 8081 -PhysicalPath $empty -ApplicationPool dragon -Force | Out-Null
New-WebApplication -Site dragon-vdir -Name legacyapp -PhysicalPath $site -ApplicationPool dragon -Force | Out-Null

foreach ($url in 'http://localhost:8080/', 'http://localhost:8081/legacyapp/') {
    $ok = $false
    for ($i = 0; $i -lt 60 -and -not $ok; $i++) {
        try {
            $response = Invoke-WebRequest -Uri $url -UseBasicParsing -TimeoutSec 30
            $ok = $response.StatusCode -eq 200
        }
        catch {
            $body = $_.ErrorDetails.Message
            Start-Sleep -Seconds 2
        }
    }
    if (-not $ok) {
        Write-Host $body
        throw "IIS did not serve $url"
    }
    Write-Host "IIS is serving $url"
}
