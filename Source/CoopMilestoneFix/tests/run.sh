# Tests the packaged zip. Needs the .NET SDK, Mono and the folders below.
set -e
cd "$(dirname "$0")"; U=$(dirname "$PWD"); N=CoopMilestoneFix; T=$(mktemp -d); trap 'rm -rf "$T"' EXIT
: "${GAME:?folder with the DLLs of the game}" "${COOP_BIN:?folder with the DLLs of Coop}" "${HARMONY_BIN:?folder with a .NET build of 0Harmony.dll, such as the one of the server}"
export COOP_BIN HARMONY_BIN HARMONY_PC=$COOP_BIN; set +e
mkdir -p $T/mod $T/game $T/other; (cd $T/mod && python3 -I -m zipfile -e "${ZIP:-$U/../../Downloads/$N.zip}" .)
export MODULE_DLL=$T/mod/DedicatedServer.$N/bin/Win64_Shipping_Server/$N.dll PC_CHOICES=$T/pc.txt
cp -r "$U/tests" $T/t; ln -s $GAME/TaleWorlds*.dll $T/game/
CSC="dotnet $(ls -d /usr/lib/dotnet/sdk/*/Roslyn/bincore | head -1)/csc.dll -nologo -noconfig -nostdlib $(ls /usr/lib/mono/4.7.2-api/{mscorlib,System,System.Core}.dll /usr/lib/mono/4.7.2-api/Facades/netstandard.dll | sed 's/^/-r:/' | tr '\n' ' ')"
TW=""; for d in Core Library CampaignSystem ObjectSystem Localization; do TW="$TW -r:$GAME/TaleWorlds.$d.dll"; done
cd $T/t
echo "== the players' side (Mono)"
$CSC -langversion:7.3 -nowarn:0618,1701,1702 -out:$T/pc.exe $TW -r:$COOP_BIN/GameInterface.dll -r:$COOP_BIN/0Harmony.dll Campaign.cs pc/Pc.cs
GAME_BIN=$T/game mono $T/pc.exe $PC_CHOICES 40
echo "== the server's side (.NET)"
GAME_BIN=$GAME dotnet run --project Tests.csproj -c Release 2>&1 | grep -vE "warning|agent-proxy|^\[CoopM|^   at CoopM"
cd loading
$CSC -langversion:5 -out:$T/loading.exe LoadingTests.cs
# A copy of Coop in which the method has another name, as a later version might have. Same length, so the DLL stays valid.
cp $COOP_BIN/{Common,Autofac}.dll $T/other/; LC_ALL=C sed 's/UpdateEducationStage/UpdateEducationStep1/g' $COOP_BIN/GameInterface.dll > $T/other/GameInterface.dll
run() { rm -f $T/mod/DedicatedServer.$N/$N.log; GAME_BIN=$GAME dotnet run --project LoadingTests.csproj -c Release -- $1 2>&1 | grep -E "ok  |FAIL|loading:"; rm -f $T/mod/DedicatedServer.$N/$N.log; HARMONY_BIN=$HARMONY_PC GAME_BIN=$T/game mono $T/loading.exe $1 2>&1 | grep -E "ok  |FAIL|loading:|xception" | sed 's/^/mono /'; }
echo "== loading"; run
echo "== loading, another Coop version"; C=$COOP_BIN; COOP_BIN=$T/other run other-coop; COOP_BIN=$C
echo "== loading, Core DLL missing"; rm $T/mod/DedicatedServer.$N/bin/Win64_Shipping_Server/$N.Core.dll; run missing
