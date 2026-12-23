# チェックリスト: カードの追加・調整（W1）

- **いつ使うか**: 既存の効果（EffectKind）とキーワードの組み合わせで、カードを足す・数値を変える・プリセットを変えるとき。新しい効果やキーワードが要るなら先に `add_effect.md`。
- **完了条件**: 下の全項目にチェックが付き、`bash tools/dev/check_all.sh` がすべて OK、`EnergyCharge/Validate Project` でエラー 0。
- 前提: 変更案は 3 者レビューと相互レビューを済ませている（`docs/templates/review_prompts.md`）。

## 1. 定義
- [ ] `Assets/Scripts/Core/CardDatabase.cs` に `Unit(...)` / `Spell(...)` で定義を書いた。ID は英語の snake_case、表示名は日本語、`ArtKey` は ID と同じ。
  - 完了条件: ID が重複していない。コスト 0〜10、ユニットは体力 1 以上。対象を取る効果は 1 つまで。吸収と貫通を両方持たない。
  - 確認: `cd dotnet && bash build_tests.sh && dotnet out/Tests.dll`（DATA-01 が合格。DATA-01 のカード総数の期待値も直す）
- [ ] 効果文が日本語で正しく出る（英字の enum 名が出ていない）。
  - 確認: `EnergyCharge/Validate Project`（効果文の検査）。カタログでも目視。

## 2. 絵
- [ ] game-icons.net（CC BY 3.0）からアイコンを選び、作者・アイコン名・URL を控えた。
- [ ] 256x256 の白い PNG に変換して属性色で着色し、`Assets/Resources/CardArt/<artKey>.png` に置いた（`tools/dev/make_card_art.py` があれば使う。取得した SVG は保存する）。
  - 完了条件: 寸法 256x256、背景が透明、色が属性色。取り込み設定は CardArtPostprocessor が自動でそろえる。
- [ ] `docs/art_manifest.tsv` に 1 行足した（`key	author	icon	source	license`、タブ区切り。license は `CC BY 3.0`）。

## 3. クレジット
- [ ] `python3 tools/dev/gen_credits.py` で CREDITS 3 か所（`docs/CREDITS.txt`、`docs/CREDITS.md`、`Assets/Resources/Credits.txt`）を生成し直した。手で書かない。
  - 完了条件: 冒頭の「Icons made by …」に新しい作者が入っている。
  - 確認: `EnergyCharge/Validate Project`（manifest と CREDITS の一致、CC BY 3.0 の表記）

## 4. デッキ（プリセットに入れるとき）
- [ ] `Assets/Scripts/Core/DeckDefinitions.cs` を直した。各 40 枚ちょうど、同じカード 3 枚まで、トークンは入れない。
  - 確認: dotnet テストの DATA-02、`EnergyCharge/Validate Project`（プリセットの有効性）
- [ ] デッキ説明（タイトルの切り札の欄）がはみ出していない。確認: エディタの Play で目視。

## 5. CPU
- [ ] CPU が新しいカードを使うか確かめた（使われないなら `AI/CpuPlayer.cs` の評価を足す。W9）。
  - 確認: シミュレーションの `usage played/charged` の行で、使用数が 0 でない。

## 6. バランス
- [ ] 速い確認: `EnergyCharge/Tools/Balance Simulation`（1 組 100 戦）または dotnet のシミュレーション。
- [ ] 判断用: 1 組 400 戦。判定は全デッキ OK（総合勝率 35〜65%、全体の先攻勝率 40〜60％）、例外 0、上限到達 0。
  - 確認: `logs/balance/balance_*.md` の判定と、前回との差分。勝率の正本は dotnet の結果。
- [ ] 調整は最大 2 回。結果は CHANGELOG のその版の節に書く。

## 7. 仕上げ
- [ ] `docs/SPEC.md` のカード・デッキの記述（§11・§12）を直した（ルールが変わったときだけ）。
- [ ] `docs/CHANGELOG.md` に追加・調整したカードとシミュレーションの数値を書いた。
- [ ] `docs/cards.csv` を作り直した: `dotnet dotnet/out/Tests.dll --root . --catalog docs/cards.csv`（カード・効果文・プリセットのどれかを変えたら必ず。忘れると check_all の 3 段が NG。v0.7b）。
- [ ] `bash tools/dev/check_all.sh` がすべて OK。
- [ ] PC に転送し（`docs/DEVELOPMENT.md` §5）、エディタで `EnergyCharge/Run AutoTest (Play Mode)` が `errors=0`。
- [ ] 配布するなら `release.md` へ進む。
