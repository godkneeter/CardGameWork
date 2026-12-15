using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using MiraesChronicle.Core;

namespace MiraesChronicle.Tests
{
    /// <summary>v0.8b（v1.3.1）: settings.txt の解析と書き出し（SettingsCodec。PROPOSAL_v0.8b §5 §2、B R-1）と、絵の一覧の照合（B R-9）。</summary>
    static partial class Program
    {
        static byte[] U8(string s) { return new UTF8Encoding(false).GetBytes(s); }

        static void RunV08bTests()
        {
            T("V8b-01 new file: header, version, player, cpu (LF, no BOM)", () =>
            {
                var d = SettingsCodec.Parse(null);
                Check(!d.Broken && d.CanSave && d.Version == 1, "empty doc");
                d.Set(SettingsCodec.KeyVersion, "1"); d.Set(SettingsCodec.KeyPlayer, "preset:mono_earth"); d.Set(SettingsCodec.KeyCpu, "");
                Eq("# EnergyChargeDuel settings\nversion=1\nsetup.player=preset:mono_earth\nsetup.cpu=\n", SettingsCodec.Encode(d), "encode");
                Eq("# EnergyChargeDuel settings\nversion=1\n", SettingsCodec.Encode(null), "encode null");
            });
            T("V8b-02 round trip", () =>
            {
                string s = "# EnergyChargeDuel settings\nversion=1\nsetup.player=user:3f2a9c0d1e4b4a5f8c7d6e5f4a3b2c1d\nsetup.cpu=mono_dark\n";
                var d = SettingsCodec.ParseBytes(U8(s));
                Eq("user:3f2a9c0d1e4b4a5f8c7d6e5f4a3b2c1d", d.Get(SettingsCodec.KeyPlayer), "player");
                Eq("mono_dark", d.Get(SettingsCodec.KeyCpu), "cpu");
                Eq(s, SettingsCodec.Encode(d), "same text");
            });
            T("V8b-03 BOM and CRLF/CR are read; written without BOM and with LF", () =>
            {
                var bom = new byte[] { 0xEF, 0xBB, 0xBF };
                var d = SettingsCodec.ParseBytes(bom.Concat(U8("version=1\r\nsetup.player=preset:a\rsetup.cpu=b\r\n")).ToArray());
                Check(!d.Broken, "not broken");
                Eq("preset:a", d.Get(SettingsCodec.KeyPlayer), "player"); Eq("b", d.Get(SettingsCodec.KeyCpu), "cpu");
                string enc = SettingsCodec.Encode(d);
                Check(enc.IndexOf('\r') < 0 && enc[0] != '﻿', "LF, no BOM");
                Eq("# EnergyChargeDuel settings\nversion=1\nsetup.player=preset:a\nsetup.cpu=b\n", enc, "encode");
                var d2 = SettingsCodec.Parse("﻿setup.cpu=x\r\n");
                Eq("x", d2.Get(SettingsCodec.KeyCpu), "BOM in string");
            });
            T("V8b-04 invalid UTF-8 and over 64KB are Broken (empty doc)", () =>
            {
                var d = SettingsCodec.ParseBytes(U8("setup.player=preset:a\n").Concat(new byte[] { 0x83, 0x65, 0x0A }).ToArray());
                Check(d.Broken && d.BrokenReason.Contains("UTF-8") && d.Get(SettingsCodec.KeyPlayer) == null, "invalid utf-8");
                Check(d.CanSave, "broken doc can be overwritten");
                var big = U8(new string('#', SettingsCodec.MaxBytes) + "\nsetup.player=preset:a\n");
                var d2 = SettingsCodec.ParseBytes(big);
                Check(d2.Broken && d2.Get(SettingsCodec.KeyPlayer) == null, "over 64KB");
                var edge = U8(new string('#', SettingsCodec.MaxBytes - 20) + "\nsetup.cpu=ok\n");
                Check(edge.Length <= SettingsCodec.MaxBytes && !SettingsCodec.ParseBytes(edge).Broken && SettingsCodec.ParseBytes(edge).Get(SettingsCodec.KeyCpu) == "ok", "just under 64KB is read");
                Check(SettingsCodec.Parse(new string('x', SettingsCodec.MaxBytes + 1)).Broken, "Parse(string) over 64KB");
                var empty = SettingsCodec.ParseBytes(new byte[0]);
                Check(!empty.Broken && empty.Get(SettingsCodec.KeyPlayer) == null, "empty file");
                Check(!SettingsCodec.ParseBytes(null).Broken, "null bytes");
            });
            T("V8b-05 first '=' splits, trims, empty value, value with '='", () =>
            {
                var d = SettingsCodec.Parse("  setup.player  =  preset:a  \nfoo= a=b = c \nsetup.cpu=\n");
                Eq("preset:a", d.Get(SettingsCodec.KeyPlayer), "trim");
                Eq("a=b = c", d.Get("foo"), "value with =");
                Eq("", d.Get(SettingsCodec.KeyCpu), "empty value");
                Check(d.Has(SettingsCodec.KeyCpu) && !d.Has("nope") && d.Get("nope") == null, "has");
            });
            T("V8b-06 key format and lines without '=' are dropped (not written back)", () =>
            {
                Check(SettingsCodec.IsValidKey("setup.player") && SettingsCodec.IsValidKey("A-z_0.9") && !SettingsCodec.IsValidKey("") && !SettingsCodec.IsValidKey(null), "valid");
                Check(!SettingsCodec.IsValidKey("bad key") && !SettingsCodec.IsValidKey("キー") && !SettingsCodec.IsValidKey("a!") && !SettingsCodec.IsValidKey("a=b"), "invalid");
                var d = SettingsCodec.Parse("# c\ngarbage\nbad key=1\n=novalue\nキー=2\nok-key=3\n");
                Eq(4, d.DroppedLines, "dropped");
                Eq("# c\nok-key=3\nversion=1\n", SettingsCodec.Encode(d), "encode");
                bool threw = false; try { d.Set("bad key", "x"); } catch (ArgumentException) { threw = true; }
                Check(threw, "Set rejects bad key");
            });
            T("V8b-07 duplicates: last wins, one line at the first position", () =>
            {
                var d = SettingsCodec.Parse("setup.player=preset:a\nfoo=1\nsetup.player=preset:b\nfoo=2\nsetup.cpu=x\n");
                Eq("preset:b", d.Get(SettingsCodec.KeyPlayer), "player last"); Eq("2", d.Get("foo"), "foo last");
                Eq(2, d.DuplicateLines, "dups");
                Eq("# EnergyChargeDuel settings\nsetup.player=preset:b\nfoo=2\nsetup.cpu=x\nversion=1\n", SettingsCodec.Encode(d), "encode");
            });
            T("V8b-08 unknown keys and comments keep their order; known keys replaced in place", () =>
            {
                string s = "# top\nalpha=1\n\n# mid\nsetup.cpu=old\nzeta.z=last\nversion=1\nsetup.player=preset:old\n";
                var d = SettingsCodec.Parse(s);
                d.Set(SettingsCodec.KeyPlayer, "user:new"); d.Set(SettingsCodec.KeyCpu, "");
                Eq("# top\nalpha=1\n\n# mid\nsetup.cpu=\nzeta.z=last\nversion=1\nsetup.player=user:new\n", SettingsCodec.Encode(d), "encode");
                Check(d.Keys().SequenceEqual(new[] { "alpha", "setup.cpu", "zeta.z", "version", "setup.player" }), string.Join(",", d.Keys()));
            });
            T("V8b-09 missing known keys appended; header added when the first line is not a comment", () =>
            {
                var d = SettingsCodec.Parse("foo=1\n");
                d.Set(SettingsCodec.KeyCpu, "c"); d.Set(SettingsCodec.KeyPlayer, "p"); d.Set("new.key", "n");
                Eq("# EnergyChargeDuel settings\nfoo=1\nversion=1\nsetup.player=p\nsetup.cpu=c\nnew.key=n\n", SettingsCodec.Encode(d), "encode");
                var e = SettingsCodec.Parse("\n# after blank\n");
                Eq("# EnergyChargeDuel settings\n\n# after blank\nversion=1\n", SettingsCodec.Encode(e), "blank first line");
                d.Set("foo", null);
                Check(!SettingsCodec.Encode(d).Contains("foo="), "Set null removes");
                d.Set(SettingsCodec.KeyPlayer, "a\r\nb");
                Check(SettingsCodec.Encode(d).Contains("setup.player=a b\n"), "newline in value becomes space");
            });
            T("V8b-10 version: missing = 1, >= 2 read-only, junk = 1", () =>
            {
                Eq(1, SettingsCodec.Parse("setup.cpu=a\n").Version, "missing");
                var v2 = SettingsCodec.Parse("version=2\nsetup.player=preset:a\nsetup.cpu=b\n");
                Check(v2.Version == 2 && !v2.CanSave && v2.Get(SettingsCodec.KeyPlayer) == "preset:a" && v2.Get(SettingsCodec.KeyCpu) == "b", "v2 read-only, known keys read");
                Check(!SettingsCodec.Parse("version = 10\n").CanSave, "v10");
                foreach (var junk in new[] { "abc", "0", "-1", "", "1.5" }) Check(SettingsCodec.Parse("version=" + junk + "\n").Version == 1, "junk " + junk);
                // 書くときは常に FormatVersion
                var d = SettingsCodec.Parse("version=0\n");
                Eq("# EnergyChargeDuel settings\nversion=1\n", SettingsCodec.Encode(d), "written as 1");
            });
            T("V8b-11 random garbage parses without exceptions", () =>
            {
                var rng = new Random(81);
                for (int i = 0; i < 300; i++)
                {
                    var b = new byte[rng.Next(0, 400)];
                    rng.NextBytes(b);
                    var d = SettingsCodec.ParseBytes(b);
                    string enc = SettingsCodec.Encode(d);
                    var again = SettingsCodec.Parse(enc);
                    Eq(enc, SettingsCodec.Encode(again), "idempotent " + i);
                }
            });

            // B R-9: docs/v08_cards.tsv の icon 列と docs/art_manifest.tsv の author/icon が一致する（v0.8 の 54 行）
            T("V8b-20 v08_cards.tsv icon = art_manifest.tsv author/icon", () =>
            {
                string tsv = System.IO.Path.Combine(ProjectRoot, "docs", "v08_cards.tsv");
                string man = System.IO.Path.Combine(ProjectRoot, "docs", "art_manifest.tsv");
                Check(System.IO.File.Exists(tsv) && System.IO.File.Exists(man), "files exist: " + tsv + " / " + man);
                var manifest = new Dictionary<string, string>();
                var mlines = System.IO.File.ReadAllLines(man);
                var mh = mlines[0].Split('\t').ToList();
                int ik = mh.IndexOf("key"), ia = mh.IndexOf("author"), ii = mh.IndexOf("icon");
                Check(ik >= 0 && ia >= 0 && ii >= 0, "manifest header");
                foreach (var l in mlines.Skip(1).Where(x => x.Trim().Length > 0)) { var f = l.Split('\t'); manifest[f[ik]] = f[ia] + "/" + f[ii]; }
                var tlines = System.IO.File.ReadAllLines(tsv);
                var th = tlines[0].Split('\t').ToList();
                int tId = th.IndexOf("id"), tIcon = th.IndexOf("icon");
                Check(tId >= 0 && tIcon >= 0, "tsv header");
                int n = 0;
                foreach (var l in tlines.Skip(1).Where(x => x.Trim().Length > 0))
                {
                    var f = l.Split('\t');
                    Check(manifest.ContainsKey(f[tId]), "manifest has " + f[tId]);
                    Eq(manifest[f[tId]], f[tIcon], "icon " + f[tId]);
                    n++;
                }
                Eq(54, n, "rows checked");
                // v0.8b で差し替えた 3 枚
                Eq("lorc/spectre", manifest["night_whisper"], "night_whisper"); Eq("lorc/smoking-orb", manifest["miasma"], "miasma"); Eq("lorc/evil-book", manifest["dark_pact"], "dark_pact");
            });
        }
    }
}
