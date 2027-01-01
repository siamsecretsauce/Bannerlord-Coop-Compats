# Builds the module from source with the C# compiler that comes with Windows. Nothing is downloaded.
# Example: .\build.ps1 -GameBin "D:\...\Mount & Blade II Bannerlord\bin\Win64_Shipping_Client" -CoopBin "D:\...\Coop\bin\Win64_Shipping_Client" -McmBin "D:\...\Bannerlord.MBOptionScreen\bin\Win64_Shipping_Client"
param(
    [Parameter(Mandatory = $true)][string]$GameBin,
    [Parameter(Mandatory = $true)][string]$CoopBin,
    [Parameter(Mandatory = $true)][string]$McmBin
)
$ErrorActionPreference = 'Stop'
$net = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$csc = Join-Path $net 'csc.exe'
$standard = Join-Path $net 'netstandard.dll'
$main = @($standard, (Join-Path $CoopBin '0Harmony.dll'))
foreach ($name in 'Core', 'Library', 'MountAndBlade', 'ModuleManager', 'CampaignSystem', 'ObjectSystem') { $main += Join-Path $GameBin "TaleWorlds.$name.dll" }
$settings = @($standard, (Join-Path $McmBin 'MCMv5.dll'))
foreach ($file in @($csc) + $main + $settings) { if (-not (Test-Path -LiteralPath $file)) { throw "Not found: $file" } }

$module = Join-Path $PSScriptRoot 'build\DedicatedServer.ServerModRunner'
$bin = Join-Path $module 'bin\Win64_Shipping_Server'
New-Item -ItemType Directory -Force -Path $bin | Out-Null

function Build($output, $sources, $references) {
    $arguments = @('/nologo', '/target:library', '/optimize+', "/out:$(Join-Path $bin $output)")
    foreach ($file in $references) { $arguments += "/reference:$file" }
    $arguments += (Join-Path $PSScriptRoot $sources)
    & $csc $arguments
    if ($LASTEXITCODE -ne 0) { throw "Building $output failed." }
}
Build 'CoopServerModRunner.dll' 'src\*.cs' $main
Build 'CoopServerModRunner.Settings.dll' 'settings\*.cs' $settings

Copy-Item -Path (Join-Path $PSScriptRoot 'module\*') -Destination $module -Recurse -Force
Write-Host "Built: $module"
