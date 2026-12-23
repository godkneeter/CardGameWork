using System.Linq;
using MiraesChronicle.Core;
using MiraesChronicle.Core.Presentation;

namespace MiraesChronicle.Tests
{
    /// <summary>MC-20261223-09: 融合カード6種の固有効果。能力値・属性要求なし・残響を生成しないことは変えない。</summary>
    static partial class Program
    {
        /// <summary>融合カードを使い、写し（BoardMirror）とエンジンが一致することも確かめる。</summary>
        static ActionResult PlayFusion(GameEngine g, CardInstance c, Target t)
        {
            var mirror = BoardMirror.FromState(g.State);
            var r = g.Apply(GameAction.Play(0, c.Id, t));
            Check(r.Ok, "使用 " + r.Reason);
            foreach (var e in r.Events) mirror.Apply(e);
            Eq("", mirror.Diff(g.State), "写しとエンジンが一致");
            Check(g.State.Players[0].Battle.Any(u => u.Id == c.Id), "盤面へ");
            Check(!r.Events.Any(e => e.Type == EventType.ResonanceGenerated), "残響を生成しない");
            return r;
        }

        static void RunMc2309Tests()
        {
            T("MC2309 能力値は変えない・効果文", () =>
            {
                const string tail = "（交錯専用・属性を問わず使用できる）";
                var rows = new[]
                {
                    new { Id = "fusion_steam_runner", Cost = 3, Atk = 3, Hp = 1, Text = "登場時：自軍ユニット1体に+1/+0（そのターン中）" },
                    new { Id = "fusion_dune_sentinel", Cost = 3, Atk = 1, Hp = 3, Text = "登場時：自軍ユニット1体に+0/+1" },
                    new { Id = "fusion_twilight_watcher", Cost = 4, Atk = 3, Hp = 4, Text = "登場時：自分のライフを1回復" },
                    new { Id = "fusion_ember_shadow_beast", Cost = 4, Atk = 4, Hp = 3, Text = "登場時：相手ユニット1体に1ダメージ。自分は1ダメージを受ける" },
                    new { Id = "fusion_tide_rock_giant", Cost = 5, Atk = 3, Hp = 6, Text = "登場時：自分のライフを1回復" },
                    new { Id = "fusion_sun_wing", Cost = 5, Atk = 6, Hp = 3, Text = "登場時：自軍ユニット1体に+1/+0（そのターン中）" },
                };
                Check(rows.Select(r => r.Id).SequenceEqual(new GameConfig().FusionPoolIds), "6種すべて");
                foreach (var r in rows)
                {
                    var d = CardDatabase.Get(r.Id);
                    Eq(r.Cost + " " + r.Atk + "/" + r.Hp, d.Cost + " " + d.Atk + "/" + d.Hp, r.Id + " 能力値");
                    Eq(r.Text + tail, d.RulesText, r.Id + " 効果文");
                }
                Eq(0, CardDatabase.Validate().Count, "データ検証");
            });

            foreach (var id in new[] { "fusion_steam_runner", "fusion_sun_wing" })
            {
                string fid = id;
                T("MC2309 自軍1体に+1/+0、ターン終了で消える " + fid, () =>
                {
                    var b = new B(); b.Energies(0, "old_golem", 5);
                    var ally = b.Unit(0, "squire"); var c = b.Hand(0, fid);
                    var g = b.E(); int atk = ally.Atk, hp = ally.Health;
                    Check(!g.GetValidTargets(0, c.Id).Any(t => t.UnitId == c.Id), "自身は対象外");
                    PlayFusion(g, c, Target.ToUnit(ally.Id, 0));
                    Eq(atk + 1, ally.Atk, "攻撃力"); Eq(hp, ally.Health, "体力");
                    Check(g.Apply(GameAction.EndTurn(0)).Ok, "ターン終了");
                    Eq(atk, ally.Atk, "終了後は戻る");
                });
            }

            T("MC2309 砂丘の衛兵：自軍1体に+0/+1（永続。次の自ターンにも残る）", () =>
            {
                var b = new B(); b.Energies(0, "old_golem", 5);
                var ally = b.Unit(0, "squire"); var c = b.Hand(0, "fusion_dune_sentinel");
                var g = b.E(); int atk = ally.Atk, hp = ally.Health;
                PlayFusion(g, c, Target.ToUnit(ally.Id, 0));
                Eq(atk, ally.Atk, "攻撃力"); Eq(hp + 1, ally.Health, "体力");
                Check(g.Apply(GameAction.EndTurn(0)).Ok, "自ターン終了");
                Eq(hp + 1, ally.Health, "相手のターン中は残る");
                Check(g.Apply(GameAction.EndTurn(1)).Ok, "相手ターン終了");
                Eq(hp + 1, ally.Health, "次の自ターンにも残る");
            });

            foreach (var id in new[] { "fusion_twilight_watcher", "fusion_tide_rock_giant" })
            {
                string fid = id;
                T("MC2309 自分のライフを1回復（上限を超えない） " + fid, () =>
                {
                    foreach (int life in new[] { 10, Rules.MaxLife })
                    {
                        var b = new B(); b.Energies(0, "old_golem", 5); b.S.Players[0].Life = life;
                        var c = b.Hand(0, fid); var g = b.E(); int opp = g.State.Players[1].Life;
                        PlayFusion(g, c, Target.None);
                        Eq(System.Math.Min(Rules.MaxLife, life + 1), g.State.Players[0].Life, "ライフ"); Eq(opp, g.State.Players[1].Life, "相手は変わらない");
                    }
                });
            }

            T("MC2309 燻影の獣：相手ユニット1体に1ダメージ、自分も1ダメージ", () =>
            {
                var b = new B(); b.Energies(0, "old_golem", 5);
                var ally = b.Unit(0, "squire"); var enemy = b.Unit(1, "old_golem"); var c = b.Hand(0, "fusion_ember_shadow_beast");
                var g = b.E(); int hp = enemy.Health, life = g.State.Players[0].Life, opp = g.State.Players[1].Life;
                Check(!g.IsValidPlayTarget(0, c.Id, Target.ToUnit(ally.Id, 0)), "自軍は対象外");
                PlayFusion(g, c, Target.ToUnit(enemy.Id, 1));
                Eq(hp - 1, enemy.Health, "相手ユニット"); Eq(life - 1, g.State.Players[0].Life, "自分"); Eq(opp, g.State.Players[1].Life, "相手本体は変わらない");
            });

            T("MC2309 対象がいなくても使える（強化・ダメージは不発）", () =>
            {
                foreach (var id in new[] { "fusion_steam_runner", "fusion_dune_sentinel", "fusion_ember_shadow_beast", "fusion_sun_wing" })
                {
                    var b = new B(); b.Energies(0, "old_golem", 5);
                    var c = b.Hand(0, id); var g = b.E(); int life = g.State.Players[0].Life;
                    Eq(FailReason.None, g.CheckPlay(0, c.Id), id + " 使える");
                    PlayFusion(g, c, Target.None);
                    Eq(c.Def.Atk + "/" + c.Def.Hp, c.Atk + "/" + c.Health, id + " 自身は強化されない");
                    Eq(life - (id == "fusion_ember_shadow_beast" ? 1 : 0), g.State.Players[0].Life, id + " 自分のライフ"); // 燻影の獣の代償は対象の有無によらない
                }
            });
        }
    }
}
