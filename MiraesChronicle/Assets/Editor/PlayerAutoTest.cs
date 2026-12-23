using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using UnityEditor;
using Debug = UnityEngine.Debug;

namespace EnergyCharge.EditorTools
{
    /// <summary>
    /// T3: ビルド → ビルド版の自動テスト → 7 項目で合否判定（v0.7 §9.4）。
    /// 待機は EditorApplication.update のポーリング（エディタを固めない）。待機中はアセンブリのリロードを止める。
    /// </summary>
    [InitializeOnLoad]
    public static class PlayerAutoTest
    {
        const string KeyPid = "EnergyCharge.T3.Pid";
        const string KeyStart = "EnergyCharge.T3.StartTicks";
        /// <summary>今回のビルドの GUID（v0.7b: summary.txt の build: 行。リロードをまたいでも残す）。</summary>
        const string KeyGuid = "EnergyCharge.T3.BuildGuid";
        /// <summary>RunBatch から始めたか（MC-20261223-04: 終わったらエディタを終了コードつきで閉じる。リロードをまたいでも残す）。</summary>
        const string KeyBatch = "EnergyCharge.T3.Batch";
        const double TimeoutMinutes = 25;
        /// <summary>「NullReferenceException: …」「System.IO.IOException: …」のような例外の先頭行。</summary>
        static readonly Regex ExceptionLine = new Regex(@"^\s*([A-Za-z_][\w]*\.)*[A-Za-z_]\w*Exception: ", RegexOptions.CultureInvariant);

        static Process proc;
        static int pid;
        static DateTime startUtc;
        static int progressId = -1;
        static bool cancelRequested;
        static bool locked;
        static double lastPoll;
        static bool reattached;

        public static string ShotDir { get { return Path.Combine(BuildScript.Root, "logs", "autotest_player"); } }
        public static string PlayerLog { get { return Path.Combine(BuildScript.Root, "logs", "player.log"); } }
        public static string SummaryPath { get { return Path.Combine(ShotDir, "summary.txt"); } }
        public static bool Running { get { return pid > 0; } }

        static PlayerAutoTest()
        {
            // ドメインリロード後（例: 想定外のリロード）に待機を再開する
            int saved = SessionState.GetInt(KeyPid, 0);
            if (saved <= 0) return;
            long ticks;
            if (!long.TryParse(SessionState.GetString(KeyStart, "0"), NumberStyles.Integer, CultureInfo.InvariantCulture, out ticks)) ticks = 0;
            pid = saved;
            startUtc = new DateTime(ticks, DateTimeKind.Utc);
            proc = null;
            try
            {
                var p = Process.GetProcessById(pid);
                // PID の再利用対策: プロセス名と開始時刻で本人確認する
                bool same = p.ProcessName.Equals("ミラエス・クロニクル", StringComparison.OrdinalIgnoreCase)
                            && Math.Abs((p.StartTime.ToUniversalTime() - startUtc).TotalSeconds) < 30;
                if (same) proc = p; else p.Dispose();
            }
            catch (Exception) { proc = null; }
            reattached = true;
            Debug.Log("[EnergyCharge][T3] リロード後に待機を再開します pid=" + pid + (proc == null ? "（プロセスは終了済み）" : ""));
            BeginWait();
        }

        [MenuItem("EnergyCharge/Build + Player AutoTest")]
        public static void Run()
        {
            if (Running) { EditorUtility.DisplayDialog("Player AutoTest", "すでに実行中です。", "OK"); return; }
            if (EditorApplication.isPlayingOrWillChangePlaymode) { EditorUtility.DisplayDialog("Player AutoTest", "再生モードを終了してから実行してください。", "OK"); return; }

            if (!UnityEditor.SceneManagement.EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return; // 保存の確認でキャンセルされたら中止
            string error;
            SessionState.EraseString(KeyGuid);
            if (!BuildScript.BuildWindowsCore(out error))
            {
                Finish(false, "ビルドに失敗しました: " + error, null);
                return;
            }
            SessionState.SetString(KeyGuid, BuildScript.LastBuildGuid ?? "");

            // 前回の結果で誤って合格しないよう、先に消す
            try
            {
                Directory.CreateDirectory(ShotDir);
                foreach (var f in Directory.GetFiles(ShotDir)) File.Delete(f);
                if (File.Exists(PlayerLog)) File.Delete(PlayerLog);
            }
            catch (Exception e) { Finish(false, "前回の結果を消せません: " + e.Message, null); return; }

            string exe = Path.Combine(BuildScript.Root, BuildScript.OutputFolder, "ミラエス・クロニクル.exe");
            string args = "-autotest -games 2 -shotdir \"" + ShotDir + "\" -logFile \"" + PlayerLog + "\" -screen-fullscreen 0 -screen-width 1600 -screen-height 900";
            try
            {
                var psi = new ProcessStartInfo(exe, args) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(exe) };
                startUtc = DateTime.UtcNow;
                proc = Process.Start(psi);
                pid = proc.Id;
            }
            catch (Exception e) { Finish(false, "ビルド版を起動できません: " + e.Message, null); return; }

            SessionState.SetInt(KeyPid, pid);
            SessionState.SetString(KeyStart, startUtc.Ticks.ToString(CultureInfo.InvariantCulture));
            Debug.Log("[EnergyCharge][T3] 起動: " + exe + " " + args);
            BeginWait();
        }

        /// <summary>
        /// -executeMethod EnergyCharge.EditorTools.PlayerAutoTest.RunBatch（MC-20261223-04: tools/dev/pipeline.ps1 から使う）。
        /// 中身はメニューと同じ T3。終了を EditorApplication.update で待つので、コマンドラインに -quit を付けないこと。
        /// 終わると Finish が終了コード（合格 0・不合格 1）でエディタを閉じる。
        /// </summary>
        public static void RunBatch()
        {
            if (!UnityEngine.Application.isBatchMode) { Run(); return; }
            SessionState.SetBool(KeyBatch, true);
            try { Run(); }
            catch (Exception e) { Finish(false, "例外: " + e.Message, null); return; }
            // 待機に入らず Finish も通らなかったとき（保存の確認で中止など）に、バッチのまま残らないようにする
            if (!Running && SessionState.GetBool(KeyBatch, false)) Finish(false, "自動テストを始められませんでした", null);
        }

        static void BeginWait()
        {
            cancelRequested = false;
            AssemblyReloadEvents.beforeAssemblyReload -= OnBeforeReload;
            AssemblyReloadEvents.beforeAssemblyReload += OnBeforeReload;
            EditorApplication.playModeStateChanged -= OnPlayMode;
            EditorApplication.playModeStateChanged += OnPlayMode;
            if (!locked) { EditorApplication.LockReloadAssemblies(); locked = true; }
            progressId = Progress.Start("Player AutoTest", "ビルド版で CPU 同士の自動テストを実行中（操作しないでください）", Progress.Options.Indefinite);
            Progress.RegisterCancelCallback(progressId, () => { cancelRequested = true; return true; });
            EditorApplication.update -= Poll;
            EditorApplication.update += Poll;
        }

        static void OnBeforeReload()
        {
            // リロードが起きる場合は Lock を解いておく（リロード後に static コンストラクタが取り直す）
            if (locked) { EditorApplication.UnlockReloadAssemblies(); locked = false; }
            if (progressId >= 0 && Progress.Exists(progressId)) { Progress.Remove(progressId); progressId = -1; }
        }

        static void OnPlayMode(PlayModeStateChange s)
        {
            if (s == PlayModeStateChange.ExitingEditMode && Running)
            {
                EditorApplication.isPlaying = false;
                Debug.LogWarning("[EnergyCharge][T3] ビルド版の自動テスト中は再生モードに入れません");
            }
        }

        static void Poll()
        {
            try { PollCore(); }
            catch (Exception e) { Finish(false, "判定中に例外: " + e.Message, null); } // どんな例外でも Lock を解く
        }

        static void PollCore()
        {
            double now = EditorApplication.timeSinceStartup;
            if (now - lastPoll < 1.0) return;
            lastPoll = now;

            bool exited;
            try { exited = proc == null || proc.HasExited; } catch (Exception) { exited = true; }
            double minutes = (DateTime.UtcNow - startUtc).TotalMinutes;
            if (progressId >= 0) Progress.SetDescription(progressId, "経過 " + minutes.ToString("0.0", CultureInfo.InvariantCulture) + " 分（上限 " + TimeoutMinutes + " 分）");

            if (!exited && (cancelRequested || minutes > TimeoutMinutes))
            {
                string why = cancelRequested ? "キャンセルされました" : "タイムアウト（" + TimeoutMinutes + " 分）";
                try { proc.Kill(); } catch (Exception) { }
                Finish(false, why, null);
                return;
            }
            if (!exited) return;

            int? code = null;
            try { if (proc != null) code = proc.ExitCode; } catch (Exception) { code = null; }
            if (!code.HasValue && reattached)
            {
                // リロード後で終了コードを取れない場合は autotest_exitcode.txt で代用する
                string t = Path.Combine(ShotDir, "autotest_exitcode.txt");
                int v; if (File.Exists(t) && int.TryParse(File.ReadAllText(t).Trim(), out v)) code = v;
            }
            var lines = new List<string>();
            bool ok = Evaluate(code, lines);
            Finish(ok, ok ? "合格" : "不合格", lines);
        }

        /// <summary>合格条件 7 項目（§9.4）。lines に各項目の結果を書く。</summary>
        public static bool Evaluate(int? exitCode, List<string> lines)
        {
            bool all = true;
            Action<bool, string> chk = (c, s) => { lines.Add((c ? "OK  " : "NG  ") + s); if (!c) all = false; };

            chk(exitCode.HasValue && exitCode.Value == 0, "1. 終了コード 0（実際: " + (exitCode.HasValue ? exitCode.Value.ToString(CultureInfo.InvariantCulture) : "取得できず") + "）");

            string exitTxt = Path.Combine(ShotDir, "autotest_exitcode.txt");
            string ec = File.Exists(exitTxt) ? ReadShared(exitTxt).Trim() : "(なし)";
            chk(ec == "0", "2. autotest_exitcode.txt = 0（実際: " + ec + "）");

            string reportPath = Path.Combine(ShotDir, "autotest_report.txt");
            bool fresh = File.Exists(reportPath) && File.GetLastWriteTimeUtc(reportPath) >= startUtc.AddSeconds(-2);
            chk(fresh, "3. report が今回の実行で作られた");
            string report = File.Exists(reportPath) ? ReadShared(reportPath) : "";

            chk(report.Contains("errors=0"), "4. report に errors=0");
            bool noBad = report.IndexOf("WATCHDOG", StringComparison.Ordinal) < 0 && report.IndexOf("FAIL", StringComparison.Ordinal) < 0
                         && report.IndexOf("shot failed", StringComparison.Ordinal) < 0;
            chk(noBad, "5. report に WATCHDOG / FAIL / shot failed が無い");
            chk(report.Contains("fallback=False"), "6. フォントの代替なし（fallback=False）");

            var missing = new List<string>();
            int shots = 0;
            foreach (var raw in report.Split('\n'))
            {
                string l = raw.Trim();
                if (!l.StartsWith("shot: ", StringComparison.Ordinal)) continue;
                shots++;
                string name = l.Substring(6).Trim();
                var fp = Path.Combine(ShotDir, name);
                if (!File.Exists(fp) || new FileInfo(fp).Length == 0) missing.Add(name);
            }
            int exLines = 0;
            if (File.Exists(PlayerLog))
            {
                foreach (var raw in ReadShared(PlayerLog).Split('\n'))
                    if (ExceptionLine.IsMatch(raw)) exLines++;
            }
            chk(shots > 0 && missing.Count == 0 && exLines == 0,
                "7. スクショ " + shots + " 枚がすべて実在（不足 " + missing.Count + (missing.Count > 0 ? ": " + string.Join(", ", missing.ToArray()) : "") + "）、player.log の例外行 " + exLines);
            return all;
        }

        /// <summary>
        /// 終了直後のプレイヤーがまだ握っているファイルも読めるよう、共有モードで開き、失敗したら少し待って再試行する。
        /// </summary>
        static string ReadShared(string path)
        {
            Exception last = null;
            for (int i = 0; i < 6; i++)
            {
                try
                {
                    using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                    using (var sr = new StreamReader(fs, Encoding.UTF8, true))
                        return sr.ReadToEnd();
                }
                catch (IOException e) { last = e; System.Threading.Thread.Sleep(500); }
            }
            throw last;
        }

        static void Finish(bool ok, string headline, List<string> lines)
        {
            EditorApplication.update -= Poll;
            AssemblyReloadEvents.beforeAssemblyReload -= OnBeforeReload;
            EditorApplication.playModeStateChanged -= OnPlayMode;
            try { if (progressId >= 0 && Progress.Exists(progressId)) Progress.Finish(progressId, ok ? Progress.Status.Succeeded : Progress.Status.Failed); } catch (Exception) { }
            progressId = -1;
            if (locked) { EditorApplication.UnlockReloadAssemblies(); locked = false; }
            try { if (proc != null) proc.Dispose(); } catch (Exception) { }
            pid = 0; proc = null; reattached = false;
            string guid = SessionState.GetString(KeyGuid, "");
            SessionState.EraseInt(KeyPid);
            SessionState.EraseString(KeyStart);
            SessionState.EraseString(KeyGuid);

            var sb = new StringBuilder();
            sb.AppendLine("Player AutoTest " + (ok ? "PASS" : "FAIL") + " : " + headline);
            sb.AppendLine("time: " + DateTime.Now.ToString("yyyy/MM/dd HH:mm:ss", CultureInfo.InvariantCulture) + "  version: " + MiraesChronicle.Core.GameVersion.Number);
            // v0.7b: T4 は logs/last_build.txt の guid とこの行を照合する（更新日時では判定しない）
            sb.AppendLine(MiraesChronicle.Sim.ReleaseRules.SummaryBuildLine(string.IsNullOrEmpty(guid) ? "(none)" : guid));
            if (lines != null) foreach (var l in lines) sb.AppendLine(l);
            sb.AppendLine("report: " + Path.Combine(ShotDir, "autotest_report.txt"));
            sb.AppendLine("player.log: " + PlayerLog);
            string text = sb.ToString();
            try { Directory.CreateDirectory(ShotDir); File.WriteAllText(SummaryPath, text, new UTF8Encoding(false)); } catch (Exception) { }
            if (ok) Debug.Log("[EnergyCharge][T3] " + text); else Debug.LogError("[EnergyCharge][T3] " + text);
            if (!UnityEngine.Application.isBatchMode)
                EditorUtility.DisplayDialog(ok ? "Player AutoTest：合格" : "Player AutoTest：不合格", text, "OK");
            else if (SessionState.GetBool(KeyBatch, false))
            {
                SessionState.EraseBool(KeyBatch);
                EditorApplication.Exit(ok ? 0 : 1);
            }
        }
    }
}
