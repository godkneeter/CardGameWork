using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using EnergyCharge.Core;

namespace EnergyCharge.Sim
{
    /// <summary>配布物に入れるか（ReleaseRules.Classify の結果）。</summary>
    public enum ReleaseClass { Include, Exclude, Unknown }

    /// <summary>ビルドのフォルダの一覧を選別した結果。Unknown が 1 つでもあれば zip を作らない。</summary>
    public sealed class ReleaseSelection
    {
        /// <summary>入れるもの（正規化した相対パス、Ordinal 順）。</summary>
        public List<string> Included = new List<string>();
        /// <summary>外すもの（正規化した相対パス、Ordinal 順。manifest の「外したファイル」に書く）。</summary>
        public List<string> Excluded = new List<string>();
        /// <summary>入れるとも外すとも決まらないもの（元の表記のまま、Ordinal 順）。</summary>
        public List<string> Unknown = new List<string>();
        /// <summary>Unknown が無く、入れるものが 1 つ以上ある。</summary>
        public bool CanPackage { get { return Unknown.Count == 0 && Included.Count > 0; } }
    }

    /// <summary>T4 の前提チェックの入力。ファイルの有無・中身は呼び出し側（エディタ）が集めて渡す。</summary>
    public sealed class ReleasePrecheckInput
    {
        /// <summary>今の GameVersion.Number。</summary>
        public string GameVersion = EnergyCharge.Core.GameVersion.Number;
        /// <summary>Build_Unity6/EnergyChargeDuel.exe がある。</summary>
        public bool ExeExists;
        /// <summary>ProjectValidation.RunAndLog() のエラーの件数。</summary>
        public int ValidationErrors;
        /// <summary>logs/last_build.txt の本文（無ければ null）。</summary>
        public string LastBuildText;
        /// <summary>logs/autotest_player/summary.txt の本文（無ければ null）。</summary>
        public string SummaryText;
        /// <summary>Build_Unity6/CREDITS.txt が docs/CREDITS.txt とバイト単位で同じ。</summary>
        public bool CreditsMatch;
        /// <summary>Build_Unity6/licenses の OFL.txt・CC-BY-3.0.txt が docs/licenses とバイト単位で同じ（両方ある）。</summary>
        public bool LicensesMatch;
        /// <summary>docs/README_PLAYER.txt がある。</summary>
        public bool ReadmeExists;
        /// <summary>T3（Player AutoTest）が実行中。</summary>
        public bool AutoTestRunning;
    }

    /// <summary>T4 の前提チェックの結果。</summary>
    public sealed class ReleasePrecheckResult
    {
        public List<string> Problems = new List<string>();
        /// <summary>last_build.txt のビルドの GUID（読めなければ null）。manifest に書く。</summary>
        public string BuildGuid;
        public bool Ok { get { return Problems.Count == 0; } }
    }

    /// <summary>last_build.txt（Build Windows が書く）を読んだもの。</summary>
    public sealed class LastBuildInfo
    {
        public string Guid;
        public string Version;
        public string Time;
    }

    /// <summary>summary.txt（T3 が書く）を読んだもの。</summary>
    public sealed class AutoTestSummaryInfo
    {
        public bool Pass;
        public string Version;
        public string BuildGuid;
    }

    /// <summary>配布物の 1 ファイル（相対パスは / 区切り、zip の中のルートフォルダは含めない）。</summary>
    public sealed class ReleaseFile
    {
        public string Path;
        public long Size;
        /// <summary>SHA-256 の小文字 16 進 64 文字。</summary>
        public string Sha256;

        public ReleaseFile() { }
        public ReleaseFile(string path, long size, string sha256) { Path = path; Size = size; Sha256 = sha256; }
    }

    /// <summary>manifest の材料。</summary>
    public sealed class ReleaseManifestInput
    {
        public string GameVersion = EnergyCharge.Core.GameVersion.Number;
        public string BuildGuid;
        /// <summary>作った日時（呼び出し側で書式を決めて渡す。例 "2026-12-02T10:00:00+09:00"）。</summary>
        public string CreatedAt;
        /// <summary>zip のファイル名（例 EnergyChargeDuel_v1.3.1_20261202.zip）。</summary>
        public string ZipName;
        public long ZipSize;
        public string ZipSha256;
        public List<ReleaseFile> Files = new List<ReleaseFile>();
        /// <summary>外したファイル（ビルドのフォルダからの相対パス）。manifest には当たった規則と一緒に書く。</summary>
        public List<string> ExcludedFiles = new List<string>();
        /// <summary>ProjectValidation.RunAndLog() のエラーと警告の件数（C R-1）。</summary>
        public int ValidationErrors;
        public int ValidationWarnings;
    }

    /// <summary>
    /// T4 配布パッケージの規則（PROPOSAL_v0.7b §9）。ファイルは読み書きしない純粋関数。パスはビルドのフォルダ（Build_Unity6）からの相対パス。
    /// 選別は Include / Exclude / Unknown の 3 値で、大文字小文字を区別せず、除外が優先。
    /// </summary>
    public static class ReleaseRules
    {
        public const string ProductName = "EnergyChargeDuel";
        public const string ExeName = "EnergyChargeDuel.exe";
        public const string CrashHandlerName = "UnityCrashHandler64.exe";
        public const string DataDir = "EnergyChargeDuel_Data";
        public const string CreditsName = "CREDITS.txt";
        public const string ReadmeName = "README_PLAYER.txt";
        /// <summary>README_PLAYER.txt の版のプレースホルダ。</summary>
        public const string VersionPlaceholder = "{VERSION}";
        /// <summary>入れるライセンスのファイル（licenses/ の下）。</summary>
        public static readonly string[] LicenseFiles = { "OFL.txt", "CC-BY-3.0.txt" };
        /// <summary>summary.txt の 1 行目の先頭（合格のとき）。</summary>
        public const string SummaryPassPrefix = "Player AutoTest PASS";

        /// <summary>ビルド直下で入れるファイル（このほか直下の *.dll）。README_PLAYER.txt はビルドに置かず zip に直接書くので、ビルドにあれば Unknown（§9.2）。</summary>
        static readonly string[] IncludeRootFiles = { ExeName, CrashHandlerName, CreditsName };
        static readonly string[] IncludeDirs = { "D3D12", DataDir, "MonoBleedingEdge" };
        /// <summary>どの深さのフォルダ名にも当てる除外のパターン（* が使える）。</summary>
        static readonly string[] ExcludeDirPatterns = { "UserDecks*", "logs", "autotest*", "*_DoNotShip", "*_BackUpThisFolder_ButDontShipItWithYourGame", "crash*" };
        /// <summary>どの深さのファイル名にも当てる除外のパターン。</summary>
        static readonly string[] ExcludeFilePatterns = { "decks.*", "settings.txt*", "*.log", "*.pdb", "*.tmp", "*.old", ".probe", "Thumbs.db", "desktop.ini", "crash*" };

        // ------------------------------------------------------------ 選別
        /// <summary>\ を / にし、先頭の ./ を取る。空・絶対パス・ドライブ名・.. を含むものは null。</summary>
        public static string NormalizePath(string rel)
        {
            if (string.IsNullOrEmpty(rel)) return null;
            string p = rel.Replace('\\', '/');
            while (p.StartsWith("./", StringComparison.Ordinal)) p = p.Substring(2);
            if (p.Length == 0 || p[0] == '/' || p.IndexOf(':') >= 0) return null;
            foreach (var seg in p.Split('/')) if (seg == "..") return null;
            return p;
        }

        /// <summary>1 つのパスを選別する。除外が優先、大文字小文字を区別しない。末尾が / のパスはフォルダとして扱う。</summary>
        public static ReleaseClass Classify(string relPath)
        {
            string p = NormalizePath(relPath);
            if (p == null) return ReleaseClass.Unknown;
            bool isDir = p.EndsWith("/", StringComparison.Ordinal);
            var segs = p.TrimEnd('/').Split('/');
            foreach (var s in segs) if (s.Length == 0) return ReleaseClass.Unknown;
            // 除外（どの深さにも当てる。許可より優先）
            if (ExcludeRuleOf(segs, isDir) != null) return ReleaseClass.Exclude;
            // 入れるもの
            if (segs.Length == 1 && !isDir)
            {
                foreach (var f in IncludeRootFiles) if (Eq(segs[0], f)) return ReleaseClass.Include;
                if (Glob(segs[0], "*.dll")) return ReleaseClass.Include;
                return ReleaseClass.Unknown;
            }
            foreach (var d in IncludeDirs) if (Eq(segs[0], d)) return ReleaseClass.Include;
            if (Eq(segs[0], "licenses"))
            {
                if (segs.Length == 1) return ReleaseClass.Include; // licenses/ フォルダそのもの
                if (segs.Length == 2 && !isDir) foreach (var f in LicenseFiles) if (Eq(segs[1], f)) return ReleaseClass.Include;
            }
            return ReleaseClass.Unknown;
        }

        /// <summary>除外に当たった規則（例 "UserDecks*/"・"*.pdb"）。除外でなければ null。manifest の「外したファイル」に書く。</summary>
        public static string ExcludeRule(string relPath)
        {
            string p = NormalizePath(relPath);
            if (p == null) return null;
            bool isDir = p.EndsWith("/", StringComparison.Ordinal);
            return ExcludeRuleOf(p.TrimEnd('/').Split('/'), isDir);
        }

        static string ExcludeRuleOf(string[] segs, bool isDir)
        {
            for (int i = 0; i < segs.Length; i++)
            {
                bool last = i == segs.Length - 1;
                // フォルダの規則は途中のフォルダにも、末尾の名前にも当てる（"logs" という名前のファイルも外す）
                foreach (var d in ExcludeDirPatterns) if (Glob(segs[i], d)) return d + "/";
                if (last && !isDir) foreach (var f in ExcludeFilePatterns) if (Glob(segs[i], f)) return f;
            }
            return null;
        }

        /// <summary>zip の中に入っていてよいか（ビルドから入れるもの＋zip に直接書く README_PLAYER.txt）。読み直しの検証で使う。</summary>
        public static bool AllowedInPackage(string relPath)
        {
            var p = NormalizePath(relPath);
            if (p == null) return false;
            if (Eq(p, ReadmeName)) return true;
            return Classify(p) == ReleaseClass.Include;
        }

        /// <summary>ビルドのフォルダのファイル一覧を選別する（結果はそれぞれ Ordinal 順）。</summary>
        public static ReleaseSelection Select(IEnumerable<string> relPaths)
        {
            var sel = new ReleaseSelection();
            if (relPaths == null) return sel;
            foreach (var raw in relPaths)
            {
                var c = Classify(raw);
                if (c == ReleaseClass.Include) sel.Included.Add(NormalizePath(raw));
                else if (c == ReleaseClass.Exclude) sel.Excluded.Add(NormalizePath(raw));
                else sel.Unknown.Add(raw ?? "(null)");
            }
            sel.Included.Sort(string.CompareOrdinal);
            sel.Excluded.Sort(string.CompareOrdinal);
            sel.Unknown.Sort(string.CompareOrdinal);
            return sel;
        }

        /// <summary>配布物に必ず要るもの。末尾が / のものは「その下にファイルが 1 つ以上ある」。</summary>
        public static readonly string[] RequiredEntries =
        {
            ExeName, CrashHandlerName, "UnityPlayer.dll", DataDir + "/", "MonoBleedingEdge/", CreditsName, "licenses/OFL.txt", "licenses/CC-BY-3.0.txt", ReadmeName,
        };

        /// <summary>必須のうち paths（配布物の相対パス。README_PLAYER.txt も含めて渡す）に無いもの。大文字小文字は区別しない。</summary>
        public static List<string> MissingRequired(IEnumerable<string> paths)
        {
            var norm = new List<string>();
            if (paths != null) foreach (var p in paths) { var n = NormalizePath(p); if (n != null) norm.Add(n); }
            var missing = new List<string>();
            foreach (var r in RequiredEntries)
            {
                bool found = false;
                foreach (var p in norm)
                {
                    if (r.EndsWith("/", StringComparison.Ordinal) ? p.Length > r.Length && p.StartsWith(r, StringComparison.OrdinalIgnoreCase) : Eq(p, r)) { found = true; break; }
                }
                if (!found) missing.Add(r);
            }
            return missing;
        }

        // ------------------------------------------------------------ 前提チェック
        /// <summary>last_build.txt の 1 行分（Build Windows はこの形で書く）。改行は LF。</summary>
        public static string FormatLastBuild(string guid, string version, string timeUtcIso)
        {
            return "guid: " + guid + "\nversion: " + version + "\ntime: " + timeUtcIso + "\n";
        }

        /// <summary>T3 が summary.txt に足す行（例 "build: 0123abcd…"）。</summary>
        public static string SummaryBuildLine(string guid) { return "build: " + guid; }

        static readonly Regex KeyValue = new Regex(@"(?:^|\s)(guid|build|version|time):\s*(\S+)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        /// <summary>last_build.txt を読む（"guid: …"・"version: …"・"time: …" の行。順は問わない）。null なら null。</summary>
        public static LastBuildInfo ParseLastBuild(string text)
        {
            if (text == null) return null;
            var info = new LastBuildInfo();
            foreach (var line in Lines(text))
                foreach (Match m in KeyValue.Matches(line))
                {
                    string k = m.Groups[1].Value.ToLowerInvariant(), v = m.Groups[2].Value;
                    if ((k == "guid" || k == "build") && info.Guid == null) info.Guid = v;
                    else if (k == "version" && info.Version == null) info.Version = v;
                    else if (k == "time" && info.Time == null) info.Time = v;
                }
            return info;
        }

        /// <summary>summary.txt を読む（1 行目が "Player AutoTest PASS" で始まれば合格。"version: …" と "build: …" はどの行でもよい）。null なら null。</summary>
        public static AutoTestSummaryInfo ParseSummary(string text)
        {
            if (text == null) return null;
            var info = new AutoTestSummaryInfo();
            bool first = true;
            foreach (var line in Lines(text))
            {
                if (first) { if (line.Trim().Length == 0) continue; info.Pass = line.TrimStart().StartsWith(SummaryPassPrefix, StringComparison.Ordinal); first = false; continue; }
                foreach (Match m in KeyValue.Matches(line))
                {
                    string k = m.Groups[1].Value.ToLowerInvariant(), v = m.Groups[2].Value;
                    if (k == "version" && info.Version == null) info.Version = v;
                    else if ((k == "build" || k == "guid") && info.BuildGuid == null) info.BuildGuid = v;
                }
            }
            return info;
        }

        /// <summary>T4 の前提を判定する（どれかが NG なら Problems に理由が入る）。日時は比べない（GUID で照合する）。</summary>
        public static ReleasePrecheckResult CheckPreconditions(ReleasePrecheckInput input)
        {
            var r = new ReleasePrecheckResult();
            if (input == null) { r.Problems.Add("入力がありません"); return r; }
            string ver = input.GameVersion ?? "";
            if (input.AutoTestRunning) r.Problems.Add("Player AutoTest（T3）の実行中です。終わってから実行してください。");
            if (!input.ExeExists) r.Problems.Add("Build_Unity6/" + ExeName + " がありません。先に Build Windows を実行してください。");
            if (input.ValidationErrors > 0) r.Problems.Add("ProjectValidator のエラーが " + input.ValidationErrors.ToString(CultureInfo.InvariantCulture) + " 件あります。直してから実行してください。");
            var lb = ParseLastBuild(input.LastBuildText);
            if (lb == null) r.Problems.Add("logs/last_build.txt がありません。Build Windows でビルドし直してください。");
            else
            {
                if (string.IsNullOrEmpty(lb.Guid)) r.Problems.Add("logs/last_build.txt にビルドの GUID がありません。Build Windows でビルドし直してください。");
                else r.BuildGuid = lb.Guid;
                if (lb.Version != ver) r.Problems.Add("ビルドの版（" + (lb.Version ?? "なし") + "）が今の GameVersion（" + ver + "）と違います。Build Windows でビルドし直してください。");
            }
            var su = ParseSummary(input.SummaryText);
            if (su == null) r.Problems.Add("logs/autotest_player/summary.txt がありません。T3（Build + Player AutoTest）を先に実行してください。");
            else
            {
                if (!su.Pass) r.Problems.Add("T3 の結果が PASS ではありません。T3 を合格させてから実行してください。");
                if (su.Version != ver) r.Problems.Add("T3 の版（" + (su.Version ?? "なし") + "）が今の GameVersion（" + ver + "）と違います。T3 を先に実行してください。");
                if (lb != null && !string.IsNullOrEmpty(lb.Guid))
                {
                    if (string.IsNullOrEmpty(su.BuildGuid)) r.Problems.Add("summary.txt にビルドの GUID がありません。T3 を先に実行してください。");
                    else if (!string.Equals(su.BuildGuid, lb.Guid, StringComparison.OrdinalIgnoreCase))
                        r.Problems.Add("T3 で確かめたビルド（" + su.BuildGuid + "）と今のビルド（" + lb.Guid + "）が違います。T3 を先に実行してください。");
                }
            }
            if (!input.CreditsMatch) r.Problems.Add("Build_Unity6/CREDITS.txt が docs/CREDITS.txt と違う（または無い）。ビルドからやり直してください。");
            if (!input.LicensesMatch) r.Problems.Add("Build_Unity6/licenses が docs/licenses と違う（または無い）。ビルドからやり直してください。");
            if (!input.ReadmeExists) r.Problems.Add("docs/" + ReadmeName + " がありません。");
            return r;
        }

        // ------------------------------------------------------------ 名前
        /// <summary>zip の中のルートフォルダ名（例 EnergyChargeDuel_v1.3.1）。</summary>
        public static string RootFolder(string version) { return ProductName + "_v" + version; }

        /// <summary>zip のエントリ名（/ 区切り。例 EnergyChargeDuel_v1.3.1/EnergyChargeDuel_Data/app.info）。</summary>
        public static string EntryName(string version, string relPath)
        {
            var p = NormalizePath(relPath);
            if (p == null) throw new ArgumentException("相対パスではありません: " + relPath);
            return RootFolder(version) + "/" + p;
        }

        /// <summary>出力の名前の元（例 EnergyChargeDuel_v1.3.1_20261202）。日付は InvariantCulture の yyyyMMdd。</summary>
        public static string PackageBaseName(string version, DateTime date)
        {
            return RootFolder(version) + "_" + date.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
        }

        public static string ZipFileName(string baseName) { return baseName + ".zip"; }
        public static string ManifestFileName(string baseName) { return baseName + "_manifest.txt"; }

        /// <summary>
        /// 上書きしない名前を選ぶ: baseName、baseName_2、baseName_3 … のうち、zip と manifest の両方が existingFileNames（releases/ のファイル名）に無い最初のもの。大文字小文字は区別しない。
        /// </summary>
        public static string UniqueBaseName(string baseName, IEnumerable<string> existingFileNames)
        {
            var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (existingFileNames != null) foreach (var f in existingFileNames) if (f != null) set.Add(FileNameOf(f));
            for (int n = 1; n < 100000; n++)
            {
                string b = n == 1 ? baseName : baseName + "_" + n.ToString(CultureInfo.InvariantCulture);
                if (!set.Contains(ZipFileName(b)) && !set.Contains(ManifestFileName(b))) return b;
            }
            throw new InvalidOperationException("空いている名前がありません: " + baseName);
        }

        // ------------------------------------------------------------ manifest
        /// <summary>
        /// manifest の本文（UTF-8 で書く。改行は CRLF、BOM なし）。ファイルは zip の中のパス（トップフォルダを含む）、外したものはビルドのフォルダからの相対パス。どちらも Ordinal 順。
        /// </summary>
        public static string BuildManifest(ReleaseManifestInput m)
        {
            if (m == null) throw new ArgumentNullException("m");
            var inv = CultureInfo.InvariantCulture;
            var files = new List<ReleaseFile>(m.Files ?? new List<ReleaseFile>());
            files.Sort((a, b) => string.CompareOrdinal(a.Path, b.Path));
            var excluded = new List<string>(m.ExcludedFiles ?? new List<string>());
            excluded.Sort(string.CompareOrdinal);
            long total = 0; foreach (var f in files) total += f.Size;
            var sb = new StringBuilder();
            Action<string> L = s => sb.Append(s).Append("\r\n");
            L("EnergyChargeDuel release manifest");
            L("GameVersion: " + m.GameVersion);
            L("BuildGuid: " + m.BuildGuid);
            L("Created: " + m.CreatedAt);
            L("Zip: " + m.ZipName);
            L("ZipSize: " + m.ZipSize.ToString(inv));
            L("ZipSHA256: " + m.ZipSha256);
            L("Validate: errors " + m.ValidationErrors.ToString(inv) + ", warnings " + m.ValidationWarnings.ToString(inv));
            L("Root: " + RootFolder(m.GameVersion) + "/");
            L("Files: " + files.Count.ToString(inv));
            L("TotalSize: " + total.ToString(inv));
            L("");
            L("# files (path<TAB>size<TAB>sha256)");
            foreach (var f in files) L(EntryName(m.GameVersion, f.Path) + "\t" + f.Size.ToString(inv) + "\t" + f.Sha256);
            L("");
            L("# excluded (path<TAB>rule) " + excluded.Count.ToString(inv));
            foreach (var e in excluded) L(e + "\t" + (ExcludeRule(e) ?? "?"));
            return sb.ToString();
        }

        // ------------------------------------------------------------ README_PLAYER
        /// <summary>{VERSION} だけを版で置き換える（BOM・改行など、ほかは正本のまま。§9.2、B-T4-8）。</summary>
        public static string ApplyReadmeVersion(string template, string version)
        {
            if (template == null) return null;
            return template.Replace(VersionPlaceholder, version ?? "");
        }

        static readonly Regex Placeholder = new Regex(@"\{[A-Za-z_][A-Za-z0-9_]*\}", RegexOptions.CultureInvariant);

        /// <summary>{VERSION} のようなプレースホルダが残っている。</summary>
        public static bool HasPlaceholder(string text) { return text != null && Placeholder.IsMatch(text); }

        // ------------------------------------------------------------ 読み直しの検証
        /// <summary>
        /// zip を読み直した結果（actual）を、書いたつもりのもの（expected）と比べる。問題が無ければ空の一覧。
        /// canonicalSha256 には CREDITS.txt・licenses/*.txt の docs の正本の SHA-256 を相対パスで渡す。readmeText は zip の中の README_PLAYER.txt の本文。
        /// </summary>
        public static List<string> VerifyPackage(IList<ReleaseFile> expected, IList<ReleaseFile> actual, IDictionary<string, string> canonicalSha256, string readmeText)
        {
            var problems = new List<string>();
            var exp = ToMap(expected, problems, "書いたもの");
            var act = ToMap(actual, problems, "zip");
            foreach (var kv in exp)
            {
                ReleaseFile a;
                if (!act.TryGetValue(kv.Key, out a)) { problems.Add("zip に無い: " + kv.Key); continue; }
                if (a.Size != kv.Value.Size) problems.Add("サイズが違う: " + kv.Key);
                if (!string.Equals(a.Sha256, kv.Value.Sha256, StringComparison.OrdinalIgnoreCase)) problems.Add("SHA-256 が違う: " + kv.Key);
            }
            foreach (var k in act.Keys) if (!exp.ContainsKey(k)) problems.Add("manifest に無いファイルが zip にある: " + k);
            foreach (var k in act.Keys) if (!AllowedInPackage(k)) problems.Add("外すべきファイル（または規則に無いファイル）が zip にある: " + k);
            foreach (var m in MissingRequired(act.Keys)) problems.Add("必須のファイルが無い: " + m);
            if (canonicalSha256 != null)
                foreach (var kv in canonicalSha256)
                {
                    ReleaseFile a;
                    var key = NormalizePath(kv.Key) ?? kv.Key;
                    if (!act.TryGetValue(key, out a)) problems.Add("正本と比べるファイルが zip に無い: " + key);
                    else if (!string.Equals(a.Sha256, kv.Value, StringComparison.OrdinalIgnoreCase)) problems.Add("docs の正本と違う: " + key);
                }
            if (readmeText == null) problems.Add(ReadmeName + " を読めません");
            else if (HasPlaceholder(readmeText)) problems.Add(ReadmeName + " にプレースホルダが残っている");
            return problems;
        }

        static Dictionary<string, ReleaseFile> ToMap(IList<ReleaseFile> files, List<string> problems, string what)
        {
            var map = new Dictionary<string, ReleaseFile>(StringComparer.OrdinalIgnoreCase);
            if (files == null) return map;
            foreach (var f in files)
            {
                var p = NormalizePath(f == null ? null : f.Path);
                if (p == null) { problems.Add(what + " に相対パスでないものがある: " + (f == null ? "(null)" : f.Path)); continue; }
                if (map.ContainsKey(p)) { problems.Add(what + " に同じパスが 2 つある: " + p); continue; }
                map[p] = f;
            }
            return map;
        }

        // ------------------------------------------------------------ 補助
        static bool Eq(string a, string b) { return string.Equals(a, b, StringComparison.OrdinalIgnoreCase); }

        /// <summary>* だけを使うパターンの一致（大文字小文字を区別しない）。</summary>
        public static bool Glob(string name, string pattern)
        {
            return GlobAt(name.ToUpperInvariant(), 0, pattern.ToUpperInvariant(), 0);
        }

        static bool GlobAt(string s, int i, string p, int j)
        {
            while (j < p.Length)
            {
                if (p[j] == '*')
                {
                    for (int k = i; k <= s.Length; k++) if (GlobAt(s, k, p, j + 1)) return true;
                    return false;
                }
                if (i >= s.Length || s[i] != p[j]) return false;
                i++; j++;
            }
            return i == s.Length;
        }

        static string FileNameOf(string path)
        {
            int k = Math.Max(path.LastIndexOf('/'), path.LastIndexOf('\\'));
            return k >= 0 ? path.Substring(k + 1) : path;
        }

        static IEnumerable<string> Lines(string text)
        {
            if (text.Length > 0 && text[0] == '﻿') text = text.Substring(1);
            return text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        }
    }
}
