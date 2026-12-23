using System;
using System.Collections.Generic;
using System.Text;
using MiraesChronicle.AI;
using MiraesChronicle.Core;
using MiraesChronicle.Core.Presentation;

namespace MiraesChronicle.Sim
{
    /// <summary>PlayOne が数える補助の統計（任意）。</summary>
    public sealed class SimCounters
    {
        public Dictionary<string, CardStat> Cards = new Dictionary<string, CardStat>();
        public int EmptyHandT6;
        public int T6Samples;

        CardStat Get(string id)
        {
            CardStat c;
            if (!Cards.TryGetValue(id, out c)) { c = new CardStat(); Cards[id] = c; }
            return c;
        }
        internal void Played(string id) { Get(id).Played++; }
        internal void Charged(string id) { Get(id).Charged++; }
        internal void Drawn(string id) { Get(id).Drawn++; }
    }

    /// <summary>CPU 同士の 1 戦と、その間の照合（不変条件・BoardMirror）。</summary>
    public static class SimGame
    {
        public const int StepGuard = 20000;

        /// <summary>
        /// CPU 同士で 1 戦する。毎手、不変条件と BoardMirror の照合を行い、違反があれば例外を投げる。
        /// first = -1 なら先攻は seed で決まる。行動上限に達した回数は actionLimitHits に足す。
        /// </summary>
        public static GameState PlayOne(int seed, IList<string> d0, IList<string> d1, int first, ref int actionLimitHits, SimCounters counters = null, CpuPlayer[] players = null)
        {
            var g = new GameEngine();
            var startEv = g.StartGame(seed, d0, d1, first);
            var mirror = new BoardMirror(d0.Count, d1.Count);
            foreach (var e0 in startEv) { mirror.Apply(e0); if (counters != null) CountEvent(counters, e0, g.State); }
            var dd0 = mirror.Diff(g.State); if (dd0 != "") throw new Exception("mirror diff at start: " + dd0);
            var ai = players ?? new[] { new CpuPlayer(0), new CpuPlayer(1) };
            int guard = 0, totalCards = d0.Count + d1.Count;
            while (!g.State.IsOver)
            {
                if (++guard > StepGuard) throw new Exception("stuck");
                var s = g.State;
                if (s.ActionsThisTurn >= Rules.ActionLimitPerTurn) actionLimitHits++;
                if (counters != null && s.PlayerTurnOf(s.Active) == 6 && s.ActionsThisTurn == 0) { counters.T6Samples++; if (s.ActivePlayer.Hand.Count == 0) counters.EmptyHandT6++; }
                // MC-20261214-01: マリガンと選択待ちは手番プレイヤー以外も行動する
                int actor = s.Active;
                if (s.InMulligan) actor = !s.Players[0].MulliganDone ? 0 : 1;
                else if (s.Pending.Kind != PendingChoiceKind.None) actor = s.Pending.Player;
                var a = ai[actor].Decide(g);
                if (counters != null && (a.Type == ActionType.Play || a.Type == ActionType.Charge))
                {
                    var pc = s.Find(a.CardId);
                    if (pc != null) { if (a.Type == ActionType.Play) counters.Played(pc.Def.Id); else counters.Charged(pc.Def.Id); }
                }
                var r = g.Apply(a);
                if (!r.Ok) throw new Exception("AI illegal action " + a + " reason " + r.Reason);
                foreach (var ev in r.Events) if (ev.Type == EventType.DraftChosen) totalCards++;
                CheckInvariants(g.State, totalCards);
                foreach (var e1 in r.Events) { mirror.Apply(e1); if (counters != null) CountEvent(counters, e1, g.State); }
                var dd = mirror.Diff(g.State); if (dd != "") throw new Exception("mirror diff after " + a + ": " + dd);
                if (g.State.IsOver && r.Events[r.Events.Count - 1].Type != EventType.GameOver) throw new Exception("GameOver not last event");
            }
            return g.State;
        }

        static void CountEvent(SimCounters c, GameEvent e, GameState s)
        {
            if (e.Type != EventType.CardDrawn) return;
            string id = e.DefId;
            if (id == null) { var ci = s.Find(e.CardId); if (ci != null) id = ci.Def.Id; }
            if (id != null) c.Drawn(id);
        }

        /// <summary>状態の指紋（拒否された行動で状態が変わらないことの確認などに使う）。</summary>
        public static string Fingerprint(GameState s)
        {
            var sb = new StringBuilder();
            sb.Append(s.Active).Append('|').Append(s.TurnNumber).Append('|').Append(s.ActionsThisTurn).Append('|').Append(s.IsOver).Append('|');
            foreach (var p in s.Players)
            {
                sb.Append(p.Life).Append(',').Append(p.ChargesUsed).Append(p.ChargeAllowance).Append(';');
                foreach (var l in new[] { p.Deck, p.Hand, p.Energy, p.Battle, p.Graveyard })
                {
                    foreach (var c in l) sb.Append(c.Id).Append(':').Append(c.Damage).Append(c.Tapped ? 't' : 'u').Append(c.Sick ? 's' : 'n').Append(c.AtkBuff).Append(c.HpBuff).Append(' ');
                    sb.Append('/');
                }
            }
            return sb.ToString();
        }

        /// <summary>不変条件（手札・盤面・ライフの上限、トークン、カードの保存）。違反なら例外。</summary>
        public static void CheckInvariants(GameState s, int totalCards)
        {
            int total = 0;
            for (int p = 0; p < 2; p++)
            {
                var ps = s.Players[p];
                if (ps.Hand.Count > Rules.HandLimit) throw new Exception("hand limit");
                if (ps.Battle.Count > Rules.BoardLimit) throw new Exception("board limit");
                if (ps.Life > Rules.MaxLife) throw new Exception("life cap");
                foreach (var u in ps.Battle) { if (u.Health <= 0 && !s.IsOver) throw new Exception("dead unit on board"); if (u.Zone != Zone.Battle) throw new Exception("zone mismatch"); }
                foreach (var c in ps.Hand) if (c.Def.IsToken) throw new Exception("token in hand");
                total += ps.Deck.Count + ps.Hand.Count + ps.Energy.Count + ps.Graveyard.Count + ps.Resolving.Count;
                foreach (var u in ps.Battle) if (!u.Def.IsToken) total++;
            }
            if (total != totalCards) throw new Exception("card conservation " + total);
        }

        internal static SimGameRecord Record(string kind, int seed, GameState s, string d0, string d1)
        {
            return new SimGameRecord { Kind = kind, Seed = seed, First = s.FirstPlayer, Deck0 = d0, Deck1 = d1, Winner = s.Winner, Turns = s.TurnNumber, Reason = s.OverReason };
        }

        internal static SimGameRecord ExceptionRecord(string kind, int seed, int first, string d0, string d1, string error)
        {
            return new SimGameRecord { Kind = kind, Seed = seed, First = first, Deck0 = d0, Deck1 = d1, Winner = -1, Turns = -1, Reason = GameOverReason.None, Exception = true, Error = error };
        }
    }

    /// <summary>MC-20261223-02: CPU の段階どうしの対戦成績。A 側から見た数。</summary>
    public sealed class LevelMatchResult
    {
        public int Games, AWins, BWins, Draws, FirstWins, Decided;
        public long Turns;
        /// <summary>A が先攻／後攻だった試合の数と勝ち。</summary>
        public int AFirstGames, AFirstWins, ASecondGames, ASecondWins;

        public double AWinRate { get { return Decided == 0 ? 0 : (double)AWins / Decided; } }
        public double FirstWinRate { get { return Decided == 0 ? 0 : (double)FirstWins / Decided; } }

        public void Add(LevelMatchResult o)
        {
            Games += o.Games; AWins += o.AWins; BWins += o.BWins; Draws += o.Draws; FirstWins += o.FirstWins; Decided += o.Decided; Turns += o.Turns;
            AFirstGames += o.AFirstGames; AFirstWins += o.AFirstWins; ASecondGames += o.ASecondGames; ASecondWins += o.ASecondWins;
        }
    }

    /// <summary>MC-20261223-02: 段階の強さの測定。level が null の側は段階を入れる前の CPU。</summary>
    public static class LevelMatch
    {
        static CpuPlayer Make(int seat, CpuLevel? level) { return level.HasValue ? new CpuPlayer(seat, level.Value) : new CpuPlayer(seat); }

        /// <summary>
        /// デッキの組（deckX, deckY）と seed 1 つにつき 4 戦する：A がどちらのデッキを持つか × A が先攻か後攻か。
        /// デッキの相性と先攻・後攻の差が A と B で打ち消し合う。
        /// </summary>
        public static LevelMatchResult PlayBlock(CpuLevel? a, CpuLevel? b, IList<string> deckX, IList<string> deckY, int seed)
        {
            var res = new LevelMatchResult();
            for (int k = 0; k < 4; k++)
            {
                int seatA = k & 1, first = k >> 1, hits = 0; // 席 0 が deckX、席 1 が deckY
                var players = new CpuPlayer[2];
                players[seatA] = Make(seatA, a);
                players[1 - seatA] = Make(1 - seatA, b);
                var s = SimGame.PlayOne(seed, deckX, deckY, first, ref hits, null, players);
                bool aFirst = first == seatA;
                res.Games++; res.Turns += s.TurnNumber;
                if (aFirst) res.AFirstGames++; else res.ASecondGames++;
                if (s.Winner < 0) { res.Draws++; continue; }
                res.Decided++;
                if (s.Winner == first) res.FirstWins++;
                if (s.Winner != seatA) { res.BWins++; continue; }
                res.AWins++;
                if (aFirst) res.AFirstWins++; else res.ASecondWins++;
            }
            return res;
        }
    }
}
