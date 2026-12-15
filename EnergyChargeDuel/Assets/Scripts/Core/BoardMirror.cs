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
        // MC-20261214-01: 新状態の写し（表示用）
        public CardColor ChargeColor = CardColor.Neutral; // エネルギーとして置かれた属性
        public bool Protection;
        public bool Stealth;
        public int Evasion;
        public int GrantedReduction;
        public bool Delayed;
        public int DelayedUntilTurn;
        public bool ExtraAction;
        public int ActionsUsed;
        public bool Revealed; // 手札が公開されている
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
        /// <summary>残響の保管数（CardColor の値で引く。公開情報）。</summary>
        public int[] Resonance = new int[Rules.ColorCount];
        public int ResonanceTotal { get { int n = 0; foreach (var v in Resonance) n += v; return n; } }
        public List<MirrorCard> Hand = new List<MirrorCard>();
        public List<MirrorCard> Energy = new List<MirrorCard>();
        public List<MirrorCard> Battle = new List<MirrorCard>();
        public List<MirrorCard> Resolving = new List<MirrorCard>();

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
        public int FusionGauge;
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
                    Active = e.Player; TurnNumber = e.Value;
                    // 次の自ターン開始まで持続する付与は、所有者のターン開始で消える（遅延はそのターン中は残る）
                    foreach (var c in p.Battle)
                    {
                        c.Protection = false; c.Stealth = false; c.Evasion = 0; c.GrantedReduction = 0; c.ExtraAction = false;
                        if (c.DelayedUntilTurn < TurnNumber) c.Delayed = false;
                    }
                    break;
                case EventType.Untapped:
                    foreach (var c in p.Energy) c.Tapped = false;
                    foreach (var c in p.Battle) { c.Tapped = false; c.Sick = false; c.ActionsUsed = 0; }
                    break;
                case EventType.CardDrawn:
                    p.DeckCount--; p.Hand.Add(new MirrorCard { Id = e.CardId, DefId = e.DefId, Owner = e.Player }); break;
                case EventType.HandOverflow:
                    p.DeckCount--; p.GraveCount++; p.LastGraveDefId = e.DefId; break;
                case EventType.Charged:
                    {
                        var c = Take(p.Hand, e.CardId) ?? new MirrorCard { Id = e.CardId, DefId = e.DefId, Owner = e.Player };
                        c.Tapped = false; c.ChargeColor = (CardColor)e.Value; p.Energy.Add(c);
                    }
                    break;
                case EventType.Boosted:
                    {
                        var bc = new MirrorCard { Id = e.CardId, DefId = e.DefId, Owner = e.Player, Tapped = true };
                        if (CardDatabase.Exists(bc.DefId)) bc.ChargeColor = bc.Def.Color; // Boost で置かれたエネルギーの色状態は主属性
                        p.DeckCount--; p.Energy.Add(bc);
                    }
                    break;
                case EventType.EnergyTapped:
                    foreach (var c in p.Energy) if (c.Id == e.CardId) c.Tapped = true;
                    break;
                case EventType.CardPlayed:
                    {
                        // 使用中のカードは解決中として保持する（ユニットは UnitEntered で盤面へ移る）
                        var c = Take(p.Hand, e.CardId);
                        if (c != null) p.Resolving.Add(c);
                    }
                    break;
                case EventType.UnitEntered:
                    Take(p.Resolving, e.CardId);
                    p.Battle.Add(new MirrorCard { Id = e.CardId, DefId = e.DefId, Owner = e.Player, Atk = e.Value, Health = e.Value2, MaxHp = e.Extra, Sick = e.Amount == 0 }); break;
                case EventType.TokenSummoned:
                    p.Battle.Add(new MirrorCard { Id = e.CardId, DefId = e.DefId, Owner = e.Player, Atk = e.Value, Health = e.Value2, MaxHp = e.Extra, Sick = true }); break;
                case EventType.SpellResolved:
                    Take(p.Resolving, e.CardId);
                    p.GraveCount++; p.LastGraveDefId = e.DefId; break;
                case EventType.Attack:
                    {
                        var a = FindBattle(e.SourceId);
                        if (a != null) { a.ActionsUsed++; a.Tapped = a.ActionsUsed >= (a.ExtraAction ? 2 : 1); }
                    }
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
                        if (u != null && !(CardDatabase.Exists(u.DefId) && u.Def.IsToken)) { p.GraveCount++; p.LastGraveDefId = u.DefId; }
                    }
                    break;
                case EventType.UnitBounced:
                    {
                        var u = Take(p.Battle, e.CardId);
                        if (u == null) break;
                        if (e.Value == 1) { u.Tapped = false; u.Sick = false; u.Protection = false; u.Stealth = false; u.Evasion = 0; u.GrantedReduction = 0; u.Delayed = false; u.ExtraAction = false; p.Hand.Add(u); }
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
                // MC-20261214-01: 残響・反応・融合・新状態
                case EventType.ResonanceGenerated:
                    p.Resonance[e.Value] += e.Amount; break;
                case EventType.ResonanceConsumed:
                case EventType.ResonanceErased:
                    p.Resonance[e.Value] -= e.Amount; break;
                case EventType.ReactionResolved:
                    FusionGauge = e.Value; break;
                case EventType.FusionStageChanged:
                    FusionGauge = e.Value2; break;
                case EventType.KeywordGranted:
                    {
                        var u = FindBattle(e.CardId);
                        if (u != null)
                        {
                            switch ((Keyword)e.Value)
                            {
                                case Keyword.Protection: u.Protection = true; break;
                                case Keyword.Stealth: u.Stealth = true; break;
                                case Keyword.Evasion: u.Evasion++; break;
                                case Keyword.Sturdy: if (e.Amount > u.GrantedReduction) u.GrantedReduction = e.Amount; break;
                                case Keyword.Delay: u.Delayed = true; u.DelayedUntilTurn = TurnNumber + 2; break;
                            }
                        }
                    }
                    break;
                case EventType.ExtraActionGranted:
                    { var u = FindBattle(e.CardId); if (u != null) { u.ExtraAction = true; u.Tapped = false; } }
                    break;
                case EventType.UnitHealed:
                    { var u = FindBattle(e.CardId); if (u != null) { u.Health = e.Value; u.MaxHp = e.Extra; } }
                    break;
                case EventType.HandRevealed:
                    { var u = FindIn(p.Hand, e.CardId); if (u != null) u.Revealed = true; }
                    break;
                case EventType.CardReturnedToHand:
                    p.GraveCount--; p.Hand.Add(new MirrorCard { Id = e.CardId, DefId = e.DefId, Owner = e.Player }); break;
                case EventType.CardToDeckBottom:
                    { var u = Take(p.Hand, e.CardId); if (u != null) p.DeckCount++; }
                    break;
                case EventType.DraftChosen:
                    p.Hand.Add(new MirrorCard { Id = e.CardId, DefId = e.DefId, Owner = e.Player }); break;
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
                if (m.Resolving.Count != r.Resolving.Count) return "resolving" + i;
                if (!SameIds(m.Hand, r.Hand)) return "hand" + i;
                for (int c = 0; c < Rules.ColorCount; c++) if (m.Resonance[c] != r.Resonance[c]) return "resonance" + i;
                if (m.Energy.Count != r.Energy.Count) return "energy" + i;
                for (int k = 0; k < r.Energy.Count; k++)
                {
                    var me = FindIn(m.Energy, r.Energy[k].Id);
                    if (me == null || me.Tapped != r.Energy[k].Tapped) return "energyTap" + i;
                    if (me.ChargeColor != r.Energy[k].ChargeColor) return "energyColor" + i;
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
            if (!s.IsOver && !s.InMulligan && Active != s.Active) return "active";
            if (FusionGauge != s.FusionGauge) return "fusionGauge";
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
                for (int c = 0; c < Rules.ColorCount; c++) p.Resonance[c] = r.Resonance[c];
                foreach (var c in r.Hand) p.Hand.Add(new MirrorCard { Id = c.Id, DefId = c.Def.Id, Owner = i, Revealed = c.Revealed });
                foreach (var c in r.Energy) p.Energy.Add(new MirrorCard { Id = c.Id, DefId = c.Def.Id, Owner = i, Tapped = c.Tapped, ChargeColor = c.ChargeColor });
                foreach (var c in r.Resolving) p.Resolving.Add(new MirrorCard { Id = c.Id, DefId = c.Def.Id, Owner = i });
                foreach (var c in r.Battle) p.Battle.Add(new MirrorCard { Id = c.Id, DefId = c.Def.Id, Owner = i, Atk = c.Atk, Health = c.Health, MaxHp = c.MaxHp, Tapped = c.Tapped, Sick = c.Sick && !c.Has(Keyword.Haste), Protection = c.GrantedProtection, Stealth = c.GrantedStealth, Evasion = c.EvasionCharges, GrantedReduction = c.GrantedReduction, Delayed = c.DelayedUntilTurn == s.TurnNumber, DelayedUntilTurn = c.DelayedUntilTurn, ExtraAction = c.ExtraActionUsed, ActionsUsed = c.ActionsUsed });
            }
            m.Active = s.Active; m.TurnNumber = s.TurnNumber; m.FusionGauge = s.FusionGauge; m.IsOver = s.IsOver; m.Winner = s.Winner; m.Reason = s.OverReason;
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
