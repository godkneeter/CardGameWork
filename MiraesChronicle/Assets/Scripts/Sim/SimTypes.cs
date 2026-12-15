using System.Collections.Generic;
using MiraesChronicle.Core;

namespace MiraesChronicle.Sim
{
    /// <summary>シミュレーションに使うデッキ。Cards の並び順は対戦結果に影響するので、そのまま使う（並べ替えない）。</summary>
    public sealed class SimDeck
    {
        public string Id;
        public string Name;
        public List<string> Cards = new List<string>();

        public SimDeck() { }
        public SimDeck(string id, string name, IEnumerable<string> cards) { Id = id; Name = name; Cards = new List<string>(cards); }

        /// <summary>プリセットから作る。並び順はプリセットの定義順のまま（v0.6 の RunSimulation と同じ）。</summary>
        public static SimDeck FromPreset(DeckDefinition d) { return new SimDeck(d.Id, d.Name, d.Cards); }
    }

    /// <summary>
    /// 試合の seed の振り方（v0.7b、PROPOSAL_v0.7b §9）。
    /// Sequential: 全組を通しで Seed + 1, + 2, …（v0.6 からの既定。baseline_v06・v08 はこれ）。
    /// PerPair: 組ごとに BalanceSim.PairSeed(Seed, A の Id, B の Id) + k（k は 0 から）。デッキを足しても並べ替えても、同じ組の試合は変わらない。
    /// </summary>
    public enum SeedMode { Sequential = 0, PerPair = 1 }

    /// <summary>BalanceSim の設定。組み合わせは全デッキの順序付きの組（同じデッキ同士を含む）。先後は seed で決まる（v0.6 と同じ）。</summary>
    public sealed class SimConfig
    {
        public List<SimDeck> Decks = new List<SimDeck>();
        public int GamesPerPair = 100;
        /// <summary>Sequential: 最初の試合の seed は Seed + 1。以降 1 試合ごとに 1 ずつ増やす。PerPair: 組ごとの seed の材料（BalanceSim.PairSeed）。</summary>
        public int Seed = 12345;
        /// <summary>seed の振り方（既定 Sequential。PerPair では Id の重複はエラー、GamesPerPair は BalanceSim.PairSeedMaxGames まで）。</summary>
        public SeedMode SeedMode = SeedMode.Sequential;

        /// <summary>今のプリセット全部（v0.8 は 14 種）の設定。</summary>
        public static SimConfig Presets(int gamesPerPair, int seed)
        {
            var c = new SimConfig { GamesPerPair = gamesPerPair, Seed = seed };
            foreach (var d in DeckDefinitions.All) c.Decks.Add(SimDeck.FromPreset(d));
            return c;
        }

        /// <summary>v06 回帰の設定: 凍結した旧 4 種（LegacyDecks.V06）。baseline_v06.csv は Legacy(400, 1000)。</summary>
        public static SimConfig Legacy(int gamesPerPair, int seed)
        {
            var c = new SimConfig { GamesPerPair = gamesPerPair, Seed = seed };
            foreach (var d in LegacyDecks.V06) c.Decks.Add(new SimDeck(d.Id, d.Name, d.Cards));
            return c;
        }
    }

    /// <summary>1 試合の記録（baseline CSV の 1 行）。</summary>
    public sealed class SimGameRecord
    {
        public string Kind;      // sim / extreme / random
        public int Seed;
        public int First;        // 先攻のプレイヤー（例外で不明なら -1）
        public string Deck0;     // P0 のデッキ
        public string Deck1;     // P1 のデッキ
        public int Winner;       // -1 は引き分け
        public int Turns;
        public GameOverReason Reason;
        public bool Exception;
        public string Error;     // 例外のメッセージ（記録のみ。CSV には出さない）
    }

    /// <summary>目標帯による判定。</summary>
    public static class SimVerdict
    {
        public const string Ok = "OK";
        public const string Caution = "注意";
        public const string Ng = "NG";
    }

    public sealed class DeckStat
    {
        public string Id;
        public string Name;
        /// <summary>同じデッキ同士の試合は含めない。</summary>
        public int Games;
        public int Wins;
        public double WinRate;
        public double Lo95;
        public double Hi95;
        public double AvgTurns;
        public int FirstGames;
        public int SecondGames;
        public double FirstWinRate;
        public double SecondWinRate;
        /// <summary>GameOverReason の名前ごとの件数。</summary>
        public Dictionary<string, int> EndReasons = new Dictionary<string, int>();
        public string Verdict;
    }

    public sealed class PairStat
    {
        /// <summary>P0 のデッキ。</summary>
        public string A;
        /// <summary>P1 のデッキ。</summary>
        public string B;
        public int Games;
        public int AWins;
        public int Draws;
        public double AvgTurns;
        public double AWinRate { get { return Games > 0 ? (double)AWins / Games : 0; } }
    }

    public sealed class CardStat
    {
        public int Drawn;
        public int Played;
        public int Charged;
    }

    public sealed class SimResult
    {
        public SimConfig Config;
        public string ConditionHash;
        /// <summary>例外なく終わった試合の数。</summary>
        public int Games;
        public int Exceptions;
        public int TurnLimitHits;
        public int ActionLimitHits;
        public int NotOver;
        public int DeckOuts;
        public int Draws;
        public int Decided;
        public int FirstPlayerWins;
        public double FirstPlayerWinRate;
        public double FirstLo95;
        public double FirstHi95;
        public string FirstVerdict;
        public long TurnSum;
        public int Over60Turns;
        public int EmptyHandT6;
        public int T6Samples;
        /// <summary>中断した（結果は partial。比較に使わない）。</summary>
        public bool Cancelled;
        public double Seconds;
        public List<DeckStat> Decks = new List<DeckStat>();
        public List<PairStat> Pairs = new List<PairStat>();
        public Dictionary<string, CardStat> Cards = new Dictionary<string, CardStat>();
        public List<SimGameRecord> Records = new List<SimGameRecord>();
        /// <summary>最初の 5 件の例外（seed・メッセージ・スタックトレース）。</summary>
        public List<string> ExceptionMessages = new List<string>();

        public double AvgTurns { get { return Games > 0 ? (double)TurnSum / Games : 0; } }
        public bool Passed { get { return !Cancelled && Exceptions + TurnLimitHits + ActionLimitHits + NotOver == 0; } }

        public PairStat Pair(string a, string b)
        {
            foreach (var p in Pairs) if (p.A == a && p.B == b) return p;
            return null;
        }
        public DeckStat Deck(string id)
        {
            foreach (var d in Decks) if (d.Id == id) return d;
            return null;
        }
    }
}
