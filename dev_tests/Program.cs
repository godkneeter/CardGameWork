using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using MiraesChronicle.AI;
using MiraesChronicle.Core;
using MiraesChronicle.Core.Interaction;
using MiraesChronicle.Core.Presentation;

namespace MiraesChronicle.Tests
{
    /// <summary>テスト用の状態ビルダー。</summary>
    sealed class B
    {
        public GameState S = new GameState();
        public B(int active = 0)
        {
            S.Players[0] = new PlayerState { Index = 0 };
            S.Players[1] = new PlayerState { Index = 1 };
            S.Active = active; S.FirstPlayer = 0; S.TurnNumber = 3;
            for (int p = 0; p < 2; p++) for (int i = 0; i < 10; i++) Deck(p, "old_golem");
        }
        CardInstance New(int p, string id, Zone z) { return new CardInstance { Id = S.NextInstanceId++, Def = CardDatabase.Get(id), Owner = p, Zone = z }; }
        public CardInstance Hand(int p, string id) { var c = New(p, id, Zone.Hand); S.Players[p].Hand.Add(c); return c; }
        public CardInstance Energy(int p, string id, bool tapped = false) { var c = New(p, id, Zone.Energy); c.Tapped = tapped; S.Players[p].Energy.Add(c); return c; }
        public CardInstance Unit(int p, string id, bool sick = false, bool tapped = false) { var c = New(p, id, Zone.Battle); c.Sick = sick; c.Tapped = tapped; c.EnterOrder = ++S.EnterCounter; S.Players[p].Battle.Add(c); return c; }
        public CardInstance Deck(int p, string id) { var c = New(p, id, Zone.Deck); S.Players[p].Deck.Add(c); return c; }
        public void Energies(int p, string id, int n) { for (int i = 0; i < n; i++) Energy(p, id); }
        public GameEngine E() { return GameEngine.FromState(S); }
    }

    static class Program
    {
        static int passed, failed;
        static readonly List<string> failures = new List<string>();

        static void Check(bool cond, string msg)
        {
            if (!cond) throw new Exception("ASSERT: " + msg);
        }
        static void Eq<T>(T expected, T actual, string msg)
        {
            if (!EqualityComparer<T>.Default.Equals(expected, actual)) throw new Exception("ASSERT " + msg + ": expected " + expected + " got " + actual);
        }

        static void T(string name, Action body)
        {
            try { body(); passed++; }
            catch (Exception ex) { failed++; failures.Add(name + " :: " + ex.Message); }
        }

        static int Main(string[] args)
        {
            int simGames = args.Length > 0 ? int.Parse(args[0]) : 400;
            RunUnitTests();
            RunDeckTests();
            Console.WriteLine("Unit tests: passed " + passed + ", failed " + failed);
            foreach (var f in failures) Console.WriteLine("  FAIL " + f);
            int simFail = RunSimulation(simGames);
            int deckSimFail = RunDeckSimulation();
            return (failed == 0 && simFail == 0 && deckSimFail == 0) ? 0 : 1;
        }

        // =====================================================================
        static void RunUnitTests()
        {
            T("DATA-01 card db valid", () => { var e = CardDatabase.Validate(); Check(e.Count == 0, string.Join(",", e)); Eq(53, CardDatabase.All.Count, "card count incl token"); });
            T("DATA-02 decks valid", () => { var e = DeckDefinitions.Validate(); Check(e.Count == 0, string.Join(",", e)); Eq(4, DeckDefinitions.All.Count, "decks"); foreach (var d in DeckDefinitions.All) Eq(40, d.Cards.Count, d.Id); });
            T("DATA-03 rules text for all", () => { foreach (var c in CardDatabase.All) { var t = c.RulesText; Check(t != null, c.Id); foreach (char ch in t) Check(ch < 0xD800 || ch > 0xDFFF, "no emoji/surrogate " + c.Id); } });

            T("SET-01 start hands", () =>
            {
                var g = new GameEngine();
                var d = DeckDefinitions.All[0].Cards;
                g.StartGame(123, d, d, 0);
                Eq(Rules.StartingHand, g.State.Players[0].Hand.Count, "first player hand (no draw)");
                Eq(Rules.DeckSize - Rules.StartingHand, g.State.Players[0].Deck.Count, "deck"); Eq(Rules.DeckSize - Rules.StartingHand, g.State.Players[1].Deck.Count, "deck p1");
                Eq(0, g.State.Active, "active");
                g.Apply(GameAction.EndTurn(0));
                Eq(Rules.StartingHand + 2, g.State.Players[1].Hand.Count, "second player draws 2");
                g.Apply(GameAction.EndTurn(1));
                Eq(Rules.StartingHand + 1, g.State.Players[0].Hand.Count, "first player draws 1 on turn 2");
            });
            T("SET-02 deterministic seed", () =>
            {
                var d = DeckDefinitions.All[1].Cards;
                var a = new GameEngine(); a.StartGame(77, d, d);
                var b = new GameEngine(); b.StartGame(77, d, d);
                Eq(a.State.FirstPlayer, b.State.FirstPlayer, "first");
                Check(a.State.Players[0].Hand.Select(c => c.Def.Id).SequenceEqual(b.State.Players[0].Hand.Select(c => c.Def.Id)), "same hand");
            });

            T("CHG-01 charge once per turn", () =>
            {
                var b = new B(); var h1 = b.Hand(0, "fire_imp"); var h2 = b.Hand(0, "squire"); var g = b.E();
                Check(g.Apply(GameAction.Charge(0, h1.Id)).Ok, "first charge");
                Eq(1, g.State.Players[0].Energy.Count, "energy");
                Check(!g.State.Players[0].Energy[0].Tapped, "untapped");
                var r = g.Apply(GameAction.Charge(0, h2.Id));
                Check(!r.Ok && r.Reason == FailReason.AlreadyCharged, "second charge refused");
            });
            T("CHG-02 charged energy usable same turn", () =>
            {
                var b = new B(); var h1 = b.Hand(0, "squire"); var imp = b.Hand(0, "fire_imp"); var g = b.E();
                g.Apply(GameAction.Charge(0, h1.Id));
                Eq(FailReason.NeedColor, g.CheckPlay(0, imp.Id), "light energy cannot pay fire");
                var b2 = new B(); var f = b2.Hand(0, "flame_bolt"); var imp2 = b2.Hand(0, "fire_imp"); var g2 = b2.E();
                g2.Apply(GameAction.Charge(0, f.Id));
                Check(g2.Apply(GameAction.Play(0, imp2.Id, Target.None)).Ok, "play with charged energy");
            });

            T("COST-01 not enough energy", () =>
            {
                var b = new B(); b.Energies(0, "fire_imp", 2); var c = b.Hand(0, "berserker"); var g = b.E();
                int sh; Eq(FailReason.NotEnoughEnergy, g.CheckPlay(0, c.Id, out sh), "reason"); Eq(1, sh, "shortage");
            });
            T("COST-02 neutral energy does not satisfy color", () =>
            {
                var b = new B(); b.Energies(0, "old_golem", 3); var c = b.Hand(0, "fire_imp"); var g = b.E();
                Eq(FailReason.NeedColor, g.CheckPlay(0, c.Id), "neutral can't pay fire");
                var n = b.Hand(0, "watchdog"); Eq(FailReason.None, g.CheckPlay(0, n.Id), "neutral card playable");
            });
            T("COST-08 payment algorithm", () =>
            {
                var b = new B();
                var n1 = b.Energy(0, "old_golem"); var f1 = b.Energy(0, "fire_imp"); var f2 = b.Energy(0, "fire_imp"); var w1 = b.Energy(0, "wave_sprite");
                var c = b.Hand(0, "flame_bolt"); var g = b.E();
                var pay = EnergyPayment.Choose(g.State.Players[0], c.Def, c.Id);
                Eq(2, pay.Count, "count");
                Check(pay.Contains(f1) && pay.Contains(n1), "fire(lowest id) + neutral tapped");
            });
            T("COST-09 keep color variety", () =>
            {
                var b = new B();
                var f1 = b.Energy(0, "fire_imp"); var f2 = b.Energy(0, "fire_imp"); var w1 = b.Energy(0, "wave_sprite"); var f3 = b.Energy(0, "fire_imp");
                var c = b.Hand(0, "berserker"); b.Hand(0, "tide_scholar"); var g = b.E();
                var pay = EnergyPayment.Choose(g.State.Players[0], c.Def, c.Id);
                Check(!pay.Contains(w1), "water kept for water card in hand");
                Check(g.Apply(GameAction.Play(0, c.Id, Target.None)).Ok, "play");
                Eq(1, g.State.Players[0].UntappedEnergyOf(CardColor.Water), "water untapped");
            });
            T("COST-10 board full", () =>
            {
                var b = new B(); b.Energies(0, "fire_imp", 5); for (int i = 0; i < 5; i++) b.Unit(0, "squirrel"); var c = b.Hand(0, "fire_imp"); var r = b.Hand(0, "rally_call"); b.Energy(0, "squire"); var g = b.E();
                Eq(FailReason.BoardFull, g.CheckPlay(0, c.Id), "board full");
                Eq(FailReason.None, g.CheckPlay(0, r.Id), "token spell still playable");
            });

            T("ATK-01 summoning sickness & haste", () =>
            {
                var b = new B(); b.Energies(0, "fire_imp", 3); var s = b.Hand(0, "powder_boy"); var h = b.Hand(0, "fire_imp"); var g = b.E();
                g.Apply(GameAction.Play(0, s.Id, Target.None)); g.Apply(GameAction.Play(0, h.Id, Target.None));
                Eq(FailReason.SummoningSick, g.CheckAttacker(0, s.Id), "sick");
                Eq(FailReason.None, g.CheckAttacker(0, h.Id), "haste");
            });
            T("ATK-02 guard restricts and works while tapped", () =>
            {
                var b = new B(); var a = b.Unit(0, "old_golem"); var gd = b.Unit(1, "squire", false, true); var o = b.Unit(1, "squirrel"); var g = b.E();
                Eq(FailReason.MustAttackGuard, g.CheckAttack(0, a.Id, Target.ToPlayer(1)), "player blocked");
                Eq(FailReason.MustAttackGuard, g.CheckAttack(0, a.Id, Target.ToUnit(o.Id, 1)), "non-guard blocked");
                Eq(FailReason.None, g.CheckAttack(0, a.Id, Target.ToUnit(gd.Id, 1)), "tapped guard attackable");
                Eq(1, g.GetAttackTargets(0, a.Id).Count, "only guard listed");
            });
            T("ATK-03 combat simultaneous & tapped defender counterattacks", () =>
            {
                var b = new B(); var a = b.Unit(0, "old_golem"); var d = b.Unit(1, "berserker", false, true); var g = b.E();
                g.Apply(GameAction.Attack(0, a.Id, Target.ToUnit(d.Id, 1)));
                Eq(0, g.State.Players[1].Battle.Count, "defender died");
                Eq(0, g.State.Players[0].Battle.Count, "attacker 3/3 takes 3 and dies too");
            });
            T("ATK-04 attack player & tap", () =>
            {
                var b = new B(); var a = b.Unit(0, "old_golem"); var g = b.E();
                g.Apply(GameAction.Attack(0, a.Id, Target.ToPlayer(1)));
                Eq(17, g.State.Players[1].Life, "life");
                Eq(FailReason.AlreadyAttacked, g.CheckAttacker(0, a.Id), "tapped");
            });
            T("KW-01 lifesteal heal capped", () =>
            {
                var b = new B(); var a = b.Unit(0, "white_knight"); b.S.Players[0].Life = 18; var g = b.E();
                var r = g.Apply(GameAction.Attack(0, a.Id, Target.ToPlayer(1)));
                Eq(20, g.State.Players[0].Life, "cap 20");
                var heal = r.Events.First(e => e.Type == EventType.PlayerHealed); Eq(2, heal.Amount, "actual healed");
            });
            T("KW-02 pierce excess", () =>
            {
                var b = new B(); var a = b.Unit(0, "mercenary"); var d = b.Unit(1, "squirrel"); var g = b.E();
                g.Apply(GameAction.Attack(0, a.Id, Target.ToUnit(d.Id, 1)));
                Eq(17, g.State.Players[1].Life, "4-1=3 pierce");
            });
            T("KW-03 defender lifesteal", () =>
            {
                var b = new B(); var a = b.Unit(0, "old_golem"); var d = b.Unit(1, "white_knight"); b.S.Players[1].Life = 10; var g = b.E();
                g.Apply(GameAction.Attack(0, a.Id, Target.ToUnit(d.Id, 1)));
                Eq(13, g.State.Players[1].Life, "defender heals 3");
            });

            T("EFF-01 targeted spell needs target", () =>
            {
                var b = new B(); b.Energies(0, "squire", 4); var j = b.Hand(0, "judgment_light"); b.Unit(1, "lava_giant"); var g = b.E();
                Eq(FailReason.NoValidTarget, g.CheckPlay(0, j.Id), "atk 6 not valid for <=4");
                var small = b.Unit(1, "squirrel");
                Eq(FailReason.None, g.CheckPlay(0, j.Id), "now valid");
                Eq(1, g.GetValidTargets(0, j.Id).Count, "only small");
                Check(g.Apply(GameAction.Play(0, j.Id, Target.ToUnit(small.Id, 1))).Ok, "destroy");
                Eq(1, g.State.Players[1].Battle.Count, "one left");
            });
            T("EFF-02 enter effect fizzles without target", () =>
            {
                var b = new B(); b.Energies(0, "fire_imp", 3); var c = b.Hand(0, "flamethrower"); var g = b.E();
                Eq(FailReason.None, g.CheckPlay(0, c.Id), "unit playable without targets");
                var r = g.Apply(GameAction.Play(0, c.Id, Target.None));
                Check(r.Ok, "ok"); Check(r.Events.Any(e => e.Type == EventType.EffectFizzled), "fizzled");
            });
            T("EFF-03 AnyOtherUnit excludes self", () =>
            {
                var b = new B(); b.Energies(0, "wave_sprite", 4); var c = b.Hand(0, "torrent_swordsman"); var g = b.E();
                Eq(0, g.GetValidTargets(0, c.Id).Count, "no other units");
                var e = b.Unit(1, "squirrel");
                Eq(1, g.GetValidTargets(0, c.Id).Count, "enemy only");
                g.Apply(GameAction.Play(0, c.Id, Target.ToUnit(e.Id, 1)));
                Eq(0, g.State.Players[1].Battle.Count, "bounced");
                Check(g.State.Players[1].Hand.Any(x => x.Id == e.Id), "in hand");
            });
            T("EFF-04 bounce token vanishes, overflow to graveyard", () =>
            {
                var b = new B(); b.Energies(0, "wave_sprite", 4); var w = b.Hand(0, "whirlpool"); var w2 = b.Hand(0, "whirlpool");
                var tok = b.Unit(1, "soldier"); var big = b.Unit(1, "lava_giant");
                for (int i = 0; i < 10; i++) b.Hand(1, "squirrel");
                var g = b.E();
                g.Apply(GameAction.Play(0, w.Id, Target.ToUnit(tok.Id, 1)));
                Check(g.State.Find(tok.Id) == null, "token gone");
                g.Apply(GameAction.Play(0, w2.Id, Target.ToUnit(big.Id, 1)));
                Check(g.State.Players[1].Graveyard.Any(x => x.Id == big.Id), "overflow to graveyard");
            });
            T("EFF-05 effect draw on empty deck does not lose", () =>
            {
                var b = new B(); b.Energies(0, "wave_sprite", 3); var k = b.Hand(0, "knowledge_spring"); b.S.Players[0].Deck.Clear(); b.Deck(0, "squirrel"); var g = b.E();
                g.Apply(GameAction.Play(0, k.Id, Target.None));
                Check(!g.State.IsOver, "not over");
                Eq(0, g.State.Players[0].Deck.Count, "deck empty");
            });
            T("EFF-06 deck out at draw phase loses", () =>
            {
                var b = new B(); b.S.Players[1].Deck.Clear(); var g = b.E();
                g.Apply(GameAction.EndTurn(0));
                Check(g.State.IsOver, "over"); Eq(0, g.State.Winner, "p0 wins"); Eq(GameOverReason.DeckOut, g.State.OverReason, "reason");
            });
            T("EFF-07 heal cap & draw", () =>
            {
                var b = new B(); b.Energies(0, "squire", 2); var h = b.Hand(0, "healing_prayer"); b.S.Players[0].Life = 19; var g = b.E();
                g.Apply(GameAction.Play(0, h.Id, Target.None));
                Eq(20, g.State.Players[0].Life, "cap"); Eq(1, g.State.Players[0].Hand.Count, "drew 1");
            });
            T("EFF-08 boost puts tapped energy", () =>
            {
                var b = new B(); b.Energies(0, "squirrel", 2); var h = b.Hand(0, "harvest_prayer"); var g = b.E();
                g.Apply(GameAction.Play(0, h.Id, Target.None));
                Eq(3, g.State.Players[0].Energy.Count, "3 energy"); Eq(0, g.State.Players[0].UntappedEnergy, "all tapped");
            });
            T("EFF-09 summon limited by board", () =>
            {
                var b = new B(); b.Energies(0, "squire", 4); for (int i = 0; i < 3; i++) b.Unit(0, "squirrel"); var r = b.Hand(0, "rally_call"); var g = b.E();
                g.Apply(GameAction.Play(0, r.Id, Target.None));
                Eq(5, g.State.Players[0].Battle.Count, "only 2 summoned");
            });
            T("EFF-10 buff permanent and kills check uses current atk", () =>
            {
                var b = new B(); b.Energies(0, "squirrel", 2); var gg = b.Hand(0, "giant_growth"); var u = b.Unit(0, "squirrel"); var g = b.E();
                g.Apply(GameAction.Play(0, gg.Id, Target.ToUnit(u.Id, 0)));
                Eq(5, u.Atk, "atk"); Eq(4, u.Health, "hp");
                var b2 = new B(1); b2.Energies(1, "squire", 4); var j = b2.Hand(1, "judgment_light"); var u2 = b2.Unit(0, "squirrel"); u2.AtkBuff = 3; var g2 = b2.E();
                Eq(FailReason.NoValidTarget, g2.CheckPlay(1, j.Id), "buffed atk 5 not destroyable");
            });

            T("END-01 simultaneous zero life is draw", () =>
            {
                var b = new B(); b.Energies(0, "wave_sprite", 5); var m = b.Hand(0, "maelstrom");
                b.Unit(0, "powder_boy"); b.Unit(1, "powder_boy");
                b.S.Players[0].Life = 2; b.S.Players[1].Life = 2; var g = b.E();
                g.Apply(GameAction.Play(0, m.Id, Target.None));
                // 両方の火薬小僧が破壊 → 破壊時ダメージ: p0 の小僧が先に解決して p1 が 0 → 即終了
                Check(g.State.IsOver, "over"); Eq(0, g.State.Winner, "active side trigger resolves first");
            });
            T("END-02 life check before destroy trigger", () =>
            {
                var b = new B(); var a = b.Unit(0, "lava_giant"); var ang = b.Unit(1, "guardian_angel"); b.S.Players[1].Life = 1; var g = b.E();
                g.Apply(GameAction.Attack(0, a.Id, Target.ToUnit(ang.Id, 1)));
                Check(g.State.IsOver, "pierce 1 kills"); Eq(0, g.State.Winner, "angel heal not applied");
            });
            T("END-03 draw via mutual lethal", () =>
            {
                var b = new B(); var a = b.Unit(0, "white_knight"); b.S.Players[0].Life = 1; b.S.Players[1].Life = 3;
                var g = b.E();
                // 炎上で両者 0 にはできないので、直接状態を作る: 全ユニットダメージで両プレイヤーの破壊時
                var b2 = new B(); b2.Energies(0, "wave_sprite", 5); var m = b2.Hand(0, "maelstrom");
                b2.S.Players[0].Life = 0; // 異常状態からでも StateCheck は引き分け
                b2.S.Players[1].Life = 0;
                var g2 = b2.E(); g2.Apply(GameAction.Play(0, m.Id, Target.None));
                Check(g2.State.IsOver && g2.State.Winner == -1 && g2.State.OverReason == GameOverReason.Draw, "draw");
            });
            T("END-04 concede any time", () =>
            {
                var b = new B(); var g = b.E();
                Check(g.Apply(GameAction.Concede(1)).Ok, "ok"); Eq(0, g.State.Winner, "winner");
            });
            T("END-05 turn limit draw", () =>
            {
                var b = new B(); b.S.TurnNumber = Rules.TurnLimit; var g = b.E();
                g.Apply(GameAction.EndTurn(0));
                Check(g.State.IsOver && g.State.OverReason == GameOverReason.TurnLimit, "turn limit");
            });
            T("END-06 no events after game over", () =>
            {
                var b = new B(); var a = b.Unit(0, "old_golem"); b.S.Players[1].Life = 3; var g = b.E();
                var r = g.Apply(GameAction.Attack(0, a.Id, Target.ToPlayer(1)));
                Eq(EventType.GameOver, r.Events.Last().Type, "last event GameOver");
                Check(!g.Apply(GameAction.EndTurn(0)).Ok, "rejected after over");
            });
            T("LIM-01 action limit", () =>
            {
                var b = new B(); b.S.ActionsThisTurn = Rules.ActionLimitPerTurn; var c = b.Hand(0, "squirrel"); var g = b.E();
                Eq(FailReason.ActionLimit, g.CheckCharge(0, c.Id), "limit");
                Eq(1, g.GetLegalActions(0).Count, "only end turn");
            });

            T("ISM-01 hand -> menu -> target -> submit", () =>
            {
                var b = new B(); b.Energies(0, "fire_imp", 2); var f = b.Hand(0, "flame_bolt"); var e = b.Unit(1, "squirrel"); var g = b.E();
                var m = new InteractionStateMachine(g, 0);
                Eq(UiState.Idle, m.State, "idle");
                m.ClickHandCard(f.Id); Eq(UiState.CardMenu, m.State, "menu");
                Check(m.UseBlockReason() == null, "usable");
                Check(m.ChooseUse() == null, "needs target"); Eq(UiState.Targeting, m.State, "targeting");
                Eq(2, m.Highlights.Count, "unit + player");
                var a = m.ClickPlayer(1); Check(a.HasValue && a.Value.Type == ActionType.Play, "submitted"); Eq(UiState.Busy, m.State, "busy");
                g.Apply(a.Value); m.Sync(); Eq(UiState.Idle, m.State, "back idle");
            });
            T("ISM-02 cancel keeps cost unpaid", () =>
            {
                var b = new B(); b.Energies(0, "fire_imp", 2); var f = b.Hand(0, "flame_bolt"); b.Unit(1, "squirrel"); var g = b.E();
                var m = new InteractionStateMachine(g, 0);
                m.ClickHandCard(f.Id); m.ChooseUse(); m.Cancel();
                Eq(UiState.Idle, m.State, "idle"); Eq(2, g.State.Players[0].UntappedEnergy, "unpaid");
            });
            T("ISM-03 attack select & guard toast", () =>
            {
                var b = new B(); var a = b.Unit(0, "old_golem"); b.Unit(1, "squire"); var o = b.Unit(1, "squirrel"); var g = b.E();
                var m = new InteractionStateMachine(g, 0);
                m.ClickUnit(a.Id, 0); Eq(UiState.AttackSelect, m.State, "attack select");
                var r = m.ClickUnit(o.Id, 1); Check(!r.HasValue, "blocked"); Check(m.Toast != null && m.Toast.Contains("守護"), "guard toast");
                m.ClickUnit(a.Id, 0); Eq(UiState.Idle, m.State, "reclick cancels");
            });
            T("ISM-04 CPU turn locks input", () =>
            {
                var b = new B(1); var c = b.Hand(0, "squirrel"); var g = b.E();
                var m = new InteractionStateMachine(g, 0);
                Eq(UiState.CpuTurn, m.State, "cpu turn"); m.ClickHandCard(c.Id); Eq(UiState.CpuTurn, m.State, "still locked");
                Check(!m.EndTurnPressed().HasValue, "no end turn");
            });
            T("ISM-05 optional enter target skip", () =>
            {
                var b = new B(); b.Energies(0, "fire_imp", 3); var c = b.Hand(0, "flamethrower"); b.Unit(1, "squirrel"); var g = b.E();
                var m = new InteractionStateMachine(g, 0);
                m.ClickHandCard(c.Id); m.ChooseUse(); Eq(UiState.Targeting, m.State, "targeting"); Check(m.TargetOptional, "optional");
                var a = m.SkipTarget(); Check(a.HasValue && a.Value.Target.IsNone, "skip");
                Check(g.Apply(a.Value).Ok, "applied");
            });
            T("ISM-06 sick unit toast", () =>
            {
                var b = new B(); var u = b.Unit(0, "squirrel", true); var g = b.E();
                var m = new InteractionStateMachine(g, 0);
                m.ClickUnit(u.Id, 0); Eq(UiState.Idle, m.State, "idle"); Check(m.Toast.Contains("召喚酔い"), "toast");
            });


            T("FUZZ-01 rejected actions do not change state", () =>
            {
                var rnd = new Random(5);
                var decks = DeckDefinitions.All;
                for (int gi = 0; gi < 40; gi++)
                {
                    var g = new GameEngine(); g.StartGame(900 + gi, decks[gi % 4].Cards, decks[(gi + 1) % 4].Cards);
                    var ai = new[] { new CpuPlayer(0), new CpuPlayer(1) };
                    int steps = 0;
                    while (!g.State.IsOver && steps++ < 3000)
                    {
                        // ランダムな（多くは不正な）行動を投げる
                        for (int k = 0; k < 5; k++)
                        {
                            var all = new List<int>();
                            foreach (var pl in g.State.Players) { foreach (var c in pl.Hand) all.Add(c.Id); foreach (var c in pl.Battle) all.Add(c.Id); foreach (var c in pl.Energy) all.Add(c.Id); }
                            int pid = rnd.Next(2);
                            int cid = all.Count > 0 ? all[rnd.Next(all.Count)] : 0;
                            Target t = rnd.Next(3) == 0 ? Target.None : rnd.Next(2) == 0 ? Target.ToPlayer(rnd.Next(2)) : Target.ToUnit(all.Count > 0 ? all[rnd.Next(all.Count)] : 0, rnd.Next(2));
                            var type = (ActionType)rnd.Next(3);
                            var act = new GameAction { Type = type, Player = pid, CardId = cid, Target = t };
                            string before = Fingerprint(g.State);
                            var r = g.Apply(act);
                            if (!r.Ok) { Eq(before, Fingerprint(g.State), "state changed by rejected " + act); Eq(0, r.Events.Count, "events on reject"); }
                            if (g.State.IsOver) break;
                        }
                        if (g.State.IsOver) break;
                        var a2 = ai[g.State.Active].Decide(g);
                        Check(g.Apply(a2).Ok, "ai action ok");
                    }
                }
            });
            T("EFF-11 hand overflow on draw goes to graveyard", () =>
            {
                var b = new B(1); for (int i = 0; i < 10; i++) b.Hand(0, "squirrel"); var g = b.E();
                int grave = g.State.Players[0].Graveyard.Count;
                var r = g.Apply(GameAction.EndTurn(1));
                Eq(10, g.State.Players[0].Hand.Count, "hand stays 10");
                Eq(grave + 1, g.State.Players[0].Graveyard.Count, "burned");
                Check(r.Events.Any(e => e.Type == EventType.HandOverflow), "event");
            });
            T("KW-04 lifesteal heal resolves after simultaneous damage", () =>
            {
                var b = new B(); var a = b.Unit(0, "white_knight"); var d = b.Unit(1, "berserker"); b.S.Players[0].Life = 10; var g = b.E();
                var r = g.Apply(GameAction.Attack(0, a.Id, Target.ToUnit(d.Id, 1)));
                int iDmg = r.Events.FindLastIndex(e => e.Type == EventType.UnitDamaged);
                int iHeal = r.Events.FindIndex(e => e.Type == EventType.PlayerHealed);
                Check(iHeal > iDmg, "heal after damage"); Eq(13, g.State.Players[0].Life, "healed by atk 3");
            });
            T("V3-01 extra charge allows second charge, capped at 2, resets", () =>
            {
                var b = new B(); b.Energies(0, "wave_sprite", 2); var t1 = b.Hand(0, "tidal_cycle"); var t2 = b.Hand(0, "mana_crystal");
                var h1 = b.Hand(0, "squirrel"); var h2 = b.Hand(0, "squirrel"); var h3 = b.Hand(0, "squirrel"); var g = b.E();
                Check(g.Apply(GameAction.Charge(0, h1.Id)).Ok, "1st");
                Eq(FailReason.AlreadyCharged, g.CheckCharge(0, h2.Id), "blocked");
                Check(g.Apply(GameAction.Play(0, t1.Id, Target.None)).Ok, "tidal");
                Eq(2, g.State.Players[0].ChargeAllowance, "allowance 2");
                Check(g.Apply(GameAction.Charge(0, h2.Id)).Ok, "2nd charge");
                Check(g.Apply(GameAction.Play(0, t2.Id, Target.None)).Ok, "crystal playable at cap");
                Eq(2, g.State.Players[0].ChargeAllowance, "capped");
                Eq(FailReason.AlreadyCharged, g.CheckCharge(0, h3.Id), "3rd blocked");
                g.Apply(GameAction.EndTurn(0)); g.Apply(GameAction.EndTurn(1));
                Eq(1, g.State.Players[0].ChargeAllowance, "reset allowance"); Eq(0, g.State.Players[0].ChargesUsed, "reset used");
            });
            T("V3-02 untap energy incl. own payment, demand priority", () =>
            {
                var b = new B(); var f1 = b.Energy(0, "fire_imp"); var w1 = b.Energy(0, "wave_sprite", true); var n1 = b.Energy(0, "old_golem", true);
                var fur = b.Hand(0, "furnace"); b.Hand(0, "tide_scholar"); var g = b.E();
                var r = g.Apply(GameAction.Play(0, fur.Id, Target.None)); Check(r.Ok, "furnace");
                Check(!w1.Tapped, "water untapped (demand, 0 untapped)");
                Check(!f1.Tapped, "own payment untapped");
                Check(n1.Tapped, "neutral stays tapped");
                Eq(2, r.Events.Count(e => e.Type == EventType.EnergyUntapped), "2 untap events");
            });
            T("V3-03 untap with nothing else tapped still playable", () =>
            {
                var b = new B(); b.Energy(0, "fire_imp"); var fur = b.Hand(0, "furnace"); var g = b.E();
                Check(g.Apply(GameAction.Play(0, fur.Id, Target.None)).Ok, "ok");
                Eq(1, g.State.Players[0].UntappedEnergy, "payment returned only");
            });
            T("V3-05 card texts for new effects", () =>
            {
                Check(CardDatabase.Get("tidal_cycle").RulesText.Contains("もう1回チャージできる"), "extra text");
                Check(CardDatabase.Get("deep_sage").RulesText.StartsWith("登場時：1枚ドロー。このターン"), "merged: " + CardDatabase.Get("deep_sage").RulesText);
                Check(CardDatabase.Get("furnace").RulesText.Contains("2枚アンタップする"), "untap text");
            });
            T("V3-06 ISM second charge reason", () =>
            {
                var b = new B(); var h1 = b.Hand(0, "squirrel"); var h2 = b.Hand(0, "squirrel"); var g = b.E();
                g.Apply(GameAction.Charge(0, h1.Id));
                var m = new InteractionStateMachine(g, 0); m.ClickHandCard(h2.Id);
                Check(m.ChargeBlockReason() != null && m.ChargeBlockReason().Contains("使い切った"), "reason");
            });
            T("V3-07 AI uses furnace only when it enables a play", () =>
            {
                var b = new B(); b.Energy(0, "fire_imp"); b.Energy(0, "fire_imp", true); var fur = b.Hand(0, "furnace"); b.Hand(0, "elder_oak");
                b.S.Players[0].ChargedThisTurn = true; var g = b.E();
                var a = new CpuPlayer(0).Decide(g); Check(!(a.Type == ActionType.Play && a.CardId == fur.Id), "no pointless furnace");
                var b2 = new B(); b2.Energy(0, "fire_imp"); b2.Energy(0, "fire_imp", true); var fur2 = b2.Hand(0, "furnace"); b2.Hand(0, "powder_boy");
                b2.S.Players[0].ChargedThisTurn = true; var g2 = b2.E();
                var a2 = new CpuPlayer(0).Decide(g2); Eq(fur2.Id, a2.CardId, "furnace enables powder boy");
            });
            T("AI-01 takes lethal", () =>
            {
                var b = new B(); var a = b.Unit(0, "old_golem"); b.Unit(0, "squirrel"); b.S.Players[1].Life = 3; b.Hand(0, "elder_oak"); b.S.Players[0].ChargedThisTurn = true; var g = b.E();
                var act = new CpuPlayer(0).Decide(g);
                Eq(ActionType.Attack, act.Type, "attack"); Eq(TargetKind.Player, act.Target.Kind, "face");
            });
            T("AI-02 does not peek opponent hand", () =>
            {
                var b = new B(); b.Energies(0, "fire_imp", 3); b.Hand(0, "berserker"); b.Hand(0, "flame_bolt"); b.Unit(1, "squirrel");
                b.Hand(1, "squirrel"); var g = b.E();
                var a1 = new CpuPlayer(0).Decide(g);
                var b2 = new B(); b2.Energies(0, "fire_imp", 3); b2.Hand(0, "berserker"); b2.Hand(0, "flame_bolt"); b2.Unit(1, "squirrel");
                b2.Hand(1, "volcanos"); var g2 = b2.E();
                var a2 = new CpuPlayer(0).Decide(g2);
                Eq(a1.ToString(), a2.ToString(), "same decision");
            });
            T("AI-03 charges when nothing to do", () =>
            {
                var b = new B(); b.Hand(0, "elder_oak"); b.Hand(0, "squirrel"); var g = b.E();
                var a = new CpuPlayer(0).Decide(g); Eq(ActionType.Charge, a.Type, "charge");
            });
        }

        // =====================================================================
        static int RunSimulation(int gamesPerPair)
        {
            var decks = DeckDefinitions.All;
            int n = decks.Count;
            var wins = new int[n, n]; var games = new int[n, n];
            int exceptions = 0, limitHits = 0, actionLimitHits = 0, firstWins = 0, decided = 0, draws = 0, over60 = 0, total = 0;
            long turnSum = 0; int deckOuts = 0; int emptyHandT6 = 0, t6Samples = 0;
            var sw = Stopwatch.StartNew();
            var played = new Dictionary<string, int>(); var charged = new Dictionary<string, int>();
            int seed = 1000;
            for (int i = 0; i < n; i++)
                for (int j = 0; j < n; j++)
                    for (int k = 0; k < gamesPerPair; k++)
                    {
                        seed++;
                        try
                        {
                            var g = new GameEngine();
                            var startEv = g.StartGame(seed, decks[i].Cards, decks[j].Cards);
                            var mirror = new BoardMirror(decks[i].Cards.Count, decks[j].Cards.Count);
                            foreach (var e0 in startEv) mirror.Apply(e0);
                            var d0 = mirror.Diff(g.State); if (d0 != "") throw new Exception("mirror diff at start: " + d0);
                            var ai = new[] { new CpuPlayer(0), new CpuPlayer(1) };
                            int guard = 0;
                            while (!g.State.IsOver)
                            {
                                if (++guard > 20000) throw new Exception("stuck");
                                var s = g.State;
                                if (s.ActionsThisTurn >= Rules.ActionLimitPerTurn) actionLimitHits++;
                                if (s.PlayerTurnOf(s.Active) == 6 && s.ActionsThisTurn == 0) { t6Samples++; if (s.ActivePlayer.Hand.Count == 0) emptyHandT6++; }
                                var a = ai[s.Active].Decide(g);
                                if (a.Type == ActionType.Play || a.Type == ActionType.Charge)
                                {
                                    var pc = s.Find(a.CardId);
                                    var dict = a.Type == ActionType.Play ? played : charged;
                                    if (pc != null) { int u; dict.TryGetValue(pc.Def.Id, out u); dict[pc.Def.Id] = u + 1; }
                                }
                                var r = g.Apply(a);
                                if (!r.Ok) throw new Exception("AI illegal action " + a + " reason " + r.Reason);
                                CheckInvariants(g.State, decks[i].Cards.Count + decks[j].Cards.Count);
                                foreach (var e1 in r.Events) mirror.Apply(e1);
                                var dd = mirror.Diff(g.State); if (dd != "") throw new Exception("mirror diff after " + a + ": " + dd);
                                if (g.State.IsOver && r.Events[r.Events.Count - 1].Type != EventType.GameOver) throw new Exception("GameOver not last event");
                            }
                            total++;
                            turnSum += g.State.TurnNumber;
                            if (g.State.TurnNumber > 60) over60++;
                            if (g.State.OverReason == GameOverReason.TurnLimit) limitHits++;
                            if (g.State.OverReason == GameOverReason.DeckOut) deckOuts++;
                            games[i, j]++;
                            if (g.State.Winner == 0) wins[i, j]++;
                            if (g.State.Winner >= 0) { decided++; if (g.State.Winner == g.State.FirstPlayer) firstWins++; } else draws++;
                        }
                        catch (Exception ex)
                        {
                            exceptions++;
                            if (exceptions <= 5) Console.WriteLine("  SIM EXCEPTION seed " + seed + ": " + ex.Message + "\n" + ex.StackTrace);
                        }
                    }
            Console.WriteLine();
            Console.WriteLine("===== 40-card decks =====");
            Console.WriteLine("Simulation: " + total + " games in " + sw.ElapsedMilliseconds + " ms");
            Console.WriteLine("  exceptions=" + exceptions + " turnLimit=" + limitHits + " actionLimitHits=" + actionLimitHits + " draws=" + draws + " deckOuts=" + deckOuts + " over60turns=" + over60);
            Console.WriteLine("  avg total turns=" + (total > 0 ? (double)turnSum / total : 0).ToString("F1") + "  first-player winrate=" + (decided > 0 ? 100.0 * firstWins / decided : 0).ToString("F1") + "%");
            Console.WriteLine("  empty hand at own turn 6: " + (t6Samples > 0 ? 100.0 * emptyHandT6 / t6Samples : 0).ToString("F1") + "%");
            Console.WriteLine("  Winrate of row deck (P0) vs column deck (P1):");
            Console.Write("  " + "".PadRight(14));
            for (int j = 0; j < n; j++) Console.Write(decks[j].Id.PadLeft(14));
            Console.WriteLine();
            for (int i = 0; i < n; i++)
            {
                Console.Write("  " + decks[i].Id.PadRight(14));
                for (int j = 0; j < n; j++) Console.Write(((games[i, j] > 0 ? 100.0 * wins[i, j] / games[i, j] : 0).ToString("F0") + "%").PadLeft(14));
                Console.WriteLine();
            }
            // デッキ総合（ミラー除く、両サイド）
            for (int i = 0; i < n; i++)
            {
                int w = 0, gm = 0;
                for (int j = 0; j < n; j++)
                {
                    if (i == j) continue;
                    w += wins[i, j]; gm += games[i, j];
                    w += games[j, i] - wins[j, i]; gm += games[j, i];
                }
                Console.WriteLine("  " + decks[i].Id.PadRight(14) + " overall " + (gm > 0 ? 100.0 * w / gm : 0).ToString("F1") + "%");
            }
            Console.Write("  usage played/charged:");
            foreach (var id in new[] { "ember_scout", "furnace", "tidal_cycle", "deep_sage", "earth_pulse", "root_keeper", "harvest_spirit", "guiding_light", "pilgrim_priest", "mana_crystal", "archive_keeper", "energy_golem", "harvest_prayer" })
            { int pl, ch; played.TryGetValue(id, out pl); charged.TryGetValue(id, out ch); Console.Write(" " + id + "=" + pl + "/" + ch); }
            Console.WriteLine();
            Console.WriteLine("  deckout rate=" + (total > 0 ? 100.0 * deckOuts / total : 0).ToString("F1") + "%");
            int fail = exceptions + limitHits + actionLimitHits;
            Console.WriteLine(fail == 0 ? "SIM PASS" : "SIM FAIL");
            return fail;
        }


        static string Fingerprint(GameState s)
        {
            var sb = new System.Text.StringBuilder();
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

        static void CheckInvariants(GameState s, int totalCards)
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
                total += ps.Deck.Count + ps.Hand.Count + ps.Energy.Count + ps.Graveyard.Count;
                foreach (var u in ps.Battle) if (!u.Def.IsToken) total++;
            }
            if (total != totalCards) throw new Exception("card conservation " + total);
        }

        // =====================================================================
        // v0.6 デッキ編集（DeckRules / UserDeckCodec / DeckSpec）— PROPOSAL_v0.6 §9.5
        // =====================================================================
        static readonly string IdeoSp = ((char)0x3000).ToString();
        static readonly string Bom = ((char)0xFEFF).ToString();
        static readonly string Emoji = char.ConvertFromUtf32(0x1F600); // サロゲートペア（2 char）

        /// <summary>(枚数, ID) の組からデッキを作る。</summary>
        static List<string> L(params object[] pairs)
        {
            var l = new List<string>();
            for (int i = 0; i < pairs.Length; i += 2) for (int k = 0; k < (int)pairs[i]; k++) l.Add((string)pairs[i + 1]);
            return l;
        }

        /// <summary>指定の属性ごとの枚数で、トークン以外を 3 枚ずつ（定義順）詰めたデッキ。</summary>
        static List<string> ByColor(int fire, int water, int nature, int light, int neutral)
        {
            var want = new[] { fire, water, nature, light, neutral };
            var l = new List<string>();
            for (int c = 0; c < 5; c++)
            {
                int left = want[c];
                foreach (var d in CardDatabase.All)
                {
                    if (left == 0) break;
                    if (d.IsToken || (int)d.Color != c) continue;
                    int k = Math.Min(Rules.MaxCopies, left);
                    for (int i = 0; i < k; i++) l.Add(d.Id);
                    left -= k;
                }
                if (left != 0) throw new Exception("ByColor: not enough cards of color " + c);
            }
            return l;
        }

        static int CountCode(DeckCheck c, DeckIssueCode code) { return c.Issues.Count(i => i.Code == code); }
        static DeckIssueItem One(DeckCheck c, DeckIssueCode code) { var l = c.Issues.Where(i => i.Code == code).ToList(); Eq(1, l.Count, "one " + code); return l[0]; }
        static List<string> P(int i) { return new List<string>(DeckDefinitions.All[i].Cards); }

        static string SampleFile()
        {
            return "ECD-DECKS\t1\n"
                 + "deck\tid1\tテスト\t1700000000000\n"
                 + "card\tfire_imp\t3\n"
                 + "card\tsquirrel\t2\n"
                 + "end\n";
        }

        static List<UserDeck> SampleDecks()
        {
            return new List<UserDeck>
            {
                new UserDeck { Id = "a1", Name = "灼熱の猛進（コピー）", Cards = new List<string>(DeckDefinitions.All[0].Cards), UpdatedMs = 1700000000123 },
                new UserDeck { Id = "b2", Name = "空 デッキ", Cards = new List<string>(), UpdatedMs = 0 },
                new UserDeck { Id = "c3", Name = "Mixed " + Emoji + "名", Cards = L(1, "volcanos", 3, "fire_imp", 1, "soldier", 4, "squirrel"), UpdatedMs = 42 },
                new UserDeck { Id = "d4", Name = "深緑", Cards = new List<string>(DeckDefinitions.All[3].Cards), UpdatedMs = long.MaxValue },
            };
        }

        static void SameDecks(IList<UserDeck> a, IList<UserDeck> b, bool sortA)
        {
            Eq(a.Count, b.Count, "deck count");
            for (int i = 0; i < a.Count; i++)
            {
                Eq(a[i].Id, b[i].Id, "id " + i); Eq(a[i].Name, b[i].Name, "name " + i); Eq(a[i].UpdatedMs, b[i].UpdatedMs, "ms " + i);
                var ca = new List<string>(a[i].Cards); if (sortA) ca.Sort(DeckRules.CanonicalOrder);
                Check(ca.SequenceEqual(b[i].Cards), "cards " + i + ": " + string.Join(",", b[i].Cards));
            }
        }

        static void RunDeckTests()
        {
            // ---------------- DeckRules
            T("DR-00 CardColor order", () =>
            {
                Eq(0, (int)CardColor.Fire, "fire"); Eq(1, (int)CardColor.Water, "water"); Eq(2, (int)CardColor.Nature, "nature");
                Eq(3, (int)CardColor.Light, "light"); Eq(4, (int)CardColor.Neutral, "neutral");
                Eq(30, Rules.DeckWarnMinCards, "c1"); Eq(6, Rules.ManyColorsMinPerColor, "c2"); Eq(5, Rules.LowColorMax, "c3");
                Eq(16, Rules.NeutralHeavyMin, "c4"); Eq(30, Rules.MaxUserDecks, "c5"); Eq(16, Rules.DeckNameMax, "c6");
            });
            T("DR-01 size 0/39/40/41", () =>
            {
                var c0 = DeckRules.Check(new List<string>());
                Check(!c0.IsValid, "0 invalid"); Eq(0, c0.Count, "count"); Eq(0, One(c0, DeckIssueCode.WrongSize).Value, "value"); Eq(0, c0.WarningCount, "no warn"); Eq(0.0, c0.AvgCost, "avg");
                Check(!DeckRules.Check(null).IsValid, "null invalid");
                var d39 = P(0); d39.RemoveAt(0);
                var c39 = DeckRules.Check(d39);
                Check(!c39.IsValid, "39 invalid"); Eq(1, c39.ErrorCount, "only size"); var w = One(c39, DeckIssueCode.WrongSize);
                Check(w.IsError && w.Text.StartsWith("エラー：") && w.Text.Contains("あと1枚"), w.Text); Eq(39, w.Value, "39");
                var c40 = DeckRules.Check(P(0)); Check(c40.IsValid, "40 valid"); Eq(0, c40.Issues.Count, "no issues");
                var d41 = P(1); d41.Add("blessing");
                var c41 = DeckRules.Check(d41);
                Check(!c41.IsValid, "41 invalid"); Eq(1, c41.ErrorCount, "only size"); Check(One(c41, DeckIssueCode.WrongSize).Text.Contains("1枚減らして"), "41 text");
            });
            T("DR-02 copies 3 ok / 4 ng", () =>
            {
                var d = P(0); Eq(3, DeckRules.CountOf(d, "fire_imp"), "preset has 3 imps"); Check(DeckRules.Check(d).IsValid, "3 ok");
                d[d.IndexOf("squirrel")] = "fire_imp";
                var c = DeckRules.Check(d); Check(!c.IsValid, "4 ng"); Eq(1, c.ErrorCount, "one error");
                var e = One(c, DeckIssueCode.TooManyCopies); Eq("fire_imp", e.CardId, "card"); Eq(4, e.Value, "4"); Check(e.Text.Contains("火花の小鬼") && e.Text.Contains("3枚まで"), e.Text);
            });
            T("DR-03 token", () =>
            {
                var d = P(0); d[0] = CardDatabase.SoldierToken;
                var c = DeckRules.Check(d); Check(!c.IsValid, "invalid"); Eq(1, c.ErrorCount, "one");
                var e = One(c, DeckIssueCode.Token); Eq("soldier", e.CardId, "id"); Check(e.Text.Contains("トークン"), e.Text);
                var d4 = L(4, "soldier"); var c4 = DeckRules.Check(d4); Eq(0, CountCode(c4, DeckIssueCode.TooManyCopies), "token not double-reported");
            });
            T("DR-04 unknown id", () =>
            {
                var d = P(0); d[0] = "no_such_card"; d[1] = null;
                var c = DeckRules.Check(d); Check(!c.IsValid, "invalid"); Eq(2, CountCode(c, DeckIssueCode.UnknownCard), "2 unknown");
                Check(c.Issues.Any(i => i.CardId == "no_such_card" && i.Text.Contains("no_such_card")), "text has id");
                Eq(38, c.ColorCounts.Sum(), "stats skip unknown"); Eq(38, c.Units + c.Spells, "u+s"); Eq(38, c.CostCurve.Sum(), "curve");
            });
            T("DR-05 W1/W2 boundaries and 29 cards", () =>
            {
                var d29 = ByColor(6, 6, 6, 2, 9); Eq(29, d29.Count, "29");
                var c29 = DeckRules.Check(d29); Eq(0, c29.WarningCount, "29 no warnings"); Eq(1, c29.ErrorCount, "size only");
                var d30 = ByColor(6, 6, 6, 2, 10);
                var c30 = DeckRules.Check(d30);
                Eq(1, CountCode(c30, DeckIssueCode.ManyColors), "W1 once"); Eq(3, One(c30, DeckIssueCode.ManyColors).Value, "3 colors");
                var w2 = One(c30, DeckIssueCode.LowColorCount); Eq(CardColor.Light, w2.Color, "light"); Eq(2, w2.Value, "2"); Check(!w2.IsError && w2.Text.StartsWith("注意：") && w2.Text.Contains("光属性が2枚"), w2.Text);
                Check(!One(c30, DeckIssueCode.ManyColors).Text.Contains("光"), "W1 does not count W2 color");
                // 5 枚は W2、6 枚は W2 でない（W1 と W2 は重ならない）
                var c5 = DeckRules.Check(ByColor(15, 15, 5, 0, 5)); Eq(1, CountCode(c5, DeckIssueCode.LowColorCount), "5 -> W2"); Eq(0, CountCode(c5, DeckIssueCode.ManyColors), "5 not many");
                var c6 = DeckRules.Check(ByColor(15, 15, 6, 0, 4)); Eq(0, CountCode(c6, DeckIssueCode.LowColorCount), "6 no W2"); Eq(1, CountCode(c6, DeckIssueCode.ManyColors), "6 many");
                Check(c6.IsValid && c5.IsValid, "warnings do not invalidate");
                foreach (var cc in new[] { c5, c6, c30 }) foreach (var col in new[] { CardColor.Fire, CardColor.Water, CardColor.Nature, CardColor.Light })
                        Check(!(cc.Issues.Any(i => i.Code == DeckIssueCode.LowColorCount && i.Color == col) && cc.ColorCount(col) >= 6), "no overlap");
                // 4 色均等 → W1 が 1 件だけ
                var c4 = DeckRules.Check(ByColor(10, 10, 10, 10, 0)); Eq(1, CountCode(c4, DeckIssueCode.ManyColors), "4 colors W1 once"); Eq(4, One(c4, DeckIssueCode.ManyColors).Value, "4"); Eq(1, c4.WarningCount, "only W1");
                // 2 色＋差し色 1 枚 → W2 だけ
                var dSplash = P(0); dSplash[dSplash.IndexOf("squirrel")] = "blessing";
                var cs = DeckRules.Check(dSplash); Eq(1, cs.WarningCount, "splash"); Eq(1, One(cs, DeckIssueCode.LowColorCount).Value, "1 light");
            });
            T("DR-06 W3 neutral and neutral not in W2", () =>
            {
                var c16 = DeckRules.Check(ByColor(12, 12, 0, 0, 16)); Eq(16, One(c16, DeckIssueCode.NeutralHeavy).Value, "16 -> W3");
                var c15 = DeckRules.Check(ByColor(13, 12, 0, 0, 15)); Eq(0, CountCode(c15, DeckIssueCode.NeutralHeavy), "15 no W3");
                var c21 = DeckRules.Check(ByColor(10, 9, 0, 0, 21)); Eq(1, CountCode(c21, DeckIssueCode.NeutralHeavy), "21");
                var c2 = DeckRules.Check(ByColor(19, 19, 0, 0, 2)); Eq(0, c2.WarningCount, "neutral 2 is fine"); Eq(2, c2.ColorCount(CardColor.Neutral), "count");
                var w15 = DeckRules.Check(ByColor(0, 0, 0, 0, 15)); Eq(0, w15.WarningCount, "15 cards: no warnings");
            });
            T("DR-07 CanAdd priority and texts", () =>
            {
                var full = P(0); // fire_imp ×3, 40 枚
                Eq(AddBlock.Token, DeckRules.CanAdd(full, "soldier"), "token first");
                Eq(AddBlock.UnknownCard, DeckRules.CanAdd(full, "nope"), "unknown before full");
                Eq(AddBlock.UnknownCard, DeckRules.CanAdd(full, null), "null");
                Eq(AddBlock.DeckFull, DeckRules.CanAdd(full, "fire_imp"), "full before max copies");
                Eq(AddBlock.DeckFull, DeckRules.CanAdd(full, "blessing"), "full");
                var d = P(0); d.RemoveAt(d.Count - 1);
                Eq(AddBlock.MaxCopies, DeckRules.CanAdd(d, "fire_imp"), "max copies");
                Eq(AddBlock.None, DeckRules.CanAdd(d, "blessing"), "ok");
                Eq(AddBlock.None, DeckRules.CanAdd(new List<string>(), "fire_imp"), "empty ok"); Eq(AddBlock.None, DeckRules.CanAdd(null, "fire_imp"), "null deck ok");
                Eq("デッキは40枚までです", DeckRules.AddBlockText(AddBlock.DeckFull), "t1"); Eq("同じカードは3枚までです", DeckRules.AddBlockText(AddBlock.MaxCopies), "t2");
                Eq("トークンはデッキに入れられません", DeckRules.AddBlockText(AddBlock.Token), "t3"); Eq("存在しないカードです", DeckRules.AddBlockText(AddBlock.UnknownCard), "t4"); Eq("", DeckRules.AddBlockText(AddBlock.None), "t5");
            });
            T("DR-08 CostCurve / Units / Spells / AvgCost", () =>
            {
                var c = DeckRules.Check(L(1, "soldier", 2, "fire_imp", 1, "flame_bolt", 1, "lava_giant", 1, "seraphina", 2, "volcanos", 1, "mana_crystal"));
                Check(c.CostCurve.SequenceEqual(new[] { 4, 1, 0, 0, 0, 1, 3 }), "curve " + string.Join(",", c.CostCurve));
                Eq(7, c.CostCurve.Length, "len"); Eq(5, c.ColorCounts.Length, "colors len");
                Eq(7, c.Units, "units"); Eq(2, c.Spells, "spells");
                Eq((0 + 1 + 1 + 2 + 6 + 7 + 8 + 8 + 1) / 9.0, c.AvgCost, "avg");
                Eq(2, c.ColorCount(CardColor.Neutral), "neutral incl token"); Eq(6, c.ColorCount(CardColor.Fire), "fire");
                var p = DeckRules.Check(P(0)); Eq(40, p.CostCurve.Sum(), "preset curve sum"); Eq(40, p.Units + p.Spells, "preset u+s");
            });
            T("DR-09 all presets valid with 0 warnings", () =>
            {
                foreach (var d in DeckDefinitions.All) { var c = DeckRules.Check(d.Cards); Check(c.IsValid, d.Id); Eq(0, c.Issues.Count, d.Id + " issues: " + string.Join(" / ", c.Issues.Select(i => i.Text))); }
                Eq(0, DeckDefinitions.Validate().Count, "Validate");
            });
            T("DR-10 TopColors / CanonicalOrder", () =>
            {
                var t = DeckRules.TopColors(L(3, "squire", 3, "fire_imp", 5, "wave_sprite", 3, "old_golem", 1, "nope"));
                Check(t.SequenceEqual(new[] { CardColor.Water, CardColor.Fire, CardColor.Light }), "top " + string.Join(",", t));
                Eq(0, DeckRules.TopColors(L(3, "old_golem")).Count, "neutral only");
                var l = new List<string> { "zzz", "squirrel", "fire_imp", "aaa", "soldier", "powder_boy" };
                l.Sort(DeckRules.CanonicalOrder);
                Check(l.SequenceEqual(new[] { "fire_imp", "powder_boy", "squirrel", "soldier", "aaa", "zzz" }), string.Join(",", l));
            });

            // ---------------- Codec
            T("CD-01 round trip", () =>
            {
                var decks = SampleDecks();
                var text = UserDeckCodec.Encode(decks);
                Check(text.StartsWith("ECD-DECKS\t1\n") && !text.Contains("\r"), "header/LF");
                Check(text.Contains("card\tfire_imp\t3\n"), "tab separated card line");
                var r = UserDeckCodec.Decode(text);
                Check(r.HeaderOk && !r.ReadOnly && !r.NeedsBackup, "ok"); Eq(0, r.SkippedLines, "skip"); Eq(0, r.DroppedUnknown, "unk");
                SameDecks(decks, r.Decks, true);
                Eq(UserDeckCodec.Encode(new List<UserDeck>()), "ECD-DECKS\t1\n", "empty list");
            });
            T("CD-02 save-load-save byte identical", () =>
            {
                var t1 = UserDeckCodec.Encode(SampleDecks());
                var t2 = UserDeckCodec.Encode(UserDeckCodec.Decode(t1).Decks);
                var b1 = new System.Text.UTF8Encoding(false).GetBytes(t1); var b2 = new System.Text.UTF8Encoding(false).GetBytes(t2);
                Check(b1.SequenceEqual(b2), "bytes differ");
                var t3 = UserDeckCodec.Encode(UserDeckCodec.Decode(t2).Decks); Eq(t2, t3, "stable");
            });
            T("CD-03 BOM / CRLF / no trailing newline", () =>
            {
                var baseR = UserDeckCodec.Decode(SampleFile());
                Eq(1, baseR.Decks.Count, "base"); Eq(5, baseR.Decks[0].Cards.Count, "5 cards"); Eq(1700000000000L, baseR.Decks[0].UpdatedMs, "ms");
                foreach (var variant in new[] { Bom + SampleFile(), SampleFile().Replace("\n", "\r\n"), Bom + SampleFile().Replace("\n", "\r\n").TrimEnd(), SampleFile().TrimEnd('\n') })
                {
                    var r = UserDeckCodec.Decode(variant);
                    Check(r.HeaderOk && !r.NeedsBackup, "ok"); SameDecks(baseR.Decks, r.Decks, false);
                }
            });
            T("CD-04 count edge cases", () =>
            {
                string t = "ECD-DECKS\t1\ndeck\tx\tA\t1\n"
                    + "card\tfire_imp\t-1\n" + "card\tsquirrel\t0\n" + "card\tberserker\tabc\n" + "card\tinferno\t+2\n" + "card\tmercenary\t3x\n" + "card\tvolcanos\t\n" + "card\tlava_giant\n"
                    + "card\tflame_bolt\t41\n" + "card\tpowder_boy\t99999999999999999999\n" + "card\twave_sprite\t2147483647\n" + "card\tsquire\t 2 \n" + "end\n";
                var r = UserDeckCodec.Decode(t);
                Eq(7, r.SkippedLines, "skipped"); Eq(3, r.ClampedCounts, "clamped"); Check(r.NeedsBackup, "backup");
                var c = r.Decks[0].Cards;
                Eq(40, DeckRules.CountOf(c, "flame_bolt"), "41->40"); Eq(40, DeckRules.CountOf(c, "powder_boy"), "huge->40"); Eq(40, DeckRules.CountOf(c, "wave_sprite"), "intmax->40");
                Eq(2, DeckRules.CountOf(c, "squire"), "spaces trimmed"); Eq(0, DeckRules.CountOf(c, "fire_imp"), "neg ignored"); Eq(0, DeckRules.CountOf(c, "inferno"), "+2 ignored");
                Eq(122, c.Count, "total");
            });
            T("CD-05 merge duplicate card rows / duplicate deck id", () =>
            {
                string t = "ECD-DECKS\t1\ndeck\tsame\tA\t1\ncard\tfire_imp\t2\ncard\tsquirrel\t1\ncard\tfire_imp\t1\nend\n"
                    + "deck\tsame\tB\t2\ncard\tfire_imp\t30\ncard\tfire_imp\t30\nend\n" + "deck\t\tC\t3\nend\n";
                int k = 0;
                var r = UserDeckCodec.Decode(t, () => "fixed" + (++k));
                Eq(3, r.Decks.Count, "3 decks"); Eq(3, DeckRules.CountOf(r.Decks[0].Cards, "fire_imp"), "merged");
                Check(r.Decks[0].Cards.SequenceEqual(new[] { "fire_imp", "fire_imp", "fire_imp", "squirrel" }), "canonical");
                Eq("same", r.Decks[0].Id, "first keeps id"); Eq("fixed1", r.Decks[1].Id, "dup gets new id"); Eq("fixed2", r.Decks[2].Id, "empty id gets new id");
                Eq(40, r.Decks[1].Cards.Count, "merged sum clamped"); Eq(1, r.ClampedCounts, "clamp counted");
                Check(r.Notes.Any(n => n.Contains("重複")), "note");
                // newId が既存と衝突しても一意になる
                var r2 = UserDeckCodec.Decode("ECD-DECKS\t1\ndeck\tfixed\tA\t1\nend\ndeck\tfixed\tB\t1\nend\n", () => "fixed");
                Check(r2.Decks[1].Id != "fixed" && r2.Decks[1].Id.Length == 32, "guid fallback " + r2.Decks[1].Id);
            });
            T("CD-06 missing end / unknown lines / card outside deck / unknown card", () =>
            {
                string t = "ECD-DECKS\t1\nmeta\tfoo\n# comment\ncard\tfire_imp\t1\nend\n"
                    + "deck\ta\tA\t1\ncard\tfire_imp\t2\nfuture\tx\ty\n\n   \ncard\tremoved_card\t3\n"
                    + "deck\tb\tB\t1\ncard\tsquirrel\t1";
                var r = UserDeckCodec.Decode(t);
                Eq(2, r.Decks.Count, "both adopted"); Eq(2, r.Decks[0].Cards.Count, "A"); Eq(1, r.Decks[1].Cards.Count, "B (EOF)");
                Eq(1, r.SkippedLines, "card outside deck only"); Eq(3, r.DroppedUnknown, "unknown dropped"); Check(r.NeedsBackup, "backup");
                Check(r.Notes.Any(n => n.Contains("end")), "end note"); Check(r.Notes.Any(n => n.Contains("存在しないカード3枚")), "unknown note");
                // 半角スペース区切り（手で編集）も救済
                var r2 = UserDeckCodec.Decode("ECD-DECKS 1\ndeck id9 My Deck 123\ncard fire_imp 3\nend\n");
                Check(r2.HeaderOk, "space header"); Eq("My Deck", r2.Decks[0].Name, "name"); Eq(123L, r2.Decks[0].UpdatedMs, "ms"); Eq(3, r2.Decks[0].Cards.Count, "cards");
            });
            T("CD-07 newer version -> ReadOnly / header mismatch / empty", () =>
            {
                var r = UserDeckCodec.Decode("ECD-DECKS\t2\ndeck\ta\tA\t1\ncard\tfire_imp\t1\nend\n");
                Check(r.HeaderOk && r.ReadOnly, "readonly"); Eq(2, r.Version, "ver"); Eq(1, r.Decks.Count, "still readable");
                foreach (var bad in new[] { "ECD-DECK\t1\n", "ECD-DECKS\t0\n", "ECD-DECKS\tx\n", "ECD-DECKS\n", "ECD-DECKS\t-1\n", "deck\ta\tA\t1\nend\n", "garbage", "{\"json\":1}" })
                {
                    var b = UserDeckCodec.Decode(bad + "deck\tz\tZ\t1\ncard\tfire_imp\t1\nend\n");
                    Check(!b.HeaderOk && b.NeedsBackup, "bad header: " + bad); Eq(0, b.Decks.Count, "no decks"); Check(b.Notes.Count > 0, "note");
                }
                foreach (var empty in new[] { "", null, "\n\n", Bom, "  \r\n" })
                {
                    var e = UserDeckCodec.Decode(empty);
                    Check(e.HeaderOk && !e.NeedsBackup && !e.ReadOnly, "empty ok"); Eq(0, e.Decks.Count, "0");
                }
            });
            T("CD-08 31st deck is dropped", () =>
            {
                var decks = new List<UserDeck>();
                for (int i = 0; i < 31; i++) decks.Add(new UserDeck { Id = "id" + i, Name = "D" + i, Cards = L(2, "fire_imp"), UpdatedMs = i });
                var r = UserDeckCodec.Decode(UserDeckCodec.Encode(decks));
                Eq(30, r.Decks.Count, "30"); Eq("id29", r.Decks[29].Id, "last kept"); Eq(1, r.DroppedDecks, "dropped"); Eq(3, r.SkippedLines, "its 3 lines");
                Check(r.NeedsBackup, "backup"); Check(r.Notes.Any(n => n.Contains("最大30個")), "note");
                var r30 = UserDeckCodec.Decode(UserDeckCodec.Encode(decks.Take(30).ToList())); Eq(30, r30.Decks.Count, "30 ok"); Check(!r30.NeedsBackup, "no backup");
            });
            T("CD-09 encode sanitizes name and id", () =>
            {
                var t = UserDeckCodec.Encode(new List<UserDeck> { new UserDeck { Id = "a\tb c", Name = "x\ty\nz", Cards = L(1, "fire_imp"), UpdatedMs = -5 } });
                var lines = t.Split('\n'); Eq("deck\tabc\txyz\t-5", lines[1], "deck line");
                var r = UserDeckCodec.Decode(t); Eq("xyz", r.Decks[0].Name, "name"); Eq(-5L, r.Decks[0].UpdatedMs, "neg ms");
                // 名前が空のデッキは読み込み時に既定名になる
                var r2 = UserDeckCodec.Decode("ECD-DECKS\t1\ndeck\ta\tマイデッキ1\t1\nend\ndeck\tb\t" + IdeoSp + "\t1\nend\ndeck\tc\nend\n");
                Eq("マイデッキ2", r2.Decks[1].Name, "default 2"); Eq("マイデッキ3", r2.Decks[2].Name, "default 3");
            });

            // ---------------- 名前
            T("NM-01 SanitizeName", () =>
            {
                Eq("abc", UserDeckCodec.SanitizeName("a\tb\nc\r"), "tab/newline");
                Eq("名前 テスト", UserDeckCodec.SanitizeName(IdeoSp + " 名前 テスト " + IdeoSp + "\t"), "trim incl U+3000");
                Eq("", UserDeckCodec.SanitizeName(IdeoSp + "  \t"), "blank");
                Eq("", UserDeckCodec.SanitizeName(null), "null");
                Eq("あいうえおかきくけこさしすせそた", UserDeckCodec.SanitizeName("あいうえおかきくけこさしすせそたち"), "17 -> 16");
                Eq(16, UserDeckCodec.SanitizeName(new string('x', 16)).Length, "16 kept");
                var s15 = new string('a', 15) + Emoji; // 17 char: ペアの途中で切らない
                Eq(new string('a', 15), UserDeckCodec.SanitizeName(s15), "surrogate boundary");
                var s14 = new string('a', 14) + Emoji; // 16 char: そのまま
                Eq(s14, UserDeckCodec.SanitizeName(s14), "pair fits");
                Eq("ab", UserDeckCodec.SanitizeName("a" + (char)0xD800 + "b" + (char)0xDC00), "lone surrogates removed");
                Eq("ab", UserDeckCodec.SanitizeName("a" + (char)0x2028 + (char)0x0007 + "b"), "line sep / bell");
                Eq("abcdefghijklmno", UserDeckCodec.SanitizeName("abcdefghijklmno p"), "trailing space after cut trimmed");
            });
            T("NM-02 DefaultName", () =>
            {
                Eq("マイデッキ1", UserDeckCodec.DefaultName(new string[0]), "first"); Eq("マイデッキ1", UserDeckCodec.DefaultName(null), "null");
                Eq("マイデッキ2", UserDeckCodec.DefaultName(new[] { "マイデッキ1", "マイデッキ3" }), "smallest unused");
                Eq("マイデッキ4", UserDeckCodec.DefaultName(new[] { "マイデッキ1 ", "マイデッキ2", "マイデッキ3" }), "sanitized compare");
            });
            T("NM-03 CopyName", () =>
            {
                Eq("灼熱の猛進（コピー）", UserDeckCodec.CopyName("灼熱の猛進", new string[0]), "basic");
                var c = UserDeckCodec.CopyName("あいうえおかきくけこさしすせそた", null); Eq(16, c.Length, "fits 16"); Eq("あいうえおかきくけこさ（コピー）", c, "cut");
                Eq("灼熱の猛進（コピー2）", UserDeckCodec.CopyName("灼熱の猛進", new[] { "灼熱の猛進（コピー）" }), "second copy");
                var e = UserDeckCodec.CopyName(new string('a', 10) + Emoji, null); Eq(new string('a', 10) + "（コピー）", e, "pair at cut");
                Eq("マイデッキ（コピー）", UserDeckCodec.CopyName("  ", null), "empty base");
                Check(UserDeckCodec.CopyName(UserDeckCodec.CopyName("長い名前のデッキですよね", null), null).Length <= 16, "nested copy fits");
            });
            T("UD-01 UserDeck Clone / Create", () =>
            {
                var u = UserDeck.Create(IdeoSp + "名前\t", L(1, "squirrel", 2, "fire_imp"), () => "ID1", () => 123L);
                Eq("ID1", u.Id, "id"); Eq("名前", u.Name, "sanitized"); Eq(123L, u.UpdatedMs, "clock"); Check(u.Cards.SequenceEqual(new[] { "fire_imp", "fire_imp", "squirrel" }), "sorted");
                var c = u.Clone(); c.Cards.Add("x"); c.Name = "z"; Eq(3, u.Cards.Count, "clone deep"); Eq("名前", u.Name, "name");
                Eq(32, UserDeck.Create("a", null).Id.Length, "guid N");
                Check(UserDeck.Create("a", null).UpdatedMs > 1600000000000L, "now");
            });

            // ---------------- DeckSpec
            T("DS-01 DeckSpec is a copy and canonical", () =>
            {
                var u = new UserDeck { Id = "u1", Name = "マイ", Cards = L(1, "squirrel", 3, "fire_imp", 1, "volcanos", 1, "nope") };
                var s = DeckSpec.FromUser(u);
                Check(!ReferenceEquals(s.Cards, u.Cards), "copy"); u.Cards.Clear(); u.Name = "x"; Eq(6, s.Cards.Count, "unchanged"); Eq("マイ", s.Name, "name kept");
                Check(s.Cards.SequenceEqual(new[] { "fire_imp", "fire_imp", "fire_imp", "volcanos", "squirrel", "nope" }), "canonical " + string.Join(",", s.Cards));
                Eq("u1", s.UserDeckId, "uid"); Check(!s.IsPreset && s.PresetId == null, "not preset"); Eq(CardColor.Fire, s.MainColorA.Value, "A"); Eq(CardColor.Nature, s.MainColorB.Value, "B");
                var def = DeckDefinitions.All[1]; var p = DeckSpec.FromPreset(def);
                Check(!ReferenceEquals(p.Cards, def.Cards), "preset copy"); Check(p.IsPreset && p.PresetId == def.Id && p.UserDeckId == null, "preset ids"); Eq(def.Name, p.Name, "name");
                var sorted = new List<string>(def.Cards); sorted.Sort(DeckRules.CanonicalOrder); Check(p.Cards.SequenceEqual(sorted), "preset canonical");
                p.Cards.Add("x"); Eq(40, def.Cards.Count, "preset untouched"); Check(DeckSpec.FromPreset(def).Check().IsValid, "valid");
                var f = DeckSpec.FromCards("名", L(3, "old_golem")); Check(!f.MainColorA.HasValue && !f.MainColorB.HasValue, "no colors"); Check(!f.IsPreset && f.UserDeckId == null, "plain");
            });
            T("DS-02 same multiset -> same order -> same game", () =>
            {
                var a = P(0); var b = new List<string>(a); b.Reverse();
                var sa = DeckSpec.FromCards("a", a); var sb = DeckSpec.FromCards("b", b);
                Check(sa.Cards.SequenceEqual(sb.Cards), "same order");
                var ga = new GameEngine(); ga.StartGame(77, sa.Cards, P(1), 0); var gb = new GameEngine(); gb.StartGame(77, sb.Cards, P(1), 0);
                Eq(Fingerprint(ga.State), Fingerprint(gb.State), "same game");
            });
        }

        // =====================================================================
        // 極端デッキ・ランダムデッキのシミュレーション（PROPOSAL_v0.6 §9.5）
        // =====================================================================
        static List<KeyValuePair<string, List<string>>> ExtremeDecks()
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
            return l;
        }

        static List<string> RandomValidDeck(Random rng)
        {
            var colors = new List<int> { 0, 1, 2, 3 };
            int k = 1 + rng.Next(4);
            for (int i = colors.Count - 1; i > 0; i--) { int j = rng.Next(i + 1); var t = colors[i]; colors[i] = colors[j]; colors[j] = t; }
            colors = colors.Take(k).ToList();
            var colored = CardDatabase.All.Where(d => !d.IsToken && colors.Contains((int)d.Color)).Select(d => d.Id).ToList();
            var neutral = CardDatabase.All.Where(d => !d.IsToken && d.Color == CardColor.Neutral).Select(d => d.Id).ToList();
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

        static string DeckDump(IList<string> cards) { return string.Join(" ", DeckRules.Tally(cards).Select(kv => kv.Key + "x" + kv.Value)); }

        /// <summary>CPU 同士で 1 戦。例外・ターン上限・行動上限は呼び出し側で数える。</summary>
        static GameState PlayOne(int seed, IList<string> d0, IList<string> d1, int first, ref int actionLimitHits)
        {
            var g = new GameEngine();
            var startEv = g.StartGame(seed, d0, d1, first);
            var mirror = new BoardMirror(d0.Count, d1.Count);
            foreach (var e0 in startEv) mirror.Apply(e0);
            var dd0 = mirror.Diff(g.State); if (dd0 != "") throw new Exception("mirror diff at start: " + dd0);
            var ai = new[] { new CpuPlayer(0), new CpuPlayer(1) };
            int guard = 0;
            while (!g.State.IsOver)
            {
                if (++guard > 20000) throw new Exception("stuck");
                var s = g.State;
                if (s.ActionsThisTurn >= Rules.ActionLimitPerTurn) actionLimitHits++;
                var a = ai[s.Active].Decide(g);
                var r = g.Apply(a);
                if (!r.Ok) throw new Exception("AI illegal action " + a + " reason " + r.Reason);
                CheckInvariants(g.State, d0.Count + d1.Count);
                foreach (var e1 in r.Events) mirror.Apply(e1);
                var dd = mirror.Diff(g.State); if (dd != "") throw new Exception("mirror diff after " + a + ": " + dd);
            }
            return g.State;
        }

        static int RunDeckSimulation()
        {
            var sw = Stopwatch.StartNew();
            int fail = 0, printed = 0, total = 0, exceptions = 0, turnLimit = 0, actionHits = 0, notOver = 0, invalid = 0;
            Action<string> report = msg => { if (printed++ < 10) Console.WriteLine("  DECKSIM FAIL " + msg); };
            var presets = DeckDefinitions.All;
            Console.WriteLine();
            Console.WriteLine("===== v0.6 extreme decks (vs presets, both sides, 50 games each) =====");
            int seed = 600000;
            foreach (var kv in ExtremeDecks())
            {
                var chk = DeckRules.Check(kv.Value);
                if (!chk.IsValid) { invalid++; report(kv.Key + " invalid: " + string.Join(" / ", chk.Errors.Select(e => e.Text)) + " deck=" + DeckDump(kv.Value)); continue; }
                int wins = 0, games = 0, deckOuts = 0, draws = 0; long turns = 0;
                var perPreset = new List<string>();
                foreach (var p in presets)
                {
                    int pw = 0, pg = 0;
                    for (int first = 0; first < 2; first++)
                        for (int k = 0; k < 50; k++)
                        {
                            seed++;
                            int hitsBefore = actionHits;
                            try
                            {
                                var s = PlayOne(seed, kv.Value, p.Cards, first, ref actionHits);
                                total++; games++; pg++; turns += s.TurnNumber;
                                if (!s.IsOver) { notOver++; report("not over " + kv.Key + " vs " + p.Id + " seed=" + seed + " first=" + first); }
                                if (s.OverReason == GameOverReason.TurnLimit) { turnLimit++; report("turn limit " + kv.Key + " vs " + p.Id + " seed=" + seed + " first=" + first + " deck=" + DeckDump(kv.Value)); }
                                if (actionHits != hitsBefore) report("action limit " + kv.Key + " vs " + p.Id + " seed=" + seed + " first=" + first + " deck=" + DeckDump(kv.Value));
                                if (s.OverReason == GameOverReason.DeckOut) deckOuts++;
                                if (s.Winner == 0) { wins++; pw++; } else if (s.Winner < 0) draws++;
                            }
                            catch (Exception ex) { exceptions++; report("exception " + kv.Key + " vs " + p.Id + " seed=" + seed + " first=" + first + ": " + ex.Message + " deck=" + DeckDump(kv.Value)); }
                        }
                    perPreset.Add(p.Id + "=" + (pg > 0 ? 100.0 * pw / pg : 0).ToString("F0") + "%");
                }
                var w = chk.Warnings.Select(x => x.Code.ToString()).ToList();
                Console.WriteLine("  " + kv.Key.PadRight(14) + " win " + (games > 0 ? 100.0 * wins / games : 0).ToString("F1").PadLeft(5) + "%  avg turns " + (games > 0 ? (double)turns / games : 0).ToString("F1").PadLeft(5)
                    + "  deckOut " + deckOuts + " draws " + draws + "  [" + string.Join(" ", perPreset) + "]" + (w.Count > 0 ? "  warn:" + string.Join(",", w) : ""));
            }

            Console.WriteLine("===== v0.6 random valid decks (200 decks x 5 games vs random preset, seed 20260601) =====");
            var rng = new Random(20260601);
            int rWins = 0, rGames = 0, rDeckOuts = 0; long rTurns = 0; int maxTurns = 0;
            for (int i = 0; i < 200; i++)
            {
                var deck = RandomValidDeck(rng);
                var chk = DeckRules.Check(deck);
                if (!chk.IsValid) { invalid++; report("random deck #" + i + " invalid: " + DeckDump(deck)); continue; }
                for (int k = 0; k < 5; k++)
                {
                    seed++;
                    var p = presets[rng.Next(presets.Count)];
                    int first = rng.Next(2);
                    int hitsBefore = actionHits;
                    try
                    {
                        var s = PlayOne(seed, deck, p.Cards, first, ref actionHits);
                        total++; rGames++; rTurns += s.TurnNumber; maxTurns = Math.Max(maxTurns, s.TurnNumber);
                        if (!s.IsOver) { notOver++; report("not over random#" + i + " seed=" + seed); }
                        if (s.OverReason == GameOverReason.TurnLimit) { turnLimit++; report("turn limit random#" + i + " vs " + p.Id + " seed=" + seed + " first=" + first + " deck=" + DeckDump(deck)); }
                        if (actionHits != hitsBefore) report("action limit random#" + i + " vs " + p.Id + " seed=" + seed + " first=" + first + " deck=" + DeckDump(deck));
                        if (s.OverReason == GameOverReason.DeckOut) rDeckOuts++;
                        if (s.Winner == 0) rWins++;
                    }
                    catch (Exception ex) { exceptions++; report("exception random#" + i + " vs " + p.Id + " seed=" + seed + " first=" + first + ": " + ex.Message + " deck=" + DeckDump(deck)); }
                }
            }
            Console.WriteLine("  random decks: games " + rGames + "  win " + (rGames > 0 ? 100.0 * rWins / rGames : 0).ToString("F1") + "%  avg turns " + (rGames > 0 ? (double)rTurns / rGames : 0).ToString("F1")
                + "  max turns " + maxTurns + "  deckOut " + rDeckOuts);
            fail = exceptions + turnLimit + actionHits + notOver + invalid;
            Console.WriteLine("Deck simulation: " + total + " games in " + sw.ElapsedMilliseconds + " ms  exceptions=" + exceptions + " turnLimit=" + turnLimit + " actionLimitHits=" + actionHits + " notOver=" + notOver + " invalidDecks=" + invalid);
            Console.WriteLine(fail == 0 ? "DECK SIM PASS" : "DECK SIM FAIL");
            return fail;
        }
    }
}
