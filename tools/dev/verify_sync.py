#!/usr/bin/env python3
"""D2 verify_sync.py — PC から読み戻したファイルを last_manifest.json（期待値）と照合する。

使い方:
  python3 tools/dev/verify_sync.py --prepare [--delete]
      読み戻しの前に、uploads の該当ファイルを消すよう指示を出す（--delete なら消す）。device_stage_files に渡すパスも出す。
  python3 tools/dev/verify_sync.py [--commit-time <epoch 秒>]
      uploads のファイルを期待値と照合する。読み戻しの mtime が commit 以降であることも確かめる
      （commit の時刻の既定値は期待値の commit_not_before = cp の 5 秒後。commit は cp から 5 秒以上あけて行う決まり）。
      1 つでも欠けているか不一致なら NG（終了コード 1）にし、台帳は更新しない。すべて一致したときだけ台帳を更新する。
"""
import argparse
import json
import os
import sys
import time

import sync_common as sc


def main():
    ap = argparse.ArgumentParser(description="読み戻しの照合")
    ap.add_argument("--prepare", action="store_true", help="読み戻しの前の指示を出す")
    ap.add_argument("--delete", action="store_true", help="--prepare で uploads の該当ファイルを実際に消す")
    ap.add_argument("--commit-time", type=float, help="commit した時刻（epoch 秒）。既定は期待値の commit_not_before")
    sc.add_common_args(ap)
    a = ap.parse_args()
    m = sc.load_json(a.manifest, None)
    if not m or not m.get("files"):
        print("NG 期待値（" + a.manifest + "）がありません。先に sync_plan.py を実行してください")
        return 1
    uploads = a.uploads

    if a.prepare:
        print("読み戻しの前に、uploads の次のファイルを消してください（古い読み戻しと区別するため）:")
        for e in m["files"]:
            p = os.path.join(uploads, e["rel"])
            print("  rm -f '%s'" % p)
            if a.delete and os.path.exists(p):
                os.remove(p)
                print("    消した")
        print("その後、device_stage_files に次のパスを渡して読み戻す:")
        print(json.dumps({"paths": [e["devicePath"] for e in m["files"]]}, ensure_ascii=False, indent=1))
        return 0

    t_commit = a.commit_time if a.commit_time is not None else m.get("commit_not_before", m.get("created", 0))
    bad = 0
    c2pa = 0
    for e in m["files"]:
        p = os.path.join(uploads, e["rel"])
        if not os.path.exists(p):
            print("NG  欠け   " + e["rel"])
            bad += 1
            continue
        h = sc.sha256(p)
        mt = os.path.getmtime(p)
        if h != e["sha256"] and sc.content_sha256(p) == sc.content_sha256(os.path.join(a.root, e["rel"])):
            h = e["sha256"]  # C2PA メタデータだけの差（中身は同じ）
            c2pa += 1
        if h != e["sha256"]:
            print("NG  不一致 " + e["rel"] + "（sha256 が期待値と違う）")
            bad += 1
        elif mt < t_commit:
            print("NG  古い   " + e["rel"] + "（読み戻しの mtime %s が commit %s より前）" % (time.strftime("%H:%M:%S", time.localtime(mt)), time.strftime("%H:%M:%S", time.localtime(t_commit))))
            bad += 1
        else:
            print("OK  " + e["rel"])
    if bad:
        print("NG %d / %d ファイル。台帳は更新しません。転送をやり直してください" % (bad, len(m["files"])))
        return 1
    ledger = sc.load_json(a.ledger, {})
    now = time.time()
    for e in m["files"]:
        ledger[e["rel"]] = dict(sha256=e["sha256"], size=e["size"], verified=now)
    sc.save_json(a.ledger, ledger)
    if c2pa:
        print("注: %d ファイルは C2PA メタデータの差だけ（絵の中身は一致）" % c2pa)
    print("OK すべて一致（%d ファイル）。台帳を更新しました: %s" % (len(m["files"]), a.ledger))
    return 0


if __name__ == "__main__":
    sys.exit(main())
