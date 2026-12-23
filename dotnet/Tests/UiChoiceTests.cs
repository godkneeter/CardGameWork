using System;
using System.Collections.Generic;
using System.Linq;
using MiraesChronicle.AI;
using MiraesChronicle.Core;
using MiraesChronicle.Core.Interaction;

namespace MiraesChronicle.Tests
{
    /// <summary>MC-20261215-02: 対戦 UI の選択待ち対応（InteractionStateMachine）のテスト。</summary>
    static partial class Program
    {
        static void RunUiChoiceTests()
        {
            T("UI-01 mulligan: pick any number, cancel clears, confirm once", () =>
            {
                var g = new GameEngine();
                var d = DeckDefinitions.All[0].Cards;
                g.StartGame(7, d, d, 1);
                Check(g.State.InMulligan, "in mulligan");
                var m = new InteractionStateMachine(g, 0);
                Eq(UiState.Mulligan, m.State, "mulligan state");
                Eq(Rules.StartingHand, m.MulliganCandidates.Count, "candidates = hand");
                var h = g.State.Players[0].Hand;
                m.ClickHandCard(h[0].Id); m.ClickHandCard(h[1].Id); m.ClickHandCard(h[2].Id);
                Eq(3, m.MulliganPicks.Count, "3 picked");
                m.ClickHandCard(h[2].Id); Eq(2, m.MulliganPicks.Count, "toggle off");
                Check(m.CanCancel, "cancel allowed with picks");
                m.Cancel(); Eq(0, m.MulliganPicks.Count, "cancel clears"); Eq(UiState.Mulligan, m.State, "still mulligan");
                m.ClickHandCard(h[0].Id); m.ClickHandCard(h[1].Id);
                var a = m.Confirm();
                Check(a.HasValue && a.Value.Type == ActionType.Mulligan && a.Value.MulliganIds.Length == 2, "mulligan 2");
                Check(g.Apply(a.Value).Ok, "applied");
                Eq(Rules.StartingHand, g.State.Players[0].Hand.Count, "hand size kept");
                m.Sync(); Eq(UiState.CpuTurn, m.State, "waits for CPU mulligan");
                Check(!g.Apply(GameAction.Mulligan(0, new int[0])).Ok, "second mulligan rejected");
                var cpu = new CpuPlayer(1); Check(g.Apply(cpu.Decide(g)).Ok, "cpu mulligan");
                Check(!g.State.InMulligan, "mulligan over");
            });
            T("UI-02 next actor follows mulligan and pending choices", () =>
            {
                var b = new B(1); b.Hand(0, "squirrel");
                b.S.Pending = new PendingChoice { Kind = PendingChoiceKind.DiscardChoice, Player = 0, DiscardCount = 1 };
                Eq(0, InteractionStateMachine.NextActor(b.S), "discard chooser on CPU turn");
                var b2 = new B(0); b2.S.Pending = new PendingChoice { Kind = PendingChoiceKind.TriggerOrder, Player = 1 };
                Eq(1, InteractionStateMachine.NextActor(b2.S), "cpu chooses on my turn");
                var m = new InteractionStateMachine(b2.E(), 0);
                Eq(UiState.CpuTurn, m.State, "locked while CPU chooses");
            });
            T("UI-03 multi-color charge: color choice (display order) and cancel", () =>
            {
                var b = new B(); var c = b.Hand(0, "gale_rider"); var g = b.E();
                var m = new InteractionStateMachine(g, 0);
                m.ClickHandCard(c.Id);
                Check(!m.ChooseCharge().HasValue, "needs choice"); Eq(UiState.ChargeColor, m.State, "charge color");
                Eq(2, m.Options.Count, "2 colors");
                Eq(CardColor.Fire, m.Options[0].Color, "fire first"); Eq(CardColor.Nature, m.Options[1].Color, "wind second");
                Check(m.CanCancel, "cancelable"); m.Cancel(); Eq(UiState.CardMenu, m.State, "back to menu"); Eq(c.Id, m.SelectedCard, "same card");
                m.ChooseCharge();
                var a = m.ChooseOption(1);
                Check(a.HasValue && a.Value.Type == ActionType.Charge && a.Value.ColorChoice == (int)CardColor.Nature, "wind charge");
                Check(g.Apply(a.Value).Ok, "applied");
                Eq(CardColor.Nature, g.State.Players[0].Energy[0].ChargeColor, "charged as wind");
                Eq(1, g.State.Players[0].ResonanceOf(CardColor.Nature), "wind resonance");
            });
            T("UI-04 charge at resonance cap: erase choice, cancel before confirm", () =>
            {
                var b = new B(); var c = b.Hand(0, "fire_imp");
                b.S.Players[0].Resonance[(int)CardColor.Water] = 4; b.S.Players[0].Resonance[(int)CardColor.Dark] = 2;
                var g = b.E();
                var m = new InteractionStateMachine(g, 0);
                m.ClickHandCard(c.Id);
                Check(!m.ChooseCharge().HasValue, "needs erase"); Eq(UiState.ChargeErase, m.State, "charge erase");
                Check(m.Options.Count >= 3, "fire/water/dark erasable: " + m.Options.Count);
                for (int i = 1; i < m.Options.Count; i++) Check(Rules.DisplayIndex(m.Options[i - 1].Color) < Rules.DisplayIndex(m.Options[i].Color), "display order");
                Check(!m.Confirm().HasValue, "nothing selected");
                m.ChooseOption(1); Eq(1, m.SelectedOption, "selected");
                m.Cancel(); Eq(UiState.CardMenu, m.State, "cancel returns to menu"); Eq(6, g.State.Players[0].ResonanceTotal, "unchanged");
                Check(g.State.Players[0].Hand.Count == 1, "card still in hand");
                m.ChooseCharge();
                int water = m.Options.FindIndex(o => o.Color == CardColor.Water);
                m.ChooseOption(water);
                var a = m.Confirm(); Check(a.HasValue, "submit");
                Check(g.Apply(a.Value).Ok, "applied");
                Eq(6, g.State.Players[0].ResonanceTotal, "cap kept");
                Eq(3, g.State.Players[0].ResonanceOf(CardColor.Water), "water erased");
                Eq(1, g.State.Players[0].ResonanceOf(CardColor.Fire), "fire generated");
            });
            T("UI-05 effect-generation erase is an engine pending choice", () =>
            {
                var b = new B();
                b.S.Players[0].Resonance[(int)CardColor.Water] = 6;
                b.S.Pending = new PendingChoice { Kind = PendingChoiceKind.ResonanceErase, Player = 0, EraseCount = 1, PendingGenColor = CardColor.Fire, PendingGenAmount = 1 };
                var g = b.E();
                var m = new InteractionStateMachine(g, 0);
                Eq(UiState.PendingErase, m.State, "pending erase");
                Check(m.Options.Count == 2, "fire or water: " + m.Options.Count);
                Check(!m.EndTurnPressed().HasValue, "no end turn while pending");
                m.ChooseOption(0); Check(m.CanCancel, "cancel selection"); m.Cancel(); Eq(-1, m.SelectedOption, "cleared");
                Eq(UiState.PendingErase, m.State, "still pending");
                m.ChooseOption(m.Options.FindIndex(o => o.Color == CardColor.Water));
                var a = m.Confirm(); Check(a.HasValue && a.Value.Type == ActionType.ChooseErase, "erase");
                Check(g.Apply(a.Value).Ok, "applied");
                Eq(PendingChoiceKind.None, g.State.Pending.Kind, "resolved");
                m.Sync(); Eq(UiState.Idle, m.State, "idle");
            });
            T("UI-06 draft: choose 1 of 2, not cancelable", () =>
            {
                var b = new B(); b.S.Pending = new PendingChoice { Kind = PendingChoiceKind.Draft, Player = 0, OfferedDefIds = new List<string> { "squirrel", "squire" } };
                var g = b.E(); int hand = g.State.Players[0].Hand.Count;
                var m = new InteractionStateMachine(g, 0);
                Eq(UiState.Draft, m.State, "draft"); Eq(2, m.Options.Count, "2 offered");
                m.ChooseOption(1); Check(!m.CanCancel, "not cancelable");
                var a = m.Confirm(); Check(a.HasValue && a.Value.DraftDefId == "squire", "squire");
                Check(g.Apply(a.Value).Ok, "applied"); Eq(hand + 1, g.State.Players[0].Hand.Count, "added");
            });
            T("UI-07 trigger order: turn player chooses which resolves first", () =>
            {
                var b = new B(); var u1 = b.Unit(0, "squirrel"); var u2 = b.Unit(0, "squire");
                b.S.TriggerQueue.Add(new PendingTriggerData { Owner = 0, SourceId = u1.Id, DefId = "squirrel", Trigger = Trigger.OnTurnStart });
                b.S.TriggerQueue.Add(new PendingTriggerData { Owner = 0, SourceId = u2.Id, DefId = "squire", Trigger = Trigger.OnTurnStart });
                b.S.Pending = new PendingChoice { Kind = PendingChoiceKind.TriggerOrder, Player = 0 };
                var g = b.E();
                var m = new InteractionStateMachine(g, 0);
                Eq(UiState.TriggerOrder, m.State, "order"); Eq(2, m.Options.Count, "2 triggers");
                Check(m.Options[1].Label.Contains("聖騎士見習い"), "label " + m.Options[1].Label);
                m.ChooseOption(1); var a = m.Confirm();
                Check(a.HasValue && a.Value.Type == ActionType.ChooseTrigger && a.Value.TriggerIndex == 1, "index 1");
                Check(g.Apply(a.Value).Ok, "applied");
            });
            T("UI-08 opponent-choice discard: the discarding player picks from own hand", () =>
            {
                var b = new B(1); var h1 = b.Hand(0, "squirrel"); var h2 = b.Hand(0, "squire");
                b.S.Pending = new PendingChoice { Kind = PendingChoiceKind.DiscardChoice, Player = 0, DiscardCount = 1 };
                var g = b.E();
                var m = new InteractionStateMachine(g, 0);
                Eq(UiState.DiscardChoice, m.State, "discard choice on CPU turn");
                m.ClickHandCard(h2.Id); Eq(1, m.SelectedOption, "selected via hand click");
                m.Cancel(); Eq(-1, m.SelectedOption, "cancel selection");
                m.ClickHandCard(h1.Id);
                var a = m.Confirm(); Check(a.HasValue && a.Value.Type == ActionType.ChooseDiscard && a.Value.DiscardId == h1.Id, "discard h1");
                Check(g.Apply(a.Value).Ok, "applied"); Eq(1, g.State.Players[0].Hand.Count, "1 left");
            });
            T("UI-09 single reaction: declare with auto target, resonance consumed", () =>
            {
                var b = new B(); var u = b.Unit(0, "squirrel");
                b.S.Players[0].Resonance[(int)CardColor.Fire] = 2;
                var g = b.E();
                var m = new InteractionStateMachine(g, 0);
                m.OpenReactMenu(); Eq(UiState.ReactMenu, m.State, "react menu");
                int i = m.Options.FindIndex(o => o.Reaction.Id == "fire_fire");
                Check(i >= 0 && m.Options[i].Enabled, "fire_fire declarable");
                Check(!string.IsNullOrEmpty(m.Options[i].Category), "category icon");
                var a = m.ChooseOption(i);
                Check(a.HasValue && a.Value.Type == ActionType.React && a.Value.Targets.Count == 1 && a.Value.Targets[0].UnitId == u.Id, "auto target");
                Check(g.Apply(a.Value).Ok, "applied"); Eq(0, g.State.Players[0].ResonanceTotal, "consumed 2");
            });
            T("UI-10 reaction without targets cannot be declared and consumes nothing", () =>
            {
                var b = new B(); b.S.Players[0].Resonance[(int)CardColor.Fire] = 2;
                var g = b.E();
                var m = new InteractionStateMachine(g, 0);
                m.OpenReactMenu();
                int i = m.Options.FindIndex(o => o.Reaction.Id == "fire_fire");
                Check(i >= 0 && !m.Options[i].Enabled, "shown but disabled");
                Eq(InteractionStateMachine.NotDeclarableText, m.Options[i].Detail, "reason");
                Check(!m.ChooseOption(i).HasValue, "cannot declare"); Check(m.Toast != null, "toast");
                Eq(2, g.State.Players[0].ResonanceTotal, "not consumed");
                Check(!g.GetLegalActions(0).Any(x => x.Type == ActionType.React), "engine agrees");
            });
            T("UI-11 reaction target selection among several, cancel keeps resonance", () =>
            {
                var b = new B(); var u1 = b.Unit(0, "squirrel"); var u2 = b.Unit(0, "squire");
                b.S.Players[0].Resonance[(int)CardColor.Fire] = 2;
                var g = b.E();
                var m = new InteractionStateMachine(g, 0);
                m.OpenReactMenu();
                Check(!m.ChooseOption(m.Options.FindIndex(o => o.Reaction.Id == "fire_fire")).HasValue, "needs target");
                Eq(UiState.ReactTarget, m.State, "react target"); Eq(2, m.Highlights.Count, "2 candidates");
                m.Cancel(); Eq(UiState.Idle, m.State, "cancel"); Eq(2, g.State.Players[0].ResonanceTotal, "kept");
                m.OpenReactMenu(); m.ChooseOption(m.Options.FindIndex(o => o.Reaction.Id == "fire_fire"));
                var a = m.ClickUnit(u2.Id, 0);
                Check(a.HasValue && a.Value.Targets[0].UnitId == u2.Id, "picked u2");
                Check(g.Apply(a.Value).Ok, "applied");
            });
            T("UI-12 linked reaction: reaction then card effect, card target chosen", () =>
            {
                var b = new B(); b.Energies(0, "fire_imp", 2); var f = b.Hand(0, "flame_bolt");
                var e1 = b.Unit(1, "squirrel"); var e2 = b.Unit(1, "squire"); var mine = b.Unit(0, "squirrel");
                b.S.Players[0].Resonance[(int)CardColor.Light] = 1;
                var g = b.E();
                var m = new InteractionStateMachine(g, 0);
                m.ClickHandCard(f.Id); Check(m.HasLinkCandidates(), "link candidates");
                m.ChooseUseLinked(); Eq(UiState.LinkMenu, m.State, "link menu");
                int i = m.Options.FindIndex(o => o.Reaction.Id == "fire_light");
                Check(i >= 0 && m.Options[i].Enabled, "fire_light linked");
                Check(!m.ChooseOption(i).HasValue, "needs reaction target"); Eq(UiState.ReactTarget, m.State, "react target");
                Check(m.LinkOrderText().Contains("反応") && m.LinkOrderText().IndexOf("反応", StringComparison.Ordinal) < m.LinkOrderText().IndexOf("フレイムボルト", StringComparison.Ordinal), "order text");
                Check(!m.ClickUnit(e2.Id, 1).HasValue, "slot0 picked, next is card target"); Eq(UiState.Targeting, m.State, "card targeting");
                var a = m.ClickPlayer(1);
                Check(a.HasValue && a.Value.LinkedA == (int)CardColor.Fire && a.Value.LinkedB == (int)CardColor.Light, "linked pair");
                Check(a.Value.LinkedTargets.Count == 1 && a.Value.LinkedTargets[0].UnitId == e2.Id, "reaction target e2");
                Check(a.Value.Target.Kind == TargetKind.Player, "card target player");
                var r = g.Apply(a.Value); Check(r.Ok, "applied " + r.Reason);
                int iDecl = r.Events.FindIndex(x => x.Type == EventType.ReactionDeclared);
                int iDmgPlayer = r.Events.FindIndex(x => x.Type == EventType.PlayerDamaged);
                Check(iDecl >= 0 && iDmgPlayer > iDecl, "reaction resolves before card effect");
                Eq(0, g.State.Players[0].ResonanceTotal, "1 consumed");
            });
            T("UI-13 linked cancel returns to card menu without consumption", () =>
            {
                var b = new B(); b.Energies(0, "fire_imp", 2); var f = b.Hand(0, "flame_bolt");
                b.Unit(1, "squirrel"); b.Unit(1, "squire"); b.Unit(0, "squirrel");
                b.S.Players[0].Resonance[(int)CardColor.Light] = 1;
                var g = b.E();
                var m = new InteractionStateMachine(g, 0);
                m.ClickHandCard(f.Id); m.ChooseUseLinked();
                m.ChooseOption(m.Options.FindIndex(o => o.Reaction.Id == "fire_light"));
                m.Cancel(); Eq(UiState.CardMenu, m.State, "back to menu"); Eq(1, g.State.Players[0].ResonanceTotal, "kept");
                var a = m.ChooseUse(); Eq(UiState.Targeting, m.State, "plain play still works");
                Check(m.ClickPlayer(1).Value.LinkedA < 0, "no link");
            });
            T("UI-14 attack lure: only lure targets highlighted, stealth lure excluded", () =>
            {
                var b = new B(); var a = b.Unit(0, "old_golem");
                var lure = b.Unit(1, "squire"); var plain = b.Unit(1, "squirrel"); var hidden = b.Unit(1, "squire"); hidden.GrantedStealth = true;
                var g = b.E();
                var m = new InteractionStateMachine(g, 0);
                m.ClickUnit(a.Id, 0); Eq(UiState.AttackSelect, m.State, "attack select");
                Check(m.IsHighlighted(Target.ToUnit(lure.Id, 1)), "lure selectable");
                Check(!m.IsHighlighted(Target.ToUnit(plain.Id, 1)), "plain dimmed");
                Check(!m.IsHighlighted(Target.ToUnit(hidden.Id, 1)), "stealth not selectable");
                Check(!m.IsHighlighted(Target.ToPlayer(1)), "player dimmed");
                var b2 = new B(); var a2 = b2.Unit(0, "old_golem"); var hl = b2.Unit(1, "squire"); hl.GrantedStealth = true; b2.Unit(1, "squirrel");
                var m2 = new InteractionStateMachine(b2.E(), 0);
                m2.ClickUnit(a2.Id, 0);
                Check(m2.IsHighlighted(Target.ToPlayer(1)), "stealth lure does not lure: player selectable");
            });
            T("UI-15 full games: every human decision through the UI state machine", () =>
            {
                // 人間側の操作を ISM 経由だけで行い、CPU 対戦が最後まで止まらずに進むことを確かめる
                var rng = new Random(11);
                var decks = DeckDefinitions.All;
                for (int game = 0; game < 30; game++)
                {
                    var g = new GameEngine();
                    var d0 = decks[game % decks.Count].Cards; var d1 = decks[(game * 7 + 3) % decks.Count].Cards;
                    var cfg = new GameConfig();
                    if (game % 3 == 0) cfg.FusionPoolIds = new List<string> { "squirrel", "squire", "fire_imp" };
                    g.StartGame(500 + game, d0, d1, -1, cfg);
                    var m = new InteractionStateMachine(g, 0);
                    var cpu = new CpuPlayer(1);
                    int guard = 0, humanActs = 0;
                    while (!g.State.IsOver)
                    {
                        if (++guard > 5000) throw new Exception("stuck game " + game + " state " + m.State);
                        int actor = InteractionStateMachine.NextActor(g.State);
                        if (actor == 1) { var r1 = g.Apply(cpu.Decide(g)); Check(r1.Ok, "cpu ok " + r1.Reason); m.Sync(); continue; }
                        m.Sync();
                        var a = DriveHuman(m, g, rng);
                        Check(a.HasValue, "UI produced an action in state " + m.State + " (game " + game + ")");
                        var r = g.Apply(a.Value);
                        Check(r.Ok, "UI action rejected by the engine: " + a.Value + " " + r.Reason + " (game " + game + ")");
                        humanActs++;
                        m.Sync();
                    }
                    Check(humanActs > 0, "human acted");
                }
                foreach (var st in new[] { UiState.Mulligan, UiState.ReactMenu, UiState.CardMenu, UiState.Targeting, UiState.AttackSelect })
                    Check(uiVisited.Contains(st), "visited " + st + " (" + string.Join(",", uiVisited) + ")");
            });
        }

        /// <summary>UI-15 で通った入力状態。</summary>
        static readonly HashSet<UiState> uiVisited = new HashSet<UiState>();

        /// <summary>ISM の公開操作だけで人間の 1 手を作る（ランダム）。</summary>
        static GameAction? DriveHuman(InteractionStateMachine m, GameEngine g, Random rng)
        {
            for (int step = 0; step < 50; step++)
            {
                uiVisited.Add(m.State);
                GameAction? a = null;
                switch (m.State)
                {
                    case UiState.Mulligan:
                        foreach (var id in m.MulliganCandidates) if (rng.Next(3) == 0) m.ToggleMulligan(id);
                        a = m.Confirm(); break;
                    case UiState.PendingErase:
                    case UiState.Draft:
                    case UiState.Contact:
                    case UiState.Synergy: // MC-20261223-08
                    case UiState.TriggerOrder:
                    case UiState.DiscardChoice:
                    case UiState.ChargeErase:
                    case UiState.OwnDiscard: // MC-20261215-05 で追加した選択状態
                        m.ChooseOption(rng.Next(m.Options.Count)); a = m.Confirm(); break;
                    case UiState.ChargeColor:
                        a = m.ChooseOption(rng.Next(m.Options.Count)); break;
                    case UiState.ReactMenu:
                    case UiState.LinkMenu:
                        {
                            var en = new List<int>(); for (int i = 0; i < m.Options.Count; i++) if (m.Options[i].Enabled) en.Add(i);
                            if (en.Count == 0) { m.Cancel(); m.Cancel(); break; }
                            a = m.ChooseOption(en[rng.Next(en.Count)]);
                        }
                        break;
                    case UiState.ReactTarget:
                        a = m.ChooseOption(rng.Next(m.Options.Count));
                        if (!a.HasValue && m.State == UiState.ReactTarget && m.CanConfirm && rng.Next(2) == 0) a = m.Confirm();
                        break;
                    case UiState.Targeting:
                        {
                            var t = m.Highlights[rng.Next(m.Highlights.Count)];
                            a = t.Kind == TargetKind.Player ? m.ClickPlayer(t.Player) : m.ClickUnit(t.UnitId, t.Player);
                            if (!a.HasValue && m.TargetOptional) a = m.SkipTarget();
                        }
                        break;
                    case UiState.AttackSelect:
                        {
                            if (m.Highlights.Count == 0) { m.Cancel(); break; }
                            var t = m.Highlights[rng.Next(m.Highlights.Count)];
                            a = t.Kind == TargetKind.Player ? m.ClickPlayer(t.Player) : m.ClickUnit(t.UnitId, t.Player);
                        }
                        break;
                    case UiState.CardMenu:
                        {
                            var me = g.State.Players[0];
                            int k = rng.Next(6);
                            if (!me.ChargedThisTurn && m.ChargeBlockReason() == null && k < 3) a = m.ChooseCharge();
                            else if (k == 3 && m.HasLinkCandidates()) m.ChooseUseLinked();
                            else if (m.UseBlockReason() == null) a = m.ChooseUse();
                            else m.Cancel();
                        }
                        break;
                    case UiState.Idle:
                        {
                            var s = g.State; var me = s.Players[0];
                            if (s.ActionsThisTurn > 14 || (step > 30)) { a = m.EndTurnPressed(); break; }
                            int k = rng.Next(10);
                            if (k == 0) { a = m.EndTurnPressed(); break; }
                            if (k <= 4 && me.Hand.Count > 0) m.ClickHandCard(me.Hand[rng.Next(me.Hand.Count)].Id);
                            else if (k <= 7 && me.Battle.Count > 0) { var u = me.Battle[rng.Next(me.Battle.Count)]; m.ClickUnit(u.Id, 0); m.ClearToast(); }
                            else { m.OpenReactMenu(); m.ClearToast(); }
                        }
                        break;
                    default:
                        return null;
                }
                if (a.HasValue) return a;
            }
            return m.State == UiState.Idle ? m.EndTurnPressed() : null;
        }
    }
}
