# 開発体制の整理（2026-12-07）資料レビュー — レビュアー C（QA・資料）

- 対象: README.md、AGENTS.md、docs/HANDOFF.md、docs/DEVELOPMENT.md（§0・§1・§3）、docs/ROADMAP.md、docs/AI_WORKFLOW.md、docs/codex/（TASKS.md・tasks/MC-001・MC-002）、docs/templates/CODEX_TASK_TEMPLATE.md、docs/planning/README.md、docs/reviews/mc_audit_spec.md・mc_audit_arch.md
- 実行: `bash tools/dev/check_all.sh` → 全段 OK（段 6「資料の古さ」も OK）。新しい資料の `…` のパスも手で確かめた（無いのは今後作るファイル `check_win.ps1`・`reports/MC-001.md` と、README の `\` 区切りの表記だけで、問題なし）。
- 判定: **条件付き合格**（[必須] 1 件）

## 6 種の資料の置き場所
| 依頼の資料 | 正本 | 一意に辿れるか |
|---|---|---|
| プロジェクト概要 | README.md「プロジェクト概要」 | 可（ただし DEVELOPMENT §0 では「遊ぶ人向け」のまま → 推奨 2） |
| 現在の開発状況 | docs/HANDOFF.md §2・§3・§6 | 可 |
| システム構成 | docs/DEVELOPMENT.md §1（影響範囲は mc_audit_arch.md） | 可 |
| ロードマップ | docs/ROADMAP.md | 可 |
| Codex 向けタスク | docs/codex/TASKS.md → tasks/ | 可 |
| 役割分担と作業ルール | docs/AI_WORKFLOW.md（要約が AGENTS.md） | 可 |

重複ファイルは作られていない（AGENTS.md は Codex 用の要約で、正本が AI_WORKFLOW と明記されている）。10 項目のルールは AI_WORKFLOW §7 の 1〜10 にすべてあり、5 要素はひな形の §1・§3・§4・§6・§7 にある。

## [必須]
1. **テストの置き場所が資料ごとに食い違う。** HANDOFF §5 は「PC の `dev_tests\` は v0.7 以前の古い置き場（今は `dotnet\`）」。ところが DEVELOPMENT §2 は `D:\CardGameWork\dev_tests\` ↔ コンテナ `dotnet/` と対応させ、README のフォルダ表も `dev_tests\` を「単体テストとシミュレーションのソース」と書き、`dotnet\` が無い。AGENTS.md・MC-002 は `dotnet/` を前提にしているのに、Codex に最初に読ませる DEVELOPMENT が古い。→ DEVELOPMENT §2 と README の表を `D:\CardGameWork\dotnet\` に直し、`dev_tests\` は「旧置き場（未使用）」とする。

## [推奨]
1. **段 6 は新しい資料を見ていない。** check_docs.py が読むのは DEVELOPMENT.md と checklists/*.md の 6 件だけ。AGENTS・AI_WORKFLOW・ROADMAP・HANDOFF・README・docs/codex/ は対象外なので、段 6 が OK でもこれらの古さは確かめられていない。今後の作業の対象に入れる（指示書を書くなら MC-002 の後で可）。それまでは、段 6 の OK を「資料の完了条件」とする DEVELOPMENT §0 の書き方に「対象は DEVELOPMENT と checklists」と添える。
2. **DEVELOPMENT §0 の README の役割が古い。** 「遊ぶ人向け」のままだが、README は今回「プロジェクト概要」の正本になった。「概要・遊び方・フォルダ構成」に直す。§0 の表に `AGENTS.md` と `docs/planning/` の行も足すと、6 種＋企画の置き場所が 1 つの表で辿れる。
3. **資料の更新の範囲が 2 か所で違う。** DEVELOPMENT §3-7 は「CHANGELOG・HANDOFF・SPEC」、AI_WORKFLOW §2 は「SPEC・CHANGELOG・HANDOFF・ROADMAP」。§3-7 に ROADMAP と `docs/codex/TASKS.md`（状態の更新）を足してそろえる。
4. **README「構成」に Sim が無い。** Core・AI・View・Editor の 4 つだけ。`Assets/Scripts/Sim`（開発用。配布から外す予定 MC-009）を足す。「マイデッキ（v0.6）」の見出しの版表記も今は不要。
5. **指示書のひな形にルール 7（影響範囲）の欄が無い。** AI_WORKFLOW §2 は重要な変更の前に影響範囲を説明するとしているので、ひな形に「影響範囲（保存データ・baseline・公開 API・ビルド）」の欄を足す。
6. **MC-002 の前提（.NET SDK）が確認事項に無い。** TASKS.md は「.NET SDK が PC に入っているか」を待っているが、HANDOFF §6-4 には Git しか無い。§6-4 に .NET SDK 8 以上の有無（無ければインストールの許可）を足す。

## [任意]
1. MC-002 に件数（「160 件」「passed 160」「34600 試合」）が直書きされている。「数値は HANDOFF と CHANGELOG だけ」の決まりから外れ、テストが増えると古くなる。完了条件は「failed 0、件数は HANDOFF §2 の最新と同じ」とする方が保守しやすい（指示書は渡す時点の値として残すなら、その旨を一言）。
2. HANDOFF §1 の「全 10 項目は AI_WORKFLOW §7」に対し、§7 は 13 項目（11〜13 は従来のルール）。「§7 の 1〜10」と書く。
3. DEVELOPMENT・CHANGELOG・SPEC の題名が旧称のまま。正式名称の反映範囲（HANDOFF §6-1）の回答後にそろえる、と HANDOFF §6-1 に一言あるとよい。
4. ROADMAP の行数（Bootstrap.cs 1344 行、BattleScreen.cs 1121 行）はすぐ古くなる。「監査 arch の時点」と出典を添える。
5. 今回の体制変更は版を上げないので CHANGELOG に節が無い（HANDOFF §3 にだけある）。決まりどおりだが、次の版の節で「2026-12-07 体制変更」を 1 行触れると経緯が追える。
