# 変更案 v0.5（レビュー前）: Unity 6.3 LTS への移行とプロジェクト最適化

ユーザー要望: エディターのバージョンを更新し、必要ならプロジェクトを最適化する。
ユーザーの決定: Unity 6.3 LTS（6000.3.29f1）。インストール先は D:\Unity\インストール場所（Unity Hub の既存設定）。Visual Studio モジュールは入れない。
理由: 2022.3.22f1 は CVE-2025-59489 の影響を受ける。修正は 2022.3.62f2 以降。

## 1. 移行前のバックアップ
- PC の `ProjectSettings/*.asset`、`Packages/manifest.json`、`packages-lock.json`、`Assets/Scenes/Main.unity(.meta)` を `D:\CardGameWork\backup\2022.3.22f1\` に退避する。スクリプトとアセットはコンテナ側にも正本がある。
- 既存の `Build\` は `Build_2022.3.22f1\` として残すか、新しいビルドで上書きする（案: 上書きする。旧版は不要）。

## 2. 移行手順
1. Unity Hub で、プロジェクトのエディタを 6000.3.29f1 に変えて開く（Hub がアップグレードを確認するダイアログを出す）。
2. Unity がプロジェクト設定をアップグレードする。Library は作り直しになる。
3. manifest.json の `com.unity.ugui` は 1.0.0 → 2.0.0 にする（Unity 6 では uGUI が 2.0.0）。事前に書き換えておく。
4. コンテナのコンパイル確認用 DLL を Unity 6 の Managed から取り直し、警告とエラーを確認する。

## 3. コード修正（Unity 6 で非推奨・変更の API）
- `Object.FindObjectOfType<T>()`（Bootstrap.cs の 2 か所）→ `FindFirstObjectByType<T>()`（6 で非推奨の警告が出る）
- `PlayerSettings.SetScriptingBackend(BuildTargetGroup.Standalone, ...)` → `PlayerSettings.SetScriptingBackend(NamedBuildTarget.Standalone, ...)`（BuildTargetGroup 版は非推奨）
- そのほか、Unity 6 のコンパイルで出た警告をすべて直す（目標は警告 0）。
- uGUI の legacy Text、`Font.CreateDynamicFontFromOSFont`、`Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf")`、旧 Input Manager と StandaloneInputModule は Unity 6 でも使えるので、そのままにする（TextMeshPro や Input System への置き換えはスコープ外）。

## 4. 最適化（必要と判断したもの）
1. 未使用の組み込みモジュールを manifest から外し、ビルドを小さくする。外す候補は physics、physics2d、unitywebrequest、jsonserialize、animation、uielements。残すのは ugui、ui、imgui、audio、imageconversion、screencapture。
2. カードイラストの取り込み設定: `Assets/Editor/CardArtPostprocessor.cs` を追加する。Resources/CardArt/*.png はミップマップなし、最大 256、圧縮あり（品質優先）、wrap は Clamp にする。メモリとビルドサイズを減らす。
3. PlayerSettings（ProjectSetup で設定）: `ManagedStrippingLevel` を Low（Mono）にし、`stripEngineCode` を有効にする。
4. 実行時の負荷は確認済み（エネルギー表示のキャッシュ、ログ更新の LateUpdate 化）。追加の変更はしない。
5. tools\build.bat の Unity のパスを 6000.3.29f1 に変える。

## 5. 検証
- Unity 6 でコンパイルエラー 0・警告 0。EnergyCharge > Build Windows が成功する。
- Play でタイトル、対戦（チャージ・使用・攻撃・CPU）、リザルトを確認する。
- dotnet の単体テストとシミュレーションを流す（Core は Unity に依存しないので結果は変わらない見込み）。
- ビルドサイズを移行前と比べる。

## 6. ドキュメント
- SPEC §22、README（Unity のバージョン）、HANDOFF、ProjectVersion.txt を更新する。
