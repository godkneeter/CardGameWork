using System;
using System.Collections.Generic;
using System.Linq;
using MiraesChronicle.Core;
using MiraesChronicle.Sim;

namespace MiraesChronicle.Tests
{
    /// <summary>
    /// PROPOSAL_v0.8 §9.4 の合否を、16 種の総当たり（BalanceSim）の結果から自動で判定する。
    /// FAIL（合否に入る）:
    ///   (a) CardDatabase の全通常カードが、どれかのプリセットに入っていて、総当たりで 1 回以上使われている（プレイ＋チャージ）。
    ///   (b) 各デッキの総合勝率（ミラーを除く）が §9.4 の帯 35〜65% に入る。
    ///   (c) 先攻40〜60%（2026-12-17 裁定）、単色47〜53%、ペア45〜55%（MC-20261215-07B）。
    ///   (d) 例外 0・上限到達 0（SimResult.Passed）。
    /// 注意（合否に入れない。§9.4 は 3 件以内が目安）:
    ///   - 1 組（先後を合わせた相性）で 80% を超える。
    ///   - 土を含むデッキどうしの平均手番が、全体の平均手番の 1.25 倍を超える。
    /// 参考（合否に入れない）: 依頼の目標帯 40〜60% から外れるデッキ。
    /// </summary>
    static partial class Program
    {
        const double C94BandLo = BalanceSim.BandLo, C94BandHi = BalanceSim.BandHi;           // §9.4: 35〜65%
        const double C94FirstLo = BalanceSim.FirstBandLo, C94FirstHi = BalanceSim.FirstBandHi;
        const double C94TargetLo = 0.40, C94TargetHi = 0.60;                                  // 依頼の目標帯（参考）
        const double C94PairCaution = 0.80;
        const double C94EarthTurnsRatio = 1.25;
        const int C94MaxCautions = 3;

        /// <summary>結果。Fails が空なら PASS。</summary>
        sealed class Criteria94Result
        {
            public List<string> Fails = new List<string>();
            public List<string> Cautions = new List<string>();
            public List<string> Notes = new List<string>();
            public bool Pass { get { return Fails.Count == 0; } }
            public int UnusedCards;
            public string MaxPair;
            public double MaxPairRate;
        }

        static double Pct(double x) { return 100.0 * x; }

        /// <summary>
        /// §9.4 の判定。fullPresets = false（--decks で一部だけ回したとき）は、(a) のカードの使用数を判定しない。
        /// </summary>
        static Criteria94Result EvaluateCriteria94(SimResult r, IList<DeckDefinition> presets, bool fullPresets)
        {
            var res = new Criteria94Result();
            if (!r.Passed) res.Fails.Add("例外・上限到達・未終了・中断がある（exceptions=" + r.Exceptions + " turnLimit=" + r.TurnLimitHits + " actionLimit=" + r.ActionLimitHits + " notOver=" + r.NotOver + "）");

            // (a) カードの使用数
            if (fullPresets)
            {
                var inPreset = new HashSet<string>(presets.SelectMany(d => d.Cards));
                foreach (var d in CardDatabase.All)
                {
                    if (!d.IsDeckCard) continue;
                    CardStat c; r.Cards.TryGetValue(d.Id, out c);
                    int used = c != null ? c.Played + c.Charged : 0;
                    if (!inPreset.Contains(d.Id)) { res.Fails.Add("どのプリセットにも入っていない: " + d.Id); res.UnusedCards++; }
                    else if (used == 0) { res.Fails.Add("総当たりでの使用数 0（プレイ＋チャージ）: " + d.Id); res.UnusedCards++; }
                    else if (c.Played == 0) res.Notes.Add("チャージだけで、プレイ 0: " + d.Id);
                }
            }
            else res.Notes.Add("一部のデッキだけで回したので、カードの使用数は判定しない");

            // (b) 総合勝率、(参考) 目標帯
            foreach (var d in r.Decks)
            {
                if (d.Id.StartsWith("mono_", StringComparison.Ordinal) && (d.WinRate < 0.47 || d.WinRate > 0.53))
                    res.Fails.Add("単色47〜53%の外: " + d.Id + " " + Pct(d.WinRate).ToString("F2") + "%");
                else if (d.WinRate < C94BandLo || d.WinRate > C94BandHi)
                    res.Fails.Add("総合勝率が " + Pct(C94BandLo).ToString("F0") + "〜" + Pct(C94BandHi).ToString("F0") + "% の外: " + d.Id + " " + Pct(d.WinRate).ToString("F1") + "%");
                else if (d.WinRate < C94TargetLo || d.WinRate > C94TargetHi)
                    res.Notes.Add("依頼の目標帯 " + Pct(C94TargetLo).ToString("F0") + "〜" + Pct(C94TargetHi).ToString("F0") + "% の外（§9.4 の帯の中なので FAIL にはしない）: " + d.Id + " " + Pct(d.WinRate).ToString("F1") + "%");
            }

            // (c) 全体の先攻勝率
            if (r.Decided > 0 && (r.FirstPlayerWinRate < C94FirstLo || r.FirstPlayerWinRate > C94FirstHi))
                res.Fails.Add("全体の先攻勝率が " + Pct(C94FirstLo).ToString("F0") + "〜" + Pct(C94FirstHi).ToString("F0") + "% の外: " + Pct(r.FirstPlayerWinRate).ToString("F1") + "%");

            // 注意: 1 組の相性（先後を合わせる。行のデッキが P0 の試合と P1 の試合の両方）
            var decks = r.Config.Decks;
            res.MaxPairRate = 0.5;
            for (int i = 0; i < decks.Count; i++)
                for (int j = i + 1; j < decks.Count; j++)
                {
                    var ab = r.Pair(decks[i].Id, decks[j].Id); var ba = r.Pair(decks[j].Id, decks[i].Id);
                    if (ab == null || ba == null) continue;
                    int games = ab.Games + ba.Games;
                    if (games == 0) continue;
                    int winsI = ab.AWins + (ba.Games - ba.AWins - ba.Draws);
                    double rate = (double)winsI / games;
                    if (rate < 0.45 || rate > 0.55)
                        res.Fails.Add("ペア45〜55%の外: " + decks[i].Id + " / " + decks[j].Id + " " + Pct(rate).ToString("F2") + "%");
                    double strong = Math.Max(rate, 1 - rate);
                    string winner = rate >= 0.5 ? decks[i].Id : decks[j].Id, loser = rate >= 0.5 ? decks[j].Id : decks[i].Id;
                    if (strong > Math.Max(res.MaxPairRate, 1 - res.MaxPairRate) || res.MaxPair == null)
                    { res.MaxPairRate = strong; res.MaxPair = winner + " 対 " + loser; }
                    if (strong > C94PairCaution) res.Cautions.Add("1 組で " + Pct(C94PairCaution).ToString("F0") + "% を超える相性: " + winner + " 対 " + loser + " " + Pct(strong).ToString("F1") + "%（先後合計 " + games + " 戦）");
                }

            // 注意: 土を含むデッキどうしの平均手番
            var earth = presets.Where(d => d.Colors.Contains(CardColor.Earth)).Select(d => d.Id).Where(id => decks.Any(x => x.Id == id)).ToList();
            if (earth.Count > 0 && r.Games > 0)
            {
                long turns = 0; int g = 0;
                foreach (var p in r.Pairs) if (earth.Contains(p.A) && earth.Contains(p.B)) { turns += (long)Math.Round(p.AvgTurns * p.Games); g += p.Games; }
                if (g > 0)
                {
                    double avg = (double)turns / g;
                    string line = "土を含むデッキどうし（" + string.Join("・", earth) + "）の平均手番 " + avg.ToString("F1") + "（全体 " + r.AvgTurns.ToString("F1") + "、注意の線は " + C94EarthTurnsRatio.ToString("F2") + " 倍）";
                    if (avg > r.AvgTurns * C94EarthTurnsRatio) res.Cautions.Add(line); else res.Notes.Add(line);
                }
            }
            if (res.Cautions.Count > C94MaxCautions) res.Notes.Add("注意が " + res.Cautions.Count + " 件（§9.4 の目安 " + C94MaxCautions + " 件以内を超えた。合否には入れない）");
            return res;
        }

        /// <summary>§9.4 の判定を出力する。FAIL なら 1 を返す。行頭の "CRITERIA94 PASS/FAIL" を check_all が見る。</summary>
        static int PrintCriteria94(SimResult r, IList<DeckDefinition> presets, bool fullPresets)
        {
            var c = EvaluateCriteria94(r, presets, fullPresets);
            Console.WriteLine();
            Console.WriteLine("===== PROPOSAL_v0.8 §9.4 の合否（1 組 " + r.Config.GamesPerPair + " 戦） =====");
            Console.WriteLine("  デッキの総合勝率: " + string.Join(" ", r.Decks.Select(d => d.Id + "=" + Pct(d.WinRate).ToString("F1") + "%")));
            Console.WriteLine("  最低 " + Pct(r.Decks.Min(d => d.WinRate)).ToString("F1") + "%、最高 " + Pct(r.Decks.Max(d => d.WinRate)).ToString("F1") + "%（帯 " + Pct(C94BandLo).ToString("F0") + "〜" + Pct(C94BandHi).ToString("F0") + "%、依頼の目標帯 " + Pct(C94TargetLo).ToString("F0") + "〜" + Pct(C94TargetHi).ToString("F0") + "%）");
            Console.WriteLine("  全体の先攻勝率 " + Pct(r.FirstPlayerWinRate).ToString("F1") + "%（帯 " + Pct(C94FirstLo).ToString("F0") + "〜" + Pct(C94FirstHi).ToString("F0") + "%）");
            Console.WriteLine("  最大の相性（先後合計）: " + (c.MaxPair ?? "-") + " " + Pct(c.MaxPairRate).ToString("F1") + "%");
            Console.WriteLine("  使用数 0・プリセット外のカード: " + (fullPresets ? c.UnusedCards + " 種" : "判定しない"));
            foreach (var x in c.Fails) Console.WriteLine("  CRITERIA94 FAIL " + x);
            foreach (var x in c.Cautions) Console.WriteLine("  CRITERIA94 注意 " + x);
            foreach (var x in c.Notes) Console.WriteLine("  CRITERIA94 参考 " + x);
            Console.WriteLine((c.Pass ? "CRITERIA94 PASS" : "CRITERIA94 FAIL") + "（FAIL " + c.Fails.Count + " 件、注意 " + c.Cautions.Count + " 件）");
            return c.Pass ? 0 : 1;
        }
    }
}
