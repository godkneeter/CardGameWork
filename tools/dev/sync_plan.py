#!/usr/bin/env python3
"""D1 sync_plan.py — PC へ転送するファイルを outputs に置き、期待値（last_manifest.json）と device_commit_files 用の JSON を出す。

使い方:
  python3 tools/dev/sync_plan.py <files...>     指定したファイル（ルートからの相対パスか絶対パス）
  python3 tools/dev/sync_plan.py --changed      台帳（sync_ledger.json）と sha256 が違うファイルを選ぶ
手順（PROPOSAL_v0.7 §9.5）:
  1. 選んだファイルを outputs に cp し、cp した後の sha256 を元と照合する（違えば NG・終了コード 1）。
  2. last_manifest.json（期待値）を書き、device_commit_files 用の JSON を出す。
  3. 5 秒待つ。device_commit_files は cp から 5 秒以上あけて呼ぶこと。
  4. 転送の後は verify_sync.py で読み戻しを照合する。台帳はこのスクリプトでは更新しない（verify_sync.py が全部一致したときだけ更新する）。
"""
import argparse
import json
import os
import shutil
import sys
import time

import sync_common as sc


def main():
    ap = argparse.ArgumentParser(description="転送の計画（outputs への cp と期待値）")
    ap.add_argument("files", nargs="*")
    ap.add_argument("--changed", action="store_true", help="台帳と違うファイルを選ぶ")
    ap.add_argument("--no-wait", action="store_true", help="最後の 5 秒待ちをしない（テスト用）")
    ap.add_argument("--json-out", help="device_commit_files 用の JSON をファイルにも書く")
    sc.add_common_args(ap)
    a = ap.parse_args()
    root = os.path.abspath(a.root)
    if not a.files and not a.changed:
        ap.error("ファイルか --changed を指定してください")

    ledger = sc.load_json(a.ledger, {})
    sel = []
    for f in a.files:
        try:
            rel = sc.rel_of(root, f)
        except ValueError as ex:
            print("NG " + str(ex))
            return 1
        if not os.path.isfile(os.path.join(root, rel)):
            print("NG ファイルがありません: " + rel)
            return 1
        sel.append(rel)
    if a.changed:
        for rel in sc.scan(root):
            if ledger.get(rel, {}).get("sha256") != sc.sha256(os.path.join(root, rel)):
                sel.append(rel)
        gone = sorted(r for r in ledger if not os.path.exists(os.path.join(root, r)))
        for r in gone:
            print("注意 台帳にあるがコンテナに無い（PC で消すかは手で判断）: " + r)
    sel = sorted(set(sel))
    if not sel:
        print("転送するファイルはありません（台帳と一致）")
        return 0

    entries, bad = [], 0
    for rel in sel:
        src = os.path.join(root, rel)
        dst = os.path.join(a.outputs, rel)
        os.makedirs(os.path.dirname(dst), exist_ok=True)
        shutil.copyfile(src, dst)
        h_src, h_dst = sc.sha256(src), sc.sha256(dst)
        ok = h_src == h_dst
        bad += 0 if ok else 1
        print(("OK  " if ok else "NG  ") + rel + ("" if ok else "（cp の後の sha256 が違う）"))
        entries.append(dict(rel=rel, sha256=h_src, size=os.path.getsize(src), stagedPath=dst, devicePath=sc.pc_path(a.pc_root, rel)))
    if bad:
        print("NG cp に失敗したファイルがあります。期待値は書きません")
        return 1

    now = time.time()
    manifest = dict(created=now, commit_not_before=now + sc.WAIT_SECONDS, root=root, outputs=a.outputs, uploads=a.uploads,
                    pc_root=a.pc_root, files=entries)
    sc.save_json(a.manifest, manifest)
    commit = {"files": [{"stagedPath": e["stagedPath"], "devicePath": e["devicePath"]} for e in entries]}
    text = json.dumps(commit, ensure_ascii=False, indent=1)
    if a.json_out:
        with open(a.json_out, "w", encoding="utf-8") as f:
            f.write(text + "\n")
    print("期待値: " + a.manifest + "（%d ファイル）" % len(entries))
    print("device_commit_files に渡す JSON:")
    print(text)
    print("device_commit_files は cp から %d 秒以上あけて呼ぶこと。その後 verify_sync.py --prepare → 読み戻し → verify_sync.py" % sc.WAIT_SECONDS)
    if not a.no_wait:
        time.sleep(sc.WAIT_SECONDS)
    return 0


if __name__ == "__main__":
    sys.exit(main())
