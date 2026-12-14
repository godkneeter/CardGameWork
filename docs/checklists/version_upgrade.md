# チェックリスト: Unity エディタの更新

- **いつ使うか**: Unity のエディタを別の版（パッチ・マイナー・メジャー）に上げるとき。v0.5（2022.3.22f1 → 6000.3.29f1）の実績から作った。
- **完了条件**: 手順 1〜7 がすべて OK。check_all・Validate・T3（ビルド版の自動テスト）が合格し、baseline が変わっていない。
- 方針: ゲームの中身は変えない（同じ版の作業に混ぜない）。うまくいかなければ §8 で戻す。

## 1. 事前の確認
- [ ] 更新の理由を CHANGELOG の新しい節に書く（脆弱性・LTS の終了など。例: v0.5 は CVE-2025-59489）。
- [ ] 変更案（`docs/PROPOSAL_v0.X.md`）を作り、3 人のレビューを受ける（作業ルール）。
- [ ] 新しい版に既知の脆弱性が無いこと（リリースノートやセキュリティの告知）を確かめる。
- [ ] 新しい版のリリースノートで、使っている機能の変更を確認する: uGUI（ugui パッケージの版）、旧 Input Manager、Mono のビルド、`FindObjectOfType` などの非推奨 API、BuildPipeline・NamedBuildTarget。
- [ ] **エディタのインストール先（`D:\Unity\…`）は作業フォルダ（D:\CardGameWork）の外なので、作業ルールの例外になる。** 入れる版とインストール先はユーザーに選んでもらい、必要な容量（エディタ本体 約 5〜10GB ＋ Library の作り直し）を伝えて許可を取る。作業フォルダとの合計が 50GB を超えるときも許可を取る。

## 2. バックアップ
- [ ] `backup\<今の版>\` に `ProjectSettings\`・`Packages\manifest.json`・`Packages\packages-lock.json`・`Assets\Scenes\Main.unity`（と `.meta`）・`tools\` をコピーする（v0.5 の例: `backup\2022.3.22f1\`）。`.meta`（GUID）も含める。
  - 方法: PC のエクスプローラーはクリックだけでフォルダをコピーできないので、device_stage_files で読み戻してから device_commit_files で `backup\` に書くか、ユーザーにコピー（または zip）を頼む。件数と容量を確かめる。
- [ ] 最初の新しいビルドの前に、今のビルドを T4（`EnergyCharge/Package Release`）の zip で `releases\` に残す（比較用）。

## 3. インストール
- [ ] Unity Hub で新しい版を入れる。インストール先は **`D:\Unity\インストール場所\<版>\`**（ユーザーの指定）。モジュールは Windows Build Support（Mono）だけでよい。
- [ ] Hub でプロジェクトの版を切り替えて開く（Hub の行は並びが変わるので、毎回スクショで位置を確かめる。ほかのプロジェクトを開かない）。
- [ ] 「プロジェクトの更新」の確認に同意する。開いたら Console のエラーを確認する。

## 4. コードと設定
- [ ] コンパイルエラーと非推奨の警告を直す（v0.5 の例: `FindObjectOfType` → `FindAnyObjectByType`、`PlayerSettings` の `NamedBuildTarget`）。
- [ ] `Packages/manifest.json` の ugui の版を新しいエディタに合わせる（v0.5 は 1.0.0 → 2.0.0）。変えた manifest.json はコンテナに読み戻す（同期の範囲内）。
- [ ] `EnergyCharge/Setup Project` を実行する（Mono・Stripping Low・Input Manager・解像度・bundleVersion）。
- [ ] Active Input Handling が Input Manager（旧）のまま、グラフィックス API が DX11 のままであることを Player Settings で目で確かめる。
- [ ] `tools\*.bat` の Unity のパスを新しい版に合わせる（.bat は CP932・CRLF のまま編集する）。
- [ ] 出力先のフォルダ名（`Build_Unity6`）を変えるなら、`DeckStore.UserFileCandidates` の直書き・`tools\*.bat`・PlayerAutoTest・ReleasePackager・README・check_docs も直し、古い `Build_Unity6\UserDecks\` のユーザーデータを移す（変えないのが簡単）。
- [ ] `docs\CREDITS.txt` のエンジンの表記（`credits_header.txt`）を新しい版にし、`python3 tools/dev/gen_credits.py` で 3 か所を作り直す（T5 が ProjectVersion と照合する）。

## 5. コンテナ側の確認
- [ ] Unity の参照 DLL（`/home/claude/harness/refs6`）を作り直す。UnityEngine*.dll・UnityEditor*.dll は新しいエディタの `Data\Managed\` から、UnityEngine.UI.dll（ugui パッケージ）はプロジェクトの `Library\ScriptAssemblies\` から取る。check_all の段 2 が新しい API でコンパイルするため。
- [ ] `bash tools/dev/check_all.sh` が全段 OK。baseline（v06・v08）が全行一致（エンジンの更新で Core の結果は変わらないはず。変わったら原因を調べる）。

## 6. PC での確認
- [ ] `EnergyCharge/Validate Project` のエラー 0。
- [ ] `EnergyCharge/Build + Player AutoTest` が合格（7 項目）。スクショで豆腐（□）・レイアウト・フォントの読み込み（`fallback=False`）を目で見る。
- [ ] `EnergyCharge/Tools/Balance Simulation`（1 組 100 戦）の CSV が dotnet と一致する（Mono の差が出たら「既知の差」として CHANGELOG に記録）。
- [ ] ビルドのサイズを前の版と比べ、CHANGELOG に書く（v0.5 の例: 76.7MB → 80.9MB）。
- [ ] ビルドの出力の中身（新しい DLL やフォルダ）が変わったら、`Sim/Tools/ReleaseRules` の入れるもの・外すものとテストを直す（知らないファイルがあると T4 が止まる）。止まらなかったときも、manifest の `# excluded` に必要そうなファイルが入っていないか見る（除外はどの深さにも当たるため）。

## 7. 記録
- [ ] SPEC に版の節を足す（移行の内容・設定・検証結果。v0.5 は §22）。
- [ ] DEVELOPMENT.md §6 の Unity のパス、HANDOFF の「現在の状態」、README と README_PLAYER の動作環境を更新する。
- [ ] DEVELOPMENT §7 の落とし穴（インストール先のパスの日本語によるエディタのフォントのエラーなど）が新しい版でも出るか確かめ、変わっていれば直す。
- [ ] 古いエディタをアンインストールするかはユーザーに聞く（ほかのプロジェクトで使っていることがある）。

## 8. 戻すとき
- [ ] `backup\<前の版>\` の設定を `ProjectSettings\`・`Packages\` に戻し、Hub で前の版（脆弱性の修正が入った同系列の版。v0.5 の例: 2022.3.62f2 以降）で開く。
- [ ] Library を消して作り直す（Hub で開くと自動で作られる）。
- [ ] check_all・Validate・T3 で元に戻ったことを確かめ、CHANGELOG に経緯を書く。
