"""sync_plan.py と verify_sync.py の共通部分（PROPOSAL_v0.7 §9.5 D1・D2）。"""
import hashlib
import json
import os

HERE = os.path.dirname(os.path.abspath(__file__))
DEFAULT_ROOT = os.path.abspath(os.path.join(HERE, "..", ".."))
DEFAULT_OUTPUTS = "/mnt/user-data/outputs/CardGameWork"
DEFAULT_UPLOADS = "/mnt/user-data/uploads/d/CardGameWork"
DEFAULT_PC_ROOT = "D:\\CardGameWork\\"
DEFAULT_LEDGER = os.path.join(HERE, "sync_ledger.json")
DEFAULT_MANIFEST = os.path.join(HERE, "last_manifest.json")
WAIT_SECONDS = 5

# --changed で調べる範囲（ルートからの相対パス）と、除くもの
SCOPE = ["README.md", "docs", "tools", "dotnet/Tests", "dotnet/build_tests.sh", "dotnet/baseline_v06.csv",
         "EnergyChargeDuel/Assets", "EnergyChargeDuel/Packages/manifest.json"]
EXCLUDE_DIRS = {"__pycache__", "_synctest", "out", "Library", "Temp", "obj"}
EXCLUDE_FILES = {"sync_ledger.json", "last_manifest.json"}
EXCLUDE_EXT = {".pyc", ".meta"}


def add_common_args(ap):
    ap.add_argument("--root", default=DEFAULT_ROOT, help="コンテナのプロジェクトのルート")
    ap.add_argument("--outputs", default=DEFAULT_OUTPUTS, help="outputs のルート（device_commit_files の stagedPath）")
    ap.add_argument("--uploads", default=DEFAULT_UPLOADS, help="読み戻し（device_stage_files）のルート")
    ap.add_argument("--pc-root", default=DEFAULT_PC_ROOT, help="PC のルート")
    ap.add_argument("--ledger", default=DEFAULT_LEDGER, help="台帳（正しく転送できたファイルの sha256）")
    ap.add_argument("--manifest", default=DEFAULT_MANIFEST, help="last_manifest.json（期待値）")


def sha256(path):
    h = hashlib.sha256()
    with open(path, "rb") as f:
        for chunk in iter(lambda: f.read(1 << 20), b""):
            h.update(chunk)
    return h.hexdigest()


def strip_c2pa(data, name):
    """outputs を経由すると png/svg に C2PA の来歴メタデータ（png の caBX チャンク、svg の <metadata>）が
    付け足される。絵の中身は変わらないので、照合ではこれを取り除いてから比べる。"""
    import re
    import struct
    low = name.lower()
    if low.endswith(".png") and data[:8] == b"\x89PNG\r\n\x1a\n":
        out = [data[:8]]
        i = 8
        while i + 8 <= len(data):
            n, = struct.unpack(">I", data[i:i + 4])
            t = data[i + 4:i + 8]
            if t != b"caBX":
                out.append(data[i:i + 12 + n])
            i += 12 + n
        return b"".join(out)
    if low.endswith(".svg"):
        s = data.decode("utf-8", "replace")
        s = s.replace(' xmlns:c2pa="http://c2pa.org/manifest"', "")
        s = re.sub(r"<metadata>\s*<c2pa:manifest>.*?</c2pa:manifest>\s*</metadata>", "", s, flags=re.S)
        return s.encode("utf-8")
    return data


def content_sha256(path):
    """C2PA メタデータを除いた中身の sha256。png/svg 以外は sha256 と同じ。"""
    with open(path, "rb") as f:
        data = f.read()
    return hashlib.sha256(strip_c2pa(data, path)).hexdigest()


def rel_of(root, path):
    p = os.path.abspath(path if os.path.isabs(path) else os.path.join(root, path))
    r = os.path.relpath(p, os.path.abspath(root))
    if r.startswith(".."):
        raise ValueError("ルートの外のファイルです: " + path)
    return r.replace(os.sep, "/")


def pc_path(pc_root, rel):
    base = pc_root if pc_root.endswith(("\\", "/")) else pc_root + "\\"
    sep = "\\" if "\\" in base else "/"
    return base + rel.replace("/", sep)


def load_json(path, default):
    if not os.path.exists(path):
        return default
    with open(path, encoding="utf-8") as f:
        return json.load(f)


def save_json(path, obj):
    d = os.path.dirname(os.path.abspath(path))
    os.makedirs(d, exist_ok=True)
    tmp = path + ".tmp"
    with open(tmp, "w", encoding="utf-8", newline="\n") as f:
        json.dump(obj, f, ensure_ascii=False, indent=1, sort_keys=True)
        f.write("\n")
    os.replace(tmp, path)


def scan(root, scope=None):
    """--changed の対象になるファイル（ルートからの相対パス、/ 区切り）。"""
    out = []
    for s in scope or SCOPE:
        p = os.path.join(root, s)
        if os.path.isfile(p):
            out.append(s)
            continue
        for d, dirs, files in os.walk(p):
            dirs[:] = sorted(x for x in dirs if x not in EXCLUDE_DIRS)
            for fn in sorted(files):
                if fn in EXCLUDE_FILES or os.path.splitext(fn)[1] in EXCLUDE_EXT:
                    continue
                out.append(rel_of(root, os.path.join(d, fn)))
    return sorted(set(out))
