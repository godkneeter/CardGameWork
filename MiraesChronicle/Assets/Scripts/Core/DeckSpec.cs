using System;
using System.Collections.Generic;

namespace MiraesChronicle.Core
{
    /// <summary>
    /// 対戦に使うデッキのスナップショット。Cards は元のリストのコピーで、CanonicalOrder の順に並べる
    /// （同じ seed なら同じ対局になるように）。
    /// </summary>
    public sealed class DeckSpec
    {
        public string Name;
        public List<string> Cards = new List<string>();
        public bool IsPreset;
        public string PresetId;      // IsPreset のとき
        public string UserDeckId;    // マイデッキのとき
        /// <summary>表示用の上位 2 色（非無属性。無ければ null）。</summary>
        public CardColor? MainColorA;
        public CardColor? MainColorB;

        public static DeckSpec FromPreset(DeckDefinition d)
        {
            if (d == null) throw new ArgumentNullException(nameof(d));
            var s = Make(d.Name, d.Cards);
            s.IsPreset = true; s.PresetId = d.Id;
            s.MainColorA = d.ColorA; s.MainColorB = d.ColorB;
            return s;
        }

        public static DeckSpec FromUser(UserDeck u)
        {
            if (u == null) throw new ArgumentNullException(nameof(u));
            var s = Make(u.Name, u.Cards);
            s.UserDeckId = u.Id;
            return s;
        }

        public static DeckSpec FromCards(string name, IEnumerable<string> cards)
        {
            return Make(name, cards);
        }

        static DeckSpec Make(string name, IEnumerable<string> cards)
        {
            var list = cards != null ? new List<string>(cards) : new List<string>();
            list.Sort(DeckRules.CanonicalOrder);
            var top = DeckRules.TopColors(list);
            return new DeckSpec
            {
                Name = name ?? "",
                Cards = list,
                MainColorA = top.Count > 0 ? top[0] : (CardColor?)null,
                MainColorB = top.Count > 1 ? top[1] : (CardColor?)null,
            };
        }

        public DeckCheck Check() { return DeckRules.Check(Cards); }

        public override string ToString() { return (IsPreset ? "[P] " : "[U] ") + Name + " (" + Cards.Count + ")"; }
    }
}
