using System;
using System.Collections.Generic;
using System.Linq;
using MiraesChronicle.AI;
using MiraesChronicle.Core;
using MiraesChronicle.Core.Interaction;
using MiraesChronicle.Core.Presentation;

namespace MiraesChronicle.Tests
{
    /// <summary>MC-20261215-05: 対戦 UI の後続課題（エンジン候補 API・選択 UI・BoardMirror・スタック組分け）のテスト。</summary>
    static partial class Program
    {
        static void RunUiFollowupTests()
        {
            T("舞台属性 同数なら表示順を優先", () =>
            {
                var ids = new[] { "fire_imp", "wave_sprite", "squirrel", "clay_gnome",
                    "blessing", "shadow_familiar", "watchdog" };
                for (int i = 1; i < ids.Length; i++)
                    Eq((CardColor?)CardDatabase.Get(ids[i - 1]).Color,
                        BattleField.MainColor(new[] { ids[i], ids[i - 1] }), ids[i - 1]);
            });
            T("舞台属性 複合カードを両方に1枚ずつ加算", () =>
            {
                Eq((CardColor?)CardColor.Fire, BattleField.MainColor(new[] { "gale_rider", "wave_sprite" }), "火も加算");
                var field = BattleField.MainColor(new[] { "gale_rider", "squirrel", "wave_sprite" });
                Eq((CardColor?)CardColor.Nature, field, "風も加算");
                Eq("bgm_wind_normal", BattleMusic.Track(field, false), "通常");
                Eq("bgm_wind_trump", BattleMusic.Track(field, true), "切札");
            });
            T("舞台属性 無のみと無が最多のデッキ", () =>
            {
                Eq((CardColor?)CardColor.Neutral, BattleField.MainColor(new[] { "watchdog" }), "無のみ");
                Eq((CardColor?)CardColor.Neutral,
                    BattleField.MainColor(new[] { "watchdog", "fire_imp", "watchdog" }), "同名も枚数で集計");
            });

            T("BGM 終盤判定と未設定", () =>
            {
                var state = new BoardMirror(40, 40);
                state.P[0].Life = state.P[1].Life = 6;
                state.FusionGauge = (int)FusionStage.Fusion;
                Check(!BattleMusic.ShouldPlayTrump(state), "双方6");
                foreach (var player in state.P)
                {
                    player.Life = 5;
                    Check(BattleMusic.ShouldPlayTrump(state), "片方5");
                    player.Life = 6;
                }
                state.FusionGauge = (int)FusionStage.Singularity;
                Check(BattleMusic.ShouldPlayTrump(state), "特異点");
                Eq("bgm_battle", BattleMusic.Track(null, false), "未設定");
                Eq("bgm_battle", BattleMusic.Track(null, true), "未設定の終盤");
            });

            foreach (var (color, key) in new[] {
                (CardColor.Fire, "fire"), (CardColor.Water, "water"), (CardColor.Nature, "wind"),
                (CardColor.Earth, "earth"), (CardColor.Light, "light"), (CardColor.Dark, "dark"),
                (CardColor.Neutral, "none") })
            foreach (bool trump in new[] { false, true })
            {
                string name = "bgm_" + key + (trump ? "_trump" : "_normal");
                T(name, () =>
                {
                    Eq(name, BattleMusic.Track(color, trump), "属性別BGM");
                    string audio = System.IO.Path.Combine(ProjectRoot, "MiraesChronicle", "Assets", "Resources", "Audio");
                    Check(System.IO.File.Exists(System.IO.Path.Combine(audio, name + ".ogg")), name + ".ogg");
                    Eq(1, System.IO.Directory.GetFiles(audio, name + ".*").Count(f => !f.EndsWith(".meta")), "同名音源");
                });
            }

            // ---------------------------------------------------------------- 1. マリガンの候補 API
            T("UF-01 mulligan: engine candidate API bounds the UI, one redraw only", () =>
            {
                var g = new GameEngine();
                var d = DeckDefinitions.All[0].Cards;
                g.StartGame(7, d, d, 1);
                var hand = g.State.Players[0].Hand.Select(c => c.Id).ToList();
                var cand = g.GetMulliganCandidates(0);
                Check(cand.SequenceEqual(hand), "candidates = hand");
                Eq(FailReason.None, g.CheckMulligan(0, new int[0]), "0 cards ok");
                Eq(FailReason.None, g.CheckMulligan(0, hand.Take(3).ToArray()), "3 cards ok");
                Eq(FailReason.None, g.CheckMulligan(0, hand.ToArray()), "all cards ok");
                Eq(FailReason.InvalidTarget, g.CheckMulligan(0, new[] { hand[0], hand[0] }), "duplicate rejected");
                int deckCard = g.State.Players[0].Deck[0].Id;
                Eq(FailReason.InvalidTarget, g.CheckMulligan(0, new[] { deckCard }), "non-candidate rejected");
                var m = new InteractionStateMachine(g, 0);
                Check(m.MulliganCandidates.SequenceEqual(cand), "ISM uses the candidate API");
                m.ToggleMulligan(deckCard); Eq(0, m.MulliganPicks.Count, "outside candidates cannot be picked");
                foreach (var id in hand.Take(4)) m.ClickHandCard(id);
                Check(m.CanConfirm, "4 picks confirmable");
                var a = m.Confirm();
                Check(a.HasValue && a.Value.MulliganIds.Length == 4, "4 returned");
                Check(g.Apply(a.Value).Ok, "applied");
                Eq(0, g.GetMulliganCandidates(0).Count, "no candidates after redraw");
                Eq(FailReason.MulliganPhase, g.CheckMulligan(0, new int[0]), "second redraw refused");
                Check(!g.Apply(GameAction.Mulligan(0, new int[0])).Ok, "engine refuses second redraw");
            });

            // ---------------------------------------------------------------- 1. 効果生成の消去（属性を混ぜる）
            T("UF-02 effect-generation erase: mixed erase pairs are enumerated after the same-color ones", () =>
            {
                var b = new B();
                b.S.Players[0].Resonance[(int)CardColor.Water] = 3; b.S.Players[0].Resonance[(int)CardColor.Dark] = 3;
                b.S.Pending = new PendingChoice { Kind = PendingChoiceKind.ResonanceErase, Player = 0, EraseCount = 2, PendingGenColor = CardColor.Fire, PendingGenAmount = 2 };
                var g = b.E();
                var legal = g.GetLegalActions(0);
                Check(legal.All(x => x.Type == ActionType.ChooseErase && x.EraseColors.Length == 2), "all erase 2");
                // 先頭は従来の列挙と同じ（同じ属性 2 個。表示順で火→水→闇）
                Check(legal[0].EraseColors.All(c => c == (int)CardColor.Fire), "first = fire x2 (unchanged)");
                Check(legal[1].EraseColors.All(c => c == (int)CardColor.Water), "second = water x2");
                Check(legal[2].EraseColors.All(c => c == (int)CardColor.Dark), "third = dark x2");
                var mixed = legal.Skip(3).ToList();
                Eq(3, mixed.Count, "fire+water, fire+dark, water+dark");
                Check(mixed.All(x => x.EraseColors.Distinct().Count() == 2), "mixed pairs");
                var wd = mixed.First(x => x.EraseColors.Contains((int)CardColor.Water) && x.EraseColors.Contains((int)CardColor.Dark));
                var r = g.Apply(wd); Check(r.Ok, "mixed erase accepted " + r.Reason);
                var p = g.State.Players[0];
                Eq(2, p.ResonanceOf(CardColor.Fire), "fire generated");
                Eq(2, p.ResonanceOf(CardColor.Water), "water -1"); Eq(2, p.ResonanceOf(CardColor.Dark), "dark -1");
                Eq(Rules.ResonanceCap, p.ResonanceTotal, "cap");
            });
            T("UF-03 effect-generation erase UI: pick colors one by one within the engine's combos", () =>
            {
                var b = new B();
                b.S.Players[0].Resonance[(int)CardColor.Water] = 1; b.S.Players[0].Resonance[(int)CardColor.Dark] = 5;
                b.S.Pending = new PendingChoice { Kind = PendingChoiceKind.ResonanceErase, Player = 0, EraseCount = 2, PendingGenColor = CardColor.Fire, PendingGenAmount = 2 };
                var g = b.E();
                var m = new InteractionStateMachine(g, 0);
                Eq(UiState.PendingErase, m.State, "pending erase");
                Check(m.ErasePicks != null, "multi pick mode");
                Check(m.Options.Select(o => o.Color).SequenceEqual(new[] { CardColor.Fire, CardColor.Water, CardColor.Dark }), "colors in display order");
                Check(!m.CanConfirm && !m.CanCancel, "nothing picked");
                int water = m.Options.FindIndex(o => o.Color == CardColor.Water), dark = m.Options.FindIndex(o => o.Color == CardColor.Dark);
                m.ChooseOption(water); Eq(1, m.ErasePickCount(CardColor.Water), "water 1");
                m.ChooseOption(water); Eq(0, m.ErasePickCount(CardColor.Water), "only 1 water exists: second click removes");
                m.ChooseOption(water); m.ChooseOption(dark);
                Check(m.CanConfirm, "water+dark confirmable"); Check(m.CanCancel, "cancelable");
                m.Cancel(); Eq(0, m.ErasePickTotal, "cancel clears"); Eq(UiState.PendingErase, m.State, "still pending");
                m.ChooseOption(water); m.ChooseOption(dark);
                var a = m.Confirm();
                Check(a.HasValue && a.Value.Type == ActionType.ChooseErase, "erase action");
                Check(a.Value.EraseColors.OrderBy(x => x).SequenceEqual(new[] { (int)CardColor.Water, (int)CardColor.Dark }.OrderBy(x => x)), "water+dark");
                Check(g.GetLegalActions(0).Any(x => x.EraseColors.SequenceEqual(a.Value.EraseColors)), "taken from the legal list");
                Check(g.Apply(a.Value).Ok, "applied");
                Eq(0, g.State.Players[0].ResonanceOf(CardColor.Water), "water erased"); Eq(4, g.State.Players[0].ResonanceOf(CardColor.Dark), "dark erased");
            });
            T("UF-04 erase choice does not change the generation slot rules", () =>
            {
                // 同じ局面で、同色の消去と混在の消去を選んでも、生成枠・頻度枠の消費は同じ
                Func<int, GameEngine> run = pick =>
                {
                    var b = new B(); b.Energies(0, "fire_imp", 3); var c = b.Hand(0, "ember_priestess");
                    b.S.Players[0].Resonance[(int)CardColor.Water] = 3; b.S.Players[0].Resonance[(int)CardColor.Dark] = 3;
                    var g = b.E();
                    Check(g.Apply(GameAction.Play(0, c.Id, Target.None)).Ok, "play");
                    Eq(PendingChoiceKind.ResonanceErase, g.State.Pending.Kind, "pending erase");
                    var legal = g.GetLegalActions(0);
                    Check(g.Apply(legal[pick]).Ok, "erase");
                    return g;
                };
                var g1 = run(0); var g2 = run(1);
                Eq(g1.State.Players[0].EffectGenUsedThisTurn, g2.State.Players[0].EffectGenUsedThisTurn, "gen used same");
                Eq(1, g1.State.Players[0].EffectGenUsedThisTurn, "1 generated");
                Check(g1.State.Players[0].UsedGenKeys.SetEquals(g2.State.Players[0].UsedGenKeys), "keys same");
            });
            T("UF-05 charge at cap: the erased color may differ from the generated one", () =>
            {
                // チャージ時の消去は常に 1 個（生成 1 個で上限を 1 超える）。生成した属性と別の属性を消せる（混在の選択）
                var b = new B(); var c = b.Hand(0, "gale_rider");
                b.S.Players[0].Resonance[(int)CardColor.Fire] = 3; b.S.Players[0].Resonance[(int)CardColor.Water] = 3;
                var g = b.E();
                var windCharges = g.GetLegalActions(0).Where(x => x.Type == ActionType.Charge && x.ColorChoice == (int)CardColor.Nature).ToList();
                Check(windCharges.Select(x => x.EraseColors[0]).OrderBy(x => x).SequenceEqual(new[] { (int)CardColor.Fire, (int)CardColor.Water, (int)CardColor.Nature }.OrderBy(x => x)),
                    "erase fire / water / the generated wind");
                var m = new InteractionStateMachine(g, 0);
                m.ClickHandCard(c.Id); m.ChooseCharge();
                m.ChooseOption(m.Options.FindIndex(o => o.Color == CardColor.Nature)); Eq(UiState.ChargeErase, m.State, "erase choice");
                m.ChooseOption(m.Options.FindIndex(o => o.Color == CardColor.Water));
                var a = m.Confirm(); Check(a.HasValue, "submit");
                Check(g.Apply(a.Value).Ok, "applied");
                var p = g.State.Players[0];
                Eq(1, p.ResonanceOf(CardColor.Nature), "wind generated"); Eq(2, p.ResonanceOf(CardColor.Water), "water erased"); Eq(3, p.ResonanceOf(CardColor.Fire), "fire kept");
            });

            // ---------------------------------------------------------------- 2. 自分が選ぶ捨てる札
            T("UF-06 reaction self-discard (water+water): the player picks the card, cancel keeps everything", () =>
            {
                var b = new B(); var h1 = b.Hand(0, "squirrel"); var h2 = b.Hand(0, "old_golem"); var h3 = b.Hand(0, "squire");
                b.S.Players[0].Resonance[(int)CardColor.Water] = 2;
                var g = b.E();
                var m = new InteractionStateMachine(g, 0);
                m.OpenReactMenu();
                Check(!m.ChooseOption(m.Options.FindIndex(o => o.Reaction.Id == "water_water")).HasValue, "selection required");
                Eq(UiState.OwnDiscard, m.State, "own discard");
                Check(!m.OwnDiscardToBottom, "discard");
                Check(m.Options.Select(o => o.CardId).OrderBy(x => x).SequenceEqual(new[] { h1.Id, h2.Id, h3.Id }.OrderBy(x => x)), "all hand cards");
                Check(!m.CanConfirm, "nothing selected"); Check(m.CanCancel, "cancelable before confirm");
                m.Cancel(); Eq(UiState.Idle, m.State, "back to idle"); Eq(2, g.State.Players[0].ResonanceTotal, "resonance kept"); Eq(3, g.State.Players[0].Hand.Count, "hand kept");
                m.OpenReactMenu(); m.ChooseOption(m.Options.FindIndex(o => o.Reaction.Id == "water_water"));
                m.ClickHandCard(h2.Id); // 最もコストが高い札（既定のコスト最小とは別）
                var a = m.Confirm();
                Check(a.HasValue && a.Value.Type == ActionType.React && a.Value.DiscardId == h2.Id && a.Value.DiscardChosen, "discard golem");
                Check(g.GetLegalActions(0).Any(x => x.DiscardChosen && x.Type == ActionType.React && x.DiscardId == h2.Id), "choice from the legal list");
                Check(g.Apply(a.Value).Ok, "applied");
                Check(g.State.Players[0].Graveyard.Any(x => x.Id == h2.Id), "golem discarded");
                Check(g.State.Players[0].Hand.Any(x => x.Id == h1.Id), "squirrel kept");
                Eq(4, g.State.Players[0].Hand.Count, "2 left + drew 2");
            });
            T("UF-07 card self-discard (wisdom tide): the played card is not a candidate, cancel returns to the menu", () =>
            {
                var b = new B(); b.Energies(0, "coral_keeper", 4);
                var w = b.Hand(0, "wisdom_tide"); var h1 = b.Hand(0, "squirrel"); var h2 = b.Hand(0, "old_golem");
                var g = b.E();
                var m = new InteractionStateMachine(g, 0);
                m.ClickHandCard(w.Id);
                Check(!m.ChooseUse().HasValue, "selection required"); Eq(UiState.OwnDiscard, m.State, "own discard");
                Check(m.Options.Select(o => o.CardId).OrderBy(x => x).SequenceEqual(new[] { h1.Id, h2.Id }.OrderBy(x => x)), "candidates exclude the played card");
                m.Cancel(); Eq(UiState.CardMenu, m.State, "back to card menu"); Eq(w.Id, m.SelectedCard, "same card");
                m.ChooseUse(); m.ChooseOption(m.Options.FindIndex(o => o.CardId == h2.Id));
                var a = m.Confirm(); Check(a.HasValue && a.Value.DiscardId == h2.Id, "golem");
                Check(g.Apply(a.Value).Ok, "applied");
                Check(g.State.Players[0].Graveyard.Any(x => x.Id == h2.Id), "golem discarded");
                Eq(4, g.State.Players[0].Hand.Count, "squirrel + drew 3");
            });
            T("UF-08 reaction put-to-bottom (water+wind): the player picks the card", () =>
            {
                var b = new B(); var u = b.Unit(0, "squirrel"); var h1 = b.Hand(0, "squirrel"); var h2 = b.Hand(0, "old_golem");
                b.S.Players[0].Resonance[(int)CardColor.Water] = 1; b.S.Players[0].Resonance[(int)CardColor.Nature] = 1;
                var g = b.E();
                var m = new InteractionStateMachine(g, 0);
                m.OpenReactMenu();
                m.ChooseOption(m.Options.FindIndex(o => o.Reaction.Id == "water_wind"));
                Eq(UiState.OwnDiscard, m.State, "own discard (unit target was fixed)"); Check(m.OwnDiscardToBottom, "to deck bottom");
                m.ClickHandCard(h2.Id);
                var a = m.Confirm(); Check(a.HasValue && a.Value.DiscardId == h2.Id && a.Value.Targets.Count == 1 && a.Value.Targets[0].UnitId == u.Id, "golem, unit target kept");
                Check(g.Apply(a.Value).Ok, "applied");
                var deck = g.State.Players[0].Deck;
                Check(deck.Any(x => x.Id == h2.Id), "golem in deck");
                Check(g.State.Players[0].Hand.Any(x => x.Id == h1.Id), "squirrel kept");
            });
            T("UF-09 CPU keeps its default discard choice and never sends a discard-choice variant", () =>
            {
                var b = new B(); var h1 = b.Hand(0, "squirrel"); var h2 = b.Hand(0, "old_golem");
                b.S.Players[0].Resonance[(int)CardColor.Water] = 2;
                var g = b.E();
                var legal = g.GetLegalActions(0);
                int canon = legal.FindIndex(x => x.Type == ActionType.React && !x.DiscardChosen);
                int variant = legal.FindIndex(x => x.Type == ActionType.React && x.DiscardChosen);
                Check(canon >= 0 && variant > canon, "canonical first, variants after");
                Eq(h1.Id, legal[canon].DiscardId, "default = lowest cost");
                Eq(2, legal.Count(x => x.DiscardChosen), "one variant per hand card");
                var cpu = new CpuPlayer(0);
                var d = cpu.Decide(g);
                Check(!d.DiscardChosen, "cpu uses canonical actions");
                // CPU 同士の対局（水を含むデッキ）が選択待ちで止まらない
                var decks = DeckDefinitions.All.Where(x => x.Cards.Any(id => id == "wisdom_tide")).ToList();
                if (decks.Count == 0) decks = DeckDefinitions.All.ToList();
                for (int i = 0; i < 6; i++)
                {
                    var ge = new GameEngine(); var dk = decks[i % decks.Count].Cards;
                    ge.StartGame(900 + i, dk, dk, -1);
                    var c0 = new CpuPlayer(0); var c1 = new CpuPlayer(1); int guard = 0;
                    while (!ge.State.IsOver)
                    {
                        if (++guard > 3000) throw new Exception("stuck");
                        int actor = InteractionStateMachine.NextActor(ge.State);
                        var act = (actor == 0 ? c0 : c1).Decide(ge);
                        Check(!act.DiscardChosen, "no variants from cpu");
                        Check(ge.Apply(act).Ok, "cpu action ok");
                    }
                }
            });

            // ---------------------------------------------------------------- 3. 「最大 N 体まで」の対象
            T("UF-10 up-to-N reaction: the player chooses the number of targets even when candidates fit", () =>
            {
                var b = new B(); var u1 = b.Unit(0, "squirrel"); var u2 = b.Unit(0, "old_golem");
                b.S.Players[0].Resonance[(int)CardColor.Earth] = 1; b.S.Players[0].Resonance[(int)CardColor.Light] = 1;
                var g = b.E();
                var m = new InteractionStateMachine(g, 0);
                m.OpenReactMenu();
                Check(!m.ChooseOption(m.Options.FindIndex(o => o.Reaction.Id == "earth_light")).HasValue, "not auto-adopted");
                Eq(UiState.ReactTarget, m.State, "choose targets"); Eq(2, m.Highlights.Count, "2 candidates (max 4)");
                Check(m.CanConfirm, "0 targets is confirmable"); Check(m.Prompt().Contains("0体も可"), "prompt says 0 is allowed");
                m.ClickUnit(u2.Id, 0);
                var a = m.Confirm();
                // スロット 1（スロット 0 の対象から 1 体）は候補 1 体なので自動
                Check(a.HasValue && a.Value.Targets.Count == 1 && a.Value.Targets[0].UnitId == u2.Id && a.Value.ReactTargetsExplicit, "1 of 2");
                int h1 = u1.Health, h2 = u2.Health;
                Check(g.Apply(a.Value).Ok, "applied");
                Eq(h1, g.State.FindOnBattle(u1.Id).Health, "u1 untouched"); Eq(h2 + 1, g.State.FindOnBattle(u2.Id).Health, "u2 +0/+1");
                Check(g.State.FindOnBattle(u2.Id).GrantedProtection, "u2 protection");
            });
            T("UF-11 up-to-N reaction with 0 targets: that clause is unused, the other slot still resolves", () =>
            {
                var b = new B(); var u1 = b.Unit(0, "squirrel"); var u2 = b.Unit(0, "old_golem");
                b.S.Players[0].Resonance[(int)CardColor.Light] = 2;
                var g = b.E();
                int a1 = u1.Atk, hp1 = u1.Health, a2 = u2.Atk, hp2 = u2.Health;
                var m = new InteractionStateMachine(g, 0);
                m.OpenReactMenu();
                m.ChooseOption(m.Options.FindIndex(o => o.Reaction.Id == "light_light"));
                Eq(UiState.ReactTarget, m.State, "slot 0");
                Check(!m.Confirm().HasValue, "0 targets: on to slot 1"); Eq(1, m.ReactSlot, "slot 1 (one ally, 2 candidates)");
                var a = m.ClickUnit(u2.Id, 0);
                Check(a.HasValue && a.Value.Targets.Count == 0 && a.Value.Targets2.Count == 1, "slot0 none, slot1 u2");
                Check(g.Apply(a.Value).Ok, "applied"); Eq(0, g.State.Players[0].ResonanceTotal, "consumed 2");
                var v1 = g.State.FindOnBattle(u1.Id); var v2 = g.State.FindOnBattle(u2.Id);
                Eq(a1, v1.Atk, "u1 atk"); Eq(hp1, v1.Health, "u1 hp");
                Eq(a2, v2.Atk, "u2 atk (slot0 +1/+1 not applied)"); Eq(hp2 + 1, v2.Health, "u2 +0/+1 from slot 1");
                // 明示しない（従来の）行動は、主対象が空なら従来どおり選び直す
                var b2 = new B(); var w1 = b2.Unit(0, "squirrel"); b2.Unit(0, "old_golem");
                b2.S.Players[0].Resonance[(int)CardColor.Light] = 2;
                var g2 = b2.E(); int wa = w1.Atk;
                var old = GameAction.React(0, CardColor.Light, CardColor.Light);
                Check(g2.Apply(old).Ok, "legacy action");
                Eq(wa + 1, g2.State.FindOnBattle(w1.Id).Atk, "refilled as before");
            });
            T("UF-12 fixed-count slots keep auto adoption; target-less reactions stay undeclarable", () =>
            {
                var b = new B(); var u = b.Unit(0, "squirrel");
                b.S.Players[0].Resonance[(int)CardColor.Fire] = 2;
                var g = b.E();
                var m = new InteractionStateMachine(g, 0);
                m.OpenReactMenu();
                var a = m.ChooseOption(m.Options.FindIndex(o => o.Reaction.Id == "fire_fire"));
                Check(a.HasValue && a.Value.Targets.Count == 1 && a.Value.Targets[0].UnitId == u.Id, "single fixed target auto");
                var b2 = new B(); b2.S.Players[0].Resonance[(int)CardColor.Light] = 2;
                var g2 = b2.E();
                Eq(FailReason.ReactionNotDeclarable, g2.CheckReact(0, CardColor.Light, CardColor.Light), "no ally: not declarable");
                Check(!g2.GetLegalActions(0).Any(x => x.Type == ActionType.React), "not in legal list");
                // 対象数が定まったスロットは UpTo ではない
                Check(Reactions.Get(CardColor.Fire, CardColor.Fire).Slots.All(s => !s.UpTo), "fire_fire fixed");
                Check(Reactions.Get(CardColor.Light, CardColor.Light).Slots[0].UpTo, "light_light slot0 up to 2");
                Check(!Reactions.Get(CardColor.Light, CardColor.Light).Slots[1].UpTo, "light_light slot1 fixed");
            });

            // ---------------------------------------------------------------- 5. デッキ編集の属性フィルタ
            T("UF-13 deck filter: multi-color cards appear under every color they have", () =>
            {
                var gr = CardDatabase.Get("gale_rider");
                Check(Rules.MatchesColorFilter(gr, CardColor.Fire), "fire");
                Check(Rules.MatchesColorFilter(gr, CardColor.Nature), "wind");
                Check(!Rules.MatchesColorFilter(gr, CardColor.Water), "not water");
                Check(!Rules.MatchesColorFilter(gr, CardColor.Neutral), "not neutral");
                Check(Rules.MatchesColorFilter(CardDatabase.Get("old_golem"), CardColor.Neutral), "neutral card under neutral");
                foreach (var d in CardDatabase.All)
                    foreach (var c in Rules.ColorOrder)
                    {
                        bool before = d.Color == c; // 従来（主属性）で出ていたカードは引き続き出る
                        if (before) Check(Rules.MatchesColorFilter(d, c), "kept " + d.Id);
                        if (Rules.MatchesColorFilter(d, c) && !before) Check(d.IsMultiColor && c != CardColor.Neutral, "only secondary colors added " + d.Id);
                    }
            });

            // ---------------------------------------------------------------- 6. BoardMirror
            T("UF-14 mirror: generation count, marker and effective cost come from events (no look-ahead)", () =>
            {
                var b = new B(); b.Energies(0, "shadow_altar_keeper", 4);
                var bc = b.Hand(0, "blood_contractor"); var merc = b.Hand(0, "mercenary");
                b.S.FusionGauge = 3; // 接触
                var g = b.E();
                var mirror = BoardMirror.FromState(g.State);
                Eq("", mirror.Diff(g.State), "start");
                var mMerc = mirror.FindAny(merc.Id);
                Eq(g.EffectiveCostFor(0, merc), mirror.EffectiveCost(mMerc), "cost equal before");
                Eq(3, mirror.EffectiveCost(mMerc), "contact -1");
                Eq(Rules.EffectGenCapPerTurn, mirror.P[0].EffectGenLeft, "gen left 2");
                var r = g.Apply(GameAction.Play(0, bc.Id, Target.None));
                Check(r.Ok, "play");
                Eq(4, g.EffectiveCostFor(0, merc), "engine already has no contact discount");
                bool sawLag = false, sawGenLag = false;
                foreach (var e in r.Events)
                {
                    if (e.Type == EventType.ContactDiscountUsed && mirror.EffectiveCost(mMerc) == 3) sawLag = true;
                    if (e.Type == EventType.EffectGenerationUsed && mirror.P[0].EffectGenUsed == 0 && mirror.GenMarker(mirror.FindBattle(bc.Id)) == null) sawGenLag = true;
                    mirror.Apply(e);
                }
                Check(sawLag, "mirror cost changed only at the event"); Check(sawGenLag, "generation count/marker changed only at the event");
                Eq(4, mirror.EffectiveCost(mirror.FindAny(merc.Id)), "cost after");
                Eq(1, mirror.P[0].EffectGenUsed, "gen used"); Eq(1, mirror.P[0].EffectGenLeft, "gen left 1");
                Eq(BoardMirror.GenMarkerText, mirror.GenMarker(mirror.FindBattle(bc.Id)), "marker");
                Eq("", mirror.Diff(g.State), "mirror equals engine");
                // 接触の代用を見送ってから、従来と同じターン切り替えを検証する。
                var skip = g.GetLegalActions(0).Single(a => a.Type == ActionType.ChooseContact && a.ContactFaction == Faction.None);
                var skipped = g.Apply(skip);
                Check(skipped.Ok, "接触を見送り");
                foreach (var e in skipped.Events) mirror.Apply(e);
                // ターンが替わると戻る
                var r2 = g.Apply(GameAction.EndTurn(0)); foreach (var e in r2.Events) mirror.Apply(e);
                var r3 = g.Apply(GameAction.EndTurn(1)); foreach (var e in r3.Events) mirror.Apply(e);
                Eq("", mirror.Diff(g.State), "after turns");
                Eq(0, mirror.P[0].EffectGenUsed, "gen reset"); Check(!mirror.P[0].ContactDiscountUsed, "contact reset");
            });
            T("UF-15 mirror: revived card cost reduction is copied; hidden hands stay hidden", () =>
            {
                var b = new B(); var dead = b.Unit(0, "old_golem"); b.S.Players[0].Battle.Remove(dead); dead.Zone = Zone.Graveyard; b.S.Players[0].Graveyard.Add(dead);
                b.S.Players[0].Resonance[(int)CardColor.Earth] = 1; b.S.Players[0].Resonance[(int)CardColor.Dark] = 1;
                b.Hand(1, "squire");
                var g = b.E();
                var mirror = BoardMirror.FromState(g.State);
                var r = g.Apply(GameAction.React(0, CardColor.Earth, CardColor.Dark));
                Check(r.Ok, "revive " + r.Reason);
                foreach (var e in r.Events) mirror.Apply(e);
                var mh = mirror.FindAny(dead.Id);
                Check(mh != null && mh.CostReduction == 1, "reduction copied");
                Eq(g.EffectiveCostFor(0, g.State.Find(dead.Id)), mirror.EffectiveCost(mh), "effective cost equal");
                Eq("", mirror.Diff(g.State), "diff");
                var e2 = g.Apply(GameAction.EndTurn(0)); foreach (var e in e2.Events) mirror.Apply(e);
                Eq(0, mirror.FindAny(dead.Id).CostReduction, "reduction ends with the turn"); Eq("", mirror.Diff(g.State), "diff after turn");
                // 隠匿：自分視点の状態から作った写しは、相手の手札の中身を持たない（新しい写しの値は公開情報だけ）
                var view = BoardMirror.FromState(g.GetPlayerView(0));
                Check(view.P[1].Hand.All(c => c.DefId == CardDatabase.UnknownDef.Id), "opponent hand hidden");
                Eq(g.State.Players[1].EffectGenUsedThisTurn, view.P[1].EffectGenUsed, "public counter");
            });

            // ---------------------------------------------------------------- 7. 同名スタックの組分け
            T("UF-16 stacks: 5 or more identical units are grouped, 4 or fewer stay separate", () =>
            {
                Func<int, MirrorCard> mk = id => new MirrorCard { Id = id, DefId = "squirrel", Owner = 0, Atk = 2, Health = 1, MaxHp = 1 };
                var four = Enumerable.Range(1, 4).Select(mk).ToList();
                var g4 = UnitStacks.Group(four, null);
                Eq(4, g4.Count, "4 separate"); Check(g4.All(x => x.Count == 1), "singles");
                var five = Enumerable.Range(1, 5).Select(mk).ToList();
                var g5 = UnitStacks.Group(five, null);
                Eq(1, g5.Count, "1 stack"); Eq(5, g5[0].Count, "x5");
                Check(g5[0].Select(x => x.Id).SequenceEqual(new[] { 1, 2, 3, 4, 5 }), "order kept");
                Eq(5, UnitStacks.MinStack, "threshold");
            });
            T("UF-17 stacks: units in different states form different groups", () =>
            {
                Func<int, MirrorCard> mk = id => new MirrorCard { Id = id, DefId = "squirrel", Owner = 0, Atk = 2, Health = 1, MaxHp = 1 };
                // 5 体＋ダメージを受けた 1 体 → 5 体の組と 1 体
                var list = Enumerable.Range(1, 6).Select(mk).ToList(); list[5].MaxHp = 2; list[5].Health = 1;
                var g = UnitStacks.Group(list, null); Eq(2, g.Count, "5 + 1"); Eq(5, g[0].Count, "stack");
                // 5 体の中の 1 体だけタップ → 4 + 1 で圧縮が解ける
                list = Enumerable.Range(1, 5).Select(mk).ToList(); list[2].Tapped = true;
                g = UnitStacks.Group(list, null); Eq(5, g.Count, "all separate");
                // 5 体＋タップ 5 体 → 2 組（並び順は最初の個体の位置）
                list = Enumerable.Range(1, 10).Select(mk).ToList(); for (int i = 0; i < 10; i += 2) list[i].Tapped = true;
                g = UnitStacks.Group(list, null); Eq(2, g.Count, "2 stacks"); Check(g.All(x => x.Count == 5), "5 each");
                Check(g[0][0].Tapped && !g[1][0].Tapped, "first stack at the first unit's position");
                // 状態の項目ごとに別の組になる
                var tweaks = new List<Action<MirrorCard>> {
                    c => c.Atk = 3, c => c.Health = 2, c => c.Sick = true, c => c.ActionsUsed = 1, c => c.ExtraAction = true,
                    c => c.Protection = true, c => c.Stealth = true, c => c.Evasion = 1, c => c.GrantedReduction = 1,
                    c => { c.Delayed = true; c.DelayedUntilTurn = 5; }, c => c.Owner = 1, c => c.DefId = "squire" };
                foreach (var tw in tweaks)
                {
                    list = Enumerable.Range(1, 10).Select(mk).ToList();
                    for (int i = 5; i < 10; i++) tw(list[i]);
                    g = UnitStacks.Group(list, null); Eq(2, g.Count, "state split");
                }
                // 生成済みマーカーの違い
                list = Enumerable.Range(1, 10).Select(mk).ToList();
                g = UnitStacks.Group(list, c => c.Id > 5 ? "生成済み" : null); Eq(2, g.Count, "marker split");
            });
            T("UF-18 stacks: an operation on a stack acts on exactly one unit", () =>
            {
                var b = new B();
                var units = Enumerable.Range(0, 5).Select(i => b.Unit(0, "squirrel")).ToList();
                var g = b.E();
                var mirror = BoardMirror.FromState(g.State);
                var groups = UnitStacks.Group(mirror.P[0].Battle, mirror.GenMarker);
                Eq(1, groups.Count, "one stack of 5");
                var members = groups[0].Select(x => x.Id).ToList();
                int pick = UnitStacks.PickMember(members, id => g.CheckAttacker(0, id) == FailReason.None);
                Eq(members[members.Count - 1], pick, "last eligible member");
                var m = new InteractionStateMachine(g, 0);
                m.ClickUnit(pick, 0); Eq(UiState.AttackSelect, m.State, "attack select for one unit");
                var a = m.ClickPlayer(1);
                Check(a.HasValue && a.Value.Type == ActionType.Attack && a.Value.CardId == pick, "one attacker");
                var r = g.Apply(a.Value); Check(r.Ok, "applied");
                foreach (var e in r.Events) mirror.Apply(e);
                Eq(1, mirror.P[0].Battle.Count(x => x.Tapped), "exactly one unit acted");
                var after = UnitStacks.Group(mirror.P[0].Battle, mirror.GenMarker);
                Eq(5, after.Count, "4 + 1: stack dissolves");
                // 反応の複数選択では、未選択の候補を 1 体ずつ足す
                Check(UnitStacks.PickMember(members, id => id != members[4] && id != members[3]) == members[2], "next unpicked from the end");
                Eq(-1, UnitStacks.PickMember(members, id => false), "none eligible");
            });

            // ---------------------------------------------------------------- 通し（新しい状態を含めて止まらない）
            T("UF-19 full games through the UI with the new choice states", () =>
            {
                var rng = new Random(23);
                var decks = DeckDefinitions.All;
                var visited = new HashSet<UiState>();
                for (int game = 0; game < 40; game++)
                {
                    var g = new GameEngine();
                    var d0 = decks[(game * 3) % decks.Count].Cards; var d1 = decks[(game * 5 + 1) % decks.Count].Cards;
                    g.StartGame(700 + game, d0, d1, -1);
                    var m = new InteractionStateMachine(g, 0);
                    var cpu = new CpuPlayer(1);
                    int guard = 0;
                    while (!g.State.IsOver)
                    {
                        if (++guard > 5000) throw new Exception("stuck game " + game + " state " + m.State);
                        int actor = InteractionStateMachine.NextActor(g.State);
                        if (actor == 1) { var r1 = g.Apply(cpu.Decide(g)); Check(r1.Ok, "cpu ok " + r1.Reason); m.Sync(); continue; }
                        m.Sync();
                        var a = DriveHuman(m, g, rng);
                        visited.UnionWith(uiVisited);
                        Check(a.HasValue, "UI produced an action in state " + m.State + " (game " + game + ")");
                        var r = g.Apply(a.Value);
                        Check(r.Ok, "UI action rejected by the engine: " + a.Value + " " + r.Reason + " (game " + game + ")");
                        m.Sync();
                    }
                }
                Check(visited.Contains(UiState.ReactTarget), "react target visited (" + string.Join(",", visited) + ")");
            });
        }
    }
}
