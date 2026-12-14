#!/bin/bash
# D1・D2 のテスト（PROPOSAL_v0.7 §9.5）。tools/dev/_synctest/ の捨てファイルだけを使う（プロジェクトのファイルには触れない）。
# 場合: 一致、--changed、不一致、欠け、古い読み戻し、cp の後の照合。最後に OK/NG を出し、NG があれば exit 1。
HERE="$(cd "$(dirname "$0")" && pwd)"
T="$HERE/_synctest"
rm -rf "$T"; mkdir -p "$T/root/docs" "$T/root/tools" "$T/out" "$T/up"
export PYTHONDONTWRITEBYTECODE=1
COMMON=(--root "$T/root" --outputs "$T/out" --uploads "$T/up" --pc-root 'D:\CardGameWork\' --ledger "$T/ledger.json" --manifest "$T/manifest.json")
PLAN() { python3 "$HERE/sync_plan.py" "${COMMON[@]}" --no-wait "$@"; }
VERIFY() { python3 "$HERE/verify_sync.py" "${COMMON[@]}" "$@"; }
# 読み戻しの代わり: outputs → uploads へコピーし、mtime を今にする（PC への commit と device_stage_files の代わり）
READBACK() { for f in "$@"; do mkdir -p "$(dirname "$T/up/$f")"; cp "$T/out/$f" "$T/up/$f"; touch "$T/up/$f"; done; }
NG=0; N=0
ok() { N=$((N+1)); echo "  OK  $1"; }
ng() { N=$((N+1)); NG=$((NG+1)); echo "  NG  $1"; }
expect() { local want=$1 got=$2 name=$3; if [ "$want" = "$got" ]; then ok "$name"; else ng "$name（終了コード 期待 $want / 実際 $got）"; fi; }

echo "a" > "$T/root/docs/a.txt"; echo "b" > "$T/root/tools/b.py"; printf 'x\r\ny\r\n' > "$T/root/README.md"

echo "[1] 一致"
PLAN docs/a.txt tools/b.py README.md > "$T/log1.txt"; expect 0 $? "sync_plan が成功する"
grep -q '"devicePath": "D:\\\\CardGameWork\\\\docs\\\\a.txt"' "$T/log1.txt" && ok "device_commit_files の JSON（PC のパス）" || ng "device_commit_files の JSON"
cmp -s "$T/root/README.md" "$T/out/README.md" && ok "outputs にバイト単位で同じ物がある（CRLF も保つ）" || ng "outputs のコピー"
[ ! -f "$T/ledger.json" ] && ok "sync_plan は台帳を更新しない" || ng "sync_plan が台帳を更新した"
sleep 1; READBACK docs/a.txt tools/b.py README.md
VERIFY --prepare > "$T/log_p.txt"; expect 0 $? "--prepare が指示を出す"
grep -q "rm -f" "$T/log_p.txt" && grep -q '"paths"' "$T/log_p.txt" && ok "消す指示と device_stage_files のパス" || ng "--prepare の出力"
VERIFY --commit-time "$(date +%s -d '-5 sec')" > "$T/log2.txt"; expect 0 $? "verify_sync が一致を OK にする"
python3 -c "import json,sys; l=json.load(open('$T/ledger.json')); sys.exit(0 if sorted(l)==['README.md','docs/a.txt','tools/b.py'] else 1)" && ok "すべて一致で台帳を更新" || ng "台帳の更新"

echo "[2] --changed"
PLAN --changed > "$T/log3.txt"; expect 0 $? "変更なし"
grep -q "転送するファイルはありません" "$T/log3.txt" && ok "台帳と一致なら何も選ばない" || ng "--changed（変更なし）"
echo "a2" > "$T/root/docs/a.txt"; echo "new" > "$T/root/docs/new.md"
PLAN --changed > "$T/log4.txt"; expect 0 $? "変更あり"
python3 -c "import json,sys; m=json.load(open('$T/manifest.json')); sys.exit(0 if [e['rel'] for e in m['files']]==['docs/a.txt','docs/new.md'] else 1)" && ok "変更・追加したファイルだけを選ぶ" || ng "--changed の選択"

echo "[3] 不一致"
sleep 1; READBACK docs/a.txt docs/new.md; echo "broken" > "$T/up/docs/a.txt"
cp "$T/ledger.json" "$T/ledger_before.json"
VERIFY --commit-time "$(date +%s -d '-5 sec')" > "$T/log5.txt"; expect 1 $? "不一致は NG"
grep -q "不一致 docs/a.txt" "$T/log5.txt" && ok "不一致のファイルを示す" || ng "不一致の表示"
cmp -s "$T/ledger.json" "$T/ledger_before.json" && ok "NG のとき台帳を更新しない" || ng "NG なのに台帳が変わった"

echo "[4] 欠け"
READBACK docs/a.txt; rm -f "$T/up/docs/new.md"
VERIFY --commit-time "$(date +%s -d '-5 sec')" > "$T/log6.txt"; expect 1 $? "欠けは NG"
grep -q "欠け   docs/new.md" "$T/log6.txt" && ok "欠けたファイルを示す" || ng "欠けの表示"
VERIFY --prepare --delete > /dev/null; [ ! -e "$T/up/docs/a.txt" ] && ok "--prepare --delete で uploads の該当ファイルを消す" || ng "--delete"

echo "[5] 古い読み戻し"
READBACK docs/a.txt docs/new.md; touch -d '-1 hour' "$T/up/docs/new.md"
VERIFY > "$T/log7.txt"; expect 1 $? "mtime が commit より前は NG（既定は cp の 5 秒後）"
grep -q "古い   docs/new.md" "$T/log7.txt" && ok "古いファイルを示す" || ng "古いの表示"
cmp -s "$T/ledger.json" "$T/ledger_before.json" && ok "台帳はそのまま" || ng "台帳が変わった"
touch "$T/up/docs/new.md" "$T/up/docs/a.txt"
VERIFY --commit-time "$(date +%s -d '-5 sec')" > "$T/log8.txt"; expect 0 $? "直した後は OK"
python3 -c "import json,sys,hashlib; l=json.load(open('$T/ledger.json')); sys.exit(0 if l['docs/a.txt']['sha256']==hashlib.sha256(b'a2\n').hexdigest() else 1)" && ok "台帳が新しい sha256 になる" || ng "台帳の sha256"

echo "[6] 異常な入力"
PLAN docs/none.txt > /dev/null; expect 1 $? "無いファイルは NG"
PLAN ../outside.txt > /dev/null 2>&1; expect 1 $? "ルートの外は NG"
rm -f "$T/manifest.json"; VERIFY > /dev/null; expect 1 $? "期待値が無ければ NG"

rm -rf "$T"
echo "test_sync: $((N-NG)) / $N OK"
[ $NG -eq 0 ] && echo "TEST_SYNC PASS" || { echo "TEST_SYNC FAIL"; exit 1; }
