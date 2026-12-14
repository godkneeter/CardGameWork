# v0.5 レビュー B（Unity/C# アーキテクト）

判定: 条件付き承認（下の必須 4 点を直せば可）

## 事実確認（Web で確認）
- uGUI 2.0.0 の依存は `com.unity.modules.ui` と `com.unity.modules.imgui` だけ（package.json で確認）。§4-1 の削除候補（physics/physics2d/uwr/jsonserialize/animation/uielements）を外しても uGUI は壊れない。Physics/Animator 関連のコードは `#if PACKAGE_PHYSICS` などで切り替わる。コード側でも JsonUtility・UnityWebRequest・Physics は使っていない（grep で確認）。
- core パッケージの ugui は、エディターがアップグレード時に 2.0.0 へ書き換える。§2-3 で事前に書き換えても害はない（packages-lock.json はエディターが作り直す）。
- `FindFirstObjectByType` も新しいドキュメント（6000.6）では非推奨になっている（instance ID の順序に依存するため。代わりは `FindAnyObjectByType`）。
- `PlayerSettings.stripEngineCode` は **IL2CPP 専用**。Mono2x では効果がない。
- `SetManagedStrippingLevel(BuildTargetGroup, …)` は非推奨。`NamedBuildTarget` 版を使う。
- 旧 Input Manager はドキュメント上 deprecated（将来削除）。6.3 で使えるが、今後のバージョンでは警告が出る可能性がある。

## 必須の修正
1. §3: `FindObjectOfType` → **`FindAnyObjectByType<T>()`**（Bootstrap.cs の 22 行目と 41 行目）。FindFirst にすると、次の LTS で再び警告が出る。オブジェクトは 1 つだけなので、どれが返っても挙動は変わらない。
2. §4-3: `stripEngineCode` は消すか、「Mono では効果なし」と明記する。ストリップは `PlayerSettings.SetManagedStrippingLevel(NamedBuildTarget.Standalone, ManagedStrippingLevel.Low)` だけにする。
3. BuildTools.cs に `using UnityEditor.Build;` を追加し、`SetScriptingBackend(NamedBuildTarget.Standalone, ScriptingImplementation.Mono2x)` にする（エディター用アセンブリなので、既存の asmdef のままで参照できる）。
4. Active Input Handling: アップグレードしたプロジェクトは既存の値（Input Manager (Old)）を引き継ぐはず。ProjectSetup で明示的に固定する API はないため、§5 に「Player > Active Input Handling が Old または Both であることを確認」を追加する。Input System(New) だと StandaloneInputModule と `Input.GetKeyDown`（BattleScreen.cs 887・893 行目）が InvalidOperationException になる。

## 推奨
- 「警告 0」の目標は、旧 Input Manager や legacy Text に deprecated 警告が出た場合を除外条件にする（スコープ外の置き換えを強いないため）。出た場合は件数を HANDOFF に記録する。
- `PlayerSettings.SplashScreen.show = false`・`ScreenCapture.CaptureScreenshot`・`Font.CreateDynamicFontFromOSFont`・`LegacyRuntime.ttf` は 6.3 でもそのまま使える（変更不要）。
- §4-1 で animation モジュールを外す前に、シーンや Prefab に Animator や Animation が無いことを確認する（コードは Tweener 方式なので問題ないはず）。
- ビルドサイズの比較は、モジュール削除の前と後に分けて記録する（効果を切り分けるため）。
