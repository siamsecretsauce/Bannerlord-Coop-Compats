#!/bin/bash
# Stages the modules as on a PC and as on a server, then runs every test, each also without the module.
set -e
# Set these first: GAME_BIN and SERVER_BIN (the game's and the server's DLLs), COOP_BIN, HARMONY, NET_REFS (netstandard.dll, mscorlib.dll),
# COMBAT_MODS (folder with the combat mods) and OTHER_MODS (folder with the other modules).
W=$(cd "$(dirname "$0")/.." && pwd); G=$GAME_BIN; X=$COMBAT_MODS; P=$OTHER_MODS
S=/tmp/animations-stage; rm -rf $S; mkdir -p $S
export BUILD=$W/build
MCM=$P/Bannerlord.MBOptionScreen/bin/Win64_Shipping_Client; UIX=$P/Bannerlord.UIExtenderEx/bin/Win64_Shipping_Client
CSC="dotnet $(ls -d /usr/lib/dotnet/sdk/*/Roslyn/bincore | head -1)/csc.dll -nologo -noconfig -nostdlib -target:library -langversion:5"
mkdir -p $S/stub; $CSC -r:$NET_REFS/netstandard.dll -r:$NET_REFS/mscorlib.dll -r:$GAME_BIN/TaleWorlds.MountAndBlade.dll -r:$GAME_BIN/TaleWorlds.Core.dll -r:$GAME_BIN/TaleWorlds.Library.dll -r:$GAME_BIN/TaleWorlds.DotNet.dll -r:$GAME_BIN/TaleWorlds.Engine.dll -out:$S/stub/TaleWorlds.MountAndBlade.View.dll $W/tests/viewstub/View.cs
for side in pc/Win64_Shipping_Client server/Win64_Shipping_Server; do
  root=$S/${side%%/*}/Modules; bin=${side##*/}
  mkdir -p $root/CombatAnimationsCoopCompat/bin/$bin; cp $W/build/*.dll $root/CombatAnimationsCoopCompat/bin/$bin/; cp -r $W/module/. $root/CombatAnimationsCoopCompat/
  for m in ArtemCore ArtemsCinematicCombat CombatAnimationOverhaul CleaveDismemberment; do
    mkdir -p $root/$m/bin/$bin; cp $X/$m/bin/Win64_Shipping_Client/*.dll $root/$m/bin/$bin/; [ -d $X/$m/ModuleData ] && cp -r $X/$m/ModuleData $root/$m/; done
  mkdir -p $root/RealisticCombatAdjustments; cp -r "$P/Realistic Combat Adjustments/ModuleData" $root/RealisticCombatAdjustments/
done
python3 -I $W/tests/stage.py $S/server/Modules
cd $S; cp -r $W/tests src; cd src; rm -rf loading bin obj; timeout 300 dotnet build Tests.csproj -v q -nologo -o $S/out 2>&1 | grep -E "error" | sort -u | head -20 || true
F() { echo "$S/$1/Modules/CombatAnimationsCoopCompat/bin/$2:$(dirname $HARMONY):$GAME_BIN:$SERVER_BIN:$COOP_BIN:$MCM:$UIX:$S/$1/Modules/ArtemCore/bin/$2:$S/$1/Modules/ArtemsCinematicCombat/bin/$2:$S/$1/Modules/CombatAnimationOverhaul/bin/$2:$S/stub"; }
export DOTNET_TieredCompilation=0 SERVER_MODULES=$S/server/Modules
bad=0
for v in "" unpatched; do
  echo "== server $v"; FOLDERS=$(F server Win64_Shipping_Server) timeout 120 dotnet $S/out/CombatAnimationsCoopCompat.Tests.dll server $v || bad=1
  echo "== client $v"; FOLDERS=$(F pc Win64_Shipping_Client) timeout 120 dotnet $S/out/CombatAnimationsCoopCompat.Tests.dll client $v || bad=1
done
cp -r $W/tests/loading $S/loading; cd $S/loading; timeout 200 dotnet build -v q -nologo -o $S/lout 2>&1 | grep -E "error" | sort -u || true
export MODULE_DLL=$S/pc/Modules/CombatAnimationsCoopCompat/bin/Win64_Shipping_Client/CombatAnimationsCoopCompat.dll
echo "== loading, .NET"; timeout 60 dotnet $S/lout/LoadingTests.dll || bad=1
echo "== loading, Mono"; mcs -out:$S/loading.exe LoadingTests.cs && timeout 60 mono $S/loading.exe || bad=1
cd $S/src; echo "== callers"; FOLDERS=$(F pc Win64_Shipping_Client) timeout 200 dotnet $S/out/CombatAnimationsCoopCompat.Tests.dll callers 2>&1 | grep -v "^\[" || bad=1
exit $bad
