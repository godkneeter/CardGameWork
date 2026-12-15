# AGENTS.md — Codex への作業ルール（ミラエス・クロニクル）

このリポジトリは Unity 6.3（6000.3.29f1）製のデジタルカードゲーム **ミラエス・クロニクル**（旧称・内部名: エナジーチャージ・デュエル / MiraesChronicle）です。返答・コメント・作業報告は **日本語** で書いてください。

## あなた（Codex）の役割
- Claude が書いた **実装指示書** `docs/codex/tasks/<ID>.md` に従って、C# の実装・修正・テスト・バグ修正・リファクタリングを行う。
- 指示書に無い仕様を独断で決めない。不明点は実装せず、作業報告の「質問」に書く。
- 役割分担と流れの全体: `docs/AI_WORKFLOW.md`。

## 最初に読む資料
1. 指示書 `docs/codex/tasks/<ID>.md`
2. `docs/DEVELOPMENT.md`（構成・手順・落とし穴）
3. `docs/SPEC.md`（ゲームのルール。実装と違う点は `docs/reviews/mc_audit_spec.md`）
4. `docs/HANDOFF.md`（今の状態）

## 構成（要点）
- Unity プロジェクト: `MiraesChronicle/`。コード: `Assets/Scripts/{Core,AI,Sim,View}`、エディター拡張: `Assets/Editor`。
- アセンブリ: `MiraesChronicle.Core`（ルール。**UnityEngine を参照しない**・netstandard2.1・C# 9 の範囲）← `MiraesChronicle.AI` ← `MiraesChronicle.Sim`（いずれも noEngineReferences）。`MiraesChronicle.View`（uGUI をコードで構築、Legacy Text）。`EnergyCharge.EditorTools`。
- 名前空間・asmdef 名・フォルダ名 `MiraesChronicle`・カード ID・プリセット ID は **変えない**（保存データと互換性のため）。
- `CardColor` の数値（Fire=0 … Dark=6）とカードの登録順を変えると、対局結果と baseline が変わる。変えない。
- 属性の数や並びを直書きしない（`Rules.ColorCount`・`Rules.ColorOrder`・`Rules.NonNeutralColors` を使う）。

## 守ること
- 作業は `D:\CardGameWork` の中だけ。フォルダの外へのインストールや設定変更はしない（必要なら報告に書く）。
- ブランチ `feature/<ID>-<短い名前>` で作業し、コミットの文は `<ID>: 内容`。`main` に直接コミットしない（MC-001 の最初のコミットを除く）。
- `.bat` は CP932・CRLF のまま（改行や文字コードを変換しない）。
- Unity の `.meta`: 新しいファイル・フォルダの `.meta` は Unity に作らせてから一緒にコミットする（手で作らない）。移動・改名・削除のときは `.meta` も一緒に扱う。
- `*.asmdef`・`ProjectSettings/`・`Packages/manifest.json` は、指示書にあるときだけ変える。
- ブランチを切り替えるときは Unity エディターを閉じておく（開いたままだと Library と .meta が混乱する）。
- Unity が作る `Library/`・`Temp/`・`Logs/`・`UserSettings/`、`Build*/`・`releases/`・`logs/`・`UserDecks/` は編集しない・コミットしない。
- 既存のテストの期待値や baseline（`dotnet/baseline_*.csv`）を、指示書の許可なく書き換えない。
- カード・効果文・プリセットを変えたら `docs/cards.csv` を作り直す（`docs/checklists/add_card.md`）。
- 参考作品（デュエル・マスターズ／MTG／ハースストーン／シャドウバース）のカード名・効果文・固有の用語・絵を使わない。
- 資料（SPEC・CHANGELOG・HANDOFF・ROADMAP）は Claude が更新する。必要な追記は作業報告に書く。

## テスト
- 単体テスト・シミュレーション: `tools/dev/check_win.ps1`（MC-002 で作成。それまではコンパイルの確認だけ）。
- Unity: エディターのメニュー `EnergyCharge/Validate Project`（エラー 0）、`EnergyCharge/Build + Player AutoTest`（7 項目合格）。Codex はエディターのメニューを実行できないので、これはユーザーか Claude が行う（報告に「Unity での確認が必要」と書く）。

## 作業報告
`docs/codex/reports/<ID>.md` に、変更したファイル・ブランチとコミット・実行したテストと結果・指示書から外れた点・質問を書く。
