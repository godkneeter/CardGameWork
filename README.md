# ミラエス・クロニクル（Unity 6.3 LTS）

旧称・内部名: エナジーチャージ・デュエル（フォルダ名 `EnergyChargeDuel`・exe 名・コードの名前空間 `EnergyCharge.*` は互換性のため当面この名前のまま）。

手札のカードをエネルギーゾーンに「チャージ」し、そのエネルギーをタップしてコストを払ってカードを使う、1対1（あなた vs CPU）のオリジナルのデジタルカードゲームです。デュエル・マスターズ、マジック：ザ・ギャザリング、ハースストーン、シャドウバースを参考にしつつ、ルールとカードは独自に作っています。

## プロジェクト概要
- 現在の版: v1.3.1（版の正本は `EnergyChargeDuel/Assets/Scripts/Core/GameVersion.cs`）。今の状態と確認事項は `docs/HANDOFF.md`、計画は `docs/ROADMAP.md`。
- 世界観: 7 属性（方針は 火・水・風・土・光・闇・無属性。今の実装は 炎・水・森・土・光・闇・無）。各属性に勢力・文明・種族を置く予定（企画中）。
- 開発体制: ChatGPT＝企画・仕様、Claude＝設計・レビュー・開発管理、Codex＝実装（`docs/AI_WORKFLOW.md`。Codex は `AGENTS.md` を最初に読む）。

## 遊び方
- `Build_Unity6\EnergyChargeDuel.exe` をダブルクリック（または `tools\play.bat`）
- 旧 `Build\` は Unity 2022.3.22f1 で作った版（比較用に残しています。2022.3.22f1 には CVE-2025-59489 があるため、今後は `Build_Unity6\` を使ってください）
- タイトルの「対戦する」で準備画面を開き、自分のデッキ（プリセット 14 種かマイデッキ。各 40 枚）と CPU のデッキ（ランダムか 14 種）を選んで対戦します。ルールは「遊び方」ボタンで確認できます。
- 配布用の zip は `releases\`（エディタの `EnergyCharge/Package Release` で作る）。プレイヤー向けの説明は zip に入る `README_PLAYER.txt`（正本は `docs/README_PLAYER.txt`）。

## フォルダ構成
| パス | 内容 |
|---|---|
| `EnergyChargeDuel\` | Unity プロジェクト（Unity Hub から 6000.3.29f1 = Unity 6.3 LTS で開く） |
| `Build_Unity6\` | Windows 版の実行ファイル（Unity 6.3）、CREDITS.txt、licenses\ |
| `Build\` | 旧版（Unity 2022.3.22f1）。比較用 |
| `UserDecks\` | エディタで作ったマイデッキ（ビルド版は `Build_Unity6\UserDecks\`） |
| `dotnet\` | 開発用の単体テストとシミュレーション（`Tests\`、baseline の CSV）。旧 `dev_tests\` は v0.7 以前の置き場 |
| `backup\2022.3.22f1\` | 移行前の ProjectSettings / Packages / シーンのバックアップ |
| `tools\build.bat` | バッチモードでビルド（エディタでこのプロジェクトを開いていない時に実行） |
| `tools\run_autotest.bat` | CPU 同士の自動対戦テスト（スクリーンショットを `logs\autotest\` に保存）。エディタのメニュー `EnergyCharge > Build + Player AutoTest` でも同じことができます |
| `docs\SPEC.md` | 現在のルールと仕様 |
| `AGENTS.md` | Codex への作業ルール |
| `docs\AI_WORKFLOW.md` | AI 間の役割分担と作業ルール |
| `docs\ROADMAP.md` | 開発ロードマップ |
| `docs\codex\` | Codex への実装指示書（`tasks/`）と作業報告（`reports/`） |
| `docs\DEVELOPMENT.md` | 開発ガイド（構成・手順・落とし穴） |
| `docs\CHANGELOG.md` | 版ごとの変更履歴（テスト結果の数値もここ） |
| `docs\reviews\` | レビュアー（A〜D）による変更案・コードのレビューと、調査の記録 |
| `docs\CREDITS.txt` | 素材クレジット（フォント: M PLUS 1p / OFL、イラスト: game-icons.net / CC BY 3.0） |

## エディタから
- メニュー `EnergyCharge > Build Windows` で `Build_Unity6\` に出力
- `EnergyCharge > Run AutoTest (Play Mode)` でエディタ上で CPU 同士の自動対戦テスト（結果は `logs\autotest_editor\`）
- `EnergyCharge > Setup Project` でシーンと設定を作り直し
- Play ボタンでそのまま遊べます

## 構成
- `Assets/Scripts/Core` … ルールエンジン（UnityEngine 非依存。テストとシミュレーションの結果は docs\CHANGELOG.md を参照）
- `Assets/Scripts/AI` … CPU（合法手をエンジンの複製で試して盤面を評価する貪欲法）
- `Assets/Scripts/Sim` … CPU 同士の総当たり・バランス計算・開発ツールの純粋関数（UnityEngine 非依存）
- `Assets/Scripts/View` … uGUI をすべてコードで構築した画面・演出・効果音（効果音は手続き生成）
- `Assets/Editor` … シーン生成・ビルド・開発ツール（Validate、バランス計算、カードカタログ、ビルド版の自動テスト、配布 zip）

## マイデッキ
- タイトルの「マイデッキ（編集・対戦）」から、自分のデッキを作って保存し、対戦に使えます。
- ルールは 40 枚ちょうど、同じカードは 3 枚まで（トークンは入れられません）。作りかけでも保存できます。
- 編集画面: 左クリックで追加、右クリックで 1 枚減らす。中央の詳細パネルと右のリストのボタンでも操作できます。
- 保存先: `Build_Unity6\UserDecks\decks.txt`（直前の版は decks.bak）。
- 対戦の準備画面で最後に選んだ組み合わせは、同じフォルダの `settings.txt` に保存します（v0.8b。「対戦開始」を押したときだけ。壊れていたら既定に戻ります）。
