using System;
using System.Collections.Generic;

namespace MiraesChronicle.Core.Presentation
{
    public static class BattleField
    {
        // 表示用の舞台属性。無も集計し、同数なら表示順で先の属性を残す。
        public static CardColor? MainColor(IEnumerable<string> cardIds)
        {
            var counts = new int[Rules.ColorCount];
            foreach (string id in cardIds)
            {
                var card = CardDatabase.Get(id);
                foreach (var color in Rules.ColorOrder)
                    if (card.HasColor(color)) counts[(int)color]++;
            }

            CardColor? best = null;
            int most = 0;
            foreach (var color in Rules.ColorOrder)
            {
                if (counts[(int)color] <= most) continue;
                best = color;
                most = counts[(int)color];
            }
            return best;
        }
    }

    // 対戦画面の音楽選択。未設定と無属性を区別する。
    public static class BattleMusic
    {
        const int ClimaxLife = 5;

        public static bool ShouldPlayTrump(BoardMirror state) =>
            state.Stage >= FusionStage.Singularity ||
            state.P[0].Life <= ClimaxLife || state.P[1].Life <= ClimaxLife;

        internal static string ColorKey(CardColor? field) => field switch
            {
                CardColor.Fire => "fire",
                CardColor.Water => "water",
                CardColor.Nature => "wind",
                CardColor.Earth => "earth",
                CardColor.Light => "light",
                CardColor.Dark => "dark",
                CardColor.Neutral => "none",
                _ => null
            };

        public static string Track(CardColor? field, bool trump)
        {
            string key = ColorKey(field);
            return key == null ? "bgm_battle" : "bgm_" + key + (trump ? "_trump" : "_normal");
        }
    }

    // 差分が必要なため、表示盤面へのイベント反映直前に呼ぶ。
    public static class BattleSounds
    {
        /// <summary>手札をドローしたとき（ターン開始・効果・後攻の追加ドロー・初期手札・マリガンの引き直し）。</summary>
        public const string DrawKey = "draw";
        /// <summary>エネルギーが貯まったとき（チャージ・エネルギーブースト）。</summary>
        public const string ChargeKey = "charge";
        /// <summary>残響が貯まったとき（生成数 1 以上）。</summary>
        public const string ResonanceKey = "resonance";

        public static void OnAction(ActionResult result, Action<string> play)
        {
            if (!result.Ok) play("error");
        }

        public static void OnEvent(GameEvent e, BoardMirror before, int human,
            DeckSpec player, DeckSpec cpu, Action<string> play)
        {
            switch (e.Type)
            {
                case EventType.TurnStarted:
                    if (e.Player == human) play("turn");
                    break;
                // MC-20261217-06: 効果音3点（ドロー・エネルギー・残響）はここで決める。エンジンは実際に起きたときだけイベントを出す
                // （山札切れで引けない・チャージ失敗ではイベントが出ない）。3 つは別の音（se_draw・se_charge・se_resonance）。
                case EventType.CardDrawn:
                    play(DrawKey);
                    break;
                case EventType.Charged:
                case EventType.Boosted:
                    play(ChargeKey);
                    break;
                case EventType.ResonanceGenerated:
                    if (e.Amount > 0) play(ResonanceKey);
                    break;
                case EventType.UnitBuffed:
                    var unit = before.FindBattle(e.CardId);
                    if (e.Amount > 0 || (unit != null && e.Extra > unit.MaxHp)) play("buff");
                    break;
                case EventType.FusionStageChanged:
                    if (e.Value > (int)before.Stage) play("fusion");
                    break;
                case EventType.CardPlayed:
                    var deck = e.Player == human ? player : cpu;
                    if (deck.IsPreset && !string.IsNullOrEmpty(e.DefId) &&
                        DeckDefinitions.Get(deck.PresetId)?.KeyCardId == e.DefId) play("trump");
                    break;
                case EventType.ReactionDeclared:
                    // 二属性を同時に鳴らさず、宣言順で最初に判別できる属性を使う。
                    var color = BattleMusic.ColorKey((CardColor)e.Value) ?? BattleMusic.ColorKey((CardColor)e.Value2);
                    play(color == null ? "reaction" : "reaction_" + color);
                    break;
            }
        }
    }

    /// <summary>
    /// MC-20261217-06: 対戦ログの行とカードの結び付け（ログの行をクリックしてカードを大きく見るため）。
    /// イベントの DefId・CardId・SourceId（写しで引く）の順に候補を見て、カード名がその行の文に含まれているものだけを返す。
    /// 文に名前が出ていないカード（伏せられた手札など）は結び付けない＝新しい情報は出さない。見つからなければ null。
    /// </summary>
    public static class LogCardLink
    {
        public static string Find(GameEvent e, BoardMirror before)
        {
            if (e == null || string.IsNullOrEmpty(e.Message)) return null;
            string hit = Match(e.DefId, e.Message);
            if (hit != null) return hit;
            if (before != null)
            {
                if (e.CardId != 0) { var c = before.FindAny(e.CardId); if (c != null && (hit = Match(c.DefId, e.Message)) != null) return hit; }
                if (e.SourceId != 0) { var c = before.FindAny(e.SourceId); if (c != null && (hit = Match(c.DefId, e.Message)) != null) return hit; }
            }
            return null;
        }

        static string Match(string defId, string message)
        {
            if (string.IsNullOrEmpty(defId) || !CardDatabase.Exists(defId)) return null;
            string name = CardDatabase.Get(defId).Name;
            return !string.IsNullOrEmpty(name) && message.Contains(name) ? defId : null;
        }
    }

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
        // MC-20261215-05
        /// <summary>手札のこのターンのコスト軽減（墓地から戻したカードなど。公開情報）。</summary>
        public int CostReduction;
        // MC-20261216-07: 一時修正の持続区分ごとの内訳（UnitBuffed の値。段階効果の修正は含めない）
        /// <summary>「ターン終了まで」の修正（攻撃力・体力）。</summary>
        public int TurnEndAtk, TurnEndHp;
        /// <summary>「次の自ターン開始まで」の修正（攻撃力・体力）。</summary>
        public int NextTurnAtk, NextTurnHp;
        public bool HasTurnEndMod { get { return TurnEndAtk != 0 || TurnEndHp != 0; } }
        public bool HasNextTurnMod { get { return NextTurnAtk != 0 || NextTurnHp != 0; } }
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
        // MC-20261215-05: 効果生成の頻度・総量と接触の軽減（いずれも公開情報）
        /// <summary>このターンの効果生成の合計（Rules.EffectGenCapPerTurn まで）。</summary>
        public int EffectGenUsed;
        /// <summary>このターン生成を使ったカード（頻度枠の鍵＝カード ID または効果グループ ID）。生成済みマーカー用。</summary>
        public HashSet<string> UsedGenKeys = new HashSet<string>();
        /// <summary>このターン接触のコスト −1 を使ったか。</summary>
        public bool ContactDiscountUsed;
        public int EffectGenLeft { get { int n = Rules.EffectGenCapPerTurn - EffectGenUsed; return n < 0 ? 0 : n; } }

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
                    // MC-20261215-05: ターン開始時に手番プレイヤーの効果生成・接触の枠が戻る（エンジンの BeginTurn と同じ）
                    p.EffectGenUsed = 0; p.UsedGenKeys.Clear(); p.ContactDiscountUsed = false;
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
                    p.DeckCount--; p.Hand.Add(new MirrorCard { Id = e.CardId, DefId = e.DefId, Owner = e.Player, CostReduction = e.Extra }); break;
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
                    { var u = FindBattle(e.CardId); if (u != null) { u.Atk = e.Value; u.Health = e.Value2; u.MaxHp = e.Extra;
                        u.TurnEndAtk = e.TurnEndAtk; u.TurnEndHp = e.TurnEndHp; u.NextTurnAtk = e.NextTurnAtk; u.NextTurnHp = e.NextTurnHp; } }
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
                        if (e.Value == 1) { u.Tapped = false; u.Sick = false; u.Protection = false; u.Stealth = false; u.Evasion = 0; u.GrantedReduction = 0; u.Delayed = false; u.ExtraAction = false; u.CostReduction = e.Extra; p.Hand.Add(u); }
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
                    p.GraveCount--; p.Hand.Add(new MirrorCard { Id = e.CardId, DefId = e.DefId, Owner = e.Player, CostReduction = e.Extra }); break;
                case EventType.CardToDeckBottom:
                    { var u = Take(p.Hand, e.CardId); if (u != null) p.DeckCount++; }
                    break;
                case EventType.DraftChosen:
                    p.Hand.Add(new MirrorCard { Id = e.CardId, DefId = e.DefId, Owner = e.Player, CostReduction = e.Extra }); break;
                case EventType.TurnEnded:
                    // 終了フェーズで手札の「このターン」のコスト軽減が消える（エンジンの DoEndTurn と同じ。TurnEnded の直後に消す）
                    foreach (var q in P) foreach (var c in q.Hand) c.CostReduction = 0;
                    break;
                case EventType.EffectGenerationUsed:
                    if (e.DefId != null) p.UsedGenKeys.Add(e.DefId);
                    p.EffectGenUsed = e.Value;
                    break;
                case EventType.ContactDiscountUsed:
                    p.ContactDiscountUsed = true; break;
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
                // MC-20261215-05: 表示用の写し（効果生成の合計・生成済みの鍵・接触の軽減・手札のコスト軽減）
                if (m.EffectGenUsed != r.EffectGenUsedThisTurn) return "effectGen" + i + " " + m.EffectGenUsed + "/" + r.EffectGenUsedThisTurn;
                if (!m.UsedGenKeys.SetEquals(r.UsedGenKeys)) return "genKeys" + i;
                if (m.ContactDiscountUsed != r.ContactDiscountUsed) return "contact" + i;
                foreach (var hc in r.Hand)
                {
                    var mh = FindIn(m.Hand, hc.Id);
                    if (mh == null || mh.CostReduction != hc.CostReductionThisTurn) return "handCost" + i + " " + hc.Id;
                }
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
                    if (a.TurnEndAtk != b.TempAtk(DurationKind.UntilTurnEnd) || a.TurnEndHp != b.TempHp(DurationKind.UntilTurnEnd)
                        || a.NextTurnAtk != b.TempAtk(DurationKind.UntilNextTurnStart) || a.NextTurnHp != b.TempHp(DurationKind.UntilNextTurnStart)) return "unitMods" + i + " " + b;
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
                foreach (var c in r.Hand) p.Hand.Add(new MirrorCard { Id = c.Id, DefId = c.Def.Id, Owner = i, Revealed = c.Revealed, CostReduction = c.CostReductionThisTurn });
                p.EffectGenUsed = r.EffectGenUsedThisTurn; p.UsedGenKeys = new HashSet<string>(r.UsedGenKeys); p.ContactDiscountUsed = r.ContactDiscountUsed;
                foreach (var c in r.Energy) p.Energy.Add(new MirrorCard { Id = c.Id, DefId = c.Def.Id, Owner = i, Tapped = c.Tapped, ChargeColor = c.ChargeColor });
                foreach (var c in r.Resolving) p.Resolving.Add(new MirrorCard { Id = c.Id, DefId = c.Def.Id, Owner = i });
                foreach (var c in r.Battle) p.Battle.Add(new MirrorCard { Id = c.Id, DefId = c.Def.Id, Owner = i, Atk = c.Atk, Health = c.Health, MaxHp = c.MaxHp, Tapped = c.Tapped, Sick = c.Sick && !c.Has(Keyword.Haste), Protection = c.GrantedProtection, Stealth = c.GrantedStealth, Evasion = c.EvasionCharges, GrantedReduction = c.GrantedReduction, Delayed = c.DelayedUntilTurn == s.TurnNumber, DelayedUntilTurn = c.DelayedUntilTurn, ExtraAction = c.ExtraActionUsed, ActionsUsed = c.ActionsUsed,
                    TurnEndAtk = c.TempAtk(DurationKind.UntilTurnEnd), TurnEndHp = c.TempHp(DurationKind.UntilTurnEnd), NextTurnAtk = c.TempAtk(DurationKind.UntilNextTurnStart), NextTurnHp = c.TempHp(DurationKind.UntilNextTurnStart) });
            }
            m.Active = s.Active; m.TurnNumber = s.TurnNumber; m.FusionGauge = s.FusionGauge; m.IsOver = s.IsOver; m.Winner = s.Winner; m.Reason = s.OverReason;
            return m;
        }

        static MirrorCard FindIn(List<MirrorCard> l, int id) { foreach (var c in l) if (c.Id == id) return c; return null; }

        // ------------------------------------------------------------ MC-20261215-05: 表示用の値（エンジン状態を直接見ない）

        /// <summary>写しの融合度から求めた境界融合の段階。</summary>
        public FusionStage Stage { get { return GameState.StageOf(FusionGauge); } }

        /// <summary>
        /// 手札のカードの実効コスト（GameEngine.EffectiveCostFor と同じ計算を写しの値で行う）：
        /// このターンのコスト軽減＋接触の −1（段階が接触以上・複数勢力カード・このターン未使用）。
        /// </summary>
        public int EffectiveCost(MirrorCard c)
        {
            if (c == null || c.Owner < 0 || c.Owner > 1) return 0;
            var def = c.Def;
            if (def == null) return 0;
            int red = c.CostReduction;
            if (Stage >= FusionStage.Contact && def.IsMultiFaction && !P[c.Owner].ContactDiscountUsed) red += 1;
            return EnergyPayment.EffectiveCost(def, red);
        }

        /// <summary>このターン残響の生成（頻度制限）を使ったカードのマーカー（「生成済み」）。無ければ null。</summary>
        public string GenMarker(MirrorCard m)
        {
            if (m == null || m.Owner < 0 || m.Owner > 1 || m.DefId == null || !CardDatabase.Exists(m.DefId)) return null;
            var def = m.Def;
            var keys = P[m.Owner].UsedGenKeys;
            foreach (var e in def.Effects)
                if (e.Kind == EffectKind.GenerateResonance && keys.Contains(e.EffectGroupId ?? def.Id)) return GenMarkerText;
            return null;
        }

        public const string GenMarkerText = "生成済み";

        static bool SameIds(List<MirrorCard> a, List<CardInstance> b)
        {
            if (a.Count != b.Count) return false;
            var set = new HashSet<int>();
            foreach (var c in a) set.Add(c.Id);
            foreach (var c in b) if (!set.Contains(c.Id)) return false;
            return true;
        }
    }

    /// <summary>
    /// 盤面の同名スタック表示の組分け（MC-20261215-02 で View に実装したものを、MC-20261215-05 で dotnet テストのため Core に移した。挙動は同じ）。
    /// カード ID が同じで個体状態がすべて同じユニットが MinStack 体以上いるとき、その組を 1 枚に圧縮する。4 体以下の組は個別表示のまま。
    /// </summary>
    public static class UnitStacks
    {
        /// <summary>同じスタックにまとめてよいかを決める鍵。ここに無い状態の違いがあると見た目が同じでも別スタックになる。</summary>
        public static string Key(MirrorCard m, string marker)
        {
            return string.Join("|", new string[] {
                m.DefId, m.Owner.ToString(),
                m.Atk.ToString(), m.Health.ToString(), m.MaxHp.ToString(),        // 実効攻撃力・実効体力・蓄積ダメージ（MaxHp − Health）
                m.Tapped ? "T" : "-", m.Sick ? "S" : "-", m.ActionsUsed.ToString(), m.ExtraAction ? "X" : "-", // 行動済み・召喚酔いの別
                m.Protection ? "P" : "-", m.Stealth ? "H" : "-", m.Evasion.ToString(), m.GrantedReduction.ToString(),
                m.Delayed ? "D" + m.DelayedUntilTurn : "-",                        // 付与状態
                marker ?? "" });                                                   // 生成済みマーカー（見た目が違うため）
        }

        /// <summary>この体数以上の同名・同状態の組だけを 1 枚に圧縮する（4 体以下は個別表示のまま）。</summary>
        public const int MinStack = 5;

        public static List<List<MirrorCard>> Group(List<MirrorCard> units, Func<MirrorCard, string> marker)
        {
            var keys = new List<string>();
            var count = new Dictionary<string, int>();
            foreach (var m in units)
            {
                string k = Key(m, marker != null ? marker(m) : null);
                keys.Add(k);
                int n; count.TryGetValue(k, out n); count[k] = n + 1;
            }
            // 盤面の並び順を保つ：圧縮する組は最初の個体の位置に置き、圧縮しない個体はそれぞれの位置に 1 枚ずつ置く
            var result = new List<List<MirrorCard>>();
            var index = new Dictionary<string, int>();
            for (int j = 0; j < units.Count; j++)
            {
                string k = keys[j];
                if (count[k] < MinStack) { result.Add(new List<MirrorCard> { units[j] }); continue; }
                int i;
                if (index.TryGetValue(k, out i)) result[i].Add(units[j]);
                else { index[k] = result.Count; result.Add(new List<MirrorCard> { units[j] }); }
            }
            return result;
        }

        /// <summary>
        /// スタックへの操作を 1 体分にするため、操作する個体を 1 体選ぶ（組の末尾から、eligible を満たす最初の個体）。
        /// 合否は呼び出し側が渡す eligible（エンジンの列挙・ISM の強調）に従い、ここでは判定しない。該当なしは -1。
        /// 末尾から選ぶのは、行動した 1 体が別の組に分かれても元のスタックの表示が残るようにするため。
        /// </summary>
        public static int PickMember(IList<int> members, Func<int, bool> eligible)
        {
            if (members == null) return -1;
            for (int i = members.Count - 1; i >= 0; i--)
                if (eligible == null || eligible(members[i])) return members[i];
            return -1;
        }
    }
}
