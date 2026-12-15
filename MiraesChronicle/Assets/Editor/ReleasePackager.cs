using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using MiraesChronicle.Core;
using MiraesChronicle.Sim;
using UnityEditor;
using UnityEngine;

namespace EnergyCharge.EditorTools
{
    /// <summary>
    /// T4: 配布パッケージ（PROPOSAL_v0.7b §9）。
    /// 前提チェック → 選別（Unknown があれば止める）→ 一時 zip → 読み直し検証 → 改名 → manifest → ダイアログ。
    /// 規則（選別・前提・名前・manifest・検証）は Sim の ReleaseRules（純粋関数、dotnet でテスト）。ここはファイルの読み書きと zip だけ。
    /// zip は System.IO.Compression の ZipArchive だけを使う（ZipFile や .NET 5 以降の API は使わない: B-T4-6）。
    /// </summary>
    public static class ReleasePackager
    {
        const string Title = "Package Release";

        static string Root { get { return BuildScript.Root; } }
        static string BuildDir { get { return Path.Combine(Root, BuildScript.OutputFolder); } }
        static string ReleasesDir { get { return Path.Combine(Root, "releases"); } }
        static string Docs(string rel) { return Path.Combine(Root, "docs", rel.Replace('/', Path.DirectorySeparatorChar)); }

        /// <summary>1 回の実行の結果（ダイアログ・バッチの終了コード用）。</summary>
        public sealed class Result
        {
            public bool Ok;
            public string Headline;
            public List<string> Details = new List<string>();
            public string ZipPath;
            public string ManifestPath;
        }

        [MenuItem("EnergyCharge/Package Release")]
        public static void Menu()
        {
            var r = Run();
            Report(r);
        }

        /// <summary>-executeMethod EnergyCharge.EditorTools.ReleasePackager.PackageBatch（ダイアログを出さず終了コードで返す）。</summary>
        public static void PackageBatch()
        {
            var r = Run();
            Report(r);
            if (Application.isBatchMode) EditorApplication.Exit(r.Ok ? 0 : 1);
        }

        static void Report(Result r)
        {
            var sb = new StringBuilder();
            sb.AppendLine(r.Headline);
            int shown = 0;
            foreach (var d in r.Details)
            {
                if (shown++ >= 25) { sb.AppendLine("…ほか " + (r.Details.Count - 25) + " 件（Console を参照）"); break; }
                sb.AppendLine(d);
            }
            string text = sb.ToString();
            string log = "[EnergyCharge][T4] " + r.Headline + "\n" + string.Join("\n", r.Details.ToArray());
            if (r.Ok) Debug.Log(log); else Debug.LogError(log);
            if (Application.isBatchMode) return;
            if (r.Ok && r.ZipPath != null)
            {
                if (EditorUtility.DisplayDialog(Title + "：完成", text, "フォルダを開く", "閉じる")) EditorUtility.RevealInFinder(r.ZipPath);
            }
            else EditorUtility.DisplayDialog(Title + "：作れませんでした", text, "OK");
        }

        /// <summary>本体。例外も含めて Result にまとめ、作りかけは必ず消す。</summary>
        public static Result Run()
        {
            var r = new Result();
            // T3 の実行中・再生モードでは動かさない（B-T4-9）
            if (PlayerAutoTest.Running) { r.Headline = "Player AutoTest（T3）の実行中です。終わってから実行してください。"; return r; }
            if (EditorApplication.isPlayingOrWillChangePlaymode) { r.Headline = "再生モードを終了してから実行してください。"; return r; }

            string tmp = null;
            string zipPath = null;
            string manifestOut = null; // 書きかけの manifest（失敗したら消す）
            try
            {
                // ---- 1. 前提チェック
                EditorUtility.DisplayProgressBar(Title, "前提を確かめています（検証・ビルドの記録・T3 の結果）", 0f);
                string version = GameVersion.Number;
                var issues = ProjectValidation.RunAndLog(); // ProjectValidator.Run ではなく RunAndLog（BUNDLE_VERSION も見る: B-T4-5）
                int vErrors = issues.Count(i => i.IsError), vWarnings = issues.Count - vErrors;
                var pre = new ReleasePrecheckInput
                {
                    GameVersion = version,
                    ExeExists = File.Exists(Path.Combine(BuildDir, ReleaseRules.ExeName)),
                    ValidationErrors = vErrors,
                    LastBuildText = ReadOrNull(BuildScript.LastBuildPath),
                    SummaryText = ReadOrNull(PlayerAutoTest.SummaryPath),
                    CreditsMatch = SameBytes(Path.Combine(BuildDir, ReleaseRules.CreditsName), Docs(ReleaseRules.CreditsName)),
                    LicensesMatch = ReleaseRules.LicenseFiles.All(f => SameBytes(Path.Combine(BuildDir, "licenses", f), Docs("licenses/" + f))),
                    ReadmeExists = File.Exists(Docs(ReleaseRules.ReadmeName)),
                    AutoTestRunning = PlayerAutoTest.Running,
                };
                var check = ReleaseRules.CheckPreconditions(pre);
                if (!check.Ok)
                {
                    r.Headline = "前提を満たしていないため、zip は作りません。";
                    foreach (var p in check.Problems) r.Details.Add("・" + p);
                    return r;
                }

                // ---- 2. 選別（Unknown が 1 つでもあれば止める）
                EditorUtility.DisplayProgressBar(Title, "ビルドのファイルを選別しています", 0.05f);
                var rels = new List<string>();
                foreach (var f in Directory.GetFiles(BuildDir, "*", SearchOption.AllDirectories))
                    rels.Add(RelativeTo(BuildDir, f));
                var sel = ReleaseRules.Select(rels);
                if (sel.Unknown.Count > 0)
                {
                    r.Headline = "入れるとも外すとも決まらないファイルが " + sel.Unknown.Count + " 個あるため、zip は作りません（ReleaseRules の規則を見直すか、ファイルを片付けてください）。";
                    foreach (var u in sel.Unknown) r.Details.Add("・" + u);
                    return r;
                }
                // README_PLAYER.txt は docs の正本から版を置き換えて zip に直接書く（ビルドのフォルダにあれば Unknown として上で止まる）
                var included = new List<string>(sel.Included);
                var plannedPaths = new List<string>(included) { ReleaseRules.ReadmeName };
                var missing = ReleaseRules.MissingRequired(plannedPaths);
                if (missing.Count > 0)
                {
                    r.Headline = "必須のファイルがビルドに無いため、zip は作りません。";
                    foreach (var m in missing) r.Details.Add("・" + m);
                    return r;
                }
                string readme = ReleaseRules.ApplyReadmeVersion(DecodeKeepBom(File.ReadAllBytes(Docs(ReleaseRules.ReadmeName))), version);
                if (ReleaseRules.HasPlaceholder(readme))
                {
                    r.Headline = "docs/" + ReleaseRules.ReadmeName + " に置き換えられないプレースホルダがあるため、zip は作りません。";
                    return r;
                }
                byte[] readmeBytes = new UTF8Encoding(false).GetBytes(readme); // BOM は正本にあれば文字（U+FEFF）として残る

                // ---- 3. 一時 zip に書く
                Directory.CreateDirectory(ReleasesDir);
                string baseName = ReleaseRules.UniqueBaseName(ReleaseRules.PackageBaseName(version, DateTime.Now),
                    Directory.GetFiles(ReleasesDir).Select(Path.GetFileName));
                zipPath = Path.Combine(ReleasesDir, ReleaseRules.ZipFileName(baseName));
                string manifestPath = Path.Combine(ReleasesDir, ReleaseRules.ManifestFileName(baseName));
                tmp = zipPath + ".tmp";
                if (File.Exists(tmp)) File.Delete(tmp); // 前回の作りかけ（同じ名前は自分のもの）

                var written = new List<ReleaseFile>();
                using (var fs = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write))
                using (var zip = new ZipArchive(fs, ZipArchiveMode.Create))
                {
                    double lastUi = 0;
                    for (int i = 0; i < included.Count; i++)
                    {
                        string rel = included[i];
                        double now = EditorApplication.timeSinceStartup;
                        if (now - lastUi > 0.1 || i == 0)
                        {
                            lastUi = now;
                            if (EditorUtility.DisplayCancelableProgressBar(Title, "圧縮 " + (i + 1) + " / " + (included.Count + 1) + ": " + rel, 0.1f + 0.6f * i / Math.Max(1, included.Count)))
                                throw new OperationCanceledException();
                        }
                        string src = Path.Combine(BuildDir, rel.Replace('/', Path.DirectorySeparatorChar));
                        var entry = zip.CreateEntry(ReleaseRules.EntryName(version, rel), System.IO.Compression.CompressionLevel.Optimal); // エントリ名は / 区切り（B-T4-4）
                        entry.LastWriteTime = new DateTimeOffset(File.GetLastWriteTime(src));
                        using (var input = new FileStream(src, FileMode.Open, FileAccess.Read, FileShare.Read))
                        using (var output = entry.Open())
                            written.Add(new ReleaseFile(rel, input.Length, CopyAndHash(input, output)));
                    }
                    var re = zip.CreateEntry(ReleaseRules.EntryName(version, ReleaseRules.ReadmeName), System.IO.Compression.CompressionLevel.Optimal);
                    using (var output = re.Open()) output.Write(readmeBytes, 0, readmeBytes.Length);
                    written.Add(new ReleaseFile(ReleaseRules.ReadmeName, readmeBytes.LongLength, Sha256Hex(readmeBytes)));
                }

                // ---- 4. 読み直して検証
                EditorUtility.DisplayProgressBar(Title, "zip を読み直して確かめています", 0.75f);
                var actual = new List<ReleaseFile>();
                var structural = new List<string>();
                string readBackReadme = null;
                string prefix = ReleaseRules.RootFolder(version) + "/";
                using (var fs = new FileStream(tmp, FileMode.Open, FileAccess.Read, FileShare.Read))
                using (var zip = new ZipArchive(fs, ZipArchiveMode.Read))
                {
                    foreach (var e in zip.Entries)
                    {
                        string name = e.FullName;
                        if (name.IndexOf('\\') >= 0) { structural.Add("エントリ名に \\ がある: " + name); continue; }
                        if (!name.StartsWith(prefix, StringComparison.Ordinal)) { structural.Add("ルートフォルダ（" + prefix + "）の外のエントリ: " + name); continue; }
                        if (name.EndsWith("/", StringComparison.Ordinal)) continue; // フォルダのエントリ（作らないが、あっても無視）
                        string rel = name.Substring(prefix.Length);
                        using (var s = e.Open())
                        {
                            if (string.Equals(rel, ReleaseRules.ReadmeName, StringComparison.OrdinalIgnoreCase))
                            {
                                var ms = new MemoryStream();
                                string h = CopyAndHash(s, ms);
                                readBackReadme = new UTF8Encoding(false).GetString(ms.ToArray());
                                actual.Add(new ReleaseFile(rel, ms.Length, h));
                            }
                            else
                            {
                                long size;
                                string h = HashStream(s, out size);
                                actual.Add(new ReleaseFile(rel, size, h));
                            }
                        }
                    }
                }
                var canonical = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                canonical[ReleaseRules.CreditsName] = Sha256Hex(File.ReadAllBytes(Docs(ReleaseRules.CreditsName)));
                foreach (var f in ReleaseRules.LicenseFiles) canonical["licenses/" + f] = Sha256Hex(File.ReadAllBytes(Docs("licenses/" + f)));
                var problems = new List<string>(structural);
                problems.AddRange(ReleaseRules.VerifyPackage(written, actual, canonical, readBackReadme));
                if (problems.Count > 0)
                {
                    r.Headline = "zip を読み直した検証で問題が見つかったため、作りかけを消しました。";
                    foreach (var p in problems) r.Details.Add("・" + p);
                    return r; // finally で tmp を消す
                }

                // ---- 5. 改名
                EditorUtility.DisplayProgressBar(Title, "仕上げています", 0.9f);
                long zipSize = new FileInfo(tmp).Length;
                string zipSha;
                using (var fs = new FileStream(tmp, FileMode.Open, FileAccess.Read, FileShare.Read)) { long n; zipSha = HashStream(fs, out n); }
                File.Move(tmp, zipPath);
                tmp = null;

                // ---- 6. manifest（失敗したら zip も消す）
                var mi = new ReleaseManifestInput
                {
                    GameVersion = version,
                    BuildGuid = check.BuildGuid,
                    CreatedAt = DateTimeOffset.Now.ToString("yyyy-MM-dd'T'HH:mm:sszzz", CultureInfo.InvariantCulture),
                    ZipName = Path.GetFileName(zipPath),
                    ZipSize = zipSize,
                    ZipSha256 = zipSha,
                    Files = written,
                    ExcludedFiles = sel.Excluded,
                    ValidationErrors = vErrors,
                    ValidationWarnings = vWarnings,
                };
                manifestOut = manifestPath;
                File.WriteAllText(manifestPath, ReleaseRules.BuildManifest(mi), new UTF8Encoding(false));

                // ---- 7. 報告
                long total = written.Sum(f => f.Size);
                long releasesTotal = Directory.GetFiles(ReleasesDir).Sum(f => new FileInfo(f).Length);
                r.Ok = true;
                r.ZipPath = zipPath;
                r.ManifestPath = manifestPath;
                r.Headline = "配布パッケージを作りました（読み直しの検証も OK）。";
                r.Details.Add("zip: " + zipPath);
                r.Details.Add("manifest: " + manifestPath);
                r.Details.Add("版: " + version + "　ビルド: " + check.BuildGuid);
                r.Details.Add("ファイル: " + written.Count + " 個、合計 " + Mb(total) + "（zip " + Mb(zipSize) + "）");
                r.Details.Add("外したファイル: " + sel.Excluded.Count + " 個（manifest に規則と一緒に一覧）");
                foreach (var ex in sel.Excluded.Take(8)) r.Details.Add("　- " + ex + "（" + ReleaseRules.ExcludeRule(ex) + "）");
                r.Details.Add("Validate: エラー " + vErrors + " 件、警告 " + vWarnings + " 件");
                r.Details.Add("releases フォルダの合計: " + Mb(releasesTotal));
                zipPath = null; // 完成したので消さない
                return r;
            }
            catch (OperationCanceledException)
            {
                r.Ok = false;
                r.Headline = "キャンセルしました（作りかけは消しました）。";
                return r;
            }
            catch (Exception e)
            {
                r.Ok = false;
                r.Headline = "失敗しました（作りかけは消しました）: " + e.Message;
                Debug.LogException(e);
                return r;
            }
            finally
            {
                EditorUtility.ClearProgressBar();
                TryDelete(tmp);
                if (!r.Ok) { TryDelete(zipPath); TryDelete(manifestOut); } // 改名の後に manifest で失敗したとき
            }
        }

        // ------------------------------------------------------------ 補助

        static void TryDelete(string path)
        {
            if (string.IsNullOrEmpty(path)) return;
            try { if (File.Exists(path)) File.Delete(path); }
            catch (Exception e) { Debug.LogWarning("[EnergyCharge][T4] 作りかけを消せません: " + path + " (" + e.Message + ")"); }
        }

        static string ReadOrNull(string path)
        {
            return File.Exists(path) ? File.ReadAllText(path, Encoding.UTF8) : null;
        }

        /// <summary>BOM を取り除かずに UTF-8 として読む（README_PLAYER の正本のバイト列を変えないため: B-T4-8）。</summary>
        static string DecodeKeepBom(byte[] bytes) { return new UTF8Encoding(false).GetString(bytes); }

        static bool SameBytes(string a, string b)
        {
            if (!File.Exists(a) || !File.Exists(b)) return false;
            var x = File.ReadAllBytes(a);
            var y = File.ReadAllBytes(b);
            if (x.Length != y.Length) return false;
            for (int i = 0; i < x.Length; i++) if (x[i] != y[i]) return false;
            return true;
        }

        static string RelativeTo(string dir, string file)
        {
            string d = Path.GetFullPath(dir).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
            string f = Path.GetFullPath(file);
            if (!f.StartsWith(d, StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("ビルドのフォルダの外のファイル: " + file);
            return f.Substring(d.Length).Replace('\\', '/');
        }

        static string Hex(byte[] h) { return BitConverter.ToString(h).Replace("-", "").ToLowerInvariant(); }

        static string Sha256Hex(byte[] data)
        {
            using (var sha = SHA256.Create()) return Hex(sha.ComputeHash(data));
        }

        /// <summary>input を output に写しながら SHA-256 を取る。</summary>
        static string CopyAndHash(Stream input, Stream output)
        {
            using (var sha = SHA256.Create())
            {
                var buf = new byte[81920];
                int n;
                while ((n = input.Read(buf, 0, buf.Length)) > 0)
                {
                    sha.TransformBlock(buf, 0, n, null, 0);
                    output.Write(buf, 0, n);
                }
                sha.TransformFinalBlock(buf, 0, 0);
                return Hex(sha.Hash);
            }
        }

        static string HashStream(Stream input, out long size)
        {
            using (var sha = SHA256.Create())
            {
                var buf = new byte[81920];
                int n;
                size = 0;
                while ((n = input.Read(buf, 0, buf.Length)) > 0)
                {
                    sha.TransformBlock(buf, 0, n, null, 0);
                    size += n;
                }
                sha.TransformFinalBlock(buf, 0, 0);
                return Hex(sha.Hash);
            }
        }

        static string Mb(long bytes) { return (bytes / 1048576.0).ToString("0.0", CultureInfo.InvariantCulture) + " MB"; }
    }
}
