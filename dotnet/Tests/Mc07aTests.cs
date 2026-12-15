using System;
using System.Collections.Generic;
using System.Linq;
using MiraesChronicle.AI;
using MiraesChronicle.Core;
using MiraesChronicle.Core.Interaction;

namespace MiraesChronicle.Tests
{
    /// <summary>
    /// MC-20261215-07A: 段階効果の文言（裁定1）・反応分類のデータ化（裁定2）・捨てる札の 2 回選択（裁定4）・効果文の生成修正のテスト。
    /// 捨てる札の 2 回選択は UF 系の番号を続ける（UF-20〜）。
    /// </summary>
    static partial class Program
    {
        static void RunMc07aTests()
        {
            // ---------------------------------------------------------------- 1. 段階効果の文言（裁定1）
            T("ST-01 fusion stage effect texts are the official wording (ruling 1)", () =>
            {
                Eq("複数勢力カード：各ターン最初の1枚はコスト−1／勢力条件を1つ代用（各ターン1回）", Rules.StageEffectText(FusionStage.Contact), "contact");
                Eq("ターン開始時：融合カード2枚から1枚を手札に", Rules.StageEffectText(FusionStage.Crossing), "crossing");
                Eq("複数勢力・融合カードのユニット：+1/+1", Rules.StageEffectText(FusionStage.Fusion), "fusion");
                Eq("到達2ラウンド後：ターン開始時、手番側の全ユニット攻撃力+1（そのターン中）", Rules.StageEffectText(FusionStage.Singularity), "singularity");
                Eq("", Rules.StageEffectText(FusionStage.None), "none");
            });

            // ---------------------------------------------------------------- 2. 反応分類のデータ化（裁定2）
            T("RC-01 reaction categories are data: 4 attack, 6 defense, 7 enhance, 2 disrupt, 2 supply", () =>
            {
                Eq(21, Reactions.All.Count, "21 reactions");
                Func<ReactionCategoryKind, int> n = k => Reactions.All.Count(r => r.Category == k);
                Eq(4, n(ReactionCategoryKind.Attack), "攻");
                Eq(6, n(ReactionCategoryKind.Defense), "守");
                Eq(7, n(ReactionCategoryKind.Enhance), "強");
                Eq(2, n(ReactionCategoryKind.Disrupt), "妨");
                Eq(2, n(ReactionCategoryKind.Supply), "補");
                // 表示の文字も同じ内訳（表示側はデータを読むだけ）
                var icons = Reactions.All.GroupBy(r => Rules.ReactionCategory(r)).ToDictionary(x => x.Key, x => x.Count());
                Eq(4, icons["攻"], "icon 攻"); Eq(6, icons["守"], "icon 守"); Eq(7, icons["強"], "icon 強"); Eq(2, icons["妨"], "icon 妨"); Eq(2, icons["補"], "icon 補");
                Eq(5, icons.Count, "5 kinds only");
            });
            T("RC-02 ruling 2: the four changed reactions, lava fortress stays enhance", () =>
            {
                Func<string, ReactionDefinition> R = id => Reactions.All.Single(r => r.Id == id);
                Eq("大地の守護", R("earth_earth").Name, "name"); Eq("守", Rules.ReactionCategory(R("earth_earth")), "大地の守護 強→守");
                Eq("深淵の壁", R("water_earth").Name, "name"); Eq("守", Rules.ReactionCategory(R("water_earth")), "深淵の壁 強→守");
                Eq("顕光の壁", R("earth_light").Name, "name"); Eq("守", Rules.ReactionCategory(R("earth_light")), "顕光の壁 強→守");
                Eq("影の代償", R("dark_dark").Name, "name"); Eq("攻", Rules.ReactionCategory(R("dark_dark")), "影の代償 妨→攻");
                Eq("溶岩要塞", R("fire_earth").Name, "name"); Eq("強", Rules.ReactionCategory(R("fire_earth")), "溶岩要塞は強のまま");
                Eq("防御", Rules.ReactionCategoryName("守"), "legend");
            });
            T("RC-03 the reaction menu shows the category from the reaction data", () =>
            {
                var b = new B(); b.Unit(0, "squirrel"); b.Unit(1, "squire"); b.Hand(0, "squirrel");
                foreach (var c in Rules.NonNeutralColors) b.S.Players[0].Resonance[(int)c] = 1;
                var g = b.E();
                var m = new InteractionStateMachine(g, 0);
                m.OpenReactMenu();
                Check(m.Options.Count > 0, "options");
                foreach (var o in m.Options) Eq(Rules.ReactionCategoryIcon(o.Reaction.Category), o.Category, "category of " + o.Reaction.Id);
            });

            // ---------------------------------------------------------------- 3. 捨てる札の 2 回選択（裁定4）
            T("UF-20 linked reaction + card both discard: two choices, back returns to the first choice", () =>
            {
                var b = new B(); b.Energies(0, "coral_keeper", 4);
                var w = b.Hand(0, "wisdom_tide"); var h1 = b.Hand(0, "squirrel"); var h2 = b.Hand(0, "old_golem"); var h3 = b.Hand(0, "squire");
                b.S.Players[0].Resonance[(int)CardColor.Water] = 1;
                var g = b.E();
                var m = new InteractionStateMachine(g, 0);
                m.ClickHandCard(w.Id); Check(m.HasLinkCandidates(), "link candidates");
                m.ChooseUseLinked(); Eq(UiState.LinkMenu, m.State, "link menu");
                int li = m.Options.FindIndex(o => o.Reaction != null && o.Reaction.Id == "water_water");
                Check(li >= 0 && m.Options[li].Enabled, "water+water linked");
                Check(!m.ChooseOption(li).HasValue, "selection required");
                Eq(UiState.OwnDiscard, m.State, "own discard"); Eq(2, m.OwnDiscardStepCount, "two choices"); Eq(0, m.OwnDiscardStep, "first");
                Check(m.OwnDiscardSource.Contains("清流循環"), "first is the reaction: " + m.OwnDiscardSource);
                Check(m.Prompt().StartsWith("（1/2）"), m.Prompt());
                Check(m.Options.Select(o => o.CardId).OrderBy(x => x).SequenceEqual(new[] { h1.Id, h2.Id, h3.Id }.OrderBy(x => x)), "first candidates exclude the played card");
                // 1 回目を確定 → 2 回目へ（行動はまだ送らない）
                m.ClickHandCard(h2.Id);
                Check(!m.Confirm().HasValue, "first confirm does not send");
                Eq(UiState.OwnDiscard, m.State, "still choosing"); Eq(1, m.OwnDiscardStep, "second"); Eq(h2.Id, m.OwnDiscardFirstPick, "first pick kept");
                Check(m.OwnDiscardSource.Contains("知恵の大潮"), "second is the card: " + m.OwnDiscardSource);
                Check(m.Prompt().StartsWith("（2/2）"), m.Prompt());
                Check(m.Options.Select(o => o.CardId).OrderBy(x => x).SequenceEqual(new[] { h1.Id, h3.Id }.OrderBy(x => x)), "second candidates exclude the first pick");
                Check(!m.CanConfirm && m.CanCancel, "nothing selected yet, can go back");
                // 確定前は戻れる：1 回目の選択に戻り、選んでいた札が選ばれた状態
                m.Cancel();
                Eq(UiState.OwnDiscard, m.State, "back to first"); Eq(0, m.OwnDiscardStep, "first again"); Eq(0, m.OwnDiscardFirstPick, "first pick cleared");
                Check(m.SelectedOption >= 0 && m.Options[m.SelectedOption].CardId == h2.Id, "previous first pick preselected");
                Eq(1, g.State.Players[0].ResonanceTotal, "nothing consumed"); Eq(4, g.State.Players[0].Hand.Count, "hand kept");
                // 1 回目を選び直す
                m.ClickHandCard(h3.Id);
                Check(!m.Confirm().HasValue, "first confirm again");
                Check(m.Options.Select(o => o.CardId).OrderBy(x => x).SequenceEqual(new[] { h1.Id, h2.Id }.OrderBy(x => x)), "second candidates follow the new first pick");
                m.ClickHandCard(h2.Id);
                var a = m.Confirm();
                Check(a.HasValue && a.Value.Type == ActionType.Play && a.Value.CardId == w.Id, "play wisdom tide");
                Eq(h3.Id, a.Value.DiscardId, "first discard (reaction)"); Eq(h2.Id, a.Value.DiscardId2, "second discard (card)");
                Check(a.Value.DiscardChosen && a.Value.LinkedA == (int)CardColor.Water && a.Value.LinkedB == (int)CardColor.Water, "linked water+water");
                Check(g.GetLegalActions(0).Any(x => x.DiscardChosen && x.CardId == w.Id && x.DiscardId == h3.Id && x.DiscardId2 == h2.Id), "choice from the legal list");
                var r = g.Apply(a.Value); Check(r.Ok, "applied " + r.Reason);
                var gy = g.State.Players[0].Graveyard;
                Check(gy.Any(x => x.Id == h3.Id) && gy.Any(x => x.Id == h2.Id), "both chosen cards discarded");
                Check(g.State.Players[0].Hand.Any(x => x.Id == h1.Id), "squirrel kept");
                // 4 枚 → 使用 3 → 反応で 1 枚捨てて 2 枚引く 4 → カードで 1 枚捨てて 3 枚引く 6
                Eq(6, g.State.Players[0].Hand.Count, "hand count");
                var discards = r.Events.Where(x => x.Type == EventType.CardDiscarded).Select(x => x.CardId).ToList();
                Check(discards.SequenceEqual(new[] { h3.Id, h2.Id }), "reaction first, then the card");
                Check(g.State.ActionLog.Last().Contains(" dis=" + h3.Id) && g.State.ActionLog.Last().Contains(" dis2=" + h2.Id), "log records both");
            });
            T("UF-21 two choices with put-to-bottom (water+wind) then the card's discard; cancel at the first returns to the menu", () =>
            {
                var b = new B(); b.Energies(0, "coral_keeper", 4); var u = b.Unit(0, "squirrel");
                var w = b.Hand(0, "wisdom_tide"); var h1 = b.Hand(0, "squirrel"); var h2 = b.Hand(0, "old_golem");
                b.S.Players[0].Resonance[(int)CardColor.Nature] = 1;
                var g = b.E();
                var m = new InteractionStateMachine(g, 0);
                m.ClickHandCard(w.Id); m.ChooseUseLinked();
                m.ChooseOption(m.Options.FindIndex(o => o.Reaction != null && o.Reaction.Id == "water_wind"));
                Eq(UiState.OwnDiscard, m.State, "own discard (unit target was fixed)"); Eq(2, m.OwnDiscardStepCount, "two choices");
                Check(m.OwnDiscardToBottom, "first = put to deck bottom");
                m.Cancel(); Eq(UiState.CardMenu, m.State, "first step back to card menu"); Eq(w.Id, m.SelectedCard, "same card");
                m.ChooseUseLinked();
                m.ChooseOption(m.Options.FindIndex(o => o.Reaction != null && o.Reaction.Id == "water_wind"));
                m.ClickHandCard(h2.Id); m.Confirm();
                Eq(1, m.OwnDiscardStep, "second"); Check(!m.OwnDiscardToBottom && m.OwnDiscardFirstToBottom, "second = discard, first = bottom");
                Eq(1, m.Options.Count, "only the squirrel is left");
                m.ClickHandCard(h1.Id);
                var a = m.Confirm();
                Check(a.HasValue && a.Value.DiscardId == h2.Id && a.Value.DiscardId2 == h1.Id, "pair");
                Check(a.Value.LinkedTargets.Count == 1 && a.Value.LinkedTargets[0].UnitId == u.Id, "reaction target kept");
                Check(g.Apply(a.Value).Ok, "applied");
                Check(g.State.Players[0].Deck.Any(x => x.Id == h2.Id), "golem to deck bottom (reaction)");
                Check(g.State.Players[0].Graveyard.Any(x => x.Id == h1.Id), "squirrel discarded (card)");
            });
            T("UF-22 engine: pair variants, defaults unchanged without a second choice, single choice when one card is left", () =>
            {
                Func<int, B> setup = extra =>
                {
                    var b = new B(); b.Energies(0, "coral_keeper", 4);
                    b.Hand(0, "wisdom_tide");
                    if (extra >= 1) b.Hand(0, "squirrel");
                    if (extra >= 2) b.Hand(0, "old_golem");
                    if (extra >= 3) b.Hand(0, "squire");
                    b.S.Players[0].Resonance[(int)CardColor.Water] = 1;
                    return b;
                };
                // 手札（使用するカード以外）3 枚：組は 3×2 = 6 通り
                var b3 = setup(3); var g3 = b3.E();
                var wid = b3.S.Players[0].Hand[0].Id;
                var linked = g3.GetLegalActions(0).Where(x => x.Type == ActionType.Play && x.CardId == wid && x.LinkedA == (int)CardColor.Water && x.LinkedB == (int)CardColor.Water).ToList();
                Eq(1, linked.Count(x => !x.DiscardChosen), "one canonical linked action");
                Eq(6, linked.Count(x => x.DiscardChosen), "6 ordered pairs");
                Check(linked.Where(x => x.DiscardChosen).All(x => x.DiscardId2 > 0 && x.DiscardId != x.DiscardId2 && x.DiscardId != wid && x.DiscardId2 != wid), "distinct, not the played card");
                Check(g3.GetLegalActions(0).All(x => x.DiscardId2 == 0 || (x.DiscardChosen && x.LinkedA >= 0)), "second choice only on linked plays");
                // 選ばない行動（CPU と同じ）は従来の既定：反応がコスト最小、カードが残りのコスト最小を捨てる
                var canon = linked.First(x => !x.DiscardChosen);
                Eq(0, canon.DiscardId2, "canonical has no second choice");
                var r = g3.Apply(canon); Check(r.Ok, "canonical ok");
                var d = r.Events.Where(x => x.Type == EventType.CardDiscarded).Select(x => x.DefId).ToList();
                Check(d.SequenceEqual(new[] { "squirrel", "squire" }), "default discards: " + string.Join(",", d));
                // 2 回目だけが無効（手札に無い）なら従来どおり
                var b3b = setup(3); var g3b = b3b.E();
                var a = linked.First(x => !x.DiscardChosen); a.DiscardId2 = 9999;
                var rb = g3b.Apply(a); Check(rb.Ok, "ok");
                Check(rb.Events.Where(x => x.Type == EventType.CardDiscarded).Select(x => x.DefId).SequenceEqual(new[] { "squirrel", "squire" }), "fallback = default");
                // 使用するカード以外の手札が 1 枚：2 回目の候補が無いので 1 回だけ選ぶ（2 回目はエンジンの既定）
                var b1 = setup(1); var g1 = b1.E();
                var l1 = g1.GetLegalActions(0).Where(x => x.Type == ActionType.Play && x.LinkedA == (int)CardColor.Water && x.LinkedB == (int)CardColor.Water && x.DiscardChosen).ToList();
                Eq(1, l1.Count, "one single variant"); Eq(0, l1[0].DiscardId2, "no second");
                var m = new InteractionStateMachine(g1, 0);
                m.ClickHandCard(b1.S.Players[0].Hand[0].Id); m.ChooseUseLinked();
                m.ChooseOption(m.Options.FindIndex(o => o.Reaction != null && o.Reaction.Id == "water_water"));
                Eq(UiState.OwnDiscard, m.State, "own discard"); Eq(1, m.OwnDiscardStepCount, "single choice");
                Check(!m.Prompt().StartsWith("（"), "single prompt unchanged");
                // カードだけ（連動なし）は従来の 1 回
                var b2 = setup(2); var g2 = b2.E();
                var m2 = new InteractionStateMachine(g2, 0);
                m2.ClickHandCard(b2.S.Players[0].Hand[0].Id); m2.ChooseUse();
                Eq(UiState.OwnDiscard, m2.State, "own discard"); Eq(1, m2.OwnDiscardStepCount, "card only: single choice");
            });
            T("UF-23 CPU never sends a second discard choice; games through the UI with two choices stay legal", () =>
            {
                var b = new B(); b.Energies(0, "coral_keeper", 4);
                b.Hand(0, "wisdom_tide"); b.Hand(0, "squirrel"); b.Hand(0, "old_golem"); b.Hand(0, "squire");
                b.S.Players[0].Resonance[(int)CardColor.Water] = 1;
                var g = b.E();
                var d = new CpuPlayer(0).Decide(g);
                Check(!d.DiscardChosen && d.DiscardId2 == 0, "cpu uses canonical actions");
                var decks = DeckDefinitions.All.Where(x => x.Cards.Any(id => id == "wisdom_tide")).ToList();
                if (decks.Count == 0) decks = DeckDefinitions.All.ToList();
                for (int i = 0; i < 6; i++)
                {
                    var ge = new GameEngine(); var dk = decks[i % decks.Count].Cards;
                    ge.StartGame(950 + i, dk, dk, -1);
                    var c0 = new CpuPlayer(0); var c1 = new CpuPlayer(1); int guard = 0;
                    while (!ge.State.IsOver)
                    {
                        if (++guard > 3000) throw new Exception("stuck");
                        int actor = InteractionStateMachine.NextActor(ge.State);
                        var act = (actor == 0 ? c0 : c1).Decide(ge);
                        Check(act.DiscardId2 == 0, "no second choice from cpu");
                        Check(ge.Apply(act).Ok, "cpu action ok");
                    }
                }
                // UI で 2 回選ぶ行動を作り、エンジンが受け付ける（乱択で 1 回目の選び直しも混ぜる）
                var rng = new Random(7);
                for (int t = 0; t < 20; t++)
                {
                    var bb = new B(); bb.Energies(0, "coral_keeper", 4);
                    bb.Hand(0, "wisdom_tide"); int n = 2 + rng.Next(4);
                    for (int k = 0; k < n; k++) bb.Hand(0, k % 3 == 0 ? "squirrel" : k % 3 == 1 ? "old_golem" : "squire");
                    bb.S.Players[0].Resonance[(int)CardColor.Water] = 1;
                    var gg = bb.E();
                    var mm = new InteractionStateMachine(gg, 0);
                    mm.ClickHandCard(bb.S.Players[0].Hand[0].Id); mm.ChooseUseLinked();
                    mm.ChooseOption(mm.Options.FindIndex(o => o.Reaction != null && o.Reaction.Id == "water_water"));
                    GameAction? act = null;
                    for (int step = 0; step < 20 && !act.HasValue; step++)
                    {
                        mm.ChooseOption(rng.Next(mm.Options.Count));
                        if (mm.OwnDiscardStep == 1 && rng.Next(3) == 0) { mm.Cancel(); continue; }
                        act = mm.Confirm();
                    }
                    Check(act.HasValue && act.Value.DiscardId2 > 0 && act.Value.DiscardId != act.Value.DiscardId2, "pair produced");
                    var res = gg.Apply(act.Value); Check(res.Ok, "accepted " + res.Reason);
                    var gy = gg.State.Players[0].Graveyard.Select(x => x.Id).ToList();
                    Check(gy.Contains(act.Value.DiscardId) && gy.Contains(act.Value.DiscardId2), "both discarded");
                }
            });

            // ---------------------------------------------------------------- 4. 効果文の生成（PR #8 レビューの指摘）
            T("TX-01 effect text: target-less = this unit, up-to-N shows the max, conditions come first", () =>
            {
                Eq("登場時：残響2個を消費してもよい。そうした場合、このユニットは永続+2/+2を得る", CardDatabase.Get("masked_colossus").RulesText, "仮面の巨像");
                Eq("登場時：自軍ユニット全体に+1/+0（そのターン中）。自軍ユニットが4体以上いる場合、自軍ユニット最大2体を追加行動させる", CardDatabase.Get("stag_king").RulesText, "森の鹿王");
                Eq("自軍ユニット全体に+1/+1（そのターン中）。自軍ユニットが3体以上いる場合、1枚ドロー", CardDatabase.Get("forest_breath").RulesText, "森の息吹");
                Eq("登場時：残響を1個生成する。このユニットに回避を与える（次の自ターン開始まで）", CardDatabase.Get("breeze_spirit").RulesText, "巡り風の精");
                Eq("手札を1枚捨てる。そうした場合、3枚ドロー", CardDatabase.Get("wisdom_tide").RulesText, "知恵の大潮");
            });
            T("TX-02 effect text inventory: no card has an empty subject, every up-to-N effect shows its max, every condition is shown", () =>
            {
                foreach (var d in CardDatabase.All)
                {
                    string t = CardText.DescribeBody(d);
                    foreach (var bad in new[] { "：に", "。に", "、に", "：を", "。を", "、を" })
                        Check(!t.Contains(bad), d.Id + " has an empty subject: " + t);
                    Check(!t.StartsWith("に") && !t.StartsWith("を"), d.Id + " starts without a subject: " + t);
                    foreach (var e in d.Effects)
                    {
                        if (e.Target == TargetRule.FriendlyUnitsUpTo || e.Target == TargetRule.EnemyUnitsUpTo)
                            Check(t.Contains("最大" + e.Amount2 + "体"), d.Id + " up-to-N max: " + t);
                        if (e.Condition == EffectCondition.FriendlyUnitsAtLeast)
                            Check(t.Contains("自軍ユニットが" + e.ConditionAmount + "体以上いる場合、"), d.Id + " condition: " + t);
                        if (e.Condition == EffectCondition.IfPreviousDiscarded)
                            Check(t.Contains("そうした場合、"), d.Id + " discard condition: " + t);
                        if (e.Target == TargetRule.None && (e.Kind == EffectKind.Buff || e.Kind == EffectKind.GrantKeyword))
                            Check(t.Contains("このユニット"), d.Id + " target-less = this unit: " + t);
                    }
                }
            });
            T("MC08 巡り風の精の回避は自身のみ、次の自ターンまでに1回", () =>
            {
                foreach (bool use in new[] { false, true })
                {
                    var b = new B();
                    b.Energies(0, "breeze_spirit", 4);
                    b.Energies(1, "fire_imp", 4);
                    var spirit = b.Hand(0, "breeze_spirit");
                    var ally = b.Unit(0, "squirrel");
                    var first = b.Hand(1, "flame_bolt");
                    var second = b.Hand(1, "flame_bolt");
                    var g = b.E();
                    Check(g.Apply(GameAction.Play(0, spirit.Id, Target.None)).Ok, "登場");
                    var u = g.State.FindOnBattle(spirit.Id);
                    Eq(1, u.EvasionCharges, "自身に付与");
                    Eq(0, g.State.FindOnBattle(ally.Id).EvasionCharges, "味方には付かない");
                    Check(g.Apply(GameAction.EndTurn(0)).Ok, "相手ターンへ");
                    Eq(1, u.EvasionCharges, "相手ターンにも残る");
                    if (use)
                    {
                        var target = Target.ToUnit(u.Id, 0);
                        int hp = u.Health;
                        Check(g.Apply(GameAction.Play(1, first.Id, target)).Ok, "1発目");
                        Eq(hp, u.Health, "無効化");
                        Eq(0, u.EvasionCharges, "消費");
                        Check(g.Apply(GameAction.Play(1, second.Id, target)).Ok, "2発目");
                        Eq(hp - 3, u.Health, "再度は防げない");
                    }
                    Check(g.Apply(GameAction.EndTurn(1)).Ok, "自ターンへ");
                    Eq(0, g.State.FindOnBattle(spirit.Id).EvasionCharges, "未使用でも失効");
                }
            });

            T("TX-03 masked colossus: the +2/+2 really applies to itself, permanently, only when resonance is consumed", () =>
            {
                // 消費する：自身が 9/10 になり、ターンをまたいでも残る（永続）
                var b = new B(); b.Energies(0, "old_golem", 7);
                var mc = b.Hand(0, "masked_colossus"); var other = b.Unit(0, "squirrel");
                b.S.Players[0].Resonance[(int)CardColor.Fire] = 2;
                var g = b.E();
                var a = GameAction.Play(0, mc.Id, Target.None); a.ConsumeResonance = true;
                var r = g.Apply(a); Check(r.Ok, "play " + r.Reason);
                var u = g.State.FindOnBattle(mc.Id);
                Check(u != null, "on battle");
                Eq(9, u.Atk, "atk 7+2"); Eq(10, u.Health, "hp 8+2");
                Eq(0, g.State.Players[0].ResonanceTotal, "2 consumed");
                Eq(2, other.Atk, "other unit unchanged"); Eq(1, other.Health, "other unit hp unchanged");
                Check(g.Apply(GameAction.EndTurn(0)).Ok, "end turn");
                Check(g.Apply(GameAction.EndTurn(1)).Ok, "opponent end turn");
                Eq(9, g.State.FindOnBattle(mc.Id).Atk, "still 9 (permanent)"); Eq(10, g.State.FindOnBattle(mc.Id).Health, "still 10");
                // 消費しない：7/8 のまま、残響も残る
                var b2 = new B(); b2.Energies(0, "old_golem", 7);
                var mc2 = b2.Hand(0, "masked_colossus");
                b2.S.Players[0].Resonance[(int)CardColor.Fire] = 2;
                var g2 = b2.E();
                Check(g2.Apply(GameAction.Play(0, mc2.Id, Target.None)).Ok, "play without consuming");
                Eq(7, g2.State.FindOnBattle(mc2.Id).Atk, "atk 7"); Eq(8, g2.State.FindOnBattle(mc2.Id).Health, "hp 8");
                Eq(2, g2.State.Players[0].ResonanceTotal, "kept");
                // 残響不足で消費を選んでも強化されない
                var b3 = new B(); b3.Energies(0, "old_golem", 7);
                var mc3 = b3.Hand(0, "masked_colossus");
                b3.S.Players[0].Resonance[(int)CardColor.Fire] = 1;
                var g3 = b3.E();
                var a3 = GameAction.Play(0, mc3.Id, Target.None); a3.ConsumeResonance = true;
                var r3 = g3.Apply(a3);
                if (r3.Ok) { Eq(7, g3.State.FindOnBattle(mc3.Id).Atk, "no buff without resonance"); }
            });
        }
    }
}
