#!/usr/bin/env python3
"""check_all.sh の 6 段目: 資料の古さの検出（警告。PROPOSAL_v0.7 §9.5 D3）。

1. docs/DEVELOPMENT.md と docs/checklists/*.md の `…` に出てくるパスが実在するか
2. `EnergyCharge/…` のメニュー名が Assets のコードにあるか
3. docs/CHANGELOG.md に GameVersion の節（## v<Number>）があるか
問題が無ければ「OK」、あれば「警告」を出す。終了コードは常に 0（--strict なら警告で 1）。
"""
import glob
import os
import re
import sys

ROOT = os.path.abspath(sys.argv[1]) if len(sys.argv) > 1 and not sys.argv[1].startswith("--") else os.path.abspath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", ".."))
STRICT = "--strict" in sys.argv
BASES = ["", "docs", "docs/checklists", "EnergyChargeDuel", "EnergyChargeDuel/Assets", "EnergyChargeDuel/Assets/Scripts",
         "EnergyChargeDuel/Assets/Resources", "dotnet", "tools", "tools/dev", "docs/licenses"]
# コンテナに無いのが正しいもの（PC だけにある・実行時に作られる）
SKIP_PREFIX = ("logs/", "logs\\", "Build", "D:\\Unity", "D:\\CardGameWork\\Build", "D:\\CardGameWork\\UserDecks", "D:\\CardGameWork\\backup",
               "D:\\CardGameWork\\dev_tests", "D:\\CardGameWork\\logs", "/mnt/user-data/", "UserDecks", "%", "http", "Library", "ProjectSettings",
               "releases", "D:\\CardGameWork\\releases", "backup", "Packages", "Data\\Managed", "Assets\\Scenes", "docs/PROPOSAL_v0.X")  # releases\ は T4 の出力（同期の範囲外: PROPOSAL_v0.7b §9.2）
# ビルドの出力の中身（Build_Unity6\ の下にできる）
SKIP_NAMES = {"last_manifest.json", "sync_ledger.json", "player.log", "autotest_exitcode.txt", "summary.txt", "EnergyChargeDuel.exe",
              "EnergyChargeDuel_Data", "MonoBleedingEdge", "UnityPlayer.dll", "README_PLAYER.txt", "UnityCrashHandler64.exe",
              "D3D12", "settings.txt", "…_manifest.txt", "Tests.dll"}  # Tests.dll は dotnet/out/ にビルドで作られる
EXT = r"\.(cs|md|tsv|txt|sh|py|bat|asmdef|json|csv|ttf|png|dll|unity)$"


def all_files():
    out = {}
    for d, dirs, files in os.walk(ROOT):
        dirs[:] = [x for x in dirs if x not in ("Library", "Temp", "out", "__pycache__", "_synctest", ".git")]
        for f in files:
            out.setdefault(f, []).append(os.path.join(d, f))
    return out


def exists(word, names):
    w = word.rstrip(".,;:)）」")
    if w.startswith("D:\\CardGameWork\\"):
        w = w[len("D:\\CardGameWork\\"):]
    if w.startswith("/home/claude/work/"):
        w = w[len("/home/claude/work/"):]
    elif w.startswith("/"):
        return os.path.exists(w)
    w = w.replace("\\", "/")
    if not w or w in ("/",):
        return True
    if "/" not in w.rstrip("/"):
        if w.endswith("/"):
            return any(os.path.isdir(os.path.join(ROOT, b, w)) for b in BASES)
        return w in names or any(os.path.exists(os.path.join(ROOT, b, w)) for b in BASES)
    return any(os.path.exists(os.path.join(ROOT, b, w)) for b in BASES)


def path_words(token):
    for w in token.split():
        if any(c in w for c in "<>*[]{}|") or "X" in w.split("/")[-1].replace("EnergyChargeDuel", "").replace("EXE", "") and re.search(r"v?X\.Y|XY", w):
            continue
        if w.startswith(("-", ".")) or w.startswith("EnergyCharge/"):
            continue
        if w.startswith(SKIP_PREFIX) or os.path.basename(w.rstrip("/\\")) in SKIP_NAMES:
            continue
        if re.search(EXT, w) or (w.endswith(("/", "\\")) and re.match(r"^[\w.\-/\\:]+$", w)):
            yield w


def main():
    warns = []
    names = all_files()
    docs = [os.path.join(ROOT, "docs", "DEVELOPMENT.md")] + sorted(glob.glob(os.path.join(ROOT, "docs", "checklists", "*.md")))
    code = ""
    for f in glob.glob(os.path.join(ROOT, "EnergyChargeDuel", "Assets", "**", "*.cs"), recursive=True):
        with open(f, encoding="utf-8", errors="replace") as fh:
            code += fh.read()
    npath = nmenu = 0
    for d in docs:
        rel = os.path.relpath(d, ROOT)
        if not os.path.exists(d):
            warns.append("資料がありません: " + rel)
            continue
        text = open(d, encoding="utf-8").read()
        for tok in re.findall(r"`([^`\n]+)`", text):
            if tok.startswith("EnergyCharge/"):
                nmenu += 1
                if '"' + tok + '"' not in code:
                    warns.append("%s: メニュー「%s」がコードにありません" % (rel, tok))
                continue
            for w in path_words(tok):
                npath += 1
                if not exists(w, names):
                    warns.append("%s: パス「%s」がありません" % (rel, w))
    gv = re.search(r'Number\s*=\s*"([^"]+)"', open(os.path.join(ROOT, "EnergyChargeDuel/Assets/Scripts/Core/GameVersion.cs"), encoding="utf-8").read()).group(1)
    cl = os.path.join(ROOT, "docs", "CHANGELOG.md")
    if not os.path.exists(cl):
        warns.append("docs/CHANGELOG.md がありません")
    elif not re.search(r"^##\s+v?" + re.escape(gv) + r"(?![0-9.])", open(cl, encoding="utf-8").read(), re.M):
        warns.append("CHANGELOG に GameVersion %s の節がありません" % gv)
    if os.path.exists(cl):
        # 編集ミスで古い節が消えていないか（2026-12-02 に一度起きた）。最古の節と、各版の見出しがそろっていること。
        txt = open(cl, encoding="utf-8").read()
        for need in ("v1.0.0", "v1.0.1", "v1.0.2", "v1.0.3", "v1.1.0", "v1.2.0", "v1.3.0"):
            if not re.search(r"^##\s+" + re.escape(need) + r"(?![0-9.])", txt, re.M):
                warns.append("CHANGELOG に過去の節 %s がありません（消えていないか確認）" % need)
    for w in sorted(set(warns)):
        print("  警告 " + w)
    print("  資料 %d 件、パス %d 個、メニュー名 %d 個、GameVersion %s を確認" % (len(docs), npath, nmenu, gv))
    print("DOCS " + ("OK" if not warns else "警告 %d 件" % len(set(warns))))
    return 1 if (STRICT and warns) else 0


if __name__ == "__main__":
    sys.exit(main())
