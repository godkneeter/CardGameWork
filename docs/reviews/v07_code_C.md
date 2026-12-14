# v0.7a コードレビュー C（QA・ドキュメント・運用）

対象:
- 資料: docs/DEVELOPMENT.md、checklists/（add_card・add_effect・release）、templates/、CHANGELOG.md、HANDOFF.md、SPEC.md §0〜§18、README.md
- ツール: Editor/PlayerAutoTest.cs、Editor/DevTools.cs、tools/dev/（sync_common・sync_plan・verify_sync・check_all.sh・check_docs.py・gen_credits.py・test_sync.sh）

実測（コンテナ）:
- `bash tools/dev/check_all.sh` は 6 段すべて OK。内訳は単体テスト 102 件 failed 0、gen_credits 一致、test_sync 26/26、baseline 10200 試合が全行一致、DOCS OK（パス 98 個・メニュー名 18 個）。
- 資料に出てくるメニュー名（`/` 区切りと `>` 区切りの両方）は、コードの MenuItem 6 つとすべて一致した。
- PC での結果（T3 は 7 項目 OK、47 ファイルが一致）は報告を受けただけで、summary.txt は見ていない。

凡例: [必須] = 直してから完了とする／[推奨] = 今回やるべき／[任意] = 余裕があれば

## 1. 自分の必須条件（v07_round2_C §4）が満たされているか
| 条件 | 状況 |
|---|---|
| T5: 版の照合を 2 つに分ける、CREDITS の生成、ライセンスとフォントの検証、英字の enum 名、BuildFailedException、`[EnergyCharge][Validate]` | 満たす（Validation.cs L300〜380、DevTools.cs） |
| T3: 非ブロッキング、25 分、絶対パス、bat と同じ引数、7 項目、古い結果の削除、summary、キャンセルとタイムアウトは NG | ほぼ満たす。リロード後に pid を取り直すときの照合が足りない（P-1） |
| Sim: baseline と完全に一致、T2 の判定と再現情報 | 満たす（check_all の 5 段目で cmp もする） |
| D1・D2: manifest を期待値にする、一致した後だけ台帳を更新、uploads の削除、mtime、欠けは NG、テスト | 満たす（test_sync.sh で不一致・欠け・古い・cp 後の照合を確認） |
| D3: netstandard2.1 の段、資料の段、途中で止めず最後に exit 1 | 満たす。資料の段の対象は狭い（D-2） |
| 資料: 役割の分担、SPEC の現状化、HANDOFF の先頭にユーザーのルール、add_effect と release | ほぼ満たす。HANDOFF の「現在の状態」が古い（H-1） |

## 2. HANDOFF・資料
- **[必須] H-1 HANDOFF §2・§3 が、報告された結果と食い違っている。**
  - 「ビルド版の自動テスト: まだ一度も実行していない」「単体テスト 80 件」「`PlayerAutoTest.cs` 作成中」が残っている。D とメインのチェック欄も [ ] のまま。
  - 実際には T3 が 7 項目すべて OK、テストは 102 件、check_all は 6 段 OK、転送は 47 ファイルが一致している。
  - 数値の正本は HANDOFF と CHANGELOG の最新の行だけ、と決めた（DEVELOPMENT §0）。新しい会話はまずこの HANDOFF を読むので、ここが古いと作業を誤る。
  - 修正案: HANDOFF §2 の最新の結果（日時・件数・T3 の PASS と summary.txt のパス・ビルドの日時）と §3 のチェック欄を更新する。CHANGELOG v1.2.0 の節にもテスト結果を 1 行足す。
- 良い点: HANDOFF §1 の先頭に、ユーザーの作業ルールがそろっている。3 者以上の事前レビュー、記録を見えるようにする、D:\CardGameWork の中で完結、50GB、95% で中断して引継ぎ、日本語、無料素材、40 枚のみ、の 8 つ。「CHANGELOG に移さない」とも明記されている。
- [推奨] D-2 check_docs.py が見ているのは DEVELOPMENT と checklists の 4 つだけ。
  - README.md、HANDOFF.md、templates/ のパスも対象にする。
  - 自分の M-3 にあった「資料の冒頭の対象版が GameVersion より古くない」も入っていない。DEVELOPMENT の冒頭に「対象版: v1.2.0」があるので、照合は数行で書ける。
  - H-1 のような状態の古さは機械では見つけにくい。代わりに release.md §7 と DEVELOPMENT §3 の 7 に「HANDOFF §2 の日時が今日の作業より新しい」を確認項目として加える。
- [推奨] D-3 release.md が、まだ無いものに頼っている。
  - (a) `README_PLAYER.txt` を「入れるもの」にしているが、ファイルもひな形も無い。templates/ に README_PLAYER のひな形（遊び方、UserDecks の引き継ぎ、クレジットの場所）を置く。
  - (b) §6 の「クレジット画面は T3 のスクショで確認」とあるが、AutoTest にクレジット画面のスクショが無い（Bootstrap の Shot は 01_title・game*・10_〜14_・game_mydeck_end だけ）。`02_credits` を追加するか、文言を「エディタの Play で確認」に直す。
- [任意] D-4 add_card.md §1 に「カタログでも目視」とあるが、T1 は v0.7b。「（v0.7b の T1 ができたら）」と書き添える。
- [任意] D-5 SPEC の 1 行目が「仕様書 v0.2（確定版）」のまま。2 行目に現在の版が書いてあるので誤解は少ないが、見出しを「仕様書（現在: v1.2.0）」にしてもよい。
- [任意] D-6 README の run_autotest.bat の行の「T3 でも同じことができます」は、T3 には合否判定まであるので「T3 では合否判定まで行います」とする。README は遊ぶ人向けなので、開発用の行は DEVELOPMENT へのリンクだけにしてもよい。

## 3. T3 PlayerAutoTest.cs の合否判定（誤判定の余地）
- **[必須] P-1 リロード後に pid を取り直すとき、別のプロセスかどうかを照合していない。**
  - 静的コンストラクタ（L41〜52）は `Process.GetProcessById(pid)` で取り直すだけ。
  - pid が別のプロセスに再利用されていると、25 分後に `proc.Kill()`（L117）で関係のないプロセスを終了させてしまう。ユーザーは別の Unity（VRChat 系）を開いていることがある。その間 T3 も「待機中」のまま進まない。
  - Round2 の条件（プロセス名と起動時刻の照合）を入れる:
    ```csharp
    if (proc != null && (proc.ProcessName != "EnergyChargeDuel" || Math.Abs((proc.StartTime.ToUniversalTime() - startUtc).TotalSeconds) > 30)) proc = null;
    ```
  - 取り直せなかったときは、終了コードを「取得できず」として NG になる。これは安全側の誤りなので、このままでよい。
- [推奨] P-2 項目 4 の `report.Contains("errors=0")` は部分一致になっている。行の完全一致（`^errors=0\r?$`、RegexOptions.Multiline）にし、その行が 1 つだけあることも確かめる。
  今は誤判定は起きないが、AutoTest の説明文に「errors=0」が入っただけで誤って合格になる形をなくしておく。
- [推奨] P-3 項目 7 のスクショの一覧は report の `shot:` 行から作っているので、AutoTest のコードからスクショの手順が消えても気づけない。
  期待する名前の最小の集合（01_title、game0_end、10_〜14_、game_mydeck_end）を定数にして照合する。あわせて 0 バイトのファイルも NG にする。
- 確認した点（問題なし）:
  - 起動前に ShotDir と player.log を消すので、項目 3 は誤って合格にならない。
  - キャンセルとタイムアウトは Kill の後で NG にしている。
  - Lock と Unlock は Finish で対になっている。
  - Finish はどの経路でも summary.txt を書く。
  - プレイヤーの OnLog は Error・Exception・FONT_FALLBACK を errors に数えるので、項目 4 と 6 が重なって守っている。
- [任意] P-4 Setup は NewScene で今のシーンを確認なしで捨てる。シーンはコードで生成するので実害はなく、ダイアログで止まることもない。DEVELOPMENT §7 に「T3 と Build はシーンを作り直す」と 1 行書いておく。

## 4. T2（DevTools.cs の BalanceSimWindow）
- [推奨] B-1 `Candidates()` を OnGUI の中（再描画のたび）で呼んでおり、その中で `DeckStore.EnsureInit()` を実行している。
  - EnsureInit は UserDecks に `.probe` を書いて消す。壊れたファイルなら `decks.broken-*.txt` をコピーして退避する。コメントにある「読むだけ（書き込まない）」とは違う。
  - 再生モードの AutoTest の後は、DeckStore の静的な状態（OverrideRoot・inited）が残る。そのため、テスト用のデッキを読むおそれがある。
  - 修正案: ユーザーの decks.txt を `UserDeckCodec` で直接読むだけにする（ファイルを開くのは読み取りだけ）。一覧は OnEnable とボタンを押したときに作る。
- 確認した点: 中断した結果は `_partial` にし、csv を書かず、比較にも使わない。条件が違う前回とは「比較不可」と出す（SimReport）。

## 5. D1・D2（転送）
- 前回の結論のとおり、古い版を転送しても読み戻しの照合（sha256）で必ず NG になり、台帳も更新されない。v0.6 の事故の再発は検出できる。
- [推奨] X-5 commit の JSON に `expectedMtimeMs` が無い。PC 側で Unity や人が書き換えたファイルを、黙って上書きしうる。
  台帳に PC 側の mtimeMs（読み戻したときの値）を持ち、次の commit で渡す。台帳に無い新しいファイルは対象外でよい。
- [任意] X-8 verify_sync の mtime はコンテナ側の uploads の時刻。stage がファイルの mtime を PC 側の値に合わせる実装だと、時計がずれたときに誤って NG になる（安全側）。最初の 1 回で、どちらの時刻になるかを確かめて DEVELOPMENT §5 に書く。

## 判定
**条件付き承認。** [必須] の H-1（HANDOFF と CHANGELOG を結果に合わせて更新）と P-1（pid を取り直すときの照合）を直せば、v0.7a は完了としてよい。
[推奨] のうち D-3(b)（クレジット画面のスクショ）と B-1（T2 で書き込まない）は、今回直すことを勧める。
