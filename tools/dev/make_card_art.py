#!/usr/bin/env python3
"""D4（描画） make_card_art.py — art_manifest.tsv の行から、カードの絵（256x256 の白い PNG、背景は透明）を作る（PROPOSAL_v0.7 §9.5）。

手順: game-icons の SVG を取得（tools/dev/art_svg/<author>/<icon>.svg に保存。次からはそれを使う）
      → 黒い背景の四角を除く → rsvg-convert で 256x256 の PNG → Assets/Resources/CardArt/<key>.png
着色は Unity 側（属性色）で行うので、PNG は白のまま。CREDITS は gen_credits.py で作り直すこと（--credits で続けて実行する）。

使い方:
  python3 tools/dev/make_card_art.py <key...>     指定したキーの絵を作る（manifest に行が必要）
  python3 tools/dev/make_card_art.py --missing    PNG が無いキーだけ作る
  python3 tools/dev/make_card_art.py --check [<key...>|--all]
      書き込まずに作り、今の PNG と比べる（アルファの差の最大 <= --tolerance で一致。既定 8）
  --offline   保存済みの SVG だけを使う（取得しない）
  python3 tools/dev/make_card_art.py --sheet [出力先]
      今の PNG（Assets/Resources/CardArt の全部。v0.8 で 115 枚）を、ゲームと同じ属性色で着色して、属性ごと
      （ColorOrder: 炎・水・森・土・光・闇・無属性、最後に属性の無い card_back）に並べた一覧の画像を作る（review_C A-b / A-4）。
      属性は CardDatabase.cs から読む（icon_<色> はその色の先頭に置く）。v0.8 で足したカード（docs/v08_cards.tsv）には「新」を付ける。
      既定の出力先は logs/art_v08_contact_all.png。SVG の取得も rsvg-convert も使わない。
必要なもの: rsvg-convert（--sheet 以外）、Pillow（--check・--sheet のとき）、curl。
"""
import argparse
import os
import re
import shutil
import subprocess
import sys
import tempfile

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.abspath(os.path.join(HERE, "..", ".."))
RAW = "https://raw.githubusercontent.com/game-icons/icons/master/{author}/{icon}.svg"
SIZE = 256
BG = re.compile(r'<path d="M0 0h512v512H0z"\s*/>')


def manifest(root):
    rows = {}
    with open(os.path.join(root, "docs", "art_manifest.tsv"), encoding="utf-8-sig") as f:
        for i, line in enumerate(f.read().replace("\r\n", "\n").split("\n")):
            p = line.split("\t")
            if i == 0 or len(p) != 4:
                continue
            if p[1] == p[3] == "pending" and p[2] == p[0]:
                continue  # 未入稿の予約行は SVG の取得・生成対象外
            rows[p[0]] = dict(key=p[0], author=p[1], icon=p[2], source=p[3])
    return rows


def svg_for(row, svg_dir, offline):
    path = os.path.join(svg_dir, row["author"], row["icon"] + ".svg")
    if os.path.exists(path):
        return path
    if offline:
        raise RuntimeError("保存済みの SVG がありません: " + path)
    os.makedirs(os.path.dirname(path), exist_ok=True)
    url = RAW.format(**row)
    r = subprocess.run(["curl", "-sSfL", "-m", "30", "-o", path + ".tmp", url], capture_output=True, text=True)
    if r.returncode != 0 or not os.path.exists(path + ".tmp"):
        raise RuntimeError("SVG を取得できません: " + url + " " + r.stderr.strip())
    os.replace(path + ".tmp", path)
    return path


def render(svg_path, out_png):
    with open(svg_path, encoding="utf-8") as f:
        svg = f.read()
    svg, n = BG.subn("", svg, count=1)
    with tempfile.NamedTemporaryFile("w", suffix=".svg", delete=False, encoding="utf-8") as t:
        t.write(svg)
        tmp = t.name
    try:
        subprocess.run(["rsvg-convert", "-w", str(SIZE), "-h", str(SIZE), tmp, "-o", out_png], check=True)
    finally:
        os.remove(tmp)


def alpha_diff(a_png, b_png):
    from PIL import Image, ImageChops
    a = Image.open(a_png).convert("RGBA")
    b = Image.open(b_png).convert("RGBA")
    if a.size != b.size:
        return 255, 255.0
    h = ImageChops.difference(a.getchannel("A"), b.getchannel("A")).histogram()
    n = sum(h)
    return max(i for i, v in enumerate(h) if v), sum(i * v for i, v in enumerate(h)) / n


# ---------------------------------------------------------------- --sheet（属性色で着色した一覧）
# View/UIFactory.cs の Palette.Of と同じ値。カードの絵は Palette.Light（Of と白の 45% 混ぜ）、
# 絵の背景は Of と黒の 45% 混ぜ（CardView.cs の ArtBg）で描かれる。
PALETTE = {
    "Fire": (0.88, 0.30, 0.20), "Water": (0.22, 0.52, 0.92), "Nature": (0.27, 0.70, 0.30), "Earth": (0.65, 0.45, 0.25),
    "Light": (0.95, 0.80, 0.30), "Dark": (0.62, 0.36, 0.82), "Neutral": (0.62, 0.62, 0.66),
}
COLOR_ORDER = ["Fire", "Water", "Nature", "Earth", "Light", "Dark", "Neutral"]
COLOR_NAME = {"Fire": "炎", "Water": "水", "Nature": "森", "Earth": "土", "Light": "光", "Dark": "闇", "Neutral": "無属性"}
ALIAS = {"F": "Fire", "W": "Water", "G": "Nature", "L": "Light", "N": "Neutral", "R": "Earth", "K": "Dark"}
CARD_RE = re.compile(r'^\s*(?:var \w+ = )?(Unit|Spell)\((\w+|"[a-z0-9_]+"), "([^"]+)", (\d+), ([A-Z])\b', re.M)


def card_colors(root):
    """CardDatabase.cs から {id: (色, 名前, コスト)} を読む（定数の別名 F・W・G・L・N・R・K を使った書き方に合わせる）。"""
    src = open(os.path.join(root, "EnergyChargeDuel", "Assets", "Scripts", "Core", "CardDatabase.cs"), encoding="utf-8").read()
    consts = dict(re.findall(r'const string (\w+) = "([a-z0-9_]+)"', src))
    out = {}
    for _kind, ident, name, cost, alias in CARD_RE.findall(src):
        cid = ident.strip('"') if ident.startswith('"') else consts.get(ident, ident)
        if alias in ALIAS:
            out[cid] = (ALIAS[alias], name, int(cost))
    return out


def _mix(c, other, t):
    return tuple(int(round(255 * (a + (b - a) * t))) for a, b in zip(c, other))


def _font(size):
    for f in ["/usr/share/fonts/opentype/noto/NotoSansCJK-Bold.ttc", "/usr/share/fonts/opentype/noto/NotoSansCJK-Regular.ttc",
              "C:/Windows/Fonts/meiryob.ttc", "C:/Windows/Fonts/YuGothB.ttc", "C:/Windows/Fonts/msgothic.ttc"]:
        if os.path.exists(f):
            from PIL import ImageFont
            try:
                return ImageFont.truetype(f, size)
            except Exception:
                pass
    from PIL import ImageFont
    return ImageFont.load_default()


def make_sheet(root, out_path):
    from PIL import Image, ImageDraw
    art = os.path.join(root, "EnergyChargeDuel", "Assets", "Resources", "CardArt")
    keys = sorted(f[:-4] for f in os.listdir(art) if f.endswith(".png"))
    cards = card_colors(root)
    new_ids = set()
    tsv = os.path.join(root, "docs", "v08_cards.tsv")
    if os.path.exists(tsv):
        for i, line in enumerate(open(tsv, encoding="utf-8-sig").read().splitlines()):
            if i and line.strip():
                new_ids.add(line.split("\t")[0])
    groups = {c: [] for c in COLOR_ORDER}
    other = []
    for k in keys:
        if k.startswith("icon_") and k[5:].capitalize() in PALETTE:
            groups[k[5:].capitalize()].insert(0, (k, COLOR_NAME[k[5:].capitalize()] + "のアイコン", None))
        elif k in cards:
            col, name, cost = cards[k]
            groups[col].append((k, name, cost))
        else:
            other.append((k, k, None))
    for c in COLOR_ORDER:   # アイコンを先頭に、カードはコスト順
        icons = [x for x in groups[c] if x[2] is None]
        groups[c] = icons + sorted((x for x in groups[c] if x[2] is not None), key=lambda x: (x[2], x[0]))
    cols, tile, pad, label_h, head_h, margin = 12, 120, 10, 40, 40, 20
    cell_w, cell_h = tile + pad, tile + label_h + pad
    sections = [(c, groups[c]) for c in COLOR_ORDER if groups[c]] + ([("Other", other)] if other else [])
    height = margin + 60
    for _c, items in sections:
        height += head_h + ((len(items) + cols - 1) // cols) * cell_h + 10
    width = margin * 2 + cols * cell_w
    img = Image.new("RGB", (width, height + margin), (20, 22, 30))
    d = ImageDraw.Draw(img)
    f_title, f_head, f_name, f_id = _font(26), _font(22), _font(13), _font(10)
    total = sum(len(items) for _c, items in sections)
    d.text((margin, margin), "カードの絵 一覧（属性色で着色・属性ごと） %d 枚　「新」= v0.8 で追加" % total, fill=(235, 235, 240), font=f_title)
    y = margin + 60
    for c, items in sections:
        base = PALETTE.get(c, (0.5, 0.5, 0.55))
        light, bg = _mix(base, (1, 1, 1), 0.45), _mix(base, (0, 0, 0), 0.45)
        title = (COLOR_NAME.get(c, "属性なし（カードの裏など）")) + "　%d 枚" % len(items)
        d.rectangle([margin, y + 6, margin + 10, y + head_h - 8], fill=_mix(base, base, 0))
        d.text((margin + 18, y + 4), title, fill=_mix(base, (1, 1, 1), 0.3), font=f_head)
        y += head_h
        for i, (k, name, _cost) in enumerate(items):
            x0 = margin + (i % cols) * cell_w
            y0 = y + (i // cols) * cell_h
            d.rectangle([x0, y0, x0 + tile, y0 + tile], fill=bg)
            src = Image.open(os.path.join(art, k + ".png")).convert("RGBA").resize((tile - 12, tile - 12), Image.LANCZOS)
            a = src.getchannel("A")
            # PNG は白なので、アルファだけを使って Palette.Light で塗る（Unity の RawImage の color と同じ見え方）
            colored = Image.new("RGBA", src.size, light + (255,))
            colored.putalpha(a)
            img.paste(colored, (x0 + 6, y0 + 6), colored)
            if k in new_ids:
                d.rectangle([x0 + tile - 26, y0, x0 + tile, y0 + 18], fill=(200, 40, 40))
                d.text((x0 + tile - 22, y0 + 1), "新", fill=(255, 255, 255), font=f_name)
            d.text((x0 + 1, y0 + tile + 3), name[:9], fill=(230, 230, 235), font=f_name)
            d.text((x0 + 1, y0 + tile + 22), k[:20], fill=(140, 140, 150), font=f_id)
        y += ((len(items) + cols - 1) // cols) * cell_h + 10
    os.makedirs(os.path.dirname(os.path.abspath(out_path)), exist_ok=True)
    img.save(out_path)
    counts = "・".join("%s %d" % (COLOR_NAME.get(c, "属性なし"), len(items)) for c, items in sections)
    print("書いた %s（%d 枚: %s。%dx%d）" % (os.path.relpath(out_path, root), total, counts, img.size[0], img.size[1]))
    missing = [k for k in cards if k not in keys]
    if missing:
        print("注意: 絵の無いカード " + ", ".join(missing))
    return 0


def main():
    ap = argparse.ArgumentParser(description="カードの絵を作る")
    ap.add_argument("keys", nargs="*")
    ap.add_argument("--all", action="store_true")
    ap.add_argument("--missing", action="store_true")
    ap.add_argument("--check", action="store_true")
    ap.add_argument("--offline", action="store_true")
    ap.add_argument("--tolerance", type=int, default=8)
    ap.add_argument("--credits", action="store_true", help="最後に gen_credits.py を実行する")
    ap.add_argument("--root", default=ROOT)
    ap.add_argument("--svg-dir", default=os.path.join(HERE, "art_svg"))
    ap.add_argument("--sheet", nargs="?", const="", default=None, metavar="OUT",
                    help="属性色で着色して属性ごとに並べた一覧の画像を作る（既定 logs/art_v08_contact_all.png）")
    a = ap.parse_args()
    if a.sheet is not None:
        return make_sheet(a.root, a.sheet or os.path.join(a.root, "logs", "art_v08_contact_all.png"))
    if not shutil.which("rsvg-convert"):
        print("NG rsvg-convert がありません")
        return 1
    rows = manifest(a.root)
    art = os.path.join(a.root, "EnergyChargeDuel", "Assets", "Resources", "CardArt")
    keys = list(rows) if a.all else list(a.keys)
    if a.missing:
        keys += [k for k in rows if not os.path.exists(os.path.join(art, k + ".png"))]
    if not keys:
        print("キーを指定してください（--all・--missing も使えます）")
        return 1
    bad = 0
    tmpdir = tempfile.mkdtemp()
    try:
        for k in keys:
            if k not in rows:
                print("NG  %s: art_manifest.tsv に行がありません（先に行を足すこと）" % k)
                bad += 1
                continue
            try:
                svg = svg_for(rows[k], a.svg_dir, a.offline)
                out = os.path.join(tmpdir, k + ".png")
                render(svg, out)
            except Exception as ex:
                print("NG  %s: %s" % (k, ex))
                bad += 1
                continue
            dst = os.path.join(art, k + ".png")
            if a.check:
                if not os.path.exists(dst):
                    print("NG  %s: 今の PNG がありません" % k)
                    bad += 1
                    continue
                mx, mean = alpha_diff(out, dst)
                ok = mx <= a.tolerance
                bad += 0 if ok else 1
                print("%s %s（アルファの差 最大 %d、平均 %.3f）" % ("OK " if ok else "NG ", k, mx, mean))
            else:
                os.makedirs(art, exist_ok=True)
                shutil.copyfile(out, dst)
                print("書いた " + os.path.relpath(dst, a.root))
    finally:
        shutil.rmtree(tmpdir, ignore_errors=True)
    if a.credits and not a.check and not bad:
        r = subprocess.run([sys.executable, os.path.join(HERE, "gen_credits.py"), "--root", a.root])
        bad += 1 if r.returncode else 0
    return 1 if bad else 0


if __name__ == "__main__":
    sys.exit(main())
