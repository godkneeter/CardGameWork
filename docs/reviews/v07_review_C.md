# v0.7 レビュー C（QA・ドキュメント・運用）

対象: docs/PROPOSAL_v0.7.md
参照: HANDOFF.md、SPEC.md §16/§18/§22/§23、README.md、docs/CREDITS.md/.txt、docs/licenses/、art_manifest.tsv、Assets/Resources/Credits.txt、
Editor/BuildTools.cs（CopyCredits）、View/Bootstrap.cs（AutoTestRunner）、tools/*.bat、docs/reviews/ のファイル名
凡例: [必須] = 直さないと実装に進めない／[推奨] = 今回やるべき／[任意] = 余裕があれば

## 0. 現状の確認（根拠）
- CREDITS: docs/CREDITS.md、docs/CREDITS.txt、Resources/Credits.txt の 3 つは今は同じ内容。アイコンは 59 行で、art_manifest の 59 行・CardArt の png 59 枚と一致している。
- licenses/CC-BY-3.0.txt は URL と要約だけの 7 行。CC BY 3.0 §4(a) は URI を示せばよいので足りる。OFL.txt は全文（94 行）。
- 資料はすでに古くなっている。README は「単体テスト 54 件・6400 戦」「SPEC は v0.2 + §19」のまま。HANDOFF §2 は「48 件・Build\・2022.3」のままで、節の並びも 7→5→6→8 と崩れている。
  → C1〜C5 は作って終わりにせず、§4 の「古さを機械で見つける仕組み」とセットにすること。
- レビューのファイル名がそろっていない（round1_C_qa / v03_round1_C / v04_review_C / v06_round2_C / v06_round2）。

## 1. T5 プロジェクト検証の検証項目
- **[必須] V-1「エンジンの版が GameVersion と一致」の意味がはっきりしない。** 次の 2 つに分けて書くこと。
  (a) CREDITS の「エンジン: … (6000.3.29f1)」が ProjectSettings/ProjectVersion.txt と一致する。
  (b) GameVersion.Number が PlayerSettings.bundleVersion と CHANGELOG の最新の見出しに一致する。
  ゲームの版とエンジンの版を比べる項目ではないはず。
- **[必須] V-2「CREDITS 3 か所」がどのファイルかを書く:** docs/CREDITS.txt（正本）、docs/CREDITS.md、Assets/Resources/Credits.txt。
  比べる前に改行（CRLF/LF）と BOM をそろえること。手作業での同期をやめ、正本から 2 つを生成する方式にしてもよい（その場合は生成した 2 つを検証する）。
- **[必須] V-3 ライセンス表記の項目を追加する。** どれもエラーとして扱う。
  - art_manifest の各行について、CREDITS に「作者 / アイコン名 / URL」の行がある（逆向きも確かめる）。
  - 冒頭の「Icons made by …」に、manifest の作者の集合がすべて入っている。
  - CC BY 3.0 の 3 点（ライセンス名と URL、改変したことの明記、作者は推奨・承認していないことの注記）が CREDITS にある。
  - docs/licenses/OFL.txt と CC-BY-3.0.txt があり、空でない。OFL.txt に「Copyright 2016 The M+ Project Authors」がある。
- **[必須] V-4 フォントの項目を追加する:** Resources/Fonts/MPLUS1p-Bold.ttf がある。
  今は M PLUS 1p が読めないと OS のフォントに切り替わり、警告が出るだけ（SPEC §14）なので、配布物が別のフォントになっていても気づけない。
- [推奨] V-5 T5 のメッセージの先頭に `[EnergyCharge]` を付ける。build.bat の findstr はこの文字列を含む行を build_errors.txt に抜き出すので、バッチビルドで止まった理由がそこに残る。
- [推奨] V-6 検証の判定部分は noEngineReferences のアセンブリ（Sim か Core.Validation）に置き、ファイルの一覧などを引数で受け取る形にする。
  そうすれば dotnet で「絵が 1 枚ない」「CREDITS の 1 行が違う」「作者が足りない」を単体テストにできる。実際のアセットを消す T5 のテストは 1 回の確認だけで済む。
- [推奨] V-7 docs/cards.csv（T1）は生成物なので、1 行目に生成日時と GameVersion を書く。T5 で「カード一覧と cards.csv が違う」を警告にする。
  生成物を docs に置くなら、古いまま残っていることを見つける手段が必要。
- [任意] V-8 未使用の絵は警告のままでよい。manifest にあって png がない行は、エラーにする。

## 2. T3 ビルド版の自動テスト（合否基準）
- **[必須] P-1 合否を「次の項目がすべて成り立つ」と定義する。**
  1. プロセスの終了コードが 0
  2. autotest_exitcode.txt が 0
  3. report に `errors=0` がある
  4. report に `WATCHDOG` も `FAIL` もない
  5. report に `fallback=False`（フォント）がある
  6. 期待するスクショが全部あり、どれも 0 バイトでない（title、game0_0〜、10_〜14_、game_mydeck_end など。一覧は AutoTest のコードから出力する）
  7. player.log に `Exception` も `FONT_FALLBACK` もない
- **[必須] P-2 前回の結果が残っていると、誤って合格になる。** 起動する前に shotdir の *.png・report・exitcode を消す（run_autotest.bat と同じ処理）。
  さらに、report の開始時刻が起動した時刻より後であることを確かめる。
- **[必須] P-3 `-shotdir logs/autotest_player` は相対パス。** プレイヤーの作業フォルダ次第で、別の場所に書かれる。
  D:\CardGameWork\logs\autotest_player の絶対パスにするか、ProcessStartInfo.WorkingDirectory を決めて書く。
  起動引数は run_autotest.bat と同じ（`-games 2 -screen-width 1600 -screen-height 900 -screen-fullscreen 0`）にして、スクショを前回と比べられるようにする。
- **[必須] P-4 結果をファイルにも出す**（logs/player_autotest_summary.txt に、合否・各項目・所要時間・exe の更新日時を書く）。
  Claude はダイアログを読むのにスクショを使うしかないが、ファイルなら device_stage_files で確実に読める。
  20 分のタイムアウトやキャンセルのときは、プロセスを Kill して「TIMEOUT」「CANCELLED」と書く。
- [推奨] P-5 スクショは人（または Claude）が目でも確かめる。チェックリストに見る観点を書く: 日本語の豆腐（□）がない、タイトルの版の表記、クレジット画面、デッキ編集の 10_〜14_。
  AutoTest にクレジット画面のスクショがなければ追加する。
- [推奨] P-6 Unity 6 は差分ビルドなので、exe の日時は変わらない（HANDOFF §4）。summary には EnergyChargeDuel_Data の更新日時を書く。

## 3. T2 バランスシミュレーション・Sim の移設（合否基準）
- **[必須] S-1「結果が変わらない」の比べ方を決める。** 移す前に v0.6 のコードで、seed を固定した結果を dotnet/baseline_v06.csv に保存する。
  移した後の出力と CSV が 1 行も違わないことを、合格の条件にする（勝率がだいたい合っている、ではない）。
- **[必須] S-2「T2 と dotnet で同じ seed なら一致」も同じ基準にし、比べる対象を書く:** 試合ごとの勝者と手番数。
  Mono と .NET で、Dictionary の列挙順・string.GetHashCode・浮動小数点がずれる可能性がある。一致しなかったときに直すのか、違いを記録して認めるのかを先に決めておく。
- [推奨] S-3 結果の画面と md に判定の行を出す:
  - 例外 0、上限到達 0
  - プリセットの総合勝率が 35〜65%（HANDOFF §2 の基準）
  - 先攻勝率（目安を書く）
  外れたときは NG を表示する。前回との差分は設定（デッキ・試合数・seed）が同じときだけ出し、違うときは「比較不可」と出す。
- [推奨] S-4 マイデッキは読むだけにする（UserDecks を書き換えない）。T2 を実行した後に decks.txt の sha256 が変わっていないことを、テストに加える。

## 4. T4 配布物
- **[必須] R-1 「除外リスト」ではなく「入れるものリスト」で作る。**
  - 入れる: exe、EnergyChargeDuel_Data\、UnityPlayer.dll、MonoBleedingEdge\、CREDITS.txt、licenses\OFL.txt、licenses\CC-BY-3.0.txt、README_PLAYER.txt
  - 入れない（入っていたらエラーで止める）: UserDecks\、decks.*（bak・broken-*）、logs\、autotest*\、*.pdb、*_DoNotShip\、*.log
  Build_Unity6 には、マイデッキやテストの残りが入りうる。除外リストに書き忘れると、ユーザーのデータが配布物に入ってしまう。
- **[必須] R-2 CC BY 3.0 と OFL の表記義務を、配布物で確かめる。**
  - zip の直下に CREDITS.txt と licenses\ が 2 つともあり、それぞれ docs の正本と同じ sha256 である（manifest で照合する）。
  - ゲーム内のクレジット画面からも見られること（SPEC §18）。
- **[必須] R-3 T4 のテストを強める。** zip を一時フォルダに展開し、そこで exe を `-autotest` で起動して、P-1 の基準で合格すること。
  展開した中の README_PLAYER の版、タイトルの版、zip 名の版が一致すること。
- [推奨] R-4 README_PLAYER.txt に書くこと: 遊び方、マイデッキの保存先と更新時の引き継ぎ方（UserDecks を配布物に入れないので、旧版の UserDecks\ をコピーするよう案内する）、クレジットとライセンスの場所、問い合わせ先がないこと。
- [推奨] R-5 checklists/release.md の手順をこの順番に固定する: T5 → Build → T3 → T4 → 展開して起動。T3 に合格していない Build は、パッケージにできないようにする（summary の時刻と Data の日時で確かめる）。
- [任意] R-6 GameVersion とレビューの版（v0.7 など）の関係を、CHANGELOG の冒頭で決める（例: 仕様の版 v0.7 = GameVersion 0.7.0）。

## 5. D1・D2 は v0.6 の転送事故を防げるか
結論: 今の案では「事故の後に見つける」ことしかできず、条件しだいで見逃す。次の修正があれば、防げる。
- **[必須] X-1 期待値を D1 が出す manifest（パス・sha256・サイズ）にする。** D2 はコンテナの「今の」ファイルとではなく、この manifest と照合する。
  転送の後にコンテナ側を直すと、どちらが正しいのかわからなくなるため。
- **[必須] X-2 台帳（sync_ledger.json）は、D2 がすべて一致した後にだけ更新する。** D1 の時点で更新すると、失敗した転送も「転送済み」になり、二度と転送の対象にならない。
- **[必須] X-3 D2 が誤って合格を出さないようにする。**
  - 読み戻す前に uploads の該当フォルダを消す。
  - 読み戻したファイルの mtimeMs が転送した時刻より後であることを確かめる。
  - manifest にあるのに読み戻せなかったファイルは NG にする。
  - NG が 1 件でもあれば、終了コードを 0 以外にする。
  - バイト単位で比べる（.bat は CP932・CRLF なので、改行や文字コードを揃えてから比べてはいけない）。
- **[必須] X-4 そもそも古い版を送らないようにする。** D1 が outputs にコピーした後、outputs 側の sha256 を計算し直して manifest と一致することを確かめる。そのうえで数秒待ってから commit する。
  手順は「cp → 照合 → 待つ → commit → 読み戻す → D2」にし、DEVELOPMENT.md とスキルに書く。
- [推奨] X-5 PC 側の変更を上書きしないよう、台帳に PC の mtimeMs を持ち、commit の JSON に expectedMtimeMs として入れる（Unity が .meta や ProjectSettings を書き換えるため）。
  ほかにも次の対応がいる:
  - 削除や名前の変更は commit ではできないので、一覧にして手作業に回す。
  - 50 ファイルを超えるときは分けて転送する。
- [推奨] X-6 新しい会話ではコンテナが空なので、台帳の基準は PC 側から作り直す手順を書く（PC の正本を読み戻し、ハッシュで台帳を作る）。
- **[必須] X-7 §4 のテストに D1〜D3 がない。** 次を追加する:
  - わざと古い内容を commit して D2 が NG になる。
  - 1 ファイルを読み戻さないと NG になる。
  - NG のとき台帳が更新されない。
  - check_all.sh で、1 つの段階を失敗させると NG が出て、終了コードが 0 以外になる。

## 6. 資料の構成と、古くしない管理
- **[必須] M-1 情報ごとに正本を 1 つに決め、ほかの資料はリンクだけにする。**
  - ルール: SPEC
  - 変更の経緯: CHANGELOG（SPEC §19〜23 は CHANGELOG へのリンクにするか、そのまま残すかを決める）
  - 手順: DEVELOPMENT とチェックリスト
  - 現状: HANDOFF
  - カード一覧: cards.csv（生成物）
  テスト件数・戦数・パスなどの数値を複数の資料に手で書かない（今の README と HANDOFF が古くなった原因）。
- **[必須] M-2 HANDOFF を整理しても、ユーザーの依頼（§1）は先頭に残す:** 50GB の上限、作業前の 3 者以上のレビュー、レビューの記録を見えるようにする、95% で中断して引継ぎを書く。
  環境情報（§4）と再開手順（§6）も残す。経緯を CHANGELOG に移すとき、この 3 つが一緒に消えないようにする。
- **[必須] M-3 古さを見つける仕組みを check_all.sh（D3）に入れる。** どれも警告として出す。
  1. DEVELOPMENT・README・チェックリストに出てくるパスとファイル名が、実際にある。
  2. 資料に書いた `EnergyCharge/…` のメニュー名が、Editor のコードの MenuItem にある。
  3. 各資料の冒頭の「対象版: vX.Y」が GameVersion より古くない。
  4. CHANGELOG に今の GameVersion の節がある。
  5. README と DEVELOPMENT にテスト件数の数字が直接書かれていない（M-1）。
- **[必須] M-4 いつ、誰が更新するかを決める。**
  - 各版の完了条件（Definition of Done）に「CHANGELOG・HANDOFF・DEVELOPMENT の更新」「check_all が OK」を入れる。更新するのは実装担当（メイン）。
  - レビュアー C はコードレビューのとき、release.md と資料の差分を確かめる。
  - HANDOFF の「現在の状態」は作業の区切りごとに更新し、95% のときは必ず更新する。
- [推奨] M-5 REVIEW_TEMPLATE で次をそろえる:
  - 重要度: [必須]/[推奨]/[任意]
  - 判定: 承認／条件付き承認／差し戻し
  - 冒頭の「対象・参照」
  - 行数の上限
  - ファイル名の規則: `vXY_review_{A..D}.md`、`vXY_round2_{A..D}.md`、`vXY_round2.md`（まとめ）、`vXY_code_{B,C}.md`
  review_prompts.md には、観点・出力先・行数・「ソースは変更しない」を差し込む欄を作る。
- [推奨] M-6 チェックリストに入れる項目:
  - add_card.md: 絵の取得 → manifest → CREDITS の生成 → T5 → T1 の CSV → T2
  - version_upgrade.md: backup → ProjectVersion → CREDITS のエンジン表記 → T5（V-1(a)）→ T3
  - new_screen.md: AutoTest のスクショの追加、最小文字サイズ（v06_review_C の L-3/L-4）
- [任意] M-7 スキル（§2.4）の本文は DEVELOPMENT.md とチェックリストを参照する形にし、手順を二重に書かない。

## 判定
**条件付き承認。** [必須] の項目（V-1〜4、P-1〜4、S-1〜2、R-1〜3、X-1〜4・X-7、M-1〜4）を案に反映すれば、実装に進んでよい。
特に D1・D2 は、X-1〜X-4 がないと v0.6 の事故（古い版の転送）の再発を防げない。
