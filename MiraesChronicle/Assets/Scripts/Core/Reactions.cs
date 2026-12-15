using System.Collections.Generic;

namespace MiraesChronicle.Core
{
    /// <summary>反応の効果ステップの種類。</summary>
    public enum ReactionStepKind
    {
        Damage,          // スロット対象へダメージ（Amount）
        DamageAllEnemy,  // 相手全体へダメージ（Amount）。与えた合計を後続ステップが参照できる
        HealUnit,        // スロット対象を回復（Amount。与えたダメージ合計参照の場合は Amount を上限とする）
        Buff,            // スロット対象へ +Amount/+Amount2（そのターン中）
        Debuff,          // スロット対象へ -Amount/-Amount2（そのターン中）
        Draw,            // Amount 枚引く
        DiscardSelf,     // 手札を Amount 枚捨てる（自分が選ぶ）
        PutHandToDeckBottom, // 手札 Amount 枚を山札の下に置く（自分が選ぶ）
        ExtraAction,     // スロット対象を追加行動させる
        GrantProtection, // スロット対象に保護
        GrantEvasion,    // スロット対象に回避
        GrantStealth,    // スロット対象に隠匿
        GrantReduction,  // スロット対象に軽減 Amount
        Delay,           // スロット対象に遅延
        RevealHand,      // 相手の手札 Amount 枚を公開（独立効果）
        SelfDamage,      // 自分が Amount ダメージを受ける
        DeathWatchDraw,  // スロット対象がこのターン中に死亡したら 1 枚引く
        AttackPlayerBonus, // スロット対象の攻撃が相手本体にも Amount ダメージ（そのターン中）
        ReviveToHand,    // スロット対象（墓地のユニット）を手札に戻し、このターンコストを Amount 少なくする
    }

    /// <summary>
    /// 反応の分類（反応の主な目的。MC-20261215-07A 裁定2）。表示のアイコン（攻・守・強・妨・補）は Rules.ReactionCategory が文字に置き換える。
    /// 数値は保存データに使わないが、並びは変えない。
    /// </summary>
    public enum ReactionCategoryKind
    {
        Attack,   // 攻
        Defense,  // 守
        Enhance,  // 強
        Disrupt,  // 妨
        Supply,   // 補
    }

    /// <summary>反応の対象スロット定義。</summary>
    public sealed class ReactionSlot
    {
        public TargetRule Rule;
        /// <summary>最大対象数（1 = 単体）。</summary>
        public int Max = 1;
        /// <summary>主対象か（主対象が宣言時に存在しない場合、独立効果がなければ宣言できない）。</summary>
        public bool Main;
        /// <summary>ダメージを受けているユニットに限る。</summary>
        public bool DamagedOnly;
        /// <summary>このスロットの対象を、指定スロット（添字）で選んだ対象の中から選ぶ。</summary>
        public int FromSlot = -1;

        /// <summary>
        /// 「最大 N 体まで」のスロットか（MC-20261215-05）。このスロットはプレイヤーが対象の数（0 体を含む）と対象を選べる。
        /// それ以外のスロットは対象数が定まっている（候補が上限以下なら候補をそのまま採る）。
        /// </summary>
        public bool UpTo { get { return Rule == TargetRule.FriendlyUnitsUpTo; } }

        public ReactionSlot(TargetRule rule, bool main, int max = 1, bool damagedOnly = false, int fromSlot = -1)
        {
            Rule = rule; Main = main; Max = max; DamagedOnly = damagedOnly; FromSlot = fromSlot;
        }
    }

    /// <summary>反応の効果ステップ 1 件。</summary>
    public sealed class ReactionStep
    {
        public ReactionStepKind Kind;
        public int Amount;
        public int Amount2;
        /// <summary>対象スロットの添字（-1 = スロットなし）。</summary>
        public int Slot = -1;
        /// <summary>主対象の成立にかかわらず発生する独立効果か。</summary>
        public bool Independent;
        /// <summary>直前の DiscardSelf / PutHandToDeckBottom が成功した場合のみ発生する。</summary>
        public bool RequiresDiscard;
        /// <summary>HealUnit の回復量を、直前の DamageAllEnemy で与えた合計（上限 Amount）にする。</summary>
        public bool HealByDamageDealt;

        public ReactionStep(ReactionStepKind kind, int amount = 0, int amount2 = 0, int slot = -1, bool independent = false, bool requiresDiscard = false, bool healByDamageDealt = false)
        {
            Kind = kind; Amount = amount; Amount2 = amount2; Slot = slot;
            Independent = independent; RequiresDiscard = requiresDiscard; HealByDamageDealt = healByDamageDealt;
        }
    }

    /// <summary>属性反応 1 種の定義（仕様書 4.3）。</summary>
    public sealed class ReactionDefinition
    {
        public string Id;
        public string Name;
        public CardColor A;
        public CardColor B;
        /// <summary>分類（反応の主な目的。MC-20261215-07A でデータ化）。</summary>
        public ReactionCategoryKind Category;
        public List<ReactionSlot> Slots = new List<ReactionSlot>();
        public List<ReactionStep> Steps = new List<ReactionStep>();
        /// <summary>宣言に相手ユニット 1 体以上を要する全体効果か（霧爆）。</summary>
        public bool RequiresEnemyUnit;
        /// <summary>宣言に手札 1 枚以上を要するか（水＋水）。</summary>
        public bool RequiresHand;

        public bool HasIndependent
        {
            get { foreach (var s in Steps) if (s.Independent) return true; return false; }
        }
    }

    /// <summary>属性反応 21 種（分類の内訳: 攻4・守6・強7・妨2・補2。単独発動＝残響 2 個、カード連動＝カード属性 1 つ＋残響 1 個。効果は同一）。</summary>
    public static class Reactions
    {
        static readonly List<ReactionDefinition> all = Build();
        static readonly Dictionary<int, ReactionDefinition> byPair = BuildIndex();

        public static IReadOnlyList<ReactionDefinition> All { get { return all; } }

        static int PairKey(CardColor a, CardColor b)
        {
            int x = (int)a, y = (int)b;
            if (x > y) { int t = x; x = y; y = t; }
            return x * 16 + y;
        }

        static Dictionary<int, ReactionDefinition> BuildIndex()
        {
            var d = new Dictionary<int, ReactionDefinition>();
            foreach (var r in all) d[PairKey(r.A, r.B)] = r;
            return d;
        }

        public static ReactionDefinition Get(CardColor a, CardColor b)
        {
            if (a == CardColor.Neutral || b == CardColor.Neutral) return null;
            ReactionDefinition r;
            return byPair.TryGetValue(PairKey(a, b), out r) ? r : null;
        }

        static ReactionDefinition R(string id, string name, CardColor a, CardColor b, ReactionCategoryKind category)
        {
            return new ReactionDefinition { Id = id, Name = name, A = a, B = b, Category = category };
        }

        static List<ReactionDefinition> Build()
        {
            var list = new List<ReactionDefinition>();
            var F = CardColor.Fire; var W = CardColor.Water; var N = CardColor.Nature;
            var E = CardColor.Earth; var L = CardColor.Light; var D = CardColor.Dark;

            // 同属性
            var r = R("fire_fire", "炎上連撃", F, F, ReactionCategoryKind.Enhance);
            r.Slots.Add(new ReactionSlot(TargetRule.FriendlyUnit, true));
            r.Steps.Add(new ReactionStep(ReactionStepKind.Buff, 4, 0, 0));
            r.Steps.Add(new ReactionStep(ReactionStepKind.AttackPlayerBonus, 1, 0, 0));
            list.Add(r);

            r = R("water_water", "清流循環", W, W, ReactionCategoryKind.Supply);
            r.RequiresHand = true;
            r.Steps.Add(new ReactionStep(ReactionStepKind.DiscardSelf, 1));
            r.Steps.Add(new ReactionStep(ReactionStepKind.Draw, 2, 0, -1, false, true));
            list.Add(r);

            r = R("wind_wind", "疾風連舞", N, N, ReactionCategoryKind.Enhance);
            r.Slots.Add(new ReactionSlot(TargetRule.FriendlyUnit, true));
            r.Steps.Add(new ReactionStep(ReactionStepKind.Buff, 2, 0, 0));
            r.Steps.Add(new ReactionStep(ReactionStepKind.ExtraAction, 0, 0, 0));
            list.Add(r);

            r = R("earth_earth", "大地の守護", E, E, ReactionCategoryKind.Defense);  // MC-20261215-07A 裁定2で変更（強→守）
            r.Slots.Add(new ReactionSlot(TargetRule.FriendlyUnit, true));
            r.Steps.Add(new ReactionStep(ReactionStepKind.Buff, 1, 3, 0));
            r.Steps.Add(new ReactionStep(ReactionStepKind.GrantReduction, 1, 0, 0));
            list.Add(r);

            r = R("light_light", "結束の光", L, L, ReactionCategoryKind.Enhance);
            r.Slots.Add(new ReactionSlot(TargetRule.FriendlyUnitsUpTo, true, 2));
            r.Slots.Add(new ReactionSlot(TargetRule.FriendlyUnit, false));
            r.Steps.Add(new ReactionStep(ReactionStepKind.Buff, 1, 1, 0));
            r.Steps.Add(new ReactionStep(ReactionStepKind.Buff, 0, 1, 1));
            list.Add(r);

            r = R("dark_dark", "影の代償", D, D, ReactionCategoryKind.Attack);  // MC-20261215-07A 裁定2で変更（妨→攻）
            r.Slots.Add(new ReactionSlot(TargetRule.EnemyUnit, true));
            r.Steps.Add(new ReactionStep(ReactionStepKind.Debuff, 2, 2, 0));
            r.Steps.Add(new ReactionStep(ReactionStepKind.SelfDamage, 1));
            r.Steps.Add(new ReactionStep(ReactionStepKind.DeathWatchDraw, 0, 0, 0));
            list.Add(r);

            // 異属性
            r = R("fire_water", "霧爆", F, W, ReactionCategoryKind.Attack);
            r.RequiresEnemyUnit = true;
            r.Slots.Add(new ReactionSlot(TargetRule.FriendlyUnit, false, 1, true));
            r.Steps.Add(new ReactionStep(ReactionStepKind.DamageAllEnemy, 1));
            r.Steps.Add(new ReactionStep(ReactionStepKind.HealUnit, 2, 0, 0, false, false, true));
            list.Add(r);

            r = R("fire_wind", "烈風連撃", F, N, ReactionCategoryKind.Enhance);
            r.Slots.Add(new ReactionSlot(TargetRule.FriendlyUnit, true));
            r.Steps.Add(new ReactionStep(ReactionStepKind.Buff, 1, 0, 0));
            r.Steps.Add(new ReactionStep(ReactionStepKind.ExtraAction, 0, 0, 0));
            list.Add(r);

            r = R("fire_earth", "溶岩要塞", F, E, ReactionCategoryKind.Enhance);  // 攻撃力+2が主効果のため「強」のまま（裁定2）
            r.Slots.Add(new ReactionSlot(TargetRule.FriendlyUnit, true));
            r.Steps.Add(new ReactionStep(ReactionStepKind.Buff, 2, 1, 0));
            r.Steps.Add(new ReactionStep(ReactionStepKind.GrantReduction, 1, 0, 0));
            list.Add(r);

            r = R("fire_light", "炎光の顕現", F, L, ReactionCategoryKind.Attack);
            r.Slots.Add(new ReactionSlot(TargetRule.EnemyUnit, true));
            r.Slots.Add(new ReactionSlot(TargetRule.FriendlyUnit, false));
            r.Steps.Add(new ReactionStep(ReactionStepKind.Damage, 2, 0, 0));
            r.Steps.Add(new ReactionStep(ReactionStepKind.Buff, 1, 1, 1));
            list.Add(r);

            r = R("fire_dark", "焦土の変換", F, D, ReactionCategoryKind.Attack);
            r.Slots.Add(new ReactionSlot(TargetRule.EnemyUnit, true));
            r.Steps.Add(new ReactionStep(ReactionStepKind.Damage, 3, 0, 0));
            r.Steps.Add(new ReactionStep(ReactionStepKind.SelfDamage, 2));
            r.Steps.Add(new ReactionStep(ReactionStepKind.DeathWatchDraw, 0, 0, 0));
            list.Add(r);

            r = R("water_wind", "清風の巡り", W, N, ReactionCategoryKind.Enhance);
            r.Slots.Add(new ReactionSlot(TargetRule.FriendlyUnit, true));
            r.Steps.Add(new ReactionStep(ReactionStepKind.ExtraAction, 0, 0, 0));
            r.Steps.Add(new ReactionStep(ReactionStepKind.PutHandToDeckBottom, 1));
            r.Steps.Add(new ReactionStep(ReactionStepKind.Draw, 1, 0, -1, false, true));
            list.Add(r);

            r = R("water_earth", "深淵の壁", W, E, ReactionCategoryKind.Defense);  // MC-20261215-07A 裁定2で変更（強→守）
            r.Slots.Add(new ReactionSlot(TargetRule.FriendlyUnit, true));
            r.Steps.Add(new ReactionStep(ReactionStepKind.Buff, 0, 3, 0));
            r.Steps.Add(new ReactionStep(ReactionStepKind.DiscardSelf, 1));
            r.Steps.Add(new ReactionStep(ReactionStepKind.Draw, 1, 0, -1, false, true));
            list.Add(r);

            r = R("water_light", "光水の顕現", W, L, ReactionCategoryKind.Defense);
            r.Slots.Add(new ReactionSlot(TargetRule.FriendlyUnitsUpTo, true, 2, true));
            r.Slots.Add(new ReactionSlot(TargetRule.FriendlyUnit, false, 1, false, 0));
            r.Steps.Add(new ReactionStep(ReactionStepKind.HealUnit, 2, 0, 0));
            r.Steps.Add(new ReactionStep(ReactionStepKind.GrantProtection, 0, 0, 1));
            list.Add(r);

            r = R("water_dark", "忘却の霧", W, D, ReactionCategoryKind.Disrupt);
            r.Slots.Add(new ReactionSlot(TargetRule.EnemyUnit, true));
            r.Slots.Add(new ReactionSlot(TargetRule.FriendlyUnit, false));
            r.Steps.Add(new ReactionStep(ReactionStepKind.Delay, 0, 0, 0));
            r.Steps.Add(new ReactionStep(ReactionStepKind.RevealHand, 1, 0, -1, true));
            r.Steps.Add(new ReactionStep(ReactionStepKind.Buff, 0, 1, 1));
            list.Add(r);

            r = R("wind_earth", "砂塵の陣", N, E, ReactionCategoryKind.Defense);
            r.Slots.Add(new ReactionSlot(TargetRule.FriendlyUnit, true));
            r.Slots.Add(new ReactionSlot(TargetRule.FriendlyUnitsUpTo, false, 2));
            r.Steps.Add(new ReactionStep(ReactionStepKind.GrantEvasion, 0, 0, 0));
            r.Steps.Add(new ReactionStep(ReactionStepKind.Buff, 0, 2, 0));
            r.Steps.Add(new ReactionStep(ReactionStepKind.Buff, 0, 1, 1));
            list.Add(r);

            r = R("wind_light", "光翼の顕現", N, L, ReactionCategoryKind.Enhance);
            r.Slots.Add(new ReactionSlot(TargetRule.FriendlyUnitsUpTo, true, 2));
            r.Slots.Add(new ReactionSlot(TargetRule.FriendlyUnit, false, 1, false, 0));
            r.Steps.Add(new ReactionStep(ReactionStepKind.Buff, 1, 0, 0));
            r.Steps.Add(new ReactionStep(ReactionStepKind.ExtraAction, 0, 0, 1));
            list.Add(r);

            r = R("wind_dark", "影渡り", N, D, ReactionCategoryKind.Defense);
            r.Slots.Add(new ReactionSlot(TargetRule.FriendlyUnit, true));
            r.Slots.Add(new ReactionSlot(TargetRule.EnemyUnit, false));
            r.Steps.Add(new ReactionStep(ReactionStepKind.GrantStealth, 0, 0, 0));
            r.Steps.Add(new ReactionStep(ReactionStepKind.Debuff, 1, 1, 1));
            list.Add(r);

            r = R("earth_light", "顕光の壁", E, L, ReactionCategoryKind.Defense);  // MC-20261215-07A 裁定2で変更（強→守）
            r.Slots.Add(new ReactionSlot(TargetRule.FriendlyUnitsUpTo, true, 4));
            r.Slots.Add(new ReactionSlot(TargetRule.FriendlyUnit, false, 1, false, 0));
            r.Steps.Add(new ReactionStep(ReactionStepKind.Buff, 0, 1, 0));
            r.Steps.Add(new ReactionStep(ReactionStepKind.GrantProtection, 0, 0, 1));
            list.Add(r);

            r = R("earth_dark", "記憶の継承", E, D, ReactionCategoryKind.Supply);
            r.Slots.Add(new ReactionSlot(TargetRule.GraveyardUnit, true));
            r.Steps.Add(new ReactionStep(ReactionStepKind.ReviveToHand, 1, 0, 0));
            r.Steps.Add(new ReactionStep(ReactionStepKind.SelfDamage, 1));
            list.Add(r);

            r = R("light_dark", "黄昏の対照", L, D, ReactionCategoryKind.Disrupt);
            r.Slots.Add(new ReactionSlot(TargetRule.EnemyUnit, true));
            r.Slots.Add(new ReactionSlot(TargetRule.FriendlyUnit, false));
            r.Steps.Add(new ReactionStep(ReactionStepKind.RevealHand, 1, 0, -1, true));
            r.Steps.Add(new ReactionStep(ReactionStepKind.Debuff, 1, 1, 0));
            r.Steps.Add(new ReactionStep(ReactionStepKind.Buff, 1, 1, 1));
            list.Add(r);

            return list;
        }
    }
}
