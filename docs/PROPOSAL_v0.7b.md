# v0.7b 変更案 — 開発ツールの残り（v0.7 で次回に回したもの）

依頼（2026-12-02 01:34）: 「まずはv0.7b のツール群をお願いします」
対象: PROPOSAL_v0.7.md §8「v0.7b（次回）」と HANDOFF に残っていた 6 件。ゲームのルール・カード・デッキは変えない（baseline は変わらない）。GameVersion は 1.3.1 のまま（ゲーム本体の変更が無いため。CHANGELOG には「開発ツール v0.7b」として記録する）。

## 1. T4 配布パッケージ（`EnergyCharge/Package Release`）
- 前提チェック（どれかが NG なら作らない）: `Build_Unity6/EnergyChargeDuel.exe` がある／ProjectValidator のエラー 0／`logs/autotest_player/summary.txt` が今の GameVersion で PASS かつビルドより新しい（古ければ「T3 を先に」と出す）。
- 入れるもの（release.md §5 の「入れるものリスト」をコードにする）: exe、`*_Data/`、ビルドが出した `*.dll`、`MonoBleedingEdge/`、`CREDITS.txt`（docs の正本）、`licenses/OFL.txt`・`CC-BY-3.0.txt`、`README_PLAYER.txt`（§6）。
- 外すもの: `UserDecks/`、`decks.*`、`settings.txt`、`logs/`、`autotest*/`、`*.log`、`*.pdb`、`*_DoNotShip/`。
- 出力: `releases/EnergyChargeDuel_v<版>_<yyyyMMdd>.zip`（中は `EnergyChargeDuel_v<版>/` の 1 フォルダ）と `…_manifest.txt`（相対パス・サイズ・SHA-256、合計、作った日時、GameVersion）。同名があれば `_2` を付ける（上書きしない）。
- 選別の規則（どのパスを入れるか）は Unity 非依存の純粋関数 `ReleaseRules`（EnergyCharge.Sim か Core.Validation の隣。置き場所はレビューで決める）にして dotnet でテストする。zip の作成は System.IO.Compression（エディタ）。
- 完成したら zip の中身を読み直し、manifest と一致すること・外すものが入っていないことを確かめてからダイアログで報告する。
- release.md の §5 を「T4 を実行し、ダイアログと manifest を確認」に書き換える。releases/ は転送・同期の範囲外（.gitignore 相当、sync_common の SCOPE に入れない）。

## 2. T1 カードカタログ（`EnergyCharge/Tools/Card Catalog`）と docs/cards.csv
- EditorWindow: 全カードを表で表示（ID・名前・属性・コスト・種類・攻撃/体力・キーワード・効果文・絵の有無・manifest の作者/アイコン・プリセット 14 種での採用枚数の合計と採用デッキ数）。属性・種類で絞り込み、名前・効果文で検索、列の並べ替え。「検証」で ProjectValidator を回し、問題のある行を赤くする。行をクリックするとカードの絵を右に大きく表示。
- `docs/cards.csv`（UTF-8 BOM 付き：Excel で開けるように。列は上と同じ）を生成する。生成は Unity 非依存の `CardCatalog.ToCsv()`（Sim か Core）で、エディタの「CSV に書き出し」ボタンと dotnet の `Tests.dll --catalog <path>` の両方から同じ関数を呼ぶ。
- check_all に「docs/cards.csv が最新か」の確認を足す（gen_credits --check と同じ考え。古ければ NG で再生成の方法を出す）。

## 3. チェックリスト 2 つ（docs/checklists/）
- `new_screen.md`: 画面を追加する手順（ScreenRouter・ReturnTo・ModalStack・ESC・フォントの最小サイズ 18/22・属性を色だけで示さない・AutoTest のスクショと Expect・座標の重なりの計算・SPEC §14 の更新）。v0.6〜v0.8 の BattleSetupScreen・DeckEditScreen の実例を参照先にする。
- `version_upgrade.md`: Unity エディタの更新手順（v0.5 の実績から: バックアップ、Hub でのインストール先 D:\Unity\インストール場所、ProjectVersion、refs6 の更新、CREDITS のエンジン表記、Validate・T3・baseline の確認、ロールバック）。
- DEVELOPMENT.md の手順の表から 2 つにリンクする。

## 4. 組ごとの seed（BalanceSim）
- 今は全組を通しで seed++ するため、デッキを 1 つ足す・並びを変えると、関係ない組の試合もすべて変わる。比較がしにくい。
- 案: `SimConfig.SeedMode { Sequential（既定・今のまま）, PerPair }` を足す。PerPair では各組の seed を `Hash(cfg.Seed, deckA.Id, deckB.Id)`（FNV-1a など、プラットフォームで変わらないもの）から作り、組の中で +k。
- 既定は Sequential のまま（baseline_v06・v08 と check_all はそのまま一致）。エディタの T2 ウィンドウに「組ごとの seed」のチェックを足し、dotnet の `--balance` に `--per-pair-seed` を足す。ConditionHash に SeedMode を含める（違う方式の結果を比較しない）。
- テスト: PerPair で、デッキを 1 つ足しても既存の組の結果が 1 行も変わらないこと／並び順を変えても同じ組の結果が同じこと。

## 5. AutoTest にクレジット画面のスクショ
- タイトル →「クレジット」を開いて `23_credits.png` を撮る。Expect: 本文に `Icons made by` と作者 5 人の名前、`CC BY 3.0`、`M PLUS` が含まれる／スクロールの末尾まで行ける。release.md §4 の「クレジット画面は手で確認」の注記を外す。

## 6. README_PLAYER.txt のひな形
- 正本は `docs/README_PLAYER.txt`（プレイヤー向け。短く）。内容: 起動のしかた、遊び方の要点（チャージ→支払い、勝ち方）、操作（クリック・右クリック・ESC）、マイデッキと settings.txt の保存先、旧版からの引き継ぎ（UserDecks フォルダをコピー）、クレジットとライセンスの場所、版。
- 版の行は `{VERSION}` を T4 が GameVersion.Number で置き換える。
- ProjectValidator に「README_PLAYER.txt がある」（警告）を足すかはレビューで決める。

## 7. 範囲外
- ゲームのルール・カード・デッキ・画面（クレジットのスクショ以外）。v0.6 で見送った小改善（右側リストの差分更新など）。CPU の重みの整理。

## 8. 担当
- 実装: E（エディタツール T4・T1・T2 のチェック・AutoTest のスクショ）、D（ReleaseRules・CardCatalog・SeedMode と dotnet テスト・check_all）、メイン（チェックリスト・README_PLAYER・DEVELOPMENT・release.md・CHANGELOG・HANDOFF、PC での確認）。
- レビュー: B（Unity・C#・エディタ API・zip）、C（QA・配布物の中身・ライセンス・資料）、D' （Sim と seed の設計、回帰）。

## 9. 確定事項（レビュー B・C・D を反映。3 人とも条件付き承認。詳細と行番号は docs/reviews/v07b_review_[B-D].md）
### 9.1 置き場所
- ReleaseRules・CardCatalog は **Sim アセンブリの `Scripts/Sim/Tools/`**（asmdef は足さない。D M-5）。純粋関数で、入力は相対パスの一覧・文字列で受け、ファイルの読み書きとハッシュはエディタと Tests.dll が行う。Core は変えない（例外: ValidationIssue に省略可の `CardId` を足す。B-T1-3。既存の出力は変えない）。
- Sim がプレイヤーに入っている点（B-T4-10）は既知とし、Editor 専用化は別の版（D O-4）。

### 9.2 T4 配布パッケージ
- 選別は **許可リスト＋除外リスト＋どちらにも当たらなければ NG（fail-closed）**。`Include / Exclude / Unknown` を返し、Unknown が 1 つでもあれば zip を作らず一覧を出す（B-T4-2、C M-1）。パスは `/` 区切り、大文字小文字を区別しない。
  - 許可（ビルド直下）: `EnergyChargeDuel.exe`、`UnityCrashHandler64.exe`、`EnergyChargeDuel_Data/`、`MonoBleedingEdge/`、`D3D12/`、直下の `*.dll`、`CREDITS.txt`、`licenses/OFL.txt`・`licenses/CC-BY-3.0.txt`。
  - 除外（どの深さでも）: `UserDecks*/`、`decks.*`、`settings.txt*`、`logs/`、`autotest*/`、`*.log`、`*.pdb`、`*_DoNotShip/`、`*_BackUpThisFolder_ButDontShipItWithYourGame/`、`*.tmp`、`*.old`、`.probe`、`Thumbs.db`、`desktop.ini`、`crash*`。
  - 必須（無ければ NG）: 2 つの exe、`_Data/`、`UnityPlayer.dll`、`MonoBleedingEdge/`、`CREDITS.txt`、licenses 2 つ、README_PLAYER.txt（C M-2）。
- **ビルドの識別**: `BuildWindowsCore` の成功時に `logs/last_build.txt`（guid・buildEndedAt UTC・GameVersion）を書く。PlayerAutoTest は summary.txt に `build: <guid>` を足す。T4 は summary の 1 行目 PASS・version 一致・build guid 一致を見る。時刻は比べない（B-T4-3、C M-3）。判定は ReleaseRules の純粋関数で dotnet テスト（古い・版違い・FAIL・無し）。
- 前提: `ProjectValidation.RunAndLog()` のエラー 0（B-T4-5）、`Build_Unity6/CREDITS.txt`・`licenses/*` が docs の正本とバイト一致（違えば「ビルドからやり直し」）。zip に入れるのは Build_Unity6 側のファイル。実行中ガード（PlayerAutoTest.Running・Play 中）とキャンセル可能な進捗バー（B-T4-9）。
- 書き出し: `releases/<名前>.zip.tmp`（CreateNew）→ 閉じて読み直し照合（件数・パス・サイズ・SHA-256・除外が無い・必須が全部ある）→ 本名に改名 → manifest を最後に書く。失敗したら tmp を消す。`_2` 付番は zip と manifest の両方が無い番号（B-T4-7）。エントリ名は `EnergyChargeDuel_v<版>/` ＋ `/` 区切り（B-T4-4）。`ZipFile.CreateFromDirectory` は使わない。
- README_PLAYER.txt は Build_Unity6 に書かず zip のエントリに直接書く。`{VERSION}` だけ置き換え、残ったプレースホルダが無いことを確認（B-T4-8、C M-2）。
- manifest: 相対パス（zip 内のトップフォルダを含む）・サイズ・SHA-256（Ordinal 順、UTF-8）、zip 自身のサイズと SHA-256、外したファイルとその規則、build guid、Validate の結果（C R-1）。
- System.IO.Compression は netstandard 2.1 で参照不要の見込み。実装後に PC で最初にコンパイルを確かめる（B-T4-6）。

### 9.3 T1 カードカタログと cards.csv
- `CardCatalog.Build(cards, decks, artManifestTsv, cardArtFiles)` → 行、`ToCsv(rows)`（B-T1-4）。
- 列（この順）: `id, name, color, cost, type, attack, health, keywords, text, art, art_author, art_icon, preset_copies, preset_decks`。attack/health は別の数値列（スペルは空欄。C M-4「3/2」が日付になる対策）。keywords は `Rules.KeywordNames` の日本語を ` / ` で連結。text は改行を ` / ` に置き換え。art は `yes`/`no`。採用枚数は `DeckDefinitions` の全件（LegacyDecks は数えない）。トークンも含め、type 列で区別する。
- 書式: 先頭に BOM 1 回、改行は **CRLF 固定**（Excel 向け。Environment.NewLine・AppendLine は使わない）、RFC 4180 の引用、数値は InvariantCulture、行は `CardDatabase.All` の順。先頭が `= + - @` のセルは先頭に `'` を付ける（C M-4）。書き込みは `new UTF8Encoding(false)`。検証の結果は CSV に入れない。
- 正本は `dotnet out/Tests.dll --root . --catalog docs/cards.csv` で作る。check_all の 3 段で作り直して `cmp`（D M-6）。エディタの「CSV に書き出し」は既定で `logs/cards.csv` に書き、docs/cards.csv と一致するかを表示する（B-T1-5）。
- EditorWindow は `TreeView<int>`・`TreeViewItem<int>`・`TreeViewState<int>`・`MultiColumnHeader`（非ジェネリックは Unity 6.3 で Obsolete。B-T1-1）。集計は OnEnable と再読み込みのときだけ、検証は delayCall、絵は 256px まで（B-T1-6）。
- 引数の解析（Program.cs）に `--catalog`・`--per-pair-seed` を足し、`--catalog` は単体テストより前に return（D M-4）。
- add_card.md・add_effect.md に cards.csv の作り直しを入れる（C M-5、D O-5）。

### 9.4 組ごとの seed
- `BalanceSim.PairSeed(int seed, string a, string b)`（public static）: FNV-1a 32bit、入力は `"ecd-pairseed-v1"` の UTF-8 → seed の LE 4 バイト → A の UTF-8 長さ 4 バイト＋本体 → B も同様。`base = 1 + (int)(h % 0x7FFF0000u)`、組の k 試合目（k=0 から）は `base + k`。PerPair では GamesPerPair ≤ 65535（D M-1、B-S-1）。`string.GetHashCode` は使わない。固定値テストを入れる（実装者が計算し、レビュー側は別実装で検算。D O-6）。
- ConditionHash は **Sequential のとき入力を 1 文字も変えない**。PerPair のときだけ `seedmode=perpair;alg=fnv1a32-v1` を足す（D M-2）。変更前後で Presets・Legacy のハッシュが同じことを確認。
- 比較の範囲は**最小案**（D M-3 (a)）: 組ごとの seed だけ入れ、デッキの一覧が違えば Markdown は今のまま「比較不可」。組ごとの比較は CSV の pair 行を見る。この限界を SPEC に書く。
- SimReport の Markdown の seed 説明を出し分け、CSV の meta に SeedMode（無ければ Sequential として読む）（D M-4）。エディタの T2 にチェック、dotnet に `--per-pair-seed`。
- テスト: PerPair でデッキを足しても既存の組の試合が同じ／並べ替えても同じ組の試合が同じ／Sequential の結果と baseline_v06・v08 は不変。

### 9.5 クレジットの AutoTest
- `CreditsPanel.Show` が Handle（Body・Scroll・Root）を返す。タイトルの「クレジット」ボタンを `onClick.Invoke()` で押して開く（01_title の直後）（B-AT-1）。
- Expect: `Icons made by` の行・`CC BY 3.0`・`M PLUS`・`Copyright 2016 The M+ Project Authors.` がある／アイコン行の作者が全員 `Icons made by` に出ている（自己整合。作者名は直書きしない）／本文が `Resources.Load<TextAsset>("Credits")` と同じ（B-AT-2）。
- 末尾: レイアウトを確定し 1 フレーム待ってから、Content の高さ > Viewport／`verticalNormalizedPosition = 0` で末尾の位置が合う（誤差 1px）／`characterCountVisible` が足りている。スクショ `23_credits_top`・`24_credits_end`。閉じてパネルが消えたことを確認（B-AT-3、C M-7）。

### 9.6 資料
- README_PLAYER: zip を展開してから起動する、AppData の正しいパス（`%USERPROFILE%\AppData\LocalLow\CardGameWork\EnergyChargeDuel\UserDecks\`、マイデッキ一覧の「保存先：」に出る）、山札切れ（自分のドローのときだけ負け）と速攻の例外（C M-9）。SmartScreen・終わり方・ログの場所は推奨（C R-5）。CRLF で保存。
- version_upgrade.md: **版とインストール先はユーザーが選ぶ（作業フォルダの外に入れるため）。容量を伝えて許可を取る**（C M-8）。
- CHANGELOG の見出しは `## v1.3.1 (v0.7b) — 開発ツール` を先頭に足す（C M-10）。同じ版でもビルドの中身（AutoTest）が変わることを一言書く（C O-4）。
- new_screen.md に「既存の HowTo・クレジットは ESC 未対応」（B-AT-4）。

### 9.7 完了条件（C M-6）
- コンテナ: check_all 全段 OK、ReleaseRules・CardCatalog・PairSeed のテストを追加、baseline 不変。
- PC: T3 合格（23・24 のスクショを目視）→ T4 を実行（ダイアログと manifest）→ テスト用の UserDecks をビルドの横に置いても zip に入らない → zip を `releases\_extract_test\` に展開して起動を確認（版・クレジット）→ 展開先を消す → 前提 NG（summary が古い）で作らない → T1 の表示と CSV の一致。
