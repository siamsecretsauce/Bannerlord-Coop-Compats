# Builds the module from source with the C# compiler that comes with Windows. Nothing is downloaded.
# Example: .\build.ps1 -GameBin "D:\Steam\steamapps\common\Mount & Blade II Bannerlord\bin\Win64_Shipping_Client" -CoopBin "D:\...\Coop\bin\Win64_Shipping_Client"
param(
    [Parameter(Mandatory = $true)][string]$GameBin,
    [Parameter(Mandatory = $true)][string]$CoopBin
)
$ErrorActionPreference = 'Stop'
$net = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$name = 'CoopBannerColourFix'
$needed = @(
    (Join-Path $net 'csc.exe'), (Join-Path $net 'netstandard.dll'),
    (Join-Path $GameBin 'TaleWorlds.Core.dll'), (Join-Path $GameBin 'TaleWorlds.MountAndBlade.dll'),
    (Join-Path $GameBin 'TaleWorlds.CampaignSystem.dll'), (Join-Path $GameBin 'TaleWorlds.Library.dll'), (Join-Path $GameBin 'TaleWorlds.ObjectSystem.dll'),
    (Join-Path $CoopBin '0Harmony.dll')
)
foreach ($file in $needed) { if (-not (Test-Path -LiteralPath $file)) { throw "Not found: $file" } }

$module = Join-Path $PSScriptRoot "build\$name"
$client = Join-Path $module 'bin\Win64_Shipping_Client'
$server = Join-Path $module 'bin\Win64_Shipping_Server'
New-Item -ItemType Directory -Force -Path $client, $server | Out-Null
$dll = Join-Path $client "$name.dll"

$arguments = @('/nologo', '/target:library', '/optimize+', "/out:$dll")
foreach ($file in $needed[1..7]) { $arguments += "/reference:$file" }
$arguments += (Join-Path $PSScriptRoot 'src\*.cs')
& $needed[0] $arguments
if ($LASTEXITCODE -ne 0) { throw 'The build failed.' }

Copy-Item -LiteralPath $dll -Destination $server -Force
Copy-Item -Path (Join-Path $PSScriptRoot 'module\*') -Destination $module -Recurse -Force
Write-Host "Built: $module"
