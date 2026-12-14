using System;
using System.Collections.Generic;
using System.Text;

namespace EnergyCharge.Core
{
    /// <summary>ルール定数とヘルパ。</summary>
    public static class Rules
    {
        public const int DeckSize = 40;
        public const int MaxChargesPerTurn = 2;
        public const int MaxCopies = 3;
        public const int StartingLife = 20;
        public const int MaxLife = 20;
        public const int StartingHand = 6;
        public const int SecondPlayerFirstDraw = 2;
        public const int HandLimit = 10;
        public const int BoardLimit = 5;
        public const int TurnLimit = 100;        // 合計手番
        public const int ActionLimitPerTurn = 30;
        public const int TriggerChainLimit = 100;

        // v0.6 デッキ編集（PROPOSAL_v0.6 §9.1）
        public const int DeckWarnMinCards = 30;      // 警告（W1〜W3）はこの枚数以上で出す
        public const int ManyColorsMinPerColor = 6;  // W1: この枚数以上の非無属性が 3 色以上
        public const int LowColorMax = 5;            // W2: 非無属性で 1〜この枚数の色
        public const int NeutralHeavyMin = 16;       // W3: 無属性がこの枚数以上
        public const int MaxUserDecks = 30;
        public const int DeckNameMax = 16;           // UTF-16 の char 数

        public static bool IsTargetedRule(TargetRule t)
        {
            switch (t)
            {
                case TargetRule.EnemyUnit:
                case TargetRule.FriendlyUnit:
                case TargetRule.AnyUnit:
                case TargetRule.AnyOtherUnit:
                case TargetRule.EnemyUnitOrPlayer:
                    return true;
                default:
                    return false;
            }
        }

        // v0.8 属性（PROPOSAL_v0.8 §9・round2_B ②）。CardColor の値の順と表示の順は違うので、表示は必ず ColorOrder で回す。
        /// <summary>属性の数（CardColor の値は 0 … ColorCount-1）。配列の長さに使う。</summary>
        public const int ColorCount = 7;

        static readonly CardColor[] colorOrder = { CardColor.Fire, CardColor.Water, CardColor.Nature, CardColor.Earth, CardColor.Light, CardColor.Dark, CardColor.Neutral };
        static readonly CardColor[] nonNeutral = { CardColor.Fire, CardColor.Water, CardColor.Nature, CardColor.Earth, CardColor.Light, CardColor.Dark };
        static readonly int[] displayIndex = BuildDisplayIndex();

        /// <summary>表示の順（炎・水・森・土・光・闇・無）。書き換えられない。</summary>
        public static readonly IReadOnlyList<CardColor> ColorOrder = Array.AsReadOnly(colorOrder);
        /// <summary>ColorOrder から無属性を除いたもの（「無属性以外」の意味のループに使う）。</summary>
        public static readonly IReadOnlyList<CardColor> NonNeutralColors = Array.AsReadOnly(nonNeutral);

        static int[] BuildDisplayIndex()
        {
            var a = new int[ColorCount];
            for (int i = 0; i < colorOrder.Length; i++) a[(int)colorOrder[i]] = i;
            return a;
        }

        /// <summary>ColorOrder の中の位置（炎=0 … 無=6）。範囲外の値は ColorCount。</summary>
        public static int DisplayIndex(CardColor c)
        {
            int v = (int)c;
            return v >= 0 && v < ColorCount ? displayIndex[v] : ColorCount;
        }

        public static string ColorName(CardColor c)
        {
            switch (c)
            {
                case CardColor.Fire: return "炎";
                case CardColor.Water: return "水";
                case CardColor.Nature: return "森";
                case CardColor.Earth: return "土";
                case CardColor.Light: return "光";
                case CardColor.Dark: return "闇";
                case CardColor.Neutral: return "無";
                default: return "？";
            }
        }

        /// <summary>属性アイコンの絵のキー（icon_fire など。Validation の RequiredExtraArt と View で使う）。</summary>
        public static string ColorIconKey(CardColor c)
        {
            switch (c)
            {
                case CardColor.Fire: return "icon_fire";
                case CardColor.Water: return "icon_water";
                case CardColor.Nature: return "icon_nature";
                case CardColor.Earth: return "icon_earth";
                case CardColor.Light: return "icon_light";
                case CardColor.Dark: return "icon_dark";
                case CardColor.Neutral: return "icon_neutral";
                default: return null;
            }
        }

        public static string KeywordNames(Keyword k)
        {
            var sb = new StringBuilder();
            if ((k & Keyword.Haste) != 0) Append(sb, "速攻");
            if ((k & Keyword.Guard) != 0) Append(sb, "守護");
            if ((k & Keyword.Lifesteal) != 0) Append(sb, "吸収");
            if ((k & Keyword.Pierce) != 0) Append(sb, "貫通");
            if ((k & Keyword.Sturdy) != 0) Append(sb, "堅牢");
            return sb.ToString();
        }

        static void Append(StringBuilder sb, string s) { if (sb.Length > 0) sb.Append("・"); sb.Append(s); }

        public static string FailText(FailReason r, int shortage = 0, CardColor color = CardColor.Neutral)
        {
            switch (r)
            {
                case FailReason.None: return "";
                case FailReason.GameOver: return "ゲームは終了しています";
                case FailReason.NotYourTurn: return "相手のターン";
                case FailReason.NotInHand: return "手札にありません";
                case FailReason.NotEnoughEnergy: return shortage > 0 ? "エネルギー不足（あと" + shortage + "）" : "エネルギー不足";
                case FailReason.NeedColor: return ColorName(color) + "属性のエネルギーが必要";
                case FailReason.BoardFull: return "バトルゾーンが満杯";
                case FailReason.NoValidTarget: return "有効な対象がいない";
                case FailReason.InvalidTarget: return "その対象は選べません";
                case FailReason.AlreadyCharged: return "このターンのチャージ回数を使い切った";
                case FailReason.NotOnBattle: return "バトルゾーンにいません";
                case FailReason.SummoningSick: return "召喚酔い（次のターンから攻撃可能）";
                case FailReason.AlreadyAttacked: return "攻撃済み";
                case FailReason.CannotAttack: return "攻撃できません";
                case FailReason.MustAttackGuard: return "守護を持つユニットを先に攻撃してください";
                case FailReason.ActionLimit: return "このターンの行動回数の上限です";
                default: return r.ToString();
            }
        }
    }

    /// <summary>カードの効果テキストをデータから生成する。</summary>
    public static class CardText
    {
        public static string Describe(CardDefinition d)
        {
            var sb = new StringBuilder();
            string kw = Rules.KeywordNames(d.Keywords);
            if (kw.Length > 0) sb.Append(kw);
            Trigger? last = null;
            foreach (var e in d.Effects)
            {
                if (last.HasValue && last.Value == e.Trigger) sb.Append("。");
                else
                {
                    if (sb.Length > 0) sb.Append("\n");
                    if (e.Trigger == Trigger.OnEnter) sb.Append("登場時：");
                    else if (e.Trigger == Trigger.OnDestroy) sb.Append("破壊時：");
                }
                sb.Append(Effect(e));
                last = e.Trigger;
            }
            if (d.IsToken) { if (sb.Length > 0) sb.Append("\n"); sb.Append("（トークン）"); }
            return sb.ToString();
        }

        static string TargetPhrase(TargetRule t)
        {
            switch (t)
            {
                case TargetRule.EnemyUnit: return "相手ユニット1体";
                case TargetRule.FriendlyUnit: return "自軍ユニット1体";
                case TargetRule.AnyUnit: return "ユニット1体";
                case TargetRule.AnyOtherUnit: return "このユニット以外のユニット1体";
                case TargetRule.EnemyUnitOrPlayer: return "相手ユニット1体か相手プレイヤー";
                case TargetRule.EnemyPlayer: return "相手プレイヤー";
                case TargetRule.AllEnemyUnits: return "相手ユニット全体";
                case TargetRule.AllUnits: return "全ユニット";
                case TargetRule.AllFriendlyUnits: return "自軍ユニット全体";
                default: return "";
            }
        }

        public static string Effect(EffectSpec e)
        {
            switch (e.Kind)
            {
                case EffectKind.Damage: return TargetPhrase(e.Target) + "に" + e.Amount + "ダメージ";
                case EffectKind.Heal: return "自分のライフを" + e.Amount + "回復";
                case EffectKind.Draw: return e.Amount + "枚ドロー";
                case EffectKind.Boost: return "山札の上から" + e.Amount + "枚をタップ状態でエネルギーに置く";
                case EffectKind.DestroyAtkLE: return "攻撃力" + e.Amount + "以下の" + TargetPhrase(e.Target) + "を破壊";
                case EffectKind.Bounce: return TargetPhrase(e.Target) + "を持ち主の手札に戻す";
                case EffectKind.Buff: return TargetPhrase(e.Target) + "に+" + e.Amount + "/+" + e.Amount2;
                case EffectKind.Summon:
                    {
                        var tok = CardDatabase.Get(e.TokenId);
                        return tok.Name + "トークン(" + tok.Atk + "/" + tok.Hp + ")を" + e.Amount + "体出す";
                    }
                case EffectKind.ExtraCharge: return "このターン、もう" + e.Amount + "回チャージできる";
                case EffectKind.UntapEnergy: return "タップ状態の自分のエネルギーを" + e.Amount + "枚アンタップする";
                case EffectKind.Drain: return "相手プレイヤーに" + e.Amount + "ダメージを与え、自分のライフを" + e.Amount + "回復";
                case EffectKind.Discard: return "相手の手札をランダムに" + e.Amount + "枚捨てさせる";
                default: return e.Kind.ToString();
            }
        }
    }
}
