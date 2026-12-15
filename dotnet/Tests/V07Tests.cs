using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MiraesChronicle.Core;
using MiraesChronicle.Sim;

namespace MiraesChronicle.Tests
{
    /// <summary>v0.7: MiraesChronicle.Sim の API と Core.Validation のテスト（PROPOSAL_v0.7 §9.1・§9.2）。</summary>
    static partial class Program
    {
        // =====================================================================
        static void RunSimApiTests()
        {
            T("SIM-01 Wilson interval", () =>
            {
                double lo, hi;
                BalanceSim.Wilson(50, 100, out lo, out hi);
                Check(Math.Abs(lo - 0.4038) < 0.0005 && Math.Abs(hi - 0.5962) < 0.0005, "50/100: " + lo + " " + hi);
                BalanceSim.Wilson(0, 10, out lo, out hi); Eq(0.0, lo, "0/10 lo"); Check(Math.Abs(hi - 0.2775) < 0.0005, "0/10 hi " + hi);
                BalanceSim.Wilson(0, 0, out lo, out hi); Eq(0.0, lo, "n0 lo"); Eq(1.0, hi, "n0 hi");
            });
            T("SIM-02 verdict OK / caution / NG", () =>
            {
                Eq(SimVerdict.Ok, BalanceSim.Judge(0.5, 0.45, 0.55, 0.35, 0.65), "inside");
                Eq(SimVerdict.Caution, BalanceSim.Judge(0.67, 0.60, 0.74, 0.35, 0.65), "point out, interval overlaps");
                Eq(SimVerdict.Ng, BalanceSim.Judge(0.75, 0.70, 0.80, 0.35, 0.65), "interval out (high)");
                Eq(SimVerdict.Ng, BalanceSim.Judge(0.20, 0.15, 0.30, 0.35, 0.65), "interval out (low)");
                Eq(SimVerdict.Caution, BalanceSim.Judge(0.5, 0.30, 0.70, 0.35, 0.65), "few games");
                Eq(SimVerdict.Caution, BalanceSim.Judge(0, 0, 1, 0.35, 0.65, 0), "no games");
            });
            T("SIM-03 small run: records, pairs, deck stats, hash", () =>
            {
                var cfg = SimConfig.Presets(3, 500); cfg.Decks.RemoveRange(2, cfg.Decks.Count - 2);
                var r = BalanceSim.Run(cfg);
                Eq(12, r.Records.Count, "2x2x3 records"); Eq(12, r.Games, "games"); Check(r.Passed, "passed");
                Eq(501, r.Records[0].Seed, "first seed = Seed + 1"); Eq(512, r.Records[11].Seed, "last seed");
                Eq(4, r.Pairs.Count, "pairs"); Eq(12, r.Pairs.Sum(p => p.Games), "pair games");
                var d0 = r.Decks[0]; Eq(6, d0.Games, "mirror excluded"); Eq(d0.Games, d0.FirstGames + d0.SecondGames, "first+second");
                Eq(d0.Games, d0.EndReasons.Values.Sum(), "end reasons");
                Eq(6, r.Decks[0].Wins + r.Decks[1].Wins + r.Records.Count(x => x.Deck0 != x.Deck1 && x.Winner < 0), "non-mirror wins add up");
                Eq(16, r.ConditionHash.Length, "hash len"); Check(r.ConditionHash.All(c => "0123456789abcdef".IndexOf(c) >= 0), "hex");
                Eq(r.ConditionHash, BalanceSim.ConditionHash(cfg), "deterministic hash");
                var cfg2 = SimConfig.Presets(3, 501); cfg2.Decks.RemoveRange(2, cfg2.Decks.Count - 2);
                Check(BalanceSim.ConditionHash(cfg2) != r.ConditionHash, "seed changes hash");
                var cfg3 = SimConfig.Presets(3, 500); cfg3.Decks.RemoveRange(2, cfg3.Decks.Count - 2); cfg3.Decks[0].Cards[0] = "squirrel";
                Check(BalanceSim.ConditionHash(cfg3) != r.ConditionHash, "deck changes hash");
                var again = BalanceSim.Run(cfg);
                Eq(SimReport.ToGamesCsv(r.Records), SimReport.ToGamesCsv(again.Records), "same result twice");
                Check(r.Cards.Count > 0 && r.Cards.Values.Sum(c => c.Drawn) > 0 && r.Cards.Values.Sum(c => c.Played) > 0, "card stats");
            });
            T("SIM-04 progress cancel", () =>
            {
                var cfg = SimConfig.Presets(5, 700);
                int calls = 0, totalSeen = 0;
                var r = BalanceSim.Run(cfg, (done, total) => { calls++; totalSeen = total; return done < 3; });
                Check(r.Cancelled, "cancelled"); Eq(3, r.Records.Count, "3 games"); Eq(3, calls, "calls"); Eq(5 * cfg.Decks.Count * cfg.Decks.Count, totalSeen, "total"); Check(!r.Passed, "partial is not pass");
                Check(SimReport.ToMarkdown(r).Contains("中断"), "md says cancelled");
            });
            T("SIM-05 summary csv round trip", () =>
            {
                var cfg = SimConfig.Presets(2, 800);
                var r = BalanceSim.Run(cfg);
                var csv = SimReport.ToCsv(r);
                Check(csv.StartsWith("﻿") && !csv.Contains("\r"), "BOM + LF");
                var b = SimReport.ReadCsv(csv);
                Eq(r.ConditionHash, b.ConditionHash, "hash"); Eq(r.Games, b.Games, "games"); Eq(r.FirstPlayerWins, b.FirstPlayerWins, "first wins"); Eq(r.Config.Seed, b.Config.Seed, "seed");
                Eq(r.Decks.Count, b.Decks.Count, "decks"); Eq(r.Pairs.Count, b.Pairs.Count, "pairs"); Eq(r.Cards.Count, b.Cards.Count, "cards");
                for (int i = 0; i < r.Decks.Count; i++)
                {
                    Eq(r.Decks[i].Name, b.Decks[i].Name, "name"); Eq(r.Decks[i].Wins, b.Decks[i].Wins, "wins"); Eq(r.Decks[i].Verdict, b.Decks[i].Verdict, "verdict");
                    Check(Math.Abs(r.Decks[i].WinRate - b.Decks[i].WinRate) < 1e-6, "rate"); Eq(r.Decks[i].EndReasons.Count, b.Decks[i].EndReasons.Count, "reasons");
                }
                Eq(SimReport.ToCsv(b).Split('\n').Count(l => l.StartsWith("deck,")), csv.Split('\n').Count(l => l.StartsWith("deck,")), "rewrite");
                var q = SimReport.SplitCsvLine("deck,\"a,b\",\"x\"\"y\",z"); Eq(4, q.Count, "quoted"); Eq("a,b", q[1], "comma"); Eq("x\"y", q[2], "quote");
                Eq(0, SimReport.ReadCsv("").Decks.Count, "empty"); Eq(0, SimReport.ReadCsv("garbage\nmeta,Games,abc\n").Games, "garbage tolerated");
            });
            T("SIM-06 markdown compare: same / different condition / cancelled", () =>
            {
                var cfg = SimConfig.Presets(2, 900);
                var r = BalanceSim.Run(cfg);
                var md0 = SimReport.ToMarkdown(r);
                Check(md0.Contains("条件のハッシュ: `" + r.ConditionHash + "`") && md0.Contains(GameVersion.Label) && md0.Contains("| デッキ |"), "md basics");
                Check(!md0.Contains("前回との比較"), "no prev");
                var same = SimReport.ReadCsv(SimReport.ToCsv(r));
                var md1 = SimReport.ToMarkdown(r, same); Check(md1.Contains("前回との差") && md1.Contains("0.0 pt"), "same condition diff");
                var other = BalanceSim.Run(SimConfig.Presets(2, 901));
                var md2 = SimReport.ToMarkdown(r, other); Check(md2.Contains("比較不可（条件が違う）") && !md2.Contains("前回との差"), "different condition");
                same.Cancelled = true; Check(SimReport.ToMarkdown(r, same).Contains("比較不可（中断"), "cancelled prev");
            });
            T("SIM-07 games csv diff", () =>
            {
                string a = "h\nx,1\ny,2\n";
                Eq(0, SimReport.DiffGamesCsv(a, "h\r\nx,1\r\ny,2").Count, "CRLF / no trailing newline");
                var d = SimReport.DiffGamesCsv(a, "h\nx,1\ny,3\n"); Eq(1, d.Count, "one diff"); Check(d[0].StartsWith("3 行目"), d[0]);
                var d2 = SimReport.DiffGamesCsv(a, "h\nx,1\n"); Eq(1, d2.Count, "row count"); Check(d2[0].Contains("行数"), d2[0]);
                var rec = new SimGameRecord { Kind = "sim", Seed = 5, First = -1, Deck0 = "a", Deck1 = "b", Exception = true };
                Eq(SimReport.GamesCsvHeader + "\nsim,5,-1,a,b,EX,-1,Exception\n", SimReport.ToGamesCsv(new[] { rec }), "exception row");
            });
            T("SIM-08 PlayOne / invariants / fingerprint", () =>
            {
                int h1 = 0, h2 = 0;
                var a = SimGame.PlayOne(4242, DeckDefinitions.All[0].Cards, DeckDefinitions.All[1].Cards, 1, ref h1);
                var b = SimGame.PlayOne(4242, DeckDefinitions.All[0].Cards, DeckDefinitions.All[1].Cards, 1, ref h2);
                Check(a.IsOver, "over"); Eq(1, a.FirstPlayer, "first"); Eq(SimGame.Fingerprint(a), SimGame.Fingerprint(b), "deterministic");
                var bb = new B(); for (int i = 0; i < 11; i++) bb.Hand(0, "squirrel");
                SimGame.CheckInvariants(bb.S, 20 + 11);
                var bc = new B(); bool threw = false; try { SimGame.CheckInvariants(bc.S, 21); } catch (Exception ex) { threw = ex.Message.StartsWith("card conservation"); }
                Check(threw, "conservation detected");
                SimGame.CheckInvariants(new B().S, 20);
            });
        }

        // =====================================================================
        const string TestHeader =
            "#! テスト用のヘッダ\n" +
            "テスト / CREDITS\n" +
            "  エンジン: Unity 6.3 LTS（6000.3.29f1）\n" +
            "  M PLUS 1p — SIL Open Font License, Version 1.1（licenses/OFL.txt 参照）\n" +
            "  Icons made by {{AUTHORS}}. Available on https://game-icons.net\n" +
            "  ライセンス: Creative Commons Attribution 3.0 Unported (CC BY 3.0)\n" +
            "  https://creativecommons.org/licenses/by/3.0/\n" +
            "  改変: 色を付けています。\n" +
            "  ※作者は本作を推奨・承認するものではありません。\n" +
            "{{ICONS}}\n" +
            "おわり\n";

        static string TestManifest(Func<string, bool> keep = null)
        {
            var keys = CardDatabase.All.Select(c => c.ArtKey).Distinct().ToList();
            keys.AddRange(ValidationInput.DefaultExtraArt()); // card_back と全属性のアイコン（v0.8 で 7 枚）
            var sb = new System.Text.StringBuilder("key\tauthor\ticon\tsource\n");
            int i = 0;
            foreach (var k in keys)
            {
                if (keep != null && !keep(k)) continue;
                string author = (i++ % 2 == 0) ? "lorc" : "delapouite";
                sb.Append(k).Append('\t').Append(author).Append('\t').Append("icon-" + k).Append('\t').Append("https://game-icons.net/1x1/" + author + "/icon-" + k + ".html").Append('\n');
            }
            return sb.ToString();
        }

        static ValidationInput GoodInput()
        {
            var manifest = TestManifest();
            var credits = CreditsGenerator.Generate(TestHeader, manifest);
            var files = CreditsGenerator.ParseManifest(manifest).Select(r => r.Key + ".png").ToList();
            return new ValidationInput
            {
                CardArtFiles = files, ArtManifest = manifest, CreditsHeader = TestHeader,
                CreditsTxt = credits, CreditsMd = credits, CreditsResources = credits,
                ProjectVersion = "m_EditorVersion: 6000.3.29f1\nm_EditorVersionWithRevision: 6000.3.29f1 (96d2fe17529c)\n",
                GameVersionNumber = "1.2.0", GameVersionLabel = "v1.2",
                Changelog = "# CHANGELOG\n\n説明\n\n## v1.2.0 (v0.7) — 作業中\n- 何か\n\n## v1.1.0 (v0.6)\n- 前\n",
                FontExists = true, Licenses = new List<string> { "OFL.txt", "CC-BY-3.0.txt" },
            };
        }

        static List<ValidationIssue> Errs(List<ValidationIssue> l) { return l.Where(i => i.IsError).ToList(); }
        static string Dump(List<ValidationIssue> l) { return string.Join(" / ", l.Select(i => i.ToString())); }
        static void Only(List<ValidationIssue> l, params string[] codes)
        {
            var e = Errs(l).Select(i => i.Code).Distinct().OrderBy(x => x, StringComparer.Ordinal).ToList();
            var want = codes.Distinct().OrderBy(x => x, StringComparer.Ordinal).ToList();
            Check(e.SequenceEqual(want), "want [" + string.Join(",", want) + "] got: " + Dump(l));
        }

        static void RunValidationTests()
        {
            T("VAL-01 good input has no issues", () =>
            {
                var l = ProjectValidator.Run(GoodInput());
                Eq(0, l.Count, Dump(l)); Check(!ProjectValidator.HasErrors(l), "no errors");
                Check(System.Text.RegularExpressions.Regex.IsMatch(GameVersion.Number, @"^\d+\.\d+\.\d+$"), "GameVersion.Number は x.y.z"); Check(GameVersion.Label.StartsWith("v"), "GameVersion.Label は v で始まる");
            });
            T("VAL-PENDING 未入稿の絵は出典確定までクレジットから除く", () =>
            {
                var i = GoodInput();
                i.ArtManifest = TestManifest(k => k != "ember_priestess");
                i.CreditsTxt = i.CreditsMd = i.CreditsResources = CreditsGenerator.Generate(TestHeader, i.ArtManifest);
                i.ArtManifest += "ember_priestess\tpending\tember_priestess\tpending\n";
                i.CardArtFiles.Remove("ember_priestess.png");
                Only(ProjectValidator.Run(i), ProjectValidator.ArtMissing);
                i.CardArtFiles.Add("ember_priestess.png");
                var issues = ProjectValidator.Run(i);
                Only(issues);
                Check(issues.Any(x => !x.IsError && x.Code == ProjectValidator.ManifestMissing), Dump(issues));
            });
            T("VAL-02 missing art", () =>
            {
                var i = GoodInput(); i.CardArtFiles.Remove("fire_imp.png"); i.CardArtFiles.Remove("card_back.png");
                var l = ProjectValidator.Run(i); Only(l, ProjectValidator.ArtMissing);
                Eq(2, Errs(l).Count, "2 missing"); Check(Errs(l).Any(x => x.Message.Contains("fire_imp.png")), "names file");
                Check(l.Any(x => !x.IsError && x.Code == ProjectValidator.ManifestOrphan), "manifest row without art is a warning");
            });
            T("VAL-03 unused art is a warning", () =>
            {
                var i = GoodInput(); i.CardArtFiles.Add("old_unused.png");
                var l = ProjectValidator.Run(i); Only(l, ProjectValidator.ManifestMissing);
                Check(l.Any(x => !x.IsError && x.Code == ProjectValidator.ArtUnused && x.Message.Contains("old_unused")), "warning");
                i.ArtManifest += "old_unused\tlorc\tx\thttps://game-icons.net/1x1/lorc/x.html\n";
                i.CreditsTxt = i.CreditsMd = i.CreditsResources = CreditsGenerator.Generate(TestHeader, i.ArtManifest);
                var l2 = ProjectValidator.Run(i); Eq(0, Errs(l2).Count, Dump(l2)); Eq(1, l2.Count(x => x.Code == ProjectValidator.ArtUnused), "only warning");
            });
            T("VAL-FRAME 任意枠7種だけを使用済みとする", () =>
            {
                var i = GoodInput();
                foreach (var color in Rules.ColorOrder)
                    i.CardArtFiles.Add("frame_" + Rules.ColorIconKey(color).Substring(5) + ".png");
                i.CardArtFiles.Add("frame_unknown.png");
                var unused = ProjectValidator.Run(i).Where(x => x.Code == ProjectValidator.ArtUnused).ToList();
                Eq(1, unused.Count, "未使用");
                Check(unused[0].Message.Contains("frame_unknown"), "未知の枠は警告");
            });
            T("VAL-04 manifest row missing / format / duplicate", () =>
            {
                var i = GoodInput(); i.ArtManifest = TestManifest(k => k != "squirrel");
                i.CreditsTxt = i.CreditsMd = i.CreditsResources = CreditsGenerator.Generate(TestHeader, i.ArtManifest);
                var l = ProjectValidator.Run(i); Only(l, ProjectValidator.ManifestMissing); Check(Errs(l)[0].Message.Contains("squirrel"), Dump(l));
                var j = GoodInput(); j.ArtManifest += "broken\tonly-two\n";
                Check(Errs(ProjectValidator.Run(j)).Any(x => x.Code == ProjectValidator.ManifestFormat && x.Message.Contains("行目")), "format");
                var k2 = GoodInput(); var firstRow = k2.ArtManifest.Split('\n')[1]; k2.ArtManifest += firstRow + "\n";
                Check(Errs(ProjectValidator.Run(k2)).Any(x => x.Code == ProjectValidator.ManifestDuplicate), "duplicate");
                var n = GoodInput(); n.ArtManifest = null; Check(Errs(ProjectValidator.Run(n)).Any(x => x.Code == ProjectValidator.ManifestMissing && x.Message.Contains("ありません")), "no manifest");
            });
            T("VAL-05 CREDITS copies differ / missing; CRLF is fine", () =>
            {
                var i = GoodInput(); i.CreditsMd = i.CreditsTxt.Replace("おわり", "おわり。");
                var l = ProjectValidator.Run(i); Only(l, ProjectValidator.CreditsMismatch); Check(Errs(l)[0].Message.Contains("CREDITS.md"), Dump(l));
                var j = GoodInput(); j.CreditsResources = null; Only(ProjectValidator.Run(j), ProjectValidator.CreditsMissingFile);
                var k = GoodInput(); k.CreditsMd = "﻿" + k.CreditsTxt.Replace("\n", "\r\n"); Eq(0, ProjectValidator.Run(k).Count, "BOM/CRLF equal");
                var m = GoodInput(); m.CreditsTxt = null; Only(ProjectValidator.Run(m), ProjectValidator.CreditsMissingFile);
            });
            T("VAL-06 CREDITS vs manifest / generator", () =>
            {
                var i = GoodInput();
                var line = CreditsGenerator.IconLine(CreditsGenerator.ParseManifest(i.ArtManifest)[0]);
                i.CreditsTxt = i.CreditsMd = i.CreditsResources = i.CreditsTxt.Replace(line, line.Replace("icon-", "ikon-"));
                var l = ProjectValidator.Run(i); Only(l, ProjectValidator.CreditsManifest, ProjectValidator.CreditsNotGenerated);
                Eq(2, Errs(l).Count(x => x.Code == ProjectValidator.CreditsManifest), "missing + extra line");
                var j = GoodInput(); j.CreditsHeader = null;
                j.CreditsTxt = j.CreditsMd = j.CreditsResources = j.CreditsTxt.Replace("Delapouite, Lorc", "Lorc");
                Only(ProjectValidator.Run(j), ProjectValidator.CreditsAuthors);
            });
            T("VAL-07 engine version", () =>
            {
                foreach (var pv in new[] { "m_EditorVersion: 6000.3.30f1\n", "m_EditorVersion: 6000.3.29f10\n", "m_EditorVersion: 16000.3.29f1\n", "", null })
                {
                    var i = GoodInput(); i.ProjectVersion = pv;
                    var l = ProjectValidator.Run(i); Only(l, ProjectValidator.EngineVersion);
                }
                Eq("6000.3.29f1", ProjectValidator.ProjectEditorVersion("﻿m_EditorVersion: 6000.3.29f1\r\nm_EditorVersionWithRevision: x\r\n"), "CRLF parse");
                var j = GoodInput(); j.CreditsHeader = null; j.CreditsTxt = j.CreditsMd = j.CreditsResources = j.CreditsTxt.Replace("  エンジン: Unity 6.3 LTS（6000.3.29f1）\n", "");
                Only(ProjectValidator.Run(j), ProjectValidator.EngineVersion);
            });
            T("VAL-08 CHANGELOG section", () =>
            {
                var i = GoodInput(); i.Changelog = "# CHANGELOG\n\n## v1.1.0 (v0.6)\n";
                var l = ProjectValidator.Run(i); Only(l, ProjectValidator.ChangelogVersion); Check(Errs(l)[0].Message.Contains("v1.1.0"), Dump(l));
                var j = GoodInput(); j.Changelog = "# CHANGELOG\n本文だけ\n"; Only(ProjectValidator.Run(j), ProjectValidator.ChangelogVersion);
                var k = GoodInput(); k.Changelog = null; Only(ProjectValidator.Run(k), ProjectValidator.ChangelogMissing);
                var m = GoodInput(); m.Changelog = "## v1.2.01\n## v1.2.0\n"; Only(ProjectValidator.Run(m), ProjectValidator.ChangelogVersion);
                Eq("1.2.0", ProjectValidator.LatestChangelogVersion("# t\r\n\r\n## 1.2.0 — x\r\n## v1.1.0\r\n"), "without v / CRLF");
                Eq(null, ProjectValidator.LatestChangelogVersion("### v1.2.0\n"), "h3 is not a section");
            });
            T("VAL-09 GameVersion format", () =>
            {
                var i = GoodInput(); i.GameVersionLabel = "v1.3"; Only(ProjectValidator.Run(i), ProjectValidator.GameVersionFormat);
                var j = GoodInput(); j.GameVersionNumber = "1.2"; j.Changelog = "## v1.2\n";
                Check(Errs(ProjectValidator.Run(j)).Any(x => x.Code == ProjectValidator.GameVersionFormat), "x.y.z");
            });
            T("VAL-10 effect text: enum name / empty / ascii", () =>
            {
                var i = GoodInput(); i.Describe = c => c.Id == "flame_bolt" ? "相手ユニット1体に3ダメージ" : CardText.Describe(c);
                Eq(0, ProjectValidator.Run(i).Count, "custom describe ok");
                i.Describe = c => c.Id == "flame_bolt" ? "EnemyUnitOrPlayerに3Damage" : CardText.Describe(c);
                var l = ProjectValidator.Run(i); Only(l, ProjectValidator.TextEnumName); Eq(2, Errs(l).Count, "2 enum names");
                i.Describe = c => c.Id == "flame_bolt" ? "" : CardText.Describe(c); Only(ProjectValidator.Run(i), ProjectValidator.TextEmpty);
                i.Describe = c => c.Id == "flame_bolt" ? "HPを3回復" : CardText.Describe(c);
                var l2 = ProjectValidator.Run(i); Eq(0, Errs(l2).Count, Dump(l2)); Check(l2.Any(x => x.Code == ProjectValidator.TextAscii), "ascii warning");
                var vanilla = CardDatabase.All.First(c => c.Type == CardType.Unit && c.Effects.Count == 0 && c.Keywords == Keyword.None && !c.IsToken);
                Eq("", vanilla.RulesText, "vanilla text empty"); // 効果の無いユニットは空でよい
                var bad = new CardDefinition { Id = "x_bad", Name = "テスト", Type = CardType.Spell, Cost = 1, ArtKey = "fire_imp" };
                bad.Effects.Add(new EffectSpec(Trigger.OnPlay, (EffectKind)99, 1, TargetRule.None));
                var k = GoodInput(); k.Cards = new List<CardDefinition>(CardDatabase.All) { bad };
                var l3 = ProjectValidator.Run(k); Eq(0, Errs(l3).Count(x => x.Code == ProjectValidator.TextEnumName), "numeric fallback has no letters");
            });
            T("VAL-11 duplicate card id / invalid preset / FailText", () =>
            {
                var i = GoodInput(); i.Cards = new List<CardDefinition>(CardDatabase.All) { CardDatabase.Get("fire_imp") };
                var l = ProjectValidator.Run(i); Only(l, ProjectValidator.CardDuplicate);
                var j = GoodInput();
                var p = new DeckDefinition { Id = "bad_preset", Name = "x", Cards = new List<string>(DeckDefinitions.All[0].Cards) }; p.Cards.RemoveAt(0);
                j.Presets = new List<DeckDefinition> { DeckDefinitions.All[0], p };
                var l2 = ProjectValidator.Run(j); Only(l2, ProjectValidator.PresetInvalid); Check(Errs(l2)[0].Message.Contains("bad_preset"), Dump(l2));
                foreach (FailReason r in Enum.GetValues(typeof(FailReason))) if (r != FailReason.None) Check(Rules.FailText(r) != r.ToString(), "FailText " + r);
            });
            T("VAL-12 licenses / font / CC BY notes", () =>
            {
                var i = GoodInput(); i.Licenses.Remove("OFL.txt"); Only(ProjectValidator.Run(i), ProjectValidator.LicenseOfl);
                var j = GoodInput(); j.Licenses = null; Only(ProjectValidator.Run(j), ProjectValidator.LicenseOfl, ProjectValidator.LicenseCcBy);
                var k = GoodInput(); k.FontExists = false; Only(ProjectValidator.Run(k), ProjectValidator.FontMissing);
                foreach (var cut in new[] { "  ※作者は本作を推奨・承認するものではありません。\n", "  改変: 色を付けています。\n", "  https://creativecommons.org/licenses/by/3.0/\n" })
                {
                    var m = GoodInput(); m.CreditsHeader = null; m.CreditsTxt = m.CreditsMd = m.CreditsResources = m.CreditsTxt.Replace(cut, "");
                    Only(ProjectValidator.Run(m), ProjectValidator.LicenseCcBy);
                }
                var o = GoodInput(); o.CreditsHeader = null; o.CreditsTxt = o.CreditsMd = o.CreditsResources = o.CreditsTxt.Replace("SIL Open Font License", "フォントのライセンス");
                Only(ProjectValidator.Run(o), ProjectValidator.LicenseOfl);
            });
            T("VAL-14 出典URLごとに作者・ライセンスを分離", () =>
            {
                string man = "x\tlorc\tx\thttps://game-icons.net/x\ny\tMuse\ty\thttps://game-icons.net.example/y\nz\tpending\tz\tpending\n";
                string header = "game-icons.net素材 {{AUTHORS}} CC BY 3.0\n{{ICONS}}\nその他の素材 AI生成の仮絵\n{{OTHER}}";
                Eq("game-icons.net素材 Lorc CC BY 3.0\n   - Lorc / x  https://game-icons.net/x\nその他の素材 AI生成の仮絵\n   - Muse / y  https://game-icons.net.example/y",
                    CreditsGenerator.Generate(header, man), "予約除外と節分離");
            });
            T("VAL-13 CreditsGenerator rules", () =>
            {
                var man = "key\tauthor\ticon\tsource\r\nb\tlorc\tsun\thttps://game-icons.net/sun\r\na\tdelapouite\tcog\thttps://game-icons.net/cog\r\nc\tlorc\tdrop\thttps://game-icons.net/drop\r\n";
                var g = CreditsGenerator.Generate("#! comment\nby {{AUTHORS}}.\n{{ICONS}}\nend\n", man);
                Eq("by Delapouite, Lorc.\n   - Lorc / sun  https://game-icons.net/sun\n   - Delapouite / cog  https://game-icons.net/cog\n   - Lorc / drop  https://game-icons.net/drop\nend\n", g, "generated");
                Eq(3, CreditsGenerator.ParseManifest(man).Count, "rows (CRLF)");
                Eq("Lorc", CreditsGenerator.AuthorName("lorc"), "author");
            });
        }

        /// <summary>実際のファイルで検証する（CHANGELOG はあれば。ProjectVersion は uploads → プロジェクト → 既定値の順）。</summary>
        static void RunProjectValidationOnFiles(string root)
        {
            T("VAL-REAL project files", () =>
            {
                Func<string, string> P = rel => Path.Combine(root, rel.Replace('/', Path.DirectorySeparatorChar));
                Func<string, string> R = path => File.Exists(path) ? File.ReadAllText(path) : null;
                string artDir = P("MiraesChronicle/Assets/Resources/CardArt"), licDir = P("docs/licenses");
                string boardDir = P("MiraesChronicle/Assets/Resources/Graphics");
                var input = new ValidationInput
                {
                    CardArtFiles = Directory.Exists(artDir) ? Directory.GetFiles(artDir).Select(Path.GetFileName).ToList() : new List<string>(),
                    BoardFiles = Directory.Exists(boardDir) ? Directory.GetFiles(boardDir, "bg_battle*.png").Select(Path.GetFileName).ToList() : new List<string>(),
                    ArtManifest = R(P("docs/art_manifest.tsv")),
                    CreditsHeader = R(P("docs/credits_header.txt")),
                    CreditsTxt = R(P("docs/CREDITS.txt")),
                    CreditsMd = R(P("docs/CREDITS.md")),
                    CreditsResources = R(P("MiraesChronicle/Assets/Resources/Credits.txt")),
                    FontExists = File.Exists(P("MiraesChronicle/Assets/Resources/Fonts/MPLUS1p-Bold.ttf")),
                    Licenses = Directory.Exists(licDir) ? Directory.GetFiles(licDir).Select(Path.GetFileName).ToList() : new List<string>(),
                };
                string pvSource = "/mnt/user-data/uploads/d/CardGameWork/MiraesChronicle/ProjectSettings/ProjectVersion.txt";
                input.ProjectVersion = R(pvSource);
                if (input.ProjectVersion == null) { pvSource = P("MiraesChronicle/ProjectSettings/ProjectVersion.txt"); input.ProjectVersion = R(pvSource); }
                if (input.ProjectVersion == null) { pvSource = "既定値"; input.ProjectVersion = "m_EditorVersion: 6000.3.29f1\n"; }
                input.Changelog = R(P("docs/CHANGELOG.md"));
                string clNote = input.Changelog != null ? "docs/CHANGELOG.md" : "無し（仮の文字列で検証）";
                if (input.Changelog == null) input.Changelog = "## v" + GameVersion.Number + "\n";
                var l = ProjectValidator.Run(input);
                Console.WriteLine("Project validation (実ファイル): 絵 " + input.CardArtFiles.Count + " 枚、ProjectVersion=" + pvSource + "、CHANGELOG=" + clNote
                    + " → エラー " + l.Count(x => x.IsError) + "、警告 " + l.Count(x => !x.IsError));
                foreach (var x in l) Console.WriteLine("  " + x);
                Check(!ProjectValidator.HasErrors(l), "errors: " + Dump(Errs(l)));
            });
        }
    }
}
