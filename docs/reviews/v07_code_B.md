# v0.7a コードレビュー B（Unity エディタ拡張・C#・ビルド）

対象: Editor/PlayerAutoTest.cs・DevTools.cs・BuildTools.cs・EnergyCharge.EditorTools.asmdef、Scripts/Sim/*、Core/Validation.cs・GameVersion.cs、
View/Bootstrap.cs の Shot()、tools/dev/*.py・*.sh。仕様は PROPOSAL_v0.7 §9。行番号は今のファイルのもの。
前提として、PC での実行結果（T3 は 7 項目とも PASS、T2 は dotnet と CSV が一致）を受け取っている。

## 0. Round1・Round2 の必須条件の確認
| 条件 | 状態 |
|---|---|
| 1 Sim の API（SimConfig/SimResult、progress による中断）、不変条件・ミラー照合・PlayOne の移設、seed の振り方の維持、build_tests.sh への追加 | 満たす（SimGame.cs 37–66、BalanceSim.cs 25–66、check_all.sh の 5 段目で baseline と全行照合） |
| 2 T2: 進捗の間引きと finally、再現情報（ConditionHash）、Wilson 区間、3 段の判定、終了理由、先攻・後攻の勝率 | 満たす（DevTools.cs 150–158、BalanceSim.cs 89–137、SimReport.cs 49–50） |
| 3 T3: ポーリング、Lock、SessionState、Progress、タイムアウト 25 分、絶対パス、bat と同じ引数、BuildWindowsCore、P-1（修正版）、summary のファイル出力 | 満たす。ただし後始末に穴がある（§1） |
| 4 T5: BuildFailedException、Core.Validation、bundleVersion は Setup で反映し、ビルド前は照合だけ | 満たす（DevTools.cs 72–81、BuildTools.cs 41） |
| 6 D1・D2: manifest を期待値にする、台帳は一致した後に更新、cp の後に照合、待機、捨てファイルでのテスト | 満たす（verify_sync.py 64–72、sync_plan.py 60–72、test_sync.sh） |
| 7 D3: netstandard2.1 でのコンパイル、各段の OK/NG、終了コードの集約、資料の古さの警告 | 満たす（check_all.sh 27–32、78–79） |
| 8 D4: 許容誤差で比べる、SVG の保存 | 満たす（make_card_art.py --check・--offline） |

## 1. PlayerAutoTest.cs（T3）
- **[必須] B-1 Poll の中の例外で、Lock が永久に解けない（102–127）。**
  Evaluate（130–170）は File.ReadAllText と ReadAllLines を使っており、例外が出うる。たとえば、終了直後に player.log を UnityCrashHandler がまだ掴んでいる場合など。
  例外が出ると、Poll は update から毎秒例外を出し続け、Finish に到達しない。その結果、LockReloadAssemblies が解けず、スクリプトを直してもエディタを再起動するまで再コンパイルされなくなる。
  ```csharp
  static void Poll() { try { PollCore(); } catch (Exception e) { Finish(false, "内部エラー: " + e.Message, null); } }
  ```
  あわせて、BeginWait（92–100）で Lock の後に Progress.Start が失敗した場合に備えて、Lock を try/finally で守る。
- **[必須] B-2 リロードが実際に起きると、Lock を二重にかけ、解けないまま残りうる（39–51、95）。**
  `locked` は managed の static なので、リロードで false に戻る。一方、Lock の回数はエディタの native 側で数えている。
  待機中に、Lock では防げないリロードが起きると、次のことが起きる:
  - 再生モードに入る（ドメインリロードが有効な場合）、などがきっかけになる。
  - static コンストラクタが BeginWait でもう一度 Lock し、回数が 2 になる。
  - Finish で 1 回 Unlock しても 1 回分が残り、以後は再コンパイルされない。
  対策: `AssemblyReloadEvents.beforeAssemblyReload += () => { if (locked) { EditorApplication.UnlockReloadAssemblies(); locked = false; } };`
  これでリロード前に必ず解除し、static コンストラクタで改めて Lock する。
  さらに、待機中に再生モードに入れないよう、`EditorApplication.playModeStateChanged` で ExitingEditMode を検出し、`isPlaying=false` に戻して警告するのが安全。
- **[必須] B-3 リロードした後の再開で、PID の再利用を確かめていない（48）。**
  プレイヤーがすでに終わっていて、同じ PID が別のプロセスに割り当てられていると、そのプロセスを最大 25 分待つ。キャンセルやタイムアウトのときは、116 行目でそのプロセスを Kill してしまう。
  `proc.ProcessName == "EnergyChargeDuel"` かつ `proc.StartTime.ToUniversalTime()` が startUtc の ±10 秒以内であることを確かめ、違えば proc=null にする。
- [推奨] B-4 再開した場合（proc を GetProcessById で取った、または null）、ExitCode は取れないことがある。Mono では、自分で起動していないプロセスの ExitCode が例外になりうる。
  そのときは項目 1 で NG にせず、「取得できず → autotest_exitcode.txt で判定」と書く。今の 135 行目は、テストに合格していても FAIL になる。
- [推奨] B-5 Process を Dispose していない（177 の `proc = null`）。Finish の中で `proc.Dispose()` を呼ぶ。
  Kill（116）の後は `proc.WaitForExit(5000)` を呼び、ファイルが解放されてから Finish（評価はしない）に進む。
- [推奨] B-6 Progress のアイテムは native 側にあり、リロードしても残る。再開の BeginWait（96）は新しいアイテムを作るので、古いアイテムが「実行中」のまま残る
  （キャンセル用のコールバックは失われている）。progressId を SessionState に保存し、再開のときに `Progress.Exists(id)` なら `Progress.Remove(id)` する。
- [推奨] B-7 項目 7（151–168）で、スクショのファイルが 0 バイトかどうかを見ていない（C の P-1 ⑥）。また、report の `shot failed` の行を数えていない（Bootstrap.cs 423）。
  `new FileInfo(p).Length > 0` を確かめ、`shot failed` の行があれば NG にする。
  CaptureScreenshot は非同期だが、最後の Shot（human_start）の後に 0.5 秒以上待ってから終了しているので、今は間に合っている。
- [推奨] B-8 ProjectSetup.Setup（BuildTools.cs 23）の NewScene は、開いているシーンの未保存の変更を黙って捨てる。Run（60）の前に
  `if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;` を入れる（Round1 §3 の推奨）。
- [任意] B-9 batchmode では Finish（190）でエディタを終了しないので、`-executeMethod` で -quit を付けずに呼ぶと、エディタが終わらない。`if (Application.isBatchMode) EditorApplication.Exit(ok ? 0 : 1);` を足す。
- [任意] B-10 Run（57）に `EditorApplication.isCompiling` のチェックを足す。

## 2. DevTools.cs（T5・T2）
- [推奨] B-11 RunSim（136 → 143）を OnGUI のボタンの中で同期実行している。長い処理と進捗バーの後に OnGUI のレイアウトを続けると、
  「EndLayoutGroup: BeginLayoutGroup must be called first」が出ることがある。
  `if (GUILayout.Button(...)) { var c = chosen; EditorApplication.delayCall += () => RunSim(c); }` にするか、RunSim の後に `GUIUtility.ExitGUI()` を呼ぶ。
- [推奨] B-12 マイデッキの読み込み（106）のコメントは「読むだけ（書き込まない）」だが、DeckStore.EnsureInit は `.probe` を書いて消す（DeckStore.cs Probe）。
  さらに Load は、書きかけの tmp を `.old` に移したり、tmp から復旧したりする。プレイヤーを同時に起動していると、ユーザーのデータを動かす可能性がある（C の S-4）。
  `UserDeckCodec.Decode(File.ReadAllText(DeckStore のパス))` だけで読む関数を DeckStore に用意する（例: `ReadOnlySnapshot()`）。
  加えて、OnGUI のたびに Candidates() が DeckRules.Check を回している。結果をキャッシュし、「再読み込み」ボタンで更新する。
- [任意] B-13 Validate Project の BUNDLE_VERSION エラー（47）は、Setup の前なら出るのが仕様どおり。ダイアログに「Setup Project を実行」ボタンを付けると親切
  （`DisplayDialogComplex`）。

## 3. Sim・Core
- 問題なし。必須の指摘はない。
  - Mono で注意する API（リフレクションの GetRawConstantValue、SHA256.Create、Wilson の Math.Sqrt）は、netstandard2.1 の範囲内にある。
  - CSV の BOM は ToCsv で 1 回だけ付け、ReadCsv で外す（SimReport.cs 127、202）。エディタ側の書き込みは UTF8Encoding(false) で、修正は正しい。
  - 中断（BalanceSim.cs 66 の break と、外側のループの `!res.Cancelled`）は正しい。
- [任意] B-14 EnergyCharge.Sim.asmdef の includePlatforms が空なので、Sim はプレイヤーにも入る（View からは参照していないので、実害はない）。`["Editor"]` にすれば、配布物から外れる。
  dotnet と check_all はこの設定の影響を受けない。
- [任意] B-15 ConditionHash（BalanceSim.cs 142–168）に入る CPU の設定は、PlayThreshold だけ。CpuWeights を入れたら、その値もハッシュに含める（A の推奨-1 との約束）。

## 4. tools/dev
- [推奨] B-16 verify_sync.py の mtime の照合（55–61）が見ているのは、コンテナに読み戻したコピーの mtime で、PC 側の時刻ではない。
  `--prepare` で消しておかないと、古い読み戻しを区別できない。`--delete` を既定にし、消さない場合だけ `--keep` を指定する形にする（X-3）。
- [推奨] B-17 sync_plan.py の commit 用の JSON（78）に expectedMtimeMs が入っていない（X-5・Round1 §7）。台帳に PC 側の mtimeMs（stage の結果）を保存し、2 回目の転送から付ける。
- [推奨] B-18 DEFAULT_UPLOADS（sync_common.py 9）の `uploads/d/CardGameWork` は、接続しているフォルダの名前で決まる。
  実際の stagedPath と同じかを、1 回確かめて DEVELOPMENT.md に書く。違っていても、全部が「欠け」として NG になるので、安全側には倒れている。
- [任意] B-19 check_all.sh の 2 段目は、check_unity6.sh（net8 の参照）を使ったまま。1 段目で netstandard2.1 を確認しているので、今は実害がない。
  今後 T4 で System.IO.Compression を使う場合も、この段では検出できないので、その旨を DEVELOPMENT.md に書いておく。

## 判定
**条件付き承認。** 機能と、Round1・Round2 の必須条件は満たしている。**B-1〜B-3（T3 の後始末と、リロードしたときの安全性）を直したら、マージしてよい**。
直した後は、次の 3 点をエディタで確かめる:
- 待機中に再生モードに入ろうとすると止められる
- 待機中にキャンセルすると、Lock と Progress がどちらも残らない（再コンパイルが通る）
- player.log を開いたまま終了させても、Finish に到達する
[推奨] の B-4〜B-8、B-11、B-12、B-16、B-17 は、v0.7a の中で直すことを勧める。
