# v0.8 カード絵のアイコン選びの基準（A）

対象: docs/v08_cards.tsv の icon 列（54 枚）。F は make_card_art.py で絵を作り、一覧画像（--sheet）で目視確認する。
1. **実在**: GitHub の game-icons/icons に `author/icon.svg` があること。v08_cards.tsv の 54 個はすべて、リポジトリのファイル一覧（2026-12-01 取得）で存在を確認済み。
2. **重複なし**: art_manifest.tsv の icon 名と同じものは使わない（確認済み: 0 件）。v08 の中でも重複 0。
3. **予約**: 属性アイコン用に lorc/rock・lorc/peaks（土）、lorc/evil-moon・lorc/batwing-emblem（闇）を残し、カードには使わない。
4. **似た形を避ける**: 既存のゴーレム系（rock-golem・stone-bust・robot-golem）、竜（dragon-head）、海蛇（sea-serpent）、触手（tentacle-strike）、狼（wolf-head）と似る絵は使わない。
   - 例: 土の切り札は竜ではなくマンモス（delapouite/mammoth）。無属性の大型は機械ではなく仮面（lorc/iron-mask）。水の最上位は魚型（delapouite/fish-monster）。心喰らいは触手の脳ではなく lorc/psychic-waves。
5. **同じ色の中で形を散らす**: 土は「人（小人・採掘者）／動物（亀・羊・アルマジロ・マンモス）／岩・建物（石塔・石壁・落石・地割れ）／道具（石斧・ハンマー）」に分けた。闇は「獣（蝙蝠）／人影（刺客・盗賊・騎士兜）／霊（亡霊）／死（墓・鎌と小さな髑髏・死神・王冠の髑髏）／呪い（星・煙・邪悪な本）」に分けた（v0.8b で夜の囁き・瘴気・闇の契約の絵を差し替え、髑髏の図柄を 5 枚から 2 枚に減らした）。
6. **属性の印象**: 土は重い・硬い・地面のモチーフ、闇は夜・死・呪い・盗みのモチーフにする。光や水と取り違えやすい明るいモチーフ（翼・太陽・水滴）は避けた。
7. **小さくても読める**: 手札の縮小表示（約 96px）で形がわかるもの。細い線・文字・細かい模様のアイコンは避ける。
8. **作者**: lorc と delapouite を優先した（線の太さがそろう）。例外は darkzaitzev/hooded-assassin と skoll/pegasus の 2 枚。CREDITS には gen_credits.py が自動で作者を足す。
9. **要目視**: 顔のアイコン（dwarf-face と既存の wizard-face・monk-face）、delapouite/giant と rock-golem は、一覧画像で区別できるかを F と C が確かめる。区別できなければ、同じ意味の別アイコンに替え、tsv と manifest の両方を直す。
10. 差し替えたときは v08_cards.tsv の icon 列を正本とし、manifest の source は `https://game-icons.net/1x1/{author}/{icon}.html` の形で生成する。
