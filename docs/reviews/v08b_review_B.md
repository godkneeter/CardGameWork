# v0.8b レビュー — B（Unity・C#・ファイル保存の設計）

対象: `docs/PROPOSAL_v0.8b.md`（主に §2 settings.txt、§1 は manifest・検証・CREDITS への影響だけ）
読んだコード: `View/DeckStore.cs`、`View/Screens.cs`、`View/BattleSetupScreen.cs`、`View/Bootstrap.cs`（AutoTest）、`Editor/PlayerAutoTest.cs`、`Core/Validation.cs`、`dotnet/Tests/V07Tests.cs`・`V08Tests.cs`、`tools/dev/make_card_art.py`・`sync_common.py`。以前の設計メモ `v08_round2_B.md` の S-3。

## 判定: 条件付き承認
方針（DeckStore.Dir に置く、PlayerPrefs は使わない、壊れたら既定に戻す、退避はしない、書けなくても対戦は続ける）は妥当で、v08_round2_B の S-3 とも合う。
ただし、そのまま実装すると「読み込みの判定」「settings.bak ができる」「BOM の扱い」「AutoTest の順序と後始末」で不具合かテストの失敗になる。下の [必須] 6 点を §2 に書き足せば実装に進んでよい。

---

## [必須]

### M-1 「最初に開いたとき 1 回だけ読む」を static の null で判定しない
- 提案 §2「static が null のとき」は 2 つの理由で成り立たない。
  1. `ScreenRouter.SetupCpu`（Screens.cs:26）は **null = ランダム** の意味で使っている。「読んでいない」と「ランダムを選んだ」の区別がつかない。
  2. マイデッキ一覧の「このデッキで対戦」は `ShowBattleSetup(playerKey)` で、Screens.cs:76 が先に `SetupPlayer = playerKey` を入れてから `BattleSetupScreen.Create` を呼ぶ。この経路で初めて開くと SetupPlayer が null でないため、ファイルの CPU の選択が復元されない。
- 直し方: `SettingsStore` に「読み込み済み」のフラグ（`static bool loaded`）を持たせる。`ScreenRouter.ShowBattleSetup`（Screens.cs:72-80）の **:76 より前** で `SettingsStore.LoadSetupOnce()` を呼び、そのあと playerKey を上書きする。
- `LoadSetupOnce` は最初に `DeckStore.EnsureInit()` を呼ぶ（`DeckStore.Dir` は Dir の getter が EnsureInit しないので、未初期化だと null。DeckStore.cs:29, 88）。今は EnsureInit が `BattleSetupScreen.Create`（BattleSetupScreen.cs:68）の中なので、それより前に読むには明示が要る。
- 読んだ値は `ScreenRouter.SetupPlayer / SetupCpu` に入れるだけにし、検証は今の `BattleSetupScreen.InitSelection`（:80-89。`IsUsable` と `DeckDefinitions.Get`）に任せる。これで「削除されたマイデッキ」「無効なデッキ」「でたらめな ID」は今の既定（プリセットの先頭／ランダム）に落ちる（提案どおり）。

### M-2 `DeckStore.WriteAtomic` をそのまま使わない（settings.bak とテスト用フラグ）
- `WriteAtomic`（DeckStore.cs:289-324）は bak のパスを `Path.ChangeExtension(path, ".bak")` で決め打ちしている（:291）。2 回目以降の保存で `File.Replace(tmp, path, bak, true)`（:305）か予備手順の `File.Copy(path, bak)`（:311）により **settings.bak ができる**。提案の「退避はしない」「Dir に増えるのは settings.txt だけ」と食い違う。
- また `TestForceReplaceFailure`（:304）・`TestFaultAfterDelete`（:314）は static で、settings の書き込みでも消費される。今は StorageTests（Bootstrap.cs:323）の中で閉じているので実害はないが、設定の保存がテストのフラグを横取りしうる形は避ける。
- 直し方: オーバーロード `DeckStore.WriteAtomic(string path, string text, string bakPath, bool useTestHooks)` を足し、既存の `WriteAtomic(path, text)` は `(path, text, ChangeExtension(path, ".bak"), true)` を呼ぶだけにする（decks の挙動と S-1〜S-6 は変わらない）。settings は `bakPath = null, useTestHooks = false` で呼ぶ。
  - `File.Replace(tmp, path, null, true)` は backup に null を渡せる。予備手順（bak が null のとき）は `File.Delete(path)` → `File.Move(tmp, path)`。
  - 読み取り専用の settings.txt では Windows の `File.Replace` が `UnauthorizedAccessException` を投げる。これは :307 の `catch (IOException)` に入らないので、外側の catch（:318-323）で tmp を消して再送出される。これで正しい（SettingsStore 側で受ける。M-4）。

### M-3 BOM 付き・CRLF のファイルは「既定に戻す」ではなく「読める」にする
- 提案 §2 の AutoTest「壊れた settings.txt（…BOM 付き…）で例外が出ず既定に戻る」は、BOM を壊れたファイルとして扱っている。メモ帳などで手で直したファイルは BOM 付きや CRLF になりうる。decks.txt は「BOM file loads」（Bootstrap.cs:359-362）で読めることを確かめており、これと揃えるべき。
- 規則: `new UTF8Encoding(false, true)`（DeckStore の `Utf8Strict` と同じ厳密な読み）で読み、`DecoderFallbackException` なら壊れたファイル → 既定。読めたら先頭の U+FEFF を除き、CRLF/CR を LF にする（`CreditsGenerator.Normalize`（Validation.cs:137-142）と同じ処理。流用してよい）。書き戻しは BOM なし・LF。
- AutoTest の期待値を「BOM 付き・CRLF の**正しい**ファイルは選択が復元される」「不正な UTF-8（Shift-JIS 相当のバイト列）は既定に戻る」に分ける。

### M-4 保存は例外を投げず、ログに例外の全文を出さない
- `SettingsStore.SaveSetup(...)` は全例外を catch し、`bool` を返すだけにする（対戦開始を止めない）。
- ログは `Debug.LogWarning("[EnergyCharge] settings.txt に保存できません（" + e.GetType().Name + " / " + e.Message + "）")` のように 1 行で、**行頭を `[EnergyCharge]` にする**。`Debug.LogException(e)` や `e.ToString()` は使わない。
  理由: Player AutoTest の合格条件 7 は player.log の `ExceptionLine`（PlayerAutoTest.cs:24、`^…Exception: `）の行数が 0 であること。提案の「書き込み不可でも対戦が始まる」のテストで例外の全文をログに出すと、テスト自体は通っても Player AutoTest が不合格になる。読み込み失敗のログも同じ。

### M-5 AutoTest の順序・後始末・期待値を直す
1. **開始時に settings.txt を消す。** SetupTests の先頭（Bootstrap.cs:798）で `ScreenRouter.SetupPlayer = SetupCpu = null` に加えて `SettingsStore.ResetForTest()`（loaded フラグを戻す）を呼び、`DeckStore.Dir` の settings.txt / settings.txt.tmp を消す（`IsUnder(DeckStore.Dir, DeckStore.OverrideRoot)` を確かめてから。:640-649 の関数を使う）。前の段で settings.txt が残っていると :815 の「defaults: first preset vs random」が落ちる。
2. **:837 の検査は残す。** 書くのは「対戦開始」のときだけなので、:834-838 の時点（選んで戻っただけ）では Dir は変わらないのが正しい。文言を「選ぶだけではファイルを書かない」にする。
3. **:869 を直す。** :859 の `setup.StartBattle()` の後は「dirBefore との差は `settings.txt` が 1 つ増えたことだけ（decks.txt の大きさ・更新時刻は同じ、settings.bak・settings.txt.tmp は無い）」を確かめ、中身が `setup.player=user:<FixtureId1>`・`setup.cpu=<ck または空>`・BOM なし・LF であることも見る。DirSnapshot（:652-667）の文字列比較のままではこれは書けないので、エントリの一覧を返す版を足す。
4. **復元のテスト**は「static を null に戻す」だけでは M-1 のフラグが残るので、`SettingsStore.ResetForTest()` も呼ぶ。マイデッキ一覧の「このデッキで対戦」経路（:848-853 と同じ操作）でも CPU が復元されることを 1 件入れる（M-1 の 2 の回帰）。
5. **読み取り専用のテスト**は既存 S-4（:315-320）と同じく `File.SetAttributes(path, ReadOnly)` で作り、**必ず finally で `FileAttributes.Normal` に戻す**（IEnumerator の中なら `try { … yield … } finally { … }` は書ける。catch は付けられない）。戻さないと `ClearTestDeckDir`（:635）の `File.Delete` と起動時の `Directory.Delete(deckDir, true)`（:75）が Windows で黙って失敗し、次回の実行に古い settings.txt が残る。
   期待値は「`StartBattle()` が true」「例外の行が無い」。「中身が変わらない」は Windows（`Application.platform == WindowsPlayer/WindowsEditor`）だけで確かめる（macOS・Linux では rename が読み取り専用の属性を無視して成功するため）。
6. 知らないキーの残存、無効なデッキ ID、でたらめな中身は、ファイルを書いて `ResetForTest` → `ShowBattleSetup()` → 期待値、の形でまとめて行う（各ケースの後で settings.txt を消す）。

### M-6 `UserFileCandidates` への追加は「ディレクトリ × ファイル名」で作る
- 提案どおり settings.txt を `DeckStore.UserFileCandidates`（DeckStore.cs:58-73）に足す。今の 3 つのディレクトリ（`<root>/UserDecks`、`<root>/Build_Unity6/UserDecks`、`MainRoot()`）それぞれに `decks.txt` と `settings.txt` を並べる（`SettingsStore.FileName` を const にして参照）。重複パスは除く（エディタでは 1 つ目と 3 つ目が同じ）。
- Bootstrap.cs:69-74 の「-shotdir がユーザーの保存先と同じなら `_autotest` を付ける」ガードは `GetDirectoryName` で比べているので、ファイルが増えても挙動は変わらない。`SnapshotUserFiles`（:250-260）／`CheckUserFilesUnchanged` はパス数が 3→6 に増えるだけ（件数を固定で検査している所は無い）。
- PlayerAutoTest.cs には独自のファイル検査は無く、report の `FAIL` の有無（:191-193）で判定している。Bootstrap 側の `CheckUserFilesUnchanged` が FAIL を書けば Player AutoTest も落ちるので、Editor 側の変更は不要。

---

## [推奨]

### R-1 解析と書き出しを Core の純粋関数にして dotnet でテストする
`UserDeckCodec`（Core/UserDeck.cs:76）と同じく、`Core/SettingsCodec`（`Parse(string) → SettingsDoc`、`Encode(SettingsDoc) → string`、Unity 非依存）に分ける。View の `SettingsStore` はファイルの読み書きだけにする。BOM・CRLF・重複キー・空の値・値に `=` を含む行・知らないキーの順序・大きすぎるファイルは dotnet のテストで網羅し、AutoTest は「実ファイルで通る」ことの確認だけにする（AutoTest の時間を増やさない）。

### R-2 書き戻しの規則を §2 に明記する
- 読み: 行ごとに、`#` で始まる行はコメント。最初の `=` で分け、キーと値は前後の空白を除く。キーが `^[A-Za-z0-9_.\-]+$` に合わない行と `=` の無い行は捨てる。同じキーが 2 回あれば後勝ち。
- 書き: 既知のキー（`version`・`setup.player`・`setup.cpu`）の行はその位置で置き換え、重複している 2 つ目以降は消す。無いキーは末尾に足す。コメントと知らないキーの行は**順序を保ってそのまま**残す。先頭のコメント行が無ければ `# EnergyChargeDuel settings` を足す。
- UTF-8 として読めない、または 64 KB を超えるファイルは中身を捨てて新しく作る（「壊れたファイルは上書きしてよい」の具体化）。

### R-3 `version` が新しいファイルは書かない
`version` が 2 以上なら、分かるキーだけ読み、**保存しない**（decks.txt の ReadOnly と同じ考え。古い版が新しい版の設定を v1 の意味で書き換えないため）。`version` の行が無いファイルは 1 とみなす。形式の版は `SettingsStore.FormatVersion = 1` の const にし、GameVersion とは結び付けない。

### R-4 書く場所と条件
- `BattleSetupScreen.StartBattle`（:449-455）で `ScreenRouter.StartBattle(...)` が **true を返した後** に `SettingsStore.SaveSetup(playerKey, cpuKey)`。開始に失敗した場合（:116 の ShowStartFailure）は書かない。BattleScreen.cs:337 の「もう一度」は選択が同じなので書かない。
- 前回読んだ／書いた値と同じなら書かない（無駄な書き込みを避け、AutoTest の Dir の比較も安定する）。

### R-5 settings.txt.tmp の後始末
`LoadSetupOnce` で `settings.txt.tmp` があれば消す（decks.txt のような tmp からの復旧はしない。設定は失ってもよいので）。`FileMode.Create`（DeckStore.cs:292）で次の保存時に上書きされるので実害は無いが、AutoTest の Dir の一覧に残らないようにする。

### R-6 `setup.cpu` の表記を確定する
提案の「プリセット ID そのまま、ランダムは空」でよい（v08_round2_B の `random|preset:<id>` 案は取り下げる）。`setup.player` は `ScreenRouter.PresetKey / UserKey`（Screens.cs:30-32）のキーそのまま。UserDeck の ID は空白と制御文字を含まない（UserDeckCodec.Field）ので、1 行の `key=value` で安全に書ける。

### R-7 `UserFileCandidates` に AppData のフォールバック先も入れる
`FallbackRoot()`（DeckStore.cs:55、`Application.persistentDataPath/UserDecks`）の decks.txt・settings.txt も検査対象にする。主保存先が書き込めない環境（Program Files に置いた場合など）では、ユーザーの実データはここにある。AutoTest では OverrideRoot が書けないときもフォールバックしない（DeckStore.cs:95-101）ので、ここが変わらないことを確かめる意味がある。

### R-8 古いコメントと資料
- Screens.cs:22「ファイルには保存しない: PROPOSAL_v0.8 §9.5」、BattleSetupScreen.cs:13「起動している間だけ」を直す。
- SPEC の保存の節（SPEC.md:312-313）と README.md:43 に `settings.txt`（同じフォルダ、退避なし、壊れたら既定）を足す。

### R-9 §1: `docs/v08_cards.tsv` の icon 列はどこも検査していない
V08Tests.cs:305-319 は tsv の 0〜9 列だけを CardDatabase と照合し、11 列目の icon は見ていない。make_card_art.py は絵の作成に art_manifest.tsv を使い、tsv は「新」の印にだけ使う（:131-134）。manifest だけ直して tsv を直し忘れても検出されない。V8 テストか check_docs.py に「tsv の icon 列 = manifest の `author/icon`（v0.8 の 54 行）」の照合を足す。

### R-10 §1: PNG は上書きで作り直す
ArtKey（＝カード ID）は変わらないので、RequiredArt・`ART_MISSING`・`MANIFEST_DUPLICATE`（Validation.cs:262-287）には影響しない。spectre・smoking-orb・evil-book は manifest のほかの行で使われていない（open-book は wisdom_tide だけで別の図柄）。
PNG は `rsvg-convert -o` での上書き（make_card_art.py:70）のままにし、削除してから作り直さない（.meta の GUID とインポート設定を保つ。.meta は同期の対象外：sync_common.py:20）。CREDITS は `CREDITS_NOT_GENERATED`・`CREDITS_MANIFEST`・`CREDITS_MISMATCH`（Validation.cs:290-315）が 3 か所の再生成漏れを検出するので、gen_credits.py 後に check_all で確かめれば十分。作者の一覧は変わらない（3 つとも lorc）。

---

## [任意]

- O-1（§1 SVG）: `tools/dev/art_svg/_to_delete/` は作らない。同期の範囲に `tools` が入っているので（sync_common.py:16 の SCOPE）、移すと転送の対象が増えるだけになる。コンテナでは消し、PC の 3 ファイルはそのまま残してよい（make_card_art.py:47-48 は manifest の行の SVG しか開かないので害がない）。HANDOFF に「消してよいファイル」として 3 つを書いておく。
- O-2: 「戻る」で準備画面を出たときは保存しない、で妥当（対戦しなかった選択を覚えない方が自然）。要望が出たら `GoBackFromSetup`（BattleSetupScreen.cs:457）に足すだけで済む。
- O-3: SPEC は §24 への追記より、v0.8b の小さな節を足す方が版ごとの経緯を追いやすい。
- O-4: 手で直した decks.txt で ID が欠けたり重複したりすると、Decode が読み込みのたびに新しい ID を振る（UserDeck.cs の `newId`）ので `user:<id>` が毎回一致しない。この場合は既定に戻るだけなので許容する。
- O-5: Player ビルドでの保存先は `Build_Unity6\UserDecks\settings.txt`（MainRoot、DeckStore.cs:51）。書けない場所に置いたときは `%USERPROFILE%\AppData\LocalLow\<Company>\<Product>\UserDecks\settings.txt`。decks.txt と同じで追加の作業は無い。Player AutoTest は `-shotdir` 配下の `UserDecks`（Bootstrap.cs:67-76）に書くので、ビルドフォルダの settings.txt には触れない。

## GameVersion 1.3.1
`GameVersion.Number = "1.3.1"`、`Label = "v1.3"` は変えない（Validation.cs:374-378 は Label = v<major>.<minor> を要求）。CHANGELOG の先頭に `## v1.3.1 (v0.8b) …` を足せば `ChangelogVersion` を通る。baseline の CSV には版が入らない（版が入るのは SimReport の meta 行：SimReport.cs:130 だけ）ので、照合への影響は無い。V07Tests の版の検査は固定の入力（V07Tests.cs:155）を使うので影響しない。

## 既存テストへの影響（まとめ）
| テスト | 影響 | 対応 |
|---|---|---|
| StorageTests S-1〜S-6（Bootstrap.cs:280-367） | 無し（WriteAtomic の既存の呼び方は変えない） | M-2 のオーバーロードで挙動を保つ |
| SetupTests :815 defaults | 前の段の settings.txt が残ると落ちる | M-5-1 |
| SetupTests :837 | そのまま通る（Start 前） | 文言だけ直す |
| SetupTests :869 | 落ちる（settings.txt が増える） | M-5-3 |
| CheckUserFilesUnchanged | パス数が増えるだけ | M-6 |
| Player AutoTest 条件 7 | 例外の全文をログに出すと落ちる | M-4 |
| dotnet / baseline / Validation | 版と CREDITS の行以外は変わらない | §1 は gen_credits.py 後に check_all |
