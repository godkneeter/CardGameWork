using System.Collections.Generic;

namespace EnergyCharge.Core
{
    /// <summary>コスト支払いの判定と、タップするエネルギーの決定（仕様 §3）。</summary>
    public static class EnergyPayment
    {
        public static FailReason Check(PlayerState p, CardDefinition def, out int shortage)
        {
            shortage = 0;
            int untapped = p.UntappedEnergy;
            if (untapped < def.Cost) { shortage = def.Cost - untapped; return FailReason.NotEnoughEnergy; }
            if (def.Color != CardColor.Neutral && def.Cost > 0 && p.UntappedEnergyOf(def.Color) < 1) return FailReason.NeedColor;
            return FailReason.None;
        }

        /// <summary>タップするエネルギーを決める（支払い可能であることが前提）。excludeFromHand は使用中のカード。</summary>
        public static List<CardInstance> Choose(PlayerState p, CardDefinition def, int excludeFromHandId)
        {
            var chosen = new List<CardInstance>();
            var pool = new List<CardInstance>();
            foreach (var e in p.Energy) if (!e.Tapped) pool.Add(e);
            if (def.Cost <= 0) return chosen;

            // (1) 同属性 1 枚
            if (def.Color != CardColor.Neutral)
            {
                CardInstance best = null;
                foreach (var e in pool)
                    if (e.Def.Color == def.Color && (best == null || e.Id < best.Id)) best = e;
                if (best == null) return null;
                chosen.Add(best); pool.Remove(best);
            }

            // 支払い後の手札の属性需要
            var demand = new int[Rules.ColorCount];
            foreach (var h in p.Hand)
                if (h.Id != excludeFromHandId) demand[(int)h.Def.Color]++;

            // (2) 残りを 1 枚ずつ選ぶ
            while (chosen.Count < def.Cost)
            {
                if (pool.Count == 0) return null;
                var counts = new int[Rules.ColorCount];
                foreach (var e in pool) counts[(int)e.Def.Color]++;
                CardInstance best = null;
                foreach (var e in pool)
                {
                    if (best == null || Better(e, best, counts, demand)) best = e;
                }
                chosen.Add(best); pool.Remove(best);
            }
            return chosen;
        }

        /// <summary>UntapEnergy で戻すエネルギーを選ぶ（仕様 v0.3: 手札で必要かつアンタップ 0 の属性 → 需要の多い属性 → 無属性以外 → 属性順 → InstanceId）。</summary>
        public static List<CardInstance> ChooseUntap(PlayerState p, int count)
        {
            var result = new List<CardInstance>();
            var tapped = new List<CardInstance>();
            foreach (var e in p.Energy) if (e.Tapped) tapped.Add(e);
            var demand = new int[Rules.ColorCount];
            foreach (var h in p.Hand) demand[(int)h.Def.Color]++;
            var untapped = new int[Rules.ColorCount];
            foreach (var e in p.Energy) if (!e.Tapped) untapped[(int)e.Def.Color]++;
            while (result.Count < count && tapped.Count > 0)
            {
                CardInstance best = null;
                foreach (var e in tapped)
                {
                    if (best == null || BetterUntap(e, best, demand, untapped)) best = e;
                }
                result.Add(best); tapped.Remove(best); untapped[(int)best.Def.Color]++;
            }
            return result;
        }

        static bool BetterUntap(CardInstance a, CardInstance b, int[] demand, int[] untapped)
        {
            int ca = (int)a.Def.Color, cb = (int)b.Def.Color;
            bool na = a.Def.Color != CardColor.Neutral && demand[ca] > 0 && untapped[ca] == 0;
            bool nb = b.Def.Color != CardColor.Neutral && demand[cb] > 0 && untapped[cb] == 0;
            if (na != nb) return na;
            int da = a.Def.Color == CardColor.Neutral ? -1 : demand[ca], db = b.Def.Color == CardColor.Neutral ? -1 : demand[cb];
            if (da != db) return da > db;
            bool xa = a.Def.Color != CardColor.Neutral, xb = b.Def.Color != CardColor.Neutral;
            if (xa != xb) return xa;
            if (ca != cb) return ca < cb;
            return a.Id < b.Id;
        }

        static bool Better(CardInstance a, CardInstance b, int[] counts, int[] demand)
        {
            int ca = (int)a.Def.Color, cb = (int)b.Def.Color;
            // (a) 無属性優先
            bool na = a.Def.Color == CardColor.Neutral, nb = b.Def.Color == CardColor.Neutral;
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
