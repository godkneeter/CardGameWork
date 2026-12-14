# レビュー B（Unity・C#・開発環境）— Codex 体制の新規資料

- 日付: 2026-12-07 ／ レビュアー B ／ 対象: AGENTS.md、docs/AI_WORKFLOW.md、docs/codex/TASKS.md、docs/codex/tasks/MC-001.md・MC-002.md、docs/templates/CODEX_TASK_TEMPLATE.md、docs/HANDOFF.md §6-4・6-5
- **判定: 条件付きで可**（[必須] 7 件を直せば Codex に渡してよい）
- 確かめたこと（コンテナ、作業コピーは変更せず /tmp で実施）: MC-002 の想定どおりの SDK 形式 csproj（net8.0・LangVersion 9.0・NoWarn CS1701;CS0168;CS0219、Core/AI/Sim を Compile Include）で **エラー 0・警告 0**、Core・AI・Sim は 1 つの exe にまとめてコンパイルできる。単体テスト **passed 160, failed 0**、V06/V08 SIM・DECK SIM・CRITERIA94 PASS（約 69 秒）。**ただし baseline の照合は 2 本とも FAIL**（下の B-1）。baseline_v06 の random 以外は 9200 行・v08 は 34600 行で資料と一致。tools/build.bat は CP932・CRLF。

## [必須]
- **B-1** MC-002.md 24・28 行／dotnet/Tests/Program.cs 91〜93 行: baseline の既定パスは `AppContext.BaseDirectory` の 1 つ上（build_tests.sh では dotnet/out → dotnet/）。csproj の出力先 `dotnet/Tests/bin/Release/net8.0/` だと `bin/Release/baseline_v06.csv が無い` で **BASELINE V06/V08 FAIL**（実測）。`--root` では直らない。check_win.ps1 で `--baseline dotnet/baseline_v06.csv --baseline08 dotnet/baseline_v08.csv` を必ず渡す、と要件に書く（Program.cs は変えない方針と両立）。あわせて 24 行の「`-- --root .` で 160 件合格」は、引数なしだと v06/v08 のシミュレーションと照合まで走り終了コード 1 になる。段 2 と段 3 は同じ 1 回の実行（単体テストだけ回す引数は無い）だと明記し、引数は check_all.sh 55 行と同じ `400 --root <ROOT> --csv <tmp> --csv08 <tmp>`＋上の 2 つにする。
- **B-2** TASKS.md 10 行・MC-002.md 23 行: 確認が `dotnet --list-sdks` の 8.x 以上だけ。SDK 9/10 しか無いと net8.0 の exe は **ランタイム 8 が無くて起動しない**。`dotnet --list-runtimes` に Microsoft.NETCore.App 8.x があること、を前提にするか、csproj に `<RollForward>Major</RollForward>` を入れる（浮動小数点の結果が変わらないかは baseline 照合で確かめられる）。
- **B-3** MC-001.md 23〜47 行: `.gitignore` に `__pycache__/`・`*.pyc` が無い。作業コピーに `tools/dev/__pycache__/` があり、PC にもあれば最初のコミットに入る。`dotnet/Tests/bin/`・`dotnet/Tests/obj/` も MC-002 で足すのではなく **MC-001 で最初から入れる**（MC-002.md 32 行は削る）。
- **B-4** AGENTS.md 23〜30 行: **.meta の決まりが無い**。Codex が Unity の外で新しい .cs・フォルダを作ると .meta が無く、Unity を開いた時に乱数の GUID で作られて `git status` が汚れ、ブランチごとに GUID が食い違う。「新規ファイル・フォルダは Unity で 1 度開いて作られた .meta を一緒にコミットする」「移動・改名・削除は .meta も一緒に」「.meta を手で作り直さない・消さない」「asmdef・ProjectSettings・Packages/manifest.json は指示書に書いてあるときだけ変える」を足す。合わせて「ブランチの切り替えは Unity エディターを閉じてから」（開いたまま切り替えると再インポートと .meta の再生成が起きる）。※作業コピーには .meta が 0 個（Claude の転送物にも .meta が付かない点に注意）。
- **B-5** AI_WORKFLOW.md 50〜54 行: Claude の転送は **その時 PC で checkout されているブランチの作業ツリー** に書き込まれる。Codex の作業中に Claude が資料を転送すると feature ブランチに混ざる／未コミットの変更として残る。決めること: (1) Claude が転送する前に PC で `git status`・`git branch --show-current` を確かめ、main で clean のときだけ書く、(2) Claude が書いた資料を **だれがコミットするか**（例: ユーザーか Codex が `docs: …` で main に）、(3) Codex の作業中は Claude は転送しない。
- **B-6** MC-002.md 19・31 行: Windows PowerShell 5.1（`powershell`）は **BOM なしの UTF-8 の .ps1 を CP932 として読む**ため、`CHECK_WIN NG（n 段）` などの日本語の文字列が化けるか構文エラーになる。「check_win.ps1 は UTF-8（BOM 付き）で保存」または「スクリプトの中は ASCII だけ」と指定し、出力の文字化け対策（`[Console]::OutputEncoding = [Text.Encoding]::UTF8`）も書く。`.gitattributes` が `* -text` なので保存したバイトのままコミットされる。
- **B-7** MC-002.md 28 行: 段 3 の「check_all.sh の 4・4b・5a・5b と同じ判定」は、Tests.dll の出力の `BASELINE V06 PASS` だけでなく、check_all.sh 83〜89 行の **CSV を直接バイト比較する部分（v06 は `random,` で始まる行を除く）** も含む、と明記する。PowerShell で `Get-Content`/`Set-Content` を使うと改行と BOM が変わるので、`[IO.File]::ReadAllBytes` での比較を指定する（cards.csv は BOM 付き・CRLF、CardCatalog.cs 49〜56 行）。

## [推奨]
- **B-8** MC-002.md 28〜30 行: check_all の段 1（netstandard2.1 だけでのコンパイル）が範囲外になっている。net8.0 でしかコンパイルしないと、Codex が netstandard2.1 に無い API を Core で使っても PC のテストは通る（Unity を開くまで分からない）。`netstandard2.1` の library を作る 2 つ目の csproj（Core→AI→Sim、LangVersion 9.0）を `dotnet build` する段を足す。
- **B-9** MC-002.md 18 行: csproj の設定を固定する: `ImplicitUsings`=disable、`Nullable`=disable、`NoWarn` は `$(NoWarn);CS1701;CS0168;CS0219`、`WarningLevel`・`AnalysisLevel` を固定（SDK の更新で警告が増えて「警告 0」が崩れないように）、`Compile Include` の区切りは `\`、`EnableDefaultCompileItems` は既定のままで良い（bin/obj は除外される）。
- **B-10** MC-002.md 23 行: `dotnet build` の restore と初回実行は `%USERPROFILE%\.nuget`・`%USERPROFILE%\.dotnet` に書く（作業フォルダの外。AI_WORKFLOW §7-11）。許可済みとして扱うか、`NUGET_PACKAGES`・`DOTNET_CLI_HOME` を `D:\CardGameWork\` の下にして gitignore するかを決めて書く。パッケージ参照は無いので通常はネット接続は不要（コンテナではソースを空にして復元できた）。
- **B-11** MC-002.md 28 行: check_all の段 3 に含まれる `gen_credits.py --check`・`test_sync.sh`（Python・bash）を対象外と明記する（PC に Python が無い可能性）。
- **B-12** MC-001.md 66 行: `git ls-files | find /c /v ""` は Windows PowerShell 5.1 では空文字の引数が落ちて失敗する。`(git ls-files).Count` にする。「管理外が入っていない」の確認に `git ls-files -ci --exclude-standard` が空、を足す。
- **B-13** MC-001.md 38 行: `/logs/` を丸ごと外すと、HANDOFF.md 44 行の「バランスの正 `logs/balance_v08/r2_final/`」が履歴に残らない。`/logs/*` と `!/logs/balance_v08/` にするか、外すことをユーザーに確認する。
- **B-14** MC-001.md 49・74 行: `backup/`・`dev_tests/`（と、PC にあれば `dotnet_reviewA/`）は `git add -A` で黙って入る。「質問」ではなく、コミット前にサイズを出して止まるか、既定で gitignore するかを決めておく。
- **B-15** MC-001.md 24〜33 行: Unity 標準の除外を足す: `*.slnx`・`*.user`・`*.suo`・`*.userprefs`・`*.pidb`・`*.pdb`・`*.mdb`・`.idea/`・`.vscode/`・`sysinfo.txt`・`/EnergyChargeDuel/[Bb]uild*/`・`MemoryCaptures/`・`Recordings/`。`.vsconfig` は入れる（除外しない）。
- **B-16** MC-001.md 48・68 行: `git init -b main` は Git 2.28 以上が要る（前提の確認に版を書く）。68 行の開き直しで Unity が `ProjectSettings/*`・`Packages/packages-lock.json` などを書き換えるのは普通に起こる。「clean が条件」ではなく「変わったファイルはコミットせず一覧を報告、Claude の確認後に別コミット」と書く（60 行の clean は開き直す前の条件にする）。
- **B-17** AGENTS.md 33〜34 行: Codex はエディターのメニューを実行できない（エディターは PC の GUI。ひな形 36 行は「ユーザーか Claude」で正しい）。AGENTS も「Codex は実行しない。必要な確認を報告に書く」に揃える。33 行の「それまではコンパイルの確認だけ」は手段が無いので「Unity で Claude かユーザーが確認」に。
- **B-18** HANDOFF.md 61 行: 「このクラウドのセッションから使うにはデスクトップアプリにローカル MCP として登録」は未確認（デスクトップアプリに登録したローカル MCP がクラウドのセッションから呼べるかは分からない）。【要確認】と書き、確実なのは「Codex（PC）から使う」「Claude は今のコンピューター操作のまま」と分ける。
- **B-19** HANDOFF.md 59〜60 行: A は「パッケージ `com.unity.ai.assistant`・Unity 6.0 以上・プロジェクトを Unity Cloud に接続・Unity AI ベータの試用か契約・relay が `~/.unity/relay/` に入る・エディター起動中のみ」と具体化（2026-05-11 の Unity 公式ブログ。オープンベータの開始日はそのブログには書かれていない）。B は「Package Manager の git URL での追加には **PC の Git が PATH に必要**（MC-001 が先）」「`#main` でなく版のタグで固定（例 `#v10.0.0`）」「Unity 2021.3〜6.x 対応」を足す。どちらも `Packages/manifest.json` が変わるので、導入は feature ブランチで行う。
- **B-20** AI_WORKFLOW.md 54 行: 「`git diff` の出力ファイル」の作り方を決める（例: `git diff main...feature/<ID> > docs/codex/reports/<ID>.diff`。`* -text` なので CP932 の差分は化けるが、バイトはそのまま）。outputs を経由した png/svg には C2PA が付き（HANDOFF 44 行）Git 上は変更になるので、Claude は画像を不要に転送しない、を足す。

## [任意]
- **B-21** MC-001.md 48 行: `* -text` と `core.autocrlf false` は正しい（改行・文字コードを一切変換しない。`git check-attr -a tools/build.bat` の結果は `tools/build.bat: text: unset`）。シーン・プレハブが無いので UnityYAMLMerge の設定は今は不要。日本語のパスに備えて `core.quotepath false`、D: の所有者の違いで「dubious ownership」が出たら `safe.directory` を報告、を書いておくと親切。
- **B-22** MC-001.md 50 行: 日本語のコミット文は `git commit -F <UTF-8 のファイル>` にすると PowerShell の文字コードの影響を受けない。作者が未設定ならコミット自体が失敗する（「報告して止まる」で良い）。
- **B-23** CODEX_TASK_TEMPLATE.md 15〜18・34〜37 行: 対象ファイルの表に「.meta の有無」の列か注記、テスト方法を「Codex が実行（check_win.ps1 など）」と「ユーザー/Claude が実行（Unity）」に分ける、コマンドは PowerShell 前提で書く、を足す。
- **B-24** AGENTS.md 18 行・TASKS.md: asmdef の名前・参照・noEngineReferences は実物と一致（Core←AI←Sim、View は Core・AI・UnityEngine.UI）。問題なし。
