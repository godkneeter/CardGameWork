using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using MiraesChronicle.AI;
using MiraesChronicle.Core;

namespace MiraesChronicle.Sim
{
    /// <summary>デッキ同士の総当たり（v0.6 の RunSimulation を移したもの。既定の Sequential は seed の振り方も同じ。v0.7b で PerPair を追加）。</summary>
    public static class BalanceSim
    {
        /// <summary>デッキ勝率の目標帯（SPEC §16）。</summary>
        public const double BandLo = 0.35, BandHi = 0.65;
        /// <summary>先攻勝率の判定帯（2026-12-17 裁定、仕様書13 第9章）。</summary>
        public const double FirstBandLo = 0.40, FirstBandHi = 0.60;

        /// <summary>
        /// 全デッキの順序付きの組（i→j→k の順。同じデッキ同士を含む）を GamesPerPair 戦ずつ回す。
        /// progress(済んだ試合数, 総数) が false を返したら中断する（Cancelled = true）。
        /// </summary>
        public static SimResult Run(SimConfig cfg, Func<int, int, bool> progress = null)
        {
            if (cfg == null) throw new ArgumentNullException("cfg");
            bool perPair = cfg.SeedMode == SeedMode.PerPair;
            if (perPair) CheckPerPair(cfg);
            var sw = Stopwatch.StartNew();
            var res = new SimResult { Config = cfg, ConditionHash = ConditionHash(cfg) };
            var decks = cfg.Decks;
            int n = decks.Count;
            var counters = new SimCounters();
            int totalGames = n * n * Math.Max(0, cfg.GamesPerPair), done = 0;
            int seed = cfg.Seed;
            var pairs = new PairStat[n, n];
            var pairTurns = new long[n, n];
            for (int i = 0; i < n; i++) for (int j = 0; j < n; j++) pairs[i, j] = new PairStat { A = decks[i].Id, B = decks[j].Id };
            int actionHits = 0;

            for (int i = 0; i < n && !res.Cancelled; i++)
                for (int j = 0; j < n && !res.Cancelled; j++)
                {
                    int pairBase = perPair ? PairSeed(cfg.Seed, decks[i].Id, decks[j].Id) : 0;
                    for (int k = 0; k < cfg.GamesPerPair; k++)
                    {
                        if (perPair) seed = pairBase + k; else seed++;
                        try
                        {
                            var s = SimGame.PlayOne(seed, decks[i].Cards, decks[j].Cards, -1, ref actionHits, counters);
                            res.Records.Add(SimGame.Record("sim", seed, s, decks[i].Id, decks[j].Id));
                            res.Games++;
                            res.TurnSum += s.TurnNumber;
                            if (s.TurnNumber > 60) res.Over60Turns++;
                            if (s.OverReason == GameOverReason.TurnLimit) res.TurnLimitHits++;
                            if (s.OverReason == GameOverReason.DeckOut) res.DeckOuts++;
                            var ps = pairs[i, j];
                            ps.Games++; pairTurns[i, j] += s.TurnNumber;
                            if (s.Winner == 0) ps.AWins++;
                            if (s.Winner >= 0) { res.Decided++; if (s.Winner == s.FirstPlayer) res.FirstPlayerWins++; } else { res.Draws++; ps.Draws++; }
                        }
                        catch (Exception ex)
                        {
                            res.Exceptions++;
                            res.Records.Add(SimGame.ExceptionRecord("sim", seed, -1, decks[i].Id, decks[j].Id, ex.Message));
                            if (res.ExceptionMessages.Count < 5) res.ExceptionMessages.Add("seed " + seed + ": " + ex.Message + "\n" + ex.StackTrace);
                        }
                        done++;
                        if (progress != null && !progress(done, totalGames)) { res.Cancelled = true; break; }
                    }
                }

            res.ActionLimitHits = actionHits;
            res.EmptyHandT6 = counters.EmptyHandT6;
            res.T6Samples = counters.T6Samples;
            res.Cards = counters.Cards;
            for (int i = 0; i < n; i++)
                for (int j = 0; j < n; j++)
                {
                    var ps = pairs[i, j];
                    ps.AvgTurns = ps.Games > 0 ? (double)pairTurns[i, j] / ps.Games : 0;
                    res.Pairs.Add(ps);
                }
            BuildDeckStats(res);
            res.FirstPlayerWinRate = res.Decided > 0 ? (double)res.FirstPlayerWins / res.Decided : 0;
            Wilson(res.FirstPlayerWins, res.Decided, out res.FirstLo95, out res.FirstHi95);
            res.FirstVerdict = Judge(res.FirstPlayerWinRate, res.FirstLo95, res.FirstHi95, FirstBandLo, FirstBandHi, res.Decided);
            res.Seconds = sw.Elapsed.TotalSeconds;
            return res;
        }

        // ------------------------------------------------------------ 組ごとの seed（v0.7b）
        /// <summary>PerPair の seed の作り方の版。ConditionHash に入れる（作り方を変えたら版を上げ、古い結果と比べないようにする）。</summary>
        public const string PairSeedAlgorithm = "fnv1a32-v1";
        /// <summary>PairSeed に最初に入れる版のタグ（UTF-8）。</summary>
        public const string PairSeedTag = "ecd-pairseed-v1";
        /// <summary>PerPair で 1 組に回せる試合数の上限（PairSeed + k が int.MaxValue を越えないため）。</summary>
        public const int PairSeedMaxGames = 65535;
        /// <summary>base = 1 + (h % PairSeedRange)。base + 65534 でも int.MaxValue - 1 を越えない（PROPOSAL_v0.7b §9.4）。</summary>
        public const uint PairSeedRange = 0x7FFF0000u;
        const uint FnvOffset = 2166136261u, FnvPrime = 16777619u;

        /// <summary>
        /// 組（P0 = idA、P1 = idB）の最初の試合の seed。FNV-1a 32bit に「タグ ecd-pairseed-v1 の UTF-8、seed（リトルエンディアン 4 バイト）、
        /// idA の UTF-8 の長さ（4 バイト、リトルエンディアン）と本体、idB も同じ」を入れ、base = 1 + (h % 0x7FFF0000) とする（1..0x7FFF0000）。
        /// 組の中の k 試合目（k は 0 から）は PairSeed + k。string.GetHashCode は使わない（プロセスや Mono/.NET で値が変わるため）。
        /// </summary>
        public static int PairSeed(int seed, string idA, string idB)
        {
            if (idA == null) throw new ArgumentNullException("idA");
            if (idB == null) throw new ArgumentNullException("idB");
            uint h = FnvOffset;
            h = Fnv(h, Encoding.UTF8.GetBytes(PairSeedTag));
            h = FnvInt(h, seed);
            var a = Encoding.UTF8.GetBytes(idA); h = FnvInt(h, a.Length); h = Fnv(h, a);
            var b = Encoding.UTF8.GetBytes(idB); h = FnvInt(h, b.Length); h = Fnv(h, b);
            return 1 + (int)(h % PairSeedRange);
        }

        static uint Fnv(uint h, byte[] bytes)
        {
            unchecked { foreach (var x in bytes) { h ^= x; h *= FnvPrime; } }
            return h;
        }

        static uint FnvInt(uint h, int v)
        {
            unchecked
            {
                uint u = (uint)v;
                for (int i = 0; i < 4; i++) { h ^= (byte)(u >> (8 * i)); h *= FnvPrime; }
            }
            return h;
        }

        /// <summary>PerPair の前提: Id が空でなく重複しない／GamesPerPair が PairSeedMaxGames 以下。違えば ArgumentException。</summary>
        static void CheckPerPair(SimConfig cfg)
        {
            if (cfg.GamesPerPair > PairSeedMaxGames) throw new ArgumentException("PerPair では 1 組の試合数は " + PairSeedMaxGames + " までです: " + cfg.GamesPerPair);
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var d in cfg.Decks)
            {
                if (d == null || string.IsNullOrEmpty(d.Id)) throw new ArgumentException("PerPair ではデッキの Id が必要です");
                if (!seen.Add(d.Id)) throw new ArgumentException("PerPair ではデッキの Id が重複してはいけません: " + d.Id);
            }
        }

        /// <summary>試合の記録からデッキごとの統計を作る（同じデッキ同士の試合は除く）。</summary>
        static void BuildDeckStats(SimResult res)
        {
            foreach (var d in res.Config.Decks)
            {
                var st = new DeckStat { Id = d.Id, Name = d.Name };
                long turns = 0; int fw = 0, sWins = 0;
                foreach (var r in res.Records)
                {
                    if (r.Exception || r.Deck0 == r.Deck1) continue;
                    int side = r.Deck0 == d.Id ? 0 : r.Deck1 == d.Id ? 1 : -1;
                    if (side < 0) continue;
                    st.Games++; turns += r.Turns;
                    bool win = r.Winner == side;
                    if (win) st.Wins++;
                    if (r.First == side) { st.FirstGames++; if (win) fw++; } else { st.SecondGames++; if (win) sWins++; }
                    string key = r.Reason.ToString();
                    int c; st.EndReasons.TryGetValue(key, out c); st.EndReasons[key] = c + 1;
                }
                st.WinRate = st.Games > 0 ? (double)st.Wins / st.Games : 0;
                st.AvgTurns = st.Games > 0 ? (double)turns / st.Games : 0;
                st.FirstWinRate = st.FirstGames > 0 ? (double)fw / st.FirstGames : 0;
                st.SecondWinRate = st.SecondGames > 0 ? (double)sWins / st.SecondGames : 0;
                Wilson(st.Wins, st.Games, out st.Lo95, out st.Hi95);
                st.Verdict = Judge(st.WinRate, st.Lo95, st.Hi95, BandLo, BandHi, st.Games);
                res.Decks.Add(st);
            }
        }

        /// <summary>Wilson の 95% 区間（z = 1.96）。n = 0 なら [0, 1]。</summary>
        public static void Wilson(int wins, int n, out double lo, out double hi)
        {
            if (n <= 0) { lo = 0; hi = 1; return; }
            const double z = 1.959963984540054;
            double p = (double)wins / n, z2 = z * z;
            double denom = 1 + z2 / n;
            double center = (p + z2 / (2 * n)) / denom;
            double half = z * Math.Sqrt(p * (1 - p) / n + z2 / (4.0 * n * n)) / denom;
            lo = Math.Max(0, center - half); hi = Math.Min(1, center + half);
        }

        /// <summary>区間が帯に収まれば OK、点推定が帯の外で区間が帯にかかれば注意、区間が帯の完全に外なら NG。</summary>
        public static string Judge(double rate, double lo, double hi, double bandLo, double bandHi, int n = 1)
        {
            if (n <= 0) return SimVerdict.Caution;
            if (hi < bandLo || lo > bandHi) return SimVerdict.Ng;
            if (lo >= bandLo && hi <= bandHi) return SimVerdict.Ok;
            // 点推定が帯の外で区間が帯にかかる場合と、点推定は帯の中でも区間が帯からはみ出す場合（試合数が少ない）は注意。
            return SimVerdict.Caution;
        }

        /// <summary>
        /// 条件のハッシュ: デッキの内容・試合数・seed（PerPair のときはその方式）・CardDatabase の定義・Rules の定数・CPU の設定から作る SHA-256 の先頭 16 文字（小文字の 16 進）。
        /// </summary>
        public static string ConditionHash(SimConfig cfg)
        {
            var sb = new StringBuilder();
            sb.Append("games=").Append(cfg.GamesPerPair).Append(";seed=").Append(cfg.Seed).Append('\n');
            // Sequential のときは何も足さない（v0.7b より前の結果とハッシュが同じになる）。
            if (cfg.SeedMode == SeedMode.PerPair) sb.Append("seedmode=perpair;alg=").Append(PairSeedAlgorithm).Append('\n');
            foreach (var d in cfg.Decks) sb.Append("deck ").Append(d.Id).Append('|').Append(d.Name).Append('|').Append(string.Join(",", d.Cards)).Append('\n');
            foreach (var c in CardDatabase.All)
            {
                sb.Append("card ").Append(c.Id).Append('|').Append(c.Name).Append('|').Append(c.Cost).Append('|').Append(c.Color).Append('|').Append(c.Type)
                  .Append('|').Append(c.Atk).Append('|').Append(c.Hp).Append('|').Append(c.Keywords).Append('|').Append(c.IsToken);
                foreach (var e in c.Effects) sb.Append("|e:").Append(e.Trigger).Append(',').Append(e.Kind).Append(',').Append(e.Amount).Append(',').Append(e.Amount2).Append(',').Append(e.Target).Append(',').Append(e.TokenId);
                sb.Append('\n');
            }
            var fields = new List<string>();
            foreach (var f in typeof(Rules).GetFields(BindingFlags.Public | BindingFlags.Static))
                if (f.IsLiteral) fields.Add(f.Name + "=" + Convert.ToString(f.GetRawConstantValue(), CultureInfo.InvariantCulture));
            fields.Sort(string.CompareOrdinal);
            foreach (var f in fields) sb.Append("rule ").Append(f).Append('\n');
            var cpu = new CpuPlayer(0);
            sb.Append("cpu PlayThreshold=").Append(cpu.PlayThreshold.ToString("R", CultureInfo.InvariantCulture)).Append('\n');
            using (var sha = SHA256.Create())
            {
                var h = sha.ComputeHash(Encoding.UTF8.GetBytes(sb.ToString()));
                var hex = new StringBuilder();
                for (int i = 0; i < 8; i++) hex.Append(h[i].ToString("x2", CultureInfo.InvariantCulture));
                return hex.ToString();
            }
        }
    }
}
