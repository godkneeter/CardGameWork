# v0.7b 実装メモ（開発ツール: T4・T1・組ごとの seed・クレジットの AutoTest）

対象: docs/PROPOSAL_v0.7b.md の §1・§2・§4・§5 を、§9.1〜9.5 と §9.7 のうちコンテナ側の確定事項どおりに実装した。
日付: 2026-12-02　作業コピー: /home/claude/work（PC への転送はメインが行う）
資料（README_PLAYER・チェックリスト・SPEC・CHANGELOG・HANDOFF・DEVELOPMENT・release.md）には手を入れていない。生成物の docs/cards.csv だけ作った。

## 結果
- `bash tools/dev/check_all.sh` → **CHECK_ALL OK**
  - 1. netstandard2.1（Core・AI・Sim）OK、2. Unity 6（Core・AI・Sim・View×2・Editor）OK（警告 0）
  - 3. 単体テスト passed 160, failed 0。gen_credits・**cards.csv 一致**、test_sync 26/26
  - 4. シミュレーション OK、4b. §9.4 FAIL 0・注意 0
  - 5. baseline 照合 OK（v06 回帰 9200 試合・v08 34600 試合、全行一致）＝ **baseline 不変**
  - 6. 資料の古さは警告 10 件（DEVELOPMENT・release.md・version_upgrade.md の書きかけのパス。資料はメインの担当なので触っていない）
- cards.csv の鮮度確認が働くことも確かめた（docs/cards.csv に 1 バイト足すと「古い」と判定し、作り直しのコマンドを出す。確かめた後に元に戻した）。
- Editor のコードは check_all の 2 段（net8.0 の参照）でコンパイルしている。T4 の zip・SHA-256 の API（ZipArchive・ZipArchiveMode・CreateEntry・LastWriteTime・SHA256.Create・TransformBlock・BitConverter・File.Move）は、**netstandard.dll だけ**でスタブをコンパイルして通ることを別に確かめた（B-T4-6、D R-6）。

## 作業開始時の状態
作業コピーには、この前に途中まで進んだ実装（02:06〜02:09 の更新。§9 の確定前の版に沿ったもの）が残っていた。Program.cs が未実装の `RunCatalog`・`RunV07bTests` を呼んでいて、check_all の 3〜5 段がビルド失敗の NG だった。これを §9.1〜9.5 に合わせて直し、足りない部分を足した。違っていた主な点:
- PairSeed の範囲が `h % (int.MaxValue - 100000)`、上限が 100000 試合だった → §9.4 の `1 + (h % 0x7FFF0000u)`・65535 試合に直した（固定値もこの式で計算）。
- CSV の meta に `SeedMode` を常に書いていた → **PerPair のときだけ**書くようにした（Sequential の出力を 1 バイトも変えないため）。
- CardCatalog の列が日本語の見出し・「トークン」列・キーワードを「・」でつなぐ・行を ID 順にする形だった → §9.3 の英語の列名 14 列・type 列で区別・` / ` でつなぐ・`CardDatabase.All` の順に直した。
- ReleaseRules: 除外の `settings.txt*`・`crash*` と、必須の `UnityCrashHandler64.exe` が無かった。README_PLAYER をビルド直下で「入れる」にしていた。改行を CRLF に変えていた。manifest のパスにトップフォルダが無く、外した規則・Validate の結果も無かった → すべて §9.2 に合わせた。
- ValidationIssue.CardId・カードカタログのウィンドウ・テスト・docs/cards.csv・check_all の鮮度確認は未着手だった。

## 変更したファイル
| ファイル | 内容 |
|---|---|
| `EnergyChargeDuel/Assets/Scripts/Sim/Tools/ReleaseRules.cs` | T4 の純粋関数。選別 `Classify`／`Select`（Include・Exclude・Unknown）、`ExcludeRule`、`AllowedInPackage`、必須の `MissingRequired`、前提 `CheckPreconditions`（`ParseLastBuild`・`ParseSummary`・`FormatLastBuild`・`SummaryBuildLine`）、名前（`RootFolder`・`EntryName`・`PackageBaseName`・`UniqueBaseName`）、`BuildManifest`、`ApplyReadmeVersion`・`HasPlaceholder`、読み直しの `VerifyPackage` |
| `EnergyChargeDuel/Assets/Scripts/Sim/Tools/CardCatalog.cs` | `Build(cards, decks, artManifestTsv, cardArtFiles)`、`ToCsv(rows)`、`ToCsv(manifest, artFiles)`、`CsvCell`・`OneLine`・`KeywordText` |
| `EnergyChargeDuel/Assets/Scripts/Sim/SimTypes.cs` | `SeedMode { Sequential = 0, PerPair = 1 }`、`SimConfig.SeedMode`（既定 Sequential） |
| `EnergyChargeDuel/Assets/Scripts/Sim/BalanceSim.cs` | `PairSeed`（public static）、`PairSeedAlgorithm`・`PairSeedTag`・`PairSeedRange`・`PairSeedMaxGames`、PerPair の前提確認（Id の空・重複、65535 試合）、ConditionHash は PerPair のときだけ `seedmode=perpair;alg=fnv1a32-v1` の行を足す |
| `EnergyChargeDuel/Assets/Scripts/Sim/SimReport.cs` | Markdown の seed の行を方式で出し分け（Sequential は従来どおり「最初の試合は Seed+1」）、CSV の meta に `SeedMode`（PerPair のときだけ）、`ReadCsv` が読む（無ければ Sequential） |
| `EnergyChargeDuel/Assets/Scripts/Core/Validation.cs` | `ValidationIssue.CardId`（省略可）。CheckCards（重複・効果文が空・英字）と絵・manifest の検査で埋める。`ToString`・メッセージ・件数・順番は変えていない |
| `EnergyChargeDuel/Assets/Editor/ReleasePackager.cs` | メニュー `EnergyCharge/Package Release`（T4）と `PackageBatch`（-executeMethod 用） |
| `EnergyChargeDuel/Assets/Editor/CardCatalogWindow.cs`（新規） | メニュー `EnergyCharge/Tools/Card Catalog`（T1）。`TreeView<int>`＋`MultiColumnHeader` |
| `EnergyChargeDuel/Assets/Editor/DevTools.cs` | BalanceSimWindow に「組ごとの seed」のチェック。PerPair の前提に当たったらダイアログ |
| `EnergyChargeDuel/Assets/Editor/BuildTools.cs` | `BuildWindowsCore` の成功時に `logs/last_build.txt`（guid・version・time）を書く。`LastBuildPath`・`LastBuildGuid` |
| `EnergyChargeDuel/Assets/Editor/PlayerAutoTest.cs` | ビルド直後の guid を SessionState に覚え、summary.txt の 3 行目に `build: <guid>` を書く |
| `EnergyChargeDuel/Assets/Scripts/View/Screens.cs` | `CreditsPanel.Show` が `Handle`（Root・Body・Scroll・Viewport・Content・Close・Source）を返す。`CreditsPanel.Last`。タイトルのボタンの呼び出しはそのまま（戻り値は捨てる） |
| `EnergyChargeDuel/Assets/Scripts/View/Bootstrap.cs` | AutoTest に `CreditsTests`（01_title の直後）。スクショ `23_credits_top`・`24_credits_end`。22 番の重複を解消（`22_injected_discard` → `25_injected_discard`） |
| `dotnet/Tests/Program.cs` | 引数 `--catalog <path>`（単体テストとシミュレーションより前に return）・`--per-pair-seed`（`--balance` の cfg に渡す）。知らない引数は警告して無視（以前は int.Parse で落ちた） |
| `dotnet/Tests/V07bTests.cs`（新規） | `RunCatalog` と v0.7b のテスト 27 件（下表） |
| `dotnet/fixtures/build_unity6_files.txt`（新規） | PC の `D:\CardGameWork\Build_Unity6` の実物のファイル一覧（2026-12-02、device_list_dir で読むだけ。139 ファイル、`UserDecks/settings.txt` と pdb 45 個を含む） |
| `docs/cards.csv`（新規・生成物） | `dotnet dotnet/out/Tests.dll --root . --catalog docs/cards.csv` で作った正本（107 枚、12,903 バイト） |
| `tools/dev/check_all.sh` | 3 段に cards.csv の鮮度確認（作り直して cmp。D M-6 の案のとおり）。`py_ok` → `gen_ok`、表示「gen_credits・cards.csv 一致」、先頭のコメント |
| `tools/dev/check_docs.py` | SKIP_PREFIX に `releases`・`D:\CardGameWork\releases` |

asmdef・build_tests.sh・check_unity6.sh は変えていない（Sim/Tools はサブフォルダとして自動で拾われる）。

## §9 の各項目への対応
### 9.1 置き場所
- ReleaseRules・CardCatalog は `Scripts/Sim/Tools/`、名前空間 `EnergyCharge.Sim`、asmdef なし。どちらもファイルを読み書きしない（入力は相対パスの一覧・文字列。ファイルとハッシュはエディタと Tests.dll）。
- Core の変更は `ValidationIssue.CardId` の追加とそれを埋める箇所だけ。既存の出力（ToString・メッセージ・件数・順）は不変（V7b-VAL で ToString を照合）。

### 9.2 T4 配布パッケージ
| 確定事項 | 実装 |
|---|---|
| 許可＋除外＋どちらでもなければ Unknown（fail-closed）、`/` 区切り・大文字小文字を区別しない | `ReleaseRules.Classify`。`\` は `/` に直す。`..`・絶対パス・ドライブ名・空の区切りは Unknown。Unknown が 1 つでもあれば zip を作らず一覧をダイアログに出す |
| 許可（直下） | `EnergyChargeDuel.exe`・`UnityCrashHandler64.exe`・`CREDITS.txt`・直下の `*.dll`・`EnergyChargeDuel_Data/`・`MonoBleedingEdge/`・`D3D12/`・`licenses/OFL.txt`・`licenses/CC-BY-3.0.txt`。`*.exe` の規則は作っていない。README_PLAYER.txt はビルドにあれば Unknown（zip に直接書くため） |
| 除外（どの深さでも、許可より優先） | フォルダ: `UserDecks*`・`logs`・`autotest*`・`*_DoNotShip`・`*_BackUpThisFolder_ButDontShipItWithYourGame`・`crash*`。ファイル: `decks.*`・`settings.txt*`・`*.log`・`*.pdb`・`*.tmp`・`*.old`・`.probe`・`Thumbs.db`・`desktop.ini`・`crash*`。フォルダの規則はファイル名にも当てる |
| 必須 | 2 つの exe・`UnityPlayer.dll`・`EnergyChargeDuel_Data/`（中に 1 つ以上）・`MonoBleedingEdge/`（同）・`CREDITS.txt`・licenses 2 つ・`README_PLAYER.txt` |
| ビルドの識別 | Build Windows が `logs/last_build.txt` に `guid:`・`version:`・`time:`（UTC "o"）を書く。T3 は summary.txt に `build: <guid>`。T4 は summary の 1 行目 PASS・version 一致・guid 一致を見る。時刻は比べない |
| 前提 | `CheckPreconditions`: T3 実行中でない／exe がある／`RunAndLog()` のエラー 0／last_build と summary の照合／Build_Unity6 の CREDITS と licenses が docs とバイト一致（違えば「ビルドからやり直し」）／docs/README_PLAYER.txt がある。エディタ側でも T3 実行中・再生モードを先に止める |
| 書き出し | `releases/<名前>.zip.tmp` を `FileMode.CreateNew` で書く → 閉じて `ZipArchive` で読み直し照合 → `File.Move` で本名に → manifest を最後に書く。失敗・キャンセル・例外のときは tmp を消す（改名の後に失敗したら zip と manifest も消す）。`_2` の付番は zip と manifest の両方が無い番号。エントリ名は `EnergyChargeDuel_v<版>/` ＋ `/` 区切り。`ZipFile.CreateFromDirectory` は使っていない。進捗バーはキャンセル可能 |
| 読み直しの検証 | `VerifyPackage`: 件数・パス・サイズ・SHA-256 が書いたものと一致／zip に余分なファイルが無い／`AllowedInPackage` でないものが無い（除外が入っていない）／必須が全部ある／CREDITS・licenses が docs の正本と同じ SHA-256／README_PLAYER にプレースホルダが残っていない。加えてエディタ側で、エントリ名に `\` が無いこととトップフォルダの外にエントリが無いことを見る |
| README_PLAYER | docs の正本のバイト列を UTF-8 として読み、`{VERSION}` だけを `GameVersion.Number` に置き換えて zip のエントリに直接書く（BOM・改行は正本のまま。Build_Unity6 には書かない） |
| manifest | UTF-8（BOM なし）・CRLF。GameVersion・BuildGuid・作った日時・zip の名前・サイズ・SHA-256・`Validate: errors N, warnings M`・トップフォルダ・件数・合計、ファイル（zip 内のパス＝トップフォルダを含む、サイズ、SHA-256。Ordinal 順）、外したファイルと当たった規則（Ordinal 順） |
| releases/ は同期の範囲外 | sync_common の SCOPE は変えていない。check_docs.py の SKIP_PREFIX に足した |
| ダイアログ | 完成時: zip と manifest のパス・版とビルドの guid・件数と合計・外したファイル（先頭 8 件と規則）・Validate の件数・releases の合計サイズ。「フォルダを開く」で zip を表示 |

### 9.3 T1 カードカタログと cards.csv
- `CardCatalog.Build(cards, decks, artManifestTsv, cardArtFiles)` → `ToCsv(rows)`。列は `id, name, color, cost, type, attack, health, keywords, text, art, art_author, art_icon, preset_copies, preset_decks`。
  - color は日本語の属性名、type は `ユニット`／`スペル`／`トークン`（トークンも行に入れ、type で区別）。attack/health はユニットだけ数値、スペルは空欄。keywords は `Rules.KeywordNames` の日本語を ` / ` でつなぐ。text は `CardText.Describe` の改行を ` / ` に。art は `yes`/`no`。art_author は `CreditsGenerator.AuthorName` の表記。採用枚数は `DeckDefinitions.All` の全件（LegacyDecks は数えない）。
  - 書式: 先頭に BOM 1 つ、改行は `"\r\n"` 固定、RFC 4180 の引用、数値は InvariantCulture、行は `CardDatabase.All` の順、先頭が `= + - @` のセルは `'` を付ける（例 `'+2/+0`）。日時・検証結果は入れない。書き込みは `new UTF8Encoding(false)`。
  - 問題の判定（絵が無い・manifest に無い・効果文が空）は CardCatalog が自分で行い、`Problems` に入れる（CSV には出さない）。
- 正本 `docs/cards.csv` は Tests.dll の `--catalog` で作った。check_all の 3 段で作り直して `cmp`。
- エディタ（CardCatalogWindow）: `TreeView<int>`・`TreeViewItem<int>`・`TreeViewState<int>`・`MultiColumnHeader`（非ジェネリックは使わない）。属性（`Rules.ColorOrder` の順、名前で表示）・種類で絞り込み、`SearchField` で名前・効果文・ID を検索、列見出しで並べ替え（表示だけ。安定な並べ替え）。集計は OnEnable と「再読み込み」のときだけ。「検証」は delayCall で `ProjectValidation.RunAndLog()` を回し、CardId の付いた問題をその行の Problems に足して赤くする（全体の件数も表示）。行を選ぶと右に絵（256px まで）と詳細・問題。状態（TreeViewState・MultiColumnHeaderState・検索・絞り込み）は SerializeField。「CSV に書き出し」は `logs/cards.csv` に書き、docs/cards.csv とバイト一致かを表示する。
- add_card.md・add_effect.md への追記（C M-5）は資料なのでメインの担当。

### 9.4 組ごとの seed
- `BalanceSim.PairSeed(int seed, string a, string b)`: FNV-1a 32bit（offset 2166136261、prime 16777619）に `"ecd-pairseed-v1"` の UTF-8 → seed の LE 4 バイト → A の UTF-8 の長さ（LE 4 バイト）と本体 → B も同様、`base = 1 + (int)(h % 0x7FFF0000u)`、k 試合目は `base + k`（k は 0 から）。`string.GetHashCode` は使っていない。PerPair では GamesPerPair ≤ 65535、Id の空・重複は ArgumentException（エディタはダイアログ）。
- ConditionHash: Sequential のときは入力を 1 文字も変えていない。PerPair のときだけ `seedmode=perpair;alg=fnv1a32-v1` の行を足す。
  - **1 回だけの確認（D M-2）**: 変更後の `ConditionHash(SimConfig.Presets(400, 1000))` = `969153bf3e33644a`。これは変更前の実行 `logs/balance_v08/r2_final/balance_20261202_002826.csv`（2026-12-02 00:28）の meta と同じ値。`ConditionHash(SimConfig.Legacy(400, 1000))` = `75a34dc9903dd8d3`（同じコードで計算。Sequential の入力は Presets と同じ組み立てなので変わっていない）。カードを変えるたびに直すことになるので、この固定値はテストには置かず、テストでは「Sequential と明示しても同じ／PerPair は違う／PerPair は安定」を見る。
  - Presets(100, 12345) のハッシュは過去のログが無いので比べていない。
- 比較の範囲は最小案（D M-3 (a)）。デッキ一覧が違えば Markdown は従来どおり「比較不可」。違う方式どうしも「比較不可」（テスト V7b-S07）。
- SimReport: Markdown の seed の行を出し分け（Sequential は `- seed: 1000（最初の試合は 1001）` のまま）。CSV の meta の `SeedMode` は PerPair のときだけ書く（Sequential の CSV は従来と同じバイト列）。ReadCsv は行が無ければ Sequential。
- エディタの T2 に「組ごとの seed」、dotnet に `--per-pair-seed`。

### 9.5 クレジットの AutoTest
- `CreditsPanel.Show` が `Handle` を返す。AutoTest はタイトルの `Credits` ボタンの `onClick.Invoke()` で開く（01_title の直後、StorageTests より前）。
- Expect: `Icons made by` の行がある／アイコンの行（`- 作者 / アイコン`）の作者が全員その行に出ている（作者名・人数は直書きしない）／`CC BY 3.0`・`M PLUS`・`OFL`・`Copyright 2016 The M+ Project Authors.` がある／本文が `Resources.Load<TextAsset>("Credits").text` と同じ／全文字が `Font.HasCharacter`／`characterCountVisible` ≥ 空白以外の文字数。
- 末尾: `Canvas.ForceUpdateCanvases`＋`LayoutRebuilder.ForceRebuildLayoutImmediate(content)`＋1 フレーム待ってから、Content の高さ > Viewport／`verticalNormalizedPosition = 0` の 1 フレーム後に `anchoredPosition.y ≈ content − viewport`（誤差 1px）／最後の行が Viewport の内側。スクショ `23_credits_top`・`24_credits_end`。「閉じる」で閉じ、`CreditsShade` が消えてタイトルの `Credits` ボタンがあることを確認。
- スクショ番号の重複（22 番が 2 枚）は `25_injected_discard` に変えて解消した。

### 9.7 完了条件（コンテナ側）
- check_all 全段 OK、baseline 不変、ReleaseRules・CardCatalog・PairSeed のテストを追加（下表）。

## 追加したテスト（V07bTests.cs、27 件）
| ID | 内容 |
|---|---|
| V7b-R01 | Build_Unity6 の実物一覧（fixture）を入力に: Unknown 0、exe 2 つ・UnityPlayer.dll・D3D12・CREDITS・licenses・Managed の dll が入る、pdb 45 個と `UserDecks/settings.txt` が外れる（規則も）、必須が揃う（README は zip に直接書くので一覧には無い）、Ordinal 順 |
| V7b-R02 | Unknown で止まる（`foo.txt`・知らないフォルダ・`licenses/other.txt`・ビルドにある README_PLAYER.txt・下層の UnityPlayer.dll・exe 以外の exe・`..`・絶対パス・ドライブ・空） |
| V7b-R03 | 大文字小文字と `\` の違い、除外が許可より優先（`_Data/Managed/X.PDB`）、エントリ名は `/` |
| V7b-R04 | どの深さでも外れる: UserDecks（decks.txt・decks.bak・.probe・decks.broken-*）、`UserDecks_autotest`、settings.txt・settings.txt.tmp、decks.*、pdb、DoNotShip、BackUpThisFolder、logs、autotest*、*.log、*.tmp、*.old、.probe、Thumbs.db、desktop.ini、crash*。`settings.map` は外れない |
| V7b-R05 | 必須を 1 つずつ抜くと 1 件 NG、空の `_Data/` は無いのと同じ、大文字小文字 |
| V7b-P01〜P05 | 前提: OK／summary が古いビルド（guid 違い・build 行なし・`(none)`）／版違い（summary・ビルド）／FAIL・PASS が 1 行目でない・summary 無し・last_build 無し・BOM は無視／exe・Validate・CREDITS・licenses・README・T3 実行中 |
| V7b-N01 | 名前: トップフォルダ、yyyyMMdd（th-TH でも西暦）、`_2` は zip と manifest の両方が無い番号（大文字小文字・パス付き・.tmp） |
| V7b-N02 | manifest: CRLF だけ・BOM なし・各項目・トップフォルダ付きのパスが Ordinal 順・外したファイルと規則 |
| V7b-N03 | README: `{VERSION}` だけ置き換え（BOM・改行は保持）、残ったプレースホルダの検出、docs/README_PLAYER.txt の実物も置き換え後に残らない |
| V7b-N04 | 読み直し: 正常／pdb が混じる／必須が欠ける／サイズ・SHA 違い／正本と違う／プレースホルダ／README 無し／同じパスが 2 つ |
| V7b-C01 | cards.csv が 2 回とも、tr-TR・de-DE・ar-SA・ja-JP・fr-FR でもバイト一致。絵の一覧の順・.meta の有無でも同じ |
| V7b-C02 | BOM 1 つ、CRLF だけ、見出し、1 カード 1 行で `CardDatabase.All` の順、トークンは type=トークン |
| V7b-C03 | 採用枚数の合計 = プリセット数 × 40（14 × 40 = 560）、各カードの枚数・デッキ数、トークンは 0 |
| V7b-C04 | RFC 4180 の引用（`,`・`"`・改行）、改行 → ` / `、先頭 `= + - @` に `'`、スペルの攻撃・体力は空欄 |
| V7b-C05 | 絵・manifest・問題の判定、キーワードを ` / ` でつなぐ |
| V7b-S01 | PairSeed の固定値 6 件（下の Python で検算） |
| V7b-S02 | (A,B)≠(B,A)、seed・符号で変わる、14×14 組すべてで `1..0x7FFF0000` かつ base+65534 ≤ int.MaxValue、null は例外 |
| V7b-S03 | PerPair: 4 種 → 5 種に足しても共通の組の Records（Seed・First・Winner・Turns・Reason）と PairStat が一致（Sequential では変わることも確認） |
| V7b-S04 | PerPair: 逆順にしても試合・DeckStat・先攻勝ち数・ターン合計・カードの集計が一致、組の中の seed は base+k |
| V7b-S05 | ConditionHash: 既定は Sequential、明示しても同じ、PerPair は違う・安定（Legacy も） |
| V7b-S06 | PerPair の前提: Id 重複・空・65536 試合は例外、Sequential は重複を許す（従来どおり） |
| V7b-S07 | Sequential の CSV に SeedMode の行が無く meta の並びも従来どおり、Markdown の seed 行も従来どおり、行が無い CSV は Sequential、PerPair は書いて読める・ハッシュも往復・方式が違えば「比較不可」 |
| V7b-VAL | ValidationIssue.CardId が絵の欠けで埋まる、カードに結び付かない問題は null、ToString は従来の形 |

## PairSeed の固定値の検算（Python）
```python
import struct
def pair_seed(seed, a, b):
    h = 2166136261
    def feed(bs):
        nonlocal h
        for x in bs: h = ((h ^ x) * 16777619) & 0xFFFFFFFF
    feed(b"ecd-pairseed-v1")
    feed(struct.pack("<i", seed))
    for s in (a, b):
        u = s.encode("utf-8"); feed(struct.pack("<i", len(u))); feed(u)
    return 1 + h % 0x7FFF0000
for args in [(1000,"fire_nature","water_light"),(1000,"water_light","fire_nature"),(12345,"mono_fire","mono_dark"),
             (-7,"user:マイ",""),(0,"ab","c"),(0,"a","bc")]:
    print(args, pair_seed(*args))
# 1468600111 / 1890997443 / 590504625 / 86262451 / 683807445 / 1866675425
```

## PC で確かめてほしいこと
1. **最初にコンパイル**（B-T4-6）: Unity 6000.3 でプロジェクトを開き、Console にエラー・警告が無いこと。特に `ReleasePackager.cs`（System.IO.Compression）と `CardCatalogWindow.cs`（TreeView&lt;int&gt;）。API 互換レベルが .NET Framework だと System.IO.Compression の参照が要る（その場合は `Assets/csc.rsp`。今の想定は .NET Standard 2.1 で不要）。
2. **T3**（Build + Player AutoTest）が合格すること。`logs/last_build.txt` ができ、`logs/autotest_player/summary.txt` の 3 行目が `build: <同じ guid>` になっていること。`autotest_report.txt` の `[credits]` の節がすべて ok で、`23_credits_top.png`・`24_credits_end.png`・`25_injected_discard.png` があること。24 番で本文の末尾（■ ルールの参考 の節の最後）が見えていることを目で確かめる。
   - 注意: `Font.HasCharacter` は動的フォントで想定どおりに働く見込みだが、もし「all credit characters are in the font」だけが FAIL なら、本文に無い字を探す前に知らせてほしい（判定の方法を見直す）。
3. **T4**（EnergyCharge > Package Release）: ダイアログが「完成」になり、`releases\EnergyChargeDuel_v1.3.1_<日付>.zip` と `…_manifest.txt` ができること。manifest の `BuildGuid` が last_build.txt と同じ、`# excluded` に `UserDecks/settings.txt	UserDecks*/` と pdb が並ぶこと。今の Build_Unity6 には `UserDecks\settings.txt` があるので、これが zip に入らないことが確かめられる（元のファイルは読むだけで変えない）。テスト用の UserDecks（decks.txt・decks.bak・decks.broken-*）を置いて試す場合は、試した後に消す。
4. zip を `releases\_extract_test\` に展開して exe が起動すること（タイトルの版、クレジット、README_PLAYER.txt の版の行が 1.3.1）。確かめたら展開先を消す。zip の中が `EnergyChargeDuel_v1.3.1\` の 1 フォルダで、7-Zip などでも `\` の入った 1 つのファイル名になっていないこと。
5. **前提 NG**: T3 の後に Build Windows だけをやり直してから T4 を実行すると、「T3 で確かめたビルドと今のビルドが違います」で止まり、zip を作らないこと（`releases\` に .tmp も残らない）。
6. 2 回目の T4 で `_2` の付いた名前になること（上書きしない）。
7. **T1**（EnergyCharge > Tools > Card Catalog）: 表示・属性と種類の絞り込み・検索・列の並べ替え・行を選んだときの絵。「検証」で件数が出ること（今はエラー 0 なので赤い行は無いはず）。「CSV に書き出し」で `logs\cards.csv` ができ、「docs/cards.csv と一致」と出ること。スクショを 1 枚。
8. **T2**（Balance Simulation）: 「組ごとの seed」をオンにして 2 デッキ・数戦で回り、Markdown の seed の行が「方式: 組ごと」になること。オフのときの md・csv が従来と同じ形であること。

## メインへの申し送り
- check_all の 6 段の警告 10 件は資料の書きかけのパス（DEVELOPMENT の `Tests.dll`、release.md の `D3D12\`・`settings.txt`・`…_manifest.txt`、version_upgrade.md の 7 件）。`releases\…` は SKIP_PREFIX に入れたので出なくなった。
- `dotnet/fixtures/` は sync_common の SCOPE に入っていない（既存の decks_v120.txt と同じ扱い。コンテナのテスト専用なので PC へ送る必要は無い）。
- Sim アセンブリ（ReleaseRules・CardCatalog を含む）はプレイヤーに入る（B-T4-10、既知。Editor 専用化は別の版）。
- BalanceSimWindow の OnGUI が毎回マイデッキを読む点（B-T1-6 の注記）は今回は直していない。
- 資料に書くとよい事実: cards.csv の作り直しのコマンド `dotnet dotnet/out/Tests.dll --root . --catalog docs/cards.csv`／`--per-pair-seed` は `--balance` と組み合わせる／スクショ番号は 23・24 を追加し、22_injected_discard は 25 に改名／manifest の書式（上の 9.2 の表）。
