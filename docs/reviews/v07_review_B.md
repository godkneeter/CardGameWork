# v0.7 レビュー B（Unity エディタ拡張・C#・ビルド）

対象: docs/PROPOSAL_v0.7.md。参照: Assets/Editor/BuildTools.cs・EnergyCharge.EditorTools.asmdef、Scripts/*/asmdef、
View/Bootstrap.cs（AutoTestRunner）、dotnet/Tests/Program.cs、dotnet/build_tests.sh、harness/check_unity6.sh。
実測: コンテナの dotnet（CoreCLR）で `Tests.dll` を実行し、80 件 PASS、`Simulation: 6400 games in 9215 ms`（不変条件とミラーの照合を含む）。

## 1. EnergyCharge.Sim（noEngineReferences）の設計
全体として無理はない。Core と AI はすでに noEngineReferences になっており、静的な状態は CardDatabase・DeckRules・DeckDefinitions の
static readonly（初期化の後は読むだけ）しかない。GameRng は `new System.Random(seed)` を使う。Mono と .NET 8 は、seed を指定した
Random で同じ旧アルゴリズムを使うので、seed を固定すれば両方で同じ結果になる見込み（T2 の「dotnet と一致」で確認する）。

- [必須] **Sim の API は Console に依存させず、結果をオブジェクトで返す。** 今の RunSimulation は集計と Console 出力が混ざっている。分け方の例:
  ```csharp
  public sealed class SimConfig { public IList<DeckSpecLite> Decks; public int GamesPerPair; public int BaseSeed = 1000;
                                  public bool CheckInvariants = true; }
  public sealed class SimResult { public int[,] Wins, Games; public int Exceptions, DeckOuts, Draws, FirstWins, Decided; public long TurnSum;
                                  public List<string> ExceptionSamples; public bool Cancelled; }
  public static class BalanceSim {
      // progress(done,total) が false を返したら中断する。エディタと dotnet の両方からこれだけを呼ぶ
      public static SimResult Run(SimConfig c, Func<int,int,bool> progress = null);
  }
  ```
  dotnet の Program.cs は SimResult を今と同じ書式で出力するだけにする。「結果が変わらない」の確認は、標準出力の差分で行える。
- [必須] **CheckInvariants・Fingerprint・ミラーの照合（BoardMirror.Diff）も Sim に移す。** これらは今 Program.cs の中にある。
  Sim に移さないと、エディタ版はゲームを回すだけで照合をしないことになり、同じコードを使うという目的が半分しか達成されない。
  PlayOne（RunDeckSimulation 用）も Sim に入れ、RunSimulation と 1 か所にまとめる。
- [必須] **seed の振り方を仕様として固定する。** 今は `seed=1000` から i→j→k の順に ++ している。マイデッキを加えるとデッキの数 n が変わり、
  プリセット同士の組でも seed がずれる。T2 の「dotnet と一致」は、同じデッキの集合で比べると明記する。あるいは
  `seed = BaseSeed + hash(deckIdA, deckIdB, k)` のように組ごとに決まる seed に変える。ただし変えると既存のシミュレーションの数値が変わるので、
  §4 の「結果が変わらない」と両立させるなら、今の振り方のままにしておく。
- [必須] **build_tests.sh のソースに `$SRC/Sim` を加える**（今は `find $SRC/Core $SRC/AI` だけを渡している）。
- asmdef の案（Assets/Scripts/Sim/EnergyCharge.Sim.asmdef）:
  ```json
  { "name": "EnergyCharge.Sim", "references": ["EnergyCharge.Core","EnergyCharge.AI"],
    "includePlatforms": ["Editor"], "autoReferenced": false, "noEngineReferences": true }
  ```
  - [推奨] プレイヤーには不要なので `includePlatforms: ["Editor"]` にする。dotnet 側は asmdef を読まないので影響はない。
  - [必須] EnergyCharge.EditorTools.asmdef の references に "EnergyCharge.Sim" を加える。
- [推奨] CSV・md に出す数値は `ToString("F1", CultureInfo.InvariantCulture)` にそろえる。エディタと dotnet で文字列が一致し、比較しやすくなる。

## 2. エディタでの同期実行と中断（T2）
- 長さの見積もり: dotnet では 6400 戦が 9.2 秒。エディタの Mono は CoreCLR より 2〜3 倍遅いと見ると（推定）、プリセット 4 種で 1 組 400 戦なら
  20〜30 秒、マイデッキを加えて 6 デッキなら 1 分前後かかる。同期実行でも許容できるが、既定値は 1 組 100 戦を勧める。
- [必須] 進捗バーは毎試合ではなく、間引いて更新する。また finally で必ず消す。
  ```csharp
  var sw = Stopwatch.StartNew(); long last = -1000;
  try {
      result = BalanceSim.Run(cfg, (done, total) => {
          if (sw.ElapsedMilliseconds - last < 100) return true;   // 約 100ms ごと
          last = sw.ElapsedMilliseconds;
          return !EditorUtility.DisplayCancelableProgressBar("Balance Simulation", $"{done}/{total}", (float)done / total);
      });
  } finally { EditorUtility.ClearProgressBar(); }
  ```
  キャンセルは試合の区切りでしか効かない（1 試合は数 ms なので十分）。キャンセルしたときは、途中までの結果に Cancelled=true を付けて表示する。
  ファイルには保存しないか、名前に `_partial` を付ける。前回との差分の比較では、partial を除く。
- [推奨] 例外が出ても続行する。今と同じく例外数を数え、最初の 5 件のスタックを残す。続行しないと、1 件の例外で長い計算がすべて無駄になる。
- [任意] Sim はエンジンを参照しないので `Task.Run` でワーカースレッドに出し、EditorApplication.update で終わるのを待つこともできる（エディタが止まらない）。
  その場合は AssemblyReloadEvents.beforeAssemblyReload で CancellationToken を立てる。今回は同期実行で十分。

## 3. T3 ビルド＋ビルド版の AutoTest
- [必須] **`Process.WaitForExit()` でメインスレッドを止めない。** 次のように組む。
  ```csharp
  var psi = new ProcessStartInfo(exe, args) { UseShellExecute = false, WorkingDirectory = Root, CreateNoWindow = false };
  proc = Process.Start(psi); SessionState.SetInt("EC.T3.pid", proc.Id); SessionState.SetString("EC.T3.start", DateTime.UtcNow.ToString("o"));
  EditorApplication.LockReloadAssemblies();          // 待っている間はドメインリロードを止める
  EditorApplication.update += Poll;
  void Poll() {
      if (proc.HasExited) { Finish(proc.ExitCode); return; }
      if (elapsed > timeout) { proc.Kill(); Finish(-1); return; }
      // キャンセルはモーダルにしない: Progress API を使う
  }
  // Finish の中で必ず: update -= Poll; EditorApplication.UnlockReloadAssemblies(); Progress.Remove(id);
  ```
  - 待っている間の表示は `DisplayCancelableProgressBar` より、`UnityEditor.Progress.Start` と `Progress.RegisterCancelCallback(id, () => { proc.Kill(); return true; })`
    の方がよい。進捗バーを update の中で毎フレーム出すと、20 分間エディタの操作がほぼできなくなる。
  - ドメインリロードへの対策: 基本は LockReloadAssemblies で止める（Lock と Unlock は対にして、例外が出ても Unlock する）。それでもリロードが起きたときや、
    エディタを再起動したときのために、`[InitializeOnLoad]` で SessionState の pid を読み、`Process.GetProcessById(pid)` で取り直して
    ポーリングを再開する。プロセスが見つからないときは、autotest_exitcode.txt を読んで結果を出す。
- [必須] **タイムアウト（20 分）をウォッチドッグ（AutoTestRunner.Update の 1200 秒）より長くする。** 今は同じ長さなので、どちらが先に止めるか決まらない。
  エディタ側を 25 分にし、ウォッチドッグの「終了コード 2」をエディタで受け取れるようにする。
- [必須] **パスはすべて絶対パスにし、tools/run_autotest.bat と同じ引数を渡す。** 案の `-shotdir logs/autotest_player` は相対パスなので、
  プレイヤーの作業ディレクトリ次第で、どこに書かれるか変わる。`Path.Combine(Root, "logs", "autotest_player")` を渡す。
  `-games 2 -screen-width 1600 -screen-height 900 -screen-fullscreen 0` も bat に合わせる。起動前に、前回の autotest_exitcode.txt と *.png を消す。
- [必須] 結果は ExitCode と autotest_exitcode.txt の両方で判定する。値が食い違ったら、ファイルの値を優先し、食い違ったことも表示する。
  要約には autotest_report.txt の `errors=`・`elapsed=` の行と、`FAIL`・`ERROR` を含む行（最大 10 行）を出す。
- [必須] **BuildScript.BuildWindows を「結果を返す関数」と「メニュー/バッチ用の入口」に分ける。** 今は `void` で、終了コードは batchmode の
  `EditorApplication.Exit` にしか渡らない。`public static bool BuildWindowsCore(out string message)` を作り、T3 はそれを呼ぶ。
- [推奨] ProjectSetup.Setup は `EditorSceneManager.NewScene` で開いているシーンを捨てる。T3 の最初に `EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()` を呼ぶ。

## 4. T4 配布パッケージ（zip）
- [必須] **`ZipFile.CreateFromDirectory` ではなく `ZipArchive` を使う。**
  - 除外（UserDecks・logs・*.pdb・`*_BurstDebugInformation_DoNotShip`・autotest_* ）と、追加（README_PLAYER.txt）を、1 ファイルずつ決めたい。
    CreateFromDirectory は、フォルダをまるごと入れることしかできない。
  - ZipFile は System.IO.Compression.FileSystem.dll にあり、エディタのアセンブリが .NET Framework のプロファイルでコンパイルされると、既定では参照されない
    （「ZipFile が見つからない」という既知の問題）。ZipArchive は System.IO.Compression.dll にある。
  ```csharp
  using (var fs = new FileStream(zipPath, FileMode.Create))
  using (var za = new ZipArchive(fs, ZipArchiveMode.Create)) {
      foreach (var f in files) {                       // 除外を済ませた一覧（並び順を固定する）
          string name = rel(f).Replace('\\', '/');      // 区切りは必ず '/'
          var e = za.CreateEntry(name, System.IO.Compression.CompressionLevel.Optimal);
          using (var es = e.Open()) using (var src = File.OpenRead(f)) src.CopyTo(es);
      }
  }
  ```
- [必須] **System.IO.Compression は、PC の Unity で最初にコンパイルできるか確かめる。** check_unity6.sh は net8 の参照でコンパイルするので、
  コンテナで通っても Unity で通るとは限らない。通らないときは、Assets/Editor/csc.rsp に `-r:System.IO.Compression.dll` を書く。
- [推奨] manifest の SHA-256 は `SHA256.Create()` で、zip の中身（エントリごと）と zip 本体の両方について出す。zip を置く releases/ は Build_Unity6 の外にする（案のとおり）。
- [推奨] ビルドの成果物が古くないか確かめる。Build_Unity6/EnergyChargeDuel.exe の更新時刻が最新のビルドより古ければ、警告するか、ビルドからやり直す。

## 5. T5 ビルド前の検証と GameVersion
- [必須] 失敗させる方法:
  ```csharp
  class PreBuildValidation : IPreprocessBuildWithReport {
      public int callbackOrder => 0;
      public void OnPreprocessBuild(BuildReport report) {
          var r = ProjectValidator.Run();
          foreach (var w in r.Warnings) Debug.LogWarning("[Validate] " + w);
          if (r.Errors.Count > 0) throw new BuildFailedException("検証エラー " + r.Errors.Count + " 件:\n" + string.Join("\n", r.Errors));
      }
  }
  ```
  BuildFailedException 以外の例外や、Debug.LogError だけでは、確実にビルドを止められない。BuildWindows 側では、`summary.result == BuildResult.Failed` に
  なることと、batchmode で終了コードが 1 になることを、§4 の T5 のテストで確認する。
- [必須] ProjectValidator は UnityEditor に依存する部分（Resources の存在確認には `File.Exists` で足りる）を最小にする。パスは BuildScript.Root を基準にする。
  検証の本体（カード ID の重複、効果文が空、DeckRules）は、Core だけで書けるので Sim か dotnet のテストにも入れる。そうすれば check_all.sh でも同じ検証が回る。
- [必須] **GameVersion を PlayerSettings に反映する時機:** ProjectSetup.Setup の中で `PlayerSettings.bundleVersion = GameVersion.Number;` とする
  （BuildWindows が BuildPlayer の前に必ず呼ぶ）。OnPreprocessBuild の中で PlayerSettings を書き換えるのは避け、そこでは一致しているかを検証するだけにする
  （不一致ならエラー）。タイトル表記は Application.version ではなく `GameVersion.Number` を直接参照する（エディタ再生でも同じ値が出る）。
- [推奨] GameVersion は Core に `public static class GameVersion { public const string Number = "0.7.0"; }` として置く（const は参照側に埋め込まれるが、
  全アセンブリが同時に再コンパイルされるので問題ない）。

## 6. .NET Standard 2.1 の互換
- [必須] **D3 で、Core・AI・Sim を netstandard2.1 の参照だけでコンパイルする。** check_unity6.sh は `NS=` を定義しているのに使っておらず、net8 の参照を渡している（R-1）。
  そのため `Random.Shared`、`string.Contains(char, StringComparison)`などの net8 だけにある API が、気づかれずに混入しうる。
  build_tests.sh も net8 の参照なので、テストは net8 のまま回し、それとは別に `-r:$NS/netstandard.dll` だけで Core・AI・Sim をコンパイルする段を設ける。
- [必須] C# 9 の `init` アクセサーと record は、netstandard2.1 に IsExternalInit が無いので使わない（Unity でも同じ）。Sim の設定クラスは普通のフィールドにする。
- [推奨] Editor と View のコンパイルは、netstandard.dll と refs6（UnityEditor.dll・UnityEngine.*）で行う。refs6 に UnityEditor.dll があることは確認済み。

## 7. D1〜D3（台帳方式）
- 台帳方式は妥当（git が無い環境で、変更の検出と照合を sha256 で行う）。ただし次の点を決めておく。
- [必須] **台帳を更新するのは D2 の照合が一致した後だけにする。** D1（計画）の時点で更新すると、転送に失敗しても「送ったこと」になり、W6 の事故を見逃す。
  台帳は「PC に正しく届いたと確認できた状態」を記録するものとする。
- [必須] D2 は stage した直後に読むと、古い内容が見えることがある（device_stage_files の仕様）。不一致なら 1 回だけ待ってから読み直し、それでも不一致なら NG とする。
  また、commit には `expectedMtimeMs` を使い、ユーザーが PC 側で編集したファイルを上書きしないようにする。
- [推奨] D1・D2 はコンテナの中だけで動けばよい（stage すればファイルはコンテナに来る）。「PC でも同じ物を持つ」は、PC に Python がある前提になるので外す。
  置くのは docs と同じ扱いの写しだけにする。
- [推奨] 台帳から除外するもの: Library/・Temp/・Logs/・obj/・Build*/・releases/・logs/・*.meta の扱い（Unity が作る .meta はコンテナに無い）。
  キーは Root からの相対パスにし、区切りは '/' にそろえる。
- [推奨] D3 は `set -e` にしない。各段の終了コードを集め、`OK/NG 段名 (所要秒)` を出し、1 つでも NG なら最後に exit 1 とする。
  Unity でしか分からないこと（System.IO.Compression、ZipFile）は D3 では検出できないと、DEVELOPMENT.md に書いておく。

## 8. その他
- [任意] T1 の CSV は UTF-8 の BOM 付きにする（Excel で文字化けしない）。
- [任意] T2 の「前回との差分」は、前回のファイルを探すのではなく、`logs/balance/last.json` に保存した前回の結果と比べる。

## 判定
**条件付き承認。** Sim の切り出しと T1〜T5 の構成は妥当。実装の前に、[必須] を反映すること。特に次の 5 点。
- Sim の API の分離（照合を含めて移す）
- T3 の非ブロッキングの待ち方（タイムアウトはウォッチドッグより長く、パスは絶対パス）
- T4 は ZipArchive を使い、Unity でコンパイルできることを確認する
- T5 の BuildFailedException と、GameVersion を反映する時機
- D3 の netstandard2.1 でのコンパイルと、台帳を更新する時機
