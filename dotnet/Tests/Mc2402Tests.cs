using System;
using System.Collections.Generic;
using System.Linq;
using MiraesChronicle.Core;

namespace MiraesChronicle.Tests
{
    /// <summary>MC-20261224-02: 複合属性30種・霧渡りの巫女・新プリセット5種。</summary>
    static partial class Program
    {
        /// <summary>ユニットの点（能力値＋効果点）。効果点は仕様書13 第7.2章。</summary>
        static double Mc2402Points(CardDefinition d)
        {
            double p = d.Atk + d.Hp;
            if (d.Has(Keyword.Haste)) p += 1;
            if (d.Has(Keyword.Lifesteal)) p += 1.5;
            if (d.Has(Keyword.Pierce)) p += 0.5;
            foreach (var e in d.Effects)
            {
                double v;
                switch (e.Kind)
                {
                    case EffectKind.Damage: v = e.Amount; break;
                    case EffectKind.Heal: v = e.Amount * 0.5; break;
                    case EffectKind.Draw: v = e.Amount * 2.5; break;
                    case EffectKind.Boost: v = e.Amount * 1.5; break;
                    case EffectKind.DestroyAtkLE: v = 3; break;
                    case EffectKind.DelayUnit:
                    case EffectKind.GrantKeyword: v = 1.5; break;
                    case EffectKind.ExtraAction: v = 2; break;
                    case EffectKind.Buff: v = (e.Amount + e.Amount2) * (e.Duration == DurationKind.Permanent ? 0.75 : 0.5); break;
                    default: throw new Exception("点の定義が無い: " + e.Kind);
                }
                p += e.Target == TargetRule.AllFriendlyUnits ? v * 2 : v;
            }
            return p;
        }

        static void RunMc2402Tests()
        {
            var added = CardDatabase.All.Skip(127).ToList();

            T("MC2402 総数150・複合33（22.0％）・15ペアに2種ずつ", () =>
            {
                Eq(30, added.Count, "新規"); Check(added.All(d => d.IsDeckCard && d.IsMultiColor && d.ExtraColors.Count == 1), "2属性の構築用カード");
                Eq(150, CardDatabase.All.Count(d => d.IsDeckCard), "構築可能"); Eq(33, CardDatabase.All.Count(d => d.IsDeckCard && d.IsMultiColor), "複合");
                var pairs = added.GroupBy(d => string.Join("+", d.AllColors.OrderBy(c => (int)c))).ToList();
                Eq(15, pairs.Count, "ペア"); Check(pairs.All(g => g.Count() == 2), "2種ずつ");
                Check(added.All(d => !d.HasColor(CardColor.Neutral) && d.Cost >= 2), "無を含まない・コスト2以上");
                Check(added.All(d => !d.Effects.Any(e => e.IsResonanceGen || e.Kind == EffectKind.ExtraCharge)), "残響を生成しない");
                Eq(CardDatabase.All.Count, CardDatabase.All.Select(d => d.Name).Distinct().Count(), "名前の重複なし");
            });

            T("MC2402 柔軟性の税：ユニットは標準−1以下（霧渡りの巫女を含む）", () =>
            {
                foreach (var d in added.Where(x => x.Type == CardType.Unit).Concat(new[] { CardDatabase.Get("mist_priestess") }))
                {
                    double budget = d.Cost * 2 + (d.Cost >= 7 ? 3 : 1) - 1, p = Mc2402Points(d);
                    Check(p <= budget && p >= budget - 1, d.Id + " " + p + "／" + budget);
                }
            });

            T("MC2402 両属性のチャージ各1枚以上でだけ使える", () =>
            {
                foreach (var d in added)
                {
                    Func<CardColor, string> mono = c => CardDatabase.All.First(x => x.Color == c && x.IsDeckCard && !x.IsMultiColor).Id;
                    string main = mono(d.Color), sub = mono(d.ExtraColors[0]);
                    foreach (var only in new[] { main, sub })
                    {
                        var x = new B(); x.Energies(0, only, d.Cost + 1); x.Unit(1, "squire"); var h = x.Hand(0, d.Id);
                        Eq(FailReason.NeedColor, x.E().CheckPlay(0, h.Id), d.Id + " 片方だけ（" + only + "）");
                    }
                    var b = new B(); b.Energies(0, main, d.Cost - 1); b.Energy(0, sub); b.Unit(1, "squirrel"); var ok = b.Hand(0, d.Id);
                    Eq(FailReason.None, b.E().CheckPlay(0, ok.Id), d.Id + " 両方");
                }
            });

            T("MC2402 チャージの残響は選んだ1属性で1個", () =>
            {
                foreach (var d in added)
                    foreach (var c in d.AllColors)
                    {
                        var b = new B(); var h = b.Hand(0, d.Id); var g = b.E();
                        var a = GameAction.Charge(0, h.Id); a.ColorChoice = (int)c;
                        Check(g.Apply(a).Ok, d.Id); Eq(1, g.State.Players[0].ResonanceTotal, d.Id + " 1個"); Eq(1, g.State.Players[0].ResonanceOf(c), d.Id + " " + c);
                    }
            });

            T("MC2402 色源ガードレール（複合を入れた2色12種と3色1種）", () =>
            {
                foreach (var deck in DeckDefinitions.All)
                {
                    if (deck.IsMono || deck.Id == "neutral_axis" || deck.Id == "composite_bridge") continue; // 単色は対象外。残り2種は変更前からの例外
                    var c = DeckRules.Check(deck.Cards);
                    bool three = deck.Id == "nature_earth_light";
                    var colors = three ? new List<CardColor> { CardColor.Nature, CardColor.Earth, CardColor.Light } : deck.Colors;
                    foreach (var col in colors) Check(c.ColorCount(col) >= (three ? 11 : 14), deck.Id + " " + col + " " + c.ColorCount(col));
                    Check(c.MultiColorCards >= (three ? 8 : 6) && c.MultiColorCards * 4 <= c.Count, deck.Id + " 複合 " + c.MultiColorCards);
                    Check((c.Count - c.MultiColorCards - c.NeutralOnlyCards) * 2 >= c.Count, deck.Id + " 純属性");
                    Check(c.NeutralOnlyCards <= 6, deck.Id + " 無");
                }
            });

            T("MC2402 未入稿の絵：複合は予約があれば代用でき、予約が無ければエラー", () =>
            {
                var i = GoodInput();
                i.CardArtFiles.Remove("steam_mermaid.png");
                Only(ProjectValidator.Run(i), ProjectValidator.ArtMissing);
                i.ArtManifest = TestManifest(k => k != "steam_mermaid");
                i.CreditsTxt = i.CreditsMd = i.CreditsResources = CreditsGenerator.Generate(TestHeader, i.ArtManifest);
                i.ArtManifest += "steam_mermaid\tpending\tsteam_mermaid\tpending\n";
                Only(ProjectValidator.Run(i));
            });
        }
    }
}
