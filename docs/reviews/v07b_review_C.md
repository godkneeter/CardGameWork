# v0.7b レビュー C（QA・配布物・ライセンス・資料）

対象: `docs/PROPOSAL_v0.7b.md`、メインの下書き `docs/checklists/new_screen.md`・`docs/checklists/version_upgrade.md`・`docs/README_PLAYER.txt`
参照: release.md・add_card.md・DEVELOPMENT.md・CREDITS.txt・licenses/・README.md・PROPOSAL_v0.5/v0.7・CHANGELOG・HANDOFF、ソース（DeckStore・SettingsStore・Bootstrap・BuildTools・Screens・Validation・PlayerAutoTest）、PC の `D:\CardGameWork\Build_Unity6\` の一覧（device_list_dir で読むだけ）

## 判定: 条件付き承認
方向（T4 で release.md §5 をコードにする、ReleaseRules と CardCatalog を Unity に依存しない関数にする、クレジット画面を AutoTest に入れる）は賛成。ただし「入れるもの」のリストに実際のビルドとの食い違いがある。ほかに、ビルドが古いことの検出、cards.csv の列の仕様、完了条件の節が足りない。下の [必須] を §9（確定事項）に入れれば承認する。

---

## [必須]

### M-1 §1 入れるものリストが実際の Unity 6 のビルドと合っていない。リストに無いファイルの扱いが決まっていない
PC の `Build_Unity6\` の実際の中身: `CREDITS.txt`、`D3D12\`、`EnergyChargeDuel_Data\`、`EnergyChargeDuel.exe`、`licenses\`、`MonoBleedingEdge\`、`UnityCrashHandler64.exe`、`UnityPlayer.dll`。
- **`D3D12\`（D3D12Core.dll。SPEC §22 にも +4.7MB と記録あり）と `UnityCrashHandler64.exe` が入れるものリストに無い。** 「ビルドが出した `*.dll`」が直下のファイルだけを指すなら、`D3D12\D3D12Core.dll` は入らない。
- 次のように規則を決めること。
  1. 入れるもの（ホワイトリスト）を正とする。ビルドの直下は、exe・`UnityCrashHandler64.exe`・`*_Data\`・`MonoBleedingEdge\`・`D3D12\`・直下の `*.dll` だけ。ほかに docs から CREDITS.txt・licenses・README_PLAYER.txt を入れる。
  2. 外すもの（ブラックリスト）は、ホワイトリストの中から外す二重の安全策として使う。どの深さのファイルにも当て、大文字小文字を区別しない（Windows）。区切りは `/` にそろえる。`UserDecks` は `UserDecks*\` に広げる（AutoTest のガードで `UserDecks_autotest` ができうるため）。`*.tmp`・`*.old`・`Thumbs.db`・`desktop.ini` も外す。
  3. **どちらのリストにも無いファイルやフォルダがあれば、zip は作らずに NG にし、一覧を出す。** 黙って入れたり外したりしない。Unity を更新して出力が変わったとき（version_upgrade.md）に気づけるようにするため。
- ReleaseRules の dotnet テストに、上の実際の一覧をそのまま入れること（D3D12 と CrashHandler が入る。`UserDecks\decks.broken-*`、`settings.txt.tmp`、`EnergyChargeDuel_BurstDebugInformation_DoNotShip\` が外れる。知らない `foo.txt` があれば NG になる）。

### M-2 §1 読み直しの検証を「無いこと」だけでなく「全部あること」と「正本と同じこと」まで広げる
- 必須のエントリ（exe、`*_Data\`、`UnityPlayer.dll`、`MonoBleedingEdge\`、`CREDITS.txt`、`licenses/OFL.txt`、`licenses/CC-BY-3.0.txt`、`README_PLAYER.txt`）がすべてあることを確かめる。1 つでも欠けていれば NG。
- zip の中の `CREDITS.txt` と `licenses/*` の SHA-256 が docs の正本と同じこと（release.md §6 の手作業の sha256sum を自動にする）。
- `README_PLAYER.txt` は `{VERSION}` を置き換えるので正本とは比べない。代わりに `{` で始まるプレースホルダが残っていないことを確かめる。
- **ゲーム内のクレジットとの食い違い**: Resources/Credits.txt はビルドに焼き込まれる。docs/CREDITS.txt をビルドの後に変えると、zip の CREDITS.txt（新しい）とゲーム内の表示（古い）が食い違う。前提チェックに「`Build_Unity6\CREDITS.txt`（ビルドのときに BuildTools.CopyCredits がコピーしたもの）が docs/CREDITS.txt と同じ。違えばビルドが古いので作り直す」を足す。これで CC BY の表記は配布物とゲーム内の両方で正本と一致する。
- 失敗したときは途中まで作った zip を消す（`releases\` に壊れた zip を残さない）。

### M-3 §1 前提「summary.txt がビルドより新しい」のビルドの時刻を決める
- PC の実物では exe の mtime が CREDITS.txt より約 16 時間古い（Unity 6 の差分ビルドでは exe の日時が変わらない。DEVELOPMENT §7 の落とし穴）。exe の日時と比べると、前のビルドのときの summary でも通ってしまう。
- ビルドの時刻には、BuildWindowsCore が成功したときに書く記録（例: `logs/build_info.txt` に時刻と GameVersion）か、`EnergyChargeDuel_Data` の中の更新日時の最大値を使う。summary.txt にもその記録の時刻を書き写し、T4 は両者が一致することを確かめる。
- 前提の判定（時刻・版・PASS）も ReleaseRules 側の純粋関数にし、dotnet でテストする（古い・版違い・FAIL・ファイル無しの 4 件）。

### M-4 §2 cards.csv の列・並び・書式を変更案に明記する（Excel とエディタと dotnet の一致）
- 「列は上と同じ」では決まらない。ヘッダ名・順番を表にする。検証の結果（赤）は CSV に入れない（実行のたびに変わるため）。
- **攻撃/体力を 1 つのセル「3/2」にすると、Excel が日付（3月2日）に変換する。** 攻撃と体力は別の列（数値）にし、スペルは空欄にする。
- 先頭が `= + - @` のセルは Excel で数式として扱われる（例: 効果文の「+2/+0」）。そうしたセルが無いことをテストで保証するか、先頭に `'` を付ける。
- 引用符の付け方は RFC 4180 に従う（`,` `"` 改行を含むセルは `"` で囲む）。効果文の中の改行は ` / ` に置き換え、1 カード 1 行にする。改行コードは CRLF。BOM 付き UTF-8 は案のとおりでよい。
- 行の並びを固定する（CardDatabase の定義順、またはキーとして ID を Ordinal で比べる）。文字列の比較は `StringComparer.Ordinal`、数値は `InvariantCulture` を使う。採用枚数の集計で Dictionary を列挙しない。**DEVELOPMENT §7 にある Mono と .NET の差がここでも出ると、エディタの書き出しと dotnet の書き出しで中身が変わり、check_all の「最新か」が交互に NG になる。** テスト: 同じ入力でバイト単位で一致すること、BOM と CRLF、引用符の付け方、全カード（トークンを含めるか、扱いを明記）。
- 採用枚数は「プリセット 14 種」と書かず、`DeckDefinitions` の全件にする。凍結した `Sim/LegacyDecks` は数えない。

### M-5 カードや効果を足す手順に cards.csv の作り直しを入れる（入れないと check_all が NG になる）
- check_all に「cards.csv が最新か」を足すと、カード・効果文・プリセットのどれを変えても cards.csv が古くなる。add_card.md の §1・§4・§7、add_effect.md（効果文が変わるため）に「`dotnet out/Tests.dll --catalog docs/cards.csv`（またはエディタの書き出し）」を足し、§8 の更新範囲に載せる。

### M-6 完了条件とテストの節が無い
§4（seed）以外にテストの記載が無い。次の形で §9 に足す。
- コンテナ: check_all が全段 OK。dotnet のテストに ReleaseRules（M-1 の実例と前提の判定）、CardCatalog（M-4）、SeedMode（§4）を足す。baseline_v06・v08 は変わらない。
- PC（手で確認）:
  1. T4 を実際の `Build_Unity6` で実行し、ダイアログと manifest を確認する。
  2. **ユーザーデータがある状態での確認**: AutoTest の S 系のように、テスト用の `UserDecks\`（decks.txt・decks.bak・settings.txt・decks.broken-*）をビルドの横に置いて T4 を実行する。zip に入らないこと、元のファイルが変わっていないこと（読むだけ）を確かめる。試したら消す。本物のデータには触らない。
  3. zip を `D:\CardGameWork\releases\_extract_test\` に展開し、exe を起動する。タイトルの版、クレジット画面、マイデッキを 1 つ保存すると展開先の `UserDecks\` ができること、README_PLAYER の版の行を確かめる。確かめたら展開先を消す（作業はフォルダ内で完結させる）。
  4. 前提の NG（例: summary を消すか古いまま）でダイアログが出て、zip を作らないこと。
  5. T1: 絞り込み・検索・並べ替え・検証の赤い行・CSV ボタンの出力が dotnet の `--catalog` とバイト単位で一致すること。
  6. T3 のスクショに 23_credits（と M-8 の末尾のスクショ）があり、目で見て問題が無いこと。

### M-7 §5 「スクロールの末尾まで行ける」を測れる条件にする
- 今の書き方では Expect にできない（必ず合格する形になりやすい）。例として次の 3 つにする。
  1. Content の高さが Viewport の高さより大きい（スクロールが必要なことの確認）。
  2. `verticalNormalizedPosition = 0` にした後で、本文の最後の行（`■ ルールの参考` の節）の下端が Viewport の内側にある。
  3. その状態で `23b_credits_end.png` を撮る。
- 撮った後はクレジットを閉じ、タイトルに戻っていること（`Credits` のパネルが無いこと）も Expect で確かめる。後の手順に影響させない。

### M-8 version_upgrade.md（下書き）: エディタのインストールは作業ルールの例外なので、ユーザーの選択と許可を必須にする
- 作業ルールは「作業は D:\CardGameWork 内で完結。50GB を超えるなら許可」。エディタは `D:\Unity\インストール場所` で、フォルダの外に入る。v0.5 ではユーザーが版とインストール先を選んだ（PROPOSAL_v0.5 冒頭）。§1 に「**版とインストール先はユーザーが選ぶ（フォルダの外に入れるため）。必要な容量を伝えて許可を取る**」を足す。下書きの「合計が 50GB を超えるなら」だけでは足りない。

### M-9 README_PLAYER.txt（下書き）: zip の中から直接起動したときのデータの消失と、代わりの保存先のパス
- **「zip を展開してから起動してください（zip を開いたまま exe を起動しない）」を足す。** エクスプローラーで zip の中の exe を実行すると、一時フォルダに展開されて起動する。その一時フォルダには書き込めるので、代わりの保存先（AppData）には切り替わらない。つまり UserDecks が一時フォルダにでき、後で消える。
- 代わりの保存先のパスが不正確。正しくは `%USERPROFILE%\AppData\LocalLow\CardGameWork\EnergyChargeDuel\UserDecks\`（`Application.persistentDataPath`。companyName = CardGameWork、productName = EnergyChargeDuel）。「画面にその場所が表示されます」は、マイデッキの一覧画面の「保存先：」の表示のことだと書く。
- ルールの記述が実装と食い違う 2 か所を直す（HowTo の 1・4 ページ、GameEngine に合わせる）:
  - 「山札が無くなってカードを引けなくなると負け」→「自分のターンのドローで山札が無いと負け（カードの効果で引くときは負けない）」。
  - 「場に出た次のターンから攻撃できます」→ 速攻を持つユニットの例外を一言足す。

### M-10 CHANGELOG の見出しの形を決める（GameVersion を変えないため）
- T5（`VersionHeading`）は先頭の `## vX.Y.Z` が GameVersion と同じかを照合する。「開発ツール v0.7b」の節の書き方を決めること。案:
  - 先頭に `## v1.3.1 (v0.7b) — 開発ツール`（同じ版の見出しが 2 つになるが、T5 と check_docs はどちらも通る）。
  - または、v1.3.1 の節の中に `### 開発ツール v0.7b` を置く。
- 版の見出しが無い `## 開発ツール v0.7b` を先頭に置くと、T5 の照合が 1 つ下の節に移ってしまうので不可。どちらかを §9 に書く。

---

## [推奨]

### R-1 §1 manifest
- zip 自身のサイズと SHA-256 を manifest に書く（受け取った人が照合できる）。相対パスの起点は「zip の中のトップのフォルダを含む」と明記する。並びは Ordinal にし、文字コードは UTF-8 にする。
- 「外したファイル」の一覧（パスと、どの規則で外したか）も manifest か summary に書く。UserDecks があったのに入っていないことを後から確かめられる。
- 前提の時刻（ビルドの記録・T3 の summary）と ProjectValidator の結果（エラー 0・警告 N）を manifest に書き写す。
- zip のエントリ名の区切りは `/` にそろえる（古い .NET Framework の CreateFromDirectory は `\` で書いた。Mono の実装も B に確認してもらう）。

### R-2 §1 ライセンス表記の確認結果（M-2 を入れれば満たされる）
- **CC BY 3.0**: CREDITS.txt に作者（`Icons made by` の 5 人）・各アイコンの名前と URL・ライセンス名と URL・改変・作者が推奨していないことの注記が揃っている。ライセンス本文は URI を示せば足りる（§4(a)）ので、`licenses/CC-BY-3.0.txt`（要約と legalcode の URL）で足りる。ProjectValidator もこれらを検査している。
- **OFL 1.1**: `licenses/OFL.txt` は全文（4389 バイト）で、著作権表示も入っている。CREDITS にもライセンス名と同梱場所がある。フォントだけを売るわけではないので、条件を満たしている。
- zip の中の相対パス（`EnergyChargeDuel_v<版>/licenses/OFL.txt`）は、CREDITS.txt の「licenses/OFL.txt 同梱」と合っている。
- 条件は 2 つ。M-1 で CREDITS と licenses を「必須」にすること。M-2 で正本と同じことを確かめること。

### R-3 §2 cards.csv のそのほか
- 属性・種類は日本語の表示名にする。ツールで使うなら、英語の enum 名の列（`ColorId` など）も並べると後で使いやすい。
- check_docs.py の SKIP_PREFIX に `releases/` を足す（資料に書くとパスが無いという警告が出るため）。`docs/cards.csv` と `docs/README_PLAYER.txt` は sync の SCOPE（docs）に入るので、そのままでよい。

### R-4 §5 Expect の中身
- 「作者 5 人の名前」と数を固定しない。Credits の TextAsset の `Icons made by` の行から作者を取り出し、アイコン一覧の各行（`- 作者 / アイコン`）の作者がすべてそこに含まれることを確かめる（作者が増えても直さなくてよい）。ほかに次の語が含まれることを確かめる: `CC BY 3.0`・`creativecommons.org/licenses/by/3.0`・`M PLUS`・`SIL Open Font License`・`推奨・承認`。
- **豆腐を自動で検出する**: 表示しているフォントで、本文の全文字に `Font.HasCharacter`（動的フォントなら `RequestCharactersInTexture` の後）を確かめる。目で見る確認（release.md §4）を補える。
- 文字の欠けの検出: `cachedTextGenerator.characterCountVisible` が空白を除いた文字数以上であること。今は 8,409 文字（約 3.4 万頂点）で上限の 65,000 頂点まで約 2 倍の余裕があるが、カードを足すたびに増える。
- 既存のスクショ番号が `22_setup_restore_fallback` と `22_injected_discard` で重なっている。23 を使う前に重なりを直すか、new_screen.md に「番号の重なりを grep で確かめる」を入れる。

### R-5 §1 と §6 README_PLAYER.txt（下書き）のそのほか（プレイヤーの立場で）
- SmartScreen（「Windows によって PC が保護されました」）が出たときの進め方（「詳細情報」→「実行」）。署名の無い exe なので、多くの人が最初に見る画面になる。
- 終わり方（タイトルの「終了」、対戦中は ESC メニュー）とアンインストール（フォルダを消す。代わりの保存先を使ったならそれも）。
- 引き継ぎ: 「ゲームを閉じてから、新しい版で保存する前にコピーする（新しい版のフォルダに UserDecks が既にあれば上書きされる）」。デッキ編集の右クリックは「1 枚減らす」（操作の欄では「選択のキャンセル」だけになっている）。
- 困ったとき: decks.bak からの復元はゲームが提案すること。不具合を伝えるときのログの場所（`%USERPROFILE%\AppData\LocalLow\CardGameWork\EnergyChargeDuel\Player.log`）。
- 動作環境に DirectX 11 対応の GPU とウィンドウの既定（1600×900、サイズを変えられる）を足す。
- 文字コードと改行: 今は BOM なしの UTF-8・LF。メモ帳なら Windows 10 1903 以降で読めるが、ほかのビューアでの文字化けを避けるなら CRLF（必要なら BOM も）にする。T4 は正本を置き換えるだけで変換しない、と明記する。CREDITS.txt も同じ形式（UTF-8・LF）なので、同じ方針にそろえる。
- 版の表記: タイトルは `GameVersion.Label`（v1.3）、README は `Number`（v1.3.1）になる。どちらでもよいが、README に「タイトルの表記は v1.3」と書くか、Label にそろえるかを決めておく。
- §6 の「ProjectValidator に README_PLAYER の警告を足すか」: Validate では警告とし、T4 の前提では**エラー**（無ければ作らない）にする。あわせて `{VERSION}` がちょうど 1 回あることも確かめる。

### R-6 version_upgrade.md（下書き）の過不足（v0.5 の実績との照合）
- バックアップ: v0.5 では Round2 で A と C が `Assets\Scenes\Main.unity(.meta)`・`tools\` も対象にすることで合意した（v05_round2）。正本は PC なので、`.meta`（GUID）を含めることを推奨する。PC ではフォルダをコピーできない（エクスプローラーはクリックだけ）。そのため、方法として「device_stage_files で 1 ファイルずつ退避するか、ユーザーに zip を頼み、件数と容量を確かめる」を書く。
- パッケージ: `Packages/manifest.json` の ugui の版を上げる（v0.5 は 1.0.0 → 2.0.0）。変えた manifest.json は sync の SCOPE に入っているので、コンテナに読み戻す。
- 設定の確認: Active Input Handling = Input Manager、グラフィックス API が DX11 のまま（v0.5 で記録した。Setup Project で設定しているか確認し、していなければ目で見る項目にする）。
- **出力先のフォルダ名を変えるなら**: `DeckStore.UserFileCandidates`（`Build_Unity6` を直書き。DeckStore.cs:71）・tools\*.bat・PlayerAutoTest・README・check_docs も直す。古い `Build_Unity6\UserDecks\` のユーザーデータを移す。下書きの §2「今のビルドを残す」と §4「フォルダ名を合わせる」が食い違わないよう、「最初の新しいビルドの前に、今のビルドを T4 の zip で `releases\` に残す」とする（M-1 で、知らないファイルは NG になる）。
- refs6: `UnityEngine.UI.dll` は ugui パッケージなので、エディタの `Managed\` ではなく、プロジェクトの `Library\ScriptAssemblies\` から取る。下書きの記述を直す。
- 出力の中身が変わったら（新しい DLL やフォルダ）、ReleaseRules のホワイトリストとテストを直す項目を §6 に足す。
- 新しい版に既知の脆弱性が無いこと（リリースノートやセキュリティの告知）を §1 で確かめる。
- §7: README_PLAYER の動作環境と、DEVELOPMENT §7 の落とし穴（インストール先のパスの日本語によるフォントのエラー）が新しい版でも出るかを確かめる。
- 下書きの §1（3 人のレビュー）・§5（baseline の一致）・§6（Mono との照合、ビルドサイズ）・§8（戻すときは CVE の修正が入った版）は v0.5 の実績と合っている。

### R-7 new_screen.md（下書き）の過不足
- 参照しているもの（`ReturnTo`・`ModalStack.Attach`・`UIFactory.ColorChip`・`Palette.Of`・`IsDirty`/`wantsToQuit`・CanvasScaler 1920×1080・SPEC §14 の画面一覧）は実在を確認した。
- 既存のコードには、文字の最小サイズの規則より小さいものがある（DeckEditScreen の `resizeTextMinSize = 16`・`17`）。規則を書くなら、既存の例外として注記するか、直す対象として HANDOFF に載せる。実例として読んだ人が真似をしないように。
- ウィンドウはサイズを変えられる（`resizableWindow = true`）。16:10 など別の縦横比での重なりは v0.6 から見送っている。そのため「1600×900 以外は未確認」と明記するか、確かめる項目を足す。
- ESC と IME: 入力中の ESC には 1 フレームの猶予がある（DEVELOPMENT §7）。入力欄を持つ画面では、これを守ることを §2 に足す。
- スクショ番号の重なりの確認（R-4）。
- §5: プレイヤーの操作が変わるなら `docs/README_PLAYER.txt` の操作の欄も直す。

### R-8 資料の更新範囲（§8 に足す）
- DEVELOPMENT.md: §2 のフォルダの地図（`releases\`、`docs\cards.csv`、`docs\README_PLAYER.txt`）、§1.2 の主要クラス（ReleaseRules・CardCatalog・SeedMode）、§4 の確認の手段（T1、T4、`--catalog`、`--per-pair-seed`）、§3 の定型作業に new_screen.md と version_upgrade.md。§3 の「手順の表」は今の DEVELOPMENT には無い（§3 の「定型作業」の行か §4 の表のこと）ので、どこに足すかを書く。冒頭の「対象版: v1.2.0（開発版 v0.7）」が古い。
- release.md: §5 の書き換えに加えて、§4 のクレジットの注記と §6 の sha256sum の手作業（T4 の自動化に置き換える）、§7 に manifest の保存を書く。
- README.md（開発者向け）: 「デッキを 4 種から選ぶ」（今は 14 種と準備画面）が古い。配布物は `releases\` の zip で、プレイヤー向けの説明は README_PLAYER であることを足す。
- HANDOFF.md: 「現在の状態」が v1.2.0（v0.7a）のまま（3b に v0.8 完了の記載はある）。v0.7b の最後に整理する。

---

## [任意]
- O-1 `releases\` に zip が増え続ける（1 個あたり圧縮後で数十 MB）。50GB のルールのため、T4 のダイアログに `releases\` の合計サイズを出す。
- O-2 manifest の合計サイズが前回の zip から大きく変わったら（例: ±20%）注意を出す。
- O-3 README_PLAYER に、ゲームの内容の 1 行（プリセット 14 種と CPU、マイデッキ）と「遊び方の詳しい説明はゲーム内」を残し、全体を 1 画面に収める。今の長さ（約 60 行）は許容できる。
- O-4 AutoTest のコードはプレイヤーのビルドに入っている。§5 でビルドが変わるのに GameVersion は 1.3.1 のまま。このため「同じ版で中身の違うビルド」ができることを CHANGELOG に一言書く（M-3 の build_info の時刻で区別できる）。

---

## 下書き 3 点のまとめ
| 資料 | 判定 | 主な指摘 |
|---|---|---|
| `checklists/new_screen.md` | 小さな修正で可 | R-7（既存の最小サイズの例外、縦横比、IME と ESC、スクショ番号の重なり、README_PLAYER） |
| `checklists/version_upgrade.md` | 条件付き | M-8（インストールはフォルダの外なのでユーザーの選択と許可）、R-6（Scenes と .meta のバックアップと方法、ugui、DX11 と Input、出力先の名前の直書き、UI.dll の取り元、ホワイトリスト） |
| `README_PLAYER.txt` | 条件付き | M-9（zip から直接起動しない、AppData の正しいパス、山札切れと速攻の記述）、R-5（SmartScreen、終わり方、引き継ぎの注意、ログの場所、CRLF） |
