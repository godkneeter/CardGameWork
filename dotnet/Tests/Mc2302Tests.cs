using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using MiraesChronicle.AI;
using MiraesChronicle.Core;
using MiraesChronicle.Core.Interaction;
using MiraesChronicle.Sim;

namespace MiraesChronicle.Tests
{
    /// <summary>MC-20261223-02: CPU の強さの段階（測定の入口と単体テスト）。</summary>
    static partial class Program
    {
        static CpuLevel? ParseLevel(string s)
        {
            switch (s)
            {
                case "weak": return CpuLevel.Weak;
                case "normal": return CpuLevel.Normal;
                case "strong": return CpuLevel.Strong;
                case "current": return null; // 段階を入れる前の CPU
                default: throw new ArgumentException("weak / normal / strong / current のどれかを指定してください: " + s);
            }
        }

        /// <summary>16 プリセットの全組（同じデッキどうしを含む 136 組）× seed × 4 戦。組ごとに独立なので並列に回す（結果は順序に依らない）。</summary>
        static int RunLevels(string[] args)
        {
            var a = ParseLevel(args[1]); var b = ParseLevel(args[2]);
            int seeds = args.Length > 3 ? int.Parse(args[3]) : 1, seed0 = args.Length > 4 ? int.Parse(args[4]) : 20261223;
            var decks = DeckDefinitions.All;
            var jobs = new List<int[]>();
            for (int i = 0; i < decks.Count; i++) for (int j = i; j < decks.Count; j++) for (int k = 0; k < seeds; k++) jobs.Add(new[] { i, j, seed0 + jobs.Count });
            var total = new LevelMatchResult();
            var sw = Stopwatch.StartNew();
            Parallel.ForEach(jobs, new ParallelOptions { MaxDegreeOfParallelism = Environment.ProcessorCount }, job =>
            {
                var r = LevelMatch.PlayBlock(a, b, decks[job[0]].Cards, decks[job[1]].Cards, job[2]);
                lock (total) total.Add(r);
            });
            double p = total.AWinRate, ci = 1.96 * Math.Sqrt(p * (1 - p) / Math.Max(1, total.Decided));
            Console.WriteLine(args[1] + " vs " + args[2] + ": " + total.Games + " 戦 勝率 " + (p * 100).ToString("F1") + "% ±" + (ci * 100).ToString("F1")
                + "  引分 " + total.Draws + "  A先攻時 " + (100.0 * total.AFirstWins / total.AFirstGames).ToString("F1") + "% A後攻時 " + (100.0 * total.ASecondWins / total.ASecondGames).ToString("F1")
                + "%  先攻勝率 " + (total.FirstWinRate * 100).ToString("F1") + "%  平均手番 " + ((double)total.Turns / total.Games).ToString("F1") + "  seed " + seed0 + "〜" + (seed0 + jobs.Count - 1) + "  " + sw.ElapsedMilliseconds + " ms");
            return 0;
        }

        /// <summary>段階 level の CPU どうしの対局を進め、各手番の判断の前に visit を呼ぶ。</summary>
        static void Walk2302(CpuLevel level, int seed, Action<GameEngine, int> visit)
        {
            var decks = DeckDefinitions.All;
            var g = new GameEngine();
            g.StartGame(seed, decks[seed % decks.Count].Cards, decks[(seed * 5 + 3) % decks.Count].Cards, -1);
            var ai = new[] { new CpuPlayer(0, level), new CpuPlayer(1, level) };
            for (int guard = 0; !g.State.IsOver && guard < 3000; guard++)
            {
                int actor = InteractionStateMachine.NextActor(g.State);
                visit(g, actor);
                if (!g.Apply(ai[actor].Decide(g)).Ok) throw new Exception(level + ": 不正な手");
            }
            if (!g.State.IsOver) throw new Exception(level + ": 終わらない");
        }

        static GameState Fire2Fire(bool sick, out CardInstance unit)
        {
            var s = new GameState { Active = 0, FirstPlayer = 0, TurnNumber = 5 };
            for (int p = 0; p < 2; p++)
            {
                s.Players[p] = new PlayerState { Index = p, MulliganDone = true };
                for (int i = 0; i < 10; i++) s.Players[p].Deck.Add(new CardInstance { Id = s.NextInstanceId++, Def = CardDatabase.Get("fire_imp"), Owner = p, Zone = Zone.Deck });
            }
            unit = new CardInstance { Id = s.NextInstanceId++, Def = CardDatabase.Get("wave_sprite"), Owner = 0, Zone = Zone.Battle, Sick = sick, EnterOrder = ++s.EnterCounter };
            s.Players[0].Battle.Add(unit);
            s.Players[0].Resonance[(int)CardColor.Fire] = 2;
            s.Players[0].ChargesUsed = 1;
            return s;
        }

        static void RunMc2302Tests()
        {
            T("MC-20261223-02 強さの設定：既定は普通、読み書き、知らない値は普通、名前", () =>
            {
                Eq(CpuLevel.Normal, SettingsCodec.CpuLevelOf(null), "文書なし");
                Eq(CpuLevel.Normal, SettingsCodec.CpuLevelOf(SettingsCodec.Parse("version=1\n")), "キーなし");
                Eq(CpuLevel.Normal, SettingsCodec.CpuLevelOf(SettingsCodec.Parse("setup.cpu_level=2\n")), "知らない値");
                Eq(CpuLevel.Strong, SettingsCodec.CpuLevelOf(SettingsCodec.Parse("setup.cpu_level = STRONG\n")), "大文字・空白");
                foreach (var level in CpuLevels.All)
                {
                    var d = SettingsCodec.Parse("# memo\nfoo=1\nsetup.player=preset:x\n");
                    d.Set(SettingsCodec.KeyCpuLevel, SettingsCodec.EncodeCpuLevel(level));
                    var back = SettingsCodec.Parse(SettingsCodec.Encode(d));
                    Eq(level, SettingsCodec.CpuLevelOf(back), "往復 " + level);
                    Check(back.Get("foo") == "1" && back.Get("setup.player") == "preset:x", "ほかの値は残る");
                }
                Eq("弱い・普通・強い", string.Join("・", CpuLevels.All.Select(CpuLevels.Name)), "名前と順");
            });

            T("MC-20261223-02 段階つき CPU は合法手だけで終局し、元の対局を書き換えず、同じ局面なら同じ手", () =>
            {
                foreach (var level in CpuLevels.All)
                    for (int seed = 1; seed <= 3; seed++)
                        Walk2302(level, seed, (g, actor) =>
                        {
                            uint rng = g.State.RngState; int log = g.State.ActionLog.Count;
                            var a = new CpuPlayer(actor, level).Decide(g); var b = new CpuPlayer(actor, level).Decide(g);
                            if (a.ToString() != b.ToString()) throw new Exception(level + ": 同じ局面で違う手 " + a + " / " + b);
                            if (g.State.RngState != rng || g.State.ActionLog.Count != log) throw new Exception(level + ": 元の対局が変わった");
                        });
            });

            T("MC-20261223-02 公平さ：相手の手札・両者の山札・本番の乱数をすり替えても、どの段階も同じ手を選ぶ", () =>
            {
                int compared = 0;
                foreach (var level in CpuLevels.All)
                    for (int seed = 11; seed <= 14; seed++)
                        Walk2302(level, seed, (g, actor) =>
                        {
                            if (g.State.InMulligan) return;
                            var other = g.CloneEngine();
                            var s = other.State; var swap = CardDatabase.Get(seed % 2 == 0 ? "volcanos" : "fire_imp");
                            foreach (var c in s.Players[1 - actor].Hand) if (!c.Revealed) c.Def = swap;
                            foreach (var p in s.Players) { p.Deck.Reverse(); foreach (var c in p.Deck) c.Def = swap; }
                            s.RngState = s.RngState * 31 + 7;
                            var a = new CpuPlayer(actor, level).Decide(g); var b = new CpuPlayer(actor, level).Decide(other);
                            compared++;
                            if (a.ToString() != b.ToString() || a.LinkedB != b.LinkedB || a.DraftDefId != b.DraftDefId || a.ColorChoice != b.ColorChoice)
                                throw new Exception(level + ": 見えない情報で手が変わった " + a + " / " + b);
                        });
                Check(compared > 300, "比べた局面 " + compared);
            });

            T("MC-20261223-02 反応の温存：攻撃できないユニットへの「炎上連撃」は従来だけが使い、普通・強いは残響を残す", () =>
            {
                CardInstance u;
                Eq(ActionType.React, new CpuPlayer(0).Decide(GameEngine.FromState(Fire2Fire(true, out u))).Type, "従来は無駄遣いする");
                foreach (var level in CpuLevels.All)
                    Check(new CpuPlayer(0, level).Decide(GameEngine.FromState(Fire2Fire(true, out u))).Type != ActionType.React, level + " は使わない");
                Eq(ActionType.React, new CpuPlayer(0, CpuLevel.Normal).Decide(GameEngine.FromState(Fire2Fire(false, out u))).Type, "攻撃できるなら普通も使う");
            });

            T("MC-20261223-02 読みの深さ：反応で強化してから攻撃する勝ちを、強いは 1 手目から選ぶ", () =>
            {
                CardInstance u;
                var s = Fire2Fire(false, out u);
                s.Players[1].Life = 6; // 1 + 4（炎上連撃）+ 1（本体への追加）
                var g = GameEngine.FromState(s); var cpu = new CpuPlayer(0, CpuLevel.Strong);
                for (int i = 0; i < 3 && !g.State.IsOver; i++) Check(g.Apply(cpu.Decide(g)).Ok, "合法");
                Check(g.State.IsOver && g.State.Winner == 0, "このターンに勝つ");
                Eq(ActionType.EndTurn, new CpuPlayer(0, CpuLevel.Weak).Decide(GameEngine.FromState(Fire2Fire(true, out u))).Type, "弱いは反応を使わず終える");
            });

            T("MC-20261223-02 交錯：普通・強いは並び順に関係なく同じカードを選ぶ", () =>
            {
                CardInstance u; var strongPicks = new HashSet<string>();
                foreach (var order in new[] { new[] { "fusion_sun_wing", "fusion_twilight_watcher" }, new[] { "fusion_twilight_watcher", "fusion_sun_wing" } })
                {
                    var s = Fire2Fire(true, out u);
                    for (int i = 0; i < 3; i++) s.Players[0].Energy.Add(new CardInstance { Id = s.NextInstanceId++, Def = CardDatabase.Get("wave_sprite"), ChargeColor = CardColor.Light, Owner = 0, Zone = Zone.Energy });
                    s.Pending = new PendingChoice { Kind = PendingChoiceKind.Draft, Player = 0, OfferedDefIds = order.ToList() };
                    var a = new CpuPlayer(0, CpuLevel.Normal).Decide(GameEngine.FromState(s));
                    Eq("fusion_twilight_watcher", a.DraftDefId, "チャージ 1 枚で使えるようになる方");
                    strongPicks.Add(new CpuPlayer(0, CpuLevel.Strong).Decide(GameEngine.FromState(s)).DraftDefId);
                }
                Eq(1, strongPicks.Count, "強いも 2 枚を見比べて選ぶ（" + string.Join(",", strongPicks) + "）");
            });

            T("MC-20261223-02 考え時間の上限：強いの 1 回の判断で試す手の数が上限を大きく超えない", () =>
            {
                int max = 0;
                var cpus = new[] { new CpuPlayer(0, CpuLevel.Strong), new CpuPlayer(1, CpuLevel.Strong) };
                for (int seed = 21; seed <= 26; seed++)
                    Walk2302(CpuLevel.Strong, seed, (g, actor) => { cpus[actor].Decide(g); max = Math.Max(max, cpus[actor].LastNodes); });
                // 上限に達した後は、候補ごとの返しの読み（1 候補につき最大 17 手）だけが足される
                int cap = cpus[0].NodeBudget + (cpus[0].ReplyWidth + 1) * 17;
                Check(max > 50 && max <= cap, "最大 " + max + " / 上限 " + cap);
            });

            T("MC-20261223-02 強さの順：弱い < 普通 < 強い、強い > 従来（各 160 戦）", () =>
            {
                Func<CpuLevel?, CpuLevel?, double> rate = (a, b) =>
                {
                    var total = new LevelMatchResult(); var decks = DeckDefinitions.All;
                    Parallel.For(0, 40, k =>
                    {
                        var r = LevelMatch.PlayBlock(a, b, decks[k % decks.Count].Cards, decks[(k * 7 + k / decks.Count + 5) % decks.Count].Cards, 7000 + k);
                        lock (total) total.Add(r);
                    });
                    Eq(160, total.Games, "試合数");
                    return total.AWinRate;
                };
                double nw = rate(CpuLevel.Normal, CpuLevel.Weak), sn = rate(CpuLevel.Strong, CpuLevel.Normal), sc = rate(CpuLevel.Strong, null);
                Check(nw > 0.6, "普通 vs 弱い " + nw); Check(sn > 0.6, "強い vs 普通 " + sn); Check(sc > 0.6, "強い vs 従来 " + sc);
            });
        }
    }
}
