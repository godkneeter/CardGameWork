# コードレビュー B（Unity / C# アーキテクチャ）

対象: Assets/Scripts/View/*.cs、Assets/Editor/BuildTools.cs、asmdef、Packages/manifest.json、ProjectSettings/ProjectVersion.txt
基準: docs/SPEC.md（v0.2）

## 0. 前提の確認結果

- コンテナのコンパイル（net8 参照）は通る。追加で、Core+AI を **netstandard2.1 だけ**を参照してコンパイルし、View+Editor を netstandard2.1 + mscorlib ファサード + Unity 参照でコンパイルしたところ、どちらもエラー 0。.NET Standard 2.1 / Mono に無い API（`Random.Shared`、`Enum.GetValues<T>`、`ThrowIfNull`、`init`/record など）は使っていない。LangVersion 9 の範囲にも収まっている。
- フォント: コードと Credits.txt に出てくる非 ASCII 文字は、すべて MPLUS1p-Bold.ttf の cmap にあることを fontTools で確認した（欠けている文字は 0）。
- Credits.txt は約 4.7k 文字なので、uGUI Text の頂点数上限（約 16k 文字）には届かない。
- InteractionStateMachine.Cancel は CardMenu / Targeting / AttackSelect のときしか効かない。そのため、右クリックや ESC が Busy・CpuTurn 中に来ても入力ロックは外れない（問題なし）。

---

## 重大

### B-01 AspectRatioFitter(FitInParent) がイラストの枠指定（Frac アンカー）を上書きし、全カードでイラストがカード全体に広がる
- 場所: `View/CardView.cs:99-105`（`Frac(art_rt, …)` の直後に `AddComponent<AspectRatioFitter>()` と `FitInParent` を設定）
- 原因: uGUI の `AspectRatioFitter.UpdateRect()` は FitInParent モードのとき `anchorMin=(0,0)`、`anchorMax=(1,1)`、`anchoredPosition=0` を強制し、**親（Body = カード全体）**に内接する大きさを計算する。そのため、直前に Frac で設定したアート窓（x 0.06〜0.94、y 0.15〜0.52 など）は無視される。
- 症状: Full カード（260x364、詳細表示 300x420、使用カード演出）では、イラストがカード中央に幅いっぱいの正方形で描かれ、ArtBg の窓からはみ出して種別テキストやテキストボックスの位置に重なる。Battle カード（140x185）でも 140x140 になり、枠線とキーワード帯に重なる。画面に出るほぼすべてのカードで見た目が崩れる。
- 修正（どちらか）:
  1. 窓用のコンテナを 1 段はさむ: `var win = UIFactory.Rect(Body,"ArtWin"); Frac(win, …);` を作り、RawImage をその子にして `AspectRatioFitter(FitInParent)` を付ける。親が窓になるので正しく内接する。
  2. Fitter を使わない: `Frac` の窓内で、アンカーを窓中心に置いた正方形のサイズ（`min(窓幅, 窓高さ)`）を Build 時に計算して `sizeDelta` に入れる（カードのサイズは固定なので、これで十分）。

---

## 中

### B-02 CPU 手番中に降参すると `Debug.LogError("CPU の不正な行動")` が出る
- 場所: `View/BattleScreen.cs:249-257`（CPU 分岐）、`View/BattleScreen.cs:303-308`（Concede の直接適用）
- 原因: CPU 分岐の `yield return Tweener.Wait(CpuDelay)` の間に ESC メニューから降参すると、エンジンはその時点で IsOver になる。しかしウェイトが終わると、そのまま `ai.Decide(engine)` と `engine.Apply(action)` に進み、FailReason.GameOver で `!res.Ok` になって LogError が出る。続く `Apply(EndTurn)` も失敗する。演出中（`playing`）に降参した場合も、次のループ判定まで同じ経路をたどることがある。
- 修正: Wait の直後に `if (engine.State.IsOver) break;` を入れる。`PlayEvents` から戻った直後にも同じ判定を入れると安全。人間側の分岐も同様で、`pending` を取り出したあとに `if (engine.State.IsOver) break;` を入れる（`pending` が残ったまま降参すると、失敗トーストが出るため）。

### B-03 AutoTest が FONT_FALLBACK をエラーとして数えない（購読より前にログが出ている）
- 場所: `View/Bootstrap.cs:55-60`、`View/Bootstrap.cs:92`、`View/Bootstrap.cs:100`
- 原因: `FontProvider.Font` の解決と `LogWarning("FONT_FALLBACK")` は Bootstrap.Awake の中で、`AddComponent<AutoTestRunner>()` より前に実行される。AutoTestRunner の `logMessageReceived` 購読はその後の Awake で始まるため、このログを受け取れない。結果として、フォント読み込みに失敗しても終了コードは 0 のままになる（レポートの `fallback=True` 行にしか残らない）。Bootstrap.Awake 内で起きたほかのエラーも同じ理由で数えられない。
- 修正: `AutoTestRunner.Start` の冒頭で `if (FontProvider.UsedFallback) errors++;` を実行する。あるいは、Bootstrap で `-autotest` の判定とランナーの追加を、カメラやフォントの初期化より前に行う。

### B-04 AutoTest にプロセス全体のタイムアウトが無く、例外が起きると永久に終了しない
- 場所: `View/Bootstrap.cs:104-149`（`int.Parse` が 107 行、ファイル I/O が 108-109 行、ループ全体）
- 原因: `IEnumerator Start()` の中で例外が起きると（`-games` が数字でない、shotdir に書き込めない、DeckDefinitions の例外など）、コルーチンはそこで止まり、`Application.Quit` に到達しない。run_autotest.bat は `start "" /wait` で待っているので、バッチも止まったままになる。
- 修正: 別のウォッチドッグ（`Update` で `Time.realtimeSinceStartup > 上限（games*300+60 秒など）` を判定し、`Application.Quit(3)` を呼ぶ）を置く。あわせて、`int.TryParse` を使い、I/O を try/catch で囲む。yield を含む区間は try/catch で囲めないので、処理本体を「例外を捕まえて errors++ してから Quit する」ラッパーコルーチンに分ける。

### B-05 SyncEnergy がイベントごとにエネルギー表示の全オブジェクトを Destroy して作り直す（GC と負荷）
- 場所: `View/BattleScreen.cs:603-631`（`UIFactory.Clear(row)` から全部作り直す）。呼び出し元は `SyncBoard`（ほぼ全イベント、1 イベントで複数回呼ばれることもある）
- 影響: 1 回で 2 行 × 最大 1+5×(Panel+Raw+Text+Outline) ≒ 30〜40 個の GameObject を生成・破棄する。1 ターンの数十イベントで数百〜千個規模になり、メッシュ再構築と GC スパイクが出る。また `Destroy` は遅延実行なので、同じフレーム内では古い子と新しい子が HorizontalLayoutGroup 上に一緒に並ぶ（`AddLog` の `ForceUpdateCanvases` が走ると、その状態でレイアウトが計算される）。
- 修正: 行ごとに Total パネル 1 個と属性別チップ 5 個を初回だけ作ってキャッシュする。更新時は `SetActive(all>0)`、`text`、`color` を変えるだけにする。

### B-06 AddLog が 1 行ごとに `Canvas.ForceUpdateCanvases()` と 120 行の `string.Join` を実行する
- 場所: `View/BattleScreen.cs:518-526`
- 影響: ログを 1 行出すたびに全キャンバスのレイアウトとメッシュを強制的に再構築する（PlayEvents では 1 イベントにつき 1 回）。B-05 と重なってフレーム落ちの原因になる。また、ユーザーがスクロールして過去ログを読んでいる最中でも、毎回いちばん下へ戻される。
- 修正: `logDirty = true` にするだけにして、`LateUpdate` で 1 回だけテキストを組み立てる。スクロールは `LayoutRebuilder.ForceRebuildLayoutImmediate(logScroll.content)` のあとで `verticalNormalizedPosition = 0` にする。さらに、変更前に `verticalNormalizedPosition < 0.01f`（いちばん下を見ていた）だったときだけ追従させる。

---

## 軽微

### B-07 CanvasScaler の設定が仕様と違う（Expand と match 0.5）
- 場所: `View/UIFactory.cs:234`
- SPEC §14 は「match 0.5」。実装は `ScreenMatchMode.Expand` で、1920x1080 のステージが必ず全部収まるので、固定レイアウトにはこちらの方が適している。仕様の方を Expand に直すか、実装を `MatchWidthOrHeight` + `matchWidthOrHeight=0.5f` にするかを決めること。私は Expand を維持し、SPEC を修正することを推奨する。16:9 以外ではステージの外側にカメラ背景（Palette.Bg）が見えることも明記しておく。

### B-08 ゲーム終了時に 0.4 秒のウェイトがある（仕様は「ウェイトは入れない」）
- 場所: `View/BattleScreen.cs:283`
- SPEC §14 は「GameOver になったら…リザルトへ移る（0.6 秒のウェイトは入れない）」。演出上の余韻なら許容範囲だが、仕様と合わせるならウェイトを削除するか、SPEC に「演出 0.4 秒」と書き加える。

### B-09 Bootstrap.created などの static がドメインリロード無効のときに残る
- 場所: `View/Bootstrap.cs:16-29`（ほかに `CoroutineHost.Instance`、`SfxPlayer.instance`、`ScreenRouter.stage/current`、`Tweener.Speed`）
- エディタの Enter Play Mode Options で Domain Reload を無効にすると、2 回目の Play で `created == true` のままになり、何も生成されずに黒画面になる。Unity オブジェクトの参照は `== null` で判定しているので問題ないが、`bool` と `Tweener.Speed` は残る。ビルドには影響しない。
- 修正: `[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)] static void ResetStatics(){ created=false; }` を追加する（Tweener.Speed なども同じ方法でリセットする）。

### B-10 太字フォントにさらに FontStyle.Bold を指定しており、疑似ボールドが二重にかかる
- 場所: `UIFactory.Text` に `FontStyle.Bold` を渡している箇所すべて（例: `CardView.cs:121`、`BattleScreen.cs:117,127,185,190,445,464`、`Screens.cs:73,121` など）
- M PLUS 1p **Bold** の ttf はウェイトが 1 つしかないので、Unity は Bold を擬似的に合成する（にじませて太らせる）。小さい文字ではつぶれやすく、とくにコスト・攻撃力・体力の数字が読みにくくなる。
- 修正: `FontProvider` の解決結果が M PLUS 1p のときは `FontStyle.Normal` を使う（UIFactory.Text の中で `if (!FontProvider.UsedFallback) style = FontStyle.Normal;` とする）。

### B-11 右クリックによるキャンセルが二重に呼ばれ、ESC の優先順位にも少し問題がある
- 場所: `View/BattleScreen.cs:832`（`Input.GetMouseButtonDown(1)`）、`754`、`774`（OnPointerClick の Right）
- 右クリック 1 回で、ボタンを押した瞬間の Update と、離したときの OnPointerClick の両方から `CancelSelection` が呼ばれる。Cancel は冪等なので実害はないが、RefreshInteraction とポップアップの再生成が 2 回走る。どちらか一方に統一する（Update 側だけ残す方が簡単）。
- ESC メニューを開いた状態で ism が Targeting だと、ESC を押してもメニューが閉じず、先に選択がキャンセルされる。`escMenu` が開いているときは、まずメニューを閉じるようにする。

### B-12 オーバーレイ上の重なり順: 演出がメニューやリザルトの上に描かれる
- 場所: `View/BattleScreen.cs:443`（TurnBanner）、`459`（Played）、`479`（Popup）、`593`（FadeOutView の `SetParent(overlay)`）、`721`（CardMenu）
- これらはすべて `overlay` の末尾に追加されるので、ESC メニュー（EscMenuHost）や ResultPanel より手前に描かれる。どれも raycast は塞がないので操作はできるが、ESC メニューを開いた状態で CPU のターンバナーやカード使用演出がメニューの上に重なる。
- 修正: overlay の下に `fxLayer`（演出用）と `modalLayer`（EscMenu・Result 用）の 2 つの子を作り、modalLayer を常に最後の兄弟にする。

### B-13 同じフレームで作ったばかりの CardView の位置が、レイアウト前の値のまま使われる可能性がある
- 場所: `View/BattleScreen.cs:567-586`（SyncZone）、`389/408/484`（PopupAt）、`378`（Lunge の方向計算）
- HorizontalLayoutGroup による配置はキャンバス更新時に行われる。そのため、SyncZone で新しく作ったビューや並べ替えたビューを、同じフレーム内で `Root.position` から参照すると、古い位置（または行の中心）が返る。今のイベント順では、間に yield をはさむので顕在化しにくいが、壊れやすい作り。
- 修正: SyncZone でビューの生成や並べ替えがあったら、`LayoutRebuilder.ForceRebuildLayoutImmediate(row)` を呼ぶ。

### B-14 Shake の開始位置を毎回その場で取得しているため、演出が重なると位置がずれたまま戻らない
- 場所: `View/Tweener.cs:61-72`、呼び出しは `BattleScreen.cs:389,395`（CoroutineHost で投げっぱなし）
- 今は Popup の待ち時間（0.35〜0.45 秒）がシェイク時間（0.25〜0.3 秒）より長いので重ならない。しかし、待ち時間を変えたり連続ダメージの演出を足したりすると、シェイク中の位置が開始位置として取得され、リーダー枠や Body がずれたまま残る。
- 修正: Body や Leader の基準位置は固定値（Body は `Vector2.zero`、Leader は Place の値）を使って戻す。あるいは、対象ごとに実行中のシェイクを 1 つに制限する。

### B-15 PlayerSettings.SplashScreen.show=false は Personal ライセンスでは効かない
- 場所: `Editor/BuildTools.cs:38`
- Unity 2022.3 の Personal では「Made with Unity」スプラッシュを消せない（設定は無視される）。エラーにはならないが、ログに警告が出る場合がある。期待値として README や SPEC に書いておく。そのほかの PlayerSettings API（`SetScriptingBackend(BuildTargetGroup, …)`、`usePlayerLog`、`visibleInBackground`、`resizableWindow`、`fullScreenMode`）は、2022.3 では有効（BuildTargetGroup 版は 2023 以降で非推奨になるだけ）。

### B-16 バッチモードでのビルドについて（問題なしの確認と補足）
- `Editor/BuildTools.cs:17-41,56-86`: `EditorSceneManager.NewScene` と `SaveScene` はバッチモードでも動く。`EditorApplication.Exit(code)` が `-quit` より先に終了コードを返すので、build.bat の ERRORLEVEL も正しい。
- 補足: `CopyCredits` の失敗は Warning 扱いで、終了コードは 0 のまま。ライセンス同梱は配布の必須条件なので、OFL.txt や CC-BY-3.0.txt が無い場合は `code = 1` にすることを推奨する。

### B-17 manifest.json について（要確認）
- uGUI の Selectable は Animator（AnimationModule）を参照している。今の manifest には `com.unity.modules.animation` が無い。Unity 2022.3 では組み込みモジュールの依存が自動で解決されることが多いが、念のため `"com.unity.modules.animation": "1.0.0"` を追加しておくのが安全（追加してもコストはほぼゼロ）。そのほかの依存（ugui 1.0.0、ui、imgui、audio、imageconversion、screencapture）は足りている。

### B-18 そのほか細かい点
- `BattleScreen.cs:46` の `HintTurnsShown` と `Screens.cs:15` の `LastPlayerDeck` は使われていない（削除してよい）。
- AutoTest は、表示と状態のずれ（`BattleScreen.cs:328` の LogWarning）をエラーとして数えていない。BoardMirror の自己修復が起きたことはテストで検出すべきなので、`OnLog` で「表示と状態のずれ」を含むメッセージも `errors++` の対象にすることを推奨する。
- `CardView` の Body を持ち上げても（選択中に +26）、クリック判定はルートの範囲のまま。持ち上がった上端 26px はクリックに反応しない。実害は小さい。
- `ShowPopup`（`BattleScreen.cs:716`）は、CardMenu 状態で RefreshInteraction が呼ばれるたびにポップアップを Destroy して作り直す。ポップアップの内容は SelectedCard が変わったときしか変わらないので、そのときだけ作り直せばよい。

---

## 問題なしと確認した点
- 重なって表示される要素の raycast: Toast、TurnBanner、Played、Popup、FadeOut は、すべて `CanvasGroup.blocksRaycasts=false` または `raycastTarget=false` になっている。Text は既定で `raycastTarget=false`。Modal の Shade だけが意図どおりクリックを止める。
- Sprite.Create の border（Rounded 64px・半径 14・FullRect）に対して `Image.Type.Sliced` を自動設定している。Circle は border が 0 なので Simple のままで正しい。
- LayoutGroup の子（CardView ルート）は直接動かさず、Body だけを動かしている（SPEC §14 に準拠）。HLG は childControl=false なので、sizeDelta をそのまま使う。
- CoroutineHost 上で動くトゥイーンは、すべてラムダ内で Unity の null 判定をしている。そのため、画面を破棄しても MissingReferenceException は出ない。MainLoop・FadeOutView・Toast は BattleScreen 自身のコルーチンなので、画面と一緒に止まる。
- Resources のパス（`Fonts/MPLUS1p-Bold`、`CardArt/<key>`、`Credits`）は、実際のファイル配置と一致している。
- AudioClip.Create（44.1kHz・モノラル・stream=false）と SetData の使い方は正しい。AudioListener も 1 つだけ。
- ScreenCapture は WaitForEndOfFrame の後に呼んでいるので、Overlay キャンバスも写る。`Application.Quit(int)` の終了コードは Windows Standalone で `start /wait` に正しく渡る。
