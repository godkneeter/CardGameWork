using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using EnergyCharge.Core;
using EnergyCharge.Sim;

namespace EnergyCharge.Tests
{
    /// <summary>
    /// v0.7b（開発ツール。PROPOSAL_v0.7b §9.1〜9.4）: ReleaseRules（T4 の選別・必須・前提・名前・manifest・読み直し）、
    /// CardCatalog（docs/cards.csv）、BalanceSim.PairSeed と SeedMode、ValidationIssue.CardId。
    /// </summary>
    static partial class Program
    {
        /// <summary>--catalog: docs/cards.csv の正本を作る（単体テストより前に終わる）。入力は ProjectValidation.CollectInput と同じ材料。</summary>
        static int RunCatalog(string root, string outPath)
        {
            try
            {
                string artDir = Path.Combine(root, "EnergyChargeDuel", "Assets", "Resources", "CardArt");
                string manifestPath = Path.Combine(root, "docs", "art_manifest.tsv");
                var art = Directory.Exists(artDir) ? Directory.GetFiles(artDir).Select(Path.GetFileName).Where(f => !f.EndsWith(".meta", StringComparison.OrdinalIgnoreCase)).ToList() : new List<string>();
                string manifest = File.Exists(manifestPath) ? File.ReadAllText(manifestPath, Encoding.UTF8) : null;
                string csv = CardCatalog.ToCsv(manifest, art);
                var bytes = new UTF8Encoding(false).GetBytes(csv); // BOM は ToCsv が 1 つ付ける
                string dir = Path.GetDirectoryName(Path.GetFullPath(outPath));
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                File.WriteAllBytes(outPath, bytes);
                Console.WriteLine("CATALOG written: " + outPath + " (" + (CardDatabase.All.Count) + " cards, " + bytes.Length + " bytes)");
                return 0;
            }
            catch (Exception e)
            {
                Console.WriteLine("CATALOG FAIL: " + e.Message);
                return 1;
            }
        }

        // ------------------------------------------------------------ 共通
        static List<string> BuildFixture()
        {
            string p = Path.Combine(ProjectRoot, "dotnet", "fixtures", "build_unity6_files.txt");
            return File.ReadAllLines(p, Encoding.UTF8).Where(l => l.Length > 0 && !l.StartsWith("#", StringComparison.Ordinal)).ToList();
        }

        const string Guid1 = "0123456789abcdef0123456789abcdef";
        const string Guid2 = "fedcba9876543210fedcba9876543210";

        static ReleasePrecheckInput GoodPrecheck()
        {
            return new ReleasePrecheckInput
            {
                GameVersion = "1.3.1",
                ExeExists = true,
                ValidationErrors = 0,
                LastBuildText = ReleaseRules.FormatLastBuild(Guid1, "1.3.1", "2026-12-02T01:00:00.0000000Z"),
                SummaryText = "Player AutoTest PASS : 合格\r\ntime: 2026/12/02 10:00:00  version: 1.3.1\r\nbuild: " + Guid1 + "\r\nOK  1. 終了コード 0\r\n",
                CreditsMatch = true,
                LicensesMatch = true,
                ReadmeExists = true,
            };
        }

        static void RunV07bTests()
        {
            RunReleaseRulesTests();
            RunCardCatalogTests();
            RunPairSeedTests();
            T("V7b-VAL CardId on card issues (ToString unchanged)", () =>
            {
                var card = new CardDefinition { Id = "zz_test", Name = "テスト", Type = CardType.Unit, Cost = 1, Atk = 1, Hp = 1, ArtKey = "zz_art" };
                var input = new ValidationInput { Cards = new List<CardDefinition> { card }, Presets = new List<DeckDefinition>(), CardArtFiles = new List<string> { "zz_other.png" }, ArtManifest = "" };
                var l = ProjectValidator.Run(input);
                var miss = l.FirstOrDefault(i => i.Code == ProjectValidator.ArtMissing && i.Message.Contains("zz_art"));
                Check(miss != null, "ART_MISSING");
                Eq("zz_test", miss.CardId, "CardId of art missing");
                Eq("エラー " + ProjectValidator.ArtMissing + ": 絵がありません: Resources/CardArt/zz_art.png", miss.ToString(), "ToString");
                var man = l.FirstOrDefault(i => i.Code == ProjectValidator.ManifestMissing && i.Message.Contains("zz_other"));
                Check(man != null && man.CardId == null, "manifest row for an art no card uses has no CardId");
                var extra = l.FirstOrDefault(i => i.Code == ProjectValidator.ArtMissing && i.Message.Contains("card_back"));
                Check(extra != null && extra.CardId == null, "card_back has no CardId");
                Check(new ValidationIssue(true, "X", "m").CardId == null, "default null");
            });
        }

        // ================================================================== ReleaseRules
        static void RunReleaseRulesTests()
        {
            T("V7b-R01 real Build_Unity6 listing (2026-12-02): no Unknown, pdb and UserDecks excluded, required all present", () =>
            {
                var files = BuildFixture();
                Eq(139, files.Count, "fixture lines");
                var sel = ReleaseRules.Select(files);
                Check(sel.Unknown.Count == 0, "unknown: " + string.Join(", ", sel.Unknown));
                Check(sel.CanPackage, "can package");
                foreach (var p in new[] { "EnergyChargeDuel.exe", "UnityCrashHandler64.exe", "UnityPlayer.dll", "D3D12/D3D12Core.dll", "CREDITS.txt", "licenses/OFL.txt", "licenses/CC-BY-3.0.txt",
                    "EnergyChargeDuel_Data/Managed/EnergyCharge.Core.dll", "EnergyChargeDuel_Data/Resources/unity default resources", "MonoBleedingEdge/EmbedRuntime/mono-2.0-bdwgc.dll",
                    "MonoBleedingEdge/etc/mono/4.5/settings.map" })
                    Check(sel.Included.Contains(p), "included " + p);
                Check(!sel.Included.Any(p => p.EndsWith(".pdb", StringComparison.OrdinalIgnoreCase)), "no pdb included");
                Eq(files.Count(f => f.EndsWith(".pdb", StringComparison.Ordinal)) + 1, sel.Excluded.Count, "excluded = pdb + UserDecks/settings.txt");
                Check(sel.Excluded.Contains("UserDecks/settings.txt"), "UserDecks/settings.txt excluded");
                Eq("UserDecks*/", ReleaseRules.ExcludeRule("UserDecks/settings.txt"), "rule of UserDecks");
                Eq("*.pdb", ReleaseRules.ExcludeRule("EnergyChargeDuel_Data/Managed/UnityEngine.pdb"), "rule of pdb");
                Eq(files.Count, sel.Included.Count + sel.Excluded.Count, "all classified");
                var planned = new List<string>(sel.Included) { ReleaseRules.ReadmeName };
                Check(ReleaseRules.MissingRequired(planned).Count == 0, "missing: " + string.Join(",", ReleaseRules.MissingRequired(planned)));
                Check(ReleaseRules.MissingRequired(sel.Included).SequenceEqual(new[] { ReleaseRules.ReadmeName }), "README is required (written directly into the zip)");
                // Ordinal 順
                var sorted = new List<string>(sel.Included); sorted.Sort(string.CompareOrdinal);
                Check(sorted.SequenceEqual(sel.Included), "included is ordinal-sorted");
            });
            T("V7b-R02 Unknown stops packaging", () =>
            {
                var files = BuildFixture();
                files.AddRange(new[] { "foo.txt", "EnergyChargeDuel_Data2/x.bin", "licenses/other.txt", "README_PLAYER.txt", "sub/UnityPlayer.dll", "MonoBleedingEdge" /* 同名のファイル */ });
                var sel = ReleaseRules.Select(files);
                Check(!sel.CanPackage, "cannot package");
                Eq("EnergyChargeDuel_Data2/x.bin,MonoBleedingEdge,README_PLAYER.txt,foo.txt,licenses/other.txt,sub/UnityPlayer.dll", string.Join(",", sel.Unknown), "unknown list (ordinal)");
                Eq(ReleaseClass.Unknown, ReleaseRules.Classify("EnergyChargeDuel.exe.bak"), "exe.bak");
                Eq(ReleaseClass.Unknown, ReleaseRules.Classify("other.exe"), "other exe (no *.exe rule)");
                Eq(ReleaseClass.Unknown, ReleaseRules.Classify("crashreport/../x.dll"), "..");
                Eq(ReleaseClass.Unknown, ReleaseRules.Classify("/UnityPlayer.dll"), "absolute");
                Eq(ReleaseClass.Unknown, ReleaseRules.Classify("C:/Build/UnityPlayer.dll"), "drive");
                Eq(ReleaseClass.Unknown, ReleaseRules.Classify(""), "empty");
                Eq(ReleaseClass.Unknown, ReleaseRules.Classify("a//b.dll"), "empty segment");
                Check(!ReleaseRules.Select(new string[0]).CanPackage, "empty list cannot package");
            });
            T("V7b-R03 case-insensitive and backslashes", () =>
            {
                Eq(ReleaseClass.Include, ReleaseRules.Classify("energychargeduel.EXE"), "exe");
                Eq(ReleaseClass.Include, ReleaseRules.Classify("unitycrashhandler64.exe"), "crash handler");
                Eq(ReleaseClass.Include, ReleaseRules.Classify("UNITYPLAYER.DLL"), "dll");
                Eq(ReleaseClass.Include, ReleaseRules.Classify("Licenses\\ofl.TXT"), "licenses");
                Eq(ReleaseClass.Include, ReleaseRules.Classify("energychargeduel_data\\Managed\\x.dll"), "data");
                Eq(ReleaseClass.Include, ReleaseRules.Classify("d3d12/D3D12Core.dll"), "d3d12");
                Eq(ReleaseClass.Exclude, ReleaseRules.Classify("energychargeduel_data/managed/X.PDB"), "pdb in data (exclude wins)");
                Eq(ReleaseClass.Exclude, ReleaseRules.Classify("USERDECKS\\Decks.txt"), "userdecks");
                Eq(ReleaseClass.Exclude, ReleaseRules.Classify("Settings.TXT"), "settings");
                Eq("EnergyChargeDuel_v1.3.1/EnergyChargeDuel_Data/Managed/x.dll", ReleaseRules.EntryName("1.3.1", "EnergyChargeDuel_Data\\Managed\\x.dll"), "entry name uses /");
            });
            T("V7b-R04 excluded at any depth (UserDecks, settings.txt, pdb, DoNotShip, logs …)", () =>
            {
                var ex = new[]
                {
                    "UserDecks/decks.txt", "UserDecks/decks.bak", "UserDecks/.probe", "UserDecks/decks.broken-20261202", "UserDecks_autotest/decks.txt",
                    "settings.txt", "settings.txt.tmp", "decks.txt", "decks.broken-1", "EnergyChargeDuel_Data/settings.txt", "MonoBleedingEdge/decks.bak",
                    "x.pdb", "EnergyChargeDuel_BurstDebugInformation_DoNotShip/lib.txt", "EnergyChargeDuel_BackUpThisFolder_ButDontShipItWithYourGame/a.cpp",
                    "logs/a.dll", "EnergyChargeDuel_Data/logs/x", "autotest_player/01_title.png", "autotest_report.txt", "Player.log", "EnergyChargeDuel_Data/output_log.log",
                    "a.tmp", "UnityPlayer.dll.old", ".probe", "Thumbs.db", "D3D12/desktop.ini", "crash_2026-12-02.dmp", "Crashes/x.dmp", "EnergyChargeDuel_Data/crash.txt",
                };
                foreach (var p in ex) Eq(ReleaseClass.Exclude, ReleaseRules.Classify(p), p);
                Eq("UserDecks*/", ReleaseRules.ExcludeRule("UserDecks2/settings.txt.tmp"), "UserDecks2 is a UserDecks* folder (folder rule first)");
                Eq("settings.txt*", ReleaseRules.ExcludeRule("settings.txt.tmp"), "settings rule");
                Eq("*_DoNotShip/", ReleaseRules.ExcludeRule("EnergyChargeDuel_BurstDebugInformation_DoNotShip/lib.txt"), "DoNotShip rule");
                Check(ReleaseRules.ExcludeRule("UnityPlayer.dll") == null, "no rule for included");
                Eq(ReleaseClass.Include, ReleaseRules.Classify("MonoBleedingEdge/etc/mono/2.0/settings.map"), "settings.map is not settings.txt");
            });
            T("V7b-R05 required entries", () =>
            {
                var all = new List<string> { "EnergyChargeDuel.exe", "UnityCrashHandler64.exe", "UnityPlayer.dll", "EnergyChargeDuel_Data/app.info", "MonoBleedingEdge/etc/mono/config",
                    "CREDITS.txt", "licenses/OFL.txt", "licenses/CC-BY-3.0.txt", "README_PLAYER.txt" };
                Eq(0, ReleaseRules.MissingRequired(all).Count, "all present");
                foreach (var req in all)
                {
                    var l = all.Where(x => x != req).ToList();
                    Eq(1, ReleaseRules.MissingRequired(l).Count, "missing " + req);
                }
                Eq("EnergyChargeDuel_Data/", ReleaseRules.MissingRequired(new[] { "EnergyChargeDuel.exe", "UnityCrashHandler64.exe", "UnityPlayer.dll", "EnergyChargeDuel_Data/", "MonoBleedingEdge/x",
                    "CREDITS.txt", "licenses/OFL.txt", "licenses/CC-BY-3.0.txt", "README_PLAYER.txt" }).Single(), "empty _Data folder is missing");
                Eq(0, ReleaseRules.MissingRequired(all.Select(x => x.ToUpperInvariant())).Count, "case-insensitive");
            });

            // ---- 前提（純粋関数）
            T("V7b-P01 precheck OK when PASS, same version and same build guid", () =>
            {
                var r = ReleaseRules.CheckPreconditions(GoodPrecheck());
                Check(r.Ok, string.Join(" / ", r.Problems));
                Eq(Guid1, r.BuildGuid, "guid for manifest");
            });
            T("V7b-P02 precheck NG: summary is for an older build (guid differs)", () =>
            {
                var i = GoodPrecheck();
                i.LastBuildText = ReleaseRules.FormatLastBuild(Guid2, "1.3.1", "2026-12-02T02:00:00Z");
                var r = ReleaseRules.CheckPreconditions(i);
                Check(!r.Ok && r.Problems.Count == 1 && r.Problems[0].Contains(Guid1) && r.Problems[0].Contains(Guid2) && r.Problems[0].Contains("T3"), string.Join(" / ", r.Problems));
                i.SummaryText = "Player AutoTest PASS : 合格\ntime: x  version: 1.3.1\n"; // v0.7b より前の summary（build 行なし）
                Check(ReleaseRules.CheckPreconditions(i).Problems.Any(p => p.Contains("GUID")), "no build line");
                i.SummaryText = "Player AutoTest PASS : 合格\ntime: x  version: 1.3.1\nbuild: (none)\n";
                Check(!ReleaseRules.CheckPreconditions(i).Ok, "(none)");
            });
            T("V7b-P03 precheck NG: version differs (summary or build)", () =>
            {
                var i = GoodPrecheck();
                i.SummaryText = i.SummaryText.Replace("version: 1.3.1", "version: 1.3.0");
                var r = ReleaseRules.CheckPreconditions(i);
                Check(!r.Ok && r.Problems.Any(p => p.Contains("1.3.0")), string.Join(" / ", r.Problems));
                i = GoodPrecheck();
                i.LastBuildText = ReleaseRules.FormatLastBuild(Guid1, "1.3.0", "t");
                Check(ReleaseRules.CheckPreconditions(i).Problems.Any(p => p.Contains("ビルドの版")), "build version");
            });
            T("V7b-P04 precheck NG: FAIL / no summary / no last_build", () =>
            {
                var i = GoodPrecheck();
                i.SummaryText = i.SummaryText.Replace("Player AutoTest PASS", "Player AutoTest FAIL");
                Check(ReleaseRules.CheckPreconditions(i).Problems.Any(p => p.Contains("PASS ではありません")), "FAIL");
                i = GoodPrecheck(); i.SummaryText = "time: x version: 1.3.1\nPlayer AutoTest PASS\nbuild: " + Guid1 + "\n";
                Check(!ReleaseRules.CheckPreconditions(i).Ok, "PASS must be on the first line");
                i = GoodPrecheck(); i.SummaryText = null;
                Check(ReleaseRules.CheckPreconditions(i).Problems.Any(p => p.Contains("summary.txt がありません")), "no summary");
                i = GoodPrecheck(); i.LastBuildText = null;
                Check(ReleaseRules.CheckPreconditions(i).Problems.Any(p => p.Contains("last_build.txt がありません")), "no last_build");
                i = GoodPrecheck(); i.SummaryText = "\uFEFF" + i.SummaryText;
                Check(ReleaseRules.CheckPreconditions(i).Ok, "BOM is ignored");
            });
            T("V7b-P05 precheck NG: other conditions (exe, Validate, CREDITS/licenses, README, T3 running)", () =>
            {
                Action<Action<ReleasePrecheckInput>, string> ng = (mod, word) =>
                {
                    var i = GoodPrecheck(); mod(i);
                    var r = ReleaseRules.CheckPreconditions(i);
                    Check(!r.Ok && r.Problems.Count == 1 && r.Problems[0].Contains(word), word + ": " + string.Join(" / ", r.Problems));
                };
                ng(i => i.ExeExists = false, "EnergyChargeDuel.exe");
                ng(i => i.ValidationErrors = 2, "2 件");
                ng(i => i.CreditsMatch = false, "CREDITS.txt");
                ng(i => i.LicensesMatch = false, "licenses");
                ng(i => i.ReadmeExists = false, "README_PLAYER.txt");
                ng(i => i.AutoTestRunning = true, "実行中");
                Check(!ReleaseRules.CheckPreconditions(null).Ok, "null input");
            });

            // ---- 名前・manifest・README・読み直し
            T("V7b-N01 names: root folder, yyyyMMdd, _2 only when zip and manifest are both free", () =>
            {
                Eq("EnergyChargeDuel_v1.3.1", ReleaseRules.RootFolder("1.3.1"), "root");
                var prev = Thread.CurrentThread.CurrentCulture;
                try
                {
                    Thread.CurrentThread.CurrentCulture = new CultureInfo("th-TH"); // 仏暦でも yyyyMMdd は西暦（InvariantCulture）
                    Eq("EnergyChargeDuel_v1.3.1_20261202", ReleaseRules.PackageBaseName("1.3.1", new DateTime(2026, 12, 2, 23, 59, 0)), "base name");
                }
                finally { Thread.CurrentThread.CurrentCulture = prev; }
                string b = "EnergyChargeDuel_v1.3.1_20261202";
                Eq(b, ReleaseRules.UniqueBaseName(b, new[] { "other.zip" }), "free");
                Eq(b + "_2", ReleaseRules.UniqueBaseName(b, new[] { b + ".zip" }), "zip exists");
                Eq(b + "_2", ReleaseRules.UniqueBaseName(b, new[] { b + "_manifest.txt" }), "only manifest exists");
                Eq(b + "_3", ReleaseRules.UniqueBaseName(b, new[] { b + ".ZIP", b + "_2_manifest.txt" }), "case-insensitive, _2 manifest left");
                Eq(b + "_2", ReleaseRules.UniqueBaseName(b, new[] { "D:/x/releases/" + b + ".zip", b + ".zip.tmp" }), "paths and .tmp");
                Eq(b + ".zip", ReleaseRules.ZipFileName(b), "zip name");
                Eq(b + "_manifest.txt", ReleaseRules.ManifestFileName(b), "manifest name");
            });
            T("V7b-N02 manifest: CRLF, ordinal, paths with the top folder, excluded with rule, zip hash, guid, Validate", () =>
            {
                var m = new ReleaseManifestInput
                {
                    GameVersion = "1.3.1", BuildGuid = Guid1, CreatedAt = "2026-12-02T10:00:00+09:00", ZipName = "EnergyChargeDuel_v1.3.1_20261202.zip", ZipSize = 1234, ZipSha256 = new string('a', 64),
                    Files = new List<ReleaseFile> { new ReleaseFile("UnityPlayer.dll", 10, new string('1', 64)), new ReleaseFile("CREDITS.txt", 5, new string('2', 64)), new ReleaseFile("EnergyChargeDuel_Data/a", 1, new string('3', 64)) },
                    ExcludedFiles = new List<string> { "UserDecks/decks.txt", "EnergyChargeDuel_Data/Managed/a.pdb" },
                    ValidationErrors = 0, ValidationWarnings = 3,
                };
                string t = ReleaseRules.BuildManifest(m);
                Check(!t.Replace("\r\n", "").Contains("\n") && t.EndsWith("\r\n", StringComparison.Ordinal), "CRLF only");
                Check(t.Length > 0 && t[0] != '\uFEFF', "no BOM");
                foreach (var w in new[] { "GameVersion: 1.3.1", "BuildGuid: " + Guid1, "ZipSize: 1234", "ZipSHA256: " + new string('a', 64), "Files: 3", "TotalSize: 16", "Validate: errors 0, warnings 3", "Created: 2026-12-02T10:00:00+09:00" })
                    Check(t.Contains(w + "\r\n"), w);
                int i1 = t.IndexOf("EnergyChargeDuel_v1.3.1/CREDITS.txt\t5\t", StringComparison.Ordinal), i2 = t.IndexOf("EnergyChargeDuel_v1.3.1/EnergyChargeDuel_Data/a\t1\t", StringComparison.Ordinal),
                    i3 = t.IndexOf("EnergyChargeDuel_v1.3.1/UnityPlayer.dll\t10\t", StringComparison.Ordinal);
                Check(i1 > 0 && i1 < i2 && i2 < i3, "ordinal with top folder " + i1 + " " + i2 + " " + i3);
                Check(t.Contains("EnergyChargeDuel_Data/Managed/a.pdb\t*.pdb\r\nUserDecks/decks.txt\tUserDecks*/\r\n"), "excluded with rule, ordinal");
                Eq(t, ReleaseRules.BuildManifest(m), "same text twice");
            });
            T("V7b-N03 README_PLAYER: only {VERSION} is replaced (BOM and newlines kept), placeholders detected", () =>
            {
                string tpl = "\uFEFFエナジーチャージ・デュエル v{VERSION}\r\n遊び方\nend {VERSION}";
                string s = ReleaseRules.ApplyReadmeVersion(tpl, "1.3.1");
                Eq("\uFEFFエナジーチャージ・デュエル v1.3.1\r\n遊び方\nend 1.3.1", s, "replaced");
                Check(!ReleaseRules.HasPlaceholder(s), "no placeholder");
                Check(ReleaseRules.HasPlaceholder("v{DATE}"), "other placeholder");
                Check(ReleaseRules.HasPlaceholder(ReleaseRules.ApplyReadmeVersion("{VERSION} {NAME}", "1")), "unknown placeholder remains");
                Check(!ReleaseRules.HasPlaceholder("JSON 風 { \"a\": 1 } は対象外"), "braces with spaces are not placeholders");
                // 実物の正本（あれば）: {VERSION} がちょうど 1 回以上あり、置き換えた後は残らない
                string real = Path.Combine(ProjectRoot, "docs", "README_PLAYER.txt");
                if (File.Exists(real))
                {
                    string txt = new UTF8Encoding(false).GetString(File.ReadAllBytes(real));
                    Check(txt.Contains(ReleaseRules.VersionPlaceholder), "docs/README_PLAYER.txt has {VERSION}");
                    Check(!ReleaseRules.HasPlaceholder(ReleaseRules.ApplyReadmeVersion(txt, GameVersion.Number)), "no placeholder after replace");
                }
            });
            T("V7b-N04 read-back verification", () =>
            {
                Func<List<ReleaseFile>> good = () => new List<ReleaseFile>
                {
                    new ReleaseFile("EnergyChargeDuel.exe", 1, "01"), new ReleaseFile("UnityCrashHandler64.exe", 1, "02"), new ReleaseFile("UnityPlayer.dll", 1, "03"),
                    new ReleaseFile("EnergyChargeDuel_Data/app.info", 1, "04"), new ReleaseFile("MonoBleedingEdge/etc/mono/config", 1, "05"), new ReleaseFile("CREDITS.txt", 1, "C1"),
                    new ReleaseFile("licenses/OFL.txt", 1, "0F"), new ReleaseFile("licenses/CC-BY-3.0.txt", 1, "CC"), new ReleaseFile("README_PLAYER.txt", 1, "RE"),
                };
                var canon = new Dictionary<string, string> { { "CREDITS.txt", "c1" }, { "licenses/OFL.txt", "0f" }, { "licenses/CC-BY-3.0.txt", "cc" } };
                Eq(0, ReleaseRules.VerifyPackage(good(), good(), canon, "v1.3.1").Count, "good (sha is case-insensitive)");
                var a = good(); a.Add(new ReleaseFile("EnergyChargeDuel_Data/Managed/x.pdb", 1, "99"));
                var p = ReleaseRules.VerifyPackage(good(), a, canon, "v1.3.1");
                Check(p.Any(x => x.Contains("x.pdb") && x.Contains("manifest に無い")) && p.Any(x => x.Contains("x.pdb") && x.Contains("外すべき")), string.Join(" / ", p));
                a = good(); a.RemoveAll(f => f.Path == "UnityCrashHandler64.exe");
                p = ReleaseRules.VerifyPackage(good(), a, canon, "v1.3.1");
                Check(p.Any(x => x.Contains("zip に無い: UnityCrashHandler64.exe")) && p.Any(x => x.Contains("必須のファイルが無い: UnityCrashHandler64.exe")), string.Join(" / ", p));
                a = good(); a[2] = new ReleaseFile("UnityPlayer.dll", 2, "33");
                p = ReleaseRules.VerifyPackage(good(), a, canon, "v1.3.1");
                Check(p.Any(x => x.Contains("サイズが違う")) && p.Any(x => x.Contains("SHA-256 が違う")), string.Join(" / ", p));
                var badCanon = new Dictionary<string, string>(canon); badCanon["CREDITS.txt"] = "ff";
                Check(ReleaseRules.VerifyPackage(good(), good(), badCanon, "v1.3.1").Any(x => x.Contains("docs の正本と違う: CREDITS.txt")), "canonical");
                Check(ReleaseRules.VerifyPackage(good(), good(), canon, "v{VERSION}").Any(x => x.Contains("プレースホルダ")), "placeholder");
                Check(ReleaseRules.VerifyPackage(good(), good(), canon, null).Any(x => x.Contains("読めません")), "readme missing");
                a = good(); a.Add(new ReleaseFile("energychargeduel.exe", 1, "01"));
                Check(ReleaseRules.VerifyPackage(good(), a, canon, "v").Any(x => x.Contains("同じパスが 2 つ")), "duplicate (case-insensitive)");
            });
        }

        // ================================================================== CardCatalog
        static CardDefinition TestCard(string id, string name, CardType type, string art = "zz")
        {
            return new CardDefinition { Id = id, Name = name, Type = type, Cost = 2, Atk = 3, Hp = 2, Color = CardColor.Fire, ArtKey = art };
        }

        static void RunCardCatalogTests()
        {
            Func<string> realCsv = () =>
            {
                string artDir = Path.Combine(ProjectRoot, "EnergyChargeDuel", "Assets", "Resources", "CardArt");
                var art = Directory.Exists(artDir) ? Directory.GetFiles(artDir).Select(Path.GetFileName).ToList() : new List<string>();
                string mp = Path.Combine(ProjectRoot, "docs", "art_manifest.tsv");
                return CardCatalog.ToCsv(File.Exists(mp) ? File.ReadAllText(mp, Encoding.UTF8) : null, art);
            };
            T("V7b-C01 same bytes every time and under any culture (tr-TR, de-DE, ar-SA, ja-JP)", () =>
            {
                string a = realCsv();
                Eq(a, realCsv(), "twice");
                var prev = Thread.CurrentThread.CurrentCulture;
                try
                {
                    foreach (var c in new[] { "tr-TR", "de-DE", "ar-SA", "ja-JP", "fr-FR" })
                    {
                        Thread.CurrentThread.CurrentCulture = new CultureInfo(c);
                        Check(new UTF8Encoding(false).GetBytes(realCsv()).SequenceEqual(new UTF8Encoding(false).GetBytes(a)), "bytes under " + c);
                    }
                }
                finally { Thread.CurrentThread.CurrentCulture = prev; }
                // 絵の一覧の順が違っても同じ（Directory.GetFiles の順は OS で違う）
                string artDir = Path.Combine(ProjectRoot, "EnergyChargeDuel", "Assets", "Resources", "CardArt");
                var art = Directory.Exists(artDir) ? Directory.GetFiles(artDir).Select(Path.GetFileName).ToList() : new List<string>();
                art.Reverse(); art.Add("x.png.meta");
                string mp = Path.Combine(ProjectRoot, "docs", "art_manifest.tsv");
                Eq(a, CardCatalog.ToCsv(File.Exists(mp) ? File.ReadAllText(mp, Encoding.UTF8) : null, art), "art order and .meta do not matter");
            });
            T("V7b-C02 BOM once, CRLF only, header fixed, one line per card in CardDatabase.All order", () =>
            {
                string s = realCsv();
                var b = new UTF8Encoding(false).GetBytes(s);
                Check(b.Length > 6 && b[0] == 0xEF && b[1] == 0xBB && b[2] == 0xBF && !(b[3] == 0xEF && b[4] == 0xBB && b[5] == 0xBF), "exactly one BOM");
                Check(s.IndexOf('\uFEFF', 1) < 0, "no BOM inside");
                Check(!s.Replace("\r\n", "").Contains("\n") && !s.Replace("\r\n", "").Contains("\r"), "CRLF only");
                Check(s.EndsWith("\r\n", StringComparison.Ordinal), "ends with CRLF");
                var lines = s.Substring(1).Split(new[] { "\r\n" }, StringSplitOptions.None);
                Eq("id,name,color,cost,type,attack,health,keywords,text,art,art_author,art_icon,preset_copies,preset_decks", lines[0], "header");
                Eq(CardDatabase.All.Count + 2, lines.Length, "rows = cards (+ header + trailing empty)");
                for (int i = 0; i < CardDatabase.All.Count; i++)
                    Check(lines[i + 1].StartsWith(CardDatabase.All[i].Id + ",", StringComparison.Ordinal), "row " + i + " is " + CardDatabase.All[i].Id);
                Check(CardDatabase.All.Any(c => c.IsToken), "tokens exist");
                var rows = CardCatalog.Build(null, null, null, null);
                foreach (var r in rows.Where(r => r.IsToken)) Eq(CardCatalog.TypeToken, r.TypeName, "token type " + r.Id);
            });
            T("V7b-C03 preset copies: total = presets x 40, LegacyDecks not counted, decks count", () =>
            {
                var rows = CardCatalog.Build(null, null, null, null);
                Eq(DeckDefinitions.All.Count * Rules.DeckSize, rows.Sum(r => r.Copies), "total copies (" + DeckDefinitions.All.Count + " x " + Rules.DeckSize + ")");
                foreach (var r in rows)
                {
                    int exp = DeckDefinitions.All.Sum(d => d.Cards.Count(x => x == r.Id));
                    int decks = DeckDefinitions.All.Count(d => d.Cards.Contains(r.Id));
                    Eq(exp, r.Copies, "copies " + r.Id); Eq(decks, r.Decks, "decks " + r.Id);
                }
                Check(rows.Where(r => r.IsToken).All(r => r.Copies == 0), "tokens are not in presets");
            });
            T("V7b-C04 quoting (RFC 4180), newlines to ' / ', leading = + - @ get a quote mark", () =>
            {
                Eq("", CardCatalog.CsvCell(null), "null");
                Eq("abc", CardCatalog.CsvCell("abc"), "plain");
                Eq("\"a,b\"", CardCatalog.CsvCell("a,b"), "comma");
                Eq("\"say \"\"hi\"\"\"", CardCatalog.CsvCell("say \"hi\""), "quote");
                Eq("\"a\r\nb\"", CardCatalog.CsvCell("a\r\nb"), "newline is quoted if it reaches CsvCell");
                Eq("'=1+1", CardCatalog.CsvCell("=1+1"), "=");
                Eq("'+2/+0", CardCatalog.CsvCell("+2/+0"), "+");
                Eq("'-1", CardCatalog.CsvCell("-1"), "-");
                Eq("'@x", CardCatalog.CsvCell("@x"), "@");
                Eq("\"'=a,b\"", CardCatalog.CsvCell("=a,b"), "= and comma");
                Eq("a / b / c", CardCatalog.OneLine("a\nb\r\nc"), "one line");
                var card = TestCard("zz_q", "名前,\"引用\"", CardType.Spell);
                var rows = CardCatalog.Build(new[] { card }, new DeckDefinition[0], null, null, c => "=1行目\n2行目, \"x\"");
                string csv = CardCatalog.ToCsv(rows);
                var line = csv.Split(new[] { "\r\n" }, StringSplitOptions.None)[1];
                Eq("zz_q,\"名前,\"\"引用\"\"\",火,2,スペル,,,,\"'=1行目 / 2行目, \"\"x\"\"\",no,,,0,0", line, "spell line");
                Eq(3, csv.Split(new[] { "\r\n" }, StringSplitOptions.None).Length, "header + 1 row + end");
            });
            T("V7b-C05 art, manifest and problems; keywords joined with ' / '", () =>
            {
                var u = TestCard("zz_u", "ユニット", CardType.Unit, "zz_art");
                u.Keywords = Keyword.Haste | Keyword.Guard;
                var noArt = TestCard("zz_n", "絵なし", CardType.Unit, "zz_none");
                var deck = new DeckDefinition { Id = "d1", Name = "D", Cards = new List<string> { "zz_u", "zz_u", "zz_n" } };
                var deck2 = new DeckDefinition { Id = "d2", Name = "D2", Cards = new List<string> { "zz_u" } };
                string manifest = "key\tauthor\ticon\tsource\nzz_art\tLorc\tsome-icon\thttps://game-icons.net/x.html\n";
                var rows = CardCatalog.Build(new[] { u, noArt }, new[] { deck, deck2 }, manifest, new[] { "dir/zz_art.png", "zz_art.png.meta" }, c => c.Id == "zz_u" ? "疾風・攻撃誘引" : "");
                var r0 = rows[0]; var r1 = rows[1];
                Eq("疾風 / 攻撃誘引", r0.Keywords, "keywords");
                Check(r0.HasArt && r0.Author.Length > 0 && r0.Icon == "some-icon" && !r0.HasProblem, "unit with art: " + string.Join(",", r0.Problems) + " author=" + r0.Author);
                Eq(3, r0.Copies, "copies"); Eq(2, r0.Decks, "decks");
                Check(!r1.HasArt && r1.Author == "" && r1.Problems.Contains(CardCatalog.ProblemNoArt) && r1.Problems.Contains(CardCatalog.ProblemNoManifest), "no art");
                var spell = TestCard("zz_s", "呪文", CardType.Spell, "zz_art");
                Check(CardCatalog.Build(new[] { spell }, new DeckDefinition[0], manifest, new[] { "zz_art.png" }, c => " ")[0].Problems.Contains(CardCatalog.ProblemEmptyText), "empty spell text");
                string line = CardCatalog.ToCsv(rows).Split(new[] { "\r\n" }, StringSplitOptions.None)[1];
                Check(line.StartsWith("zz_u,ユニット,火,2,ユニット,3,2,疾風 / 攻撃誘引,疾風・攻撃誘引,yes,", StringComparison.Ordinal) && line.EndsWith(",some-icon,3,2", StringComparison.Ordinal), line);
                Check(CardCatalog.ToCsv(rows).Split(new[] { "\r\n" }, StringSplitOptions.None)[2].Contains(",no,,,1,1"), "no art line");
                Eq("", CardCatalog.KeywordText(Keyword.None), "no keyword");
            });
        }

        // ================================================================== PairSeed / SeedMode
        static string RecKey(SimGameRecord r) { return r.Deck0 + ">" + r.Deck1 + "|" + r.Seed + "|" + r.First + "|" + r.Winner + "|" + r.Turns + "|" + r.Reason + "|" + r.Exception; }

        static SimConfig PerPairCfg(IEnumerable<DeckDefinition> decks, int games)
        {
            var c = new SimConfig { GamesPerPair = games, Seed = 1000, SeedMode = SeedMode.PerPair };
            foreach (var d in decks) c.Decks.Add(SimDeck.FromPreset(d));
            return c;
        }

        static void RunPairSeedTests()
        {
            T("V7b-S01 PairSeed fixed values (fnv1a32-v1; cross-checked by the Python in docs/reviews/v07b_impl.md)", () =>
            {
                Eq(1468600111, BalanceSim.PairSeed(1000, "fire_nature", "water_light"), "1000 fire_nature water_light");
                Eq(1890997443, BalanceSim.PairSeed(1000, "water_light", "fire_nature"), "1000 water_light fire_nature");
                Eq(590504625, BalanceSim.PairSeed(12345, "mono_fire", "mono_dark"), "12345 mono_fire mono_dark");
                Eq(86262451, BalanceSim.PairSeed(-7, "user:マイ", ""), "-7 user:マイ (UTF-8) and empty");
                Eq(683807445, BalanceSim.PairSeed(0, "ab", "c"), "ab|c");
                Eq(1866675425, BalanceSim.PairSeed(0, "a", "bc"), "a|bc");
                Eq("fnv1a32-v1", BalanceSim.PairSeedAlgorithm, "algorithm tag");
                Eq(65535, BalanceSim.PairSeedMaxGames, "max games");
            });
            T("V7b-S02 PairSeed: (A,B) != (B,A), seed matters, range 1..0x7FFF0000 and base+65534 <= int.MaxValue for all preset pairs", () =>
            {
                Check(BalanceSim.PairSeed(5, "x", "y") != BalanceSim.PairSeed(5, "y", "x"), "asymmetric");
                Check(BalanceSim.PairSeed(5, "x", "y") != BalanceSim.PairSeed(6, "x", "y"), "seed");
                Check(BalanceSim.PairSeed(5, "x", "y") != BalanceSim.PairSeed(-5, "x", "y"), "sign of seed");
                foreach (var a in DeckDefinitions.All)
                    foreach (var b in DeckDefinitions.All)
                    {
                        int s = BalanceSim.PairSeed(1000, a.Id, b.Id);
                        Check(s >= 1 && s <= 0x7FFF0000, "range " + a.Id + ">" + b.Id + " " + s);
                        Check((long)s + BalanceSim.PairSeedMaxGames - 1 <= int.MaxValue, "no overflow");
                    }
                bool threw = false; try { BalanceSim.PairSeed(1, null, "x"); } catch (ArgumentNullException) { threw = true; }
                Check(threw, "null id");
            });
            T("V7b-S03 PerPair: adding a deck keeps every existing pair's games (records and PairStat)", () =>
            {
                var four = DeckDefinitions.All.Take(4).ToList();
                var five = DeckDefinitions.All.Take(5).ToList();
                var r4 = BalanceSim.Run(PerPairCfg(four, 5));
                var r5 = BalanceSim.Run(PerPairCfg(five, 5));
                var ids = new HashSet<string>(four.Select(d => d.Id));
                var a = r4.Records.Select(RecKey).ToList();
                var b = r5.Records.Where(r => ids.Contains(r.Deck0) && ids.Contains(r.Deck1)).Select(RecKey).ToList();
                Eq(4 * 4 * 5, a.Count, "games");
                Check(a.SequenceEqual(b), "same records for the common pairs");
                foreach (var p in r4.Pairs)
                {
                    var q = r5.Pair(p.A, p.B);
                    Check(q != null && q.Games == p.Games && q.AWins == p.AWins && q.Draws == p.Draws && q.AvgTurns == p.AvgTurns, "pair " + p.A + ">" + p.B);
                }
                var seq4 = BalanceSim.Run(new SimConfig { Decks = r4.Config.Decks, GamesPerPair = 5, Seed = 1000 });
                var seq5 = BalanceSim.Run(new SimConfig { Decks = r5.Config.Decks, GamesPerPair = 5, Seed = 1000 });
                Check(!seq4.Records.Select(RecKey).SequenceEqual(seq5.Records.Where(r => ids.Contains(r.Deck0) && ids.Contains(r.Deck1)).Select(RecKey)), "Sequential changes (why PerPair exists)");
            });
            T("V7b-S04 PerPair: reordering decks keeps each pair's games, deck stats and totals", () =>
            {
                var four = DeckDefinitions.All.Skip(3).Take(4).ToList();
                var rev = new List<DeckDefinition>(four); rev.Reverse();
                var r1 = BalanceSim.Run(PerPairCfg(four, 5));
                var r2 = BalanceSim.Run(PerPairCfg(rev, 5));
                var k1 = r1.Records.Select(RecKey).OrderBy(x => x, StringComparer.Ordinal).ToList();
                var k2 = r2.Records.Select(RecKey).OrderBy(x => x, StringComparer.Ordinal).ToList();
                Check(k1.SequenceEqual(k2), "same games");
                foreach (var d in r1.Decks)
                {
                    var e = r2.Deck(d.Id);
                    Check(e != null && e.Games == d.Games && e.Wins == d.Wins && e.FirstGames == d.FirstGames && e.AvgTurns == d.AvgTurns, "deck " + d.Id);
                }
                Eq(r1.FirstPlayerWins, r2.FirstPlayerWins, "first player wins"); Eq(r1.Decided, r2.Decided, "decided"); Eq(r1.TurnSum, r2.TurnSum, "turns");
                foreach (var kv in r1.Cards) { CardStat o; Check(r2.Cards.TryGetValue(kv.Key, out o) && o.Drawn == kv.Value.Drawn && o.Played == kv.Value.Played && o.Charged == kv.Value.Charged, "card " + kv.Key); }
                // 組の中は base + k（k は 0 から）
                var first = r1.Records.Where(r => r.Deck0 == four[0].Id && r.Deck1 == four[1].Id).Select(r => r.Seed).ToList();
                int bs = BalanceSim.PairSeed(1000, four[0].Id, four[1].Id);
                Check(first.SequenceEqual(Enumerable.Range(0, 5).Select(k => bs + k)), "seeds base+k");
            });
            T("V7b-S05 ConditionHash: Sequential is the default and unchanged by SeedMode field, PerPair differs and is stable", () =>
            {
                // 変更前と同じ値であることは実装のときに 1 回確かめた（Presets(400,1000) = 969153bf3e33644a、docs/reviews/v07b_impl.md）。
                // カードを変えるたびに直す固定値はテストに置かない（D M-2）。
                var seq = SimConfig.Presets(400, 1000);
                Eq(SeedMode.Sequential, seq.SeedMode, "default");
                string seqP = BalanceSim.ConditionHash(seq);
                var seq2 = SimConfig.Presets(400, 1000); seq2.SeedMode = SeedMode.Sequential;
                Eq(seqP, BalanceSim.ConditionHash(seq2), "explicit Sequential");
                var pp = SimConfig.Presets(400, 1000); pp.SeedMode = SeedMode.PerPair;
                Check(BalanceSim.ConditionHash(pp) != seqP, "PerPair differs");
                var pp2 = SimConfig.Presets(400, 1000); pp2.SeedMode = SeedMode.PerPair;
                Eq(BalanceSim.ConditionHash(pp), BalanceSim.ConditionHash(pp2), "PerPair stable");
                var lg = SimConfig.Legacy(400, 1000); var lg2 = SimConfig.Legacy(400, 1000); lg2.SeedMode = SeedMode.PerPair;
                Check(BalanceSim.ConditionHash(lg) != BalanceSim.ConditionHash(lg2), "Legacy PerPair differs");
            });
            T("V7b-S06 PerPair preconditions: duplicate Id, empty Id, games > 65535", () =>
            {
                var d = DeckDefinitions.All[0];
                Action<SimConfig, string> throws = (c, w) => { bool t = false; try { BalanceSim.Run(c); } catch (ArgumentException) { t = true; } Check(t, w); };
                var dup = new SimConfig { GamesPerPair = 1, SeedMode = SeedMode.PerPair, Decks = new List<SimDeck> { SimDeck.FromPreset(d), SimDeck.FromPreset(d) } };
                throws(dup, "duplicate");
                var empty = new SimConfig { GamesPerPair = 1, SeedMode = SeedMode.PerPair, Decks = new List<SimDeck> { new SimDeck("", "x", d.Cards) } };
                throws(empty, "empty id");
                var many = new SimConfig { GamesPerPair = 65536, SeedMode = SeedMode.PerPair, Decks = new List<SimDeck> { SimDeck.FromPreset(d) } };
                throws(many, "65536 games");
                dup.SeedMode = SeedMode.Sequential;
                Eq(4, BalanceSim.Run(dup).Records.Count, "Sequential allows duplicates (unchanged)");
            });
            T("V7b-S07 report: Sequential output unchanged (no SeedMode line), PerPair writes and reads it", () =>
            {
                var seq = BalanceSim.Run(new SimConfig { Decks = DeckDefinitions.All.Take(2).Select(SimDeck.FromPreset).ToList(), GamesPerPair = 2, Seed = 1000 });
                string csv = SimReport.ToCsv(seq);
                Check(!csv.Contains("SeedMode"), "no SeedMode in Sequential CSV");
                Check(csv.Contains("\nmeta,Seed,1000\nmeta,Games,"), "meta order unchanged");
                string md = SimReport.ToMarkdown(seq);
                Check(md.Contains("- seed: 1000（最初の試合は 1001）\n"), "Sequential markdown seed line");
                Eq(SeedMode.Sequential, SimReport.ReadCsv(csv).Config.SeedMode, "missing line reads as Sequential");
                var cfg = PerPairCfg(DeckDefinitions.All.Take(2), 2);
                var pp = BalanceSim.Run(cfg);
                string csv2 = SimReport.ToCsv(pp);
                Check(csv2.Contains("\nmeta,SeedMode,PerPair\n"), "PerPair line");
                var back = SimReport.ReadCsv(csv2);
                Eq(SeedMode.PerPair, back.Config.SeedMode, "round trip");
                Eq(pp.ConditionHash, back.ConditionHash, "hash round trip");
                string md2 = SimReport.ToMarkdown(pp);
                Check(md2.Contains("組ごと") && md2.Contains(BalanceSim.PairSeedAlgorithm), "PerPair markdown");
                Check(SimReport.ToMarkdown(pp, seq).Contains("比較不可"), "different modes are not compared");
            });
        }
    }
}
