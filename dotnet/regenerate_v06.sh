#!/bin/bash
# 比較用の全試合を再生成。既存の baseline は変更しない。
set -eu
cd "$(dirname "$0")"
bash build_tests.sh
dotnet out/Tests.dll --generate-v06 out/baseline_v06.csv
