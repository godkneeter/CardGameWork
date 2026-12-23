using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using MiraesChronicle.Core;
using MiraesChronicle.Sim;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace EnergyCharge.EditorTools
{
    /// <summary>T5: プロジェクト検証（メニューとビルド前の自動チェック）。判定本体は Core.ProjectValidator。</summary>
    public static class ProjectValidation
    {
        static string Root { get { return BuildScript.Root; } }
        static string P(string rel) { return Path.Combine(Root, rel.Replace('/', Path.DirectorySeparatorChar)); }
        static string R(string path) { return File.Exists(path) ? File.ReadAllText(path, Encoding.UTF8) : null; }

        public static ValidationInput CollectInput()
        {
            string artDir = Path.Combine(Application.dataPath, "Resources", "CardArt");
            string licDir = P("docs/licenses");
            return new ValidationInput
            {
                CardArtFiles = Directory.Exists(artDir) ? Directory.GetFiles(artDir).Where(f => !f.EndsWith(".meta", StringComparison.OrdinalIgnoreCase)).Select(Path.GetFileName).ToList() : new List<string>(),
                ArtManifest = R(P("docs/art_manifest.tsv")),
                CreditsHeader = R(P("docs/credits_header.txt")),
                CreditsTxt = R(P("docs/CREDITS.txt")),
                CreditsMd = R(P("docs/CREDITS.md")),
                CreditsResources = R(Path.Combine(Application.dataPath, "Resources", "Credits.txt")),
                ProjectVersion = R(Path.GetFullPath(Path.Combine(Application.dataPath, "..", "ProjectSettings", "ProjectVersion.txt"))),
                Changelog = R(P("docs/CHANGELOG.md")),
                FontExists = File.Exists(Path.Combine(Application.dataPath, "Resources", "Fonts", "MPLUS1p-Bold.ttf")),
                Licenses = Directory.Exists(licDir) ? Directory.GetFiles(licDir).Select(Path.GetFileName).ToList() : new List<string>(),
            };
        }

        /// <summary>検証してログに出す。bundleVersion と GameVersion の一致もここで見る。</summary>
        public static List<ValidationIssue> RunAndLog()
        {
            var issues = ProjectValidator.Run(CollectInput());
            if (PlayerSettings.bundleVersion != GameVersion.Number)
                issues.Add(new ValidationIssue(true, "BUNDLE_VERSION", "PlayerSettings.bundleVersion（" + PlayerSettings.bundleVersion + "）が GameVersion.Number（" + GameVersion.Number + "）と違います。EnergyCharge > Setup Project を実行してください"));
            foreach (var i in issues)
            {
                string line = "[EnergyCharge][Validate] " + i;
                if (i.IsError) Debug.LogError(line); else Debug.LogWarning(line);
            }
            int e = issues.Count(i => i.IsError), w = issues.Count - e;
            Debug.Log("[EnergyCharge][Validate] エラー " + e + " 件、警告 " + w + " 件");
            return issues;
        }

        [MenuItem("EnergyCharge/Validate Project")]
        public static void Menu()
        {
            var issues = RunAndLog();
            int e = issues.Count(i => i.IsError);
            var sb = new StringBuilder();
            sb.AppendLine(e == 0 ? "エラーはありません。" : "エラーが " + e + " 件あります（ビルドは止まります）。");
            foreach (var i in issues.Take(15)) sb.AppendLine("・" + i);
            if (issues.Count > 15) sb.AppendLine("…ほか " + (issues.Count - 15) + " 件（Console を参照）");
            EditorUtility.DisplayDialog("Validate Project", sb.ToString(), "OK");
        }

        /// <summary>
        /// -executeMethod EnergyCharge.EditorTools.ProjectValidation.ValidateBatch（MC-20261223-04: tools/dev/pipeline.ps1 から使う）。
        /// ダイアログを出さず、エラー 0 件なら終了コード 0 で返す。内訳はログの [EnergyCharge][Validate] の行。
        /// </summary>
        public static void ValidateBatch()
        {
            int code = 1;
            try { code = RunAndLog().Any(i => i.IsError) ? 1 : 0; }
            catch (Exception e) { Debug.LogError("[EnergyCharge][Validate] 例外: " + e); }
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }
    }

    /// <summary>ビルド前に検証し、エラーがあればビルドを止める。</summary>
    public sealed class ValidateBeforeBuild : IPreprocessBuildWithReport
    {
        public int callbackOrder { get { return 0; } }

        public void OnPreprocessBuild(BuildReport report)
        {
            var issues = ProjectValidation.RunAndLog();
            int e = issues.Count(i => i.IsError);
            if (e > 0) throw new BuildFailedException("[EnergyCharge][Validate] 検証エラー " + e + " 件のためビルドを中止しました（EnergyCharge > Validate Project で詳細）");
        }
    }

    /// <summary>T2: バランスシミュレーション（同期実行・中断可）。正本は dotnet の結果、エディタは手早い確認用。</summary>
    public sealed class BalanceSimWindow : EditorWindow
    {
        readonly Dictionary<string, bool> selected = new Dictionary<string, bool>();
        int games = 100;
        int seed = 12345;
        /// <summary>v0.7b: 組ごとの seed（SeedMode.PerPair）。既定は通し（Sequential。baseline と同じ）。</summary>
        bool perPairSeed;
        string lastText = "";
        string lastPath = "";
        Vector2 scroll;

        static string OutDir { get { return Path.Combine(BuildScript.Root, "logs", "balance"); } }

        [MenuItem("EnergyCharge/Tools/Balance Simulation")]
        public static void Open() { GetWindow<BalanceSimWindow>("Balance Simulation").minSize = new Vector2(560, 480); }

        List<SimDeck> Candidates()
        {
            var list = new List<SimDeck>();
            foreach (var d in DeckDefinitions.All) list.Add(SimDeck.FromPreset(d));
            try
            {
                // マイデッキ（有効なものだけ）。ユーザーの保存先を読むだけ（.probe の作成や復旧処理はしない）
                foreach (var u in MiraesChronicle.View.DeckStore.PeekUserDecks())
                    if (DeckRules.Check(u.Cards).IsValid) list.Add(new SimDeck("user:" + u.Id, "マイ:" + u.Name, u.Cards));
            }
            catch (Exception e) { Debug.LogWarning("[EnergyCharge][Sim] マイデッキを読めません: " + e.Message); }
            return list;
        }

        void OnGUI()
        {
            EditorGUILayout.LabelField("CPU 同士の総当たり（先後入れ替え）で勝率を測ります。", EditorStyles.wordWrappedLabel);
            var cands = Candidates();
            EditorGUILayout.LabelField("対象デッキ", EditorStyles.boldLabel);
            foreach (var d in cands)
            {
                bool on;
                if (!selected.TryGetValue(d.Id, out on)) on = !d.Id.StartsWith("user:", StringComparison.Ordinal);
                selected[d.Id] = EditorGUILayout.ToggleLeft(d.Name + "（" + d.Id + "）", on);
            }
            EditorGUILayout.Space();
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Toggle(games == 100, "速い確認（1組100戦）", "Button")) games = 100;
                if (GUILayout.Toggle(games == 400, "判断用（1組400戦）", "Button")) games = 400;
            }
            games = Mathf.Clamp(EditorGUILayout.IntField("1組あたりの試合数", games), 2, 2000);
            seed = EditorGUILayout.IntField("seed", seed);
            perPairSeed = EditorGUILayout.ToggleLeft(new GUIContent("組ごとの seed",
                "オン: 組ごとに seed を作る（BalanceSim.PairSeed）。デッキを足しても並べ替えても、同じ組の試合は変わらない。\n" +
                "オフ（既定）: 全組を通しで seed+1, +2, …（baseline と同じ）。違う方式の結果どうしは比較しない。"), perPairSeed);
            var chosen = cands.Where(d => selected.ContainsKey(d.Id) && selected[d.Id]).ToList();
            EditorGUILayout.HelpBox("試合数の目安: " + (chosen.Count * chosen.Count * games) + " 戦。400 戦で勝率の誤差は約 ±5%。", MessageType.None);
            using (new EditorGUI.DisabledScope(chosen.Count < 2))
                if (GUILayout.Button("実行", GUILayout.Height(32))) EditorApplication.delayCall += () => RunSim(chosen); // OnGUI の外で実行
            if (!string.IsNullOrEmpty(lastPath)) EditorGUILayout.LabelField("保存先: " + lastPath, EditorStyles.miniLabel);
            scroll = EditorGUILayout.BeginScrollView(scroll);
            EditorGUILayout.TextArea(lastText, GUILayout.ExpandHeight(true));
            EditorGUILayout.EndScrollView();
        }

        void RunSim(List<SimDeck> decks)
        {
            var cfg = new SimConfig { Decks = decks, GamesPerPair = games, Seed = seed, SeedMode = perPairSeed ? SeedMode.PerPair : SeedMode.Sequential };
            double lastUi = 0;
            SimResult r;
            try
            {
                r = BalanceSim.Run(cfg, (done, total) =>
                {
                    double now = EditorApplication.timeSinceStartup;
                    if (now - lastUi < 0.1 && done < total) return true; // 進捗の描画は約 100ms ごと
                    lastUi = now;
                    return !EditorUtility.DisplayCancelableProgressBar("Balance Simulation", done + " / " + total + " 戦", total > 0 ? (float)done / total : 0f);
                });
            }
            catch (ArgumentException e)
            {
                // PerPair の前提（Id の重複・試合数の上限）に当たったとき
                EditorUtility.ClearProgressBar();
                EditorUtility.DisplayDialog("Balance Simulation", "実行できません: " + e.Message, "OK");
                return;
            }
            finally { EditorUtility.ClearProgressBar(); }

            Directory.CreateDirectory(OutDir);
            SimResult prev = null;
            try
            {
                var last = Directory.GetFiles(OutDir, "balance_*.csv").OrderBy(f => f, StringComparer.Ordinal).LastOrDefault();
                if (last != null) prev = SimReport.ReadCsv(File.ReadAllText(last, Encoding.UTF8));
            }
            catch (Exception e) { Debug.LogWarning("[EnergyCharge][Sim] 前回の結果を読めません: " + e.Message); }

            string md = SimReport.ToMarkdown(r, r.Cancelled ? null : prev);
            string stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture);
            string baseName = Path.Combine(OutDir, "balance_" + stamp + (r.Cancelled ? "_partial" : ""));
            File.WriteAllText(baseName + ".md", md, new UTF8Encoding(false));
            if (!r.Cancelled) File.WriteAllText(baseName + ".csv", SimReport.ToCsv(r), new UTF8Encoding(false)); // ToCsv が BOM を付ける
            lastText = md;
            lastPath = baseName + ".md";
            Debug.Log("[EnergyCharge][Sim] " + r.Games + " 戦 / 例外 " + r.Exceptions + " / " + r.Seconds.ToString("0.0", CultureInfo.InvariantCulture) + " 秒 → " + lastPath);
            Repaint();
        }
    }
}
