#!/usr/bin/env python3
"""D4 gen_credits.py — art_manifest.tsv と credits_header.txt から CREDITS 3 か所を生成する（PROPOSAL_v0.7 §9.5）。

正本は docs/art_manifest.tsv と docs/credits_header.txt。生成先:
  docs/CREDITS.txt、docs/CREDITS.md、MiraesChronicle/Assets/Resources/Credits.txt
規則は Core/Validation.cs の CreditsGenerator と同じ（変えるときは両方を直す）。

使い方:
  python3 tools/dev/gen_credits.py           生成して書き込む（内容が同じファイルは書かない）
  python3 tools/dev/gen_credits.py --check   書き込まずに比べる（違えば終了コード 1）
台帳の列（タブ区切り）: key / author / icon（アイコン名か、Resources からのパス） / source（素材名と URL） / license / note
  license と note は省略できるが、game-icons.net 以外の素材は license が必須。1 素材 1 行で足し、CREDITS は手で書かない。
  例（Freesound の CC BY の音）:
    se_xxx<TAB>作者名<TAB>Audio/SE/se_xxx.wav<TAB>Freesound「音の題名」 https://freesound.org/people/<作者>/sounds/<番号>/<TAB>CC BY 4.0 https://creativecommons.org/licenses/by/4.0/<TAB>用途: …。改変: 切出し、音量調整
  --root <dir>  プロジェクトのルート（既定: このスクリプトの 2 つ上。PC では D:\\CardGameWork）
改行コードは、今あるファイルに合わせる（CRLF のファイルは CRLF、それ以外と新規は LF）。文字コードは UTF-8（BOM なし）。
"""
import argparse
import os
import sys
from urllib.parse import urlsplit

AUTHORS = "{{AUTHORS}}"
ICONS = "{{ICONS}}"
COMMENT = "#!"
TARGETS = ["docs/CREDITS.txt", "docs/CREDITS.md", "MiraesChronicle/Assets/Resources/Credits.txt"]


def normalize(s):
    if s.startswith("\ufeff"):
        s = s[1:]
    return s.replace("\r\n", "\n").replace("\r", "\n")


def is_game_icon(r):
    url = urlsplit(r["source"])
    return url.scheme in ("http", "https") and url.hostname == "game-icons.net"


def parse_manifest(tsv):
    rows, errors = [], []
    for i, line in enumerate(normalize(tsv).split("\n")):
        if not line.strip():
            continue
        f = line.split("\t")
        if i == 0 and f[0] == "key":
            continue
        if not 4 <= len(f) <= 6 or not all(f):
            errors.append("%d 行目: 列が 4〜6 個でないか、空の列がある" % (i + 1))
            continue
        # 未入稿の予約行は CreditsGenerator と同じ条件で除外する。
        if f[1] == f[3] == "pending" and f[2] == f[0]:
            continue
        row = dict(key=f[0], author=f[1], icon=f[2], source=f[3],
                   license=f[4] if len(f) > 4 else None, note=f[5] if len(f) > 5 else None)
        if row["license"] is None and not is_game_icon(row):
            errors.append("%d 行目: ライセンスの列がない: %s" % (i + 1, f[0]))
        rows.append(row)
    return rows, errors


# game-icons.net での表記が「先頭だけ大文字」と違う作者（Core/Validation.cs の AuthorName と同じ内容にすること）
AUTHOR_DISPLAY = {"darkzaitzev": "DarkZaitzev"}


def author_name(a):
    if a in AUTHOR_DISPLAY:
        return AUTHOR_DISPLAY[a]
    return a[:1].upper() + a[1:]


def icon_line(r):
    if is_game_icon(r) or r["license"] is None:
        return "   - %s / %s  %s" % (author_name(r["author"]), r["icon"], r["source"]) + ("  " + r["license"] if r["license"] else "")
    name = r["icon"] if "/" in r["icon"] else "CardArt/%s.png" % r["key"]
    out = "   - %s\n       出典: %s\n       作者: %s\n       ライセンス: %s" % (name, r["source"], author_name(r["author"]), r["license"])
    return out + ("\n       備考: " + r["note"] if r["note"] else "")


def generate(header, manifest_tsv):
    rows, _ = parse_manifest(manifest_tsv)
    icons_rows, other_rows = [], []
    for row in rows:
        (icons_rows if is_game_icon(row) else other_rows).append(row)
    other = "\n".join(icon_line(r) for r in other_rows)
    rows = icons_rows
    authors = sorted({author_name(r["author"]) for r in rows})
    icons = "\n".join(icon_line(r) for r in rows)
    out = []
    for line in normalize(header).split("\n"):
        if line.startswith(COMMENT):
            continue
        if line.strip() == "{{OTHER}}":
            out.append(other)
            continue
        out.append(icons if line.strip() == ICONS else line.replace(AUTHORS, ", ".join(authors)))
    return "\n".join(out)


def read(path):
    with open(path, "rb") as f:
        return f.read()


def main():
    ap = argparse.ArgumentParser(description="CREDITS 3 か所を生成する")
    ap.add_argument("--root", default=os.path.abspath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..")))
    ap.add_argument("--check", action="store_true", help="書き込まずに比べる")
    a = ap.parse_args()
    root = a.root
    manifest = read(os.path.join(root, "docs", "art_manifest.tsv")).decode("utf-8")
    header = read(os.path.join(root, "docs", "credits_header.txt")).decode("utf-8")
    rows, errors = parse_manifest(manifest)
    for e in errors:
        print("NG art_manifest.tsv " + e)
    if errors:
        return 1
    text = generate(header, manifest)
    bad = 0
    for rel in TARGETS:
        path = os.path.join(root, *rel.split("/"))
        old = read(path) if os.path.exists(path) else None
        crlf = old is not None and b"\r\n" in old
        data = (text.replace("\n", "\r\n") if crlf else text).encode("utf-8")
        if old == data:
            print("OK   " + rel + "（一致）")
            continue
        if a.check:
            bad += 1
            if old is None:
                print("NG   " + rel + "（ファイルが無い）")
            else:
                ol = normalize(old.decode("utf-8", "replace")).split("\n")
                nl = text.split("\n")
                where = next((i for i in range(min(len(ol), len(nl))) if ol[i] != nl[i]), min(len(ol), len(nl)))
                print("NG   %s（%d 行目から違う: 今「%s」/ 生成「%s」）" % (rel, where + 1, ol[where] if where < len(ol) else "(なし)", nl[where] if where < len(nl) else "(なし)"))
        else:
            os.makedirs(os.path.dirname(path), exist_ok=True)
            with open(path, "wb") as f:
                f.write(data)
            print("書いた " + rel)
    print("素材 %d 行、作者 %s" % (len(rows), ", ".join(sorted({author_name(r["author"]) for r in rows}))))
    return 1 if bad else 0


if __name__ == "__main__":
    sys.exit(main())
