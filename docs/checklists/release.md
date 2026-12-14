# チェックリスト: 配布（リリース）

- **いつ使うか**: ユーザーに渡す版を作るとき（各版の作業の最後）。
- **完了条件**: 手順 1〜5 がすべて OK で、「入れるものリスト」の確認が済んでいる。T3 に合格していないビルドは配布しない。
- 順番は **T5 → Build → T3 → T4** に固定する。T4（`EnergyCharge/Package Release`）は、T3 の summary のビルド GUID が最新のビルドと一致しないと動かない。

## 1. 事前
- [ ] `bash tools/dev/check_all.sh` がすべて OK（終了コード 0）。
- [ ] `Core/GameVersion.cs` の `Number` を上げ、`docs/CHANGELOG.md` の先頭に `## v<Number> (v0.X)` の節がある。
- [ ] PC に転送済み（`docs/DEVELOPMENT.md` §5。`verify_sync.py` がすべて一致）。
- [ ] エディタで再コンパイル済み（`Assets > Refresh`。Console にエラーが無い）。

## 2. T5 プロジェクト検証
- [ ] `EnergyCharge/Validate Project` で `[EnergyCharge][Validate]` のエラー 0。
  - 完了条件: 絵・manifest・CREDITS 3 か所・エンジンの版・GameVersion と CHANGELOG・フォント・licenses・プリセット・効果文がすべて OK。警告（未使用の絵など）は内容を見て判断する。

## 3. Build
- [ ] `EnergyCharge/Build Windows`（または T3 の中で実行）。Console に `[EnergyCharge] Build result: Succeeded`。
  - 完了条件: `Build_Unity6/EnergyChargeDuel_Data` の更新日時が今回の時刻（差分ビルドなので exe の日時は変わらないことがある）。
  - 代わり: エディタを閉じて `tools/build.bat` → `logs/build_exitcode.txt` が 0。

## 4. T3 ビルド版の自動テスト
- [ ] `EnergyCharge/Build + Player AutoTest` を実行し、ダイアログが OK。結果は `logs/autotest_player/summary.txt`。
  - 合格条件（7 項目すべて）: 終了コード 0／`autotest_exitcode.txt` が 0／report の日時が開始より後／`errors=0`／`WATCHDOG` と `FAIL` が無い／`fallback=False`／スクショが全部あり、`logs/player.log` に `Exception:` で始まる行が無い。
- [ ] スクショを目で見た: 日本語の豆腐（□）が無い、タイトルの版の表記が GameVersion.Label、デッキ編集（10_〜14_）、クレジット画面の先頭と末尾（23_credits_top・24_credits_end。v0.7b）。

## 5. T4 配布パッケージ（v0.7b）
- [ ] `EnergyCharge/Package Release` を実行し、ダイアログが OK。
  - 前提（自動）: exe がある／Validate のエラー 0／`logs/last_build.txt` と `logs/autotest_player/summary.txt` のビルド GUID・版が一致し PASS／`Build_Unity6` の CREDITS.txt・licenses が docs の正本と同じ。
  - 選別（自動。規則は `Sim/Tools/ReleaseRules`）: 入れるもの = exe・`UnityCrashHandler64.exe`・直下の `*.dll`・`D3D12\`・`*_Data\`・`MonoBleedingEdge\`・`CREDITS.txt`・`licenses\`・`README_PLAYER.txt`。外すもの = `UserDecks*\`・`decks.*`・`settings.txt`・`logs\`・`autotest*\`・`*.log`・`*.pdb`・`*_DoNotShip\`・`*.tmp`。（主なもの。正は `ReleaseRules` の表）（主なもの。正は `ReleaseRules` の表）**どちらでもないファイルがあると止まる**（一覧が出るので、ReleaseRules を直すか、ビルドを見直す）。
  - 読み直しの検証（自動）: 必須のファイルが全部ある／外すものが無い／CREDITS・licenses が正本と同じ SHA-256／README_PLAYER に `{VERSION}` が残っていない。
- [ ] `releases\EnergyChargeDuel_v<版>_<日付>.zip` と `…_manifest.txt` ができた。manifest の外したファイルの一覧を目で見る。
- [ ] 初回や ReleaseRules を変えたとき: zip を `releases\_extract_test\` に展開して exe を起動し、タイトルの版・クレジット・README_PLAYER の版の行を確かめる。確かめたら展開先を消す。

## 6. ライセンス表記の確認
- [ ] **CC BY 3.0**（カード絵。game-icons.net）: `CREDITS.txt` に次の 4 つがある。
  - 作者（`Icons made by …` に art_manifest の作者がすべて）と、各アイコンの作者・アイコン名・URL
  - ライセンス名と URL（`https://creativecommons.org/licenses/by/3.0/`）
  - 改変したこと（変換・着色・リサイズ）
  - 作者は本作を推奨・承認していないこと
- [ ] **OFL 1.1**（フォント M PLUS 1p）: `CREDITS.txt` に `Copyright 2016 The M+ Project Authors.` とライセンス名、`licenses\OFL.txt` が全文で入っている。
- [ ] 配布物の `CREDITS.txt` と `licenses\*` が docs の正本と同じ（T4 が SHA-256 で自動確認する。manifest で確かめられる）。
- [ ] ゲーム内のクレジット画面にも同じ内容が出る（T3 のスクショ 23_・24_ で確認）。

## 7. 記録
- [ ] `docs/HANDOFF.md` の「現在の状態」（版・ビルドの場所・最新のテスト結果）を更新した。
- [ ] `docs/CHANGELOG.md` のその版の節に、テスト結果と配布物の名前を書いた。
