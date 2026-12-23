using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace MiraesChronicle.Core
{
    /// <summary>MC-20261223-02: CPU の強さの段階。値は表示の順（弱い → 強い）。</summary>
    public enum CpuLevel { Weak = 0, Normal = 1, Strong = 2 }

    /// <summary>MC-20261223-02: CPU の強さの段階の名前と一覧。</summary>
    public static class CpuLevels
    {
        public const CpuLevel Default = CpuLevel.Normal;
        /// <summary>画面に並べる順（弱い・普通・強い）。</summary>
        public static readonly IReadOnlyList<CpuLevel> All = Array.AsReadOnly(new[] { CpuLevel.Weak, CpuLevel.Normal, CpuLevel.Strong });

        public static string Name(CpuLevel level)
        {
            switch (level)
            {
                case CpuLevel.Weak: return "弱い";
                case CpuLevel.Strong: return "強い";
                default: return "普通";
            }
        }
    }

    /// <summary>
    /// settings.txt の中身（PROPOSAL_v0.8b §5 §2）。SettingsCodec.Parse で作り、Set で値を変え、SettingsCodec.Encode で書き出す。
    /// 行の並び（コメント・知らないキー）を覚えていて、書き戻しで順序を保つ。
    /// </summary>
    public sealed class SettingsDoc
    {
        internal sealed class Line
        {
            public string Key;   // null = コメント・空行（Raw をそのまま書く）
            public string Raw;
        }

        internal readonly List<Line> Lines = new List<Line>();
        readonly Dictionary<string, string> values = new Dictionary<string, string>(StringComparer.Ordinal);

        /// <summary>ファイルの形式の版（version の行。無い・数でないときは 1）。</summary>
        public int Version { get; internal set; } = 1;
        /// <summary>読めなかった（不正な UTF-8・大きすぎる）。中身は捨てて空の文書になっている。</summary>
        public bool Broken { get; internal set; }
        /// <summary>Broken の理由（ログ用の短い文。Broken でなければ null）。</summary>
        public string BrokenReason { get; internal set; }
        /// <summary>形の悪い行（= が無い・キーの形が違う）として捨てた行の数。</summary>
        public int DroppedLines { get; internal set; }
        /// <summary>同じキーの 2 つ目以降の行の数（後勝ちで 1 行にまとめた）。</summary>
        public int DuplicateLines { get; internal set; }

        /// <summary>保存してよいか（version が 2 以上の新しいファイルは読むだけ: B R-3）。</summary>
        public bool CanSave { get { return Version <= SettingsCodec.FormatVersion; } }

        /// <summary>値（無ければ null。空の値は ""）。</summary>
        public string Get(string key)
        {
            string v;
            return key != null && values.TryGetValue(key, out v) ? v : null;
        }

        public bool Has(string key) { return key != null && values.ContainsKey(key); }

        /// <summary>知っているキー・知らないキーの一覧（ファイルの順）。</summary>
        public List<string> Keys()
        {
            var l = new List<string>();
            foreach (var line in Lines) if (line.Key != null && !l.Contains(line.Key)) l.Add(line.Key);
            foreach (var k in values.Keys) if (!l.Contains(k)) l.Add(k);
            return l;
        }

        /// <summary>値を入れる（null で行を消す）。キーの形が違えば ArgumentException。値の改行は空白にする。</summary>
        public void Set(string key, string value)
        {
            if (!SettingsCodec.IsValidKey(key)) throw new ArgumentException("invalid settings key: " + key);
            if (value == null) { values.Remove(key); Lines.RemoveAll(l => l.Key == key); return; }
            values[key] = value.Replace("\r\n", " ").Replace('\r', ' ').Replace('\n', ' ').Trim();
        }

        internal void SetParsed(string key, string value) { values[key] = value; }
    }

    /// <summary>
    /// settings.txt の解析と書き出し（PROPOSAL_v0.8b §5 §2、B R-1〜R-3、C U-7）。Unity にもファイル I/O にも依存しない純粋関数。
    /// 形式: UTF-8（BOM なし・LF で書く）。1 行 1 つの key=value。# で始まる行はコメント。
    /// 読み: 厳密な UTF-8（不正なバイト・64KB 超は Broken）。先頭の BOM を除き CRLF/CR を LF に。最初の = で分け、前後の空白を除く。
    ///       キーは [A-Za-z0-9_.-]+。合わない行と = の無い行は捨てる（書き戻さない）。重複は後勝ち。version が無ければ 1。
    /// 書き: 既知・未知を問わずキーは最初に出た位置に 1 行だけ（値は最後のもの）。コメントと空行は順序を保って残す。
    ///       無いキーは末尾に足す。先頭がコメントでなければ見出しのコメントを足す。
    /// </summary>
    public static class SettingsCodec
    {
        public const int FormatVersion = 1;
        public const int MaxBytes = 64 * 1024;
        public const string KeyBgm = "audio.bgm", KeySe = "audio.se";
        public static int Volume(SettingsDoc doc, string key)
        {
            return int.TryParse(doc?.Get(key), NumberStyles.None, CultureInfo.InvariantCulture, out int n)
                && n >= 0 && n <= 100 ? n : 50;
        }

        public const string KeyVersion = "version", KeyPlayer = "setup.player", KeyCpu = "setup.cpu";
        /// <summary>MC-20261217-06: 相手（CPU）の所作の速さ（開発者用）。"fast" で間を入れない。無い・ほかの値は通常（間あり）。</summary>
        public const string KeyCpuPace = "battle.cpu_pace";
        public const string CpuPaceNormal = "normal", CpuPaceFast = "fast";

        /// <summary>CPU の所作を高速にするか（既定は false = 通常）。</summary>
        public static bool CpuPaceIsFast(SettingsDoc doc)
        {
            string v = doc?.Get(KeyCpuPace);
            return v != null && string.Equals(v.Trim(), CpuPaceFast, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>MC-20261223-02: CPU の強さ（weak・normal・strong）。無い・知らない値は普通。</summary>
        public const string KeyCpuLevel = "setup.cpu_level";

        public static string EncodeCpuLevel(CpuLevel level)
        {
            return level == CpuLevel.Weak ? "weak" : level == CpuLevel.Strong ? "strong" : "normal";
        }

        public static CpuLevel CpuLevelOf(SettingsDoc doc)
        {
            string v = doc?.Get(KeyCpuLevel)?.Trim();
            foreach (var level in CpuLevels.All)
                if (string.Equals(v, EncodeCpuLevel(level), StringComparison.OrdinalIgnoreCase)) return level;
            return CpuLevels.Default;
        }
        public const string HeaderComment = "# EnergyChargeDuel settings";

        static readonly Encoding Utf8Strict = new UTF8Encoding(false, true);

        /// <summary>キーの形（^[A-Za-z0-9_.\-]+$）。</summary>
        public static bool IsValidKey(string key)
        {
            if (string.IsNullOrEmpty(key)) return false;
            foreach (char c in key)
            {
                bool ok = (c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '_' || c == '.' || c == '-';
                if (!ok) return false;
            }
            return true;
        }

        /// <summary>ファイルのバイト列から読む（厳密な UTF-8。不正なバイト・MaxBytes 超は Broken の空の文書）。null は空のファイル扱い。</summary>
        public static SettingsDoc ParseBytes(byte[] bytes)
        {
            if (bytes == null || bytes.Length == 0) return Parse("");
            if (bytes.Length > MaxBytes) return BrokenDoc("ファイルが大きすぎます（" + bytes.Length + " バイト > " + MaxBytes + "）");
            string text;
            try { text = Utf8Strict.GetString(bytes); }
            catch (DecoderFallbackException) { return BrokenDoc("文字コードが UTF-8 ではありません"); }
            catch (ArgumentException) { return BrokenDoc("文字コードが UTF-8 ではありません"); }
            return Parse(text);
        }

        static SettingsDoc BrokenDoc(string why)
        {
            var d = new SettingsDoc();
            d.Broken = true; d.BrokenReason = why;
            return d;
        }

        /// <summary>文字列から読む（BOM・CRLF は正規化する）。null は空。</summary>
        public static SettingsDoc Parse(string text)
        {
            var doc = new SettingsDoc();
            text = CreditsGenerator.Normalize(text ?? "");
            if (text.Length > MaxBytes && Encoding.UTF8.GetByteCount(text) > MaxBytes) return BrokenDoc("ファイルが大きすぎます（" + MaxBytes + " バイト超）");
            var raw = text.Split('\n');
            int n = raw.Length;
            if (n > 0 && raw[n - 1].Length == 0) n--;   // 末尾の改行の後の空要素
            var seen = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < n; i++)
            {
                string line = raw[i];
                string t = line.Trim();
                if (t.Length == 0 || t[0] == '#') { doc.Lines.Add(new SettingsDoc.Line { Raw = line.TrimEnd() }); continue; }
                int eq = line.IndexOf('=');
                if (eq < 0) { doc.DroppedLines++; continue; }
                string key = line.Substring(0, eq).Trim(), value = line.Substring(eq + 1).Trim();
                if (!IsValidKey(key)) { doc.DroppedLines++; continue; }
                if (seen.Contains(key)) doc.DuplicateLines++;
                else { seen.Add(key); doc.Lines.Add(new SettingsDoc.Line { Key = key }); }
                doc.SetParsed(key, value);
            }
            string ver = doc.Get(KeyVersion);
            int v;
            doc.Version = ver != null && int.TryParse(ver, NumberStyles.None, CultureInfo.InvariantCulture, out v) && v >= 1 ? v : 1;
            return doc;
        }

        /// <summary>書き出す（BOM なし・LF・末尾に改行）。version は FormatVersion で書く（CanSave でない文書は呼び出し側で書かないこと）。</summary>
        public static string Encode(SettingsDoc doc)
        {
            if (doc == null) doc = new SettingsDoc();
            var sb = new StringBuilder();
            bool headerNeeded = doc.Lines.Count == 0 || doc.Lines[0].Key != null || !doc.Lines[0].Raw.TrimStart().StartsWith("#", StringComparison.Ordinal);
            if (headerNeeded) sb.Append(HeaderComment).Append('\n');
            var written = new HashSet<string>(StringComparer.Ordinal);
            foreach (var line in doc.Lines)
            {
                if (line.Key == null) { sb.Append(line.Raw).Append('\n'); continue; }
                if (written.Contains(line.Key)) continue;
                string v = line.Key == KeyVersion ? FormatVersion.ToString(CultureInfo.InvariantCulture) : doc.Get(line.Key);
                if (v == null) continue;
                written.Add(line.Key);
                sb.Append(line.Key).Append('=').Append(v).Append('\n');
            }
            // 無い既知のキーは version → setup.player → setup.cpu の順、続けて未知のキー（Set で足したもの）
            if (!written.Contains(KeyVersion)) { sb.Append(KeyVersion).Append('=').Append(FormatVersion.ToString(CultureInfo.InvariantCulture)).Append('\n'); written.Add(KeyVersion); }
            foreach (var k in new[] { KeyPlayer, KeyCpu })
            {
                if (written.Contains(k) || !doc.Has(k)) continue;
                sb.Append(k).Append('=').Append(doc.Get(k)).Append('\n'); written.Add(k);
            }
            foreach (var k in doc.Keys())
            {
                if (written.Contains(k) || !doc.Has(k)) continue;
                sb.Append(k).Append('=').Append(doc.Get(k)).Append('\n'); written.Add(k);
            }
            return sb.ToString();
        }
    }
}
