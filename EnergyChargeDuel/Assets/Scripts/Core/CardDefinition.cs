using System.Collections.Generic;

namespace EnergyCharge.Core
{
    /// <summary>効果 1 つ分のデータ。</summary>
    public sealed class EffectSpec
    {
        public Trigger Trigger;
        public EffectKind Kind;
        public int Amount;      // ダメージ量/回復量/枚数/攻撃力上限/強化(攻撃力)
        public int Amount2;     // 強化(体力)
        public TargetRule Target;
        public string TokenId;  // Summon 用

        public bool IsTargeted { get { return Rules.IsTargetedRule(Target); } }

        public EffectSpec(Trigger trigger, EffectKind kind, int amount, TargetRule target, int amount2 = 0, string tokenId = null)
        {
            Trigger = trigger; Kind = kind; Amount = amount; Target = target; Amount2 = amount2; TokenId = tokenId;
        }
    }

    /// <summary>不変のカード定義。</summary>
    public sealed class CardDefinition
    {
        public string Id;
        public string Name;
        public int Cost;
        public CardColor Color;
        public CardType Type;
        public int Atk;
        public int Hp;
        public Keyword Keywords;
        public List<EffectSpec> Effects = new List<EffectSpec>();
        public string ArtKey;
        public bool IsToken;

        public bool Has(Keyword k) { return (Keywords & k) != 0; }

        /// <summary>カード使用時に対象を選ぶ効果（OnPlay / OnEnter）。無ければ null。</summary>
        public EffectSpec PlayTargetEffect
        {
            get
            {
                foreach (var e in Effects)
                    if (e.Trigger != Trigger.OnDestroy && e.IsTargeted) return e;
                return null;
            }
        }

        public string RulesText { get { return CardText.Describe(this); } }
    }
}
