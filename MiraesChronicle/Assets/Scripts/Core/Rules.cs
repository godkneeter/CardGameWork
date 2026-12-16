using System;
using System.Collections.Generic;
using System.Text;

namespace MiraesChronicle.Core
{
    /// <summary>ルール定数とヘルパ。</summary>
    public static class Rules
    {
        /// <summary>デッキの最小枚数（旧 DeckSize=40 固定は廃止。40〜60 枚）。互換のため名前を残す。</summary>
        public const int DeckSize = 40;
        public const int DeckSizeMin = 40;
        public const int DeckSizeMax = 60;
        public const int MaxChargesPerTurn = 2;
        public const int MaxCopies = 4;
        public const int StartingLife = 20;
        /// <summary>ライフ上限は設けない（吸収・回復で 20 を超えてよい）。互換のため定数を残す。</summary>
        public const int MaxLife = int.MaxValue;
        public const int StartingHand = 5;
        public const int SecondPlayerFirstDraw = 1;
        /// <summary>手札上限はなし。互換のため定数を残す。</summary>
        public const int HandLimit = int.MaxValue;
        /// <summary>盤面上限はなし。互換のため定数を残す。</summary>
        public const int BoardLimit = int.MaxValue;
        public const int TurnLimit = 100;        // 合計手番
        public const int ActionLimitPerTurn = 30;
        public const int TriggerChainLimit = 100;

        // MC-20261214-01: 残響・反応・境界融合の定数
        /// <summary>残響の保管上限。</summary>
        public const int ResonanceCap = 6;
        /// <summary>カード効果による生成の 1 ターン合計上限。</summary>
        public const int EffectGenCapPerTurn = 2;
        /// <summary>Boost 配置の 1 ターン合計上限（枚数）。</summary>
        public const int BoostCapPerTurn = 2;
        /// <summary>反応由来のステータス修正の累計上限（攻撃力・体力それぞれ）。</summary>
        public const int ReactionBuffCapTotal = 6;
        /// <summary>反応由来のステータス修正の同一ユニット上限。</summary>
        public const int ReactionBuffCapPerUnit = 4;
        /// <summary>反応由来の追加行動の合計上限。</summary>
        public const int ReactionExtraActionCap = 2;
        /// <summary>反応由来の手札干渉の上限。</summary>
        public const int ReactionHandInterferenceCap = 1;
        /// <summary>反応由来の蘇生・再利用の上限。</summary>
        public const int ReactionReviveCap = 1;
        /// <summary>反応由来の本体直接ダメージの上限。</summary>
        public const int ReactionDirectDamageCap = 3;
        /// <summary>遅延の連続ターン上限。</summary>
        public const int DelayStreakCap = 2;
        /// <summary>ダメージ軽減の上限。</summary>
        public const int ReductionCap = 2;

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
                case TargetRule.FriendlyUnitsUpTo:
                case TargetRule.EnemyUnitsUpTo:
                case TargetRule.GraveyardUnit:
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

        /// <summary>表示の順（火・水・風・土・光・闇・無）。書き換えられない。プレイヤーへ属性を並べて見せる場面は常にこの順序に従う。</summary>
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
                case CardColor.Fire: return "火";
                case CardColor.Water: return "水";
                case CardColor.Nature: return "風";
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

        /// <summary>勢力の表示名（代替案B：2026-12-15 ユーザー確定）。None は空文字。</summary>
        public static string FactionName(Faction f)
        {
            switch (f)
            {
                case Faction.Blaze: return "ブレイズ";
                case Faction.Paladin: return "パラディン";
                case Faction.Abyss: return "アビス";
                case Faction.Gaia: return "ガイア";
                case Faction.Charon: return "カロン";
                case Faction.Nomad: return "ノマド";
                case Faction.Gate: return "ゲート";
                default: return "";
            }
        }

        /// <summary>種族の表示名。None は空文字。</summary>
        public static string RaceName(Race r)
        {
            switch (r)
            {
                case Race.Human: return "ヒューマン";
                case Race.Fairy: return "フェアリー";
                case Race.Gnome: return "ノーム";
                case Race.Spirit: return "スピリット";
                case Race.Familiar: return "ファミリア";
                case Race.Beast: return "ビースト";
                case Race.Dragon: return "ドラゴン";
                case Race.SeaBeast: return "シービースト";
                case Race.Bird: return "バード";
                case Race.Reptile: return "レプタイル";
                case Race.Plant: return "プラント";
                case Race.Giant: return "ジャイアント";
                case Race.Angel: return "エンジェル";
                case Race.Ghoul: return "グール";
                case Race.Vampire: return "ヴァンパイア";
                case Race.Golem: return "ゴーレム";
                case Race.Mermaid: return "マーメイド";
                case Race.Idea: return "イデア";
                case Race.Divine: return "ディバイン";
                default: return "";
            }
        }

        /// <summary>レアリティの表示文字（N/R/SR/SSR/UR）。</summary>
        public static string RarityLabel(Rarity r)
        {
            switch (r)
            {
                case Rarity.R: return "R";
                case Rarity.SR: return "SR";
                case Rarity.SSR: return "SSR";
                case Rarity.UR: return "UR";
                default: return "N";
            }
        }

        /// <summary>レアリティの正式名。</summary>
        public static string RarityName(Rarity r)
        {
            switch (r)
            {
                case Rarity.R: return "レア";
                case Rarity.SR: return "スーパーレア";
                case Rarity.SSR: return "ダブルスーパーレア";
                case Rarity.UR: return "ウルトラレア";
                default: return "ノーマル";
            }
        }

        public static string KeywordNames(Keyword k)
        {
            var sb = new StringBuilder();
            if ((k & Keyword.Haste) != 0) Append(sb, "疾風");
            if ((k & Keyword.Guard) != 0) Append(sb, "攻撃誘引");
            if ((k & Keyword.Lifesteal) != 0) Append(sb, "吸収");
            if ((k & Keyword.Pierce) != 0) Append(sb, "貫通");
            if ((k & Keyword.Sturdy) != 0) Append(sb, "軽減1");
            if ((k & Keyword.Protection) != 0) Append(sb, "保護");
            if ((k & Keyword.Stealth) != 0) Append(sb, "隠匿");
            if ((k & Keyword.Evasion) != 0) Append(sb, "回避");
            if ((k & Keyword.Delay) != 0) Append(sb, "遅延");
            return sb.ToString();
        }

        static void Append(StringBuilder sb, string s) { if (sb.Length > 0) sb.Append("・"); sb.Append(s); }

        // MC-20261215-02: 表示用（キーワードチップ・用語説明・境界融合の段階・反応の分類）。ルール挙動には関与しない。

        /// <summary>キーワードを 1 つずつ（チップ表示用。並びは KeywordNames と同じ）。</summary>
        public static List<Keyword> KeywordList(Keyword k)
        {
            var list = new List<Keyword>();
            foreach (var x in new[] { Keyword.Haste, Keyword.Guard, Keyword.Lifesteal, Keyword.Pierce, Keyword.Sturdy, Keyword.Protection, Keyword.Stealth, Keyword.Evasion, Keyword.Delay })
                if ((k & x) != 0) list.Add(x);
            return list;
        }

        /// <summary>キーワードの用語説明（詳細表示のツールチップ用。Enums.cs の定義の注記と同じ内容）。</summary>
        public static string KeywordGlossary(Keyword k)
        {
            switch (k)
            {
                case Keyword.Haste: return "疾風：場に出たターンから攻撃できる";
                case Keyword.Guard: return "攻撃誘引：相手はこのユニットを攻撃しなければならない（隠匿中は無効）";
                case Keyword.Lifesteal: return "吸収：実際に与えたダメージ分、自分のライフを回復する";
                case Keyword.Pierce: return "貫通：ユニットへの余剰ダメージを相手本体に与える";
                case Keyword.Sturdy: return "軽減1：受けるダメージを毎回1減らす";
                case Keyword.Protection: return "保護：相手の効果の対象にならない";
                case Keyword.Stealth: return "隠匿：相手の効果と攻撃の対象にならない";
                case Keyword.Evasion: return "回避：次に受けるダメージまたは効果を1回だけ無効にする";
                case Keyword.Delay: return "遅延：次の相手ターンに行動できない";
                default: return KeywordNames(k);
            }
        }

        /// <summary>
        /// デッキ編集の属性フィルタに出すか（表示専用。MC-20261215-05）。複合属性カードは主属性・副属性のどのフィルタにも出る
        /// （例：烈風の騎手は火と風）。無属性のフィルタは従来どおり主属性が無のカードだけ。デッキ規則の判定（DeckRules）とは無関係。
        /// </summary>
        public static bool MatchesColorFilter(CardDefinition d, CardColor filter)
        {
            if (d == null) return false;
            if (filter == CardColor.Neutral) return d.Color == CardColor.Neutral;
            return d.HasColor(filter);
        }

        /// <summary>境界融合の段階名。</summary>
        public static string StageName(FusionStage s)
        {
            switch (s)
            {
                case FusionStage.Contact: return "接触";
                case FusionStage.Crossing: return "交錯";
                case FusionStage.Fusion: return "融合";
                case FusionStage.Singularity: return "特異点";
                default: return "なし";
            }
        }

        /// <summary>境界融合の段階効果（表示用の正式文言。MC-20261215-07A 裁定1）。</summary>
        public static string StageEffectText(FusionStage s)
        {
            switch (s)
            {
                case FusionStage.Contact: return "複数勢力カード：各ターン最初の1枚はコスト−1／勢力条件を1つ代用（各ターン1回）";
                case FusionStage.Crossing: return "ターン開始時：融合カード2枚から1枚を手札に";
                case FusionStage.Fusion: return "複数勢力・融合カードのユニット：+1/+1";
                case FusionStage.Singularity: return "到達2ラウンド後：ターン開始時、手番側の全ユニット攻撃力+1（そのターン中）";
                default: return "";
            }
        }

        /// <summary>境界融合の段階一覧（低い順）。</summary>
        public static readonly IReadOnlyList<FusionStage> StageOrder = Array.AsReadOnly(new[] { FusionStage.Contact, FusionStage.Crossing, FusionStage.Fusion, FusionStage.Singularity });

        /// <summary>
        /// 反応の分類（表示用アイコンの文字）。MC-20261215-07A: 分類は反応の主な目的として反応定義のデータ
        /// （ReactionDefinition.Category）に持たせ、ここでは表示の文字に置き換えるだけにする（判定はしない）。
        /// </summary>
        public static string ReactionCategory(ReactionDefinition r)
        {
            if (r == null) return "他";
            return ReactionCategoryIcon(r.Category);
        }

        /// <summary>
        /// 反応 21 種の効果文（MC-20261216-07：反応の宣言・対象選択の画面に表示する。表示専用で、判定には使わない）。
        /// 文は確定仕様一覧 6.2 の表（ゲーム仕様書 4.3 と同じ）による。キーは反応 ID。
        /// </summary>
        static readonly Dictionary<string, string> reactionTexts = new Dictionary<string, string>
        {
            { "fire_fire", "味方1体に+4/+0。そのターン中、そのユニットの攻撃は相手本体にも1ダメージ" },
            { "water_water", "手札1枚を捨て、2枚引く" },
            { "wind_wind", "味方1体に+2/+0。そのユニットを追加行動させる" },
            { "earth_earth", "味方1体に+1/+3とダメージ軽減1" },
            { "light_light", "味方最大2体に+1/+1、味方1体に+0/+1（対象は重複してよい）" },
            { "dark_dark", "相手1体に-2/-2。自分は1ダメージ。そのユニットがこのターン中に死亡したら1枚引く" },
            { "fire_water", "相手全体に1ダメージ。その後、味方1体をこの効果で与えたダメージの合計まで回復（最大2）" },
            { "fire_wind", "味方1体に+1/+0。そのユニットがこのターン追加行動していない場合、追加行動させる" },
            { "fire_earth", "味方1体に+2/+1とダメージ軽減1" },
            { "fire_light", "相手1体に2ダメージ。味方1体に+1/+1" },
            { "fire_dark", "相手1体に3ダメージ。自分は2ダメージ。そのユニットがこのターン中に死亡したら1枚引く" },
            { "water_wind", "味方1体を追加行動させる。手札1枚を山札の下に置き、1枚引く" },
            { "water_earth", "味方1体に+0/+3。手札1枚を捨て、1枚引く" },
            { "water_light", "味方最大2体を2回復。対象にした味方のうち1体に保護" },
            { "water_dark", "相手1体に遅延。相手の手札1枚を公開。味方1体に+0/+1" },
            { "wind_earth", "味方1体に回避と+0/+2。味方最大2体に+0/+1" },
            { "wind_light", "味方最大2体に+1/+0。対象にした味方のうち1体を追加行動させる" },
            { "wind_dark", "味方1体に隠匿。相手1体に-1/-1" },
            { "earth_light", "味方最大4体に+0/+1。対象にした味方のうち1体に保護" },
            { "earth_dark", "墓地のユニット1体を手札に戻す。自分は1ダメージ。そのユニットはこのターンコストが1少なくなる" },
            { "light_dark", "相手の手札1枚を公開。相手1体に-1/-1、味方1体に+1/+1" },
        };

        /// <summary>反応の効果文（強化・弱体化は特に記載がなければそのターン中）。未登録の反応は空文字。</summary>
        public static string ReactionEffectText(ReactionDefinition r)
        {
            string t;
            if (r == null || r.Id == null || !reactionTexts.TryGetValue(r.Id, out t)) return "";
            return t;
        }

        /// <summary>修正量の表記（+2/+0、-1/-1 など）。</summary>
        public static string StatDelta(int atk, int hp)
        {
            return (atk >= 0 ? "+" : "") + atk + "/" + (hp >= 0 ? "+" : "") + hp;
        }

        /// <summary>
        /// ユニットの一時修正・付与の持続区分の説明（MC-20261216-07。詳細表示用。持続時間モデルは仕様書どおり：
        /// 「ターン終了まで」は終了フェーズで、「次の自ターン開始まで」は持ち主の次のターンの開始フェーズで消える）。
        /// 何もなければ空文字。
        /// </summary>
        public static string DurationBreakdown(int turnEndAtk, int turnEndHp, int nextAtk, int nextHp, bool protection, bool stealth, int evasion, int grantedReduction)
        {
            var parts = new List<string>();
            if (turnEndAtk != 0 || turnEndHp != 0) parts.Add(StatDelta(turnEndAtk, turnEndHp) + "はターン終了まで");
            var next = new List<string>();
            if (nextAtk != 0 || nextHp != 0) next.Add(StatDelta(nextAtk, nextHp));
            if (protection) next.Add("保護");
            if (stealth) next.Add("隠匿");
            if (evasion > 0) next.Add("回避");
            if (grantedReduction > 0) next.Add("軽減" + grantedReduction);
            if (next.Count > 0) parts.Add(string.Join("・", next.ToArray()) + "は次の自ターン開始まで");
            return string.Join("／", parts.ToArray());
        }

        /// <summary>分類の表示文字（攻・守・強・妨・補）。</summary>
        public static string ReactionCategoryIcon(ReactionCategoryKind k)
        {
            switch (k)
            {
                case ReactionCategoryKind.Attack: return "攻";
                case ReactionCategoryKind.Defense: return "守";
                case ReactionCategoryKind.Enhance: return "強";
                case ReactionCategoryKind.Disrupt: return "妨";
                case ReactionCategoryKind.Supply: return "補";
                default: return "他";
            }
        }

        /// <summary>反応の分類名（凡例）。</summary>
        public static string ReactionCategoryName(string icon)
        {
            switch (icon)
            {
                case "攻": return "攻撃";
                case "守": return "防御";
                case "強": return "強化";
                case "妨": return "妨害";
                case "補": return "補充";
                default: return "その他";
            }
        }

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
                case FailReason.MustAttackGuard: return "攻撃誘引を持つユニットを先に攻撃してください";
                case FailReason.ActionLimit: return "このターンの行動回数の上限です";
                case FailReason.NeedEraseChoice: return "残響の保管上限を超えるため、消す残響を選んでください";
                case FailReason.PendingChoice: return "選択待ちの解決が先です";
                case FailReason.NotEnoughResonance: return "残響が足りません";
                case FailReason.ReactionNotDeclarable: return "その反応は宣言できません";
                case FailReason.MulliganPhase: return "マリガン中です";
                default: return r.ToString();
            }
        }
    }

    /// <summary>カードの効果テキストをデータから生成する。</summary>
    public static class CardText
    {
        public static string Describe(CardDefinition d) { return Describe(d, true); }

        /// <summary>キーワードを除いた本文（MC-20261215-02: キーワードはチップで表示し、本文と重複させない）。</summary>
        public static string DescribeBody(CardDefinition d) { return Describe(d, false); }

        static string Describe(CardDefinition d, bool withKeywords)
        {
            var sb = new StringBuilder();
            string kw = withKeywords ? Rules.KeywordNames(d.Keywords) : "";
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
                    else if (e.Trigger == Trigger.OnAttack) sb.Append("攻撃時：");
                    else if (e.Trigger == Trigger.OnTurnStart) sb.Append("ターン開始時：");
                    else if (e.Trigger == Trigger.OnCharge) sb.Append("チャージ時：");
                    else if (e.Trigger == Trigger.OnReactionResolved) sb.Append("反応解決時：");
                    else if (e.Trigger == Trigger.OnDeathWatch) sb.Append("死亡監視：");
                }
                sb.Append(ConditionPhrase(e));
                if (e.ResonanceConsume > 0)
                    sb.Append(e.ConsumeOptional ? "残響" + e.ResonanceConsume + "個を消費してもよい。そうした場合、" : "残響" + e.ResonanceConsume + "個を消費する。");
                sb.Append(Effect(e));
                if (e.Duration == DurationKind.UntilTurnEnd) sb.Append("（そのターン中）");
                else if (e.Duration == DurationKind.UntilNextTurnStart) sb.Append("（次の自ターン開始まで）");
                if (e.IsTargeted2) sb.Append("。" + Effect2(e));
                last = e.Trigger;
            }
            if (d.IsFusionCard) sb.Append("（交錯専用・属性を問わず使用できる）");
            if (d.IsToken) { if (sb.Length > 0) sb.Append("\n"); sb.Append("（トークン）"); }
            return sb.ToString();
        }

        /// <summary>
        /// 効果の成立条件を文頭に置く句（MC-20261215-07A）。条件なしは空文字。
        /// 例：森の鹿王「自軍ユニットが4体以上いる場合、自軍ユニット最大2体を追加行動させる」。
        /// </summary>
        public static string ConditionPhrase(EffectSpec e)
        {
            switch (e.Condition)
            {
                case EffectCondition.FriendlyUnitsAtLeast: return "自軍ユニットが" + e.ConditionAmount + "体以上いる場合、";
                case EffectCondition.IfPreviousDiscarded: return "そうした場合、";
                default: return "";
            }
        }

        /// <summary>
        /// 効果の対象の句（MC-20261215-07A）。対象なし（TargetRule.None：エンジンは発生源のユニットに適用する）は「このユニット」、
        /// 「最大 N 体まで」の対象は「自軍ユニット最大N体」（N は EffectSpec.Amount2。エンジンの対象数の上限と同じ値）。
        /// </summary>
        static string Subject(EffectSpec e)
        {
            if (e.Target == TargetRule.None) return "このユニット";
            if (e.Target == TargetRule.FriendlyUnitsUpTo || e.Target == TargetRule.EnemyUnitsUpTo)
                return TargetPhrase(e.Target) + "最大" + e.Amount2 + "体";
            return TargetPhrase(e.Target);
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
                case TargetRule.FriendlyUnitsUpTo: return "自軍ユニット";
                case TargetRule.EnemyUnitsUpTo: return "相手ユニット";
                case TargetRule.GraveyardUnit: return "自分の墓地のユニット1体";
                default: return "";
            }
        }

        /// <summary>副次対象スロットの効果文。</summary>
        public static string Effect2(EffectSpec e)
        {
            var sub = e.Clone();
            sub.Kind = e.Kind2; sub.Amount = e.Amount2nd; sub.Amount2 = e.Amount2nd2; sub.Target = e.Target2;
            sub.ResonanceConsume = 0; sub.Target2 = TargetRule.None;
            return Effect(sub);
        }

        public static string Effect(EffectSpec e)
        {
            switch (e.Kind)
            {
                case EffectKind.Damage: return Subject(e) + "に" + e.Amount + "ダメージ";
                case EffectKind.Heal: return "自分のライフを" + e.Amount + "回復";
                case EffectKind.Draw: return e.Amount + "枚ドロー";
                case EffectKind.Boost: return "山札の上から" + e.Amount + "枚をタップ状態でエネルギーに置く";
                case EffectKind.DestroyAtkLE: return "攻撃力" + e.Amount + "以下の" + Subject(e) + "を破壊";
                case EffectKind.Bounce: return Subject(e) + "を持ち主の手札に戻す";
                case EffectKind.Buff:
                    // 対象なし（発生源のユニット自身）は「このユニットは（永続）+X/+Yを得る」（仮面の巨像の正式文）
                    if (e.Target == TargetRule.None)
                        return "このユニットは" + (e.Duration == DurationKind.Permanent ? "永続" : "") + "+" + e.Amount + "/+" + e.Amount2 + "を得る";
                    return Subject(e) + "に+" + e.Amount + "/+" + e.Amount2;
                case EffectKind.Summon:
                    {
                        var tok = CardDatabase.Get(e.TokenId);
                        return tok.Name + "トークン(" + tok.Atk + "/" + tok.Hp + ")を" + e.Amount + "体出す";
                    }
                case EffectKind.ExtraCharge: return "このターン、もう" + e.Amount + "回チャージできる";
                case EffectKind.UntapEnergy: return "タップ状態の自分のエネルギーを" + e.Amount + "枚アンタップする";
                case EffectKind.Drain: return "相手プレイヤーに" + e.Amount + "ダメージを与え、自分のライフを" + e.Amount + "回復";
                case EffectKind.Discard: return e.DiscardMode == DiscardMode.OpponentChoice
                    ? "相手は手札を" + e.Amount + "枚選んで捨てる"
                    : "相手の手札をランダムに" + e.Amount + "枚捨てさせる";
                case EffectKind.GenerateResonance: return "残響を" + e.Amount + "個生成する";
                case EffectKind.DestroyUnit: return Subject(e) + "を破壊する";
                case EffectKind.SelfDamage: return "自分は" + e.Amount + "ダメージを受ける";
                case EffectKind.DiscardSelf: return "手札を" + e.Amount + "枚捨てる";
                case EffectKind.PutHandToDeckBottom: return "手札" + e.Amount + "枚を山札の下に置く";
                case EffectKind.ExtraAction: return Subject(e) + "を追加行動させる";
                case EffectKind.GrantKeyword: return Subject(e) + "に" + Rules.KeywordNames(e.GrantedKeyword) + "を与える";
                case EffectKind.DelayUnit: return Subject(e) + "に遅延を与える";
                case EffectKind.RevealHand: return "相手の手札" + e.Amount + "枚を公開する";
                case EffectKind.ReviveToHand: return "自分の墓地のユニット1体を手札に戻す";
                default: return e.Kind.ToString();
            }
        }
    }
}
