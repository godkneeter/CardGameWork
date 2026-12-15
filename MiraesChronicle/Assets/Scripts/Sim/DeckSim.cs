using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using MiraesChronicle.Core;

namespace MiraesChronicle.Sim
{
    public sealed class ExtremeDeckSummary
    {
        public string Name;
        public int Games, Wins, DeckOuts, Draws;
        public long Turns;
        /// <summary>プリセットごとの (ID, 勝ち, 試合数)。</summary>
        public List<KeyValuePair<string, int[]>> PerPreset = new List<KeyValuePair<string, int[]>>();
        public List<string> Warnings = new List<string>();
    }

    public sealed class DeckSimResult
    {
        public int Total, Exceptions, TurnLimit, ActionLimitHits, NotOver, InvalidDecks;
        public List<ExtremeDeckSummary> Extremes = new List<ExtremeDeckSummary>();
        public int RandomGames, RandomWins, RandomDeckOuts, RandomMaxTurns;
        public long RandomTurns;
        /// <summary>失敗の内容（すべて）。</summary>
        public List<string> Failures = new List<string>();
        public List<SimGameRecord> Records = new List<SimGameRecord>();
        public double Seconds;
        public int FailCount { get { return Exceptions + TurnLimit + ActionLimitHits + NotOver + InvalidDecks; } }
    }

    /// <summary>極端なデッキ・ランダムな正しいデッキとプリセットの対戦（v0.6 の RunDeckSimulation を移したもの）。</summary>
    public static class DeckSim
    {
        public const int ExtremeSeedBase = 600000;
        public const int RandomDeckSeed = 20260601;
        public const int ExtremeGamesPerSide = 50;
        public const int RandomDecks = 200;
        public const int GamesPerRandomDeck = 5;

        /// <summary>(枚数, ID) の組からデッキを作る。</summary>
        public static List<string> L(params object[] pairs)
        {
            var l = new List<string>();
            for (int i = 0; i < pairs.Length; i += 2) for (int k = 0; k < (int)pairs[i]; k++) l.Add((string)pairs[i + 1]);
            return l;
        }

        /// <summary>v0.6 からの極端デッキ 7 種（v06 回帰で使う。並びと中身を変えない）。</summary>
        public static List<KeyValuePair<string, List<string>>> ExtremeDecks() { return ExtremeDecks(true); }

        /// <summary>legacy = true なら v0.6 からの 7 種だけ。false なら v0.8 で足した極端デッキを後ろに加える。</summary>
        public static List<KeyValuePair<string, List<string>>> ExtremeDecks(bool legacy)
        {
            var l = new List<KeyValuePair<string, List<string>>>();
            Action<string, List<string>> add = (n, c) => l.Add(new KeyValuePair<string, List<string>>(n, c));
            add("spells_only", L(3, "flame_bolt", 3, "inferno", 3, "furnace", 3, "whirlpool", 3, "knowledge_spring", 3, "maelstrom", 3, "tidal_cycle",
                3, "judgment_light", 3, "rally_call", 3, "healing_prayer", 3, "guiding_light", 3, "mana_crystal", 3, "harvest_prayer", 1, "giant_growth"));
            add("guard_wall", L(3, "ice_guard", 3, "abyss_beast", 3, "treant_guard", 3, "root_keeper", 3, "squire", 3, "guardian_angel", 3, "seraphina",
                3, "pilgrim_priest", 3, "watchdog", 3, "healing_prayer", 3, "guiding_light", 3, "white_knight", 3, "wave_sprite", 1, "light_caller"));
            add("high_cost", L(3, "volcanos", 3, "lava_giant", 3, "elder_oak", 3, "abyss_beast", 3, "sea_dragon", 3, "seraphina", 3, "forest_bear",
                3, "guardian_angel", 3, "maelstrom", 3, "deep_sage", 3, "steel_colossus", 3, "energy_golem", 2, "mana_crystal", 2, "earth_pulse"));
            add("three_color", L(3, "fire_imp", 3, "flame_bolt", 3, "berserker", 3, "mercenary", 3, "tide_scholar", 3, "ice_guard", 3, "knowledge_spring",
                3, "sea_dragon", 3, "squirrel", 3, "horned_boar", 3, "treant_guard", 3, "forest_bear", 3, "merchant", 1, "old_golem"));
            add("four_color", L(3, "fire_imp", 3, "flame_bolt", 3, "berserker", 1, "lava_giant", 3, "tide_scholar", 3, "ice_guard", 3, "whirlpool", 1, "sea_dragon",
                3, "squirrel", 3, "horned_boar", 3, "forest_bear", 1, "elder_oak", 3, "squire", 3, "white_knight", 3, "light_caller", 1, "seraphina"));
            add("neutral_heavy", L(3, "watchdog", 3, "old_golem", 3, "merchant", 3, "steel_colossus", 3, "mana_crystal", 3, "archive_keeper", 3, "energy_golem",
                3, "fire_imp", 3, "ember_scout", 3, "flame_bolt", 3, "berserker", 3, "flamethrower", 3, "mercenary", 1, "lava_giant"));
            add("aggro_low", L(3, "fire_imp", 3, "squirrel", 3, "furnace", 3, "ember_scout", 3, "powder_boy", 3, "flame_bolt", 3, "sprout_sprite",
                3, "giant_growth", 3, "harvest_prayer", 3, "watchdog", 3, "berserker", 3, "horned_boar", 2, "mercenary", 2, "inferno"));
            if (!legacy) AddV08Extremes(add);
            return l;
        }

        /// <summary>v0.8 の極端デッキ（堅牢の壁・手札破壊・吸命）。v0.8 のカードがそろっているときだけ足す。</summary>
        static void AddV08Extremes(Action<string, List<string>> add)
        {
            foreach (var kv in V08ExtremeLists)
            {
                bool ok = true;
                for (int i = 1; i < kv.Value.Length; i += 2) if (!CardDatabase.Exists((string)kv.Value[i])) { ok = false; break; }
                if (ok) add(kv.Key, L(kv.Value));
            }
        }

        /// <summary>v0.8 の極端デッキの中身（段階 2 でカードと一緒に入れる）。</summary>
        static readonly List<KeyValuePair<string, object[]>> V08ExtremeLists = new List<KeyValuePair<string, object[]>>
        {
            new KeyValuePair<string, object[]>("sturdy_wall", new object[] { 3, "clay_gnome", 3, "stone_tower_guard", 3, "stoneaxe_brute", 2, "granite_armadillo", 3, "gaia_mammoth", 3, "shell_tortoise",
                3, "moving_wall", 3, "mountain_giant", 3, "iron_gate", 3, "stone_skin", 3, "bedrock_blessing", 3, "vein_digger", 3, "cave_miner", 2, "rock_crusher" }),
            new KeyValuePair<string, object[]>("discard_rush", new object[] { 3, "night_whisper", 3, "black_market_thief", 3, "mind_eater", 3, "grave_robber", 3, "shadow_familiar", 3, "curse",
                3, "ambush", 3, "shadow_assassin", 3, "ghoul", 3, "soul_reaper", 3, "dark_pact", 3, "wandering_bard", 3, "iron_gate", 1, "masked_colossus" }),
            new KeyValuePair<string, object[]>("drain_burn", new object[] { 3, "shadow_familiar", 3, "curse", 3, "vampire_noble", 3, "necros", 3, "fire_imp", 3, "flame_bolt", 3, "powder_boy",
                3, "berserker", 3, "flame_dancer", 3, "ember_scout", 3, "blaze_knight", 3, "grave_robber", 3, "shadow_assassin", 1, "ghoul" }),
        };

        /// <summary>v0.6 のランダムデッキの色（炎・水・森・光）。v06 回帰で使う。</summary>
        public static readonly IReadOnlyList<CardColor> LegacyRandomColors = new[] { CardColor.Fire, CardColor.Water, CardColor.Nature, CardColor.Light };

        /// <summary>全属性（Rules.NonNeutralColors）から 1〜4 色を選んだランダムな正しいデッキ。</summary>
        public static List<string> RandomValidDeck(Random rng) { return RandomValidDeck(rng, Rules.NonNeutralColors); }

        public static List<string> RandomValidDeck(Random rng, IEnumerable<CardColor> colorPool)
        {
            var colors = new List<int>();
            // カードが 1 枚も無い属性は選ばない（v0.8 の段階 1 など）
            foreach (var c in colorPool) if (CardDatabase.All.Any(d => d.IsDeckCard && d.Color == c)) colors.Add((int)c);
            int k = 1 + rng.Next(Math.Min(4, colors.Count));
            for (int i = colors.Count - 1; i > 0; i--) { int j = rng.Next(i + 1); var t = colors[i]; colors[i] = colors[j]; colors[j] = t; }
            colors = colors.Take(k).ToList();
            var colored = CardDatabase.All.Where(d => d.IsDeckCard && colors.Contains((int)d.Color)).Select(d => d.Id).ToList();
            var neutral = CardDatabase.All.Where(d => d.IsDeckCard && d.Color == CardColor.Neutral).Select(d => d.Id).ToList();
            double pNeutral = rng.NextDouble() * 0.6;
            var deck = new List<string>(); var cnt = new Dictionary<string, int>();
            while (deck.Count < Rules.DeckSize)
            {
                var pool = rng.NextDouble() < pNeutral ? neutral : colored;
                var avail = pool.Where(id => !cnt.ContainsKey(id) || cnt[id] < Rules.MaxCopies).ToList();
                if (avail.Count == 0) { pool = pool == neutral ? colored : neutral; avail = pool.Where(id => !cnt.ContainsKey(id) || cnt[id] < Rules.MaxCopies).ToList(); }
                var pick = avail[rng.Next(avail.Count)];
                int c; cnt.TryGetValue(pick, out c); cnt[pick] = c + 1; deck.Add(pick);
            }
            return deck;
        }

        public static string DeckDump(IList<string> cards) { return string.Join(" ", DeckRules.Tally(cards).Select(kv => kv.Key + "x" + kv.Value)); }

        /// <summary>今のプリセット全部を相手に回す（v0.8 の極端デッキ・全属性のランダムデッキを含む）。</summary>
        public static DeckSimResult Run() { return Run(DeckDefinitions.All); }

        /// <summary>
        /// presets を相手に、極端デッキとランダムデッキを回す。legacy = true なら v0.6 と同じ条件
        /// （極端デッキ 7 種、ランダムデッキの色は炎・水・森・光）。v06 回帰は Run(LegacyDecks.V06Definitions(), true)。
        /// </summary>
        public static DeckSimResult Run(IList<DeckDefinition> presets, bool legacy = false)
        {
            var sw = Stopwatch.StartNew();
            var res = new DeckSimResult();
            int actionHits = 0;
            Action<string> report = msg => res.Failures.Add(msg);
            int seed = ExtremeSeedBase;
            foreach (var kv in ExtremeDecks(legacy))
            {
                var chk = DeckRules.Check(kv.Value);
                if (!chk.IsValid) { res.InvalidDecks++; report(kv.Key + " invalid: " + string.Join(" / ", chk.Errors.Select(e => e.Text)) + " deck=" + DeckDump(kv.Value)); continue; }
                var sum = new ExtremeDeckSummary { Name = kv.Key };
                foreach (var p in presets)
                {
                    int pw = 0, pg = 0;
                    for (int first = 0; first < 2; first++)
                        for (int k = 0; k < ExtremeGamesPerSide; k++)
                        {
                            seed++;
                            int hitsBefore = actionHits;
                            try
                            {
                                var s = SimGame.PlayOne(seed, kv.Value, p.Cards, first, ref actionHits);
                                res.Records.Add(SimGame.Record("extreme", seed, s, kv.Key, p.Id));
                                res.Total++; sum.Games++; pg++; sum.Turns += s.TurnNumber;
                                if (!s.IsOver) { res.NotOver++; report("not over " + kv.Key + " vs " + p.Id + " seed=" + seed + " first=" + first); }
                                if (s.OverReason == GameOverReason.TurnLimit) { res.TurnLimit++; report("turn limit " + kv.Key + " vs " + p.Id + " seed=" + seed + " first=" + first + " deck=" + DeckDump(kv.Value)); }
                                if (actionHits != hitsBefore) report("action limit " + kv.Key + " vs " + p.Id + " seed=" + seed + " first=" + first + " deck=" + DeckDump(kv.Value));
                                if (s.OverReason == GameOverReason.DeckOut) sum.DeckOuts++;
                                if (s.Winner == 0) { sum.Wins++; pw++; } else if (s.Winner < 0) sum.Draws++;
                            }
                            catch (Exception ex)
                            {
                                res.Exceptions++;
                                res.Records.Add(SimGame.ExceptionRecord("extreme", seed, first, kv.Key, p.Id, ex.Message));
                                report("exception " + kv.Key + " vs " + p.Id + " seed=" + seed + " first=" + first + ": " + ex.Message + " deck=" + DeckDump(kv.Value));
                            }
                        }
                    sum.PerPreset.Add(new KeyValuePair<string, int[]>(p.Id, new[] { pw, pg }));
                }
                sum.Warnings = chk.Warnings.Select(x => x.Code.ToString()).ToList();
                res.Extremes.Add(sum);
            }

            var rng = new Random(RandomDeckSeed);
            for (int i = 0; i < RandomDecks; i++)
            {
                var deck = RandomValidDeck(rng, legacy ? LegacyRandomColors : Rules.NonNeutralColors);
                var chk = DeckRules.Check(deck);
                if (!chk.IsValid) { res.InvalidDecks++; report("random deck #" + i + " invalid: " + DeckDump(deck)); continue; }
                for (int k = 0; k < GamesPerRandomDeck; k++)
                {
                    seed++;
                    var p = presets[rng.Next(presets.Count)];
                    int first = rng.Next(2);
                    int hitsBefore = actionHits;
                    try
                    {
                        var s = SimGame.PlayOne(seed, deck, p.Cards, first, ref actionHits);
                        res.Records.Add(SimGame.Record("random", seed, s, "random#" + i, p.Id));
                        res.Total++; res.RandomGames++; res.RandomTurns += s.TurnNumber; res.RandomMaxTurns = Math.Max(res.RandomMaxTurns, s.TurnNumber);
                        if (!s.IsOver) { res.NotOver++; report("not over random#" + i + " seed=" + seed); }
                        if (s.OverReason == GameOverReason.TurnLimit) { res.TurnLimit++; report("turn limit random#" + i + " vs " + p.Id + " seed=" + seed + " first=" + first + " deck=" + DeckDump(deck)); }
                        if (actionHits != hitsBefore) report("action limit random#" + i + " vs " + p.Id + " seed=" + seed + " first=" + first + " deck=" + DeckDump(deck));
                        if (s.OverReason == GameOverReason.DeckOut) res.RandomDeckOuts++;
                        if (s.Winner == 0) res.RandomWins++;
                    }
                    catch (Exception ex)
                    {
                        res.Exceptions++;
                        res.Records.Add(SimGame.ExceptionRecord("random", seed, first, "random#" + i, p.Id, ex.Message));
                        report("exception random#" + i + " vs " + p.Id + " seed=" + seed + " first=" + first + ": " + ex.Message + " deck=" + DeckDump(deck));
                    }
                }
            }
            res.ActionLimitHits = actionHits;
            res.Seconds = sw.Elapsed.TotalSeconds;
            return res;
        }
    }
}
