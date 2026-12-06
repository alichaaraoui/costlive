<#
.SYNOPSIS
  Builds the CostLive Revit connector and installs it for one Revit version (spec 06 §10).

.DESCRIPTION
  1. dotnet build -c Release of src/CostLive.Connector.Revit (with -p:RevitVersion=<version>)
  2. copies the build output to %AppData%\CostLive\Connector\<version>\
  3. writes %AppData%\Autodesk\Revit\Addins\<version>\CostLive.addin pointing at the copied DLL

  Close Revit first: Revit locks the installed DLLs while it runs.
  Revit 2025/2026 builds net8.0-windows; Revit 2027 builds net10.0-windows.
  -BuildOutput skips step 1 and installs a build made elsewhere (for example on the Mac, for a VM without the SDK).

.EXAMPLE
  powershell -ExecutionPolicy Bypass -File tools\install-connector.ps1 -RevitVersion 2025
.EXAMPLE
  powershell -ExecutionPolicy Bypass -File \\Mac\Home\...\tools\install-connector.ps1 -RevitVersion 2027 -BuildOutput \\Mac\Home\...\artifacts\revit2027
#>
[CmdletBinding()]
param(
    [ValidateSet('2025', '2026', '2027')]
    [string]$RevitVersion = '2025',
    [string]$BuildOutput = ''
)

$ErrorActionPreference = 'Stop'

$repoRoot   = Split-Path -Parent $PSScriptRoot
$project    = Join-Path $repoRoot 'src\CostLive.Connector.Revit\CostLive.Connector.Revit.csproj'
$template   = Join-Path $repoRoot 'src\CostLive.Connector.Revit\CostLive.addin'
$buildOut   = if ($BuildOutput) { $BuildOutput } else { Join-Path $repoRoot "artifacts\connector\$RevitVersion" }
$installDir = Join-Path $env:APPDATA "CostLive\Connector\$RevitVersion"
$addinDir   = Join-Path $env:APPDATA "Autodesk\Revit\Addins\$RevitVersion"
$addinFile  = Join-Path $addinDir 'CostLive.addin'
$dll        = Join-Path $installDir 'CostLive.Connector.Revit.dll'

if (Get-Process -Name 'Revit' -ErrorAction SilentlyContinue) {
    throw 'Revit is running. Close it before installing (it locks the add-in DLLs).'
}

if ($BuildOutput) {
    Write-Host "Using the build in $buildOut"
} else {
    Write-Host "Building connector for Revit $RevitVersion (Release)..."
    & dotnet build $project -c Release "-p:RevitVersion=$RevitVersion" -o $buildOut
    if ($LASTEXITCODE -ne 0) { throw "dotnet build failed with exit code $LASTEXITCODE" }
}

Write-Host "Copying to $installDir"
if (Test-Path $installDir) { Remove-Item -Recurse -Force $installDir }
New-Item -ItemType Directory -Force -Path $installDir | Out-Null
Copy-Item -Path (Join-Path $buildOut '*') -Destination $installDir -Recurse -Force

if (-not (Test-Path $dll)) { throw "Build output is missing $dll" }

Write-Host "Writing $addinFile"
New-Item -ItemType Directory -Force -Path $addinDir | Out-Null
[xml]$manifest = Get-Content -Raw -Path $template
$manifest.RevitAddIns.AddIn.Assembly = [string]$dll
$settings = New-Object System.Xml.XmlWriterSettings
$settings.Indent = $true
$settings.Encoding = New-Object System.Text.UTF8Encoding($false)
$writer = [System.Xml.XmlWriter]::Create($addinFile, $settings)
try { $manifest.Save($writer) } finally { $writer.Dispose() }

Write-Host ''
Write-Host "Installed CostLive connector for Revit $RevitVersion."
Write-Host "  Add-in:   $addinFile"
Write-Host "  Assembly: $dll"
Write-Host "  Config:   $(Join-Path $env:APPDATA 'CostLive\connector.json') (created with defaults on first start)"
Write-Host "  Logs:     $(Join-Path $env:APPDATA 'CostLive\logs')"
