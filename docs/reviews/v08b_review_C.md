# v0.8b 変更案レビュー C（QA・UX・素材とライセンス・AutoTest）

対象: docs/PROPOSAL_v0.8b.md（v1.3.1）
参照したもの: logs/v08b_icon_candidates.png、logs/art_v08_contact_all.png、logs/v08b_cand_svg/、docs/art_manifest.tsv、docs/v08_cards.tsv、docs/credits_header.txt、CREDITS 3 か所、tools/dev/gen_credits.py・make_card_art.py・sync_common.py・check_all.sh、View/Screens.cs・BattleSetupScreen.cs・DeckStore.cs・Bootstrap.cs（AutoTest）、Editor/PlayerAutoTest.cs、前回の指摘 docs/reviews/v08_code_C.md
凡例: [必須] = 実装の前に案を直す／実装で必ず満たす。[推奨] = 今回やるべき。[任意] = 余裕があれば。

## 0. 確認したこと
- 今の素材の状態:
  - manifest 115 行と tools/dev/art_svg の SVG 115 個は、過不足なく 1 対 1 で一致している（未使用の SVG は今は 0）。
  - CREDITS 3 か所は同じ内容。haunting・poison-gas・death-note の行は、各ファイルに 1 回ずつある。
- 新しい 3 つの SVG（lorc/spectre・smoking-orb・evil-book）:
  - logs/v08b_cand_svg のものは、GitHub の game-icons/icons master から取り直したものと md5 が一致した。
  - 同じリポジトリの license.txt では、Lorc は CC BY 3.0 になっている（CC0 の例外ではない）。
  - game-icons.net の各ページ（`https://game-icons.net/1x1/lorc/<icon>.html`）は、コンテナからは proxy に拒否されて開けなかった。ページが実在するかは PC で確かめる（§4 の手動 L-1）。
- 候補 37 ファイルのうち 9 個は、中身が「404: Not Found」（14 バイト）だった。候補画像の 28 枚は、残りの有効な 28 個と一致する。
  - make_card_art.py の取得は `curl -f` で、`.tmp` → 置換の順に書く。なので本番の art_svg に 404 の中身が入ることはない。
- 絵の目視（contact_all）:
  - 今のどくろは miasma・night_whisper・dark_pact・soul_reaper（大鎌の根元にどくろ）・necros の 5 枚。差し替えると 2 枚になるという数え方は正しい。
  - spectre・smoking-orb・evil-book は、闇の他の 13 枚と形が重ならない。
  - 別の色との形の近さは 2 組ある: evil-book と wisdom_tide（開いた本）、smoking-orb と炎の inferno（炎の筋）。どちらも色と属性アイコンが違うので許容する。

## 1. ライセンス表記（§1）
- 指摘なし:
  - CC BY 3.0 の必要事項は credits_header.txt に入っていて、今回は変わらない。作者は Lorc のままなので、{{AUTHORS}} も変わらない。必要事項は次の 4 つ:
    - ライセンス名と URL
    - 作者名
    - 改変の明記
    - 作者が推奨・承認していない旨
  - manifest の行の順でアイコンの行が並ぶので、CREDITS の差分は各ファイルとも 3 行の置き換えだけになるはず。
- [推奨] L-a 差分が想定どおりかを、完了報告に書く:
  - `gen_credits.py --check` の OK に加えて、CREDITS 3 か所それぞれで、変わったのが 3 行だけ（haunting→spectre、poison-gas→smoking-orb、death-note→evil-book）であることを書く。
  - CRLF・LF は今のファイルに合わせて保たれていること（gen_credits の仕様どおり）も書く。
- [推奨] L-b manifest の source 列と v08_cards.tsv の icon 列は、どちらも自動では照合されていない（check_all にあるのは gen_credits の一致だけ）。今回は次を手で実行し、結果を記録する。
  - `source == https://game-icons.net/1x1/<author>/<icon>.html` が全 115 行で成り立つ。
  - v08_cards.tsv の icon 列（`lorc/spectre` など）が manifest と一致する。
  - `make_card_art.py --check --offline night_whisper miasma dark_pact` と `--check --offline --all` が OK になる。
  - 1 行のスクリプトで足りる。check_all に入れるのは [任意]。
- [任意] L-c logs/v08b_cand_svg の中身が 404 の 9 ファイルは、消すか、`_404.txt` のような名前に変える。
  - logs は sync の SCOPE の外なので PC には行かない。ただ、後で候補を見直す人が SVG と思って開いてしまう。
  - 候補の SVG（CC BY）をリポジトリに残すこと自体は、配布物に入らないので問題ない。
- [任意] L-d 名前の意味のずれ（A の領分なので参考まで）: night_whisper は「囁き」、spectre は案の表でも「叫ぶ亡霊」と書かれている。

### 使わなくなった SVG 3 つの扱い（PC 側）
- **結論: PC ではそのまま残す。`_to_delete/` には移さない。**
- 理由:
  1. PC にファイルを置く手段は device_commit_files（書き込み）だけで、元のファイルは消せない。
     - 「移す」と言っても、実際は `_to_delete/` に写しを作るだけになり、元の 3 つは残る（未使用の SVG が 3 個から 6 個に増える）。
     - 本当に移すには PC 側での削除が要り、それには利用者の許可が要る。
  2. art_svg/ の下は「作者/アイコン.svg」のキャッシュになっている。`_to_delete` を置くと、作者ではないフォルダが混ざる。make_card_art.py は manifest からパスを組むので動作は変わらないが、今の「art_svg ＝ manifest」の 1 対 1 が崩れる。
  3. sync は削除を伝えない（台帳は送ったファイルの sha256 だけ）。コンテナと PC の差は、どのみち記録して残すしかない。
- やること:
  - [推奨] L-e HANDOFF に次の 1 行を書く: 「PC だけに残る未使用ファイル: tools/dev/art_svg/lorc/haunting.svg・poison-gas.svg・death-note.svg（v0.8b で差し替え。利用者の許可があれば削除してよい）」。
  - 完了報告で利用者に「消してよいか」を 1 回だけ尋ねる。許可があったときだけ消す。
  - sync_ledger.json に古い 3 件が残る場合は、次の sync_plan で誤って「変更あり」にならないことを確かめる。
- コンテナでは消してよい。消したあと、「art_svg の SVG の数 ＝ manifest の行数 ＝ 115」をもう一度確かめる。

## 2. 選択の保存（§2）の UX と設計

### [必須]
- **[必須] U-1 準備画面の下の注記が、事実と違う文になる。**
  - 今の BattleSetupScreen.cs:177 は「選んだデッキは、ゲームを終了するまで覚えています（Esc で戻る）」。
  - 案の §2 にはこの文の変更が無い。案: 「『対戦開始』を押すと、次に起動したときも同じ組み合わせで始まります（Esc で戻る）」。
  - あわせて次の 3 か所のコメント・記述も直す:
    - SPEC.md:337「前回の選択は起動中だけ覚える（ファイル保存は v0.8b）」
    - Screens.cs:22 のコメント「ファイルには保存しない」
    - BattleSetupScreen.cs:13 の「起動している間だけ」
- **[必須] U-2 「static が null のときに 1 回だけ読む」では、読み込みが漏れたり、選択が戻ってしまったりする。** 理由は 2 つ。
  - (a) マイデッキ一覧の「このデッキで対戦」は `ShowBattleSetup(UserKey(id), DeckList)` で、Create の前に `SetupPlayer` を入れる。
    - 起動して最初にこの経路で入ると、SetupPlayer は null ではないのでファイルを読まない。
    - その結果、保存した CPU の選択が戻らない。
  - (b) `SetupCpu == null` は「ランダム」の意味でもある。
    - 起動中に CPU をランダムに変えて戻ると、次に開くときに「null だから読む」となる。
    - その結果、まだ保存していない古い CPU が復元されて、今の選択を上書きしてしまう。
  - 直し方:
    - SettingsStore に「この起動で読み込み済み」のフラグ（`loaded`）を持たせる。
    - 最初の `ShowBattleSetup`（どの経路でも）で、`playerKey` 引数を当てはめる前に 1 回だけ読み、SetupPlayer / SetupCpu に入れる。
    - そのあとで引数の playerKey で上書きする。
    - AutoTest 用に `SettingsStore.ResetForTest()`（loaded=false）を用意する。
- **[必須] U-3 DeckStore.WriteAtomic をそのまま使うと、`settings.bak` ができる。**
  - WriteAtomic は 2 回目以降、`File.Replace(tmp, path, Path.ChangeExtension(path, ".bak"))` で bak を作る。
  - 一方、案の §2 には次の 2 つが書かれている:
    - 「設定は退避しない」
    - AutoTest の「Dir に増えるのは settings.txt だけ」
  - このままでは AutoTest は、保存が 1 回だけなら通り、2 回目で FAIL になる。どちらにするか決める:
    - (推し) bak なしの置換（`File.Replace(tmp, path, null)`、失敗したら Delete＋Move）を SettingsStore に持つ。または WriteAtomic に `makeBak` 引数を足す。
    - もう 1 つの案: settings.bak を認める。そのときは AutoTest の許容リストと UserFileCandidates に settings.bak も入れる。
- **[必須] U-4 書き込みに失敗したときは、例外をすべて捕まえて、警告で記録する。**
  - 読み取り専用のファイルに `File.Replace` すると、Windows では `UnauthorizedAccessException` が出る。これは IOException ではない。
  - WriteAtomic の中の `catch (IOException)` では拾えず、そのまま外へ投げられる。
  - SettingsStore.Save では `catch (Exception)` で受けて、`Debug.LogWarning` を出す。
  - LogError にしてはいけない: AutoTest の OnLog で errors++ になり、「書き込み不可でも対戦が始まる」のテストが必ず不合格になる。
  - 対戦開始の処理は止めない。保存は、ScreenRouter.StartBattle が true を返したあとに行う。対戦を始められなかった選択は保存しない。

### [推奨]
- [推奨] U-5 Esc／「戻る」では保存しない（案の「確定したときだけ」のままでよい）。
  - 理由:
    - Esc は「やめる」の意味の操作。
    - 選んでみただけ、という使い方もある。
    - 「開いて選んだだけではファイルは変わらない」をテストで確かめられる。
  - 起動中は static が覚えているので、困るのは「選んだあと対戦せずにゲームを終了した」ときだけ。そのときは前回の確定が残るだけなので許容する。
  - この方針を SPEC §24 に 1 文で書く。
- [推奨] U-6 保存は、準備画面の「対戦開始」（BattleSetupScreen.StartBattle）だけで行う。ScreenRouter.StartBattle の中には入れない。
  - ScreenRouter.StartBattle の中に入れると、次の操作でも保存されてしまう:
    - 結果画面の「もう一度」
    - DeckUiTests のマイデッキでの対戦
    - 七色テストの対戦
  - ランダムのときは、決まった相手ではなく `setup.cpu=`（空）を保存する。
- [推奨] U-7 読み方の規則を SPEC に書く（「壊れていたら既定に戻す」だけでは、残す行・捨てる行が決まらない）:
  - 読む前の正規化:
    - 先頭の BOM を外す。
    - CRLF・CR は LF にする（メモ帳で保存されても読めるように）。
    - UTF-8 として不正なバイトは、ファイル全体を「壊れている」とみなす。
  - 行の扱い:
    - `#` で始まる行はコメント。
    - 最初の `=` で key と value に分ける。
    - key は `[a-z0-9._]+` に一致する行だけを扱う。それ以外の行（でたらめな行）は書き戻さない。
    - 「知らないキーを残す」は、この形を満たす行に限る。そうしないと、でたらめな中身が毎回書き戻される。
  - key が重複したら後の行を使い、書き戻しでは 1 行にまとめる。
  - `version` が 1 より大きくても、知っているキーは読む。書き戻すときは version を下げない（大きい方を残す）。
  - 大きすぎるファイル（例: 64KB 超）は読まずに既定にする。
- [推奨] U-8 失敗したときの見え方:
  - 読めなかったとき・既定に戻したときは、何も表示しない（ダイアログを出さない）。
  - 原因の調べ方は、ログを 1 行（Log または Warning）だけにする。
  - 書けないときの警告は、起動 1 回につき 1 度だけ出す（対戦のたびに Player.log が増えないように）。
  - メッセージは `"[EnergyCharge] 設定を保存できません: " + DeckStore.Describe(e)` のように先頭に接頭辞を付け、1 行にする。
    - e.ToString() をそのまま出すと、行の先頭が `System.XxxException: ` の形になることがある。
    - PlayerAutoTest の項目 7（player.log の例外行の正規表現）は、その形の行を数える。
- [推奨] U-9 SettingsStore は、必ず `DeckStore.EnsureInit()` のあと `DeckStore.Dir` を使う。MainRoot() を自分で組まない。DeckStore.ReadOnly（新しい版の decks.txt）は見ない（設定の保存とは関係ない）。

### [任意]
- [任意] U-10 保存していたマイデッキが消えた、または無効になって既定に戻ったときに、タブがプリセットに切り替わる。利用者には気づきにくいが、v0.8 と同じ動きなので許容する。必要なら、下の欄に「前回のデッキが見つからないため、○○を選びました」と 1 回だけ出す。
- [任意] U-11 UserFileCandidates には、フォールバック先（`FallbackRoot()` の decks.txt・settings.txt）が入っていない。AutoTest は OverrideRoot を使うのでフォールバックしない。ただ、「ユーザーのファイルが変わらない」の検査範囲としては、入れておくと確実になる。

## 3. AutoTest の確認項目（誤判定・抜け）
- **[必須] T-1 「復元された」が static から来ても合格してしまう。** 「static を null に戻す」だけだと、loaded フラグ（U-2）が残っていてファイルを読まないまま既定になる場合と区別できない。値が同じなら、そのまま見逃す。
  - 次の手順にする:
    1. 準備画面で「対戦開始」を押して保存する。
    2. settings.txt の中身が `setup.player=preset:<earth>` と `setup.cpu=<dark>` であることを、文字列で確かめる。
    3. static を null にし、`SettingsStore.ResetForTest()` を呼ぶ。
    4. 準備画面を開き、2 の値になっていることを確かめる。
  - 対照の確認を足す:
    - settings.txt を消して同じ手順を踏むと、既定（先頭のプリセット／ランダム）になる。
    - 手で書いた settings.txt（今の static とは違う組み合わせ）を置くと、それが復元される。
  - 起動して最初に入る経路も確かめる: ResetForTest のあと、マイデッキ一覧の「このデッキで対戦」から入って、CPU がファイルの値になる（U-2 (a) の回帰）。
  - ランダムの往復も確かめる: CPU をランダムにして保存 → 読み直す → ランダムになる（前のプリセットに戻らない。U-2 (b) の回帰）。
- **[必須] T-2 「Dir が変わらない」の確認は、2 つの段階で分けて見る。** 今の Bootstrap には、DirSnapshot の比較が 2 か所ある（837 行目、869 行目）。案の「増えるのは settings.txt だけ」に置き換えるのは、869 行目（対戦の後）だけにする。
  - 837 行目（準備画面を開いて選んだだけ）: 今のまま「何も変わらない」を確かめる。これで「確定したときだけ書く」が保証される。
  - 869 行目（対戦開始の後）: 次の 3 つを確かめる。
    - 増えたもの・変わったものが settings.txt だけ（U-3 で bak を認めるなら settings.bak も）。
    - decks.txt と decks.bak の大きさ・更新時刻が同じ。
    - settings.tmp が残っていない。
- **[必須] T-3 読み取り専用のテストは、finally で属性を戻す。**
  - 戻し忘れると、ClearTestDeckDir（中の try/catch で例外を飲み込む）が消せずに黙って残す。
  - 次の起動では、`Directory.Delete(deckDir, true)` も読み取り専用のファイルで失敗し、その失敗も飲み込まれる。
  - その結果、前回の settings.txt が残る。次の回で SetupTests の最初の「既定の選択」の確認が不合格になるか、偶然合格する。
  - 確かめる内容:
    - 対戦が始まる（StartBattle が true）。
    - errors が増えていない。
    - settings.txt の中身が前のまま。
    - settings.tmp が残っていない。
    - 戻ったときの準備画面が、起動中の選択（static）を保っている。
- [推奨] T-4 壊れたファイルの場合を、1 つずつ別の Expect にする（どれで落ちたか report でわかるように）。ケースは次のとおり:
  - 中身がでたらめ（UTF-8 として不正なバイトを含む）
  - BOM 付き
  - CRLF
  - 空ファイル
  - コメントだけ
  - 知らないキー
  - 知らないキーで、形の悪い行（`=` が無い）
  - `setup.player=user:<存在しない ID>`
  - `setup.player=user:<FixtureId3>`（9 枚の無効なデッキ）
  - `setup.player=foo`
  - `setup.cpu=<存在しない ID>`
  - `setup.cpu=user:...`（CPU にマイデッキは不可）
  - `version=2`
  - key の重複
  - 各ケースで「例外が出ず既定に戻る（または有効な片方だけ使う）」ことと、errors が増えないことを見る。
  - 書き戻しで確かめること:
    - 知らないキーの行が文字列として 1 回だけ残る。
    - 形の悪い行は残らない（U-7）。
    - 書き戻したファイルは BOM なし・LF になる。
- [推奨] T-5 テストの順番に気をつける:
  - FixtureTests・DeckUiTests の ClearTestDeckDir は、Dir のファイルを全部消す（settings.txt も消える）。
  - SetupTests の最初で、settings.txt が無いこと・loaded=false であることを、明示的に用意する（ResetForTest）。
  - 終わったら、次の SevenColorBattleTests に持ち越さない。
  - DeckUiTests と七色テストの対戦（ScreenRouter.StartBattle を直接呼ぶ）で settings.txt が作られないことも、Expect で 1 行確かめる（U-6 の回帰）。
- [推奨] T-6 UserFileCandidates に settings.txt を足したら、Bootstrap.cs:69 の保存先のガードと SnapshotUserFiles の件数が倍になる。report の「user deck files unchanged (N paths)」の N が 3 から 6 に増えることを確認する。表示名も「user files unchanged」に直す。
- [任意] T-7 絵の差し替えをビルド版で確かめる:
  - CardShowcase の闇は、CardDatabase の順で先頭 9 枚。night_whisper・miasma は入るが、dark_pact（11 枚目）は入らない。
  - 17_earth_dark_cards で闇を 11 枚まで出すか、3 枚を並べたスクショを 1 枚足す。PC の Unity が新しい PNG を取り込んだことを目で確かめられるようにする。
- 指摘なし: Player AutoTest の 7 項目の判定方法そのもの（終了コード、report の errors=0・FAIL 無し、スクショの実在、player.log の例外行）は、今回の変更で変えなくてよい。ただし、U-4 と U-8 を守ることが前提。

## 4. 手動確認の項目（PC のビルド版）
- 絵・ライセンス:
  - L-1 3 つの URL（`https://game-icons.net/1x1/lorc/spectre.html`・`smoking-orb.html`・`evil-book.html`）をブラウザで開く。作者が Lorc、ライセンスが CC BY 3.0 と出ることを確かめる。
  - L-2 ゲーム内のクレジット（Resources/Credits.txt）に新しい 3 行が出て、古い 3 行が無い。
  - L-3 手札の大きさと詳細パネルで、夜の囁き・瘴気・闇の契約の絵が新しいものになっている。
    - 闇の手札が 4〜5 枚のとき、互いに見分けられる。
    - グレースケールでも見分けられる（A の指摘どおり、miasma と炎の inferno の見分けも含む）。
  - L-4 PC の Assets/Resources/CardArt の 3 枚の .meta が作り直されていない（GUID と取り込み設定が前のまま）。
- 設定の保存:
  - S-1 タイトル →「対戦する」→ 土を選ぶ、CPU は闇 →「対戦開始」→ ゲームを終了 → 起動 →「対戦する」で、土と闇が選ばれている。
  - S-2 起動して最初に、マイデッキ一覧の「このデッキで対戦」から入る。CPU が保存した値になっている（U-2 (a)）。
  - S-3 選択を変えて Esc で戻る → 終了 → 起動。S-1 の確定値に戻っている（U-5 の方針どおり）。
  - S-4 CPU を「ランダム」にして対戦 → 終了 → 起動。ランダムになっている。
  - S-5 保存したマイデッキを一覧から削除 → 終了 → 起動。プリセットの先頭が選ばれ、エラーのダイアログは出ない。
  - S-6 エクスプローラーで settings.txt を読み取り専用にする → 対戦開始。
    - 対戦が普通に始まり、ダイアログは出ない。
    - Player.log には警告が 1 行だけ。
    - 確かめたら属性を戻す。
  - S-7 メモ帳で settings.txt に「foo=bar」の行を足して保存（CRLF になる）→ 起動 → 対戦開始。
    - 選択が読める。
    - foo=bar が残る。
    - ファイルは LF・BOM なしになる。
  - S-8 何回か対戦したあとの UserDecks フォルダ。あるのは decks.txt・decks.bak・settings.txt（U-3 で認めた場合は settings.bak も）だけで、`.tmp`・`.probe` は残っていない。
  - S-9 準備画面の下の注記が新しい文（U-1）で、1 行に収まっている。

## 5. 判定
**条件付き合格。** 絵の差し替え（§1）は、ライセンスの面で問題ない。PC の古い SVG はそのまま残し、HANDOFF に記録する。
§2 は、実装の前に次の [必須] を案に反映すること:
- U-1: 画面の注記と SPEC の記述を直す。
- U-2: 読み込みを「起動 1 回だけ」のフラグで行う。
- U-3: settings.bak を作るかどうかを決める。
- U-4: 例外をすべて捕まえて、警告で記録する。
- T-1: 復元が static ではなくファイルから来たことを確かめる手順と、対照の確認を入れる。
- T-2: 「Dir が変わらない」の確認を、対戦の前と後に分ける。
- T-3: 読み取り専用のテストで、属性を finally で戻す。
[推奨] は、L-a・L-b・L-e・U-5〜U-9・T-4〜T-6。
