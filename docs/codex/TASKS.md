# Codex 向け実装タスクの一覧

- 指示書は `docs/codex/tasks/<ID>.md`（ひな形 `docs/templates/CODEX_TASK_TEMPLATE.md`）、作業報告は `docs/codex/reports/<ID>.md`。
- 進め方は `docs/AI_WORKFLOW.md`、全体の順番は `docs/ROADMAP.md`。
- 状態: 準備完了（すぐ渡せる）／下書き（確認事項の回答待ち）／作業中／レビュー待ち／完了。

| ID | 題名 | 状態 | 指示書 | 待っているもの |
|---|---|---|---|---|
| MC-001 | Git の導入と最初のコミット | 準備完了 | `tasks/MC-001.md` | Git が PC に入っているか（入っていなければユーザーがインストール） |
| MC-002 | Windows で単体テストとシミュレーションを回す | 準備完了（MC-001 の後） | `tasks/MC-002.md` | .NET SDK 8 以上（とランタイム 8）が PC に入っているか |
| MC-003 | Unity MCP の導入 | 下書き | （方式が決まってから書く） | 方式の決定（HANDOFF §6-5） |
| MC-004 | アクション上限の判定を働かせる | 下書き | （方針が決まってから書く） | HANDOFF §6-6 |
| MC-005 | 仕様と挙動の差の解消（5 件） | 下書き | （方針が決まってから書く） | HANDOFF §6-6 |
| MC-006 | 属性のメタ情報を `AttributeInfo` に集める（挙動は変えない） | 下書き | （M0 の後に書く） | MC-001・MC-002 |
| MC-007 | 製品名などの定数を `ProductInfo` に集める | 下書き | （M0 の後に書く） | MC-001・MC-002 |
| MC-008 | AutoTest を `Bootstrap.cs` から分ける | 下書き | （M0 の後に書く） | MC-001・MC-002 |
| MC-009 | `EnergyCharge.Sim` を配布ビルドから外す | 下書き | （M0 の後に書く） | MC-001 |
