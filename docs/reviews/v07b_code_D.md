# v0.7b コードレビュー — D（組ごとの seed・回帰・置き場所・cards.csv の鮮度）

対象: v0.7b の実装（`docs/reviews/v07b_impl.md`、`docs/PROPOSAL_v0.7b.md` §9）が、提案レビュー `v07b_review_D.md` の M-1〜M-6 を満たしているか。
読んだもの: `Scripts/Sim/BalanceSim.cs`・`SimReport.cs`・`SimTypes.cs`・`Tools/CardCatalog.cs`・`Tools/ReleaseRules.cs`（使っている API と文化依存の扱いだけ）、`Editor/DevTools.cs`、`dotnet/Tests/Program.cs`・`V07bTests.cs`、`tools/dev/check_all.sh`、`docs/cards.csv`。ソースは変えていない。確かめるためのビルドと実行は `/tmp/dprobe/` の作業コピーで行った。

## 判定: 承認（[必須] なし）
M-1〜M-6 はすべて満たしている。Sequential の結果は、変更前の記録とバイト単位で同じだった（下の V-2）。[推奨] 3 点と [任意] 3 点は、次の版か資料を直すときでよい。

---

## 確かめたこと

### V-1 PairSeed の仕様と固定値を別の実装で検算（M-1）→ OK
- コード（BalanceSim.cs:109-118）は仕様どおり。
  - FNV-1a 32bit（offset 2166136261、prime 16777619）
  - 入力: タグ `ecd-pairseed-v1` の UTF-8 → seed の LE 4 バイト → A の長さ（LE 4 バイト）と UTF-8 → B も同じ
  - `1 + h % 0x7FFF0000u`。組の中は `pairBase + k`（:45・:48）
  - `string.GetHashCode` は使っていない
  - PerPair の前提確認（:138-146）: 65535 試合まで、Id の空と重複は ArgumentException
- 実装メモの Python とは書き方を変えた別実装で検算した（`/tmp/dprobe/ps.py`。入力のバイト列をすべてつないでから 1 回で FNV-1a を計算する）。テストの固定値 6 件（V07bTests.cs:445-450）が**すべて一致**した。
  - 1468600111 / 1890997443 / 590504625 / 86262451（`user:マイ` の UTF-8 と空文字）/ 683807445 / 1866675425
  - (`ab`,`c`) と (`a`,`bc`) で値が違うことも確かめた
- 範囲: base の最大は 0x7FFF0000 = 2147418112。これに 65534 を足すと 2147483646 で、int.MaxValue を越えない。base は 1 以上なので、System.Random の符号の衝突（`s` と `-s` で同じ乱数）も起きない。

### V-2 Sequential では ConditionHash も出力も変わらない（M-2）→ OK
- ConditionHash（BalanceSim.cs:206-208）: Sequential のときは何も足さず、PerPair のときだけ `seedmode=perpair;alg=fnv1a32-v1` を足している。Sequential の seed は `seed++`（:48）のままで、作り方は変わっていない。
- **出力全体で確かめた:** 今のコードで `Tests.dll --balance <dir> 400`（Presets(400, 1000)、78400 試合、139 秒）を回した。変更前の記録 `logs/balance_v08/r2_final/balance_20261202_002826.csv`（2026-12-02 00:28、GameVersion 1.3.0 のとき）と比べた結果:
  - **集計の CSV:** `GameVersion` と `Seconds` の 2 行を除き、全行が一致。`ConditionHash 969153bf3e33644a` も含め、deck・pair・card の行がすべて同じ。
  - **Markdown:** 違いは「ゲームの版 1.3.0 → 1.3.1」と「実行時間」の 2 行だけ。seed の行（`- seed: 1000（最初の試合は 1001）`）も同じ。
- 変更前の check_all（提案レビューのとき）と同じく、今の check_all でも baseline_v06・v08 は全行一致（実装メモ。ビルドし直した Tests.dll の単体テストも passed 160, failed 0 だった）。

### V-3 PerPair の性質を CLI でも確かめた（M-1・M-3）→ OK
- `--balance <dir> 5 --per-pair-seed` を 4 種と 3 種（4 種のうち 3 つ）で回した。3 種のほうにある 9 組の `pair` 行は、4 種の結果とすべて一致した。
- 同じことを Sequential でやると、9 組中 7 組が違った。PerPair の効果は確かにある。
- CSV の meta に `SeedMode,PerPair` があり、Markdown の seed の行は「方式: 組ごと …fnv1a32-v1」になる。Sequential の CSV には SeedMode の行が無い。
- 並べ替えても同じになることは、テスト V7b-S04 で見ている。`--decks` で選んでもプリセットの順のままなので、CLI では並べ替えを試せない。

### V-4 SimReport の meta と Markdown（M-4）→ OK
- `SeedText`（SimReport.cs:96-100）で方式を出し分けている。Sequential の文は従来と同じ。
- CSV の meta の `SeedMode` は PerPair のときだけ書く（:143）。`ReadMeta`（:268）は、この行が無ければ Sequential として読む。`Format` は 1 のまま。古い読み手は知らないキーを無視するので、これでよい。
- M-3 は最小案 (a) を採用した（§9.4 l.119）。方式が違えば「比較不可」になる（テスト V7b-S07）。

### V-5 Program.cs の引数（M-4）→ OK
- `--per-pair-seed`（Program.cs:85）と `--catalog`（:86）を足している。`--catalog` は単体テストより前に return する（:96）。`--balance` の cfg に PerPair を渡している（:205）。
- 以前は知らない引数で `int.Parse` が落ちていた。今は警告を出して無視する（:88-89）。R-1 も参照。

### V-6 Sim/Tools の置き場所（M-5）→ OK
- `Scripts/Sim/Tools/CardCatalog.cs`・`ReleaseRules.cs` に置き、名前空間は `EnergyCharge.Sim`、asmdef は無い。asmdef・build_tests.sh・check_unity6.sh は変えていない。
- 中で使っているのは System・Collections・Globalization・Text・RegularExpressions と Core だけ。File・Directory・Path・Environment・`DateTime.Now`・`CurrentCulture` は使っていない。ファイルの読み書きは呼び出し側（`RunCatalog`、V07bTests.cs:20-41、とエディタ）が行う。
- 文化に依存しない書き方になっている:
  - 正規表現は `CultureInvariant`
  - グロブは `ToUpperInvariant`
  - パスの比較は `OrdinalIgnoreCase`（ReleaseRules.cs:252・462・457）

  トルコ語の環境でも `desktop.ini` などの判定は変わらない。
- Core の変更は `ValidationIssue.CardId` の追加だけ（§9.1 で例外として認めた範囲）。ConditionHash は CardDatabase・Rules・CPU しか入れないので、この変更の影響を受けない。

### V-7 check_all の cards.csv の鮮度確認（M-6）→ OK
- check_all.sh:62-67 は提案レビューの案どおり。作り直して `cmp` し、違えば NG と作り直しのコマンドを出す。`py_ok` を `gen_ok` に改め、表示を「gen_credits・cards.csv 一致」にし（:69-70）、先頭のコメント（:5）も直している。
- 今の作業コピーで `--catalog` を作り直すと、`docs/cards.csv` と**バイト一致**した（107 枚、12,903 バイト）。中身は次のとおり:
  - BOM 1 つ。CRLF 108 個、改行コードが LF だけの行は 0。
  - RFC 4180 で読み直すと 108 行で、すべての行が 14 列。
  - `preset_copies` の合計は 560（14 × 40）。
- 同期（sync_common）は .csv をバイト列のまま扱い（変えるのは png・svg の C2PA だけ）、CRLF を変えない。

---

## [必須]
なし。

## [推奨]

### R-1 引数の解析が寛容すぎて、打ち間違えると黙って Sequential で回る（Program.cs:76-89）
- `--per-pair-seeds` のような打ち間違いは警告を出して無視されるだけで、`--balance` は Sequential のまま最後まで回る。結果の md と csv も普通に書かれる。
- `--decks` は次の引数を確かめずに取る。たとえば `--decks --balance dir 5` では、`--balance` がデッキ名になる。続く `dir` は警告で無視、`5` は旧 4 種の試合数になり、**全テストが 5 戦で回る**（このとき baseline_v06・v08 の照合は SKIP）。確かめている途中に、シェルの変数が空だったことで実際にこれが起きた。
- 直し方: `--` で始まる知らない引数と、値の欠けた `--decks` / `--catalog` / `--balance` は、終了コード 2 で止める。check_all は引数を固定で渡しているので、この変更の影響を受けない。

### R-2 提案に §9 が 2 つあり、古いほう（l.46-87）が実装と食い違っている（資料・メインの担当、優先度高）
- l.68: PairSeed の範囲が「`1..int.MaxValue - 100000`」。実装と l.116 は `1 + h % 0x7FFF0000u`。
- l.65: cards.csv が「キーワードは『・』でつなぐ」「行は ID の Ordinal 順」。実装と l.108-109 は「` / `」「`CardDatabase.All` の順」。
- 古い §9 を読んで作り直すと、seed もカタログも変わる。l.46-87（確定前の版）を消すか、「取り消し線＋§9.1〜9.7 が正本」とする。
- §9.4 l.119「この限界を SPEC に書く」は、まだ資料に入っていない（実装メモ l.5 で資料は未着手と書かれている）。メインの申し送りに入れる。

### R-3 `--catalog` が失敗しても、check_all は「古い」と出す（check_all.sh:63-67）
- `RunCatalog` が例外になったとき（`CATALOG FAIL`）も、表示は「docs/cards.csv が古い（または無い）」になり、`$TMP/catalog.log` は出ない。
- 直し方: `cmp` の前で `--catalog` の終了コードを分けて見る。失敗のときは `catalog.log` の先頭を出す。

## [任意]
- **O-1** `ReadMeta` の `SeedMode` は、`PerPair` 以外の値（綴りの違いや将来の方式）を黙って Sequential として読む（SimReport.cs:268）。ConditionHash が違うので誤って比べることは無いが、知らない値なら `Cancelled` 扱いか警告にするとよい。
- **O-2** `--per-pair-seed` を `--balance` なしで渡すと、何もせずに全テストが回る。R-1 と一緒に警告するとよい。
- **O-3** CardCatalog は絵のキーを大文字小文字を区別して照合している（CardCatalog.cs:85・92、Ordinal）。今の絵はすべて小文字なので問題はない。ProjectValidator と同じ扱いなので、今のままでよい。
