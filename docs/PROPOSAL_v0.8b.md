# v0.8b 変更案（v1.3.1）— v0.8 で見送った 2 件

依頼（2026-12-02 00:51）: 「次回（v0.8b）に回したもの の調整、実装をお願いします」
対象は v0.8 の完了報告で v0.8b に回した 2 件。

## 1. 闇のカードの絵の重複（v08_code_C A-a）
闇の 16 枚のうち、どくろの図柄が 5 枚（night_whisper・miasma・soul_reaper・dark_pact・necros）、死神が 2 枚（soul_reaper・death_sentence）あり、手札の大きさでは見分けにくい。

### 案: 3 枚の絵を差し替える（どくろ 5 → 2）
| カード | 効果 | 今の絵 | 新しい絵 | 理由 |
|---|---|---|---|---|
| night_whisper 夜の囁き | 手札破壊 1＋1 ドロー（スペル） | lorc/haunting（どくろ顔の霊） | **lorc/spectre**（叫ぶ亡霊、どくろなし） | 「囁き」に近い霊の姿。shadow_familiar（こうもり）、mind_eater（念波）と形が違う |
| miasma 瘴気 | 相手ユニット全体に 1 ダメージ＋1 ドロー | lorc/poison-gas（どくろの雲） | **lorc/smoking-orb**（立ちのぼる煙） | 「瘴気」そのもの。闇に煙の絵は他に無い |
| dark_pact 闇の契約 | 2 ドロー＋1 ダメージ | lorc/death-note（どくろの本） | **lorc/evil-book**（顔のある邪悪な本） | 「契約の書」の意図を残し、どくろを外す。水の wisdom_tide（open-book）とは形も色も違う |

- 残すもの: necros（冥王ネクロス、王冠のどくろ。デッキ「深淵の呪い」「腐葉の巨獣」のキーカードで象徴的）、soul_reaper（大鎌）。soul_reaper と death_sentence の死神の重なりは、「大鎌と小さなどくろ（横長）」と「フードの人物（縦長）」で輪郭が違うので許容する（レビュー A-1 で記述を訂正）。
- 3 つとも game-icons.net の lorc（CC BY 3.0）。作者は増えないので CREDITS の作者一覧は変わらない（アイコンの行だけ変わる）。
- 作業: art_manifest.tsv と docs/v08_cards.tsv の icon 列を更新 → make_card_art.py で SVG を取得して PNG 3 枚を作り直す → gen_credits.py で CREDITS 3 か所 → 全 115 枚の一覧（logs/art_v08_contact_all.png）を作り直して目視。
- 使わなくなった SVG 3 つ（tools/dev/art_svg/lorc/haunting・poison-gas・death-note）はコンテナでは消す。PC の削除は権限が要るので、`tools/dev/art_svg/_to_delete/` に移すかそのまま残すかはレビューで決める。
- 候補の比較画像: logs/v08b_icon_candidates.png（28 候補）。

## 2. 対戦の準備画面の選択をファイルに保存（v08_round2 S-3、round2_B の案）
今は「起動している間だけ」覚える（ScreenRouter.SetupPlayer / SetupCpu の static）。

### 案
- 保存先: `DeckStore.Dir` の `settings.txt`（decks.txt と同じ場所。OverrideRoot に従うので AutoTest はユーザーのファイルに触れない）。PlayerPrefs は使わない。
- 形式（UTF-8、BOM なし、LF）:
  ```
  # EnergyChargeDuel settings
  version=1
  setup.player=<キー>   （プリセットは preset:<id>、マイデッキは user:<id>。今の ScreenRouter のキーそのまま）
  setup.cpu=<プリセット id。ランダムは空>
  ```
  知らないキーの行は読み飛ばし、書き戻すときも残す（将来の設定の追加に備える）。
- 読む: 準備画面を最初に開くとき（static が null のとき）に 1 回だけ。読めない・壊れている・キーが無効なときは今の既定（プリセットの先頭／ランダム）に戻す。壊れたファイルは上書きしてよい（設定は失っても困らないので、decks.txt のような退避はしない）。
- 書く: 「対戦開始」を押したとき（選択が確定したとき）だけ。DeckStore の一時ファイル → 置換の書き方（WriteAtomic 相当）を使う。書けないときは警告ログだけ出してゲームは続ける（AppData への切り替えは decks.txt に従う＝同じ Dir）。
- 削除されたマイデッキや無効なデッキを指していたら、今の v0.8 の処理（プリセットの先頭に戻す）がそのまま働く。
- SettingsStore（View 内の小さな static クラス）として DeckStore とは別ファイルにする。DeckStore.UserFileCandidates に settings.txt を足し、AutoTest の「ユーザーのファイルが変わらない」の検査対象に入れる。
- AutoTest:
  - 「選択がファイルに書かれない」の確認を「Dir に増えるのは settings.txt だけ、decks.txt は変わらない」に変える。
  - 保存 → static を null に戻す → 準備画面を開く → 同じ選択が復元される。
  - 壊れた settings.txt（でたらめな中身、BOM 付き、知らないキー、無効なデッキ ID）で例外が出ず既定に戻る。知らないキーの行は書き戻しで残る。
  - 書き込み不可（読み取り専用）でも対戦が始まる。
- SPEC §24 と CHANGELOG を更新。GameVersion 1.3.1。

## 3. 範囲外
- 型の内訳（中速 2 種）の見直しはデッキの変更とバランスの回し直しが要るので今回は入れない（必要なら別の依頼で）。
- カードの性能・デッキの中身は変えない（baseline は変わらないはず。check_all で確かめる）。

## 4. 担当
- メイン: 実装（絵・資料・SettingsStore・AutoTest）、check_all、PC 転送と照合、PC での Build＋Player AutoTest。
- レビュー: A（デザイン・絵の選定）、B（Unity・C#・ファイル保存の設計）、C（QA・UX・ライセンス・AutoTest）。

## 5. 確定事項（レビュー A・B・C を反映。3 人とも条件付き承認）
### §1 絵
- 3 枚の差し替えは案のとおり（A 承認、C ライセンス確認済み）。実施済み: manifest・v08_cards.tsv・PNG 3 枚・CREDITS 3 か所・logs/art_v08_contact_all.png・v08_icon_guide.md（A-2）。
- 使わなくなった SVG 3 つ: コンテナでは削除。PC ではそのまま残し（害なし。make_card_art は manifest の行しか開かない）、HANDOFF に「消してよい未使用ファイル」と書き、削除してよいか利用者に 1 回だけ尋ねる（A-4・C・B O-1）。`_to_delete` は作らない。
- [推奨 B R-9] v08_cards.tsv の icon 列と manifest の照合を dotnet テストに足す。
- 手動確認: グレースケール／色覚フィルタで miasma（煙）が炎と見分けられるか（A-3）。game-icons.net のページを PC のブラウザで確認（C L-1）。

### §2 選択の保存（B M-1〜M-6・C U-1〜U-4・T-1〜T-3）
- **解析は Core/SettingsCodec**（Unity 非依存の純粋関数。dotnet でテスト）、ファイルの読み書きは View/SettingsStore（B R-1）。
- **形式**: `key=value` の行。`#` 始まりはコメント。最初の `=` で分け、前後の空白を除く。キーは `^[A-Za-z0-9_.\-]+$`、合わない行と `=` の無い行は書き戻さない。重複は後勝ち。既知のキー（version・setup.player・setup.cpu）はその位置で置き換え、知らないキーとコメントは順序を保って残す。`version` が無ければ 1。2 以上なら読むだけで保存しない（B R-2・R-3）。
- **文字コード**: 厳密な UTF-8 で読み、先頭の BOM を除き CRLF/CR を LF に。BOM 付き・CRLF の正しいファイルは**読める**。不正な UTF-8 か 64KB 超は破棄して既定（B M-3）。書きは BOM なし・LF。
- **読み込み**: SettingsStore の「この起動で読み込み済み」フラグで 1 回だけ。`ScreenRouter.ShowBattleSetup` の playerKey 上書きより前で `LoadSetupOnce()`（先に DeckStore.EnsureInit）。値は SetupPlayer/SetupCpu に入れるだけで、検証は既存の InitSelection に任せる。残っている settings.txt.tmp は消す。テスト用に `ResetForTest()`（B M-1・R-5、C U-2）。
- **書き込み**: 準備画面の「対戦開始」で `ScreenRouter.StartBattle` が true を返した後だけ。「もう一度」・Esc・「戻る」では書かない。前回と同じ値なら書かない（B R-4、C U-5・U-6）。DeckStore.WriteAtomic のオーバーロード（bakPath = null、テスト用フラグを使わない）で書き、**settings.bak は作らない**（B M-2、C U-3）。
- **失敗**: 全例外を捕まえて false を返し、`[EnergyCharge]` で始まる 1 行の LogWarning（型名とメッセージだけ。LogException・ToString は使わない）。起動 1 回につき 1 度（B M-4、C U-4・U-8）。
- **保存先**: 必ず DeckStore.Dir。UserFileCandidates は各フォルダ × (decks.txt, settings.txt)＋AppData のフォールバック先、重複除去（B M-6・R-7）。
- **画面の文言**: 準備画面の注記を「選んだデッキは次回も覚えています（対戦開始時に保存）」の趣旨に直す（C U-1）。保存していたデッキが無くなって既定に戻ったときは、下の欄に 1 行知らせる（A U-1、任意）。
- **AutoTest**（B M-5、C T-1〜T-3）:
  - SetupTests の先頭で settings.txt を消し ResetForTest（OverrideRoot 配下であることを確かめてから）。
  - 選ぶだけの段階は「Dir は何も変わらない」のまま。対戦開始の後は「増えたのは settings.txt だけ、decks.txt 不変、bak・tmp 無し、中身が正しい（文字列で確認、BOM なし・LF）」。
  - 復元: ResetForTest → 準備画面で保存した組み合わせが戻る。対照として、ファイルを消すと既定。手で書いた別の組み合わせ（BOM 付き・CRLF を含む）が戻る。マイデッキ一覧の「このデッキで対戦」経路でも CPU が戻る。ランダムの往復。
  - 壊れたファイル（不正な UTF-8、でたらめな中身、無効なデッキ ID）は 1 件ずつ既定に戻ることを確認。知らないキーの行は保存後も残る。
  - 読み取り専用: finally で属性を戻す。StartBattle が true、例外の行が無い。中身が変わらないことは Windows でだけ確認。
- SPEC は v0.8b の小さな節（§25）を足す。README の保存の説明にも settings.txt を足す。GameVersion.Number = "1.3.1"（Label は v1.3 のまま）。
