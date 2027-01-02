# Runs every test group, each in a process of its own. Needs the .NET 10 SDK, the built module and your own copies of the mods.
# Example: .\run-tests.ps1 -GameBin "...\bin\Win64_Shipping_Client" -Modules "...\Mount & Blade II Bannerlord\Modules" -CoopBin "...\Modules\CoOp\bin\Win64_Shipping_Client" -HarmonyBin "<server>\engine\bin\Win64_Shipping_Server"
# HarmonyBin: a folder with a 0Harmony.dll built for .NET 6 or later, such as the dedicated server's. BellumModule, McmBin and UixBin are
# only needed when those modules are not in Modules under their usual names.
param(
    [Parameter(Mandatory = $true)][string]$GameBin,
    [Parameter(Mandatory = $true)][string]$Modules,
    [Parameter(Mandatory = $true)][string]$CoopBin,
    [Parameter(Mandatory = $true)][string]$HarmonyBin,
    [string]$BellumModule = (Join-Path $Modules 'BellumCivile'),
    [string]$McmBin = (Join-Path $Modules 'Bannerlord.MBOptionScreen\bin\Win64_Shipping_Client'),
    [string]$UixBin = (Join-Path $Modules 'Bannerlord.UIExtenderEx\bin\Win64_Shipping_Client'),
    [string]$ButterLibBin = (Join-Path $Modules 'Bannerlord.ButterLib\bin\Win64_Shipping_Client')
)
$env:GAME_BIN = $GameBin; $env:COOP_BIN = $CoopBin; $env:HARMONY_BIN = $HarmonyBin; $env:BELLUM_MODULE = $BellumModule; $env:MCM_BIN = $McmBin; $env:UIX_BIN = $UixBin; $env:BUTTERLIB_BIN = $ButterLibBin
$env:SANDBOX_BIN = Join-Path $Modules 'SandBox\bin\Win64_Shipping_Client'
$env:MODULE = Join-Path $PSScriptRoot 'build\BellumCivile.CoopCompat.Community'
Push-Location (Join-Path $PSScriptRoot 'tests')
try {
    dotnet build -c Release
    if ($LASTEXITCODE -ne 0) { throw 'The tests could not be built.' }
    foreach ($group in 'server', 'server-without-screens', 'server-older-mcm', 'server-has-bellum', 'server-other-version', 'server-lost-bellum', 'server-session', 'twice', 'pc', 'network', 'logic', 'save', 'save-without-bellum', 'save-before-bellum') {
        dotnet run -c Release --no-build -- $group | Select-String -NotMatch '^\[BellumCoopCompat\]'
    }
}
finally { Pop-Location }
