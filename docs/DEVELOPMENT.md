# 開発ガイド（エナジーチャージ・デュエル）

対象版: v1.3.1（開発版 v0.8b・開発ツール v0.7b）。新しい会話の Claude や人が、作業を始める前に最初に読む 1 枚。

## 0. 読む順と資料の役割
| 順 | 資料 | 役割（正本はこれ 1 つ） |
|---|---|---|
| 1 | `docs/HANDOFF.md` | 今の状態・進行中の作業・**ユーザーの作業ルール** |
| 2 | `docs/AI_WORKFLOW.md` | AI 間の役割分担（ChatGPT・Claude・Codex）と作業の流れ |
| 3 | `docs/DEVELOPMENT.md`（この資料） | やり方（構成・手順・落とし穴） |
| 4 | `docs/SPEC.md` | 今のルール（ゲーム仕様）。実装との差は `docs/reviews/mc_audit_spec.md` |
| - | `docs/ROADMAP.md` | 開発ロードマップ |
| - | `docs/codex/` | Codex への実装指示書と作業報告（Codex は `AGENTS.md` を最初に読む） |
| - | `docs/CHANGELOG.md` | 版ごとの経緯と、その時点の数値 |
| - | `docs/checklists/` | 定型作業の手順と完了条件 |
| - | `docs/templates/` | 変更案・レビュー・依頼文のひな形 |
| - | `README.md` | プロジェクト概要（と遊び方） |
| - | `AGENTS.md` | Codex への作業ルール（`docs/AI_WORKFLOW.md` の要約） |
| - | `docs/planning/` | 企画・仕様の原案（ChatGPT） |

- テスト件数・勝率などの数値は、CHANGELOG と HANDOFF の最新の行にだけ書く（ほかの資料には書かない）。
- 各版の作業の最後に Claude が資料を更新する。完了の条件は `tools/dev/check_all.sh` の資料の段が OK になること。

## 1. 構成

- 属性の改名・勢力の導入・正式名称の変更の影響範囲と、拡張性の課題の上位 10 件は `docs/reviews/mc_audit_arch.md`（2026-12-07）。

### 1.1 アセンブリの依存（矢印は「参照する」）
```
                 +--------------------------+
                 | MiraesChronicle.Core        |  noEngineReferences（dotnet でもビルド）
                 |  ルール・カード・状態・    |
                 |  Validation・GameVersion  |
                 +--------------------------+
                    ^          ^          ^
                    |          |          |
   +----------------+--+       |       +--+------------------------+
   | MiraesChronicle.AI   |       |       | MiraesChronicle.Sim (v0.7)   |
   |  CpuPlayer        |<------+-------|  BalanceSim / SimReport   |
   +-------------------+       |       +---------------------------+
          ^                    |          noEngineReferences。Core と AI を参照
          |                    |          ^
   +------+--------------------+--+       |
   | MiraesChronicle.View            |       |
   |  画面・演出・AutoTestRunner   |       |
   |  （UnityEngine.UI を参照）     |       |
   +------------------------------+       |
          ^                               |
   +------+-------------------------------+--+
   | EnergyCharge.EditorTools（Editor のみ）   |
   |  Setup・Build・Validate・T2/T3 の画面     |
   +------------------------------------------+
   dotnet/Tests/Program.cs ── Core・AI（v0.7 から Sim も）のソースを csc で直接ビルド
```
- Core・AI・Sim は C# 9 / netstandard2.1 の範囲で書く（record、init、file-scoped namespace は使わない）。UnityEngine に依存しない。
- 名前空間に `Editor` を使わない。asmdef は名前で参照する。

### 1.2 主要クラス
| 場所 | クラス | 役割 |
|---|---|---|
| Core | `Enums` | CardColor・EffectKind・Keyword・FailReason・GameOverReason など |
| Core | `CardDefinition` / `EffectSpec` / `CardDatabase` | カード定義。全カードは CardDatabase に C# で書く（ID は英語） |
| Core | `DeckDefinitions` | プリセット 14 種（各 40 枚。v0.8） |
| Core | `Rules` / `CardText` | 定数（DeckSize・StartingHand・MaxChargesPerTurn など）と表示文（`CardText.Describe`、`FailText`） |
| Core | `GameState` / `PlayerState` / `CardInstance` / `GameAction` / `GameRng` | 状態（Clone 可）と行動・乱数 |
| Core | `GameEngine` | `StartGame`・`GetLegalActions`・`Check*`・`Apply → List<GameEvent>`。効果の解決もここ |
| Core | `EnergyPayment` | 自動支払いとアンタップの選択 |
| Core | `GameEvent` / `BoardMirror` | 演出用イベント（事後の値を持つ）と、View 側の表示用の写し |
| Core | `InteractionStateMachine` | 入力の状態遷移（dotnet でテスト） |
| Core | `DeckRules` / `UserDeck`（`UserDeckCodec`） / `DeckSpec` | 構築ルールの検証、マイデッキの保存形式、対戦に渡すデッキ |
| Core | `GameVersion`（v0.7） | 版の正本（`Number`・`Label`）。タイトル表記・bundleVersion・CHANGELOG と照合 |
| Core | `ProjectValidator`（v0.7、Core.Validation） | T5 の検証本体。ファイルの中身を文字列で受け取る |
| Core | `SettingsCodec`（v0.8b） | settings.txt の解析と書き出し（純粋関数） |
| AI | `CpuPlayer` | `Decide(state, engine)`。合法手をエンジンの複製で試す貪欲法 |
| Sim | `BalanceSim` / `SimReport`（v0.7） | CPU 同士の総当たりと md・csv の出力。dotnet と T2 で共用。`SimConfig.SeedMode`（v0.7b。Sequential／PerPair） |
| Sim/Tools | `ReleaseRules` / `CardCatalog`（v0.7b） | T4 の選別・前提・manifest と、T1 の表・cards.csv（純粋関数。dotnet でテスト） |
| View | `Bootstrap` / `AutoTestRunner` | 起動処理（Camera・EventSystem 生成）と `-autotest` |
| View | `ScreenRouter` / `TitleScreen` / `ResultPanel` / `EscMenu` / `HowToPanel` / `CreditsPanel` | 画面遷移（`Screens.cs`） |
| View | `BattleScreen` / `CardView` | 対戦画面とイベント再生、カード表示 |
| View | `DeckListScreen` / `DeckEditScreen` / `DeckStore` / `ModalStack` | マイデッキ（一覧・編集・保存・ダイアログ） |
| View | `BattleSetupScreen` / `SettingsStore` | 対戦の準備画面（v0.8）と選択の保存（v0.8b） |
| View | `UIFactory` / `FontProvider` / `CardArtProvider` / `Palette` / `Tweener` / `SfxPlayer` | uGUI のコード構築・フォント・絵・トゥイーン・効果音の読み込みと再生 |
| Editor | `ProjectSetup` / `BuildScript`（`BuildTools.cs`） | シーン生成・PlayerSettings・ビルド・クレジットのコピー |
| Editor | `PlayerAutoTest` | T3（ビルド＋ビルド版の自動テスト） |
| Editor | `ReleasePackager` / `CardCatalogWindow`（v0.7b） | T4 配布パッケージ・T1 カードカタログ |
| Editor | `CardArtPostprocessor` | カード絵の取り込み設定（BC7・ミップマップ・最大 256） |

- UI の新しい文言に絵文字や特殊記号を使わない（フォントに無いと □ になる）。

### 対戦イベントの効果音を追加・変更する

View の `BattleScreen` はイベントと再生用の `SfxPlayer.PlayEffect` を Core の `BattleSounds.OnEvent`（`MiraesChronicle/Assets/Scripts/Core/BoardMirror.cs`）に渡す。Core は条件を判定して再生用の関数にキーを渡し、View が音源を読み込んで鳴らす。二重再生を防ぐため、同じ音を演出から直接鳴らさない。

| イベント | 条件 | キー |
|---|---|---|
| CardDrawn | 1 枚引くごと | draw |
| Charged / Boosted | チャージまたはブースト成立時 | charge |
| ResonanceGenerated | Amount > 0 | resonance |

1. 音源を `MiraesChronicle/Assets/Resources/Audio/SE/se_<キー>.wav` に置く。音だけを替える場合は同名で差し替え、既存の .meta を残す。
2. 新しい音には BattleSounds にキー定数を追加する。鳴らす条件やキーを変えるときは OnEvent の対応分岐と上表を更新する。
3. `docs/art_manifest.tsv` に se_draw 行を参考にキー、作者、相対パス、出典 URL、ライセンスと利用条件、加工内容を記録する。リポジトリ直下で `python3 tools/dev/gen_credits.py` を実行し、`python3 tools/dev/gen_credits.py --check` で生成結果を確認する。
4. 条件を満たすときだけ正しいキーが渡ることをテストし、Unity で音量と重複再生の有無を確認する。

## 2. フォルダの地図
| PC（正本） | コンテナ（作業コピー） | 内容 |
|---|---|---|
| `D:\CardGameWork\MiraesChronicle\` | `/home/claude/work/MiraesChronicle/` | Unity プロジェクト |
| `…\Assets\Scripts\Core` `AI` `View` `Sim` | 同じ | ランタイムのコード |
| `…\Assets\Editor\` | 同じ | エディタ拡張 |
| `…\Assets\Resources\CardArt\` `Fonts\` `Credits.txt` | 同じ | 絵（256x256 PNG）・フォント・ゲーム内クレジット |
| `D:\CardGameWork\docs\` | `/home/claude/work/docs/` | 資料・レビュー記録（`docs/reviews/`）・`art_manifest.tsv`・`CREDITS.*`・`licenses/` |
| `D:\CardGameWork\tools\` | `/home/claude/work/tools/` | `build.bat` `run_autotest.bat` `play.bat` `pipeline.bat`（CP932・CRLF） |
| `D:\CardGameWork\tools\dev\` | `/home/claude/work/tools/dev/` | Claude 用スクリプト（D1〜D4、check_all.sh） |
| `D:\CardGameWork\dotnet\` | `/home/claude/work/dotnet/` | 単体テストとシミュレーション（`Tests/Program.cs`、`build_tests.sh`） |
| `D:\CardGameWork\Build_Unity6\` | なし | ビルド出力（旧 `Build\` は 2022.3 版。比較用に残す） |
| `D:\CardGameWork\logs\` | なし | build.log・player.log・autotest_editor・autotest_player・balance |
| `D:\CardGameWork\UserDecks\` | なし | エディタで作ったマイデッキ（ビルド版は `Build_Unity6\UserDecks\`） |
| `D:\CardGameWork\backup\2022.3.22f1\` | なし | 移行前の設定 |
| `D:\CardGameWork\releases\` | なし | 配布用 zip と manifest（T4 が作る。同期の範囲外） |
| `D:\CardGameWork\docs\cards.csv` | 同じ | カード一覧（`Tests.dll --catalog` で作る正本。check_all が鮮度を確かめる） |
| `D:\CardGameWork\docs\README_PLAYER.txt` | 同じ | プレイヤー向けの説明の正本（T4 が版を入れて zip に入れる。CRLF） |
| なし | `/home/claude/harness/` | Unity の参照 DLL（refs6）とコンパイル確認 |

- コンテナはセッションが変わると消える。**正本は PC の D:\CardGameWork**。新しい会話では、まず PC から必要なファイルを読み戻す。

## 3. 作業の流れ
1. **変更案**: `docs/PROPOSAL_vX.Y.md` を `docs/templates/PROPOSAL_TEMPLATE.md` から書く。ユーザーの依頼は原文で残す。
2. **3 者レビュー（Round1）**: A・B・C に個別に依頼する（`docs/templates/review_prompts.md`）。記録は `docs/reviews/vXY_review_[A-C].md`。
3. **相互レビュー（Round2）**: 互いの記録を読んで賛否を書く（`vXY_round2_[A-C].md`）。メインがまとめ（`vXY_round2.md`）を書き、変更案の **§9 確定事項** に反映する。§9 は §1〜§8 より優先する。
4. **実装**: 2026-12-07 からは原則 Codex が行う。Claude が `docs/codex/tasks/<ID>.md`（ひな形 `docs/templates/CODEX_TASK_TEMPLATE.md`）を書き、Codex は PC でブランチを切って実装し `docs/codex/reports/<ID>.md` に報告する（`docs/AI_WORKFLOW.md` §2・§3）。軽い修正は Claude が自分で行ってよい。
5. **コードレビュー**: B と C（`vXY_code_[B,C].md`。Codex の実装なら `<ID>_code_[B,C].md`）。[必須] は Codex に差し戻すか、軽ければ Claude が直す。
6. **確認**: §4 の手段をすべて通す → PC に転送（§5）→ エディタで確認 → `docs/checklists/release.md`。
7. **資料の更新**: CHANGELOG・HANDOFF・SPEC（ルールが変わったとき）・ROADMAP・`docs/codex/TASKS.md`。`check_all.sh` が OK。

- 定型作業: `docs/checklists/add_card.md`（W1）、`add_effect.md`（W8）、`new_screen.md`（画面の追加）、`version_upgrade.md`（Unity の更新）、`release.md`（配布）。
- レビュアーはソースを変更しない。記録はコンテナの `docs/reviews/` に書く。

## 4. 確認の手段
| 手段 | どこで | 見るもの |
|---|---|---|
| `tools\pipeline.bat`（§4.1） | PC（エディタを閉じて） | コンパイル・Validate・ビルド版の自動テスト・写真・単体テストとシミュレーションを 1 回で実行（選べばビルドの確認・配布フォルダまで）。`PIPELINE OK`、結果は `logs\pipeline\<日時>\report.md` |
| `bash tools/dev/check_all.sh` | コンテナ | 6 段（netstandard2.1 / Unity 6 参照のコンパイル / 単体テスト / シミュレーション / baseline 照合 / 資料の古さ）がすべて OK、終了コード 0 |
| `cd dotnet && bash build_tests.sh && dotnet out/Tests.dll` | コンテナ | `Unit tests: passed N, failed 0`、`SIM PASS`、`DECK SIM PASS` |
| `dotnet out/Tests.dll --puzzles` | コンテナ | パズル 12 問の全手順の総当たりだけを行う（数秒）。`failed 0`。カードの数値・反応・攻撃の処理を変えて問題が壊れたら、ここで分かる（全体の単体テストにも含まれる） |
| `EnergyCharge/Validate Project` | エディタ | Console に `[EnergyCharge][Validate]` のエラー 0（警告は可） |
| `EnergyCharge/Tools/Balance Simulation` | エディタ | 判定 OK／注意／NG。結果は `logs/balance/balance_*.md` `.csv` |
| `EnergyCharge/Run AutoTest (Play Mode)` | エディタ | `logs/autotest_editor/autotest_report.txt` に `errors=0` |
| `EnergyCharge/Build Windows` | エディタ | `[EnergyCharge] Build result: Succeeded`。ビルド前に T5 が自動で走り、エラーなら止まる |
| `EnergyCharge/Build + Player AutoTest` | エディタ | ダイアログと `logs/autotest_player/summary.txt` が OK（合格条件 7 項目）。summary にビルドの GUID が入る |
| `EnergyCharge/Package Release`（T4） | エディタ | 前提（ビルドの GUID が T3 と一致・Validate・CREDITS）→ `releases/ミラエス・クロニクル_v<版>_<日付>.zip` と manifest。知らないファイルがあれば止まる |
| `EnergyCharge/Tools/Card Catalog`（T1） | エディタ | 全カードの表・検索・検証（問題の行が赤）。「CSV に書き出し」は `logs/cards.csv` |
| `dotnet out/Tests.dll --catalog <path>` | コンテナ | `docs/cards.csv` の作り直し（カードやプリセットを変えたら必ず） |
| `dotnet out/Tests.dll --balance <dir> <n> --per-pair-seed` | コンテナ | 組ごとの seed で総当たり（デッキを足しても同じ組の試合が変わらない。既定は従来の通し番号） |
| `bash /home/claude/harness/check_unity6.sh` | コンテナ | Unity 6 の参照 DLL（`refs6`。PC の Unity から stage したもの）でのコンパイル。check_all.sh の 2 段目と同じ |
| `tools/build.bat` | PC（エディタを閉じて） | `logs/build_exitcode.txt` が 0、`logs/build_errors.txt` |
| `tools/run_autotest.bat` | PC（ユーザーが実行） | ビルド版の自動テスト（`logs/autotest/`、`logs/player.log`）。T3 で代わりにできる |

- 速い確認は 1 組 100 戦、判断用は 400 戦。勝率の正本は dotnet の結果（エディタの Mono と差が出たら「既知の差」として CHANGELOG に記録）。
- スクショは目でも見る: 日本語の豆腐（□）がない、タイトルの版の表記、クレジット画面（23_・24_）、デッキ編集（10_〜14_）。

### 4.1 確認とビルドの一括実行（`tools/pipeline.bat`。MC-20261223-04）
Unity エディターとゲームを閉じ、作業フォルダ（`D:\CardGameWork` か git worktree）で実行する。中身は `tools/dev/pipeline.ps1`。

```bat
rem 確認だけ（工程 1〜5。引数なしと同じ）
tools\pipeline.bat check

rem ビルドまで（1〜5 と、できたビルドの中身の確認）
tools\pipeline.bat build

rem 配布まで（build と、配布 zip・配布フォルダの作成）
tools\pipeline.bat dist

rem Build_Unity6 に旧名のビルドが残っているとき（一時的によけ、終わったら戻す）
tools\pipeline.bat dist -ParkOldBuild

rem 今回だけ別の場所の Unity を使う
tools\pipeline.bat check -UnityPath "E:\Unity\6000.3.29f1\Editor\Unity.exe"
```

| 工程 | 使う仕組み | check | build | dist |
|---|---|---|---|---|
| 1. コンパイル確認 | Unity のバッチ起動。`error CS` が 0 件 | ○ | ○ | ○ |
| 2. Validate | `ProjectValidation.ValidateBatch`（T5 と同じ検査） | ○ | ○ | ○ |
| 3. ビルドと Player AutoTest | `PlayerAutoTest.RunBatch`（T3 と同じ。合格条件 7 項目、アプリの音量 10%） | ○ | ○ | ○ |
| 4. 写真の保存 | T3 の写真を `logs\pipeline\screenshots\` に写す（毎回入れ替え） | ○ | ○ | ○ |
| 5. 単体テストとシミュレーション | `dotnet/Tests`・`dev_tests/foundation`（引数は check_all と同じ） | ○ | ○ | ○ |
| 6a. ビルドの中身の確認 | 必要なファイル・CREDITS・licenses・ビルドの GUID | - | ○ | ○ |
| 6b. 配布 zip と配布フォルダ | `ReleasePackager.PackageBatch`（T4 と同じ）→ `releases\ミラエス・クロニクル_v<版>_<日付>\` | - | - | ○ |

- **`check` でもビルドは作る**（Player AutoTest はビルド版を動かすため）。`Build_Unity6` は 3 つの段階とも更新される。
- 失敗した工程で止まり、残りは「未実行」になる。終了コードは 0＝成功、1＝工程の失敗、2＝始める前の確認で中止。
- **Unity の場所は `tools/build.bat` の `set "UNITY=…"` の 1 行だけで決まる**（`pipeline.ps1` はこの行を読む）。プロジェクトと違う版の Unity では動かさない。
- .NET 8 SDK があればそれを、無ければ Unity 同梱の .NET と Roslyn を使う（PC に SDK を入れなくてよい）。
- 既知の失敗（単体テストの V7b-R01・V7b-R02）は合格扱いで、報告には残す。それ以外の失敗が 1 件でもあれば止まる。直したら `pipeline.ps1` の `$KnownUnitFailures` から消す。CRITERIA94 と BASELINE は今も FAIL が既知なので、記録だけして合否に入れない。先攻勝率は 40〜60% を外れると「注意」に出る。
- ビルドは `Main.unity` など追跡中のファイルも書き換える。ツールは戻さず、増えた変更を報告の「注意」に並べる。
- `pipeline.ps1` は UTF-8（BOM 付き）のまま保存する（Windows PowerShell 5.1 は BOM が無いと CP932 として読む）。

## 5. PC への転送手順（Claude 側）
コンテナで変更したファイルを PC の D:\CardGameWork に書く手順。**この順番を崩さない。**
1. `python3 tools/dev/sync_plan.py <files...>`（または `--changed`）
   - 台帳 `tools/dev/sync_ledger.json` と比べて変更分を選び、`/mnt/user-data/outputs/` に cp し、cp 後の sha256 を照合して `tools/dev/last_manifest.json` を書く。device_commit_files 用の JSON が出る。
2. **5 秒以上待つ**（cp の直後に commit すると古い版が書かれる）。
3. device_commit_files に 1 の JSON を渡す（50 ファイルを超えたら分ける）。PC に既にあるファイルを上書きするときは、先に device_stage_files で読んで、返った `mtimeMs` を `expectedMtimeMs` に付ける（2026-12 から、読んでいないファイルの上書きは拒否される）。
4. uploads の該当ファイルを消してから、device_stage_files で読み戻す。
5. `python3 tools/dev/verify_sync.py` → すべて一致したときだけ台帳が更新される。NG なら 1 からやり直す。
- 削除・名前の変更は commit ではできない。一覧にしてユーザーに頼むか、手作業に回す。
- 新しい会話では台帳が無い。PC の正本を読み戻して台帳を作り直してから使う。
- .bat は CP932・CRLF のまま扱う（改行や文字コードを変換しない）。

## 6. PC の画面操作の注意
- Unity: `D:\Unity\インストール場所\6000.3.29f1\Editor\Unity.exe`。プロジェクトは Unity Hub に登録済み。
- 操作できるアプリ: Unity Hub、Unity 6000.3.29f1（と旧 2022.3.22f1）。エクスプローラーはクリックだけ（ダブルクリックと文字入力は不可）。ファイル選択ダイアログへの入力も不可。
- ユーザーのほかの Unity（2022.3.6f1、VRChat 系）が起動していることがある。**触らない**。
- ダイアログを出すメニュー（シーン保存の確認など）は、変更が無いときに出ないことを先に確かめる。モーダルが出ると操作が止まる。
- `.bat` はエクスプローラーから起動できないので、ユーザーに頼むか、エディタのメニュー（T3 など）で代わりにする。

## 7. よくある落とし穴
| 症状 | 原因 | 対処 |
|---|---|---|
| スクリプトを変えたのにエディタに反映されない | 自動リフレッシュが効かないことがある | `Assets > Refresh`（Ctrl+R）。だめならエディタを再起動。プレイヤーのビルドは毎回コンパイルし直す |
| PC のファイルが古い版になった | outputs への cp の直後に device_commit_files を呼んだ | §5 の手順（sync_plan → 5 秒 → commit → 読み戻し → verify_sync） |
| Hub で別のプロジェクトを開いてしまった | エディタを閉じた後に Hub の行が並べ替わる | クリック前に必ずスクショを撮り直して座標を確かめる（v0.6 で PUNK RINDO を誤って開いた） |
| 入力欄で ESC を押すと文字が元に戻る／ダイアログが開く | Legacy InputField の仕様と IME。ESC は IME の変換取り消しにも使われる | ゲームは入力中の ESC に 1 フレームの猶予を置いている。画面操作で文字を打つときは IME をオフ（半角）にする。変換中に「保存」を押すと未確定の文字は保存されない |
| エディタの Console にフォント読み込みエラーが 2 件 | Unity のインストール先パスの日本語（`インストール場所`） | プロジェクトとは無関係。無視してよい |
| ビルドしたのに exe の日時が変わらない | Unity 6 は差分ビルド | 成否は `ミラエス・クロニクル_Data` の更新日時とログの `Build result` で確かめる |
| バッチビルドが動かない | エディタでプロジェクトを開いたまま | build.bat はエディタを閉じて実行する（Lockfile の警告が出る） |
| ビルドが検証エラーで止まる | T5（IPreprocessBuildWithReport） | Console の `[EnergyCharge][Validate]` の行を見て直す |
| カード文に英字の enum 名が出る | `CardText.Effect` / `Describe` に case が無い | `docs/checklists/add_effect.md` の 3 |
| 勝率がエディタと dotnet で違う | Mono と .NET の差（Dictionary の列挙順など） | 判断は dotnet の結果で行う |
