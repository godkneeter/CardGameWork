using System;
using System.Linq;
using MiraesChronicle.AI;
using MiraesChronicle.Core;
using MiraesChronicle.Core.Interaction;

namespace MiraesChronicle.Tests
{
    static partial class Program
    {
        static void RunMc11Tests()
        {
            foreach (Faction f in Enum.GetValues(typeof(Faction)))
            {
                if (f == Faction.None) continue;
                T("MC11 2枚目で1回 " + f, () =>
                {
                    var b = new B();
                    if (f == Faction.Abyss) b.Hand(0, "squire"); // MC-20261223-08: 戻す手札が無いと発動しない
                    var enemy = b.Unit(1, "old_golem");
                    var ally = b.Unit(0, "mercenary");
                    b.Energies(0, "old_golem", 9);
                    var g = b.E();
                    for (int i = 1; i <= 4; i++)
                    {
                        var c = b.Hand(0, "old_golem");
                        // カタログを変更せず勢力だけを差し替えたテスト用カード
                        c.Def = new CardDefinition { Id = "old_golem", Type = CardType.Unit, Color = CardColor.Neutral,
                            Cost = 1, Atk = 1, Hp = 2, Factions = { f } };
                        var r = g.Apply(GameAction.Play(0, c.Id, Target.None));
                        Check(r.Ok, r.Reason.ToString());
                        Eq(i == 2 ? 1 : 0, r.Events.Count(e => e.Type == EventType.SynergyActivated && e.Value == (int)f), "回数");
                        // MC-20261223-08: 選択が要る勢力は「しない」（アビス）か先頭の候補（ゲート）で進める
                        if (b.S.Pending.Kind == PendingChoiceKind.Synergy)
                            Check(g.Apply(f == Faction.Gate ? g.GetLegalActions(0)[0] : g.GetLegalActions(0).Last()).Ok, "選択");
                    }
                    Eq(Rules.StartingLife - (f == Faction.Blaze ? 1 : 0), b.S.Players[1].Life, "ダメージ");
                    Eq(Rules.StartingLife + (f == Faction.Paladin ? 2 : f == Faction.Nomad ? 1 : 0), b.S.Players[0].Life, "回復");
                    Eq(f == Faction.Gaia ? 6 : 5, b.S.Players[0].UntappedEnergy, "再使用");
                    Eq(3, enemy.Atk, "攻撃力は変わらない"); // MC-20261223-08: アビスの「攻撃力−1」は廃止
                    Eq(f == Faction.Charon ? 3 : 4, enemy.Health, "体力低下");
                    Eq(f == Faction.Gate ? 5 : 4, ally.Atk, "強化");
                    Eq(f == Faction.Gate ? 4 : 3, ally.Health, "強化");
                });
            }
            T("MC11 交錯の融合カードと複数勢力", () =>
            {
                var b = new B();
                b.Energies(0, "fire_imp", 4);
                b.Energies(0, "ice_guard", 4);
                b.Hand(0, "squire"); // MC-20261223-08: アビスは戻す手札が要る
                var g = b.E();
                for (int i = 0; i < 2; i++)
                {
                    var c = b.Hand(0, "fusion_steam_runner");
                    Check(g.Apply(GameAction.Play(0, c.Id, Target.None)).Ok, "融合カード");
                }
                Check(b.S.Players[0].Synergies.SetEquals(new[] { Faction.Blaze, Faction.Abyss }), "両勢力");
            });
            T("MC11 接触の見送り・使用・共有枠", () =>
            {
                var b = new B();
                b.S.FusionGauge = 3;
                b.Energies(0, "fire_imp", 8);
                b.Energies(0, "squirrel", 2);
                var g = b.E();
                var m = new InteractionStateMachine(g, 0);
                foreach (var id in new[] { "fire_imp", "watchdog", "squirrel" })
                {
                    Check(g.Apply(GameAction.Play(0, b.Hand(0, id).Id, Target.None)).Ok, id);
                    if (id == "squirrel") break;
                    m.Sync();
                    Eq(UiState.Contact, m.State, "代用");
                    m.ChooseOption(id == "fire_imp" ? 1 : 0);
                    Check(g.Apply(m.Confirm().Value).Ok, "確定");
                }
                Eq(PendingChoiceKind.None, b.S.Pending.Kind, "使用済み");
                Check(b.S.Players[0].Synergies.SetEquals(new[] { Faction.Nomad }), "見送り");
            });
            T("MC11 対象不在は未消費", () =>
            {
                var b = new B();
                b.Energies(0, "ice_guard", 9);
                var g = b.E();
                for (int i = 0; i < 3; i++)
                {
                    var c = b.Hand(0, "ice_guard");
                    if (i == 2) b.Hand(0, "squire"); // MC-20261223-08: アビスの対象は「戻す手札」
                    Check(g.Apply(GameAction.Play(0, c.Id, Target.None)).Ok, "プレイ");
                    Eq(i == 2, b.S.Players[0].Synergies.Contains(Faction.Abyss), "対象");
                }
            });
            T("MC11 攻撃2回で勝利、チャージより優先", () =>
            {
                var b = new B();
                b.S.Players[1].Life = 6;
                b.Hand(0, "squire");
                b.Unit(0, "old_golem"); b.Unit(0, "old_golem");
                var g = b.E();
                var cpu = new CpuPlayer(0);
                for (int i = 0; i < 2; i++)
                {
                    var a = cpu.Decide(g);
                    Eq(ActionType.Attack, a.Type, "攻撃");
                    Check(g.Apply(a).Ok, "合法");
                }
                Eq(0, b.S.Winner, "勝利");
            });
            T("MC11 誘引で相打ちを避ける", () =>
            {
                var b = new B();
                b.Unit(0, "squirrel");
                var safe = b.Unit(0, "old_golem");
                var guard = b.Unit(1, "squire");
                var g = b.E();
                var a = new CpuPlayer(0).Decide(g);
                Eq(safe.Id, a.CardId, "生存");
                Eq(guard.Id, a.Target.UnitId, "誘引");
                Check(g.Apply(a).Ok, "合法");
            });
            T("MC11 有効な反応だけ使う", () =>
            {
                var b = new B();
                b.S.Players[0].Resonance[(int)CardColor.Fire] = 1;
                b.S.Players[0].Resonance[(int)CardColor.Water] = 1;
                var g = b.E();
                var cpu = new CpuPlayer(0);
                Eq(ActionType.EndTurn, cpu.Decide(g).Type, "対象なし");
                b.Unit(1, "fire_imp");
                var a = cpu.Decide(g);
                Eq(ActionType.React, a.Type, "霧爆");
                Check(g.Apply(a).Ok && b.S.Players[1].Battle.Count == 0, "除去");
            });
            T("MC11 旧設定・音量0・再読込", () =>
            {
                var d = SettingsCodec.Parse("version=1\nsetup.cpu=abc\n");
                Eq(50, SettingsCodec.Volume(d, SettingsCodec.KeyBgm), "旧形式");
                d.Set(SettingsCodec.KeyBgm, "0");
                d.Set(SettingsCodec.KeySe, "80");
                d = SettingsCodec.Parse(SettingsCodec.Encode(d));
                Eq(0, SettingsCodec.Volume(d, SettingsCodec.KeyBgm), "無音");
                Eq(80, SettingsCodec.Volume(d, SettingsCodec.KeySe), "独立");
                Eq("abc", d.Get(SettingsCodec.KeyCpu), "互換");
            });
        }
    }
}
