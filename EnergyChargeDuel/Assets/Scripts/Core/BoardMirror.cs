using System.Collections.Generic;

namespace EnergyCharge.Core.Presentation
{
    public sealed class MirrorCard
    {
        public int Id;
        public string DefId;
        public int Owner;
        public bool Tapped;
        public bool Sick;
        public int Atk;
        public int Health;
        public int MaxHp;
        public CardDefinition Def { get { return CardDatabase.Get(DefId); } }
    }

    public sealed class MirrorPlayer
    {
        public int Life = Rules.StartingLife;
        public int DeckCount;
        public int GraveCount;
        public string LastGraveDefId;
        public int ChargeAllowance = 1;
        public int ChargesUsed;
        public int ChargesLeft { get { return ChargeAllowance - ChargesUsed; } }
        public List<MirrorCard> Hand = new List<MirrorCard>();
        public List<MirrorCard> Energy = new List<MirrorCard>();
        public List<MirrorCard> Battle = new List<MirrorCard>();

        public int UntappedEnergy { get { int n = 0; foreach (var e in Energy) if (!e.Tapped) n++; return n; } }
    }

    /// <summary>
    /// イベントだけから組み立てる盤面の写し。View はこれを描画するので、演出中に先の結果が見えない。
    /// 全イベント適用後はエンジンの状態と一致する（テストで検証）。
    /// </summary>
    public sealed class BoardMirror
    {
        public MirrorPlayer[] P = { new MirrorPlayer(), new MirrorPlayer() };
        public int Active = -1;
        public int TurnNumber;
        public bool IsOver;
        public int Winner = -1;
        public GameOverReason Reason;

        public BoardMirror(int deckCount0, int deckCount1)
        {
            P[0].DeckCount = deckCount0; P[1].DeckCount = deckCount1;
        }

        MirrorCard Take(List<MirrorCard> l, int id)
        {
            for (int i = 0; i < l.Count; i++) if (l[i].Id == id) { var c = l[i]; l.RemoveAt(i); return c; }
            return null;
        }

        public MirrorCard FindBattle(int id)
        {
            foreach (var p in P) foreach (var c in p.Battle) if (c.Id == id) return c;
            return null;
        }

        public MirrorCard FindAny(int id)
        {
            foreach (var p in P)
            {
                foreach (var c in p.Battle) if (c.Id == id) return c;
                foreach (var c in p.Hand) if (c.Id == id) return c;
                foreach (var c in p.Energy) if (c.Id == id) return c;
            }
            return null;
        }

        public void Apply(GameEvent e)
        {
            MirrorPlayer p = e.Player >= 0 && e.Player < 2 ? P[e.Player] : null;
            switch (e.Type)
            {
                case EventType.TurnStarted:
                    Active = e.Player; TurnNumber = e.Value; break;
                case EventType.Untapped:
                    foreach (var c in p.Energy) c.Tapped = false;
                    foreach (var c in p.Battle) { c.Tapped = false; c.Sick = false; }
                    break;
                case EventType.CardDrawn:
                    p.DeckCount--; p.Hand.Add(new MirrorCard { Id = e.CardId, DefId = e.DefId, Owner = e.Player }); break;
                case EventType.HandOverflow:
                    p.DeckCount--; p.GraveCount++; p.LastGraveDefId = e.DefId; break;
                case EventType.Charged:
                    {
                        var c = Take(p.Hand, e.CardId) ?? new MirrorCard { Id = e.CardId, DefId = e.DefId, Owner = e.Player };
                        c.Tapped = false; p.Energy.Add(c);
                    }
                    break;
                case EventType.Boosted:
                    p.DeckCount--; p.Energy.Add(new MirrorCard { Id = e.CardId, DefId = e.DefId, Owner = e.Player, Tapped = true }); break;
                case EventType.EnergyTapped:
                    foreach (var c in p.Energy) if (c.Id == e.CardId) c.Tapped = true;
                    break;
                case EventType.CardPlayed:
                    Take(p.Hand, e.CardId); break;
                case EventType.UnitEntered:
                    p.Battle.Add(new MirrorCard { Id = e.CardId, DefId = e.DefId, Owner = e.Player, Atk = e.Value, Health = e.Value2, MaxHp = e.Extra, Sick = e.Amount == 0 }); break;
                case EventType.TokenSummoned:
                    p.Battle.Add(new MirrorCard { Id = e.CardId, DefId = e.DefId, Owner = e.Player, Atk = e.Value, Health = e.Value2, MaxHp = e.Extra, Sick = true }); break;
                case EventType.SpellResolved:
                    p.GraveCount++; p.LastGraveDefId = e.DefId; break;
                case EventType.Attack:
                    { var a = FindBattle(e.SourceId); if (a != null) a.Tapped = true; }
                    break;
                case EventType.UnitDamaged:
                    { var u = FindBattle(e.CardId); if (u != null) { u.Health = e.Value; u.MaxHp = e.Extra; } }
                    break;
                case EventType.UnitBuffed:
                    { var u = FindBattle(e.CardId); if (u != null) { u.Atk = e.Value; u.Health = e.Value2; u.MaxHp = e.Extra; } }
                    break;
                case EventType.PlayerDamaged:
                case EventType.PlayerHealed:
                    p.Life = e.Value; break;
                case EventType.UnitDestroyed:
                    {
                        var u = Take(p.Battle, e.CardId);
                        if (u != null && !u.Def.IsToken) { p.GraveCount++; p.LastGraveDefId = u.DefId; }
                    }
                    break;
                case EventType.UnitBounced:
                    {
                        var u = Take(p.Battle, e.CardId);
                        if (u == null) break;
                        if (e.Value == 1) { u.Tapped = false; u.Sick = false; p.Hand.Add(u); }
                        else if (e.Value == 2) { p.GraveCount++; p.LastGraveDefId = u.DefId; }
                    }
                    break;
                case EventType.CardDiscarded:
                    // v0.8 手札破壊: 手札から墓地へ（HandOverflow は山札から墓地なので別）
                    { var u = Take(p.Hand, e.CardId); p.GraveCount++; p.LastGraveDefId = u != null ? u.DefId : e.DefId; }
                    break;
                case EventType.DamageReduced:
                    break; // 状態は変わらない（表示だけ）
                case EventType.EnergyUntapped:
                    foreach (var c in p.Energy) if (c.Id == e.CardId) c.Tapped = false;
                    break;
                case EventType.ChargeAllowanceChanged:
                    p.ChargeAllowance = e.Value; p.ChargesUsed = e.Value2; break;
                case EventType.GameOver:
                    IsOver = true; Winner = e.Player; Reason = (GameOverReason)e.Value; break;
            }
        }

        /// <summary>エンジン状態との差分（空なら一致）。</summary>
        public string Diff(GameState s)
        {
            if (s.IsOver)
            {
                // 決着後のゾーン移動はイベント化しないので、勝敗だけ比べる
                if (!IsOver) return "over";
                return Winner == s.Winner ? "" : "winner";
            }
            for (int i = 0; i < 2; i++)
            {
                var m = P[i]; var r = s.Players[i];
                if (m.Life != r.Life) return "life" + i;
                if (m.ChargeAllowance != r.ChargeAllowance || m.ChargesUsed != r.ChargesUsed) return "charges" + i;
                if (m.DeckCount != r.Deck.Count) return "deck" + i + " " + m.DeckCount + "/" + r.Deck.Count;
                if (m.GraveCount != r.Graveyard.Count) return "grave" + i + " " + m.GraveCount + "/" + r.Graveyard.Count;
                if (!SameIds(m.Hand, r.Hand)) return "hand" + i;
                if (m.Energy.Count != r.Energy.Count) return "energy" + i;
                for (int k = 0; k < r.Energy.Count; k++)
                {
                    var me = FindIn(m.Energy, r.Energy[k].Id);
                    if (me == null || me.Tapped != r.Energy[k].Tapped) return "energyTap" + i;
                }
                if (m.Battle.Count != r.Battle.Count) return "battle" + i;
                for (int k = 0; k < r.Battle.Count; k++)
                {
                    var a = m.Battle[k]; var b = r.Battle[k];
                    if (a.Id != b.Id || a.Atk != b.Atk || a.Health != b.Health || a.Tapped != b.Tapped) return "unit" + i + " " + b;
                    bool sickR = b.Sick && !b.Has(Keyword.Haste);
                    if (a.Sick != sickR) return "sick" + i + " " + b;
                }
            }
            if (!s.IsOver && Active != s.Active) return "active";
            if (IsOver != s.IsOver) return "over";
            return "";
        }


        /// <summary>エンジン状態から作り直す（ずれの自己修復用）。</summary>
        public static BoardMirror FromState(GameState s)
        {
            var m = new BoardMirror(0, 0);
            for (int i = 0; i < 2; i++)
            {
                var r = s.Players[i]; var p = m.P[i];
                p.Life = r.Life; p.DeckCount = r.Deck.Count; p.GraveCount = r.Graveyard.Count;
                p.ChargeAllowance = r.ChargeAllowance; p.ChargesUsed = r.ChargesUsed;
                p.LastGraveDefId = r.Graveyard.Count > 0 ? r.Graveyard[r.Graveyard.Count - 1].Def.Id : null;
                foreach (var c in r.Hand) p.Hand.Add(new MirrorCard { Id = c.Id, DefId = c.Def.Id, Owner = i });
                foreach (var c in r.Energy) p.Energy.Add(new MirrorCard { Id = c.Id, DefId = c.Def.Id, Owner = i, Tapped = c.Tapped });
                foreach (var c in r.Battle) p.Battle.Add(new MirrorCard { Id = c.Id, DefId = c.Def.Id, Owner = i, Atk = c.Atk, Health = c.Health, MaxHp = c.MaxHp, Tapped = c.Tapped, Sick = c.Sick && !c.Has(Keyword.Haste) });
            }
            m.Active = s.Active; m.TurnNumber = s.TurnNumber; m.IsOver = s.IsOver; m.Winner = s.Winner; m.Reason = s.OverReason;
            return m;
        }

        static MirrorCard FindIn(List<MirrorCard> l, int id) { foreach (var c in l) if (c.Id == id) return c; return null; }

        static bool SameIds(List<MirrorCard> a, List<CardInstance> b)
        {
            if (a.Count != b.Count) return false;
            var set = new HashSet<int>();
            foreach (var c in a) set.Add(c.Id);
            foreach (var c in b) if (!set.Contains(c.Id)) return false;
            return true;
        }
    }
}
