# v0.7b コードレビュー C（QA・配布物・ライセンス・資料）

対象: `docs/PROPOSAL_v0.7b.md` §9 の実装（`docs/reviews/v07b_impl.md`）と、更新した資料（README_PLAYER.txt、checklists の release・new_screen・version_upgrade・add_card・add_effect、DEVELOPMENT.md、HANDOFF.md）、生成物の `docs/cards.csv`。CHANGELOG と SPEC は対象外（メインが執筆中）。
確認の方法: ソースと資料を読んだ。`bash tools/dev/check_all.sh` を実行した（**CHECK_ALL OK**。単体テスト 160 件 passed、cards.csv 一致、baseline 全行一致、資料の段 6 は警告 0）。docs/cards.csv は Python で中身を検査した。ソースは変更していない。

## 判定: 合格（[必須] なし）
提案レビューで出した M-1〜M-10 は、コンテナで確かめられる範囲ですべて満たされている（M-10 は CHANGELOG の作業なので対象外。§9.6 に形が確定している）。PC での確認（impl の「PC で確かめてほしいこと」1〜8 と §9.7）は未実施なので、それが通ることを完了の条件とする。

---

## M-1〜M-10 の確認

| # | 内容 | 結果 | 根拠 |
|---|---|---|---|
| M-1 | 許可・除外・Unknown、D3D12 と CrashHandler | OK | `ReleaseRules.Classify`。許可は直下の exe 2 つ・CREDITS・直下の `*.dll`、フォルダ `D3D12`・`_Data`・`MonoBleedingEdge`、`licenses` の 2 ファイルだけ。除外は、フォルダ名とファイル名を全段で見て許可より優先する。大文字小文字を区別せず、`\` は `/` にそろえる。`..`・絶対パス・ドライブ名・空の区切りは Unknown。README がビルドにあれば Unknown。Unknown が 1 つでもあれば zip を作らず一覧を出す（ReleasePackager の手順 2）。実物の一覧（`dotnet/fixtures/build_unity6_files.txt`、139 ファイル）でテスト V7b-R01 を行い、`_Data/Managed` の pdb 45 個と `UserDecks/settings.txt` が外れることを確かめている。`UserDecks*` で `UserDecks_autotest` も外れる |
| M-2 | 必須・正本との一致・プレースホルダ・古いビルド・作りかけの削除 | OK | 必須の確認は、圧縮の前（`MissingRequired`）と読み直しの後（`VerifyPackage`）の 2 回。CREDITS と licenses は docs の正本の SHA-256 と比べる。README は `{…}` が残っていないかを見る。前提に `Build_Unity6` の CREDITS と licenses が docs とバイト一致することがある（ゲーム内の表示と配布物が食い違わない）。tmp は CreateNew で作り、読み直して検証してから改名し、manifest を最後に書く。失敗したら finally で tmp を消し、改名の後に失敗したときは zip と manifest も消す |
| M-3 | ビルドの識別 | OK | `logs/last_build.txt` の guid と、summary.txt の `build:` を照合する。時刻は比べない。前提の判定は純粋関数で、テスト P01〜P05（guid 違い・版違い・FAIL・ファイル無し・T3 実行中など） |
| M-4 | cards.csv の書式 | OK | 実物を検査した。BOM が 1 つ、CRLF が 108 個で LF 単独と CR 単独は 0、見出しは 14 列、107 行（ユニット 75・スペル 31・トークン 1）。スペルの攻撃と体力は空欄。`= + - @` で始まるセルは 0（効果文の「+3/+3」は先頭でないので `'` は付かない）。引用符が必要なセルも 0。採用枚数の合計は 560（14 × 40）。InvariantCulture と Ordinal を使い、5 つのカルチャでバイト一致すること（V7b-C01） |
| M-5 | cards.csv の作り直しの手順 | OK | add_card.md §7 に「変えたら必ず。忘れると check_all の 3 段が NG」、add_effect.md に効果文の作り直し。DEVELOPMENT §4 にもコマンドがある |
| M-6 | 完了条件 | OK | §9.7 と impl の「PC で確かめてほしいこと」1〜8 に、次がすべて入っている: テスト用の UserDecks・展開して起動・展開先の削除・前提が NG の場合・`_2` の付番・T1 の CSV の一致 |
| M-7 | クレジットのスクロールを測る | OK | `CreditsTests` で次を確かめる: Content > Viewport、`verticalNormalizedPosition = 0` の後に位置が誤差 1px 以内、最後の行が Viewport の内側（TextGenerator の lines をワールド座標に直して比べる）、`23_credits_top`・`24_credits_end`、閉じた後に Credits ボタンがある。作者は本文から取り出して照合し（直書きしない）、`Font.HasCharacter` で全文字を、`characterCountVisible` で文字の欠けを確かめる。22 番の重複は 25 に改名して解消した |
| M-8 | version_upgrade のユーザーの選択と許可 | OK | §1 に「作業フォルダの外なので作業ルールの例外。版とインストール先はユーザーが選び、容量を伝えて許可」とある。R-6 の推奨（Scenes と .meta のバックアップとその方法、ugui、DX11 と Input、`Build_Unity6` の直書き、UI.dll は ScriptAssemblies から、ReleaseRules の更新、脆弱性の確認、T4 の zip で旧ビルドを残す）もすべて入った |
| M-9 | README_PLAYER | OK | 展開してから起動すること（zip の中から直接起動するとデッキが消える）、AppData の正しいパス、山札切れ（自分のドローのときだけ負け。効果のドローでは負けない）、速攻の例外がある。R-5 の SmartScreen・終わり方・引き継ぎの注意・decks.bak・Player.log の場所・アンインストール・DX11・1600×900・版の表記の違い（v1.3）も入った。CRLF（65 行）で BOM なし、`{VERSION}` は 1 回。記述は HowTo と GameEngine に合っている（チャージは 1 回で効果で 2 回まで、ライフ 20、右クリック、降参） |
| M-10 | CHANGELOG の見出し | 対象外 | §9.6 で `## v1.3.1 (v0.7b) — 開発ツール` に確定。執筆中の CHANGELOG の 16 行目にクレジットの AutoTest の記述が既にある |

ライセンス表記（CC BY 3.0・OFL 1.1）は、必須・正本との SHA-256 の照合・ビルドとのバイト一致の 3 つで、配布物とゲーム内の両方で満たされる。

---

## [推奨]
- **R-1 release.md §5 の除外の一覧が ReleaseRules の部分集合になっている。** release.md は `settings.txt`・`licenses\` と書いているが、実装は `settings.txt*` で、`licenses/` も 2 ファイルだけを許可する（ほかのファイルは Unknown）。`*_BackUpThisFolder…`・`crash*`・`*.old`・`.probe`・`Thumbs.db`・`desktop.ini` は release.md に無い。「主なもの。正は ReleaseRules」と一言添えるか、そろえる。読んだ人が、licenses に足したファイルも入ると誤解しないように。
- **R-2 HANDOFF の冒頭の「最終更新: 2026-12-01 14:45 JST（v0.7a 完了）」が古い**（§2 と §3d は更新済み）。v0.7b の完了時にそろえる。
- **R-3 除外の `crash*` はどの深さのファイル名にも当たる。** `_Data`・`MonoBleedingEdge` の中で将来 crash で始まる正規のファイルが出ると、Unknown で止まらずに黙って外れる。今の実物には当たるものが無い（V7b-R01）。気づけるように、version_upgrade.md の「出力が変わったら」の項目で manifest の `# excluded` を見る、と添える。

## [任意]
- O-1 README_PLAYER の「画面にその場所が表示されます」を「マイデッキの一覧の『保存先：』に表示されます」にする（§9.6 の文言どおりに）。
- O-2 クレジットの Expect に `creativecommons.org/licenses/by/3.0`・`推奨・承認` を足す。今も「本文 = Resources」と「Validator が Resources = docs と、docs の表記を検査」を合わせれば間接的に保証されているので、任意とする。
- O-3 `Font.HasCharacter` の判定が PC で想定と違ったときは、impl のとおり先に知らせてもらう。FAIL が本当に豆腐なのか、判定の方法の問題なのかを切り分けるため。

## PC での確認で特に見てほしい点（C の観点）
1. T4 の manifest の `# excluded` に `UserDecks/settings.txt	UserDecks*/` と pdb 45 行が並び、zip に入っていないこと。元の settings.txt の更新日時が変わっていないこと。
2. 展開先で exe を起動し、マイデッキを 1 つ保存したら、展開先の `UserDecks\` にできること。README_PLAYER.txt の 1 行目が `v1.3.1` になっていること。メモ帳で文字化けしないこと。
3. `24_credits_end.png` に「■ ルールの参考」の節の末尾が写っていること。
