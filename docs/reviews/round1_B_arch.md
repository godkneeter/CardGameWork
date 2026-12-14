# SPEC v0.1 レビュー（Round 1 / Reviewer B：Unity・C# アーキテクチャ / 実現可能性）

対象: docs/SPEC.md v0.1。観点: 「Linux で書く→dotnet でコンパイル検証→PC に転送→PowerShell の batchmode で Unity を動かす」パイプラインで、**エディタを手で触らずに**開ける・ビルドできる・動くか。

結論: 仕様の方向性（純 C# Core + uGUI 全コード構築 + Bootstrap のみのシーン）は、この制約下で最も堅い構成であり妥当。ただし以下の「必須修正」を入れないと、初回 batchmode で止まる・日本語が豆腐になる・再転送でシーン参照が壊れる、などの実害が出る可能性が高い。

---

## (1) 必須修正

### M1. Unity プロジェクト雛形は「最小限を手書き＋残りは Unity に生成させる」と明記する
- **手書きするのは 2 ファイルだけ**: `Packages/manifest.json` と `ProjectSettings/ProjectVersion.txt`。
- `ProjectSettings/*.asset` は**手書きしない**（serializedVersion 依存の YAML で壊しやすい）。欠けている ProjectSettings は Unity が初回オープン時に既定値で生成する。必要な設定値はすべてエディタスクリプト（M3）の `PlayerSettings` API で上書きする。
- `ProjectVersion.txt`:
  ```
  m_EditorVersion: 2022.3.22f1
  m_EditorVersionWithRevision: 2022.3.22f1 (<revision>)
  ```
  revision が不明なら 1 行目だけでよい（無い/不一致だと batchmode でもバージョン確認・アップグレード処理が走る余地がある）。
- `Packages/manifest.json`（推奨最小構成。すべて**エディタ同梱パッケージ**なのでオフラインでも解決可能。`packages-lock.json` は自動生成に任せる）:
  ```json
  {
    "dependencies": {
      "com.unity.ugui": "1.0.0",
      "com.unity.modules.audio": "1.0.0",
      "com.unity.modules.imgui": "1.0.0",
      "com.unity.modules.ui": "1.0.0",
      "com.unity.modules.uielements": "1.0.0",
      "com.unity.modules.jsonserialize": "1.0.0",
      "com.unity.modules.physics": "1.0.0",
      "com.unity.modules.physics2d": "1.0.0",
      "com.unity.modules.imageconversion": "1.0.0",
      "com.unity.modules.unitywebrequest": "1.0.0"
    }
  }
  ```
  - 2022.3 の uGUI は `com.unity.ugui` **1.0.0**（[2022.3 マニュアル](https://docs.unity3d.com/2022.3/Documentation/Manual/com.unity.ugui.html)）。2.0.0 は Unity 6 系なので書かないこと。
  - **入れてはいけないもの**: `com.unity.inputsystem`（入れると activeInputHandler 切替＋再起動ダイアログが出て batchmode/無人運用が崩れる）、`com.unity.textmeshpro`（TMP Essential Resources の取り込みが GUI 操作前提）、`com.unity.collab-proxy` / `com.unity.ide.*` / `com.unity.test-framework`（不要。ネット解決が必要なものもある）。
- Assets 以下の `.meta` は Unity に生成させる（手書き不要）。ただし M6 参照。

### M2. 「初回起動時に Main シーン生成」を `[InitializeOnLoad]` ではなく**明示的な -executeMethod** にする
- `[InitializeOnLoad]` / `EditorApplication.delayCall` はドメインリロード毎に走り、batchmode のビルド処理中・アセットインポート中に割り込んでシーン保存が競合する。冪等性も担保しにくい。
- 仕様を次のように変更:
  - `EnergyCharge.EditorTools.ProjectSetup.Setup()` … シーン生成・Build Settings 登録・PlayerSettings 設定。**冪等**（既存なら上書き）。
  - `EnergyCharge.EditorTools.BuildScript.BuildWindows()` … 内部で必ず `ProjectSetup.Setup()` を呼んでから `BuildPipeline.BuildPlayer`。→ PowerShell からは**この 1 メソッドを呼ぶだけ**で「初回オープン＋インポート＋コンパイル＋シーン生成＋ビルド」が完結する。
- 実装要点:
  ```csharp
  var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
  new GameObject("Bootstrap").AddComponent<EnergyCharge.View.Bootstrap>();
  EditorSceneManager.SaveScene(scene, "Assets/Scenes/Main.unity");
  EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene("Assets/Scenes/Main.unity", true) };
  var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions {
      scenes = new[] { "Assets/Scenes/Main.unity" },
      locationPathName = @"D:/CardGameWork/Build/EnergyChargeDuel.exe",
      target = BuildTarget.StandaloneWindows64, options = BuildOptions.None });
  EditorApplication.Exit(report.summary.result == BuildResult.Succeeded ? 0 : 1);
  ```
  - 終了コードを返すため `EditorApplication.Exit(code)` を明示（`-quit` 併用でも可だが、失敗検知は Exit コードと BuildReport で行う）。
  - スクリプティングバックエンドは **Mono** 固定（`PlayerSettings.SetScriptingBackend(BuildTargetGroup.Standalone, ScriptingImplementation.Mono2x)`）。IL2CPP は追加モジュール＋VS が要るので不可。
- PowerShell 側（仕様に明記）:
  ```powershell
  $p = Start-Process -FilePath "D:\Unity\...\2022.3.22f1\Editor\Unity.exe" -ArgumentList @(
    '-batchmode','-nographics','-projectPath','D:\CardGameWork\EnergyChargeDuel',
    '-executeMethod','EnergyCharge.EditorTools.BuildScript.BuildWindows',
    '-logFile','D:\CardGameWork\logs\build.log') -Wait -PassThru
  $p.ExitCode
  ```
  - **`Start-Process -Wait -PassThru` 必須**。Unity.exe は GUI サブシステムの exe なので、素の呼び出しでは PowerShell が待たず ExitCode も取れない。
  - コンパイルエラーがあると「executeMethod class 'X' could not be found」で終わる → ログの `error CS` を grep して判定する手順を仕様化。
  - 同じプロジェクトをエディタで開いている間は batchmode が失敗する（プロジェクトロック）。運用ルールとして明記。
  - batchmode でもライセンス認証は必要（Hub でサインイン済みの Personal で可）。初回だけ確認。

### M3. PlayerSettings をコードで設定する項目を仕様化
`ProjectSetup.Setup()` で: `companyName`, `productName="EnergyChargeDuel"`, `fullScreenMode=FullScreenMode.Windowed`, `defaultScreenWidth/Height=1600x900`（1920x1080 窓はノート PC で画面外にはみ出す。基準解像度は CanvasScaler 側で 1920x1080 を維持）、`resizableWindow=true`, `runInBackground=true`, `visibleInBackground`, スクリプティングバックエンド Mono, API Compatibility は既定（.NET Standard 2.1）のまま。
- activeInputHandler: 2022.3 の新規プロジェクト既定は **Input Manager (Old)**。Input System パッケージを入れない限り変わらないので、明示設定は不要（ProjectSettings.asset を手で触らない）。`Input.GetMouseButtonDown(1)`（右クリックキャンセル）と `StandaloneInputModule` はそのまま動く。

### M4. 日本語フォント: LegacyRuntime.ttf に頼らず M PLUS 1p を Resources に置く
- 2022.2 以降、`Resources.GetBuiltinResource<Font>("Arial.ttf")` は**例外**（"Arial.ttf is no longer a valid built in font. Please use LegacyRuntime.ttf"）。コード中に `Arial.ttf` を一切書かないこと。
- `LegacyRuntime.ttf` は日本語が □ になる既知事例がある（[Issue Tracker: Legacy Runtime Font displays Japanese characters as ◻◻◻◻](https://issuetracker.unity.com/issues/2770/legacy-runtime-font-displays-japanese-characters-as)）。最終フォールバック扱いにする。
- 方針（仕様に明記）:
  1. `Assets/Resources/Fonts/MPlus1p-Bold.ttf` を置き `Resources.Load<Font>("Fonts/MPlus1p-Bold")`。TrueTypeFontImporter 既定（Dynamic, Include Font Data=ON）でよい。インポーター設定変更は不要。
  2. null なら `Font.CreateDynamicFontFromOSFont(new[]{"Yu Gothic UI","Meiryo UI","Meiryo","MS Gothic"}, 32)`。
  3. それも駄目なら `LegacyRuntime.ttf`。
  - フォント取得は `FontProvider` 1 箇所に集約し、全 `Text` 生成をファクトリ経由にする。
  - `Text.resizeTextForBestFit` は動的フォントアトラスの再構築を誘発するので多用しない（固定サイズ＋`HorizontalWrapMode.Wrap`/`VerticalWrapMode.Truncate`）。
  - OFL 1.1 のライセンス文をクレジットに同梱。

### M5. Core の「Unity と dotnet 両方でコンパイル」の具体方式を仕様化（C# 言語バージョン差に注意）
- Unity 2022.3 のコンパイラは **C# 9 相当**、ターゲットは .NET Standard 2.1 / Mono。dotnet SDK 8 の既定（C# 12, net8.0）で書くと Unity で通らないコードを書いてしまう。
- 容器側 csproj を以下で固定:
  ```xml
  <TargetFramework>netstandard2.1</TargetFramework>
  <LangVersion>9.0</LangVersion>
  <Nullable>disable</Nullable>
  <ImplicitUsings>disable</ImplicitUsings>
  <Compile Include="../../EnergyChargeDuel/Assets/Scripts/Core/**/*.cs" />
  ```
  （ソースの実体は Unity プロジェクト側 1 箇所。csproj は**リンク参照**のみ。）
- Core/AI では次を**禁止**と明記: `record` / `init` アクセサ（Unity に `IsExternalInit` が無い）、file-scoped namespace・global using（C# 10）、`required`、raw string、`System.Range` 系の一部 API、`System.Text.Json`、`UnityEngine.*`、`async/await` による並行処理。
- テストプロジェクトは `net8.0` で Core/AI csproj を ProjectReference。NuGet が取れない場合に備え、xUnit に依存せず**自前の軽量コンソールテストランナー**でも可とする。
- Unity 側は asmdef の `"noEngineReferences": true` で Core/AI の UnityEngine 依存をコンパイラレベルで禁止（M7）。

### M6. 転送運用: `.meta` を消さない（GUID 変化でシーンの Bootstrap 参照が壊れる）
- `Main.unity` は Bootstrap スクリプトを GUID で参照する。転送のたびに Assets を丸ごと置き換えて `.meta` が失われると GUID が振り直され、シーン上は "Missing Script" になる。
- ルール: **上書きのみの同期**（削除は明示的に `.cs` と `.cs.meta` をペアで）。もしくは毎ビルドで `ProjectSetup.Setup()` がシーンを再生成する（M2 の冪等設計）ことで二重に防ぐ。→ 両方採用を推奨。
- 追加の保険: Bootstrap を `[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]` で「シーンに Bootstrap が無ければ自分で生成」する。これでシーン参照が壊れても起動はする。

### M7. asmdef を使い、View asmdef には `UnityEngine.UI` 参照を必ず入れる
- 構成（参照は **名前参照**。`GUID:` 参照は .meta 依存になるので使わない）:
  | asmdef | references | 備考 |
  |---|---|---|
  | EnergyCharge.Core | なし | `noEngineReferences: true` |
  | EnergyCharge.AI | EnergyCharge.Core | `noEngineReferences: true` |
  | EnergyCharge.View | EnergyCharge.Core, EnergyCharge.AI, **UnityEngine.UI** | uGUI はパッケージ側 asmdef なので明示参照しないと `UnityEngine.UI` 名前空間が見えない |
  | EnergyCharge.EditorTools | 上 3 つ + UnityEngine.UI | `includePlatforms: ["Editor"]` |
- 利点: 依存方向（Core←AI←View、Editor は最外）を Unity 側でも強制でき、容器側 csproj 構成と 1:1 対応。View 変更時に Core の再コンパイルが走らない。
- 欠点: asmdef の書式ミス・参照漏れは Unity 上でしか発覚しない → 容器側にも同じ参照関係の csproj を作り、`UnityCheck` プロジェクトで View/Editor を Unity DLL 参照でコンパイルして擬似検証する（ただし asmdef 自体の検証にはならない。M2 のログ確認が最終判定）。

### M8. 名前空間 `EnergyCharge.Editor` は避ける
- `namespace EnergyCharge.Editor` を作ると、`EnergyCharge.*` 配下で `Editor`（UnityEditor.Editor）を書いたときに名前空間として解決されて衝突する定番の罠。`EnergyCharge.EditorTools` に改名（asmdef 名も同様）。

### M9. Camera と AudioListener を必ず用意する
- Screen Space - Overlay なら Canvas 描画にカメラは不要だが、**カメラが無いとスタンドアロンで背景がクリアされない**（残像/ゴミ表示）、エディタでは "No cameras rendering" 表示。
- さらに **AudioListener が無いと手続き生成 SE が一切鳴らない**。
- Bootstrap が実行時に `Camera(clearFlags=SolidColor, cullingMask=0)` + `AudioListener` + `EventSystem`+`StandaloneInputModule` を生成すると仕様に明記（シーンは Bootstrap だけ、を維持できる）。

### M10. UnityEngine.UI.dll のバージョン不一致リスクを仕様の「既知リスク」に明記
- コンパイル検証用の `UnityEngine.UI.dll` は「別プロジェクトの Library/ScriptAssemblies」由来。その別プロジェクトの Unity バージョン/ugui バージョンが 2022.3（ugui 1.0.0）でない場合、API 差（特に Unity 6 の ugui 2.0.0）で「容器では通るが Unity で落ちる/逆」が起き得る。
- 対策: (a) 元プロジェクトの `ProjectVersion.txt` と `Packages/packages-lock.json` の ugui バージョンを確認して記録する。(b) 使う uGUI API を枯れた範囲（Canvas, CanvasScaler, GraphicRaycaster, Image, RawImage, Text, Button, LayoutGroup, ContentSizeFitter, ScrollRect, EventSystems の I*Handler）に限定する。(c) **最終判定は必ず PC 上 batchmode のコンパイルログ**。
- UnityEngine.*Module.dll / UnityEditor.dll は PC の 2022.3.22f1 の `Editor/Data/Managed/` から取ったものであることも確認（同バージョンが望ましい）。

---

## (2) 推奨

### R1. エンジン API は「合法手列挙 + 単一 Apply」に統一する
- `IReadOnlyList<GameAction> GetLegalActions(int playerId)` と `ActionResult Apply(GameAction a)`（内部で GameEvent を発行）を Core の唯一の操作口にする。
- UI の「使う/チャージ不可＋理由」は `CheckPlay(card, out FailReason reason)` / `CheckCharge(...)` で同じ判定ロジックを共有。AI もこの列挙から選ぶだけにすれば、**UI と AI と合法性判定の不一致バグが構造的に消える**。CPU vs CPU シミュレーションがそのまま UI 経由の操作の網羅テストにもなる。
- GameAction: `Charge(cardId)`, `Play(cardId, Target?)`, `Attack(attackerId, Target)`, `EndTurn`。Target は `{Kind: Player|Unit, PlayerId, InstanceId}`。

### R2. イベントキュー再生パターン
- Engine は状態を**即時に**更新し、同時に `GameEvent` を `List` に追記（`CardDrawn, CardCharged, EnergyTapped, CardPlayed, UnitSummoned, UnitDamaged{id, amount, newHealth}, UnitDestroyed, PlayerDamaged{pid, amount, newLife}, PlayerHealed, UnitBuffed, UnitBounced, TurnStarted, TurnEnded, GameOver{winner, reason}`）。イベントは**参照ではなく InstanceId と事後値**を持つ（View が GameState を覗かずに描画できる）。
- View は `EventPlayer` コルーチンで 1 件ずつ演出→該当 View を更新。キュー再生中は入力ロック。キューが空になったら `BoardView.SyncFromState(GameState)` で全体を再同期（演出側のズレを自己修復）。
- 演出中に GameState を直接描画するとネタバレ（先に破壊済み等）になるので、**再生中は GameState を読まない**のがルール。

### R3. コルーチンによる CPU 手番
```
IEnumerator MainLoop():
  while (!state.IsGameOver):
    if (state.ActivePlayer is CPU):
      var action = cpu.Decide(state);         // 純関数。state を変更しない
      var events = engine.Apply(action);
      yield return eventPlayer.Play(events);
      yield return new WaitForSeconds(0.6f);
    else:
      yield return WaitForHumanAction();      // UI がアクションをセットするまで待機
```
- AI は「1 アクションずつ」決める（1 ターン分をまとめて計画しない）→ 演出と状態が常に一致。
- 安全弁: 1 ターン内アクション上限（例 30）超過で強制 EndTurn、ゲーム全体のターン上限（例 60）で引き分け。シミュレーションの「必ず終了」をコードで保証。
- AI のリーサル判定・トレード評価で先読みするなら `GameState.Clone()` を Core に用意（深いコピー）。
- `WaitForSeconds` は `Time.timeScale` 依存。将来の早送り用に `CpuDelay` を設定値にしておく。

### R4. カードデータは C# コード（Core 内の静的定義）にする
- ScriptableObject はアセット生成＋GUID 管理が必要でエディタ作業が増える。JSON は Core で `JsonUtility` が使えず（Unity 依存）パーサを別途用意することになる。
- `CardDatabase` に `new CardDefinition { Id="fire_imp", Name="火花の小鬼", Cost=1, Color=Fire, Atk=2, Hp=1, Keywords=Haste, Effects={...}, ArtKey="imp" }` の形で列挙。dotnet テストでそのまま全カード検証可能。
- 効果は `EffectSpec{ Trigger(OnPlay/OnEnter/OnDestroy/EndTurn), Kind, Amount, TargetRule }` のデータ＋`EffectResolver` の switch で処理。「対象を取るか」は TargetRule から自動算出し、有効対象 0 なら使用不可（仕様 §10 と一致）。
- 同時に複数の「破壊時」が誘発する場合の処理順（例: アクティブプレイヤー側→場の左から）を決めておく（決定性のため。ルール担当レビュアーと要調整）。

### R5. カードイラスト: AssetPostprocessor は使ってよいが、RawImage 方式なら不要にできる
- 推奨 A（最も手間が少ない）: PNG を **256x256 or 512x512（2 の累乗）** で書き出し、`Resources.Load<Texture2D>("CardArt/"+key)` → `RawImage.texture`。Sprite 化不要。
- 推奨 B（Sprite が必要な場合）: `Assets/Editor/CardArtPostprocessor.cs`
  ```csharp
  class CardArtPostprocessor : AssetPostprocessor {
    public override uint GetVersion() => 1;  // 設定変更時に上げると再インポートされる
    void OnPreprocessTexture() {
      if (!assetPath.StartsWith("Assets/Resources/CardArt/")) return;
      var ti = (TextureImporter)assetImporter;
      ti.textureType = TextureImporterType.Sprite;
      ti.spriteImportMode = SpriteImportMode.Single;
      ti.mipmapEnabled = false;
      ti.alphaIsTransparency = true;
      ti.maxTextureSize = 512;
      ti.textureCompression = TextureImporterCompression.Uncompressed;
    }
  }
  ```
  - 初回インポートではスクリプトのコンパイルが先に行われるので、PNG と同時転送でも基本的に適用される。万一既に Default でインポート済みなら `GetVersion()` の更新か `AssetDatabase.ImportAsset(path, ForceUpdate)` を Setup() で呼ぶ。
  - game-icons は単色シルエット → 白で出力して `color` で属性色に着色すると素材 1 枚で統一感が出る。

### R6. uGUI 構築の作法
- `CanvasScaler`: `ScaleWithScreenSize`, `referenceResolution=(1920,1080)`, `screenMatchMode=MatchWidthOrHeight`, `matchWidthOrHeight=0.5f`（または高さ優先 1）。
- `Canvas` は 2 枚以上に分ける: 盤面（頻繁に更新）/ 右パネル / オーバーレイ（ポップアップ・ダメージ数字・飛行カード）。Canvas 再構築コストの局所化。
- カード移動トゥイーンは **LayoutGroup 配下の要素を直接動かさない**（Layout が位置を上書きして喧嘩する）。オーバーレイに「飛行用コピー」を出して移動→到着後に本体を再レイアウト。
- 装飾用 `Text`/`Image` は `raycastTarget=false`（ホバー・クリックを奪うため）。
- ホバー拡大は `IPointerEnterHandler/IPointerExitHandler`、クリックは `IPointerClickHandler`（右クリック判定も `eventData.button` で可）。
- `UIFactory`（`CreatePanel/CreateText/CreateButton/CreateImage`）を 1 つ用意し、RectTransform のアンカー設定ミスを集中管理。
- エネルギーゾーン上限なし → 横並びは破綻するので「属性別チップ（色＋枚数＋未タップ数）」表示を推奨（UI 担当と要調整）。
- 手続き生成 SE は `AudioClip.Create(name, samples, 1, 44100, false)` + `SetData`。起動時に一括生成してキャッシュ。

### R7. GUI 自動操作を減らす「自己検証モード」を Player に入れる
- コマンドライン引数（`System.Environment.GetCommandLineArgs()`）で `-autotest` を受け取ったら、View 上で **CPU vs CPU を数ゲーム自動再生**し、`ScreenCapture.CaptureScreenshot` で要所を保存、例外を `Application.logMessageReceived` で集計して終了コード付き `Application.Quit(code)`。
- PowerShell から `EnergyChargeDuel.exe -autotest -logFile D:\CardGameWork\logs\player.log` → ログと PNG を回収するだけで、画面操作なしで表示崩れ・例外を確認できる。
- 既定の Player.log は `%USERPROFILE%\AppData\LocalLow\<company>\<product>\Player.log`。

### R8. PowerShell スクリプトをリポジトリに含める
- `tools/build.ps1`（M2 のビルド＋ログから `error CS` / `Build Finished, Result:` 抽出）、`tools/run_autotest.ps1`（R7）。転送後の手順を「1 コマンド」にする。

### R9. 決定性
- `GameRng`（System.Random ラッパ、seed をログ出力）を Core に。シャッフル・先攻決定・AI の乱択はすべてこれを使う。バグ報告時に seed で再現可能に。

---

## (3) 不要 / スコープ外

- TextMeshPro（Essential Resources 取り込みが GUI 操作前提。日本語 SDF アトラス生成も手作業が多い）→ legacy `Text` で十分。
- 新 Input System、Addressables、URP/HDRP、Localization、Unity Test Framework（テストは dotnet 側で完結）。
- ScriptableObject によるカードデータ・Prefab 化（全部コード生成方針と矛盾し、GUID 管理が増える）。
- DOTween 等の外部ライブラリ（取得不可・ライセンス確認コスト）。簡易トゥイーンは自前コルーチン（Lerp + イージング関数）で足りる。
- IL2CPP ビルド、マルチプラットフォーム。
- `ProjectSettings/*.asset` の手書き（M1）。
- エディタ拡張ウィンドウやインスペクタ拡張。
- セーブデータ（v1 は不要。必要になっても PlayerPrefs で足りる）。

---

## 推奨ファイル / フォルダ構成

### PC 側（Unity プロジェクト）
```
D:\CardGameWork\
├─ EnergyChargeDuel\
│  ├─ Packages\manifest.json                 ← 手書き（M1）
│  ├─ ProjectSettings\ProjectVersion.txt     ← 手書き。他は Unity 生成
│  └─ Assets\
│     ├─ Scenes\Main.unity                   ← ProjectSetup が生成
│     ├─ Resources\
│     │  ├─ Fonts\MPlus1p-Bold.ttf
│     │  └─ CardArt\*.png                    ← 白シルエット 256/512px
│     ├─ Scripts\
│     │  ├─ Core\EnergyCharge.Core.asmdef   (noEngineReferences)
│     │  ├─ AI\EnergyCharge.AI.asmdef       (noEngineReferences)
│     │  └─ View\EnergyCharge.View.asmdef   (+UnityEngine.UI)
│     └─ Editor\EnergyCharge.EditorTools.asmdef (Editor only)
├─ Build\EnergyChargeDuel.exe
├─ logs\build.log, player.log, screenshots\
├─ tools\build.ps1, run_autotest.ps1
└─ docs\SPEC.md, reviews\, CREDITS.md
```

### コンテナ側（検証用）
```
/work/dotnet/
├─ EnergyCharge.Core.csproj      netstandard2.1 / C#9 / Assets/Scripts/Core/** をリンク
├─ EnergyCharge.AI.csproj        同上 + ProjectReference Core
├─ EnergyCharge.Tests/           net8.0 コンソール or xUnit（ルール単体テスト）
├─ EnergyCharge.Sim/             net8.0 CPU vs CPU 大量対戦（seed, 勝率表, 例外/無限ループ検出）
└─ UnityCheck.csproj             View + EditorTools を UnityEngine.*Module.dll / UnityEditor.dll / UnityEngine.UI.dll 参照でコンパイルのみ
                                  （DefineConstants: UNITY_EDITOR;UNITY_2022_3_OR_NEWER;UNITY_STANDALONE_WIN）
```

## クラス一覧と責務

### EnergyCharge.Core（純 C#）
| クラス | 責務 |
|---|---|
| `Enums`（CardColor, CardType, Keyword[Flags], Zone, TriggerKind, EffectKind, TargetRule, FailReason, GameOverReason） | 定数定義 |
| `CardDefinition` | 不変のカード定義（Id, Name, Cost, Color, Type, Atk, Hp, Keywords, Effects, Text, ArtKey） |
| `EffectSpec` | 効果データ（Trigger, Kind, Amount, TargetRule, Param） |
| `CardDatabase` | 全カード定義の静的登録・Id 検索・整合性チェック |
| `DeckDefinitions` | プリセット 4 デッキ（30 枚、同名 3 枚以内の検証付き） |
| `CardInstance` | 対戦中の個体（InstanceId, Def, Owner, Damage, AtkBuff, HpBuff, Tapped, SummoningSick, Zone）、現在攻撃力/体力の算出 |
| `PlayerState` | Life, Deck, Hand, Energy, Battle, Graveyard, ChargedThisTurn |
| `GameState` | 2 プレイヤー, ActivePlayer, TurnNumber, Phase, Winner, `Clone()` |
| `GameAction` / `Target` | 操作の表現（Charge/Play/Attack/EndTurn） |
| `GameEngine` | `StartGame(seed, deckA, deckB)`, `GetLegalActions`, `CheckPlay/CheckCharge/CheckAttack(out FailReason)`, `GetValidTargets`, `Apply(action)` → events。ターン進行・勝敗判定・上限ガード |
| `EnergyPayment` | コスト支払い可否（属性条件込み）と、どのエネルギーをタップするかの決定（同属性 1 枚＋残りは他属性優先などの規則） |
| `CombatResolver` | 戦闘ダメージ同時解決、吸収・貫通・守護制約 |
| `EffectResolver` | EffectSpec の実行、誘発（登場時/破壊時/ターン終了時）のキューと決定的順序 |
| `GameEvent`（基底）+ 派生 | View 通知用イベント（InstanceId と事後値を保持） |
| `GameRng` | seed 付き System.Random ラッパ（Shuffle, Next） |

### EnergyCharge.AI
| クラス | 責務 |
|---|---|
| `CpuPlayer` | `GameAction Decide(GameState, GameEngine)`。合法手列挙から 1 手選択（チャージ→使用→攻撃→EndTurn の優先順） |
| `ChargeHeuristic` | 「最も使いにくいカード」評価 |
| `TargetHeuristic` | 脅威評価・リーサル判定 |
| `AttackPlanner` | リーサル→有利トレード→顔、守護考慮 |

### EnergyCharge.View（MonoBehaviour / uGUI）
| クラス | 責務 |
|---|---|
| `Bootstrap` | 起動点。Camera/AudioListener/EventSystem/Canvas 生成、`ScreenRouter` 起動。RuntimeInitializeOnLoadMethod による自己生成フォールバック |
| `ScreenRouter` | タイトル/対戦/リザルト画面の切替 |
| `TitleScreen` / `ResultScreen` / `HowToPlayPanel` | 各画面の構築とボタン処理 |
| `GameController` | 対戦のメインループ（コルーチン）、人間入力待ち、CPU 手番、`EventPlayer` 呼び出し、入力ロック |
| `EventPlayer` | GameEvent を 1 件ずつ演出に変換して再生 |
| `BoardView` | 6 段レイアウト（手札/エネルギー/バトル × 2）と右パネルの保持、`SyncFromState` |
| `CardView` | カード 1 枚の表示（枠色・コスト・名前・ATK/HP・イラスト・タップ/ハイライト状態）、ポインタイベント |
| `EnergyZoneView` | 属性別チップ表示 |
| `HandActionPopup` | 使う/チャージ/キャンセル（グレー＋理由） |
| `TargetSelector` | 有効対象のハイライトとクリック/右クリックキャンセルの状態管理 |
| `CardDetailPanel` | ホバー時の拡大表示 |
| `LogPanel` | 行動ログ（ScrollRect） |
| `PlayerInfoPanel` | ライフ・山札・墓地数・ターン終了ボタン |
| `Tweener` | 自前コルーチン・トゥイーン（移動・拡縮・フェード、イージング） |
| `DamagePopup` | 数値ポップ |
| `SfxPlayer` | AudioClip.Create による SE 生成・キャッシュ・再生 |
| `UIFactory` | uGUI 要素生成ヘルパ（アンカー/ピボット/raycastTarget の既定管理） |
| `FontProvider` | M4 のフォント解決（Resources → OS → LegacyRuntime） |
| `CardArtProvider` | ArtKey → Texture2D/Sprite（キャッシュ、欠落時プレースホルダ） |
| `Palette` | 属性色・UI 色定数 |
| `AutoTestRunner` | `-autotest` 時の CPU vs CPU 自動再生・スクショ・終了コード（R7） |

### EnergyCharge.EditorTools（Editor のみ）
| クラス | 責務 |
|---|---|
| `ProjectSetup` | 冪等セットアップ: シーン生成・Build Settings・PlayerSettings |
| `BuildScript` | `BuildWindows()`: Setup → BuildPlayer → BuildReport をログ出力 → `EditorApplication.Exit(code)` |
| `CardArtPostprocessor` | R5-B の TextureImporter 設定（RawImage 方式なら省略可） |

---

## 参考
- [Unity 2022.3 Manual: com.unity.ugui](https://docs.unity3d.com/2022.3/Documentation/Manual/com.unity.ugui.html)
- [Unity Issue Tracker: Legacy Runtime Font displays Japanese characters as ◻◻◻◻](https://issuetracker.unity.com/issues/2770/legacy-runtime-font-displays-japanese-characters-as)
- [Arial.ttf が使えない件（2022.2 以降の LegacyRuntime.ttf 移行）](https://groups.google.com/g/utageuser/c/gSo5Hng4Nr8)
