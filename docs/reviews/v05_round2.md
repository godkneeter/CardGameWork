
## 相互レビュー (A)
- モジュール削除: B の確認（uGUI の依存は ui と imgui だけ。Physics・Animator は #if で切り替わる。JSON・UWR・Physics はコードで未使用）で懸念はほぼ解消した。条件付きで受け入れる。条件は次の 4 つ。
  (1) 移行が確定したあとの別フェーズ・別コミットで行う。(2) 削除前後のビルドサイズを記録する。(3) 削除前に、シーンと Prefab に Animator や Animation がないことを確認する（B の推奨と同じ）。(4) Unity がモジュールを戻したり、エラーや警告が増えたりしたら、manifest を戻して中止する。減るのが数 MB 程度なら、やらない判断もありとする。
- 旧 Build: 受け入れる。旧サイズ（約 74MB）を記録し、Unity 6 版は Build_Unity6 に出して検証する。旧 Build は、ユーザーが Unity 6 版を確認するまで消さず、上書きもしない。
- 注意: PC 上でフォルダのコピーができないなら、§1 のバックアップ（Assets のシーン・Prefab・.meta、Packages、ProjectSettings）も同じ制約を受ける。ファイル単位の stage/commit で退避するか、ユーザーに zip を頼み、移行前に件数と容量を確かめること。
- B の FindAnyObjectByType、C の BC7 と alphaIsTransparency、ビルド版での autotest に賛成する。

## 相互レビュー (B)
- C-10/11 形式: **BC7 に賛成**。DXT5 と BC7 はどちらも 8bpp なので、容量は同じ（256² で 64KB）。BC7 は縁の階調がよく残り、Windows の DX11 世代以上ならすべて対応している。DXT5 は色ブロックが 565 の 2 色補間なので、着色した縁に段差が出やすい。Standalone の上書き設定で `TextureImporterFormat.BC7` を明示する。「圧縮あり（品質優先）」任せにしない。RGBA32 は、BC7 でも荒れたときの予備にする。Crunch は使わない。alphaIsTransparency は有効にする。
- C-12 ミップマップ: **オンを推奨**。256px を 60〜120px で表示すると 2〜4 倍の縮小になり、ミップマップなしでは縁がちらつく。増える容量は BC7 で 59 枚合計 +約 1.3MB。filter は Trilinear（Bilinear でも可）。最大 256 は拡大表示用にそのまま残す。
- A-4 モジュール: uGUI 2.0.0 の依存は ui と imgui だけ（package.json で確認）。Selectable の Animator 参照は `PACKAGE_ANIMATION` の条件付きなので、外してもコンパイルは壊れない。ただ、効果は数 MB と小さい。A の言うとおり**別コミット・別ビルドに分け、ビルドサイズの差が小さければ戻す**。この扱いで合意する。
- A-1/2/3（丸ごとのバックアップ、旧 Build を残す、62f2 以降へのロールバック）と ugui の自動更新に賛成。B-2 の stripEngineCode についても、A と C の指摘は同じなので削除で一致。Low ストリッピングは、C-7 のとおりビルド版の autotest で確認する。

## 相互レビュー (C)
- 同意: A1（Assets/Packages/ProjectSettings/tools をまとめてバックアップ）、A2（旧 Build を残す。サイズ比較と見た目の比較に要る。C の 9 と同じ）、A3（ロールバック先は 2022.3.62f2 以降）、B1（FindAnyObjectByType）、B2・A（Mono では stripEngineCode を外す）、B3、B4（Active Input Handling を確認する。C の入力チェックに足す）。移行と最適化は別コミット、別ビルドにする（A）。サイズはモジュール削除の前と後で分けて測る（B）。
- 不一致（§4-1 のモジュール削除）: A は削除を外すべき、B は依存を確認したので安全という立場。C の案: B の事実確認を採用し、削除は別フェーズで行う。Animator/Animation がシーンや Prefab にないことを確かめてから外し、Play での確認か AutoTest が 1 つでも失敗したら manifest を戻す。数 MB しか減らないなら戻すことを優先する。
- A の「最大 256 だとぼやける」について: 元の画像は 59 枚とも 256x256 なので、最大サイズで縮むことはない。ぼやけや荒れの原因になるのは圧縮形式とミップマップなし（C の 10〜12）。BC7 か RGBA32、alphaIsTransparency の有効化、小さい表示での確認、という C の指摘は A と B のどちらにもない。
- 検証方法（agent の制約を踏まえて）: (1) agent はエディタの Play で AutoTest 相当を回す。Bootstrap は -autotest 引数がないと AutoTestRunner を付けないので、Play 中に AutoTestRunner を手で AddComponent する（またはエディタ専用のメニューを一時的に足す）。autotest_report.txt、exitcode、スクショを v0.4 と比べる。(2) ストリッピングの影響はビルド版でしか出ない。ユーザーに run_autotest.bat のダブルクリックを 1 回だけ頼み、agent は logs\autotest_exitcode.txt、player.log、logs\autotest\*.png を読んで判定する。(3) ビルド版の見た目（クレジット、フォント、音）は、そのスクショとユーザーの短い目視で確認する。
- 抜け: §5 の完了条件に「ビルド版の autotest の終了コードが 0（ユーザーが実行）」と、エディタ Play と旧ビルドとのスクショ比較を明記する。
