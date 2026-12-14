using System;
using System.Collections.Generic;

namespace EnergyCharge.Core
{
    /// <summary>デッキの問題点の種類。前の 4 つはエラー、後ろの 3 つは警告（PROPOSAL_v0.6 §9.1）。</summary>
    public enum DeckIssueCode { WrongSize, TooManyCopies, Token, UnknownCard, ManyColors, LowColorCount, NeutralHeavy }

    /// <summary>デッキの問題点 1 件。</summary>
    public sealed class DeckIssueItem
    {
        public DeckIssueCode Code;
        public bool IsError;
        public string CardId;                     // TooManyCopies / Token / UnknownCard のとき
        public CardColor Color = CardColor.Neutral; // LowColorCount のときの属性（ほかは Neutral）
        public int Value;                         // 枚数（WrongSize はデッキ枚数、ManyColors は色数）
        public string Text;                       // 「エラー：」「注意：」付きの文言

        public override string ToString() { return Text; }
    }

    /// <summary>DeckRules.Check の結果。</summary>
    public sealed class DeckCheck
    {
        public bool IsValid;
        public int Count;
        public List<DeckIssueItem> Issues = new List<DeckIssueItem>();
        /// <summary>長さ Rules.ColorCount（7）。CardColor の値（Fire=0 … Neutral=4、Earth=5、Dark=6）で引く。表示は Rules.ColorOrder の順で回す。存在するカードだけを数える。</summary>
        public int[] ColorCounts = new int[Rules.ColorCount];
        /// <summary>長さ 7。[0]=コスト 1（コスト 0 も含む）… [5]=コスト 6、[6]=7 以上。</summary>
        public int[] CostCurve = new int[7];
        public int Units;
        public int Spells;
        /// <summary>存在するカードの平均コスト（0 枚なら 0）。</summary>
        public double AvgCost;

        public IEnumerable<DeckIssueItem> Errors { get { foreach (var i in Issues) if (i.IsError) yield return i; } }
        public IEnumerable<DeckIssueItem> Warnings { get { foreach (var i in Issues) if (!i.IsError) yield return i; } }
        public int ErrorCount { get { int n = 0; foreach (var i in Issues) if (i.IsError) n++; return n; } }
        public int WarningCount { get { int n = 0; foreach (var i in Issues) if (!i.IsError) n++; return n; } }

        public int ColorCount(CardColor c) { return ColorCounts[(int)c]; }
    }

    /// <summary>カードを 1 枚追加できない理由。</summary>
    public enum AddBlock { None, Token, UnknownCard, DeckFull, MaxCopies }

    /// <summary>デッキ構築規則（40 枚ちょうど・同じカード 3 枚まで・トークン不可・未知 ID 不可）と警告。</summary>
    public static class DeckRules
    {
        static readonly Dictionary<string, int> dbIndex = BuildIndex();

        static Dictionary<string, int> BuildIndex()
        {
            var d = new Dictionary<string, int>();
            var all = CardDatabase.All;
            for (int i = 0; i < all.Count; i++) d[all[i].Id] = i;
            return d;
        }

        static bool Known(string id) { return id != null && dbIndex.ContainsKey(id); }

        /// <summary>CardDatabase.All の定義順で比べる。未知の ID はその後ろ（序数順）、null は先頭。</summary>
        public static readonly Comparison<string> CanonicalOrder = CompareCanonical;

        static int CompareCanonical(string a, string b)
        {
            if (ReferenceEquals(a, b)) return 0;
            if (a == null) return -1;
            if (b == null) return 1;
            int ia, ib;
            bool ka = dbIndex.TryGetValue(a, out ia), kb = dbIndex.TryGetValue(b, out ib);
            if (ka && kb) return ia.CompareTo(ib);
            if (ka) return -1;
            if (kb) return 1;
            return string.CompareOrdinal(a, b);
        }

        /// <summary>デッキ内の、そのカードの枚数。</summary>
        public static int CountOf(IList<string> cards, string id)
        {
            if (cards == null) return 0;
            int n = 0;
            for (int i = 0; i < cards.Count; i++) if (cards[i] == id) n++;
            return n;
        }

        /// <summary>カードごとの枚数（CanonicalOrder の順）。</summary>
        public static List<KeyValuePair<string, int>> Tally(IList<string> cards)
        {
            var counts = new Dictionary<string, int>();
            var order = new List<string>();
            bool hasNull = false; int nullCount = 0;
            if (cards != null)
                foreach (var c in cards)
                {
                    if (c == null) { hasNull = true; nullCount++; continue; }
                    int n;
                    if (!counts.TryGetValue(c, out n)) order.Add(c);
                    counts[c] = n + 1;
                }
            order.Sort(CanonicalOrder);
            var list = new List<KeyValuePair<string, int>>(order.Count + 1);
            if (hasNull) list.Add(new KeyValuePair<string, int>(null, nullCount));
            foreach (var id in order) list.Add(new KeyValuePair<string, int>(id, counts[id]));
            return list;
        }

        public static DeckCheck Check(IList<string> cards)
        {
            var r = new DeckCheck();
            r.Count = cards == null ? 0 : cards.Count;
            int known = 0, costSum = 0;

            if (r.Count != Rules.DeckSize)
            {
                string text = r.Count < Rules.DeckSize
                    ? "エラー：デッキが" + r.Count + "枚です。あと" + (Rules.DeckSize - r.Count) + "枚入れてください（" + Rules.DeckSize + "枚ちょうど）"
                    : "エラー：デッキが" + r.Count + "枚です。" + (r.Count - Rules.DeckSize) + "枚減らしてください（" + Rules.DeckSize + "枚ちょうど）";
                r.Issues.Add(new DeckIssueItem { Code = DeckIssueCode.WrongSize, IsError = true, Value = r.Count, Text = text });
            }

            foreach (var kv in Tally(cards))
            {
                string id = kv.Key; int n = kv.Value;
                if (!Known(id))
                {
                    string shown = string.IsNullOrEmpty(id) ? "（空）" : id;
                    r.Issues.Add(new DeckIssueItem
                    {
                        Code = DeckIssueCode.UnknownCard, IsError = true, CardId = id, Value = n,
                        Text = "エラー：存在しないカード（" + shown + "）が" + n + "枚入っています。外してください",
                    });
                    continue;
                }
                var def = CardDatabase.Get(id);
                known += n; costSum += def.Cost * n;
                r.ColorCounts[(int)def.Color] += n;
                int cost = def.Cost < 1 ? 1 : def.Cost;
                r.CostCurve[cost >= 7 ? 6 : cost - 1] += n;
                if (def.Type == CardType.Unit) r.Units += n; else r.Spells += n;

                if (def.IsToken)
                    r.Issues.Add(new DeckIssueItem
                    {
                        Code = DeckIssueCode.Token, IsError = true, CardId = id, Value = n,
                        Text = "エラー：「" + def.Name + "」はトークンなのでデッキに入れられません。外してください",
                    });
                else if (n > Rules.MaxCopies)
                    r.Issues.Add(new DeckIssueItem
                    {
                        Code = DeckIssueCode.TooManyCopies, IsError = true, CardId = id, Value = n,
                        Text = "エラー：「" + def.Name + "」が" + n + "枚入っています。同じカードは" + Rules.MaxCopies + "枚までです（" + (n - Rules.MaxCopies) + "枚減らしてください）",
                    });
            }
            r.AvgCost = known > 0 ? (double)costSum / known : 0.0;

            if (r.Count >= Rules.DeckWarnMinCards) AddWarnings(r);

            r.IsValid = r.ErrorCount == 0;
            return r;
        }

        static void AddWarnings(DeckCheck r)
        {
            // W1: 6 枚以上の非無属性が 3 色以上（1 件だけ。W2 の色は数えない）
            var many = new List<CardColor>();
            foreach (var c in Rules.NonNeutralColors) if (r.ColorCounts[(int)c] >= Rules.ManyColorsMinPerColor) many.Add(c);
            if (many.Count >= 3)
            {
                var names = new List<string>();
                foreach (var c in many) names.Add(Rules.ColorName(c));
                r.Issues.Add(new DeckIssueItem
                {
                    Code = DeckIssueCode.ManyColors, IsError = false, Value = many.Count,
                    Text = "注意：" + many.Count + "つの属性（" + string.Join("・", names) + "）を" + Rules.ManyColorsMinPerColor + "枚以上ずつ入れています。属性条件を満たしにくくなります（2色にしぼるのがおすすめ）",
                });
            }
            // W2: 非無属性で 1〜5 枚の色（色ごとに 1 件）
            foreach (var c in Rules.NonNeutralColors)
            {
                int n = r.ColorCounts[(int)c];
                if (n < 1 || n > Rules.LowColorMax) continue;
                string cn = Rules.ColorName(c);
                r.Issues.Add(new DeckIssueItem
                {
                    Code = DeckIssueCode.LowColorCount, IsError = false, Color = c, Value = n,
                    Text = "注意：" + cn + "属性が" + n + "枚だけです。" + cn + "のエネルギーがたまりにくく、手札で使えないことがあります（" + Rules.ManyColorsMinPerColor + "枚以上にするか、外すのがおすすめ）",
                });
            }
            // W3: 無属性 16 枚以上
            int neutral = r.ColorCounts[(int)CardColor.Neutral];
            if (neutral >= Rules.NeutralHeavyMin)
                r.Issues.Add(new DeckIssueItem
                {
                    Code = DeckIssueCode.NeutralHeavy, IsError = false, Value = neutral,
                    Text = "注意：無属性が" + neutral + "枚です。無属性のエネルギーは属性条件を満たしません（" + (Rules.NeutralHeavyMin - 1) + "枚以下がおすすめ）",
                });
        }

        /// <summary>1 枚追加できるか。判定順は Token → UnknownCard → DeckFull → MaxCopies。</summary>
        public static AddBlock CanAdd(IList<string> cards, string id)
        {
            if (Known(id) && CardDatabase.Get(id).IsToken) return AddBlock.Token;
            if (!Known(id)) return AddBlock.UnknownCard;
            if (cards != null && cards.Count >= Rules.DeckSize) return AddBlock.DeckFull;
            if (CountOf(cards, id) >= Rules.MaxCopies) return AddBlock.MaxCopies;
            return AddBlock.None;
        }

        public static string AddBlockText(AddBlock b)
        {
            switch (b)
            {
                case AddBlock.None: return "";
                case AddBlock.DeckFull: return "デッキは" + Rules.DeckSize + "枚までです";
                case AddBlock.MaxCopies: return "同じカードは" + Rules.MaxCopies + "枚までです";
                case AddBlock.Token: return "トークンはデッキに入れられません";
                case AddBlock.UnknownCard: return "存在しないカードです";
                default: return b.ToString();
            }
        }

        /// <summary>非無属性を枚数の多い順に並べる（同数なら表示の順 Rules.ColorOrder）。0 枚の色は含めない。</summary>
        public static List<CardColor> TopColors(IList<string> cards)
        {
            var counts = new int[Rules.ColorCount];
            if (cards != null)
                foreach (var id in cards)
                    if (Known(id)) counts[(int)CardDatabase.Get(id).Color]++;
            var list = new List<CardColor>();
            foreach (var c in Rules.NonNeutralColors) if (counts[(int)c] > 0) list.Add(c);
            list.Sort((a, b) => { int d = counts[(int)b].CompareTo(counts[(int)a]); return d != 0 ? d : Rules.DisplayIndex(a).CompareTo(Rules.DisplayIndex(b)); });
            return list;
        }
    }
}
