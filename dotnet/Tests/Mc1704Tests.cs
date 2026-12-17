using System;
using System.Linq;
using MiraesChronicle.AI;
using MiraesChronicle.Core;

namespace MiraesChronicle.Tests
{
    /// <summary>
    /// MC-20261217-04 先攻補償 C1：後攻は自分の第 1 ターン（通算 2 手番目）の開始時、通常ドローの直後・
    /// 交錯の選択と開始時誘発の前に、追加で 1 枚引く（そのターンは計 2 枚）。先攻と 2 ターン目以降は通常どおり。
    /// </summary>
    static partial class Program
    {
        static int DrawsOf(System.Collections.Generic.IEnumerable<GameEvent> events, int player)
        {
            return events.Count(e => e.Type == EventType.CardDrawn && e.Player == player);
        }

        static GameEngine StartNoMulligan(int seed, int firstPlayer)
        {
            var g = new GameEngine();
            var d = DeckDefinitions.All[0].Cards;
            g.StartGame(seed, d, d, firstPlayer);
            for (int p = 0; p < 2; p++) Check(g.Apply(GameAction.Mulligan(p, Array.Empty<int>())).Ok, "交換なし");
            Check(!g.State.InMulligan, "マリガン終了");
            return g;
        }

        static void RunMc1704Tests()
        {
            foreach (int first in new[] { 0, 1 })
            {
                int f = first, second = 1 - first;
                T("MC1704 C1 後攻は第1ターンに計2枚引く・先攻は初回ドローなし（先攻 P" + f + "）", () =>
                {
                    var g = StartNoMulligan(4100 + f, f);
                    Eq(f, g.State.Active, "先攻が手番");
                    Eq(Rules.StartingHand, g.State.Players[f].Hand.Count, "先攻の初回は引かない（追加もなし）");
                    var r = g.Apply(GameAction.EndTurn(f));
                    Check(r.Ok, "先攻のターン終了");
                    Eq(2, g.State.TurnNumber, "通算2手番目");
                    Eq(2, DrawsOf(r.Events, second), "後攻の第1ターンは通常1枚＋追加1枚");
                    Eq(0, DrawsOf(r.Events, f), "先攻側は引かない");
                    Eq(Rules.StartingHand + 2, g.State.Players[second].Hand.Count, "後攻の手札");
                    Eq(Rules.DeckSize - Rules.StartingHand - 2, g.State.Players[second].Deck.Count, "後攻の山札");
                });
                T("MC1704 C1 2ターン目以降は先攻・後攻とも1枚（先攻 P" + f + "）", () =>
                {
                    var g = StartNoMulligan(4200 + f, f);
                    g.Apply(GameAction.EndTurn(f));
                    for (int turn = 3; turn <= 8; turn++)
                    {
                        int active = g.State.Active;
                        var r = g.Apply(GameAction.EndTurn(active));
                        Check(r.Ok, "ターン終了 " + turn);
                        if (g.State.IsOver) break;
                        Eq(turn, g.State.TurnNumber, "手番");
                        int now = g.State.Active;
                        Eq(1, DrawsOf(r.Events, now), "手番 " + turn + " は1枚");
                        Eq(0, DrawsOf(r.Events, 1 - now), "相手は引かない " + turn);
                    }
                });
            }

            T("MC1704 C1 追加ドローは通常ドローの直後・交錯の選択より前", () =>
            {
                var b = new B();
                b.S.TurnNumber = 1; b.S.Active = 0; b.S.FirstPlayer = 0;
                b.S.FusionGauge = 6; // 交錯
                var g = b.E();
                var r = g.Apply(GameAction.EndTurn(0));
                Check(r.Ok, "ターン終了");
                var ev = r.Events;
                int started = ev.FindIndex(e => e.Type == EventType.TurnStarted && e.Player == 1);
                int draft = ev.FindIndex(e => e.Type == EventType.DraftOffered && e.Player == 1);
                var draws = Enumerable.Range(0, ev.Count).Where(i => ev[i].Type == EventType.CardDrawn && ev[i].Player == 1).ToList();
                Check(started >= 0 && draft >= 0, "手番開始と交錯の提示がある");
                Eq(2, draws.Count, "交錯の提示までに2枚");
                Check(draws.All(i => i > started && i < draft), "2枚とも手番開始の後・交錯の提示の前");
                Eq(10 - 2, g.State.Players[1].Deck.Count, "山札から2枚");
            });

            T("MC1704 C1 追加ドローで山札が尽きたら山札切れの敗北", () =>
            {
                var b = new B();
                b.S.TurnNumber = 1; b.S.Active = 0; b.S.FirstPlayer = 0;
                var deck1 = b.S.Players[1].Deck;
                deck1.RemoveRange(1, deck1.Count - 1); // 山札 1 枚：通常ドローは引けて追加ドローで尽きる
                var g = b.E();
                var r = g.Apply(GameAction.EndTurn(0));
                Check(r.Ok, "ターン終了");
                Eq(1, DrawsOf(r.Events, 1), "通常ドローの1枚だけ引けた");
                Check(g.State.IsOver, "終局");
                Eq(0, g.State.Winner, "先攻の勝ち");
                Eq(GameOverReason.DeckOut, g.State.OverReason, "山札切れ");
            });

            T("MC1704 C1 先攻の2回目の手番（通算3手番目）には追加なし", () =>
            {
                var b = new B();
                b.S.TurnNumber = 2; b.S.Active = 1; b.S.FirstPlayer = 0;
                var g = b.E();
                var r = g.Apply(GameAction.EndTurn(1));
                Check(r.Ok, "ターン終了");
                Eq(1, DrawsOf(r.Events, 0), "先攻の2ターン目は1枚");
            });

            T("MC1704 C1 CPU が後攻でも追加ドローする", () =>
            {
                var g = StartNoMulligan(4300, 0);
                var cpu0 = new CpuPlayer(0);
                int guard = 0;
                // 先攻（P0）の手番を CPU の判断で最後まで進め、後攻 CPU（P1）の第 1 ターン開始を見る
                var drawsP1 = 0;
                while (g.State.Active == 0 && !g.State.IsOver && guard++ < 200)
                {
                    var r = g.Apply(cpu0.Decide(g));
                    Check(r.Ok, "先攻の操作 " + r.Reason);
                    drawsP1 += DrawsOf(r.Events, 1);
                }
                Check(!g.State.IsOver && g.State.Active == 1, "後攻の手番へ");
                Eq(2, drawsP1, "後攻 CPU の第1ターンは2枚");
                var cpu = new CpuPlayer(1);
                while (g.State.Active == 1 && !g.State.IsOver && guard++ < 400)
                    Check(g.Apply(cpu.Decide(g)).Ok, "後攻 CPU の操作");
            });
        }
    }
}
