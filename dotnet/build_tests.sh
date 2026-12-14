#!/bin/bash
set -e
REF=/usr/lib/dotnet/packs/Microsoft.NETCore.App.Ref/8.0.34/ref/net8.0
R=""; for f in $REF/*.dll; do R="$R -r:$f"; done
SRC=/home/claude/work/EnergyChargeDuel/Assets/Scripts
mkdir -p out
dotnet /usr/lib/dotnet/sdk/8.0.134/Roslyn/bincore/csc.dll -nologo -noconfig -nostdlib -target:exe -langversion:9.0 -optimize+ -nowarn:CS1701,CS0168,CS0219 -out:out/Tests.dll $R $(find $SRC/Core $SRC/AI $SRC/Sim -name '*.cs') Tests/*.cs
cat > out/Tests.runtimeconfig.json <<J
{"runtimeOptions":{"tfm":"net8.0","framework":{"name":"Microsoft.NETCore.App","version":"8.0.0"}}}
J
