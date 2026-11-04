<#
.SYNOPSIS
  Per-user installer for the CostLive Revit connector (spec 06 §13). No admin rights needed.

.DESCRIPTION
  Run from the extracted release zip (CostLive-Connector-<version>\). For each Revit version in the package
  (2025, 2026) that is installed on this computer (or every packaged version with -AllVersions):
    1. copies <version>\* to %AppData%\CostLive\Connector\<version>\  (replacing an older install)
    2. writes %AppData%\Autodesk\Revit\Addins\<version>\CostLive.addin pointing at that copy
  Optionally writes %AppData%\CostLive\connector.json with the server and project (only if it doesn't exist,
  unless -Configure is given).

  Close Revit first: it locks the add-in DLLs while it runs.

.EXAMPLE
  powershell -ExecutionPolicy Bypass -File .\Install-CostLive.ps1
.EXAMPLE
  powershell -ExecutionPolicy Bypass -File .\Install-CostLive.ps1 -ServerUrl https://costlive.example.com -ProjectId 0193... -Configure
#>
[CmdletBinding()]
param(
    [string[]]$RevitVersion,
    [switch]$AllVersions,
    [string]$ServerUrl,
    [string]$DashboardUrl,
    [string]$ProjectId,
    [switch]$Configure
)

$ErrorActionPreference = 'Stop'

$package   = $PSScriptRoot
$template  = Join-Path $package 'CostLive.addin'
$appData   = [Environment]::GetFolderPath('ApplicationData')
$configDir = Join-Path $appData 'CostLive'
$version   = (Get-Content -Raw -Path (Join-Path $package 'VERSION')).Trim()

if (Get-Process -Name 'Revit' -ErrorAction SilentlyContinue) {
    throw 'Revit is running. Close it before installing (it locks the add-in DLLs).'
}
if (-not (Test-Path $template)) { throw "Package is incomplete: $template is missing." }

$packaged = Get-ChildItem -Path $package -Directory | Where-Object { $_.Name -match '^\d{4}$' } | ForEach-Object { $_.Name }
if ($RevitVersion) { $targets = $RevitVersion | Where-Object { $packaged -contains $_ } }
else { $targets = $packaged }

function Test-RevitInstalled([string]$v) {
    $dirs = @(
        (Join-Path $env:ProgramFiles "Autodesk\Revit $v"),
        (Join-Path $env:ProgramData "Autodesk\Revit\Addins\$v")
    )
    return [bool]($dirs | Where-Object { Test-Path $_ })
}

$installed = @()
foreach ($v in $targets) {
    if (-not $AllVersions -and -not $RevitVersion -and -not (Test-RevitInstalled $v)) {
        Write-Host "Revit $v not found; skipping (use -AllVersions to install anyway)."
        continue
    }

    $source     = Join-Path $package $v
    $installDir = Join-Path $configDir "Connector\$v"
    $addinDir   = Join-Path $appData "Autodesk\Revit\Addins\$v"
    $addinFile  = Join-Path $addinDir 'CostLive.addin'
    $dll        = Join-Path $installDir 'CostLive.Connector.Revit.dll'

    Write-Host "Installing CostLive connector $version for Revit $v"
    if (Test-Path $installDir) { Remove-Item -Recurse -Force $installDir }
    New-Item -ItemType Directory -Force -Path $installDir | Out-Null
    Copy-Item -Path (Join-Path $source '*') -Destination $installDir -Recurse -Force
    if (-not (Test-Path $dll)) { throw "Package is missing $v\CostLive.Connector.Revit.dll" }

    # Files from a zip downloaded by a browser carry the internet zone mark; Revit refuses to load those.
    Get-ChildItem -Path $installDir -Recurse -File | Unblock-File

    New-Item -ItemType Directory -Force -Path $addinDir | Out-Null
    [xml]$manifest = Get-Content -Raw -Path $template
    $manifest.RevitAddIns.AddIn.Assembly = $dll
    $settings = New-Object System.Xml.XmlWriterSettings
    $settings.Indent = $true
    $settings.Encoding = New-Object System.Text.UTF8Encoding($false)
    $writer = [System.Xml.XmlWriter]::Create($addinFile, $settings)
    try { $manifest.Save($writer) } finally { $writer.Dispose() }
    $installed += $v
}

if ($installed.Count -eq 0) {
    Write-Warning 'Nothing installed: no packaged Revit version is installed on this computer.'
    exit 1
}

# connector.json (spec 06 §8): only the keys given; the add-in fills the rest with defaults.
$configFile = Join-Path $configDir 'connector.json'
if ($ServerUrl -or $DashboardUrl -or $ProjectId) {
    if ((Test-Path $configFile) -and -not $Configure) {
        Write-Host "Kept existing $configFile (pass -Configure to overwrite it)."
    } else {
        $existing = @{}
        if (Test-Path $configFile) {
            (Get-Content -Raw $configFile | ConvertFrom-Json).PSObject.Properties | ForEach-Object { $existing[$_.Name] = $_.Value }
        }
        if ($ServerUrl)    { $existing['serverUrl'] = $ServerUrl }
        if ($DashboardUrl) { $existing['dashboardUrl'] = $DashboardUrl } elseif ($ServerUrl -and -not $existing['dashboardUrl']) { $existing['dashboardUrl'] = $ServerUrl }
        if ($ProjectId)    { $existing['projectId'] = $ProjectId }
        New-Item -ItemType Directory -Force -Path $configDir | Out-Null
        ($existing | ConvertTo-Json) | Set-Content -Path $configFile -Encoding UTF8
        Write-Host "Wrote $configFile"
    }
}

Write-Host ''
Write-Host "CostLive connector $version installed for Revit $($installed -join ', '). Start Revit and open the CostLive tab."
Write-Host "  Logs: $(Join-Path $configDir 'logs')"
Write-Host "  Uninstall: powershell -ExecutionPolicy Bypass -File `"$(Join-Path $package 'Uninstall-CostLive.ps1')`""
