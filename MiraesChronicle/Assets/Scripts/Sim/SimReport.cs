using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using MiraesChronicle.Core;

namespace MiraesChronicle.Sim
{
    /// <summary>SimResult の出力（Markdown・CSV）と、前回の CSV の読み込み。数値はすべて InvariantCulture。</summary>
    public static class SimReport
    {
        public const string GamesCsvHeader = "kind,seed,first,deck0,deck1,winner,turns,reason";
        const string Bom = "﻿";
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        static string F1(double v) { return v.ToString("F1", Inv); }
        static string Pct(double rate) { return (100.0 * rate).ToString("F1", Inv) + "%"; }
        static string I(long v) { return v.ToString(Inv); }

        // ------------------------------------------------------------ Markdown
        /// <summary>結果の Markdown。prev を渡すと前回との差を出す（条件のハッシュが違えば「比較不可（条件が違う）」）。</summary>
        public static string ToMarkdown(SimResult r, SimResult prev = null)
        {
            var sb = new StringBuilder();
            sb.Append("# バランスシミュレーション\n\n");
            if (r.Cancelled) sb.Append("**中断しました。途中までの結果です（前回との比較には使いません）。**\n\n");
            sb.Append("## 条件\n");
            sb.Append("- ゲームの版: ").Append(GameVersion.Label).Append(" (").Append(GameVersion.Number).Append(")\n");
            sb.Append("- 試合数: 1 組 ").Append(I(r.Config.GamesPerPair)).Append(" 戦 × ").Append(I(r.Config.Decks.Count * r.Config.Decks.Count)).Append(" 組（先後は seed で決まる）\n");
            sb.Append("- seed: ").Append(SeedText(r.Config)).Append("\n");
            sb.Append("- デッキ: ");
            for (int i = 0; i < r.Config.Decks.Count; i++) { if (i > 0) sb.Append("、"); sb.Append(r.Config.Decks[i].Name).Append(" (").Append(r.Config.Decks[i].Id).Append(")"); }
            sb.Append("\n");
            sb.Append("- 条件のハッシュ: `").Append(r.ConditionHash).Append("`\n");
            sb.Append("- 実行時間: ").Append(F1(r.Seconds)).Append(" 秒\n\n");

            sb.Append("## 全体\n");
            sb.Append("- 試合: ").Append(I(r.Games)).Append("　例外: ").Append(I(r.Exceptions)).Append("　ターン上限: ").Append(I(r.TurnLimitHits))
              .Append("　行動上限: ").Append(I(r.ActionLimitHits)).Append("　未終了: ").Append(I(r.NotOver)).Append("\n");
            sb.Append("- 引き分け: ").Append(I(r.Draws)).Append("　山札切れ: ").Append(I(r.DeckOuts)).Append("　平均手番: ").Append(F1(r.AvgTurns)).Append("\n");
            sb.Append("- 先攻勝率: ").Append(Pct(r.FirstPlayerWinRate)).Append("（95% 区間 ").Append(Pct(r.FirstLo95)).Append("〜").Append(Pct(r.FirstHi95))
              .Append("、目標 ").Append(Pct(BalanceSim.FirstBandLo)).Append("〜").Append(Pct(BalanceSim.FirstBandHi)).Append("）判定: ").Append(r.FirstVerdict).Append("\n");
            sb.Append("- 合否: ").Append(r.Passed ? "合格" : "不合格").Append("\n\n");

            string compare = null;
            bool canCompare = false;
            if (prev != null)
            {
                if (prev.Cancelled || r.Cancelled) compare = "比較不可（中断した結果）";
                else if (prev.ConditionHash != r.ConditionHash) compare = "比較不可（条件が違う）";
                else { canCompare = true; compare = "条件が同じ（ハッシュ一致）"; }
                sb.Append("前回との比較: ").Append(compare).Append("\n\n");
            }

            sb.Append("## デッキ（同じデッキ同士の試合を除く。目標帯 ").Append(Pct(BalanceSim.BandLo)).Append("〜").Append(Pct(BalanceSim.BandHi)).Append("）\n\n");
            sb.Append("| デッキ | 試合 | 勝率 | 95% 区間 | 判定 | 先攻勝率 | 後攻勝率 | 平均手番 | 終了理由 |");
            if (canCompare) sb.Append(" 前回との差 |");
            sb.Append("\n|---|---:|---:|---|---|---:|---:|---:|---|");
            if (canCompare) sb.Append("---:|");
            sb.Append("\n");
            foreach (var d in r.Decks)
            {
                sb.Append("| ").Append(d.Name).Append(" | ").Append(I(d.Games)).Append(" | ").Append(Pct(d.WinRate)).Append(" | ").Append(Pct(d.Lo95)).Append("〜").Append(Pct(d.Hi95))
                  .Append(" | ").Append(d.Verdict).Append(" | ").Append(Pct(d.FirstWinRate)).Append(" | ").Append(Pct(d.SecondWinRate)).Append(" | ").Append(F1(d.AvgTurns))
                  .Append(" | ").Append(ReasonsText(d.EndReasons)).Append(" |");
                if (canCompare)
                {
                    var pd = prev.Deck(d.Id);
                    sb.Append(" ").Append(pd == null ? "-" : ((100.0 * (d.WinRate - pd.WinRate)).ToString("+0.0;-0.0;0.0", Inv) + " pt")).Append(" |");
                }
                sb.Append("\n");
            }
            sb.Append("\n## 対戦表（行のデッキが P0、列のデッキが P1。P0 の勝率）\n\n|  |");
            foreach (var d in r.Config.Decks) sb.Append(" ").Append(d.Id).Append(" |");
            sb.Append("\n|---|");
            foreach (var d in r.Config.Decks) sb.Append("---:|");
            sb.Append("\n");
            foreach (var a in r.Config.Decks)
            {
                sb.Append("| ").Append(a.Id).Append(" |");
                foreach (var b in r.Config.Decks)
                {
                    var p = r.Pair(a.Id, b.Id);
                    sb.Append(" ").Append(p == null || p.Games == 0 ? "-" : Pct(p.AWinRate)).Append(" |");
                }
                sb.Append("\n");
            }
            if (r.ExceptionMessages.Count > 0)
            {
                sb.Append("\n## 例外（最初の ").Append(I(r.ExceptionMessages.Count)).Append(" 件）\n\n");
                foreach (var m in r.ExceptionMessages) sb.Append("```\n").Append(m).Append("\n```\n");
            }
            return sb.ToString();
        }

        /// <summary>Markdown の seed の行（方式で出し分ける）。</summary>
        public static string SeedText(SimConfig c)
        {
            if (c.SeedMode == SeedMode.PerPair)
                return I(c.Seed) + "（方式: 組ごと。各組の最初の試合は PairSeed(seed, P0, P1)、以降 +1。" + BalanceSim.PairSeedAlgorithm + "）";
            return I(c.Seed) + "（最初の試合は " + I(c.Seed + 1) + "）";
        }

        static string ReasonsText(Dictionary<string, int> reasons)
        {
            var keys = new List<string>(reasons.Keys);
            keys.Sort(string.CompareOrdinal);
            var parts = new List<string>();
            foreach (var k in keys) parts.Add(ReasonName(k) + " " + I(reasons[k]));
            return string.Join("、", parts);
        }

        /// <summary>終了理由の日本語名。</summary>
        public static string ReasonName(string reason)
        {
            switch (reason)
            {
                case "LifeZero": return "ライフ0";
                case "DeckOut": return "山札切れ";
                case "Draw": return "引き分け";
                case "TurnLimit": return "ターン上限";
                case "Concede": return "投了";
                case "None": return "未終了";
                default: return reason;
            }
        }

        // ------------------------------------------------------------ 集計の CSV
        /// <summary>
        /// 集計の CSV（UTF-8 の BOM を先頭に付ける。改行は LF）。1 列目が行の種類（meta / deck / pair / card）。ReadCsv で読み戻せる。
        /// </summary>
        public static string ToCsv(SimResult r)
        {
            var sb = new StringBuilder();
            sb.Append(Bom);
            Line(sb, "meta", "key", "value");
            Line(sb, "meta", "Format", "1");
            Line(sb, "meta", "GameVersion", GameVersion.Number);
            Line(sb, "meta", "ConditionHash", r.ConditionHash);
            Line(sb, "meta", "GamesPerPair", I(r.Config.GamesPerPair));
            Line(sb, "meta", "Seed", I(r.Config.Seed));
            // Sequential のときは行を足さない（v0.7b より前と同じ中身。無ければ Sequential として読む）
            if (r.Config.SeedMode == SeedMode.PerPair) Line(sb, "meta", "SeedMode", "PerPair");
            Line(sb, "meta", "Games", I(r.Games));
            Line(sb, "meta", "Exceptions", I(r.Exceptions));
            Line(sb, "meta", "TurnLimitHits", I(r.TurnLimitHits));
            Line(sb, "meta", "ActionLimitHits", I(r.ActionLimitHits));
            Line(sb, "meta", "NotOver", I(r.NotOver));
            Line(sb, "meta", "DeckOuts", I(r.DeckOuts));
            Line(sb, "meta", "Draws", I(r.Draws));
            Line(sb, "meta", "Decided", I(r.Decided));
            Line(sb, "meta", "FirstPlayerWins", I(r.FirstPlayerWins));
            Line(sb, "meta", "TurnSum", I(r.TurnSum));
            Line(sb, "meta", "Cancelled", r.Cancelled ? "1" : "0");
            Line(sb, "meta", "Seconds", r.Seconds.ToString("F3", Inv));
            Line(sb, "deck", "id", "name", "games", "wins", "winrate", "lo95", "hi95", "avgturns", "firstgames", "secondgames", "firstwinrate", "secondwinrate", "verdict", "endreasons");
            foreach (var d in r.Decks)
            {
                var keys = new List<string>(d.EndReasons.Keys); keys.Sort(string.CompareOrdinal);
                var er = new List<string>(); foreach (var k in keys) er.Add(k + ":" + I(d.EndReasons[k]));
                Line(sb, "deck", d.Id, d.Name, I(d.Games), I(d.Wins), R(d.WinRate), R(d.Lo95), R(d.Hi95), R(d.AvgTurns), I(d.FirstGames), I(d.SecondGames),
                    R(d.FirstWinRate), R(d.SecondWinRate), d.Verdict, string.Join(";", er));
            }
            Line(sb, "pair", "a", "b", "games", "awins", "draws", "avgturns");
            foreach (var p in r.Pairs) Line(sb, "pair", p.A, p.B, I(p.Games), I(p.AWins), I(p.Draws), R(p.AvgTurns));
            Line(sb, "card", "id", "drawn", "played", "charged");
            var ids = new List<string>(r.Cards.Keys); ids.Sort(string.CompareOrdinal);
            foreach (var id in ids) { var c = r.Cards[id]; Line(sb, "card", id, I(c.Drawn), I(c.Played), I(c.Charged)); }
            return sb.ToString();
        }

        static string R(double v) { return v.ToString("F6", Inv); }

        static void Line(StringBuilder sb, params string[] fields)
        {
            for (int i = 0; i < fields.Length; i++) { if (i > 0) sb.Append(','); sb.Append(Quote(fields[i])); }
            sb.Append('\n');
        }

        static string Quote(string s)
        {
            if (s == null) return "";
            if (s.IndexOfAny(new[] { ',', '"', '\n', '\r' }) < 0) return s;
            return "\"" + s.Replace("\"", "\"\"") + "\"";
        }

        /// <summary>CSV の 1 行を分割する（ダブルクォートに対応。行をまたぐ値は扱わない）。</summary>
        public static List<string> SplitCsvLine(string line)
        {
            var l = new List<string>(); var cur = new StringBuilder(); bool q = false;
            for (int i = 0; i < line.Length; i++)
            {
                char ch = line[i];
                if (q)
                {
                    if (ch == '"') { if (i + 1 < line.Length && line[i + 1] == '"') { cur.Append('"'); i++; } else q = false; }
                    else cur.Append(ch);
                }
                else if (ch == '"') q = true;
                else if (ch == ',') { l.Add(cur.ToString()); cur.Length = 0; }
                else cur.Append(ch);
            }
            l.Add(cur.ToString());
            return l;
        }

        /// <summary>ToCsv の出力を読み戻す（前回との比較用）。読めない行は飛ばす。デッキのカードは復元しない。</summary>
        public static SimResult ReadCsv(string text)
        {
            var r = new SimResult { Config = new SimConfig() };
            if (string.IsNullOrEmpty(text)) return r;
            if (text.StartsWith(Bom, StringComparison.Ordinal)) text = text.Substring(1);
            foreach (var raw in text.Split('\n'))
            {
                var line = raw.TrimEnd('\r');
                if (line.Length == 0) continue;
                var f = SplitCsvLine(line);
                try
                {
                    switch (f[0])
                    {
                        case "meta":
                            if (f.Count < 3 || f[1] == "key") break;
                            ReadMeta(r, f[1], f[2]);
                            break;
                        case "deck":
                            if (f.Count < 15 || f[1] == "id") break;
                            var d = new DeckStat
                            {
                                Id = f[1], Name = f[2], Games = PI(f[3]), Wins = PI(f[4]), WinRate = PD(f[5]), Lo95 = PD(f[6]), Hi95 = PD(f[7]), AvgTurns = PD(f[8]),
                                FirstGames = PI(f[9]), SecondGames = PI(f[10]), FirstWinRate = PD(f[11]), SecondWinRate = PD(f[12]), Verdict = f[13]
                            };
                            foreach (var kv in f[14].Split(';'))
                            {
                                int c = kv.LastIndexOf(':');
                                if (c > 0) d.EndReasons[kv.Substring(0, c)] = PI(kv.Substring(c + 1));
                            }
                            r.Decks.Add(d);
                            r.Config.Decks.Add(new SimDeck { Id = d.Id, Name = d.Name });
                            break;
                        case "pair":
                            if (f.Count < 7 || f[1] == "a") break;
                            r.Pairs.Add(new PairStat { A = f[1], B = f[2], Games = PI(f[3]), AWins = PI(f[4]), Draws = PI(f[5]), AvgTurns = PD(f[6]) });
                            break;
                        case "card":
                            if (f.Count < 5 || f[1] == "id") break;
                            r.Cards[f[1]] = new CardStat { Drawn = PI(f[2]), Played = PI(f[3]), Charged = PI(f[4]) };
                            break;
                    }
                }
                catch (FormatException) { }
                catch (OverflowException) { }
            }
            r.FirstPlayerWinRate = r.Decided > 0 ? (double)r.FirstPlayerWins / r.Decided : 0;
            BalanceSim.Wilson(r.FirstPlayerWins, r.Decided, out r.FirstLo95, out r.FirstHi95);
            r.FirstVerdict = BalanceSim.Judge(r.FirstPlayerWinRate, r.FirstLo95, r.FirstHi95, BalanceSim.FirstBandLo, BalanceSim.FirstBandHi, r.Decided);
            return r;
        }

        static void ReadMeta(SimResult r, string key, string v)
        {
            switch (key)
            {
                case "ConditionHash": r.ConditionHash = v; break;
                case "GamesPerPair": r.Config.GamesPerPair = PI(v); break;
                case "Seed": r.Config.Seed = PI(v); break;
                // v0.7b より前の CSV にはこの行が無い → Sequential のまま。
                case "SeedMode": r.Config.SeedMode = v == "PerPair" ? SeedMode.PerPair : SeedMode.Sequential; break;
                case "Games": r.Games = PI(v); break;
                case "Exceptions": r.Exceptions = PI(v); break;
                case "TurnLimitHits": r.TurnLimitHits = PI(v); break;
                case "ActionLimitHits": r.ActionLimitHits = PI(v); break;
                case "NotOver": r.NotOver = PI(v); break;
                case "DeckOuts": r.DeckOuts = PI(v); break;
                case "Draws": r.Draws = PI(v); break;
                case "Decided": r.Decided = PI(v); break;
                case "FirstPlayerWins": r.FirstPlayerWins = PI(v); break;
                case "TurnSum": r.TurnSum = long.Parse(v, Inv); break;
                case "Cancelled": r.Cancelled = v == "1"; break;
                case "Seconds": r.Seconds = PD(v); break;
            }
        }

        static int PI(string s) { return int.Parse(s, NumberStyles.Integer, Inv); }
        static double PD(string s) { return double.Parse(s, NumberStyles.Float, Inv); }

        // ------------------------------------------------------------ 試合ごとの CSV（baseline）
        /// <summary>試合ごとの CSV（baseline_v06.csv と同じ形式。BOM なし、改行は LF）。例外の行は winner=EX, turns=-1, reason=Exception。</summary>
        public static string ToGamesCsv(IEnumerable<SimGameRecord> records)
        {
            var sb = new StringBuilder();
            sb.Append(GamesCsvHeader).Append('\n');
            AppendGames(sb, records);
            return sb.ToString();
        }

        /// <summary>見出しなしで試合の行を足す。</summary>
        public static void AppendGames(StringBuilder sb, IEnumerable<SimGameRecord> records)
        {
            foreach (var g in records)
            {
                sb.Append(g.Kind).Append(',').Append(I(g.Seed)).Append(',').Append(I(g.First)).Append(',').Append(g.Deck0).Append(',').Append(g.Deck1).Append(',');
                if (g.Exception) sb.Append("EX,-1,Exception");
                else sb.Append(I(g.Winner)).Append(',').Append(I(g.Turns)).Append(',').Append(g.Reason.ToString());
                sb.Append('\n');
            }
        }

        /// <summary>試合ごとの CSV を 2 つ比べ、違う行を返す（最大 max 件。行数の違いも 1 件として返す）。改行コードと末尾の空行は無視する。</summary>
        public static List<string> DiffGamesCsv(string expected, string actual, int max = 10)
        {
            var a = SplitLines(expected); var b = SplitLines(actual);
            var diffs = new List<string>();
            int n = Math.Min(a.Count, b.Count);
            for (int i = 0; i < n && diffs.Count < max; i++)
                if (a[i] != b[i]) diffs.Add((i + 1).ToString(Inv) + " 行目: 期待 \"" + a[i] + "\" / 実際 \"" + b[i] + "\"");
            if (a.Count != b.Count && diffs.Count < max) diffs.Add("行数が違う: 期待 " + I(a.Count) + " / 実際 " + I(b.Count));
            return diffs;
        }

        static List<string> SplitLines(string s)
        {
            var l = new List<string>();
            if (string.IsNullOrEmpty(s)) return l;
            if (s.StartsWith(Bom, StringComparison.Ordinal)) s = s.Substring(1);
            foreach (var x in s.Replace("\r\n", "\n").Split('\n')) l.Add(x);
            while (l.Count > 0 && l[l.Count - 1].Length == 0) l.RemoveAt(l.Count - 1);
            return l;
        }
    }
}
