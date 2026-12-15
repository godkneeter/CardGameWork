using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace EnergyCharge.EditorTools
{
    /// <summary>冪等なプロジェクトセットアップ（シーン生成・Build Settings・PlayerSettings）。</summary>
    public static class ProjectSetup
    {
        public const string ScenePath = "Assets/Scenes/Main.unity";

        [MenuItem("EnergyCharge/Setup Project")]
        public static void Setup()
        {
            Debug.Log("[EnergyCharge] ProjectSetup.Setup start");
            if (!AssetDatabase.IsValidFolder("Assets/Scenes")) AssetDatabase.CreateFolder("Assets", "Scenes");

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var go = new GameObject("Bootstrap");
            go.AddComponent<MiraesChronicle.View.Bootstrap>();
            EditorSceneManager.SaveScene(scene, ScenePath);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };

            PlayerSettings.companyName = "CardGameWork";
            PlayerSettings.productName = "ミラエス・クロニクル";
            PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
            PlayerSettings.defaultScreenWidth = 1600;
            PlayerSettings.defaultScreenHeight = 900;
            PlayerSettings.resizableWindow = true;
            PlayerSettings.runInBackground = true;
            PlayerSettings.visibleInBackground = true;
            PlayerSettings.usePlayerLog = true;
            PlayerSettings.SetScriptingBackend(NamedBuildTarget.Standalone, ScriptingImplementation.Mono2x);
            PlayerSettings.SetManagedStrippingLevel(NamedBuildTarget.Standalone, ManagedStrippingLevel.Low);
            PlayerSettings.SplashScreen.show = false;
            PlayerSettings.bundleVersion = MiraesChronicle.Core.GameVersion.Number; // 版は GameVersion で一元管理
            AssetDatabase.SaveAssets();
            Debug.Log("[EnergyCharge] ProjectSetup.Setup done");
        }
    }

    public static class BuildScript
    {
        /// <summary>出力先（Unity 6 移行の検証中は Build_Unity6。旧 Build は残す）。</summary>
        public const string OutputFolder = "Build_Unity6";

        [MenuItem("EnergyCharge/Run AutoTest (Play Mode)")]
        public static void RunAutoTestInEditor()
        {
            EditorPrefs.SetBool(MiraesChronicle.View.AutoTestRunner.EditorPrefKey, true);
            EditorApplication.isPlaying = true;
        }

        public static string Root
        {
            get
            {
                // プロジェクトの親フォルダ（D:\CardGameWork）
                return Path.GetFullPath(Path.Combine(Application.dataPath, "..", ".."));
            }
        }

        [MenuItem("EnergyCharge/Build Windows")]
        public static void BuildWindows()
        {
            string error;
            bool ok = BuildWindowsCore(out error);
            if (!ok) Debug.LogError("[EnergyCharge] Build failed: " + error);
            if (Application.isBatchMode) EditorApplication.Exit(ok ? 0 : 1);
        }

        /// <summary>ビルド本体（T3 からも呼ぶ）。ビルド前の検証（T5）は IPreprocessBuildWithReport で自動的に走る。</summary>
        public static bool BuildWindowsCore(out string error)
        {
            error = null;
            int code = 1;
            try
            {
                // 前回のビルドの記録を先に消す（v07b_code_B B2-1）。途中で失敗しても古い guid が残らず、
                // 「last_build.txt がある ⇔ 最後のビルドが最後まで成功した」が成り立つ。消せなければビルドしない。
                LastBuildGuid = null;
                try { if (File.Exists(LastBuildPath)) File.Delete(LastBuildPath); }
                catch (Exception e)
                {
                    error = "logs/last_build.txt を消せません（" + e.GetType().Name + "）";
                    Debug.LogError("[EnergyCharge] " + error);
                    return false;
                }
                ProjectSetup.Setup();
                string outDir = Path.Combine(Root, OutputFolder);
                Directory.CreateDirectory(outDir);
                var opts = new BuildPlayerOptions
                {
                    scenes = new[] { ProjectSetup.ScenePath },
                    locationPathName = Path.Combine(outDir, "ミラエス・クロニクル.exe"),
                    target = BuildTarget.StandaloneWindows64,
                    options = BuildOptions.None,
                };
                var report = BuildPipeline.BuildPlayer(opts);
                var sum = report.summary;
                Debug.Log("[EnergyCharge] Build result: " + sum.result + " size=" + sum.totalSize + " errors=" + sum.totalErrors + " time=" + sum.totalTime);
                if (sum.result == BuildResult.Succeeded)
                {
                    code = CopyCredits(outDir) ? 0 : 1;
                    if (code != 0) error = "クレジット・ライセンスのコピーに失敗";
                    else if (!WriteLastBuild(sum)) { code = 1; error = "logs/last_build.txt を書けません"; }
                }
                else error = "BuildResult=" + sum.result + " errors=" + sum.totalErrors + "（Console を確認。検証エラーは [EnergyCharge][Validate]）";
            }
            catch (Exception e)
            {
                Debug.LogError("[EnergyCharge] Build exception: " + e);
                error = e.Message;
                code = 1;
            }
            return code == 0;
        }

        /// <summary>ビルドの記録（v0.7b §9: T3 の summary.txt と T4 が GUID で照合する。Build_Unity6 の中には書かない）。</summary>
        public static string LastBuildPath { get { return Path.Combine(Root, "logs", "last_build.txt"); } }

        /// <summary>直近のビルドの GUID（BuildSummary.guid）。書けなかったときは null。</summary>
        public static string LastBuildGuid { get; private set; }

        /// <summary>
        /// 成功したビルドの BuildSummary.guid・GameVersion・時刻を logs/last_build.txt に書く。
        /// 形式は ReleaseRules.FormatLastBuild（ParseLastBuild が読む「キー: 値」の行: guid / version / time）。時刻は UTC の "o" 形式（表示用。照合には使わない）。
        /// </summary>
        static bool WriteLastBuild(BuildSummary sum)
        {
            LastBuildGuid = null;
            try
            {
                string guid = sum.guid.ToString();
                string text = MiraesChronicle.Sim.ReleaseRules.FormatLastBuild(guid, MiraesChronicle.Core.GameVersion.Number,
                    sum.buildEndedAt.ToUniversalTime().ToString("o", System.Globalization.CultureInfo.InvariantCulture));
                Directory.CreateDirectory(Path.GetDirectoryName(LastBuildPath));
                File.WriteAllText(LastBuildPath, text, new System.Text.UTF8Encoding(false));
                LastBuildGuid = guid;
                Debug.Log("[EnergyCharge] ビルドの記録: " + LastBuildPath + " guid=" + guid);
                return true;
            }
            catch (Exception e)
            {
                Debug.LogError("[EnergyCharge] last_build.txt を書けません: " + e.Message);
                return false;
            }
        }

        static bool CopyCredits(string outDir)
        {
            string[] required = { "CREDITS.txt", Path.Combine("licenses", "OFL.txt"), Path.Combine("licenses", "CC-BY-3.0.txt") };
            try
            {
                string docs = Path.Combine(Root, "docs");
                string credits = Path.Combine(docs, "CREDITS.txt");
                if (File.Exists(credits)) File.Copy(credits, Path.Combine(outDir, "CREDITS.txt"), true);
                string lic = Path.Combine(outDir, "licenses");
                Directory.CreateDirectory(lic);
                string ofl = Path.Combine(docs, "licenses", "OFL.txt");
                if (File.Exists(ofl)) File.Copy(ofl, Path.Combine(lic, "OFL.txt"), true);
                string ccby = Path.Combine(docs, "licenses", "CC-BY-3.0.txt");
                if (File.Exists(ccby)) File.Copy(ccby, Path.Combine(lic, "CC-BY-3.0.txt"), true);
            }
            catch (Exception e)
            {
                Debug.LogError("[EnergyCharge] Credits copy failed: " + e.Message);
                return false;
            }
            foreach (var r in required)
                if (!File.Exists(Path.Combine(outDir, r))) { Debug.LogError("[EnergyCharge] ライセンスファイルがありません: " + r); return false; }
            return true;
        }
    }
}
