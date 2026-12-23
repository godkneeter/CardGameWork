using System;
using System.Linq;
using MiraesChronicle.Core;
using MiraesChronicle.Core.Presentation;

namespace MiraesChronicle.Tests
{
    /// <summary>
    /// MC-20261216-07 フェーズ0直し：交錯の属性条件の緩和（裁定B）、反応の効果文、交錯提示ログのカード名、修正の持続区分。
    /// </summary>
    static partial class Program
    {
        static void RunMc1607Tests()
        {
            var fusionIds = CardDatabase.All.Where(d => d.IsFusionCard).Select(d => d.Id).ToArray();

            T("MC1607 融合カードは6種で属性要求なし（必要コスト数のチャージで使える）", () =>
            {
                Eq(6, fusionIds.Length, "交錯プール");
                foreach (var id in fusionIds)
                {
                    var d = CardDatabase.Get(id);
                    Eq(0, d.ColorRequirementCount, id + " 色要求枠");
                    Eq(d.Cost, EnergyPayment.EffectiveCost(d, 0), id + " 実効コスト（下限は1）");
                    Check(EnergyPayment.RequiredColors(new PlayerState(), d).Count == 0, id + " 要求属性なし");
                    Check(d.IsMultiColor && d.IsMultiFaction, id + " 複数属性・複数勢力は持ったまま");
                    Check(d.Effects.All(e => e.Kind != EffectKind.GenerateResonance), id + " 残響生成効果を持たない"); // MC-20261223-09: 固有効果は持つ
                    Check(d.RulesText.Contains("属性を問わず"), id + " 効果文に明記");
                }
            });

            // 属性の合わないデッキ（カードの属性を 1 つも持たないエネルギー）でもプレイできる
            foreach (var id in fusionIds)
            {
                string fid = id;
                T("MC1607 属性の合わないエネルギーで融合カードを使える " + fid, () =>
                {
                    var def = CardDatabase.Get(fid);
                    // カードの属性を持たない単色のエネルギー（光か闇か無のうち、カードに無いもの）
                    string energyId = !def.HasColor(CardColor.Light) ? "squire" : "old_golem";
                    var b = new B();
                    b.Energies(0, energyId, def.Cost);
                    var c = b.Hand(0, fid);
                    var g = b.E();
                    Eq(FailReason.None, g.CheckPlay(0, c.Id), "使える");
                    var r = g.Apply(GameAction.Play(0, c.Id, Target.None));
                    Check(r.Ok, "使用 " + r.Reason);
                    Check(g.State.Players[0].Battle.Any(u => u.Id == c.Id), "盤面へ");
                    Eq(0, g.State.Players[0].UntappedEnergy, "必要コスト数をタップ");
                    // チャージの残響生成は通常ルールのまま（融合カード自体は残響を生成しない）
                    Check(!r.Events.Any(e => e.Type == EventType.ResonanceGenerated), "使用で残響は生成されない");
                });
                T("MC1607 無属性エネルギーでも使える・コスト不足は不可 " + fid, () =>
                {
                    var def = CardDatabase.Get(fid);
                    var b = new B();
                    b.Energies(0, "old_golem", def.Cost - 1);
                    var c = b.Hand(0, fid);
                    var g = b.E();
                    int sh;
                    Eq(FailReason.NotEnoughEnergy, g.CheckPlay(0, c.Id, out sh), "不足");
                    Eq(1, sh, "不足数");
                    var b2 = new B();
                    b2.Energies(0, "old_golem", def.Cost);
                    var c2 = b2.Hand(0, fid);
                    Eq(FailReason.None, b2.E().CheckPlay(0, c2.Id), "無属性だけで足りる");
                });
            }

            T("MC1607 融合カード以外の複合属性カードは従来どおり属性を要求する", () =>
            {
                var b = new B();
                b.Energies(0, "squire", 5);
                var c = b.Hand(0, "gale_rider");
                Eq(FailReason.NeedColor, b.E().CheckPlay(0, c.Id), "烈風の騎手は火と風が必要");
                Eq(2, CardDatabase.Get("gale_rider").ColorRequirementCount, "色要求枠");
            });

            T("MC1607 交錯で受け取った融合カードを属性の合わないデッキで使う（通しの流れ）", () =>
            {
                var b = new B();
                b.S.FusionGauge = 6;
                b.S.RngState = GameState.InitialRngState(17);
                for (int p = 0; p < 2; p++) b.Energies(p, "squire", 5);
                var g = b.E();
                Check(g.Apply(GameAction.EndTurn(0)).Ok, "手番交代");
                var pend = g.State.Pending;
                Eq(PendingChoiceKind.Draft, pend.Kind, "交錯");
                var pick = g.GetLegalActions(pend.Player)[0];
                Check(g.Apply(pick).Ok, "選択");
                var card = g.State.Players[pend.Player].Hand.First(h => h.Def.Id == pick.DraftDefId);
                Eq(FailReason.None, g.CheckPlay(pend.Player, card.Id), "光エネルギーだけで使える");
                Check(g.GetLegalActions(pend.Player).Any(a => a.Type == ActionType.Play && a.CardId == card.Id), "合法手に出る");
            });

            T("MC1607 交錯提示ログはカード名（内部IDを出さない）", () =>
            {
                var b = new B();
                b.S.FusionGauge = 6;
                b.S.RngState = GameState.InitialRngState(17);
                var g = b.E();
                var r = g.Apply(GameAction.EndTurn(0));
                var ev = r.Events.First(e => e.Type == EventType.DraftOffered);
                foreach (var id in g.State.Pending.OfferedDefIds)
                {
                    Check(ev.Message.Contains("「" + CardDatabase.Get(id).Name + "」"), "名前 " + ev.Message);
                    Check(!ev.Message.Contains(id), "IDなし " + ev.Message);
                }
                foreach (var e in r.Events)
                    if (!string.IsNullOrEmpty(e.Message)) Check(!fusionIds.Any(e.Message.Contains), "どのログにもIDなし " + e.Message);
                Eq("「蒸気の早使い」 / 「砂丘の衛兵」", GameEngine.DraftOfferText(new[] { "fusion_steam_runner", "fusion_dune_sentinel" }), "表記");
            });

            T("MC1607 反応21種すべてに効果文がある", () =>
            {
                Eq(21, Reactions.All.Count, "反応数");
                foreach (var r in Reactions.All)
                {
                    var t = Rules.ReactionEffectText(r);
                    Check(t.Length > 0, r.Id);
                    foreach (char ch in t) Check(ch < 0xD800 || ch > 0xDFFF, "no emoji " + r.Id);
                }
                Eq("味方1体に+4/+0。そのターン中、そのユニットの攻撃は相手本体にも1ダメージ", Rules.ReactionEffectText(Reactions.Get(CardColor.Fire, CardColor.Fire)), "炎上連撃");
                Eq("", Rules.ReactionEffectText(null), "null");
            });

            T("MC1607 持続区分の表記", () =>
            {
                Eq("+2/+0", Rules.StatDelta(2, 0), "plus");
                Eq("-1/-1", Rules.StatDelta(-1, -1), "minus");
                Eq("", Rules.DurationBreakdown(0, 0, 0, 0, false, false, 0, 0), "なし");
                Eq("+1/+3はターン終了まで／保護・軽減1は次の自ターン開始まで", Rules.DurationBreakdown(1, 3, 0, 0, true, false, 0, 1), "両方");
                Eq("+0/+1・隠匿は次の自ターン開始まで", Rules.DurationBreakdown(0, 0, 0, 1, false, true, 0, 0), "次の自ターン");
            });

            T("MC1607 反応の強化はターン終了までとして写しに出て、終了で消える", () =>
            {
                var b = new B();
                var u = b.Unit(0, "squire");
                b.S.Players[0].Resonance[(int)CardColor.Earth] = 2;
                var g = b.E();
                var mirror = BoardMirror.FromState(g.State);
                var act = g.GetLegalActions(0).First(a => a.Type == ActionType.React && a.ReactionA == (int)CardColor.Earth && a.ReactionB == (int)CardColor.Earth);
                var r = g.Apply(act);
                Check(r.Ok, "反応 " + r.Reason);
                foreach (var e in r.Events) mirror.Apply(e);
                var mu = mirror.FindBattle(u.Id);
                Eq(1, mu.TurnEndAtk, "攻撃力 ターン終了まで");
                Eq(3, mu.TurnEndHp, "体力 ターン終了まで");
                Check(!mu.HasNextTurnMod, "次の自ターンまでの修正なし");
                Eq("", mirror.Diff(g.State), "写しとエンジンが一致");
                var r2 = g.Apply(GameAction.EndTurn(0));
                foreach (var e in r2.Events) mirror.Apply(e);
                Check(!mirror.FindBattle(u.Id).HasTurnEndMod, "ターン終了で消える");
                Eq("", mirror.Diff(g.State), "終了後も一致");
            });

            T("MC1607 次の自ターン開始までの修正は持ち主の次のターン開始で消える", () =>
            {
                var b = new B();
                var u = b.Unit(0, "squire");
                var g = b.E();
                // 次の自ターン開始まで続く修正を直接置く（現行カードには数値修正の例がないため、持続モデルの写しを確かめる）
                u.Buffs.Add(new BuffEntry { Atk = 0, Hp = 1, Duration = DurationKind.UntilNextTurnStart, Origin = EffectOrigin.Card, ExpiresAtTurn = g.State.TurnNumber + 2 });
                var mirror = BoardMirror.FromState(g.State);
                Eq(1, mirror.FindBattle(u.Id).NextTurnHp, "写しに出る");
                var r = g.Apply(GameAction.EndTurn(0));
                foreach (var e in r.Events) mirror.Apply(e);
                Eq(1, mirror.FindBattle(u.Id).NextTurnHp, "相手のターン中は残る");
                Eq("", mirror.Diff(g.State), "相手ターン一致");
                var r2 = g.Apply(GameAction.EndTurn(1));
                foreach (var e in r2.Events) mirror.Apply(e);
                Eq(0, mirror.FindBattle(u.Id).NextTurnHp, "自分のターン開始で消える");
                Eq("", mirror.Diff(g.State), "自ターン一致");
            });
        }
    }
}
