# v0.8b 実装レビュー C（QA・UX・ライセンス・AutoTest）

対象:
- 実装: docs/reviews/v08b_impl.md、Core/SettingsCodec.cs、View/SettingsStore.cs、DeckStore.cs（WriteAtomic・UserFileCandidates）、Screens.cs、BattleSetupScreen.cs、Bootstrap.cs（SetupTests・SettingsFileTests）
- 資料: SPEC §24・§25、CHANGELOG v1.3.1、README、HANDOFF §3c
- 絵と CREDITS: CREDITS 3 か所、art_manifest.tsv、v08_cards.tsv、tools/dev/art_svg

凡例: [必須] = 完了までに直す／[推奨] = 今回やるべき／[任意] = 余裕があれば。

## 0. コンテナで確かめたこと
- `gen_credits.py --check` は 3 か所とも一致。
  - spectre・smoking-orb・evil-book は各ファイルに 1 行ずつあり、haunting・poison-gas・death-note は 0 行。行の位置（CREDITS.md の 117・120・122 行目）も前と同じ。
  - manifest の source 列は、115 行すべてが `https://game-icons.net/1x1/<author>/<icon>.html` の形になっている。
- `make_card_art.py --check --offline --all` は 115 枚すべて OK。
  - art_svg の SVG は 115 個で、古い 3 つは消えている。
  - v08_cards.tsv の icon 列は新しい 3 つになっていて、dotnet の V8b-20 でも照合している。
- logs/v08b_cand_svg に、中身が 404 のファイルは残っていない（L-c 済み）。
- HANDOFF §3c に「PC にだけ残る未使用ファイル」の行がある（L-e 済み）。

## 1. 前回の指摘への対応
| 指摘 | 結果 |
|---|---|
| U-1 注記・SPEC・コメント | 済み。注記は `NoteDefault`「選んだデッキは次回も覚えています（「対戦開始」で保存。Esc で戻る）」。SPEC:337 の文と、Screens・BattleSetupScreen のコメントも直っている |
| U-2 起動 1 回だけ読む | 済み。`loaded` フラグで読み、`ShowBattleSetup` では playerKey を当てはめる前に LoadSetupOnce を呼ぶ |
| U-3 settings.bak を作らない | コードは済み（`WriteAtomic(path, text, null, false)`）。AutoTest の確認は下の [必須] C-1 を参照 |
| U-4 全例外を捕まえて警告 | 済み。SaveSetup は `catch (Exception)` で受けて LogWarning を出す。保存は StartBattle が true を返した後だけ |
| U-5 Esc・戻るでは書かない | 済み。SPEC §25 にも書かれている |
| U-6 準備画面の「対戦開始」だけで書く | 済み。ScreenRouter.StartBattle と StartAuto には入っていない。ランダムのときは空の値を書く |
| U-7 読み方の規則 | 済み（キーには大文字と `-` も使える。これは B の確定事項どおり）。version=2 は読むだけで書かない |
| U-8 失敗の見え方 | 済み。`[EnergyCharge]` で始まる 1 行で、型名とメッセージだけを出す（ToString は使わない）。起動 1 回につき 1 度。読めないときは Debug.Log。PlayerAutoTest の項目 7（例外行の正規表現）には一致しない |
| U-9 保存先は DeckStore.Dir | 済み |
| T-1 ファイルから復元されたことの確認と対照 | 済み。次の 4 つを確かめている: ResetForTest のあとの復元、ファイルを消すと既定、手で書いた BOM・CRLF のファイルが戻る、マイデッキ一覧から入る経路で CPU が戻る |
| T-2 確認を段階で分ける | 済み。「選ぶだけ」「対戦開始の前」では何も変わらない。対戦開始の後は `+settings.txt` だけで、中身を文字列で確かめている |
| T-3 読み取り専用 | 済み。属性は try/finally で戻す（ResetSettingsFile でも Normal に戻してから消す）。Windows では中身が変わらないことも見る |
| T-4 壊れたファイルを 1 件ずつ | 済み。12 件と version=2、同じ値なら書かないこと、それぞれで errors が増えないことを見ている |
| T-5 テストの順番と持ち越し | 済み。SetupTests の前後で消す。DeckUiTests・七色テスト・CPU 同士の対戦のあとに「settings.txt が無い」を確かめる |
| T-6 件数の表示 | 済み。表示は「user files unchanged (decks.txt・settings.txt, N paths)」になり、AppData の分も足した |
| L-a〜L-e | 済み（L-d は A の判断に任せる） |

## 2. 指摘
- **[必須] C-1 「settings.bak を作らない」を確かめる Expect が、必ず合格する形になっている。**
  - SetupTests の「after 対戦開始 only settings.txt is added」は、ファイルが無い状態での最初の保存。WriteAtomic は `File.Move` で済ませるので、bak はそもそも作られない。
  - bak ができうるのは、既にあるファイルを `File.Replace` で置き換える 2 回目以降の保存だけ。
  - その経路を通るのは、SettingsFileTests で手書きのファイルを書き戻す保存（CPU をランダムにして対戦開始）。ここでは中身しか見ていない。
  - 足すもの: その保存のあとに `settings.bak` と `settings.txt.tmp` が無いことの Expect を 1 行。
    - 例: `!File.Exists(Path.ChangeExtension(SettingsPath(), ".bak")) && !File.Exists(SettingsPath() + SettingsStore.TmpSuffix)`
  - Unity の Mono で `File.Replace(tmp, path, null, true)` がどう動くかは PC で初めてわかる（impl メモにもそう書かれている）。だから、この確認はビルド版で効く。
- [推奨] C-2 HANDOFF §3c の進捗で、「[ ] settings.txt の実装」が未完了のままになっている。実装済みに直し、残りを「B・C の実装レビュー → PC」にする。
- [任意] C-3 注記の文言:
  - 保存していたデッキが存在するのに無効（9 枚など）なときも、「前回のデッキが見つからないため」と出る。「前回のデッキが使えないため」にすると、どちらの場合にも合う。
  - 準備画面の注記は「次回も覚えています」のまま。読み取り専用や version=2 で保存できないときは、これが事実と違う。ただ、頻度は低く、ログは残るので許容する。
- [任意] C-4 前回の T-7（ビルド版で dark_pact の新しい絵を目で確かめる）は未対応。CardShowcase の闇は先頭 9 枚なので、dark_pact は入らない。手動確認の L-3 で見れば足りる。
- [任意] C-5 SPEC §25 に、次の 2 点を 1 文ずつ足すと実装と完全に一致する:
  - 形の悪い行（= が無い・キーの形が違う）は書き戻さない。
  - 保存していたデッキが使えないときは、下の注記で知らせる。

## 3. 判定
**[必須] 1 件（C-1）。** C-1 を足せば合格。
- 実装・資料・注記の文言は、前回の [必須]（U-1〜U-4、T-1〜T-3）と [推奨] をすべて満たしている。
- AutoTest に、上の C-1 以外の誤判定は見つからなかった。
- PC では次を確かめる:
  - Player AutoTest の 7 項目
  - [settings.txt] の節の読み取り専用（Windows）の行
  - report の paths の数
  - v08b_review_C §4 の手動確認 L-1〜L-4・S-1〜S-9
