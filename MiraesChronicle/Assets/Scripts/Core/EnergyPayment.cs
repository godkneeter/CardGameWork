using System.Collections.Generic;

namespace MiraesChronicle.Core
{
    /// <summary>
    /// コスト支払いの判定と、タップするエネルギーの決定（仕様書 2.2・第5章コスト計算パイプライン）。
    /// 属性要求はチャージカードの選択属性（EffectiveChargeColor）で満たす。複合属性カードは各属性 1 枚以上を要求する
    /// （3 属性以上は任意 2 属性）。支払いの下限は max(1, 色要求枠数)。
    /// 融合カード（交錯プール）は属性要求を持たない（MC-20261216-07・裁定B）。
    /// </summary>
    public static class EnergyPayment
    {
        /// <summary>支払いに必要な属性の一覧（3 属性以上は、未タップの多い 2 属性を選ぶ決定的な選択）。</summary>
        public static List<CardColor> RequiredColors(PlayerState p, CardDefinition def)
        {
            var colors = new List<CardColor>();
            if (def.IsFusionCard) return colors;
            foreach (var c in def.AllColors)
                if (c != CardColor.Neutral && !colors.Contains(c)) colors.Add(c);
            if (colors.Count <= 2) return colors;
            // 3 属性以上：未タップ数の多い順（同数は表示順）に 2 つ
            colors.Sort((a, b) =>
            {
                int d = p.UntappedEnergyOf(b).CompareTo(p.UntappedEnergyOf(a));
                return d != 0 ? d : Rules.DisplayIndex(a).CompareTo(Rules.DisplayIndex(b));
            });
            return colors.GetRange(0, 2);
        }

        /// <summary>軽減後の実支払い（下限 max(1, 色要求枠数) を適用）。</summary>
        public static int EffectiveCost(PlayerState p, CardDefinition def, int reduction)
        {
            return EffectiveCost(def, reduction);
        }

        /// <summary>実効コスト（MC-20261215-05: プレイヤー状態を使わない計算を切り出し。BoardMirror の表示と共用。値は従来どおり）。</summary>
        public static int EffectiveCost(CardDefinition def, int reduction)
        {
            if (def.Cost <= 0) return 0;
            int req = def.ColorRequirementCount;
            int floor = req > 1 ? req : 1;
            int cost = def.Cost - reduction;
            return cost < floor ? floor : cost;
        }

        public static FailReason Check(PlayerState p, CardDefinition def, out int shortage)
        {
            return Check(p, def, 0, out shortage);
        }

        public static FailReason Check(PlayerState p, CardDefinition def, int reduction, out int shortage)
        {
            shortage = 0;
            int cost = EffectiveCost(p, def, reduction);
            int untapped = p.UntappedEnergy;
            if (untapped < cost) { shortage = cost - untapped; return FailReason.NotEnoughEnergy; }
            if (cost > 0)
            {
                foreach (var c in RequiredColors(p, def))
                    if (p.UntappedEnergyOf(c) < 1) return FailReason.NeedColor;
            }
            return FailReason.None;
        }

        /// <summary>タップするエネルギーを決める（支払い可能であることが前提）。excludeFromHand は使用中のカード。</summary>
        public static List<CardInstance> Choose(PlayerState p, CardDefinition def, int excludeFromHandId)
        {
            return Choose(p, def, excludeFromHandId, 0);
        }

        public static List<CardInstance> Choose(PlayerState p, CardDefinition def, int excludeFromHandId, int reduction)
        {
            var chosen = new List<CardInstance>();
            var pool = new List<CardInstance>();
            foreach (var e in p.Energy) if (!e.Tapped) pool.Add(e);
            int cost = EffectiveCost(p, def, reduction);
            if (cost <= 0) return chosen;

            // (1) 属性要求を満たす（各要求属性から 1 枚ずつ）
            foreach (var c in RequiredColors(p, def))
            {
                CardInstance best = null;
                foreach (var e in pool)
                    if (e.EffectiveChargeColor == c && (best == null || e.Id < best.Id)) best = e;
                if (best == null) return null;
                chosen.Add(best); pool.Remove(best);
            }

            // 支払い後の手札の属性需要
            var demand = new int[Rules.ColorCount];
            foreach (var h in p.Hand)
                if (h.Id != excludeFromHandId && !h.Def.IsFusionCard) // 融合カードは属性要求なし
                    foreach (var c in h.Def.AllColors) demand[(int)c]++;

            // (2) 残りを 1 枚ずつ選ぶ
            while (chosen.Count < cost)
            {
                if (pool.Count == 0) return null;
                var counts = new int[Rules.ColorCount];
                foreach (var e in pool) counts[(int)e.EffectiveChargeColor]++;
                CardInstance best = null;
                foreach (var e in pool)
                {
                    if (best == null || Better(e, best, counts, demand)) best = e;
                }
                chosen.Add(best); pool.Remove(best);
            }
            return chosen;
        }

        /// <summary>UntapEnergy で戻すエネルギーを選ぶ（手札で必要かつアンタップ 0 の属性 → 需要の多い属性 → 無属性以外 → 属性順 → InstanceId）。</summary>
        public static List<CardInstance> ChooseUntap(PlayerState p, int count)
        {
            var result = new List<CardInstance>();
            var tapped = new List<CardInstance>();
            foreach (var e in p.Energy) if (e.Tapped) tapped.Add(e);
            var demand = new int[Rules.ColorCount];
            foreach (var h in p.Hand)
                if (!h.Def.IsFusionCard) // 融合カードは属性要求なし
                    foreach (var c in h.Def.AllColors) demand[(int)c]++;
            var untapped = new int[Rules.ColorCount];
            foreach (var e in p.Energy) if (!e.Tapped) untapped[(int)e.EffectiveChargeColor]++;
            while (result.Count < count && tapped.Count > 0)
            {
                CardInstance best = null;
                foreach (var e in tapped)
                {
                    if (best == null || BetterUntap(e, best, demand, untapped)) best = e;
                }
                result.Add(best); tapped.Remove(best); untapped[(int)best.EffectiveChargeColor]++;
            }
            return result;
        }

        static bool BetterUntap(CardInstance a, CardInstance b, int[] demand, int[] untapped)
        {
            int ca = (int)a.EffectiveChargeColor, cb = (int)b.EffectiveChargeColor;
            bool na = a.EffectiveChargeColor != CardColor.Neutral && demand[ca] > 0 && untapped[ca] == 0;
            bool nb = b.EffectiveChargeColor != CardColor.Neutral && demand[cb] > 0 && untapped[cb] == 0;
            if (na != nb) return na;
            int da = a.EffectiveChargeColor == CardColor.Neutral ? -1 : demand[ca], db = b.EffectiveChargeColor == CardColor.Neutral ? -1 : demand[cb];
            if (da != db) return da > db;
            bool xa = a.EffectiveChargeColor != CardColor.Neutral, xb = b.EffectiveChargeColor != CardColor.Neutral;
            if (xa != xb) return xa;
            if (ca != cb) return ca < cb;
            return a.Id < b.Id;
        }

        static bool Better(CardInstance a, CardInstance b, int[] counts, int[] demand)
        {
            int ca = (int)a.EffectiveChargeColor, cb = (int)b.EffectiveChargeColor;
            // (a) 無属性優先
            bool na = a.EffectiveChargeColor == CardColor.Neutral, nb = b.EffectiveChargeColor == CardColor.Neutral;
            if (na != nb) return na;
            if (ca == cb) return a.Id < b.Id;
            // (b) 属性の種類が減らないもの優先（その属性が 2 枚以上残っている）
            bool ka = counts[ca] >= 2, kb = counts[cb] >= 2;
            if (ka != kb) return ka;
            // (c) 手札需要の少ない属性
            if (demand[ca] != demand[cb]) return demand[ca] < demand[cb];
            // (d) アンタップ枚数の多い属性
            if (counts[ca] != counts[cb]) return counts[ca] > counts[cb];
            // (e) 属性列挙順（CardColor の値の順。表示の順ではない。既存の結果を変えないため）
            if (ca != cb) return ca < cb;
            // (f) InstanceId
            return a.Id < b.Id;
        }
    }
}
