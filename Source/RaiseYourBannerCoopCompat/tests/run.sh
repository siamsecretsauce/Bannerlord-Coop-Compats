# Runs all tests on Linux against the packaged zip. README.md has the variables for other machines.
set -e
cd "$(dirname "$0")"; W=$(dirname "$PWD"); N=RaiseYourBannerCoopCompat
: "${GAME_BIN:?}" "${SANDBOX_BIN:?}" "${COOP_BIN:?}" "${RYB_MODULE:?}" "${HARMONY_BIN:?}" "${REFS:?}"; export GAME_BIN SANDBOX_BIN COOP_BIN RYB_MODULE HARMONY_BIN
RUN=${RUN:-$(mktemp -d)}; trap 'rm -rf "$RUN"' EXIT
mkdir -p "$RUN/game"; (cd "$RUN/game" && python3 -I -m zipfile -e "${ZIP:-$W/../../Downloads/$N.zip}" .)
CLIENT=$RUN/game/$N/bin/Win64_Shipping_Client/$N.dll; export MODULE_DLL=$CLIENT STUBS=$RUN/stubs
timeout 300 dotnet build Tests.csproj -c Release -nologo -v q -clp:ErrorsOnly
failed=0
timeout 580 dotnet bin/Release/net10.0/$N.Tests.dll || failed=1

ROSLYN="dotnet $(ls -d /usr/lib/dotnet/sdk/*/Roslyn/bincore | head -1)/csc.dll -nologo -noconfig -nostdlib -langversion:5"
LIB="-target:library -r:$REFS/netstandard.dll -r:$REFS/mscorlib.dll -r:$GAME_BIN/TaleWorlds.MountAndBlade.dll -r:$GAME_BIN/TaleWorlds.Core.dll -r:$GAME_BIN/TaleWorlds.DotNet.dll"
mkdir -p $STUBS/oldmod $STUBS/oldcoop $STUBS/nomark
$ROSLYN $LIB "-out:$STUBS/oldmod/Raise your Banner.dll" loading/stubs/OldMod.cs
$ROSLYN $LIB -out:$STUBS/oldcoop/GameInterface.dll loading/stubs/OldCoop.cs
$ROSLYN $LIB -out:$STUBS/nomark/GameInterface.dll loading/stubs/NoMark.cs
$ROSLYN $LIB -out:$STUBS/nomark/Missions.dll loading/stubs/CoopBehavior.cs
timeout 300 dotnet build loading/LoadingTests.csproj -c Release -nologo -v q -clp:ErrorsOnly
CLR4=$(ls -d /usr/lib/mono/4.5)
$ROSLYN -r:$CLR4/mscorlib.dll -r:$CLR4/System.dll -r:$CLR4/System.Core.dll -out:$RUN/LoadingTests.exe loading/LoadingTests.cs
for mode in "" nomod nocoop server nocore oldmod oldcoop nomark; do
  export MODULE_DLL=$CLIENT
  [ "$mode" = server ] && export MODULE_DLL=${CLIENT/_Client/_Server}
  if [ "$mode" = nocore ]; then mkdir -p $RUN/nocore/$N/bin/Win64_Shipping_Client; cp $CLIENT $RUN/nocore/$N/bin/Win64_Shipping_Client/; export MODULE_DLL=$RUN/nocore/$N/bin/Win64_Shipping_Client/$N.dll; fi
  echo "loading on .NET, ${mode:-with both}"; timeout 100 dotnet loading/bin/Release/net10.0/LoadingTests.dll $mode || failed=1
  echo "loading on Mono, ${mode:-with both}"; timeout 100 mono $RUN/LoadingTests.exe $mode || failed=1
done
[ $failed = 0 ] && echo "EVERYTHING PASSED" || { echo "SOMETHING FAILED"; exit 1; }
