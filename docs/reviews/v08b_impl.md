# v0.8b 実装メモ（§2 選択の保存・B R-9・GameVersion 1.3.1）

対象: docs/PROPOSAL_v0.8b.md の §2 と §5 確定事項の §2（§1 の絵はメインが実施済み）。資料（SPEC・CHANGELOG・HANDOFF・README）は触っていない。
確認: `bash tools/dev/check_all.sh` → **CHECK_ALL OK**（全 7 段 OK。単体テスト passed 133 / failed 0（v0.8b で 12 件追加）、gen_credits 一致、test_sync 26/26、baseline v06・v08 全行一致、資料の古さ OK で GameVersion 1.3.1 を確認）。
Unity の実行（エディタ・Player AutoTest）はコンテナではできないので、AutoTest の新しい項目は PC で初めて動く。

## 変更ファイル
| ファイル | 種別 | 内容 |
|---|---|---|
| EnergyChargeDuel/Assets/Scripts/Core/SettingsCodec.cs | 新規 | `SettingsDoc`（Get/Has/Set/Keys、Version・Broken・CanSave など）と `SettingsCodec`（ParseBytes・Parse・Encode・IsValidKey、FormatVersion=1、MaxBytes=64KB、キー名の const、見出しのコメント）。Unity 非依存・netstandard2.1。Core の asmdef のフォルダにあるので Core に入る（check_all 段 1・2、dotnet の build_tests.sh は Core を find で集めるので追加の設定は不要） |
| EnergyChargeDuel/Assets/Scripts/View/SettingsStore.cs | 新規 | `FileName`（const "settings.txt"）・`TmpSuffix`・`LoadSetupOnce`・`SaveSetup`・`ResetForTest`・`TakeRestoredPlayer`、AutoTest 用の `Loaded`・`LastLoadBroken`・`LastSaveWrote`。保存先は `DeckStore.EnsureInit()` 後の `DeckStore.Dir` |
| EnergyChargeDuel/Assets/Scripts/View/DeckStore.cs | 変更 | `WriteAtomic(path, text, bakPath, useTestHooks)` を追加。既存の `WriteAtomic(path, text)` は `(path, text, ChangeExtension(path, ".bak"), true)` を呼ぶだけ（decks の挙動は同じ）。`UserFileCandidates` を「4 フォルダ（root/UserDecks、root/Build_Unity6/UserDecks、MainRoot、FallbackRoot）× (decks.txt, settings.txt)、重複除去」に |
| EnergyChargeDuel/Assets/Scripts/View/Screens.cs | 変更 | `ShowBattleSetup` で playerKey の上書きより前に `SettingsStore.LoadSetupOnce()`。SetupPlayer/SetupCpu の古いコメント（ファイルには保存しない）を直した |
| EnergyChargeDuel/Assets/Scripts/View/BattleSetupScreen.cs | 変更 | `StartBattle` で `ScreenRouter.StartBattle` が true のときだけ `SettingsStore.SaveSetup`。注記を「選んだデッキは次回も覚えています（「対戦開始」で保存。Esc で戻る）」（`NoteDefault`）に。保存していたデッキが使えず既定に戻したときは注記を「前回のデッキが使えないため「…」を選びました（…）」にする（A U-1）。AutoTest 用に `NoteText`・`RestoreFallbackShown`。クラスの古いコメント（起動している間だけ）を直した |
| EnergyChargeDuel/Assets/Scripts/View/Bootstrap.cs | 変更 | AutoTest（下の表）。`OnLog` で settings.txt についての警告を記録。「user deck files unchanged」→「user files unchanged (decks.txt・settings.txt, N paths)」 |
| EnergyChargeDuel/Assets/Scripts/Core/GameVersion.cs | 変更 | `Number = "1.3.1"`（Label は v1.3 のまま） |
| dotnet/Tests/V08bTests.cs | 新規 | V8b-01〜11（SettingsCodec）と V8b-20（v08_cards.tsv の icon 列 = art_manifest.tsv の author/icon、54 行。差し替えた 3 枚も名指しで確認） |
| dotnet/Tests/Program.cs | 変更 | `RunV08Tests()` の後に `RunV08bTests()` |

## 形式の細部（実装で決めたこと）
- 書くキーの順: 既知・未知を問わず、キーは最初に出た位置に 1 行（値は最後のもの）。無いキーは末尾に version → setup.player → setup.cpu → Set で足した未知のキーの順。新しいファイルは提案どおり `# EnergyChargeDuel settings` / `version=1` / `setup.player=…` / `setup.cpu=…`。
- コメント（前後の空白を除いて `#` で始まる行）と空行はそのまま残す（行末の空白だけ除く）。先頭の行がコメントでなければ見出しのコメントを足す。
- version の値が整数でない・0 以下は 1 とみなす（壊れたファイルは上書きしてよい、の扱い）。整数で 2 以上なら読むだけで保存しない。書くときは常に `version=1`。
- 値の改行は Set で空白にする（1 行の key=value を壊さない）。
- 「前回と同じ値なら書かない」は、読み込んだファイルに version・setup.player・setup.cpu の 3 つがそろっていて値が同じとき、または直前に保存した値と同じとき。
- 読み込み失敗（不正な UTF-8・64KB 超）は `Debug.Log`（警告にしない: C U-8）。例外で読めないときと保存の失敗は `[EnergyCharge] settings.txt に保存できません（型名 / メッセージ）` 形式の LogWarning を、それぞれ起動 1 回につき 1 度。メッセージ中の改行は空白にする。`LogException`・`ToString` は使わない。

## §5 §2 の各項目への対応
| 確定事項 | 対応 |
|---|---|
| 解析は Core/SettingsCodec、読み書きは View/SettingsStore（B R-1） | SettingsCodec.cs（Core）・SettingsStore.cs（View） |
| 形式: key=value、# コメント、最初の = で分けて前後の空白を除く | `SettingsCodec.Parse`。V8b-05 |
| キーは `^[A-Za-z0-9_.\-]+$`、合わない行と = の無い行は書き戻さない | `IsValidKey`・`DroppedLines`。V8b-06、AutoTest「write-back … drops malformed lines」 |
| 重複は後勝ち | V8b-07、AutoTest「duplicate keys (last wins)」 |
| 既知のキーはその位置で置き換え、知らないキーとコメントは順序を保つ | `Encode`。V8b-08・09、AutoTest の手書きファイルの書き戻し |
| version が無ければ 1、2 以上は読むだけで保存しない（B R-2・R-3） | `Version`・`CanSave`、SaveSetup が CanSave でなければ書かない。V8b-10、AutoTest「version=2」 |
| 厳密な UTF-8、BOM 除去、CRLF/CR → LF、BOM 付き・CRLF は読める | `ParseBytes`（UTF8Encoding(false, true)）＋ `CreditsGenerator.Normalize`。V8b-03、AutoTest「hand-written file with BOM and CRLF is restored」 |
| 不正な UTF-8 か 64KB 超は破棄して既定（B M-3） | `Broken`。SettingsStore は 64KB 超を読み込まない。V8b-04、AutoTest「invalid UTF-8」「over 64KB」 |
| 書きは BOM なし・LF | `Encode` ＋ WriteAtomic（UTF8 BOM なし）。AutoTest「write-back has no BOM and LF only」 |
| 「この起動で読み込み済み」フラグで 1 回だけ（B M-1、C U-2） | `SettingsStore.loaded` |
| ShowBattleSetup の playerKey 上書きより前で LoadSetupOnce（先に EnsureInit） | Screens.cs。FilePath が `DeckStore.EnsureInit()` を呼ぶ |
| 値は SetupPlayer/SetupCpu に入れるだけ、検証は InitSelection | そのとおり（空の値は null） |
| 残っている settings.txt.tmp は消す（B R-5） | LoadSetupOnce の最初 |
| テスト用 ResetForTest | `SettingsStore.ResetForTest()` |
| 書くのは「対戦開始」で StartBattle が true の後だけ。もう一度・Esc・戻るでは書かない | BattleSetupScreen.StartBattle だけが呼ぶ（ScreenRouter.StartBattle・StartAuto には入れていない: C U-6） |
| 前回と同じ値なら書かない（B R-4） | `haveLast`。AutoTest「same selection: settings.txt is not rewritten」 |
| WriteAtomic のオーバーロード（bak = null、テスト用フラグを使わない）、settings.bak を作らない（B M-2、C U-3） | DeckStore.WriteAtomic(path, text, null, false)。bak が null のときは File.Replace(tmp, path, null, true)、予備手順は Delete → Move。AutoTest「after 対戦開始 only settings.txt is added」（bak・tmp も無いことを含む） |
| 失敗: 全例外を捕まえて false、[EnergyCharge] で始まる 1 行の LogWarning、起動 1 回につき 1 度（B M-4、C U-4・U-8） | SaveSetup・LoadSetupOnce。AutoTest の読み取り専用で「at most one warning line, prefixed [EnergyCharge]」 |
| 保存先は必ず DeckStore.Dir | SettingsStore.FilePath |
| UserFileCandidates = 各フォルダ × (decks.txt, settings.txt)＋AppData、重複除去（B M-6・R-7） | DeckStore.cs。エディタでは root/UserDecks と MainRoot が同じなので 3 フォルダ × 2 = 6 パス（Player では 4 フォルダ × 2 = 8 になりうる）。report の N は前回の 3 から増える（C T-6） |
| 注記の文言（C U-1） | `BattleSetupScreen.NoteDefault`。AutoTest「note says the selection is saved on start」 |
| 保存していたデッキが無くなったら下の欄に 1 行（A U-1、任意） | 実装した。注記の文を差し替えて色を変える。AutoTest「missing saved deck is noted」、スクショ 22_setup_restore_fallback |
| AutoTest: SetupTests の先頭で settings.txt を消し ResetForTest（OverrideRoot 配下を確認） | `ResetSettingsFile("setup")`（IsUnder を確かめる）。その前に「no settings.txt before the setup tests」 |
| 選ぶだけの段階は Dir は何も変わらない | 「selecting alone does not write a file」「still no file before 対戦開始」 |
| 対戦開始の後: 増えたのは settings.txt だけ、decks.txt 不変、bak・tmp 無し、中身が正しい（文字列、BOM なし・LF） | `DirEntries`/`DirDiff` で差が `+settings.txt` だけ、`settings.txt content (no BOM, LF)` を文字列で完全一致。戻った後も「back from battle does not write again」 |
| 復元: ResetForTest → 保存した組み合わせが戻る | `OpenSetupFresh`（static を null・ResetForTest）→「restore from file after ResetForTest」 |
| 対照: ファイルを消すと既定 | 「control: no file -> defaults」 |
| 手で書いた別の組み合わせ（BOM 付き・CRLF）が戻る | 「hand-written file with BOM and CRLF is restored」（コメント・知らないキー・= の無い行・形の悪いキーも含む） |
| マイデッキ一覧の「このデッキで対戦」経路でも CPU が戻る | 「first open via deck list > このデッキで対戦: player = that deck, CPU from file」 |
| ランダムの往復 | 手書きファイル（CPU = 土）を読んでランダムにして保存 →「random CPU round trip」（自分のデッキは既定でない値なので、ファイルから読んだことも確かめられる） |
| 壊れたファイル（不正な UTF-8、でたらめな中身、無効なデッキ ID）は 1 件ずつ既定 | 12 件を 1 件ずつ Expect（不正な UTF-8・でたらめ・空・コメントだけ・知らないキーだけ・存在しないマイデッキ・9 枚の無効なデッキ・foo・存在しない CPU・CPU にマイデッキ・重複・64KB 超）。各件で errors が増えないことも見る |
| 知らないキーの行は保存後も残る | 「write-back keeps comment and unknown key once」（文字列で完全一致） |
| 読み取り専用: finally で属性を戻す、StartBattle が true、例外の行が無い、中身不変は Windows だけ | try { … yield … } finally { SetAttributes(Normal) }。「battle starts, no error logs」「no tmp left」「at most one warning line」、Windows だけ「content unchanged, one warning」、戻った準備画面が static の選択を保つ |
| （C T-5）StartAuto の対戦で settings.txt が作られない | DeckUiTests・SevenColorBattleTests の後、CPU 同士の対戦の後にそれぞれ Expect。SetupTests の最後で settings.txt を消して持ち越さない |
| GameVersion.Number = "1.3.1"（Label は v1.3） | GameVersion.cs |
| [推奨 B R-9] v08_cards.tsv の icon 列と manifest の照合 | V8b-20 |
| SPEC §25・README・CHANGELOG | メインの担当（未着手のまま。CHANGELOG はすでに v1.3.1 の節があり、ChangelogVersion は今回 GameVersion を上げて通った） |

## PC で確かめてほしいこと
- Unity のエディタ AutoTest と Player AutoTest（新しい項目は [battle setup] と [settings.txt] の節。スクショ 22_setup_restore_fallback が増える）。
- 読み取り専用の項目は Windows でだけ中身の不変と警告 1 行を確かめる。Unity の Mono で `File.Replace(tmp, path, null, true)`（退避なし）が通ること（失敗しても予備手順の Delete → Move に入る）。
- report の「user files unchanged (…, N paths)」の N（エディタで 6、Player で 6〜8 の見込み）。
- 新規ファイル 2 つ（SettingsCodec.cs・SettingsStore.cs）の .meta は Unity が作る。
