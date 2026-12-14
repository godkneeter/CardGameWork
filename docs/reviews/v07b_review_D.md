# v0.7b レビュー — D（Sim と seed の設計、回帰）

対象: `docs/PROPOSAL_v0.7b.md`（主に §4 組ごとの seed、§1 の ReleaseRules と §2 の CardCatalog.ToCsv を置く場所、§2 の check_all の cards.csv 確認）
読んだコード: `Scripts/Sim/BalanceSim.cs`・`SimTypes.cs`・`SimReport.cs`・`SimGame.cs`・`DeckSim.cs`、`Scripts/Core/GameState.cs`（GameRng）・`Rules.cs`（CardText）・`Validation.cs`・`Enums.cs`、全 asmdef、`Editor/DevTools.cs`（BalanceSimWindow）、`dotnet/Tests/Program.cs`・`V07Tests.cs`、`dotnet/build_tests.sh`、`tools/dev/check_all.sh`、`/home/claude/harness/check_unity6.sh`、`tools/dev/sync_common.py`。
確かめたこと: 今の作業コピーで `bash tools/dev/check_all.sh` → **CHECK_ALL OK**（1〜5 段 OK、v06 回帰 9200 試合・v08 34600 試合が全行一致。6 段は警告 5 件で、docs/checklists/version_upgrade.md のパスについて）。`new Random(5)` と `new Random(-5)`、`new Random(int.MinValue)` と `new Random(int.MaxValue)` がそれぞれ同じ列を出すことを .NET 8 で確かめた（M-1 の根拠）。

## 判定: 条件付き承認
§4 の考え方（既定は Sequential のまま、PerPair を足す）は正しく、baseline_v06・v08 と check_all の不変も守れる。ただ、提案のままだと次の 3 つが起きる。
- seed の作り方があいまいで、環境や実装によって変わる。
- ConditionHash の扱いによって、過去の結果と比較できなくなる。
- 一番の目的である「デッキを足しても比較できる」が、レポートの上では「比較不可」になってしまう。

置き場所は **Sim アセンブリ（`Scripts/Sim/Tools/`、asmdef は足さない）** に決めることを勧める。下の [必須] 6 点を提案に書き足せば、実装に進んでよい。

---

## [必須]

### M-1 PerPair の seed の作り方を仕様として決める（提案 l.27）
「`Hash(cfg.Seed, deckA.Id, deckB.Id)`（FNV-1a など）」だけでは、実装する人によって値が変わる。次の 4 点を提案に書く。
1. **ハッシュ関数と入力のバイト列を決める。** FNV-1a 32bit（offset 2166136261、prime 16777619）で、入力は次の順に並べる:
   - タグ `"ecd-pairseed-v1"` の UTF-8
   - `cfg.Seed` をリトルエンディアン 4 バイトにしたもの
   - `A` の UTF-8 の長さ（4 バイト）と本体
   - `B` の UTF-8 の長さ（4 バイト）と本体

   区切りか長さを入れないと、(`"ab"`,`"c"`) と (`"a"`,`"bc"`) が同じ値になる。`string.GetHashCode()` と `HashCode.Combine` は使わないと明記する。.NET 8 ではプロセスごとに値が変わり、Unity の Mono とも一致しないため。
2. **値の範囲を絞る。** `GameRng` は `new Random(seed)` を使っている（GameState.cs:212）。System.Random は seed の絶対値を使うので、`s` と `-s` で山札のシャッフルが同じになる（上で確かめた）。さらに組の中で `+k` すると、`int.MaxValue` の近くで負の数に回り込む（unchecked）。
   - 例: `base = 1 + (int)(h % 0x7FFF0000u)` として、`base + k`（k = 0..GamesPerPair-1）が必ず `1..int.MaxValue` に入るようにする。
   - PerPair では `GamesPerPair <= 65535` を確かめる。エディタは 2000 までに抑えている（DevTools.cs:130）が、dotnet の引数には上限がない。
3. **組の中の番号の付け方を決める。** 1 試合目を `base` にするか `base + 1` にするか。Sequential は `Seed + 1` から始まる（SimTypes.cs:25、BalanceSim.cs:44）。これと混同しないよう、PerPair は「`base + k`、k は 0 から」と書く。
4. **関数を外に出す。** `BalanceSim.PairSeed(int seed, string a, string b)` を public static にして、テストで固定値と比べられるようにする（R-1 の T1）。

### M-2 Sequential のときは ConditionHash の入力を 1 文字も変えない（提案 l.28）
- `ConditionHash`（BalanceSim.cs:142-168）は、入力の文字列の SHA-256 の先頭 16 文字。`seedmode=Sequential` をいつも足すと、Sequential の結果もすべてハッシュが変わる。そうなると `logs/balance/` の前回の CSV が「比較不可（条件が違う）」になる（SimReport.cs:50、DevTools.cs:163-164）。
- 直し方: **PerPair のときだけ** `seedmode=perpair;alg=fnv1a32-v1` の行を足す。アルゴリズムの版を入れておけば、将来 M-1 の作り方を変えたときに古い結果と比べずに済む。
- 実装のときに 1 回だけ確かめ、実装メモに書く: 変更の前後で `ConditionHash(SimConfig.Presets(100, 12345))` と `ConditionHash(SimConfig.Legacy(400, 1000))` が同じ。

### M-3 PerPair でも「デッキを足す・並べ替える」と比較不可になる。どこまでやるかを決める（提案 l.26・l.28）
- 提案の目的は「デッキを 1 つ足しても、関係ない組を比べられる」こと（l.26）。ところが ConditionHash はデッキの一覧を**並び順どおりに**入れている（BalanceSim.cs:146）。このため PerPair にしても、デッキを足したり並べ替えたりすれば `prev.ConditionHash != r.ConditionHash` となり、Markdown は「比較不可（条件が違う）」を出す（SimReport.cs:50）。前回との差の列も出ない。
- そもそもデッキ別の勝率（DeckStat）は相手の顔ぶれで変わる。デッキの一覧が違う結果どうしでは、デッキ表の差に意味がない。比べてよいのは**組ごと**の結果だけ。
- 決めること（どちらかを提案に書く）:
  - (a) **最小案:** v0.7b では組ごとの seed だけを入れる。比べるのは人が games CSV か集計 CSV の `pair` 行を見て行う。Markdown の比較は今のまま「デッキ一覧ごと一致したときだけ」とする。§4 にこの限界を書いておく。
  - (b) **推奨案:** PerPair のとき、組ごとの条件キーを作る。キーの材料は次のとおり:
    - カード定義・Rules・CPU（今の ConditionHash からデッキ行を除いた部分）
    - GamesPerPair・Seed・seedmode
    - A と B の Id と中身

    前回と今回で、キーが一致した組だけ対戦表に「前回との差（pt）」を出す。デッキ表の差は、今までどおり全体のハッシュが一致したときだけにする。さらに PerPair のときは全体ハッシュのデッキ行を Id の順に並べ替えて入れる（R-3）。こうすると、並べ替えただけなら比較できる。
- どちらでもよいが、何も書かないと「PerPair を入れたのに比較できない」という不具合として報告される。

### M-4 SeedMode を入れると変わる箇所を提案に挙げる（提案 l.28）
- `SimReport.ToMarkdown`（SimReport.cs:30）は「最初の試合は Seed + 1」と書いている。PerPair では誤りになるので、「seed の方式: 組ごと（PairSeed、fnv1a32-v1）」と出し分ける。l.29 の「先後は seed で決まる」はどちらの方式でも正しい。
- `SimReport.ToCsv` の meta 行（:133 の近く）に `SeedMode` を足す。`ReadMeta`（:254-256 の switch）でも読む。この行が無い古い CSV は Sequential として読む。行を足すので、`Format` を 2 にするかも決める。
- `dotnet/Tests/Program.cs:73-85` の引数の解析は、知らない引数を `else simGames = int.Parse(args[i])`（:84）で受ける。`--per-pair-seed` や `--catalog` をここに足し忘れると FormatException で落ちる。
  - `--per-pair-seed` は `RunBalance`（:193-205）の cfg に渡す。
  - `--catalog <path>` は `--balance` と同じく、:91 の近くで**単体テストとシミュレーションより前に** return する。こうしないと 1 回に数分かかる。
- エディタ: `BalanceSimWindow` の `seed` 欄（DevTools.cs:131）の隣にチェックを置き、`RunSim` の cfg（:144）に渡す。

### M-5 ReleaseRules と CardCatalog は Sim アセンブリに置く（`Scripts/Sim/Tools/`。asmdef は足さない）（提案 l.11・l.17）
- **Core に置かない理由:**
  - Core はゲームのルール（GameEngine・CardDatabase・Rules）のアセンブリで、プレイヤーに入る。
  - v0.7b は「GameVersion は 1.3.1 のまま、ゲーム本体は変えない」と言っている（l.4）。Core を変えなければ、「Core の差分は 0」という一言でこれを確かめられる。
  - `Validation.cs` が Core にある前例はある。それでも、配布物の選別（exe や `_Data` のパス）はゲームと関係がない。
- **Sim で問題がない理由:**
  - Sim は `noEngineReferences: true` で、Core と AI を参照している（EnergyCharge.Sim.asmdef）。Editor の asmdef も Sim を参照済み。
  - CardCatalog が使うものはすべて Core にあり、Sim から使える: `CardDatabase`、`DeckDefinitions`、`CardText.Describe`（Rules.cs:145）、`Rules.KeywordNames`、`CreditsGenerator.ParseManifest`（Validation.cs:84）。
- **ビルドへの影響はない:**
  - `check_all.sh` の 1 段（l.34）、2 段（l.44、check_unity6.sh は `find` で再帰）、`build_tests.sh`（`find $SRC/Sim`）は、どれもサブフォルダを自動で拾う。スクリプトを変えなくてよい。
  - `Scripts/Sim/Tools/` に **asmdef を置かない**こと。置くと別アセンブリになり、1・2 段と build_tests.sh の両方を直すことになる。
- **純粋関数にする:** ファイルを読み書きせず、入力を文字列や一覧で受け取る。`ValidationInput`（Validation.cs:25）と同じ形にする。
  - CardCatalog の入力: 絵のファイル名の一覧と manifest の本文。
  - ReleaseRules の入力: 相対パスの一覧。
  - ファイルの読み書きとハッシュの計算は、エディタと Tests.dll が行う。どちらも同じ入力の作り方（`ProjectValidation.CollectInput` と Program.cs の `RunProjectValidationOnFiles`）を使う。
- **注意:** Sim の asmdef は includePlatforms が空なので、今もプレイヤーに入っている。ReleaseRules と CardCatalog も一緒に入るが、害はない。Editor 専用に変えるのは v0.7b の範囲外とする（O-4）。
- 名前空間は `EnergyCharge.Sim` のままでよい。分けたいなら `EnergyCharge.Sim.Tools`。

### M-6 cards.csv は毎回同じ中身になるように作り、check_all では作り直してバイト単位で比べる（提案 l.17-18）
**作り方（ToCsv）:** 鮮度の確認が誤って NG にならないよう、次を決める。
- 実行するたびに変わる値を入れない。日時、ProjectValidator の結果（赤い行はウィンドウの表示だけ）、絶対パスなど。
- 数値は InvariantCulture。列の順と行の順を固定する。行は `CardDatabase.All` の順。トークンを入れるかと「トークン」列の有無も決める。
- キーワードは `Rules.KeywordNames` の日本語名を使う。`Keyword` は `[Flags]`（Enums.cs:10）なので、`ToString()` すると `"Haste, Guard"` のようにコンマが入る。
- 効果文 `CardText.Describe` は改行 `\n` を含む（Rules.cs:156・163）。CSV では `" / "` などに置き換えて 1 カード 1 行にする。そのうえで RFC 4180 の引用（`,` `"` を含む値を `"` で囲み、`"` は二重にする）も入れる。
- BOM は文字列の先頭に 1 回だけ付け、改行は LF。`SimReport.ToCsv` と同じ形にし、書き込みは `new UTF8Encoding(false)`（DevTools.cs:172 と同じ）。エディタと dotnet の両方でこの約束を守る。

**check_all:** 3 段の `gen_credits --check`（check_all.sh:59）の隣に足す。ビルドが失敗したときは今の 52-53 行で 3 段が NG になるので、追加分も自動でそこに含まれる。

```bash
  if dotnet "$ROOT/dotnet/out/Tests.dll" --root "$ROOT" --catalog "$TMP/cards.csv" > "$TMP/catalog.log" 2>&1 \
     && [ -f "$ROOT/docs/cards.csv" ] && cmp -s "$TMP/cards.csv" "$ROOT/docs/cards.csv"; then :; else
    py_ok=0
    echo "    docs/cards.csv が古い（または無い）。作り直し: dotnet dotnet/out/Tests.dll --root . --catalog docs/cards.csv（エディタでは Card Catalog →「CSV に書き出し」）"
    [ -f "$ROOT/docs/cards.csv" ] && diff "$ROOT/docs/cards.csv" "$TMP/cards.csv" | head -6 | sed 's/^/    /'
  fi
```

- 比べ方は正規化せずに `cmp`（baseline の照合 l.77 と同じ考え）。Excel で開いて保存すると CRLF などに変わるが、それを「古い」と判定するのは正しい。
- 合わせて直すところ:
  - 62-63 行の表示を「gen_credits・cards.csv 一致」にする。
  - 先頭のコメント（l.2-11）の 3 段の説明に cards.csv を足す。
  - 変数名 `py_ok` は意味が合わなくなるので `gen_ok` に変える。
- 実装の最初のコミットで docs/cards.csv を作る。無いときも NG にする（上のコードの `-f`）。

---

## [推奨]

### R-1 §4 のテストを具体的に書く（提案 l.29）
どれも数秒以内で終わる（今の速さは 1 試合約 1.65 ms。78400 試合で 129.7 秒）。

| # | 内容 | 費用 |
|---|---|---|
| T1 | `PairSeed(12345,"fire_aggro","water_ctrl")` などを 3 組、**固定値**と比べる（アルゴリズムが変わったら気づくため。Mono と .NET の差も見つかる）。固定値は実装のときに 1 回計算して書き込む | 0 |
| T2 | `PairSeed(s,A,B) != PairSeed(s,B,A)`、(`"ab"`,`"c"`) と (`"a"`,`"bc"`) で値が違う、Seed が違えば値が違う | 0 |
| T3 | プリセット 14×14 組すべてで `base` と `base+GamesPerPair-1` が 1 から int.MaxValue の間に入る（GamesPerPair = 2000 と 65535） | 0 |
| T4 | **デッキを足す:** プリセットの 4 種と 5 種（1 種を足す）を、PerPair で 1 組 5 戦ずつ回す。共通の順序付きの組の Records（Seed・First・Winner・Turns・Reason）と PairStat が完全に一致する | 約 0.2 秒 |
| T5 | **並び順を変える:** 同じ 4 種を逆順にする。組ごとの Records、PairStat、DeckStat、Cards の集計、FirstPlayerWins が一致する（総計は足し算なので順序によらない） | 約 0.1 秒 |
| T6 | **`--decks` の部分集合:** `RunBalance` の `--decks`（Program.cs:197）で選んだ組の結果が、全体を回したときの同じ組と一致する。PerPair でいちばん役立つ使い方 | T4 と兼ねてよい |
| T7 | Sequential の結果は今と同じ（V07Tests.cs:38 の「first seed = Seed + 1」はそのまま）。ConditionHash は Sequential と PerPair で違い、Sequential は変更前と同じ（M-2） | 0 |
| T8 | `ToCsv` → `ReadCsv` で SeedMode が往復する。SeedMode の行が無い CSV は Sequential になる | 0 |

- baseline_v06・v08 は Sequential なので、これまでどおり check_all の 5 段で守られる。PerPair 用の baseline ファイルは要らない。T1 で seed の作り方を、baseline で GameEngine の決定性を固定すれば十分。
- extreme と random（DeckSim.cs:141・179。それぞれ独自の seed）は §4 の対象外で変わらない、と §4 に一文書く。

### R-2 PerPair では Id の重複をエラーにする
- PerPair の seed は Id だけで決まる。同じ Id のデッキが 2 つあると、同じ seed で別の中身を回すことになる。`SimResult.Pair()`（SimTypes.cs:143）も先に見つかったほうを返す。
- PerPair のときは `Run` の最初に重複を調べ、`ArgumentException` を投げる。Sequential の挙動は変えない。
- マイデッキは `"user:" + u.Id`（DevTools.cs:107）なので、プリセットの Id とはぶつからない。
- seed を中身ではなく Id で決める利点も §4 に書いておく: 同じ Id のデッキの中身を直したとき、同じ seed で回るので、修正前後の差だけを比べられる（共通乱数法）。

### R-3 PerPair の ConditionHash では、デッキの行を Id の順に並べて入れる
M-3(b) を選ぶ場合に組み合わせる。PerPair なら並び順を変えても結果は同じ（T5）なので、ハッシュも同じになるべき。Sequential では並び順で seed が変わるので、今のまま定義順で入れる。

### R-4 ReleaseRules をどう分け、どうテストするか（l.11）
dotnet でテストできるよう、次をすべて純粋関数にして Sim に置く。
- `Classify(relPath) → Include / Exclude / Unknown`
  - 「外すもの」を「入れるもの」より優先する。例: `logs/x.dll` は外す。
  - 大文字と小文字は区別しない（Windows に合わせて OrdinalIgnoreCase）。
  - `\` は `/` に直す。`..`、絶対パス、先頭の `/` は受け付けない。
  - 入れるとも外すとも決まらないもの（Unknown）は、黙って落とさずにダイアログで一覧にする。たとえば Unity が出す `UnityCrashHandler64.exe` は、l.8 の「exe」に入るのかどうか読み取れない（判断は B・C）。
- manifest の行の並びは相対パスの Ordinal 順に固定する。`FormatManifest(entries, version, createdAt)` と、中身を読み直して比べる `VerifyManifest` も純粋関数にする。
- 同名の zip があるときに `_2`、`_3` を付ける名前の決め方は、既存の名前の一覧を受け取る関数にする。
- `logs/autotest_player/summary.txt` の PASS と GameVersion を読む処理も、文字列を受け取る関数にする。
- SHA-256 は Sim でも使える（BalanceSim.cs がすでに使っており、netstandard2.1 の 1 段でもコンパイルが通っている）。

### R-5 CardCatalog のテスト
- 2 回呼んで同じ文字列になる。`CultureInfo.CurrentCulture` を tr-TR と de-DE にしても同じ文字列になる。
- BOM はちょうど 1 個。見出しの列は固定。
- 行数は CardDatabase の枚数（トークンの扱いは M-6 で決めたとおり）。
- 効果文に改行やコンマを含むカードが 1 行に収まり、引用が正しい。
- 「採用枚数の合計」を全カードで足すと `DeckDefinitions.All.Count × Rules.DeckSize`（14 × 40 = 560、Rules.cs:10）になる。データの抜けを確かめる不変条件として使える。
- 絵が無いカードと、manifest に行が無いカードの列が空欄になる。

### R-6 エディタで zip を作るコードは、check_all の 2 段だけでは十分に確かめられない
- 2 段の `check_unity6.sh` は **net8.0 の参照**でコンパイルしている。このため、Unity の .NET Standard 2.1 の API にないものを Editor のコードで使っても通ってしまう。
- zip の API は `ZipArchive` と `ZipFile`（どちらも netstandard.dll にある）に限ると決めておく。そのうえで実装のときに netstandard.dll だけでスタブをコンパイルして確かめる（詳しくは B に任せる）。
- 選別とハッシュを Sim に置けば（M-5・R-4）、1 段でも確かめられる。

---

## [任意]

- **O-1** FNV-1a の結果の最後に、murmur3 の fmix32 を通して混ぜてもよい。似た Id（`fire1` と `fire2`）の値がもっと散らばる。ただし System.Random が seed を混ぜ直すので、必須ではない。入れるなら M-1 の版の名前を `v1` のまま仕様に含める。
- **O-2** 組どうしで seed の範囲が重なる確率は、14 種で 1 組 2000 戦なら約 3.6%、400 戦なら約 0.7%。デッキが違えば試合も違うので、実害はほぼない。同じ組の (A,B) と (B,A) が同じ seed になる場合だけ、シャッフルが鏡のように相関しうる。気になるなら、T3 で両者の範囲が重ならないことを確かめる。
- **O-3** `sync_common.py:16` の SCOPE に `dotnet/baseline_v08.csv` が無い（v06 は入っている）。v0.7b の範囲外だが、回帰の正本の一つなので次の機会に足したい。docs/cards.csv は `docs` に含まれるので、同期される。
- **O-4** View は Sim を参照していない（View 以下に `EnergyCharge.Sim` が無いことを確かめた）。将来は Sim の asmdef を `includePlatforms: ["Editor"]` にして、プレイヤーから外せる。ただし配布物の DLL 一覧（T4 の manifest）が変わるので、別の版でやる。
- **O-5** カードを変えると cards.csv を作り直さないと check_all が NG になる。この新しい約束を DEVELOPMENT.md の手順の表と HANDOFF に書く。
- **O-6** l.43 の担当で、D が実装し D' がレビューする形は、PerPair の固定値（T1）を誰が決めるかがあいまいになる。実装者が計算して書き込み、レビュー側は別の実装（Python 10 行ほど）で同じ値になることを確かめる、とすると互いのチェックになる。
