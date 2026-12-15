#!/bin/bash
set -e
cd "$(dirname "$0")"
SDK="$(dirname "$(readlink -f "$(command -v dotnet)")")"
REF=$(ls -d "$SDK"/packs/Microsoft.NETCore.App.Ref/8.*/ref/net8.0 | sort -V | tail -1)
R=""; for f in $REF/*.dll; do R="$R -r:$f"; done
SRC=../MiraesChronicle/Assets/Scripts
mkdir -p out
# 実行中の DLL を上書きせず、ビルド完了後に差し替える。
build=$(mktemp -d out/build.XXXXXX)
trap 'rm -rf "$build"' EXIT
dotnet "$SDK/sdk/$(dotnet --version)"/Roslyn/bincore/csc.dll -nologo -noconfig -nostdlib -target:exe -langversion:9.0 -optimize+ -nowarn:CS1701,CS0168,CS0219 -out:"$build"/Tests.dll $R $(find $SRC/Core $SRC/AI $SRC/Sim -name '*.cs') Tests/*.cs
cat > "$build"/Tests.runtimeconfig.json <<J
{"runtimeOptions":{"tfm":"net8.0","framework":{"name":"Microsoft.NETCore.App","version":"8.0.0"}}}
J
# 基盤テストは独立した Main と expected_ids.txt を持つ。
dotnet "$SDK/sdk/$(dotnet --version)/Roslyn/bincore/csc.dll" -nologo -noconfig -nostdlib -target:exe -langversion:9.0 -optimize+ -out:"$build"/Foundation.dll $R "$SRC"/Core/*.cs ../dev_tests/foundation/Tests/Program.cs
cp "$build"/Tests.runtimeconfig.json "$build"/Foundation.runtimeconfig.json
mv "$build"/* out/
