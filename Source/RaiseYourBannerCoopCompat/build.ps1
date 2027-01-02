# Builds the module from source with the C# compiler that comes with Windows. Nothing is downloaded.
# Example: .\build.ps1 -GameBin "D:\Steam\steamapps\common\Mount & Blade II Bannerlord\bin\Win64_Shipping_Client"
param([Parameter(Mandatory = $true)][string]$GameBin)
$ErrorActionPreference = 'Stop'
$net = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$name = 'RaiseYourBannerCoopCompat'
$game = 'Core', 'Library', 'MountAndBlade', 'ObjectSystem', 'DotNet', 'Engine', 'CampaignSystem' | ForEach-Object { Join-Path $GameBin "TaleWorlds.$_.dll" }
$csc = Join-Path $net 'csc.exe'
$standard = Join-Path $net 'netstandard.dll'
foreach ($file in @($csc, $standard) + $game) { if (-not (Test-Path -LiteralPath $file)) { throw "Not found: $file" } }

$module = Join-Path $PSScriptRoot "build\$name"
$client = Join-Path $module 'bin\Win64_Shipping_Client'
$server = Join-Path $module 'bin\Win64_Shipping_Server'
New-Item -ItemType Directory -Force -Path $client, $server | Out-Null
$dll = Join-Path $client "$name.dll"
$core = Join-Path $client "$name.Core.dll"

# The loader is what the game reads first. Neither part needs Coop's or the mod's DLLs to build: both are found by name in the game.
function Build($output, $sources, $references) {
    $arguments = @('/nologo', '/target:library', '/optimize+', "/out:$output")
    foreach ($file in $references) { $arguments += "/reference:$file" }
    $arguments += (Join-Path $PSScriptRoot $sources)
    & $csc $arguments
    if ($LASTEXITCODE -ne 0) { throw "Building $output failed." }
}
Build $dll 'src\Loader\*.cs' (@($standard) + $game)
Build $core 'src\Core\*.cs' (@($standard) + $game + $dll)

Copy-Item -LiteralPath $dll, $core -Destination $server -Force
Copy-Item -Path (Join-Path $PSScriptRoot 'module\*') -Destination $module -Recurse -Force
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'LICENSE') -Destination $module -Force
Write-Host "Built: $module"
