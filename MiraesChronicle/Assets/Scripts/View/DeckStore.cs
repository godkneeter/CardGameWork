using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using MiraesChronicle.Core;
using UnityEngine;

namespace MiraesChronicle.View
{
    /// <summary>
    /// マイデッキの保存と読み込み（v0.6 §9.2）。
    /// 保存先は初回アクセス時に 1 回だけ決める。AutoTest では先に OverrideRoot を設定すること。
    /// </summary>
    public static class DeckStore
    {
        public const string FileName = "decks.txt";
        static readonly Encoding Utf8NoBom = new UTF8Encoding(false);
        static readonly Encoding Utf8Strict = new UTF8Encoding(false, true);

        /// <summary>AutoTest 用の保存先（UserDecks フォルダそのもの）。初回アクセス前に設定する。</summary>
        public static string OverrideRoot;
        /// <summary>テスト用: 予備手順の Delete 直後に例外を起こす（AutoTest の S-5 だけで使う）。</summary>
        public static bool TestFaultAfterDelete;
        /// <summary>テスト用: File.Replace を IOException で失敗させ、予備手順を通す。</summary>
        public static bool TestForceReplaceFailure;

        static bool inited;
        public static string Dir { get; private set; }
        public static bool UsingFallback { get; private set; }
        public static string FilePath { get { EnsureInit(); return Path.Combine(Dir, FileName); } }
        public static string BakPath { get { return Path.ChangeExtension(FilePath, ".bak"); } }
        public static string TmpPath { get { return FilePath + ".tmp"; } }

        public static List<UserDeck> Decks { get; private set; }
        /// <summary>新しいバージョンのファイル: 閲覧のみ（新規・編集・複製・削除は不可、対戦は可）。</summary>
        public static bool ReadOnly { get; private set; }
        /// <summary>読み込み時のお知らせ（退避した、除外した等）。画面に出したら ClearNotices。</summary>
        public static readonly List<string> Notices = new List<string>();
        /// <summary>decks.txt が使えず decks.bak が読める: 復元を確認ダイアログで提案する。</summary>
        public static bool BakRestoreAvailable { get; private set; }
        /// <summary>一部の行を捨てて読んだ: 最初の保存の前に元ファイルを退避する。</summary>
        static bool backupBeforeSave;
        public static string LastLoadPath { get; private set; }

        public static string MainRoot()
        {
#if UNITY_EDITOR
            return Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "UserDecks"));
#else
            return Path.Combine(Path.GetDirectoryName(Application.dataPath), "UserDecks");
#endif
        }

        public static string FallbackRoot() { return Path.Combine(Application.persistentDataPath, "UserDecks"); }

        /// <summary>
        /// ユーザーの実データ（エディタとビルドの両方の主保存先と、AppData のフォールバック先）× (decks.txt, settings.txt)。
        /// AutoTest の「変わっていない」確認に使う（PROPOSAL_v0.8b §5 §2、B M-6・R-7）。同じパスは 1 回だけ。
        /// </summary>
        public static string[] UserFileCandidates()
        {
            var dirs = new List<string>();
            try
            {
                string root = Path.GetFullPath(Path.Combine(Application.dataPath, "..", ".."));
#if !UNITY_EDITOR
                root = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(Application.dataPath), ".."));
#endif
                dirs.Add(Path.Combine(root, "UserDecks"));
                dirs.Add(Path.Combine(root, "Build_Unity6", "UserDecks"));
                dirs.Add(MainRoot());
            }
            catch (Exception) { }
            try { dirs.Add(FallbackRoot()); } catch (Exception) { }
            var list = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var d in dirs)
            {
                foreach (var name in new[] { FileName, SettingsStore.FileName })
                {
                    string p;
                    try { p = Path.GetFullPath(Path.Combine(d, name)); } catch (Exception) { continue; }
                    if (seen.Add(p)) list.Add(p);
                }
            }
            return list.ToArray();
        }

        /// <summary>主保存先の decks.txt を読むだけ（書き込み・復旧・退避は一切しない）。エディタのツール用。</summary>
        public static List<UserDeck> PeekUserDecks()
        {
            try
            {
                string p = Path.Combine(MainRoot(), FileName);
                if (!File.Exists(p)) return new List<UserDeck>();
                var r = UserDeckCodec.Decode(Utf8Strict.GetString(File.ReadAllBytes(p)));
                return r != null && r.HeaderOk && r.Decks != null ? r.Decks : new List<UserDeck>();
            }
            catch (Exception) { return new List<UserDeck>(); }
        }

        public static void EnsureInit()
        {
            if (inited) return;
            inited = true;
            Decks = new List<UserDeck>();
            string main = OverrideRoot ?? MainRoot();
            if (Probe(main)) { Dir = main; UsingFallback = false; }
            else if (OverrideRoot != null)
            {
                // AutoTest: ユーザーの実データ（フォールバック先）には絶対に書かない
                Dir = main; UsingFallback = false;
                Debug.LogError("[EnergyCharge] テスト用の保存先に書き込めません: " + main);
                Decks = new List<UserDeck>(); ReadOnly = true;
                return;
            }
            else
            {
                Dir = FallbackRoot();
                UsingFallback = true;
                Probe(Dir);
                Debug.LogWarning("[EnergyCharge] デッキ保存先に書き込めないため " + Dir + " を使います");
            }
            Load();
            // フォールバック初回: 主保存先に読めるファイルがあればそれを使う（既存デッキを失わない）
            if (UsingFallback && Decks.Count == 0 && !File.Exists(FilePath))
            {
                string mainFile = Path.Combine(main, FileName);
                if (File.Exists(mainFile))
                {
                    LoadFrom(mainFile, false);
                    if (Decks.Count > 0) Notices.Add("元の保存先が書き込めないため、" + Dir + " に保存します（既存のデッキは読み込みました）。");
                }
            }
        }

        /// <summary>AutoTest 用: 状態を捨てて、次のアクセスで保存先から決め直す。</summary>
        public static void ResetForTest()
        {
            inited = false; Decks = null; ReadOnly = false; BakRestoreAvailable = false; backupBeforeSave = false;
            Notices.Clear(); TestFaultAfterDelete = false; TestForceReplaceFailure = false;
        }

        static bool Probe(string dir)
        {
            try
            {
                Directory.CreateDirectory(dir);
                string p = Path.Combine(dir, ".probe");
                File.WriteAllText(p, "ok");
                File.Delete(p);
                return true;
            }
            catch (Exception) { return false; }
        }

        // ------------------------------------------------------------ 読み込み

        public static void Load()
        {
            Decks = new List<UserDeck>();
            ReadOnly = false; BakRestoreAvailable = false; backupBeforeSave = false;
            string path = Path.Combine(Dir, FileName);
            string tmp = path + ".tmp", bak = Path.ChangeExtension(path, ".bak");
            try
            {
                // 起動時の復旧（書き込み途中で落ちた跡）
                if (File.Exists(path) && File.Exists(tmp))
                {
                    string old = tmp + ".old";
                    if (File.Exists(old)) File.Delete(old);
                    File.Move(tmp, old);
                    Debug.LogWarning("[EnergyCharge] 書き込み途中のファイルを " + old + " に移しました");
                }
                else if (!File.Exists(path) && File.Exists(tmp))
                {
                    var r = TryDecodeFile(tmp);
                    if (r != null && r.HeaderOk)
                    {
                        File.Move(tmp, path);
                        Notices.Add("前回の保存が途中で止まっていたため、保存中だったデータから復旧しました。");
                    }
                    else if (File.Exists(bak)) BakRestoreAvailable = true;
                }
                else if (!File.Exists(path) && File.Exists(bak))
                {
                    var r = TryDecodeFile(bak);
                    if (r != null && r.HeaderOk && r.Decks.Count > 0) BakRestoreAvailable = true;
                }
            }
            catch (Exception e) { Debug.LogWarning("[EnergyCharge] 復旧処理に失敗: " + e.Message); }

            if (!File.Exists(path)) { LastLoadPath = path; return; }
            LoadFrom(path, true);
        }

        static DecodeResult TryDecodeFile(string p)
        {
            try { return UserDeckCodec.Decode(Utf8Strict.GetString(File.ReadAllBytes(p))); }
            catch (Exception) { return null; }
        }

        static void LoadFrom(string path, bool isPrimary)
        {
            LastLoadPath = path;
            DecodeResult r = null;
            string why = null;
            try { r = UserDeckCodec.Decode(Utf8Strict.GetString(File.ReadAllBytes(path))); }
            catch (DecoderFallbackException) { why = "文字コードが UTF-8 ではありません"; }
            catch (Exception e) { why = e.Message; }
            if (r != null && !r.HeaderOk) why = "デッキファイルの形式ではありません";

            if (why != null)
            {
                Decks = new List<UserDeck>();
                if (isPrimary)
                {
                    string moved = Evacuate(path);
                    Notices.Add("デッキファイルを読み込めませんでした（" + why + "）。元のファイルは " + (moved ?? "退避に失敗") + " に退避しました。");
                    // 退避できたら元ファイルを消す（次の保存で Replace が正常な decks.bak を壊れたファイルで置き換えないように）
                    if (moved != null) { try { File.Delete(path); } catch (Exception e) { Debug.LogWarning("[EnergyCharge] 元ファイルを削除できません: " + e.Message); moved = null; } }
                    var b = TryDecodeFile(Path.ChangeExtension(path, ".bak"));
                    if (b != null && b.HeaderOk && b.Decks.Count > 0) BakRestoreAvailable = true;
                    // 退避できなかった場合は上書きしない
                    if (moved == null) ReadOnly = true;
                }
                return;
            }

            Decks = r.Decks ?? new List<UserDeck>();
            ReadOnly = r.ReadOnly;
            if (r.ReadOnly) Notices.Add("新しいバージョンのゲームで保存されたファイルのため、閲覧と対戦のみできます。");
            if (r.NeedsBackup)
            {
                backupBeforeSave = isPrimary;
                if (r.ClampedCounts > 0) Notices.Add("枚数の多すぎる行を " + Rules.DeckSizeMax + " 枚に切り詰めました。");
                if (r.DroppedDecks > 0) Notices.Add("マイデッキの上限（" + Rules.MaxUserDecks + " 個）を超えた " + r.DroppedDecks + " 個は読み込みませんでした（元のファイルは保存前に退避します）。");
                if (r.DroppedUnknown > 0) Notices.Add("カードの更新により " + r.DroppedUnknown + " 枚を除外しました。保存するとこのお知らせは消えます。");
                if (r.SkippedLines > 0) Notices.Add("読めない行が " + r.SkippedLines + " 行あったため読み飛ばしました。");
                Debug.Log("[EnergyCharge] decks: skipped=" + r.SkippedLines + " dropped=" + r.DroppedUnknown);
            }
            if (r.Notes != null) foreach (var n in r.Notes) Debug.Log("[EnergyCharge] decks note: " + n);
        }

        /// <summary>壊れた（または一部読み飛ばした）ファイルをコピーして退避する。戻り値は退避先（失敗時 null）。</summary>
        static string Evacuate(string path)
        {
            try
            {
                string dir = Path.GetDirectoryName(path);
                string name = "decks.broken-" + DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
                string dst = Path.Combine(dir, name + ".txt");
                int n = 1;
                while (File.Exists(dst)) dst = Path.Combine(dir, name + "_" + (n++) + ".txt");
                File.Copy(path, dst, false);
                return dst;
            }
            catch (Exception e) { Debug.LogWarning("[EnergyCharge] 退避に失敗: " + e.Message); return null; }
        }

        /// <summary>decks.bak から復元する（確認ダイアログの後で呼ぶ）。</summary>
        public static void RestoreFromBak()
        {
            var r = TryDecodeFile(BakPath);
            if (r == null || !r.HeaderOk) throw new IOException("バックアップを読み込めませんでした");
            Decks = r.Decks;
            ReadOnly = false;
            BakRestoreAvailable = false;
            Save();
        }

        public static void ClearNotices() { Notices.Clear(); }

        // ------------------------------------------------------------ 保存

        /// <summary>全デッキを書き込む。失敗したら例外を投げる（呼び出し側でダイアログを出し、編集内容は保持する）。</summary>
        public static void Save()
        {
            EnsureInit();
            if (ReadOnly) throw new InvalidOperationException("このファイルは閲覧のみです（新しいバージョンのファイル、または退避できなかったファイル）");
            string path = FilePath;
            if (backupBeforeSave && File.Exists(path))
            {
                if (Evacuate(path) == null) throw new IOException("元のファイルを退避できなかったため保存を中止しました");
                backupBeforeSave = false;
            }
            string text = UserDeckCodec.Encode(Decks);
            Exception last = null;
            for (int attempt = 0; attempt < 3; attempt++)
            {
                try
                {
                    WriteAtomic(path, text);
                    Notices.RemoveAll(s => s.StartsWith("カードの更新により", StringComparison.Ordinal));
                    BakRestoreAvailable = false; // 保存した後に古い bak で上書き復元させない
                    return;
                }
                catch (IOException e) { last = e; System.Threading.Thread.Sleep(80); }
            }
            throw last;
        }

        /// <summary>decks.txt の書き方（bak は拡張子を .bak にしたもの、テスト用のフラグを使う）。</summary>
        public static void WriteAtomic(string path, string text)
        {
            WriteAtomic(path, text, Path.ChangeExtension(path, ".bak"), true);
        }

        /// <summary>
        /// 一時ファイル（path + ".tmp"）に書いてから置き換える。bakPath が null なら退避ファイルを作らない（settings.txt: v0.8b B M-2）。
        /// useTestHooks が false なら TestForceReplaceFailure・TestFaultAfterDelete を見ない（消費もしない）。失敗したら例外を投げる。
        /// </summary>
        public static void WriteAtomic(string path, string text, string bakPath, bool useTestHooks)
        {
            string tmp = path + ".tmp", bak = bakPath;
            using (var fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
            using (var sw = new StreamWriter(fs, Utf8NoBom))
            {
                sw.Write(text);
                sw.Flush();
                fs.Flush(true);
            }
            try
            {
                if (!File.Exists(path)) { File.Move(tmp, path); return; }
                try
                {
                    if (useTestHooks && TestForceReplaceFailure) { TestForceReplaceFailure = false; throw new IOException("TEST: replace failure"); }
                    File.Replace(tmp, path, bak, true);
                }
                catch (IOException)
                {
                    // 予備手順: コピーで bak を作ってから差し替え（途中で落ちても起動時の復旧で tmp から戻せる）。bak が null なら退避せずに差し替える
                    if (bak != null)
                    {
                        if (File.Exists(bak)) File.SetAttributes(bak, FileAttributes.Normal);
                        File.Copy(path, bak, true);
                        File.SetAttributes(bak, FileAttributes.Normal); // 読み取り専用の属性を引き継がない
                    }
                    File.Delete(path);
                    if (useTestHooks && TestFaultAfterDelete) { TestFaultAfterDelete = false; throw new InvalidOperationException("TEST: crash after delete"); } // IOException だとリトライで回復してしまうため
                    File.Move(tmp, path);
                }
            }
            catch (Exception)
            {
                // 置換先が残っているなら tmp は後始末する（txt が無い場合は復旧用に残す）
                try { if (File.Exists(path) && File.Exists(tmp)) File.Delete(tmp); } catch (Exception) { }
                throw;
            }
        }

        // ------------------------------------------------------------ 操作

        public static UserDeck Find(string id)
        {
            EnsureInit();
            if (id == null) return null;
            foreach (var d in Decks) if (d.Id == id) return d;
            return null;
        }

        public static long NowMs() { return DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(); }

        public static List<string> Names()
        {
            EnsureInit();
            var l = new List<string>();
            foreach (var d in Decks) l.Add(d.Name);
            return l;
        }

        public static bool CanCreate { get { EnsureInit(); return !ReadOnly && Decks.Count < Rules.MaxUserDecks; } }

        /// <summary>デッキを追加または置換して保存する。失敗したらメモリ上の一覧も元に戻して例外を投げる。</summary>
        public static void Upsert(UserDeck deck)
        {
            EnsureInit();
            var backup = new List<UserDeck>(Decks);
            int idx = Decks.FindIndex(d => d.Id == deck.Id);
            var copy = deck.Clone();
            copy.UpdatedMs = NowMs();
            if (idx >= 0) Decks[idx] = copy;
            else
            {
                if (Decks.Count >= Rules.MaxUserDecks) throw new InvalidOperationException("マイデッキは " + Rules.MaxUserDecks + " 個までです");
                Decks.Insert(0, copy);
            }
            try { Save(); deck.UpdatedMs = copy.UpdatedMs; }
            catch (Exception) { Decks = backup; throw; }
        }

        public static void Delete(string id)
        {
            EnsureInit();
            var backup = new List<UserDeck>(Decks);
            Decks.RemoveAll(d => d.Id == id);
            try { Save(); }
            catch (Exception) { Decks = backup; throw; }
        }

        public static string NewId() { return Guid.NewGuid().ToString("N"); }

        /// <summary>例外を画面向けの短い文に。</summary>
        public static string Describe(Exception e)
        {
            if (e is UnauthorizedAccessException) return "書き込みが許可されていません（読み取り専用か、アクセス権がありません）";
            if (e is IOException) return "ファイルを書き込めませんでした（ほかのアプリが開いている可能性があります）";
            if (e is InvalidOperationException) return e.Message;
            return "保存中にエラーが起きました（" + e.GetType().Name + "）";
        }
    }
}
