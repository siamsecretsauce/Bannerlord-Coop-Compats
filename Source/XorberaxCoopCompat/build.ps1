# Builds the module from source with the C# compiler that comes with Windows. Nothing is downloaded.
# Example: .\build.ps1 -GameBin "D:\Steam\steamapps\common\Mount & Blade II Bannerlord\bin\Win64_Shipping_Client" -CoopBin "D:\...\Coop\bin\Win64_Shipping_Client"
param(
    [Parameter(Mandatory = $true)][string]$GameBin,
    [Parameter(Mandatory = $true)][string]$CoopBin
)
$ErrorActionPreference = 'Stop'
$net = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$name = 'XorberaxCoopCompat'
$needed = @(
    (Join-Path $net 'csc.exe'), (Join-Path $net 'netstandard.dll'),
    (Join-Path $GameBin 'TaleWorlds.Core.dll'),
    (Join-Path $GameBin 'TaleWorlds.Library.dll'),
    (Join-Path $GameBin 'TaleWorlds.MountAndBlade.dll'),
    (Join-Path $GameBin 'TaleWorlds.CampaignSystem.dll'),
    (Join-Path $GameBin 'TaleWorlds.ObjectSystem.dll'),
    (Join-Path $GameBin 'TaleWorlds.Localization.dll'),
    (Join-Path $CoopBin '0Harmony.dll'),
    (Join-Path $CoopBin 'Common.dll'),
    (Join-Path $CoopBin 'GameInterface.dll'),
    (Join-Path $CoopBin 'LiteNetLib.dll'),
    (Join-Path $CoopBin 'protobuf-net.Core.dll'),
    (Join-Path $CoopBin 'Autofac.dll')
)
foreach ($file in $needed) { if (-not (Test-Path -LiteralPath $file)) { throw "Not found: $file" } }

$module = Join-Path $PSScriptRoot "build\$name"
$client = Join-Path $module 'bin\Win64_Shipping_Client'
$server = Join-Path $module 'bin\Win64_Shipping_Server'
New-Item -ItemType Directory -Force -Path $client, $server | Out-Null
$dll = Join-Path $client "$name.dll"

$core = Join-Path $client "$name.Core.dll"

# The loader is what the game reads first, so it may only use the game's own DLLs. The rest also uses Coop's.
function Build($output, $sources, $references) {
    $arguments = @('/nologo', '/target:library', '/optimize+', "/out:$output")
    foreach ($file in $references) { $arguments += "/reference:$file" }
    $arguments += (Join-Path $PSScriptRoot $sources)
    & $needed[0] $arguments
    if ($LASTEXITCODE -ne 0) { throw "Building $output failed." }
}
Build $dll 'src\Loader\*.cs' $needed[1..7]
Build $core 'src\Core\*.cs' ($needed[1..($needed.Count - 1)] + $dll)

Copy-Item -LiteralPath $dll, $core -Destination $server -Force
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'module\SubModule.xml') -Destination $module -Force
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'module\README.txt') -Destination $module -Force
Write-Host "Built: $module"
