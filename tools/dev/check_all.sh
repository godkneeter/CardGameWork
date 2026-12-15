#!/bin/bash
# D3 check_all.sh — 確認を 6 段まとめて回す（PROPOSAL_v0.7 §9.5）。各段の OK/NG を出し、1 つでも NG なら exit 1。
#   1. Core・AI・Sim を netstandard2.1 だけでコンパイル（エラー 0・警告 0）
#   2. Unity 6 の参照で Core・AI・Sim・View（エディタ版とプレイヤー版）・Editor をコンパイル（エラー 0・警告 0）
#   3. dotnet の単体テスト（と tools/dev の gen_credits.py --check・test_sync.sh、docs/cards.csv が最新か: PROPOSAL_v0.7b §9.3）
#   4. シミュレーション（v06 回帰: 凍結した旧 4 種×4×400 と極端・ランダム。v08: プリセット 16 種×16×100 と極端・ランダム）
#   4b. PROPOSAL_v0.8 §9.4 の合否（使用数 0 やプリセット外のカード・総合勝率 35〜65%・ペア45〜55%・単色47〜53%・先攻48〜52% の帯外 は NG。80% 超の相性などは注意として表示）
#   5. baseline の照合を 2 本（PROPOSAL_v0.8 §9.4）
#      5a. v06 回帰: dotnet/baseline_v06.csv の sim・extreme の行と 1 行も違わない（random の行は v0.8 のカードで変わるので除く）
#      5b. v08: dotnet/baseline_v08.csv と 1 行も違わない
#   6. 資料の古さの検出（警告。NG にはしない）
# 使い方: bash tools/dev/check_all.sh   （コンテナ専用。Unity 6 の DLL は /home/claude/harness/refs6/）
HERE="$(cd "$(dirname "$0")" && pwd)"
ROOT="$(cd "$HERE/../.." && pwd)"
SRC="$ROOT/EnergyChargeDuel/Assets/Scripts"
EDITOR="$ROOT/EnergyChargeDuel/Assets/Editor"
SDK="$(dirname "$(readlink -f "$(command -v dotnet)")")"
CSC="dotnet $SDK/sdk/$(dotnet --version)/Roslyn/bincore/csc.dll"
NS=$SDK/packs/NETStandard.Library.Ref/2.1.0/ref/netstandard2.1/netstandard.dll
U6=/home/claude/harness/check_unity6.sh
TMP="$(mktemp -d /tmp/check_all.XXXXXX)"
trap 'rm -rf "$TMP"' EXIT
export PYTHONDONTWRITEBYTECODE=1
declare -a NAMES RESULTS
NGCOUNT=0
result() { NAMES+=("$1"); RESULTS+=("$2"); [ "$2" = "NG" ] && NGCOUNT=$((NGCOUNT+1)); echo "[$2] $1"; }
# コンパイラの出力にエラーか警告が 1 行でもあれば NG
clean() { local log=$1; ! grep -qE "(error|warning) [A-Z]+[0-9]+" "$log"; }
show() { grep -E "(error|warning) [A-Z]+[0-9]+" "$1" | head -10 | sed 's/^/    /'; }

echo "== 1. netstandard2.1 だけでコンパイル（Core → AI → Sim）"
ok=1
$CSC -nologo -noconfig -nostdlib -target:library -langversion:9.0 -warn:4 -r:"$NS" -out:"$TMP/ns_Core.dll" $(find "$SRC/Core" -name '*.cs') > "$TMP/ns1.log" 2>&1 || ok=0
$CSC -nologo -noconfig -nostdlib -target:library -langversion:9.0 -warn:4 -r:"$NS" -r:"$TMP/ns_Core.dll" -out:"$TMP/ns_AI.dll" $(find "$SRC/AI" -name '*.cs') >> "$TMP/ns1.log" 2>&1 || ok=0
$CSC -nologo -noconfig -nostdlib -target:library -langversion:9.0 -warn:4 -r:"$NS" -r:"$TMP/ns_Core.dll" -r:"$TMP/ns_AI.dll" -out:"$TMP/ns_Sim.dll" $(find "$SRC/Sim" -name '*.cs') >> "$TMP/ns1.log" 2>&1 || ok=0
if [ $ok = 1 ] && clean "$TMP/ns1.log"; then result "1. netstandard2.1（Core・AI・Sim）" OK; else show "$TMP/ns1.log"; result "1. netstandard2.1（Core・AI・Sim）" NG; fi

echo "== 2. Unity 6 の参照でコンパイル"
ok=1; : > "$TMP/u6.log"
PLAYER_DEF="UNITY_6000_0_OR_NEWER;UNITY_STANDALONE;UNITY_STANDALONE_WIN"
EDITOR_DEF="$PLAYER_DEF;UNITY_EDITOR;UNITY_EDITOR_WIN"
u6() { local name=$1; shift; echo "-- $name" >> "$TMP/u6.log"; bash "$U6" "$@" >> "$TMP/u6.log" 2>&1 || { ok=0; echo "    $name: 失敗"; }; }
u6 Core "$TMP/u_Core.dll" "$PLAYER_DEF" "$SRC/Core"
u6 AI "$TMP/u_AI.dll" "$PLAYER_DEF" "$SRC/AI" -r "$TMP/u_Core.dll"
u6 Sim "$TMP/u_Sim.dll" "$PLAYER_DEF" "$SRC/Sim" -r "$TMP/u_Core.dll" -r "$TMP/u_AI.dll"
u6 "View（エディタ版）" "$TMP/u_ViewE.dll" "$EDITOR_DEF" "$SRC/View" -r "$TMP/u_Core.dll" -r "$TMP/u_AI.dll"
u6 "View（プレイヤー版）" "$TMP/u_ViewP.dll" "$PLAYER_DEF" "$SRC/View" -r "$TMP/u_Core.dll" -r "$TMP/u_AI.dll"
u6 Editor "$TMP/u_Editor.dll" "$EDITOR_DEF" "$EDITOR" -r "$TMP/u_Core.dll" -r "$TMP/u_AI.dll" -r "$TMP/u_Sim.dll" -r "$TMP/u_ViewE.dll"
if [ $ok = 1 ] && clean "$TMP/u6.log"; then result "2. Unity 6（Core・AI・Sim・View×2・Editor）" OK; else show "$TMP/u6.log"; result "2. Unity 6（Core・AI・Sim・View×2・Editor）" NG; fi

echo "== 3〜5. dotnet のテスト・シミュレーション・baseline"
( cd "$ROOT/dotnet" && bash build_tests.sh ) > "$TMP/build.log" 2>&1
if [ $? -ne 0 ] || grep -qE "error [A-Z]+[0-9]+" "$TMP/build.log"; then
  show "$TMP/build.log"; result "3. 単体テスト（ビルド失敗）" NG; result "4. シミュレーション" NG; result "4b. §9.4 の合否" NG; result "5. baseline の照合" NG
else
  dotnet "$ROOT/dotnet/out/Tests.dll" 400 --root "$ROOT" --csv "$TMP/games.csv" --csv08 "$TMP/games08.csv" > "$TMP/tests.log" 2>&1; rc=$?
  line=$(grep -m1 "^Unit tests:" "$TMP/tests.log")
  # tools/dev の Python も確かめる（CREDITS の生成物が今の 3 ファイルと一致、D1・D2 の捨てファイルのテスト）
  gen_ok=1
  (cd "$ROOT/dev_tests/foundation/Tests" && dotnet "$ROOT/dotnet/out/Foundation.dll") || gen_ok=0
  python3 "$HERE/gen_credits.py" --check > "$TMP/credits.log" 2>&1 || { gen_ok=0; sed 's/^/    /' "$TMP/credits.log"; }
  bash "$HERE/test_sync.sh" > "$TMP/sync.log" 2>&1 || { gen_ok=0; grep -E "NG|FAIL" "$TMP/sync.log" | sed 's/^/    /'; }
  sync_line=$(grep -m1 "^test_sync:" "$TMP/sync.log" | sed 's/^test_sync: //')
  # docs/cards.csv が今のカード・プリセット・絵・manifest から作ったものとバイト単位で同じ（正規化しないで cmp。D M-6）
  if dotnet "$ROOT/dotnet/out/Tests.dll" --root "$ROOT" --catalog "$TMP/cards.csv" > "$TMP/catalog.log" 2>&1 \
     && [ -f "$ROOT/docs/cards.csv" ] && cmp -s "$TMP/cards.csv" "$ROOT/docs/cards.csv"; then :; else
    gen_ok=0
    echo "    docs/cards.csv が古い（または無い）。作り直し: dotnet dotnet/out/Tests.dll --root . --catalog docs/cards.csv"
    [ -f "$ROOT/docs/cards.csv" ] && [ -f "$TMP/cards.csv" ] && diff "$ROOT/docs/cards.csv" "$TMP/cards.csv" | head -6 | sed 's/^/    /'
  fi
  if echo "$line" | grep -q "failed 0" && [ $gen_ok = 1 ]; then result "3. 単体テスト（${line#Unit tests: }。gen_credits・cards.csv 一致、test_sync $sync_line）" OK
  else grep "FAIL" "$TMP/tests.log" | head -10 | sed 's/^/    /'; result "3. 単体テスト（${line#Unit tests: }。gen_credits・cards.csv・test_sync は上を参照）" NG; fi
  if grep -q "^V06 SIM PASS" "$TMP/tests.log" && grep -q "^V06 DECK SIM PASS" "$TMP/tests.log" && grep -q "^SIM PASS" "$TMP/tests.log" && grep -q "^DECK SIM PASS" "$TMP/tests.log"; then
    sims=$(grep '^Simulation:' "$TMP/tests.log" | sed 's/ in [0-9]* ms//; s/^Simulation: //' | paste -sd/ -)
    decks=$(grep '^Deck simulation:' "$TMP/tests.log" | sed 's/ in [0-9]* ms.*//; s/^Deck simulation: //' | paste -sd/ -)
    result "4. シミュレーション（v06/v08: 総当たり ${sims}、極端・ランダム ${decks}）" OK
  else grep -E "SIM|EXCEPTION" "$TMP/tests.log" | grep -v PASS | head -10 | sed 's/^/    /'; result "4. シミュレーション" NG; fi
  # 4b. PROPOSAL_v0.8 §9.4 の合否（v08 の総当たり 1 組 100 戦で判定。使用数 0／プリセット外のカード・総合勝率・全体の先攻勝率は FAIL、80% 超の相性などは注意）
  if grep -q "^CRITERIA94 PASS" "$TMP/tests.log"; then
    c94=$(grep -m1 "^CRITERIA94 PASS" "$TMP/tests.log" | sed 's/^CRITERIA94 PASS//')
    grep -E "^  CRITERIA94 注意" "$TMP/tests.log" | sed 's/^  /    /'
    result "4b. §9.4 の合否（v08 総当たり${c94}）" OK
  else grep -E "CRITERIA94 (FAIL|注意)" "$TMP/tests.log" | head -12 | sed 's/^  /    /'; result "4b. §9.4 の合否" NG; fi
  # Tests.dll の中の照合に加えて、ここでも CSV を直接比べる（v06 は baseline の random 以外の行と比べる）
  grep -v '^random,' "$ROOT/dotnet/baseline_v06.csv" > "$TMP/base06.csv"
  if grep -q "^BASELINE V06 PASS" "$TMP/tests.log" && cmp -s "$TMP/games.csv" "$TMP/base06.csv"; then
    ok06="v06 回帰 $(($(wc -l < "$TMP/games.csv") - 1)) 試合"
  else grep "BASELINE V06" "$TMP/tests.log" | head -10 | sed 's/^/    /'; diff "$TMP/base06.csv" "$TMP/games.csv" | head -6 | sed 's/^/    /'; ok06=""; fi
  if [ -f "$ROOT/dotnet/baseline_v08.csv" ] && grep -q "^BASELINE V08 PASS" "$TMP/tests.log" && cmp -s "$TMP/games08.csv" "$ROOT/dotnet/baseline_v08.csv"; then
    ok08="v08 $(($(wc -l < "$TMP/games08.csv") - 1)) 試合"
  else grep "BASELINE V08" "$TMP/tests.log" | head -10 | sed 's/^/    /'; [ -f "$ROOT/dotnet/baseline_v08.csv" ] && diff "$ROOT/dotnet/baseline_v08.csv" "$TMP/games08.csv" | head -6 | sed 's/^/    /'; ok08=""; fi
  if [ -n "$ok06" ] && [ -n "$ok08" ]; then result "5. baseline の照合（${ok06}・${ok08}、全行一致）" OK
  else result "5. baseline の照合（v06 回帰: ${ok06:-NG}、v08: ${ok08:-NG}）" NG; fi
  [ $rc -ne 0 ] && echo "    （Tests.dll の終了コード $rc）"
fi

echo "== 6. 資料の古さ（警告）"
python3 "$HERE/check_docs.py" "$ROOT" > "$TMP/docs.log" 2>&1
cat "$TMP/docs.log" | grep -v "^DOCS"
if grep -q "^DOCS OK" "$TMP/docs.log"; then result "6. 資料の古さ" OK; else result "6. 資料の古さ（$(grep '^DOCS' "$TMP/docs.log" | sed 's/^DOCS //')）" 警告; fi

echo
echo "== まとめ"
for i in "${!NAMES[@]}"; do echo "  ${RESULTS[$i]}  ${NAMES[$i]}"; done
if [ $NGCOUNT -eq 0 ]; then echo "CHECK_ALL OK"; exit 0; else echo "CHECK_ALL NG（$NGCOUNT 段）"; exit 1; fi
