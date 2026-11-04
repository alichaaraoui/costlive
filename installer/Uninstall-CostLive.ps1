<#
.SYNOPSIS
  Removes the per-user CostLive connector for every Revit version (spec 06 §13).
  Keeps %AppData%\CostLive\connector.json and logs unless -RemoveSettings is given.
#>
[CmdletBinding()]
param([switch]$RemoveSettings)

$ErrorActionPreference = 'Stop'
$appData   = [Environment]::GetFolderPath('ApplicationData')
$configDir = Join-Path $appData 'CostLive'

if (Get-Process -Name 'Revit' -ErrorAction SilentlyContinue) {
    throw 'Revit is running. Close it before uninstalling.'
}

Get-ChildItem -Path (Join-Path $appData 'Autodesk\Revit\Addins') -Directory -ErrorAction SilentlyContinue | ForEach-Object {
    $addin = Join-Path $_.FullName 'CostLive.addin'
    if (Test-Path $addin) {
        Remove-Item -Force $addin
        Write-Host "Removed $addin"
    }
}

$connectorDir = Join-Path $configDir 'Connector'
if (Test-Path $connectorDir) {
    Remove-Item -Recurse -Force $connectorDir
    Write-Host "Removed $connectorDir"
}

if ($RemoveSettings -and (Test-Path $configDir)) {
    Remove-Item -Recurse -Force $configDir
    Write-Host "Removed $configDir"
}

Write-Host 'CostLive connector uninstalled.'
