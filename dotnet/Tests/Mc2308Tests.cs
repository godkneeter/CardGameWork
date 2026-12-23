using System;
using System.Collections.Generic;
using System.Linq;
using MiraesChronicle.AI;
using MiraesChronicle.Core;
using MiraesChronicle.Core.Interaction;

namespace MiraesChronicle.Tests
{
    /// <summary>MC-20261223-08: 勢力シナジー改修（チャージの加算、アビス・パラディン・ノマドの新しい効果、ゲートの対象選択）。</summary>
    static partial class Program
    {
        /// <summary>コスト 1・1/2 の無属性ユニットの勢力だけを差し替えた手札（カタログは変えない）。</summary>
        static CardInstance FactionCard(B b, params Faction[] fs)
        {
            var c = b.Hand(0, "old_golem");
            c.Def = new CardDefinition { Id = "old_golem", Type = CardType.Unit, Color = CardColor.Neutral, Cost = 1, Atk = 1, Hp = 2 };
            c.Def.Factions.AddRange(fs);
            return c;
        }

        static List<Faction> PlayFor(GameEngine g, CardInstance c, bool contact = false)
        {
            var r = g.Apply(GameAction.Play(0, c.Id, Target.None));
            Check(r.Ok, "使用 " + r.Reason);
            return r.Events.Where(e => e.Type == EventType.SynergyActivated && e.Value2 == (contact ? 1 : 0)).Select(e => (Faction)e.Value).ToList();
        }

        static void ChargeFor(GameEngine g, CardInstance c)
        {
            var r = g.Apply(GameAction.Charge(0, c.Id));
            Check(r.Ok, "チャージ " + r.Reason);
            Check(!r.Events.Any(e => e.Type == EventType.SynergyActivated), "チャージだけでは発動しない");
        }

        static GameAction SynergyPick(GameEngine g, Func<GameAction, bool> f)
        {
            return g.GetLegalActions(0).Single(a => a.Type == ActionType.ChooseSynergy && f(a));
        }

        static void RunMc2308Tests()
        {
            T("MC2308 チャージ1枚＋使用1枚で発動・同じターンに1回だけ", () =>
            {
                var b = new B(); b.Energies(0, "old_golem", 5);
                var ch = FactionCard(b, Faction.Blaze);
                var cards = new[] { FactionCard(b, Faction.Blaze), FactionCard(b, Faction.Blaze) };
                var g = b.E();
                ChargeFor(g, ch);
                Check(PlayFor(g, cards[0]).SequenceEqual(new[] { Faction.Blaze }), "本来の条件で発動");
                Eq(0, PlayFor(g, cards[1]).Count, "2 回目は無い");
                Eq(Rules.StartingLife - 1, b.S.Players[1].Life, "ダメージ 1 回");
            });
            T("MC2308 チャージは各勢力1枚まで・別の勢力は数えない・次のターンに持ち越さない", () =>
            {
                var b = new B(); b.Energies(0, "old_golem", 5); b.S.Players[0].ChargeAllowance = 3;
                var ch = new[] { FactionCard(b, Faction.Gaia), FactionCard(b, Faction.Gaia) };
                var blaze = FactionCard(b, Faction.Blaze); var gaia = FactionCard(b, Faction.Gaia);
                var g = b.E();
                foreach (var c in ch) ChargeFor(g, c);
                Eq(1, b.S.Players[0].MovedCount(Faction.Gaia), "2 枚チャージしても 1 枚分");
                Eq(0, PlayFor(g, blaze).Count, "別の勢力");
                Check(g.Apply(GameAction.EndTurn(0)).Ok && g.Apply(GameAction.EndTurn(1)).Ok, "ターンを回す");
                Eq(0, PlayFor(g, gaia).Count, "前のターンのチャージ");
            });
            T("MC2308 判定するのは使ったカードの勢力だけ（先に使用→チャージ→別の勢力の使用では発動しない）", () =>
            {
                var b = new B(); b.Energies(0, "old_golem", 5);
                var c1 = FactionCard(b, Faction.Blaze); var ch = FactionCard(b, Faction.Blaze); var c2 = FactionCard(b, Faction.Charon); var c3 = FactionCard(b, Faction.Blaze);
                var g = b.E();
                Eq(0, PlayFor(g, c1).Count, "1 枚目");
                ChargeFor(g, ch);
                Eq(0, PlayFor(g, c2).Count, "別の勢力");
                Check(PlayFor(g, c3).SequenceEqual(new[] { Faction.Blaze }), "同じ勢力の使用で発動");
            });
            T("MC2308 チャージで1勢力、接触の代用で別の勢力", () =>
            {
                var b = new B(); b.S.FusionGauge = 3; b.Energies(0, "old_golem", 5);
                var ch = FactionCard(b, Faction.Blaze); var both = FactionCard(b, Faction.Blaze, Faction.Paladin);
                var g = b.E();
                ChargeFor(g, ch);
                Check(PlayFor(g, both).SequenceEqual(new[] { Faction.Blaze }), "本来の条件はブレイズだけ");
                Eq(PendingChoiceKind.Contact, b.S.Pending.Kind, "代用を尋ねる");
                var opts = g.GetLegalActions(0);
                Check(opts.Select(a => a.ContactFaction).SequenceEqual(new[] { Faction.Paladin, Faction.None }), "候補は不足している勢力だけ");
                var r = g.Apply(opts[0]);
                Check(r.Ok && r.Events.Any(e => e.Type == EventType.SynergyActivated && e.Value == (int)Faction.Paladin && e.Value2 == 1), "代用で発動");
                Check(b.S.Players[0].ContactSubstituteUsed, "代用は 1 ターン 1 回");
            });
            T("MC2308 パラディン：攻撃誘引の味方に+0/+2（次の自ターン開始まで）、いなければ2回復", () =>
            {
                var b = new B(); b.Energies(0, "old_golem", 5);
                b.Unit(0, "old_golem"); var guard = b.Unit(0, "squire");
                int atk = guard.Atk, hp = guard.Health;
                var ch = FactionCard(b, Faction.Paladin); var c = FactionCard(b, Faction.Paladin);
                var g = b.E();
                ChargeFor(g, ch); PlayFor(g, c);
                Eq(atk, guard.Atk, "攻撃力"); Eq(hp + 2, guard.Health, "体力"); Eq(Rules.StartingLife, b.S.Players[0].Life, "回復しない");
                Check(g.Apply(GameAction.EndTurn(0)).Ok, "相手のターン"); Eq(hp + 2, guard.Health, "相手のターン中も続く");
                guard.Damage = hp; // +2 が無ければ倒れるダメージ
                var r = g.Apply(GameAction.EndTurn(1));
                Check(r.Ok && r.Events.Any(e => e.Type == EventType.UnitDestroyed && e.CardId == guard.Id), "切れた時点で死亡判定");
                Eq(Zone.Graveyard, guard.Zone, "墓地");
            });
            T("MC2308 アビス：手札1枚を山札の下に置いて1枚引く・しなくてもよい・手札が無ければ発動しない", () =>
            {
                foreach (bool use in new[] { true, false })
                {
                    var b = new B(); b.Energies(0, "old_golem", 5);
                    var ch = FactionCard(b, Faction.Abyss); var c = FactionCard(b, Faction.Abyss); var back = b.Hand(0, "squire");
                    var g = b.E(); var p = b.S.Players[0];
                    var top = p.Deck[0]; int deck = p.Deck.Count;
                    ChargeFor(g, ch);
                    Eq(1, PlayFor(g, c).Count, "発動");
                    Eq(PendingChoiceKind.Synergy, b.S.Pending.Kind, "選択");
                    var bad = SynergyPick(g, a => a.DiscardId == back.Id); bad.DiscardId = c.Id;
                    Check(!g.Apply(bad).Ok && b.S.Pending.Kind == PendingChoiceKind.Synergy, "手札に無い札は選べない");
                    var r = g.Apply(SynergyPick(g, a => a.DiscardId == (use ? back.Id : 0)));
                    Check(r.Ok, "確定"); Eq(PendingChoiceKind.None, b.S.Pending.Kind, "完了");
                    Eq(deck, p.Deck.Count, "山札の枚数");
                    Check(use ? p.Hand.Single() == top && p.Deck[deck - 1] == back : p.Hand.Single() == back && p.Deck[0] == top, "手札と山札");
                }
                var e = new B(); e.Energies(0, "old_golem", 5);
                var ch2 = FactionCard(e, Faction.Abyss); var c2 = FactionCard(e, Faction.Abyss);
                var g2 = e.E(); ChargeFor(g2, ch2);
                Eq(0, PlayFor(g2, c2).Count, "手札なし"); Check(!e.S.Players[0].Synergies.Contains(Faction.Abyss), "回数を使わない");
            });
            T("MC2308 ノマド：残響1個を消費して1枚引くか1回復・残響が無ければ選択なしで回復", () =>
            {
                foreach (int mode in new[] { 0, 1, 2 }) // 0=消費 1=消費しない 2=残響なし
                {
                    var b = new B(); b.Energies(0, "old_golem", 5);
                    var p = b.S.Players[0];
                    if (mode < 2) { p.Resonance[(int)CardColor.Fire] = 2; p.Resonance[(int)CardColor.Water] = 1; }
                    var ch = FactionCard(b, Faction.Nomad); var c = FactionCard(b, Faction.Nomad);
                    var g = b.E(); ChargeFor(g, ch); PlayFor(g, c);
                    if (mode < 2)
                    {
                        Eq(3, g.GetLegalActions(0).Count, "火・水・消費しない");
                        var bad = SynergyPick(g, a => !a.ConsumeResonance); bad.ConsumeResonance = true; bad.ConsumeColor = (int)CardColor.Dark;
                        Eq(FailReason.NotEnoughResonance, g.Apply(bad).Reason, "持っていない属性");
                        Check(g.Apply(SynergyPick(g, a => mode == 0 ? a.ConsumeResonance && a.ConsumeColor == (int)CardColor.Water : !a.ConsumeResonance)).Ok, "確定");
                    }
                    Eq(PendingChoiceKind.None, b.S.Pending.Kind, "完了");
                    Eq(mode == 0 ? 1 : 0, p.Hand.Count, "手札"); Eq(Rules.StartingLife + (mode == 0 ? 0 : 1), p.Life, "ライフ");
                    Eq(mode == 0 ? 0 : mode == 1 ? 1 : 0, p.ResonanceOf(CardColor.Water), "水"); Eq(mode < 2 ? 2 : 0, p.ResonanceOf(CardColor.Fire), "火");
                    Eq(0, b.S.FusionGauge, "反応ではないので融合度は上がらない");
                }
            });
            T("MC2308 ゲート：対象が2体以上なら選ぶ・1体なら自動・0体なら発動しない", () =>
            {
                for (int n = 0; n <= 2; n++)
                {
                    var b = new B(); b.Energies(0, "old_golem", 5);
                    var plain = b.Unit(0, "squirrel"); int plainAtk = plain.Atk;
                    var units = new List<CardInstance>(); for (int i = 0; i < n; i++) units.Add(b.Unit(0, "mercenary"));
                    var ch = FactionCard(b, Faction.Gate); var c = FactionCard(b, Faction.Gate);
                    var g = b.E(); ChargeFor(g, ch);
                    Eq(n > 0 ? 1 : 0, PlayFor(g, c).Count, "発動 " + n);
                    if (n == 2)
                    {
                        var bad = SynergyPick(g, a => a.Target.UnitId == units[1].Id); bad.Target = Target.ToUnit(plain.Id, 0);
                        Eq(FailReason.InvalidTarget, g.Apply(bad).Reason, "条件外の対象");
                        var m = new InteractionStateMachine(g, 0); m.Sync();
                        Eq(UiState.Synergy, m.State, "画面の状態"); Eq(2, m.Options.Count, "候補");
                        m.ClickUnit(units[0].Id, 0); Eq(0, m.SelectedOption, "ユニットのクリックで選ぶ");
                        m.ClickUnit(units[1].Id, 0); Eq(1, m.SelectedOption, "選び直し");
                        m.Cancel(); Check(!m.CanConfirm, "取り消し"); m.ChooseOption(1);
                        Check(g.Apply(m.Confirm().Value).Ok, "確定");
                    }
                    Eq(PendingChoiceKind.None, b.S.Pending.Kind, "完了"); Eq(plainAtk, plain.Atk, "条件外");
                    for (int i = 0; i < n; i++) Eq(units[i].Def.Atk + (i == n - 1 ? 1 : 0), units[i].Atk, "強化 " + i);
                }
            });
            T("MC2308 選択が続くとき：本来の条件（アビス→ノマド）→ 接触の代用の順に最後まで進む", () =>
            {
                var b = new B(); b.S.FusionGauge = 3; b.Energies(0, "old_golem", 5);
                b.S.Players[0].Resonance[(int)CardColor.Fire] = 1; b.Hand(0, "squire");
                var ch = FactionCard(b, Faction.Abyss, Faction.Nomad); var c = FactionCard(b, Faction.Abyss, Faction.Nomad, Faction.Blaze);
                var g = b.E(); ChargeFor(g, ch); PlayFor(g, c);
                Eq(Faction.Abyss, b.S.Pending.SynergyFaction, "1 つ目");
                var copy = g.CloneEngine();
                Check(g.Apply(SynergyPick(g, a => a.DiscardId == 0)).Ok, "アビス"); Eq(Faction.Nomad, b.S.Pending.SynergyFaction, "2 つ目");
                Eq(Faction.Abyss, copy.State.Pending.SynergyFaction, "複製に影響しない"); Eq(1, copy.State.Players[0].SynergyQueue.Count, "複製の待ち行列");
                Check(g.Apply(SynergyPick(g, a => !a.ConsumeResonance)).Ok, "ノマド"); Eq(PendingChoiceKind.Contact, b.S.Pending.Kind, "代用");
                Check(g.GetLegalActions(0).Select(a => a.ContactFaction).SequenceEqual(new[] { Faction.Blaze, Faction.None }), "候補");
                Check(g.Apply(g.GetLegalActions(0)[0]).Ok, "代用を使う"); Eq(PendingChoiceKind.None, b.S.Pending.Kind, "完了");
                Eq(Rules.StartingLife - 1, b.S.Players[1].Life, "ブレイズ");
            });
            T("MC2308 CPU の選択：ノマドは残響3個から・アビスは重い札・ゲートは攻撃できるユニット", () =>
            {
                foreach (int res in new[] { 2, 3 })
                {
                    var b = new B(); b.S.Players[0].Resonance[(int)CardColor.Fire] = res;
                    b.S.Pending = new PendingChoice { Kind = PendingChoiceKind.Synergy, Player = 0, SynergyFaction = Faction.Nomad };
                    Eq(res == 3, new CpuPlayer(0).Decide(b.E()).ConsumeResonance, "ノマド " + res);
                }
                var ab = new B(); ab.Energies(0, "old_golem", 3); ab.Hand(0, "squire"); var heavy = ab.Hand(0, "gaia_mammoth");
                ab.S.Pending = new PendingChoice { Kind = PendingChoiceKind.Synergy, Player = 0, SynergyFaction = Faction.Abyss };
                Eq(heavy.Id, new CpuPlayer(0).Decide(ab.E()).DiscardId, "アビス");
                var gb = new B(); gb.Unit(0, "mercenary", true); var ready = gb.Unit(0, "mercenary");
                gb.S.Pending = new PendingChoice { Kind = PendingChoiceKind.Synergy, Player = 0, SynergyFaction = Faction.Gate };
                Eq(ready.Id, new CpuPlayer(0).Decide(gb.E()).Target.UnitId, "ゲート");
            });
        }
    }
}
