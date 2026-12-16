using System.Collections.Generic;

namespace MiraesChronicle.Core
{
    /// <summary>効果 1 つ分のデータ。</summary>
    public sealed class EffectSpec
    {
        public Trigger Trigger;
        public EffectKind Kind;
        public int Amount;      // ダメージ量/回復量/枚数/攻撃力上限/強化(攻撃力)/生成量/消費量
        public int Amount2;     // 強化(体力)/最大対象数（FriendlyUnitsUpTo 等）
        public TargetRule Target;
        public string TokenId;  // Summon 用

        // MC-20261214-01 で追加した表現力
        /// <summary>持続区分。カード効果の既定は Permanent（強化・弱体化はカード文で明示した場合に UntilTurnEnd）。</summary>
        public DurationKind Duration = DurationKind.Permanent;
        /// <summary>手札破壊・自分の捨てる効果の選択方式。</summary>
        public DiscardMode DiscardMode = DiscardMode.Random;
        /// <summary>解決時に消費する残響の個数（0 = 消費なし）。消費属性は任意（カード文で指定がある場合を除く）。</summary>
        public int ResonanceConsume;
        /// <summary>true の場合、残響消費は任意（消費しなければこの効果は発生しない）。</summary>
        public bool ConsumeOptional;
        /// <summary>成立条件。</summary>
        public EffectCondition Condition = EffectCondition.None;
        /// <summary>条件の数値（FriendlyUnitsAtLeast の体数など）。</summary>
        public int ConditionAmount;
        /// <summary>GrantKeyword で付与するキーワード。</summary>
        public Keyword GrantedKeyword = Keyword.None;
        /// <summary>頻度制限を共有する効果グループ ID（null = カード名単位）。</summary>
        public string EffectGroupId;
        /// <summary>対象をダメージを受けているユニットに限る。</summary>
        public bool DamagedOnly;
        /// <summary>2 つ目の対象スロット（多対象）。None = スロットなし。主対象は Target、副次対象はここ。</summary>
        public TargetRule Target2 = TargetRule.None;
        /// <summary>副次対象に適用する効果種別（Target2 がある場合）。</summary>
        public EffectKind Kind2;
        /// <summary>副次効果の量（強化の攻撃力など）。</summary>
        public int Amount2nd;
        /// <summary>副次効果の量 2（強化の体力など）。</summary>
        public int Amount2nd2;

        public bool IsTargeted { get { return Rules.IsTargetedRule(Target); } }
        public bool IsTargeted2 { get { return Target2 != TargetRule.None && Rules.IsTargetedRule(Target2); } }

        /// <summary>残響生成効果か（頻度制限・生成上限の対象）。</summary>
        public bool IsResonanceGen { get { return Kind == EffectKind.GenerateResonance; } }

        public EffectSpec(Trigger trigger, EffectKind kind, int amount, TargetRule target, int amount2 = 0, string tokenId = null)
        {
            Trigger = trigger; Kind = kind; Amount = amount; Target = target; Amount2 = amount2; TokenId = tokenId;
        }

        public EffectSpec Clone()
        {
            return (EffectSpec)MemberwiseClone();
        }
    }

    /// <summary>不変のカード定義。</summary>
    public sealed class CardDefinition
    {
        public string Id;
        public string Name;
        public int Cost;
        /// <summary>主属性（既存互換）。複合属性カードでは属性リストの先頭。</summary>
        public CardColor Color;
        /// <summary>副属性（複合属性カードのみ。主属性は含めない）。</summary>
        public List<CardColor> ExtraColors = new List<CardColor>();
        public CardType Type;
        public int Atk;
        public int Hp;
        public Keyword Keywords;
        public List<EffectSpec> Effects = new List<EffectSpec>();
        public string ArtKey;
        public bool IsToken;
        /// <summary>勢力（複数可。仮割り当て）。</summary>
        public List<Faction> Factions = new List<Faction>();
        /// <summary>種族（仮割り当て）。</summary>
        public Race Race = Race.None;
        /// <summary>境界融合「交錯」の専用プールの融合カードか。</summary>
        public bool IsFusionCard;
        public bool IsDeckCard => !IsToken && !IsFusionCard;
        /// <summary>レアリティ（表示のみ。初期値は全カード N。割り当ては将来の設計事項）。</summary>
        public Rarity Rarity = Rarity.N;

        public bool Has(Keyword k) { return (Keywords & k) != 0; }

        /// <summary>全属性（主属性＋副属性）。</summary>
        public IEnumerable<CardColor> AllColors
        {
            get
            {
                yield return Color;
                foreach (var c in ExtraColors) yield return c;
            }
        }

        public bool HasColor(CardColor c)
        {
            if (Color == c) return true;
            foreach (var x in ExtraColors) if (x == c) return true;
            return false;
        }

        public bool IsMultiColor { get { return ExtraColors.Count > 0; } }
        public bool IsMultiFaction { get { return Factions.Count >= 2; } }

        /// <summary>
        /// 属性要求の枠数（無以外の属性数。3 属性以上は任意 2 属性で 2 枠）。
        /// 融合カード（交錯プール）は属性要求を持たない（MC-20261216-07・裁定B：属性を問わず必要コスト数のチャージで使用できる）。
        /// </summary>
        public int ColorRequirementCount
        {
            get
            {
                if (IsFusionCard) return 0;
                int n = 0;
                foreach (var c in AllColors) if (c != CardColor.Neutral) n++;
                return n > 2 ? 2 : n;
            }
        }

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
