# Runs the tests on Linux. Set GAME_BIN, COOP_BIN, CLEAVE_BIN and HARMONY_BIN first, see README.md, and have the built module in build/.
set -e
cd "$(dirname "$0")"; W=$(dirname "$PWD"); T=/tmp/dismemberment-run
rm -rf $T; mkdir -p $T/cleave/bin/Win64_Shipping_Client; cp -r $W/build/DismembermentCoopCompat $T/
cp "$CLEAVE_BIN"/*.dll $T/cleave/bin/Win64_Shipping_Client/
export MODULE_DLL=$T/DismembermentCoopCompat/bin/Win64_Shipping_Client/DismembermentCoopCompat.dll
export CLEAVE_BIN=$T/cleave/bin/Win64_Shipping_Client
timeout 300 dotnet build Tests.csproj -c Release -nologo -v q -clp:ErrorsOnly
timeout 500 dotnet bin/Release/net10.0/DismembermentCoopCompat.Tests.dll
timeout 300 dotnet build loading/LoadingTests.csproj -c Release -nologo -v q -clp:ErrorsOnly
CLR4=$(ls -d /usr/lib/mono/4.5)
dotnet $(ls -d /usr/lib/dotnet/sdk/*/Roslyn/bincore | head -1)/csc.dll -nologo -noconfig -nostdlib -langversion:5 -r:$CLR4/mscorlib.dll -r:$CLR4/System.dll -r:$CLR4/System.Core.dll -out:$T/LoadingTests.exe loading/LoadingTests.cs
CLIENT=$MODULE_DLL
for mode in "" nomod nocoop server; do
  export MODULE_DLL=$CLIENT; [ "$mode" = server ] && export MODULE_DLL=${CLIENT/_Client/_Server}
  echo "loading on .NET, ${mode:-with both}"; timeout 100 dotnet loading/bin/Release/net10.0/LoadingTests.dll $mode
  echo "loading on Mono, ${mode:-with both}"; timeout 100 mono $T/LoadingTests.exe $mode
done
