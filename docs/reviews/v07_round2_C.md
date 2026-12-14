# v0.7 Round2 — C（QA・ドキュメント・運用）から A・B への意見
対象: v07_review_A.md、v07_review_B.md（自分: v07_review_C.md）。各指摘に 同意／反対（理由）／補足 を付ける。
## 1. A のスコープ削減案（QA の観点で受け入れられるか）
- **T1 のウィンドウを後回しにする: 同意。** 漏れを見つけるのは T5 で、T1 は表示するだけなので、QA 上の損失はない。条件は 2 つ。CSV の書き出しを T5 のメニューに残すこと。cards.csv に生成日時と GameVersion を入れること（C V-7）。
- **T4 を後回しにする: 条件付きで同意。** 配布の実績がない以上、zip は急がなくてよい。
  ただ、zip がなくても人の手で配ることはありえる。そのとき Build_Unity6\UserDecks\ や logs が入る危険は残る。
  そこで今回、checklists/release.md に「入れるものリスト」を手作業の確認項目として書く（C R-1 の内容を移す）。CREDITS.txt と licenses\ がビルドの出力に入っていることは、BuildTools.CopyCredits が確かめているので、それで足りる。
  zip の自動化と、展開して起動するテスト（C R-3）は v0.7b に回してよい。
- **T3 を「できれば」にする: 反対。** ビルド版の AutoTest は v0.5 から「任意の残作業」のまま、一度も実行されていない（HANDOFF §9）。
  ビルド版でしか確かめられないことが 3 つある。CREDITS と licenses のコピー、M PLUS 1p が読めずに別のフォントになっていないか、実行ファイルを基準にした UserDecks の保存先。
  ユーザーに bat の実行を頼む方式は、実際に回っていない。最小の形（ビルド → 起動 → 待つ → 結果ファイル）は、必須にする。
- **D1 を後回しにする: 反対。** D2 は D1 が作る manifest（期待するハッシュ）と照合する（C X-1、B §7 も同じ前提）。D1 がなければ、D2 は何と比べるのかが決まらない。
  後回しにしてよいのは台帳による差分の検出だけで、manifest の生成と「cp した後の照合」は v0.7a に入れる。
- **new_screen.md、version_upgrade.md、スキル化を後回しにする: 同意。**
- A 必須-1（W8 と add_effect.md）: 同意。補足: 効果文に英語名が出ていないかを正規表現で見つけるより、全 EffectKind について Describe の結果が `Kind.ToString()` と同じでないことを確かめる方が確実。dotnet の単体テストにも入れる。
- A 必須-2（D4 で絵と CREDITS を生成）: 同意。C V-2 の「正本から生成」と同じ考え。
  補足: D4 のテストは「今の CREDITS 3 つとバイト単位で一致」を合格条件にする（A 推奨-7 は見た目が同じことしか見ていない）。生成した結果は T5 で照合する。
- A 必須-3（T2 の再現情報・誤差・目標帯・終了理由・先後）: 同意。C S-3 を含む。A 推奨-5（カード単位の統計）も、今回入れることに賛成する。
- A 必須-4・必須-5（資料の役割、SPEC を現状に直す、チェックリストの書式）: 同意。C M-1・M-2・M-5 と同じ。
  補足: 古くなったことを見つける仕組み（C M-3、check_all.sh の docs の段）がないと、同じことがまた起きる。SPEC §0 と README の件数が、すでにその例になっている。

## 2. B の T3 の実装方式（テストの確実さが保てるか）
結論: **保てる。ただし次の 4 点を加えることを条件とする。**
- ポーリングと Progress API: 同意。進捗バーを出し続けると、20 分間エディタが使えなくなる。Claude は画面を操作して確かめるので、モーダルを出さない方式が合っている。
  補足: キャンセルしたときもタイムアウトのときも、結果は NG とし、「CANCELLED」「TIMEOUT」を結果ファイルに書く（C P-4）。
- LockReloadAssemblies: 同意。補足が 2 つある。
  - Unlock は finally で必ず呼ぶ。
  - SessionState の pid から取り直すときは、PID が別のプロセスに再利用されている場合を除くため、プロセス名と起動時刻を SessionState の値と照合する。取り直した結果が別のプロセスなら、ファイルで判定する方に切り替える。
- タイムアウト 25 分（ウォッチドッグの 20 分より長い）: 同意。どちらが先に止めるかが決まり、終了コード 2 を受け取れる。
- 合否の判定: B の「ExitCode とファイルが食い違ったらファイルを優先する」に同意。ただ、それだけでは足りない。
  - **条件 a:** 合否は C P-1 の 7 項目すべてで決める。errors=0 の行がない、フォントの fallback=True、スクショが足りない、のどれでも NG にする。
  - **条件 b:** B は前回の exitcode と png を消すとしているが、autotest_report.txt と player.log も消す。さらに、report の開始時刻が起動した時刻より後であることを確かめる。
  - **条件 c:** 結果は logs/player_autotest_summary.txt にも書く。Claude は device_stage_files でこれを読んで確かめる。
  - **条件 d:** SaveCurrentModifiedScenesIfUserWantsTo はモーダルのダイアログを出すので、Claude が画面を操作している最中に止まる可能性がある。変更がないときは何も出ないことを確かめ、DEVELOPMENT.md の落とし穴に書く。
- BuildWindowsCore を分ける: 同意。T5 が OnPreprocessBuild で走るので、T3 に T5 も含まれる。

## 3. B のその他の指摘
- §1 Sim の API と照合ごとの移設、build_tests.sh への追加、Sim の asmdef を Editor 専用にする: 同意。
- §1 seed の振り方は今のまま: 同意。補足: 「dotnet と一致」は同じデッキの集合で、移す前の結果 baseline_v06.csv と 1 行も違わないことを合格条件にする（C S-1・S-2）。
  B は Mono と .NET の Random が同じになる「見込み」と書いているが、一致しなかったときに直すのか認めるのかを先に決めておく。
- §4 ZipArchive を使う: 同意（v0.7b）。補足: 除外リストではなく、入れるものリストにする（C R-1）。
- §5 BuildFailedException: 同意。補足: ログの接頭辞は `[EnergyCharge][Validate]` にする。build.bat の findstr は `[EnergyCharge]` を含む行しか拾わないので、`[Validate]` だけでは build_errors.txt に残らない。
- §5 GameVersion を ProjectSetup で反映し、プレビルドでは照合だけ: 同意。C V-1(b) の照合先に CHANGELOG を加える。
- §6 netstandard2.1 でのコンパイルと init・record の禁止: 同意。
- §7 台帳は D2 で一致した後だけ更新する、読み直しは 1 回、expectedMtimeMs を使う: 同意（C X-2・X-5 と同じ）。
  補足: 読み直す前に uploads を消す。mtimeMs が転送より後かを確かめる。読み戻せなかったファイルは NG にする（C X-3）。
- §7 D1・D2 はコンテナだけで動かし、ステップは止めずに最後に exit 1: 同意。
- §8 CSV は BOM 付き、前回の結果は last.json に保存: 同意。

## 4. 実装前の必須条件（最終リスト）
1. T5: 版の照合を 2 つに分ける。CREDITS の正本を 1 つにして生成する（D4）。ライセンス表記とフォントを検証する。Describe の書き忘れを見つける。BuildFailedException で止め、ログに `[EnergyCharge]` を付ける。
2. T3 は必須（最小の形）: 非ブロッキングで待つ、25 分、絶対パス、bat と同じ引数。7 項目で判定し、古い結果を消して開始時刻を確かめ、summary ファイルを出し、キャンセルとタイムアウトは NG にする。
3. Sim: API を分け、照合ごと移す。baseline_v06.csv と完全に一致すること。T2 に再現情報・誤差・目標帯・終了理由・先後の勝率を出す。
4. D1（manifest と cp した後の照合）と D2: manifest と照合し、台帳は一致した後に更新する。誤って合格にならない対策（uploads を消す、mtime、読み戻せないものは NG、読み直しは 1 回）。D1・D2 のテストを §4 に加える。
5. D3: netstandard2.1 の段と docs の古さを見つける段を入れる。ステップの途中で止めず、最後に exit 1。
6. 資料: 役割を 1 つずつにし、数値を手で二重に書かない。SPEC を現状に直す。HANDOFF の先頭にユーザーの作業ルールを残す。更新する担当と時期（完了条件）を決める。add_effect.md と release.md（入れるものリスト）を作る。
7. 後回しにしてよい（v0.7b）: T1 のウィンドウ、T4 の zip 自動化、new_screen.md、version_upgrade.md、スキル化。

## 判定
**条件付き承認。** A のスコープ削減は、T3 と D1 を残すことを条件に受け入れる。B の T3 方式は、条件 a〜d を加えればテストの確実さを保てる。
