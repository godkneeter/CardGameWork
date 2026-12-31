using System;
using System.IO;
using MiraesChronicle.Core;
using MiraesChronicle.Core.Puzzle;
using MiraesChronicle.Core.Tutorial;
using UnityEngine;

namespace MiraesChronicle.View
{
    /// <summary>
    /// 対戦の準備画面の選択を settings.txt に保存する（PROPOSAL_v0.8b §5 §2）。
    /// 保存先は必ず DeckStore.Dir（decks.txt と同じフォルダ。AutoTest では OverrideRoot の下）。解析は Core の SettingsCodec。
    /// - 読む: 通常起動時に 1 回だけ。値は ScreenRouter.SetupPlayer / SetupCpu に入れるだけで、
    ///   検証は BattleSetupScreen.InitSelection に任せる。読めない・壊れているときは何も入れない（＝既定）。
    /// - 書く: 音量は変更時、デッキ選択は対戦開始後に保存する。
    ///   退避ファイル（settings.bak）は作らない。version が新しいファイルは読むだけで書かない。
    /// - 失敗: 例外は外に出さず、[EnergyCharge] で始まる 1 行の警告を起動 1 回につき 1 度だけ出す。
    /// </summary>
    public static class SettingsStore
    {
        public const string FileName = "settings.txt";
        public const string TmpSuffix = ".tmp";

        public static int Bgm => SettingsCodec.Volume(doc, SettingsCodec.KeyBgm);
        public static int Se => SettingsCodec.Volume(doc, SettingsCodec.KeySe);

        /// <summary>MC-20261217-06: 相手（CPU）の所作を高速にするか（開発者用。既定は false = 通常・間あり）。</summary>
        public static bool CpuFast => SettingsCodec.CpuPaceIsFast(doc);

        /// <summary>MC-20261217-06: 相手（CPU）の速さを保存する（設定画面と対戦中の F8）。保存できたら true。</summary>
        public static bool SaveCpuPace(bool fast)
        {
            LoadSetupOnce();
            if (doc != null && !doc.CanSave) return false;
            try
            {
                var next = doc == null ? new SettingsDoc() : SettingsCodec.Parse(SettingsCodec.Encode(doc));
                next.Set(SettingsCodec.KeyCpuPace, fast ? SettingsCodec.CpuPaceFast : SettingsCodec.CpuPaceNormal);
                DeckStore.WriteAtomic(FilePath, SettingsCodec.Encode(next), null, false);
                doc = next;
                return true;
            }
            catch (Exception e)
            {
                Debug.LogWarning("[EnergyCharge] 相手の速さを保存できません " + OneLine(e));
                return false;
            }
        }

        // ---- MC-20261223-07: チュートリアルの進行状況（tutorial.* のキー。チュートリアルを使わなければ行を足さない）
        static TutorialProgress tutorial;

        /// <summary>進行状況。書けない環境でも、起動中はこの値で進められる。</summary>
        public static TutorialProgress Tutorial
        {
            get
            {
                LoadSetupOnce();
                return tutorial ?? (tutorial = TutorialProgress.Read(doc));
            }
        }

        /// <summary>「対戦開始」で最初の 1 回だけチュートリアルを勧めるか。</summary>
        public static bool ShouldPromptTutorial { get { return Tutorial.ShouldPromptFirst(doc); } }

        /// <summary>進行状況を保存する（ほかの設定と同じ原子的な書き込み）。保存できたら true。</summary>
        public static bool SaveTutorial()
        {
            var p = Tutorial;
            if (doc != null && !doc.CanSave) return false;
            try
            {
                var next = doc == null ? new SettingsDoc() : SettingsCodec.Parse(SettingsCodec.Encode(doc));
                p.Write(next);
                DeckStore.WriteAtomic(FilePath, SettingsCodec.Encode(next), null, false);
                doc = next;
                return true;
            }
            catch (Exception e)
            {
                if (!warnedSave) { warnedSave = true; Debug.LogWarning("[EnergyCharge] settings.txt にチュートリアルの進行を保存できません（" + OneLine(e) + "）"); }
                return false;
            }
        }

        // ---- MC-20261231-02: パズルの記録（puzzle.* のキー。パズルを使わなければ行を足さない）
        static PuzzleProgress puzzle;

        /// <summary>パズルの記録。書けない環境でも、起動中はこの値で進められる。</summary>
        public static PuzzleProgress Puzzle
        {
            get
            {
                LoadSetupOnce();
                return puzzle ?? (puzzle = PuzzleProgress.Read(doc));
            }
        }

        /// <summary>パズルの記録を保存する（チュートリアルと同じ原子的な書き込み）。保存できたら true。</summary>
        public static bool SavePuzzle()
        {
            var p = Puzzle;
            if (doc != null && !doc.CanSave) return false;
            try
            {
                var next = doc == null ? new SettingsDoc() : SettingsCodec.Parse(SettingsCodec.Encode(doc));
                p.Write(next);
                DeckStore.WriteAtomic(FilePath, SettingsCodec.Encode(next), null, false);
                doc = next;
                return true;
            }
            catch (Exception e)
            {
                if (!warnedSave) { warnedSave = true; Debug.LogWarning("[EnergyCharge] settings.txt にパズルの記録を保存できません（" + OneLine(e) + "）"); }
                return false;
            }
        }

        public static bool SaveVolume(string key, int value)
        {
            LoadSetupOnce();
            if (doc != null && !doc.CanSave) return false;
            try
            {
                var next = doc == null ? new SettingsDoc() : SettingsCodec.Parse(SettingsCodec.Encode(doc));
                next.Set(key, Mathf.Clamp(value, 0, 100).ToString(System.Globalization.CultureInfo.InvariantCulture));
                DeckStore.WriteAtomic(FilePath, SettingsCodec.Encode(next), null, false);
                doc = next;
                return true;
            }
            catch (Exception e)
            {
                Debug.LogWarning("[EnergyCharge] 音量を保存できません " + OneLine(e));
                return false;
            }
        }

        static bool loaded, warnedSave, warnedLoad;
        static SettingsDoc doc;
        static bool haveLast;
        static string lastPlayer, lastCpu;
        static string restoredPlayer;

        /// <summary>この起動で読み込み済みか。</summary>
        public static bool Loaded { get { return loaded; } }
        /// <summary>最後に読み込んだファイルが壊れていた（AutoTest 用）。</summary>
        public static bool LastLoadBroken { get; private set; }
        /// <summary>直近の保存で実際にファイルを書いたか（AutoTest 用）。</summary>
        public static bool LastSaveWrote { get; private set; }

        /// <summary>settings.txt のパス（DeckStore.Dir が決まらなければ null）。</summary>
        public static string FilePath
        {
            get
            {
                DeckStore.EnsureInit();
                return DeckStore.Dir != null ? Path.Combine(DeckStore.Dir, FileName) : null;
            }
        }

        /// <summary>この起動で最初の 1 回だけ settings.txt を読み、SetupPlayer / SetupCpu に入れる。何度呼んでもよい。</summary>
        public static void LoadSetupOnce()
        {
            if (loaded) return;
            loaded = true;
            doc = null; haveLast = false; restoredPlayer = null; LastLoadBroken = false;
            try
            {
                string path = FilePath;
                if (path == null) return;
                string tmp = path + TmpSuffix;
                if (File.Exists(tmp)) { try { File.Delete(tmp); } catch (Exception) { } } // 書き込み途中の跡（復旧はしない: B R-5）
                if (!File.Exists(path)) return;
                long len = new FileInfo(path).Length;
                SettingsDoc d = len > SettingsCodec.MaxBytes ? null : SettingsCodec.ParseBytes(File.ReadAllBytes(path)); // 大きすぎるファイルは読まない
                if (d == null || d.Broken)
                {
                    LastLoadBroken = true;
                    Debug.Log("[EnergyCharge] settings.txt を読めないため既定の選択にします（" + (d != null ? d.BrokenReason : "大きすぎます（" + len + " バイト）") + "）");
                    doc = new SettingsDoc();
                    return;
                }
                doc = d;
                string p = d.Get(SettingsCodec.KeyPlayer), c = d.Get(SettingsCodec.KeyCpu);
                ScreenRouter.SetupPlayer = string.IsNullOrEmpty(p) ? null : p;
                ScreenRouter.SetupCpu = string.IsNullOrEmpty(c) ? null : c;
                ScreenRouter.SetupLevel = SettingsCodec.CpuLevelOf(d);
                restoredPlayer = ScreenRouter.SetupPlayer;
                lastPlayer = p ?? ""; lastCpu = c ?? "";
                haveLast = d.Has(SettingsCodec.KeyPlayer) && d.Has(SettingsCodec.KeyCpu) && d.Has(SettingsCodec.KeyVersion);
                if (!d.CanSave) Debug.Log("[EnergyCharge] settings.txt は新しい版（version=" + d.Version + "）のため、読むだけで保存しません");
            }
            catch (Exception e)
            {
                doc = null;
                if (!warnedLoad) { warnedLoad = true; Debug.LogWarning("[EnergyCharge] settings.txt を読めません（" + OneLine(e) + "）"); }
            }
        }

        /// <summary>
        /// ファイルから戻した自分のデッキのキーを 1 回だけ返す（無ければ null）。準備画面が「保存していたデッキが見つからない」を知らせるのに使う。
        /// </summary>
        public static string TakeRestoredPlayer()
        {
            string r = restoredPlayer;
            restoredPlayer = null;
            return r;
        }

        /// <summary>
        /// 選択を保存する（playerKey は "preset:&lt;id&gt;" か "user:&lt;id&gt;"、cpuPresetId は null = ランダム）と CPU の強さ。
        /// 書けた・書く必要がなかったら true。失敗したら false（例外は投げない）。
        /// </summary>
        public static bool SaveSetup(string playerKey, string cpuPresetId, CpuLevel level)
        {
            LastSaveWrote = false;
            try
            {
                LoadSetupOnce();
                if (doc != null && !doc.CanSave) return false;
                string p = playerKey ?? "", c = cpuPresetId ?? "";
                if (haveLast && p == lastPlayer && c == lastCpu && SettingsCodec.CpuLevelOf(doc) == level) return true;
                string path = FilePath;
                if (path == null) throw new IOException("保存先が決まっていません");
                var d = doc ?? new SettingsDoc();
                d.Set(SettingsCodec.KeyVersion, SettingsCodec.FormatVersion.ToString());
                d.Set(SettingsCodec.KeyPlayer, p);
                d.Set(SettingsCodec.KeyCpu, c);
                // 既定（普通）のままなら行を足さない（従来のファイルの形を保つ）
                if (SettingsCodec.CpuLevelOf(d) != level) d.Set(SettingsCodec.KeyCpuLevel, SettingsCodec.EncodeCpuLevel(level));
                DeckStore.WriteAtomic(path, SettingsCodec.Encode(d), null, false);
                doc = d; lastPlayer = p; lastCpu = c; haveLast = true;
                LastSaveWrote = true;
                return true;
            }
            catch (Exception e)
            {
                if (!warnedSave) { warnedSave = true; Debug.LogWarning("[EnergyCharge] settings.txt に保存できません（" + OneLine(e) + "）"); }
                return false;
            }
        }

        /// <summary>AutoTest 用: 「読み込み済み」と覚えている値・警告の済みを捨てる（ファイルには触れない）。</summary>
        public static void ResetForTest()
        {
            loaded = false; warnedSave = false; warnedLoad = false;
            doc = null; haveLast = false; lastPlayer = null; lastCpu = null; restoredPlayer = null; tutorial = null; puzzle = null;
            LastLoadBroken = false; LastSaveWrote = false;
        }

        /// <summary>型名とメッセージだけの 1 行（例外の全文・スタックは出さない: B M-4）。</summary>
        static string OneLine(Exception e)
        {
            string m = (e.Message ?? "").Replace("\r", " ").Replace("\n", " ");
            return e.GetType().Name + " / " + m;
        }
    }
}
