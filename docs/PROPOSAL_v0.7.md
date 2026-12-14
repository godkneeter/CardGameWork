# PROPOSAL v0.7 — 開発を楽にするツールと資料

## 0. 依頼（原文）
「今後の開発をスムーズに進めるため、今後発生されるであろうと予測される作業を簡略化するためのツール、コンテンツを作成、管理してください。」

## 1. これまでの作業から予測される、今後よくある作業と現状の手間
| # | 予測される作業 | 現状の手間 |
|---|---|---|
| W1 | カードの追加・調整（v0.3 で 12 枚追加） | CardDatabase.cs を手で書く → 絵を探してダウンロード → art_manifest.tsv・CREDITS 3 か所を手で更新 → 絵や表記の漏れは目視でしか見つからない |
| W2 | バランス調整 | シミュレーションはコンテナの dotnet でしか回せない（PC 側では不可）。結果は標準出力だけで、比較しにくい |
| W3 | ビルドと動作確認 | Build Windows → Run AutoTest を別々に実行。ビルド版の AutoTest はユーザーに bat のダブルクリックを頼む必要がある |
| W4 | 配布 | 手作業でフォルダをまとめる。バージョン表記がタイトルの文字列に直書き |
| W5 | 仕様変更のたびの 3 者レビュー | 毎回、変更案・レビュー依頼文・まとめを一から書いている |
| W6 | PC への転送（Claude 側の作業） | cp 直後の転送で古い版が書かれる事故が起きた。照合は手作業 |
| W7 | 引継ぎ・新しい会話での再開 | HANDOFF.md が時系列で長くなり、全体像（構成・手順）を探しにくい |

## 2. 作るもの

### 2.1 Unity エディタのツール（メニュー `EnergyCharge/…`、EnergyCharge.EditorTools）
- **T1 カードカタログ**（`EnergyCharge/Tools/Card Catalog`、EditorWindow）
  - 全カードを表で表示する（ID・名前・属性・コスト・種類・攻撃/体力・効果文・絵の有無・クレジットの有無・プリセットでの採用枚数）。
  - 属性・種類で絞り込み、名前で検索できる。
  - 「検証」ボタンで ProjectValidator（T5）を実行し、問題のある行を赤く表示する。
  - 「CSV に書き出し」で docs/cards.csv（カード一覧）を作る。
- **T2 バランスシミュレーション**（`EnergyCharge/Tools/Balance Simulation`、EditorWindow）
  - 対象デッキはプリセット 4 種とマイデッキ（有効なものだけ）からチェックで選ぶ。設定は「1 組あたりの試合数」「seed」。
  - 全組み合わせ（先後を入れ替える）を CPU 同士で戦わせる。進捗バーとキャンセルを付ける。
  - 結果: デッキ別の勝率、組み合わせ表、先攻勝率、平均手番、山札切れ率、例外数。
    - 画面に表示する。
    - `logs/balance/balance_yyyyMMdd_HHmmss.md` と `.csv` に保存する。
    - 前回の結果との差分（勝率の増減）も表示する。
  - シミュレーションの本体は、新しいアセンブリ **EnergyCharge.Sim**（noEngineReferences、Core と AI を参照）に置く。dotnet のテストからも同じコードを使い、二重管理をなくす。
- **T3 ビルド＋ビルド版の自動テスト**（`EnergyCharge/Build + Player AutoTest`）
  - Build Windows を実行する → 成功したら `Build_Unity6/EnergyChargeDuel.exe -autotest -shotdir logs/autotest_player -logFile logs/player.log` を起動する → 終了を待つ（タイムアウト 20 分。待っている間は進捗バーとキャンセル）→ 終了コードと autotest_report.txt の要約をダイアログに出す。
  - ユーザーに bat のダブルクリックを頼まずに、ビルド版の確認まで終わる。
- **T4 配布パッケージ**（`EnergyCharge/Package Release`）
  - バージョンは Core の `GameVersion.Number` で一元管理する。タイトル表記と PlayerSettings.bundleVersion もここから取る。
  - Build_Unity6 を `releases/EnergyChargeDuel_v<版>_<yyyyMMdd>.zip` にまとめる。UserDecks・ログ・*.pdb は除き、CREDITS.txt・licenses・README_PLAYER.txt（遊び方の短い説明）を入れる。
  - zip の中身の一覧と SHA-256 を `releases/…_manifest.txt` に書き出す。
- **T5 プロジェクト検証**（`EnergyCharge/Validate Project` と、ビルド前の自動チェック IPreprocessBuildWithReport）
  - 検証項目:
    - 全カードに Resources/CardArt/<artKey>.png がある。
    - art_manifest.tsv に行がある。
    - CREDITS 3 か所が一致し、エンジンの版が GameVersion と一致する。
    - プリセットが有効（DeckRules）。
    - カード ID が重複していない。
    - 効果テキストが空でない。
    - 未使用の絵ファイルがない（警告）。
  - エラーがあればビルドを止める（警告は止めない）。

### 2.2 資料（docs/）
- **C1 DEVELOPMENT.md**（開発ガイド。新しい会話で最初に読む 1 枚）
  - 構成図（アセンブリと主要クラス）、フォルダ地図。
  - 作業手順: カード追加、バランス調整、画面追加、ビルド・テスト・配布。
  - よくある落とし穴（エディタが再コンパイルしない、転送の照合、Hub の座標、IME と ESC など）。
- **C2 チェックリスト** docs/checklists/: `add_card.md`、`release.md`、`version_upgrade.md`（Unity の更新）、`new_screen.md`
- **C3 テンプレート** docs/templates/: `PROPOSAL_TEMPLATE.md`、`REVIEW_TEMPLATE.md`（重要度・判定の書式）、`review_prompts.md`（A/B/C/D の依頼文のひな形。Round1・Round2・コードレビュー）
- **C4 CHANGELOG.md**: v0.1〜v0.6 の変更を版ごとに 1 か所にまとめる（SPEC の §19〜§23 から要約する）。
- **C5 HANDOFF.md の整理**: 「現在の状態」と「進行中の作業」を先頭に置く。過去の経緯は CHANGELOG に移す。

### 2.3 Claude 側の作業用スクリプト（tools/dev/。コンテナでも PC でも同じ物を持つ）
- **D1 `sync_plan.py`**: 変更したファイルを列挙し（git が無いので sha256 の台帳 `tools/dev/sync_ledger.json` と比較する）、outputs へのコピーと device_commit_files 用の JSON を作る。
- **D2 `verify_sync.py`**: device_stage_files で読み戻したファイルとコンテナのファイルを照合し、不一致を一覧にする（W6 の事故の再発防止）。
- **D3 `check_all.sh`**:
  - Core を netstandard でコンパイルする。
  - Core・AI・Sim・View・Editor を Unity 6 の参照でコンパイルする。
  - dotnet の単体テストとシミュレーションを回す。
  - 結果を 1 行ずつ「OK/NG」で出す。
  - check_unity6.sh の net8 の問題（R-1）も、この中で netstandard の参照に寄せる。

### 2.4 スキル（Claude の手順書）の提案
このプロジェクトでの定型手順（3 者レビューの進め方、PC への転送と照合、Unity の操作手順）を、propose_skills でスキルとして提案する。保存するかはユーザーが決める。

## 3. 対象外
- カードを外部データ（JSON や ScriptableObject）に移す大きな作り替え。T1 と T5 で漏れを防げるので、今回はしない。将来カードが 100 枚を超えたら検討する。
- CI（GitHub Actions など）。リポジトリが無いため。

## 4. テスト
- check_all.sh がすべて OK であること。
- EnergyCharge.Sim に移した後も、既存の dotnet テスト 80 件とシミュレーションの結果（seed 固定）が変わらないこと。
- エディタで次を確認する:
  - T1: 表示・CSV の出力・検証。
  - T2: 小さい設定（1 組あたり 10 戦）で結果ファイルができ、dotnet の同じ seed と一致する。
  - T3: ビルド版の AutoTest が errors=0 で、ダイアログに要約が出る。
  - T4: zip ができ、UserDecks と pdb が入っていない。
  - T5: わざと絵を 1 枚外すとビルドが止まる（確認後に戻す）。

---

# 9. 確定事項（Round1・Round2 の反映。docs/reviews/v07_round2.md）
以下は §1〜§4 より優先する。

## 9.0 範囲
- **v0.7a（今回）**:
  - Sim の切り出し、T2（出力と、エディタの画面）
  - T5、GameVersion、T3
  - D1〜D4（D4 は CREDITS の生成を先に作り、絵の描画は時間があれば）
  - C1〜C5（チェックリストは add_card、add_effect、release）
- **v0.7b（次回）**: T4 の zip の自動化（今回は release.md の「入れるものリスト」を手作業の確認項目にする）、T1 のウィンドウと cards.csv、new_screen.md と version_upgrade.md、組ごとの seed、スキル化（提案はこの会話の最後に 1 回だけ行う）。
- 予測される作業に **W8 新しい効果・キーワードの追加** を加える（Enums → GameEngine → Rules.Describe → CpuPlayer → イベントと演出 → テスト）。

## 9.1 EnergyCharge.Sim（新しいアセンブリ。noEngineReferences、Core と AI を参照）
- `class SimDeck { string Id; string Name; List<string> Cards; }`
- `class SimConfig { List<SimDeck> Decks; int GamesPerPair = 100; int Seed = 12345; }`
  - 組み合わせは全組（同じデッキ同士を含むかは今の RunSimulation に合わせる）× 先後。seed の振り方は今の RunSimulation と同じ。
- `static SimResult BalanceSim.Run(SimConfig cfg, Func<int,int,bool> progress = null)`
  - progress(済んだ試合数, 総数) が false を返したら中断する（Cancelled=true。結果は partial として比較に使わない）。
- `class SimResult`
  - Config、`string ConditionHash`（デッキの内容・試合数・seed・CardDatabase の定義・Rules の定数・CPU の設定から作る SHA-256 の先頭 16 文字）
  - Games、Exceptions、TurnLimitHits、ActionLimitHits、NotOver、DeckOuts、FirstPlayerWins、Cancelled、Seconds
  - `List<DeckStat> Decks`、`List<PairStat> Pairs`、`Dictionary<string,CardStat> Cards`（Drawn と Played。安くできれば）
- `class DeckStat`: Name、Games、Wins、WinRate、Lo95、Hi95（Wilson）、AvgTurns、FirstWinRate、SecondWinRate、EndReasons（OverReason ごとの件数）、Verdict（OK／注意／NG）
  - 目標帯は SPEC §16 の 35〜65%（先攻勝率は 45〜55%）。
  - 判定: 区間が帯に収まれば OK、点推定が帯の外で区間が帯にかかれば注意、区間が帯の完全に外なら NG。
- `class PairStat`: A、B、Games、AWins、Draws、AvgTurns
- `static class SimReport`: `ToMarkdown(SimResult r, SimResult prev = null)`（prev の ConditionHash が違えば「比較不可（条件が違う）」と出す）、`ToCsv(SimResult)`、`ReadCsv(string)`（前回の比較用）
- 不変条件（CheckInvariants）、Fingerprint、ミラーの照合、PlayOne は Sim に移し、dotnet のテストからは Sim を呼ぶ。
- 合否: 移す前の v0.6 で `baseline_v06.csv`（試合ごとの seed、先後、勝者、手番、終了理由）を出し、移した後の出力と 1 行も違わないこと。
- Mono（エディタ）との差: 試合ごとに比べる。一致しなければ 1 回だけ原因を調べ、直せなければ「既知の差」として記録する。判断に使う正本は dotnet の結果とする。

## 9.2 Core.Validation（noEngineReferences。dotnet でもテストする）
- `static List<ValidationIssue> ProjectValidator.Run(ValidationInput input)`。input はファイルの中身を文字列で渡す（Unity の API に依存しない）。
  - 渡すもの: カード絵のファイル名一覧、art_manifest.tsv、CREDITS 3 か所の本文、ProjectVersion.txt、GameVersion、CHANGELOG.md、フォントの有無、licenses の一覧。
- `ValidationIssue { bool IsError; string Code; string Message; }`。エラーの例:
  - 絵が無い
  - manifest に行が無い／manifest と CREDITS が一致しない
  - CREDITS 3 か所が不一致（正本は docs/CREDITS.txt。生成物と比べる）
  - CREDITS のエンジン表記が ProjectVersion と不一致
  - GameVersion が CHANGELOG の最新の節に無い
  - CC BY 3.0 の表記（作者・出典・ライセンス）または OFL.txt が無い
  - フォントファイルが無い
  - プリセットが無効、カード ID の重複
  - 効果文が空、または英字の enum 名がそのまま出ている（Rules.Describe の default 落ち）
- 警告の例: 使われていない絵。
- エディタ: `EnergyCharge/Validate Project` と、IPreprocessBuildWithReport（エラーがあれば BuildFailedException）。ログの接頭辞は `[EnergyCharge][Validate]`。

## 9.3 GameVersion
- `Core/GameVersion.cs`: `public const string Number = "1.2.0"; public const string Label = "v1.2";`
- タイトル表記は GameVersion から取る。
- PlayerSettings.bundleVersion は Setup と BuildWindows で設定する。ビルド前のチェックは一致の照合だけ。

## 9.4 T3 `EnergyCharge/Build + Player AutoTest`
- BuildWindows を `bool BuildWindowsCore(out string error)` と入口に分ける。
- ビルドが成功したら、先に `logs/autotest_player/`（中身）と `logs/player.log` を消す。
- 起動するコマンドは `Build_Unity6/EnergyChargeDuel.exe -autotest -shotdir <絶対パス> -logFile <絶対パス> -screen-fullscreen 0 -screen-width 1600 -screen-height 900`（引数は bat と同じ）。
- 待ち方は EditorApplication.update でのポーリング（WaitForExit は使わない）。
  - 待つ間は AssemblyReloadEvents で LockReloadAssemblies する。
  - pid と開始時刻を SessionState に残し、[InitializeOnLoad] で取り直す。
  - 進捗とキャンセルは Progress API で出す。
  - タイムアウトは 25 分。キャンセルとタイムアウトは NG とし、プロセスを終了させる。
- 合格条件（7 項目。すべて満たして OK）:
  1. 終了コード 0
  2. autotest_exitcode.txt が 0
  3. report の更新日時が開始時刻より後
  4. report に `errors=0` がある
  5. report に `WATCHDOG` と `FAIL` が無い
  6. `fallback=False`
  7. report に書かれたスクショ一覧がすべて実在し、player.log に `Exception:` で始まる行が無い
- 結果は `logs/autotest_player/summary.txt` に書き、ダイアログにも出す。

## 9.5 Claude 側のスクリプト（tools/dev/。PC にも置く）
- **D1 `sync_plan.py <files...>|--changed`**:
  - 台帳（`tools/dev/sync_ledger.json`、正しく転送できたファイルの sha256）と比べて、変更されたファイルを選ぶ。
  - 選んだファイルを outputs に cp し、cp した後の sha256 を照合して `tools/dev/last_manifest.json`（期待値）を書く。
  - device_commit_files 用の JSON を出す。
  - 実行後は 5 秒待つ。commit は cp から 5 秒以上あけて行う。
- **D2 `verify_sync.py`**:
  - 読み戻しの前に、uploads の該当ファイルを消すよう指示を出す。
  - last_manifest と、読み戻した uploads のファイルを照合する。読み戻しの mtime が commit 以降であることも確かめる。
  - 1 つでも欠けているか不一致なら NG にし、台帳は更新しない。すべて一致したときだけ台帳を更新する。
- **D3 `check_all.sh`**: 次の段をすべて回し、各段の OK/NG を表示して、最後に 1 つでも NG なら exit 1 にする。
  1. Core・AI・Sim を netstandard2.1 だけでコンパイル
  2. Unity 6 の参照で Core・AI・Sim・View（エディタ版とプレイヤー版）・Editor をコンパイル
  3. dotnet の単体テスト
  4. シミュレーション
  5. baseline の照合
  6. 資料の古さの検出（警告。DEVELOPMENT と チェックリストに出てくるパスが実在するか、メニュー名がコードにあるか、CHANGELOG に GameVersion の節があるか）
- **D4 `gen_credits.py`**: art_manifest.tsv と、docs/credits_header.txt（エンジン・フォントなどの定型部分）から、CREDITS.txt、CREDITS.md、Assets/Resources/Credits.txt の 3 つを生成する（正本は manifest とヘッダ）。絵の描画（rsvg-convert と PIL）は、時間があれば `make_card_art.py` として作る（取得した SVG は保存する）。
- テスト: D1 と D2 は捨てファイルで試す（一致、不一致、欠け、古い読み戻し）。

## 9.6 資料
- 役割は 1 つずつにする:
  - HANDOFF＝今の状態（先頭にユーザーの作業ルール）
  - DEVELOPMENT＝やり方
  - SPEC＝今のルール
  - CHANGELOG＝経緯
  - README＝遊ぶ人向け
  - テスト件数などの数値は手で二重に書かない（書くのは CHANGELOG と HANDOFF の最新の行だけ）。
- 更新の担当と時期: 各版の作業の最後に Claude が更新する。完了の条件は check_all.sh の資料の段が OK になること。
- チェックリスト（add_card、add_effect、release）には、手順・完了条件・確認するコマンドやメニューを書く。release.md には T5 → Build → T3 の手順と「入れるものリスト」を書く。
- テンプレート（PROPOSAL、REVIEW、review_prompts）には、役割・重要度・出力の書式・行数の上限を固定する。
- SPEC §0 などの古い記述（2022.3.22f1 など）を今の状態に直す。

## 9.7 実装体制
- D（新しい実装担当）: Sim、Core.Validation、GameVersion、dotnet のテストと baseline、D1〜D4
- E（新しい資料担当）: C1〜C5
- メイン: エディタのツール（T2 の画面、T5 の入口、T3、Setup と BuildWindows の変更）、タイトル表記、統合、PC での確認
- 実装の後、B と C がコードレビューを行う。
