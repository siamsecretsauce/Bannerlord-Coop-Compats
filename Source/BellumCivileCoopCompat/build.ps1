# Builds the module from source. Needs the .NET SDK (https://dotnet.microsoft.com/download) for its C# compiler; nothing is downloaded.
# Example:
#   .\build.ps1 -GameBin "D:\Steam\steamapps\common\Mount & Blade II Bannerlord\bin\Win64_Shipping_Client" -CoopBin "D:\...\Modules\CoOp\bin\Win64_Shipping_Client"
param(
    [Parameter(Mandatory = $true)][string]$GameBin,
    [Parameter(Mandatory = $true)][string]$CoopBin
)
$ErrorActionPreference = 'Stop'
$name = 'BellumCivile.CoopCompat.Community'

# The C# 5 compiler that comes with Windows is too old for this source, so the one in the .NET SDK is used.
$sdk = & dotnet --list-sdks | Select-Object -Last 1
if ($sdk -notmatch '^(\S+) \[(.+)\]$') { throw 'The .NET SDK was not found.' }
$csc = Join-Path $Matches[2] (Join-Path $Matches[1] 'Roslyn\bincore\csc.dll')
if (-not (Test-Path -LiteralPath $csc)) { throw "Not found: $csc" }

$net = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$framework = 'mscorlib', 'System', 'System.Core', 'netstandard' | ForEach-Object { Join-Path $net "$_.dll" }
$game = 'Library', 'Localization', 'Core', 'ObjectSystem', 'SaveSystem', 'CampaignSystem', 'CampaignSystem.ViewModelCollection', 'ScreenSystem', 'MountAndBlade', 'ModuleManager' |
    ForEach-Object { Join-Path $GameBin "TaleWorlds.$_.dll" }
$coop = 'Common', 'GameInterface', 'LiteNetLib', 'protobuf-net', 'protobuf-net.Core' | ForEach-Object { Join-Path $CoopBin "$_.dll" }
$harmony = Join-Path $CoopBin '0Harmony.dll'
foreach ($file in $framework + $game + $coop + $harmony) { if (-not (Test-Path -LiteralPath $file)) { throw "Not found: $file" } }

$module = Join-Path $PSScriptRoot "build\$name"
$client = Join-Path $module 'bin\Win64_Shipping_Client'
$server = Join-Path $module 'bin\Win64_Shipping_Server'
New-Item -ItemType Directory -Force -Path $client, $server, (Join-Path $module 'Settings') | Out-Null

function Build([string]$source, [string]$output, [string[]]$references) {
    $arguments = @('/nologo', '/noconfig', '/nostdlib', '/target:library', '/optimize+', '/deterministic', '/langversion:latest', "/out:$output")
    foreach ($file in $references) { $arguments += "/reference:$file" }
    Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot "src\$source") -Filter *.cs | ForEach-Object { $arguments += $_.FullName }
    & dotnet $csc $arguments
    if ($LASTEXITCODE -ne 0) { throw "The build of $source failed." }
}
# The loader is what the game reads first, so it may only use the game's own DLLs.
Build 'Loader' (Join-Path $client "$name.dll") ($framework + $game)
$main = Join-Path $client "$name.Core.dll"
Build 'BellumCivileCoopCompat' $main ($framework + $game + $harmony)
Build 'BellumCivileCoopCompat.Net' (Join-Path $client "$name.Net.dll") ($framework + $game + $coop + $main)

Copy-Item -Path (Join-Path $client '*.dll') -Destination $server -Force
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'module\SubModule.xml'), (Join-Path $PSScriptRoot 'module\README.txt') -Destination $module -Force
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'LICENSE') -Destination (Join-Path $module 'LICENSE.txt') -Force
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'module\Settings.txt') -Destination (Join-Path $module 'Settings\README.txt') -Force
Write-Host "Built: $module"
