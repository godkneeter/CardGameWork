using System;
using System.Collections.Generic;

namespace EnergyCharge.Core
{
    public sealed class ActionResult
    {
        public bool Ok;
        public FailReason Reason;
        public List<GameEvent> Events = new List<GameEvent>();
    }

    /// <summary>
    /// ルールエンジン。状態は即時に更新し、View 用に GameEvent を返す。
    /// 操作口は Apply(GameAction) だけ。合法性判定は Check* / GetLegalActions で UI と AI が共有する。
    /// </summary>
    public sealed class GameEngine
    {
        public GameState State { get; private set; }
        public string[] PlayerNames = { "プレイヤー1", "プレイヤー2" };

        List<GameEvent> ev = new List<GameEvent>();
        readonly Queue<PendingTrigger> triggerQueue = new Queue<PendingTrigger>();
        int chainCount;

        struct PendingTrigger
        {
            public int Owner;
            public int SourceId;
            public CardDefinition Def;
        }

        public GameEngine() { }

        GameEngine(GameState s, string[] names) { State = s; PlayerNames = (string[])names.Clone(); }

        /// <summary>AI の先読み用の深いコピー。</summary>
        public GameEngine CloneEngine() { return new GameEngine(State.Clone(), PlayerNames); }

        /// <summary>テスト用: 任意の状態を注入する。</summary>
        public static GameEngine FromState(GameState s) { return new GameEngine(s, new[] { "プレイヤー1", "プレイヤー2" }); }

        // ------------------------------------------------------------------ 開始

        public List<GameEvent> StartGame(int seed, IList<string> deck0, IList<string> deck1, int firstPlayer = -1)
        {
            var rng = new GameRng(seed);
            State = new GameState { Seed = seed };
            for (int i = 0; i < 2; i++) State.Players[i] = new PlayerState { Index = i };
            BuildDeck(State.Players[0], deck0, rng);
            BuildDeck(State.Players[1], deck1, rng);
            State.FirstPlayer = firstPlayer >= 0 ? firstPlayer : rng.Next(2);
            ev = new List<GameEvent>();
            Emit(new GameEvent { Type = EventType.GameStarted, Player = State.FirstPlayer, Value = seed, Message = "対戦開始（seed " + seed + "）。先攻: " + PlayerNames[State.FirstPlayer] });
            for (int i = 0; i < 2; i++)
                for (int k = 0; k < Rules.StartingHand; k++) DrawCard(i, false);
            State.Active = State.FirstPlayer;
            State.TurnNumber = 0;
            State.RngState = GameState.InitialRngState(seed);
            BeginTurn();
            return Flush();
        }

        void BuildDeck(PlayerState p, IList<string> ids, GameRng rng)
        {
            foreach (var id in ids)
            {
                var c = new CardInstance { Id = State.NextInstanceId++, Def = CardDatabase.Get(id), Owner = p.Index, Zone = Zone.Deck };
                p.Deck.Add(c);
            }
            rng.Shuffle(p.Deck);
        }

        // ------------------------------------------------------------------ 判定 API

        public FailReason CheckCharge(int player, int cardId)
        {
            var s = State;
            if (s.IsOver) return FailReason.GameOver;
            if (s.Active != player) return FailReason.NotYourTurn;
            if (s.ActionsThisTurn >= Rules.ActionLimitPerTurn) return FailReason.ActionLimit;
            var p = s.Players[player];
            if (FindIn(p.Hand, cardId) == null) return FailReason.NotInHand;
            if (p.ChargesUsed >= p.ChargeAllowance) return FailReason.AlreadyCharged;
            return FailReason.None;
        }

        /// <summary>カードを使えるか（対象は問わない。対象必須の効果は有効対象の有無を見る）。</summary>
        public FailReason CheckPlay(int player, int cardId) { int s; return CheckPlay(player, cardId, out s); }

        public FailReason CheckPlay(int player, int cardId, out int shortage)
        {
            shortage = 0;
            var s = State;
            if (s.IsOver) return FailReason.GameOver;
            if (s.Active != player) return FailReason.NotYourTurn;
            if (s.ActionsThisTurn >= Rules.ActionLimitPerTurn) return FailReason.ActionLimit;
            var p = s.Players[player];
            var c = FindIn(p.Hand, cardId);
            if (c == null) return FailReason.NotInHand;
            var r = EnergyPayment.Check(p, c.Def, out shortage);
            if (r != FailReason.None) return r;
            if (c.Def.Type == CardType.Unit && p.Battle.Count >= Rules.BoardLimit) return FailReason.BoardFull;
            if (c.Def.Type == CardType.Spell)
            {
                var te = c.Def.PlayTargetEffect;
                if (te != null && GetValidTargets(player, cardId).Count == 0) return FailReason.NoValidTarget;
            }
            return FailReason.None;
        }

        /// <summary>カード使用時に選べる対象（対象を取らないカードは空）。</summary>
        public List<Target> GetValidTargets(int player, int cardId)
        {
            var list = new List<Target>();
            var c = State.Find(cardId);
            if (c == null) return list;
            var te = c.Def.PlayTargetEffect;
            if (te == null) return list;
            CollectTargets(player, te, cardId, list);
            return list;
        }

        void CollectTargets(int player, EffectSpec e, int sourceId, List<Target> list)
        {
            var me = State.Players[player];
            var opp = State.Opponent(player);
            switch (e.Target)
            {
                case TargetRule.EnemyUnit:
                    foreach (var u in opp.Battle) AddUnitTarget(e, u, list);
                    break;
                case TargetRule.FriendlyUnit:
                    foreach (var u in me.Battle) AddUnitTarget(e, u, list);
                    break;
                case TargetRule.AnyUnit:
                case TargetRule.AnyOtherUnit:
                    foreach (var u in me.Battle) if (!(e.Target == TargetRule.AnyOtherUnit && u.Id == sourceId)) AddUnitTarget(e, u, list);
                    foreach (var u in opp.Battle) if (!(e.Target == TargetRule.AnyOtherUnit && u.Id == sourceId)) AddUnitTarget(e, u, list);
                    break;
                case TargetRule.EnemyUnitOrPlayer:
                    foreach (var u in opp.Battle) AddUnitTarget(e, u, list);
                    list.Add(Target.ToPlayer(opp.Index));
                    break;
            }
        }

        static void AddUnitTarget(EffectSpec e, CardInstance u, List<Target> list)
        {
            if (e.Kind == EffectKind.DestroyAtkLE && u.Atk > e.Amount) return;
            list.Add(Target.ToUnit(u.Id, u.Owner));
        }

        public bool IsValidPlayTarget(int player, int cardId, Target t)
        {
            foreach (var v in GetValidTargets(player, cardId)) if (v.SameAs(t)) return true;
            return false;
        }

        public FailReason CheckAttacker(int player, int attackerId)
        {
            var s = State;
            if (s.IsOver) return FailReason.GameOver;
            if (s.Active != player) return FailReason.NotYourTurn;
            if (s.ActionsThisTurn >= Rules.ActionLimitPerTurn) return FailReason.ActionLimit;
            var a = FindIn(s.Players[player].Battle, attackerId);
            if (a == null) return FailReason.NotOnBattle;
            if (a.Tapped) return FailReason.AlreadyAttacked;
            if (a.Sick && !a.Has(Keyword.Haste)) return FailReason.SummoningSick;
            if (a.Atk <= 0) return FailReason.CannotAttack;
            return FailReason.None;
        }

        public bool OpponentHasGuard(int player)
        {
            foreach (var u in State.Opponent(player).Battle) if (u.Has(Keyword.Guard)) return true;
            return false;
        }

        public FailReason CheckAttack(int player, int attackerId, Target t)
        {
            var r = CheckAttacker(player, attackerId);
            if (r != FailReason.None) return r;
            var opp = State.Opponent(player);
            bool guard = OpponentHasGuard(player);
            if (t.Kind == TargetKind.Player)
            {
                if (t.Player != opp.Index) return FailReason.InvalidTarget;
                return guard ? FailReason.MustAttackGuard : FailReason.None;
            }
            if (t.Kind == TargetKind.Unit)
            {
                var d = FindIn(opp.Battle, t.UnitId);
                if (d == null) return FailReason.InvalidTarget;
                if (guard && !d.Has(Keyword.Guard)) return FailReason.MustAttackGuard;
                return FailReason.None;
            }
            return FailReason.InvalidTarget;
        }

        public List<Target> GetAttackTargets(int player, int attackerId)
        {
            var list = new List<Target>();
            if (CheckAttacker(player, attackerId) != FailReason.None) return list;
            var opp = State.Opponent(player);
            bool guard = OpponentHasGuard(player);
            foreach (var u in opp.Battle) if (!guard || u.Has(Keyword.Guard)) list.Add(Target.ToUnit(u.Id, u.Owner));
            if (!guard) list.Add(Target.ToPlayer(opp.Index));
            return list;
        }

        /// <summary>合法手の列挙（AI とテストで使用）。EndTurn は常に含む。</summary>
        public List<GameAction> GetLegalActions(int player)
        {
            var list = new List<GameAction>();
            var s = State;
            if (s.IsOver || s.Active != player) return list;
            var p = s.Players[player];
            foreach (var c in p.Hand)
            {
                if (CheckCharge(player, c.Id) == FailReason.None) list.Add(GameAction.Charge(player, c.Id));
                if (CheckPlay(player, c.Id) == FailReason.None)
                {
                    var te = c.Def.PlayTargetEffect;
                    if (te == null) list.Add(GameAction.Play(player, c.Id, Target.None));
                    else
                    {
                        var ts = GetValidTargets(player, c.Id);
                        foreach (var t in ts) list.Add(GameAction.Play(player, c.Id, t));
                        if (c.Def.Type == CardType.Unit) list.Add(GameAction.Play(player, c.Id, Target.None)); // 登場時の不発
                    }
                }
            }
            foreach (var u in p.Battle)
                foreach (var t in GetAttackTargets(player, u.Id)) list.Add(GameAction.Attack(player, u.Id, t));
            list.Add(GameAction.EndTurn(player));
            return list;
        }

        // ------------------------------------------------------------------ Apply

        public ActionResult Apply(GameAction a)
        {
            var res = new ActionResult();
            ev = res.Events;
            var s = State;
            if (s.IsOver) { res.Reason = FailReason.GameOver; return res; }
            if (a.Type == ActionType.Concede)
            {
                if (a.Player < 0 || a.Player > 1) { res.Reason = FailReason.InvalidTarget; return res; }
                Emit(new GameEvent { Type = EventType.TurnEnded, Player = a.Player, Message = PlayerNames[a.Player] + "は降参した" });
                EndGame(1 - a.Player, GameOverReason.Concede);
                res.Ok = true;
                return res;
            }
            if (a.Player != s.Active) { res.Reason = FailReason.NotYourTurn; return res; }

            FailReason r;
            switch (a.Type)
            {
                case ActionType.Charge:
                    r = CheckCharge(a.Player, a.CardId);
                    if (r != FailReason.None) { res.Reason = r; return res; }
                    s.ActionsThisTurn++;
                    DoCharge(a.Player, a.CardId);
                    break;
                case ActionType.Play:
                    r = CheckPlay(a.Player, a.CardId);
                    if (r == FailReason.None) r = CheckPlayTarget(a.Player, a.CardId, a.Target);
                    if (r != FailReason.None) { res.Reason = r; return res; }
                    s.ActionsThisTurn++;
                    DoPlay(a.Player, a.CardId, a.Target);
                    break;
                case ActionType.Attack:
                    r = CheckAttack(a.Player, a.CardId, a.Target);
                    if (r != FailReason.None) { res.Reason = r; return res; }
                    s.ActionsThisTurn++;
                    DoAttack(a.Player, a.CardId, a.Target);
                    break;
                case ActionType.EndTurn:
                    DoEndTurn();
                    break;
                case ActionType.Concede:
                    Emit(new GameEvent { Type = EventType.TurnEnded, Player = a.Player, Message = PlayerNames[a.Player] + "は降参した" });
                    EndGame(1 - a.Player, GameOverReason.Concede);
                    break;
            }
            res.Ok = true;
            return res;
        }

        FailReason CheckPlayTarget(int player, int cardId, Target t)
        {
            var c = State.Find(cardId);
            var te = c.Def.PlayTargetEffect;
            if (te == null) return t.IsNone ? FailReason.None : FailReason.InvalidTarget;
            if (t.IsNone) return c.Def.Type == CardType.Unit ? FailReason.None : FailReason.NoValidTarget;
            return IsValidPlayTarget(player, cardId, t) ? FailReason.None : FailReason.InvalidTarget;
        }

        // ------------------------------------------------------------------ 実行

        void DoCharge(int player, int cardId)
        {
            var p = State.Players[player];
            var c = FindIn(p.Hand, cardId);
            p.Hand.Remove(c);
            c.Zone = Zone.Energy; c.Tapped = false;
            p.Energy.Add(c);
            p.ChargesUsed++;
            Emit(new GameEvent { Type = EventType.Charged, Player = player, CardId = c.Id, DefId = c.Def.Id, Message = PlayerNames[player] + "：" + c.Def.Name + "をチャージ（" + Rules.ColorName(c.Def.Color) + "エネルギー）" });
            Emit(new GameEvent { Type = EventType.ChargeAllowanceChanged, Player = player, Value = p.ChargeAllowance, Value2 = p.ChargesUsed });
        }

        void DoPlay(int player, int cardId, Target t)
        {
            var p = State.Players[player];
            var c = FindIn(p.Hand, cardId);
            var pay = EnergyPayment.Choose(p, c.Def, c.Id);
            if (pay == null) throw new InvalidOperationException("payment failed after check");
            p.Hand.Remove(c);
            c.Zone = Zone.Resolving;
            string tname = TargetName(t);
            Emit(new GameEvent { Type = EventType.CardPlayed, Player = player, CardId = c.Id, DefId = c.Def.Id, Target = t, Amount = c.Def.Cost,
                Message = PlayerNames[player] + "：" + c.Def.Name + "を使用" + (tname != null ? "（対象: " + tname + "）" : "") });
            foreach (var e in pay)
            {
                e.Tapped = true;
                Emit(new GameEvent { Type = EventType.EnergyTapped, Player = player, CardId = e.Id, DefId = e.Def.Id });
            }

            chainCount = 0;
            if (c.Def.Type == CardType.Unit)
            {
                c.Zone = Zone.Battle;
                c.ResetBattleState();
                c.Sick = true;
                c.EnterOrder = ++State.EnterCounter;
                p.Battle.Add(c);
                Emit(new GameEvent { Type = EventType.UnitEntered, Player = player, CardId = c.Id, DefId = c.Def.Id, Value = c.Atk, Value2 = c.Health, Extra = c.MaxHp, Amount = c.Has(Keyword.Haste) ? 1 : 0 });
                foreach (var e in c.Def.Effects)
                {
                    if (State.IsOver) break;
                    if (e.Trigger != Trigger.OnEnter) continue;
                    ResolveEffect(player, c.Id, c.Def, e, t);
                    StateCheck();
                }
            }
            else
            {
                foreach (var e in c.Def.Effects)
                {
                    if (State.IsOver) break;
                    if (e.Trigger != Trigger.OnPlay) continue;
                    ResolveEffect(player, c.Id, c.Def, e, t);
                    StateCheck();
                }
                c.Zone = Zone.Graveyard;
                p.Graveyard.Add(c);
                Emit(new GameEvent { Type = EventType.SpellResolved, Player = player, CardId = c.Id, DefId = c.Def.Id });
            }
            ProcessTriggers();
        }

        void DoAttack(int player, int attackerId, Target t)
        {
            var me = State.Players[player];
            var opp = State.Opponent(player);
            var a = FindIn(me.Battle, attackerId);
            a.Tapped = true;
            Emit(new GameEvent { Type = EventType.Attack, Player = player, SourceId = a.Id, DefId = a.Def.Id, Target = t,
                Message = PlayerNames[player] + "：" + a.Def.Name + "で" + TargetName(t) + "を攻撃" });

            int atk = a.Atk;
            chainCount = 0;
            if (t.Kind == TargetKind.Player)
            {
                DamagePlayer(opp.Index, atk, player);
                if (a.Has(Keyword.Lifesteal) && atk > 0) HealPlayer(player, atk);
            }
            else
            {
                var d = FindIn(opp.Battle, t.UnitId);
                int healthBefore = d.Health;
                int datk = d.Atk;
                DamageUnit(d, atk);
                DamageUnit(a, datk);
                if (a.Has(Keyword.Pierce))
                {
                    // v0.8 堅牢: 超過分は軽減した後の値で計算する（吸収は atk のまま）
                    int dealt = d.Has(Keyword.Sturdy) ? Math.Max(0, atk - 1) : atk;
                    int excess = dealt - healthBefore;
                    if (excess > 0) DamagePlayer(opp.Index, excess, player);
                }
                if (a.Has(Keyword.Lifesteal) && atk > 0) HealPlayer(player, atk);
                if (d.Has(Keyword.Lifesteal) && datk > 0) HealPlayer(opp.Index, datk);
            }
            StateCheck();
            ProcessTriggers();
        }

        void DoEndTurn()
        {
            int p = State.Active;
            Emit(new GameEvent { Type = EventType.TurnEnded, Player = p });
            State.Active = 1 - p;
            BeginTurn();
        }

        void BeginTurn()
        {
            var s = State;
            s.TurnNumber++;
            s.ActionsThisTurn = 0;
            if (s.TurnNumber > Rules.TurnLimit)
            {
                EndGame(-1, GameOverReason.TurnLimit);
                return;
            }
            var p = s.ActivePlayer;
            p.ChargesUsed = 0;
            p.ChargeAllowance = 1;
            Emit(new GameEvent { Type = EventType.ChargeAllowanceChanged, Player = p.Index, Value = 1, Value2 = 0 });
            foreach (var e in p.Energy) e.Tapped = false;
            foreach (var u in p.Battle) { u.Tapped = false; u.Sick = false; }
            Emit(new GameEvent { Type = EventType.TurnStarted, Player = p.Index, Value = s.TurnNumber, Value2 = s.PlayerTurnOf(p.Index),
                Message = "―― " + PlayerNames[p.Index] + "のターン（" + s.PlayerTurnOf(p.Index) + "ターン目）――" });
            Emit(new GameEvent { Type = EventType.Untapped, Player = p.Index });

            int draws = 1;
            if (s.TurnNumber == 1) draws = 0;                       // 先攻 1 ターン目
            else if (s.TurnNumber == 2) draws = Rules.SecondPlayerFirstDraw; // 後攻 1 ターン目
            for (int i = 0; i < draws; i++)
            {
                if (p.Deck.Count == 0)
                {
                    EndGame(1 - p.Index, GameOverReason.DeckOut);
                    return;
                }
                DrawCard(p.Index, true);
            }
        }

        // ------------------------------------------------------------------ 効果

        void ResolveEffect(int owner, int sourceId, CardDefinition srcDef, EffectSpec e, Target chosen)
        {
            var me = State.Players[owner];
            var opp = State.Opponent(owner);

            if (e.IsTargeted)
            {
                if (chosen.IsNone || !TargetStillValid(owner, sourceId, e, chosen))
                {
                    Emit(new GameEvent { Type = EventType.EffectFizzled, Player = owner, SourceId = sourceId, Message = (srcDef != null ? srcDef.Name : "") + "の効果は不発" });
                    return;
                }
            }

            switch (e.Kind)
            {
                case EffectKind.Damage:
                    if (e.IsTargeted)
                    {
                        if (chosen.Kind == TargetKind.Player) DamagePlayer(chosen.Player, e.Amount, owner);
                        else DamageUnit(State.FindOnBattle(chosen.UnitId), e.Amount);
                    }
                    else if (e.Target == TargetRule.EnemyPlayer) DamagePlayer(opp.Index, e.Amount, owner);
                    else
                    {
                        foreach (var u in UnitsFor(owner, e.Target)) DamageUnit(u, e.Amount);
                    }
                    break;
                case EffectKind.Heal:
                    HealPlayer(owner, e.Amount);
                    break;
                case EffectKind.Draw:
                    for (int i = 0; i < e.Amount; i++)
                    {
                        if (me.Deck.Count == 0) break; // 効果ドローは山札切れでも敗北しない
                        DrawCard(owner, true);
                    }
                    break;
                case EffectKind.Boost:
                    for (int i = 0; i < e.Amount; i++)
                    {
                        if (me.Deck.Count == 0) break;
                        var c = me.Deck[0];
                        me.Deck.RemoveAt(0);
                        c.Zone = Zone.Energy; c.Tapped = true;
                        me.Energy.Add(c);
                        Emit(new GameEvent { Type = EventType.Boosted, Player = owner, CardId = c.Id, DefId = c.Def.Id, Message = PlayerNames[owner] + "：エネルギーブースト（" + c.Def.Name + "）" });
                    }
                    break;
                case EffectKind.DestroyAtkLE:
                    {
                        var u = State.FindOnBattle(chosen.UnitId);
                        u.PendingDestroy = true;
                    }
                    break;
                case EffectKind.Bounce:
                    Bounce(State.FindOnBattle(chosen.UnitId));
                    break;
                case EffectKind.Buff:
                    if (e.IsTargeted) BuffUnit(State.FindOnBattle(chosen.UnitId), e.Amount, e.Amount2);
                    else foreach (var u in UnitsFor(owner, e.Target)) BuffUnit(u, e.Amount, e.Amount2);
                    break;
                case EffectKind.ExtraCharge:
                    {
                        int before = me.ChargeAllowance;
                        me.ChargeAllowance = Math.Min(Rules.MaxChargesPerTurn, me.ChargeAllowance + e.Amount);
                        if (me.ChargeAllowance == before)
                            Emit(new GameEvent { Type = EventType.EffectFizzled, Player = owner, SourceId = sourceId, Message = "これ以上チャージ回数は増えない（1ターン最大" + Rules.MaxChargesPerTurn + "回）" });
                        else
                            Emit(new GameEvent { Type = EventType.ChargeAllowanceChanged, Player = owner, Value = me.ChargeAllowance, Value2 = me.ChargesUsed,
                                Message = PlayerNames[owner] + "：このターン、もう1回チャージできる" });
                    }
                    break;
                case EffectKind.UntapEnergy:
                    {
                        var list = EnergyPayment.ChooseUntap(me, e.Amount);
                        foreach (var en in list)
                        {
                            en.Tapped = false;
                            Emit(new GameEvent { Type = EventType.EnergyUntapped, Player = owner, CardId = en.Id, DefId = en.Def.Id });
                        }
                        Emit(new GameEvent { Type = EventType.TriggerResolved, Player = owner, SourceId = sourceId, Message = PlayerNames[owner] + "：エネルギーを" + list.Count + "枚アンタップ" });
                    }
                    break;
                case EffectKind.Drain:
                    // v0.8 吸命: 相手プレイヤーに X ダメージ → 自分が X 回復 → 状態チェック（DoPlay が効果ごとに行う）
                    DamagePlayer(opp.Index, e.Amount, owner);
                    HealPlayer(owner, e.Amount);
                    break;
                case EffectKind.Discard:
                    // v0.8 手札破壊: 相手の手札をランダムに X 枚捨てさせる（乱数は GameState.RngState）
                    for (int i = 0; i < e.Amount; i++)
                    {
                        if (opp.Hand.Count == 0)
                        {
                            // 1 枚も捨てられなかったときだけ「不発」。X=2 で 1 枚捨てた後に尽きたときは「これ以上捨てる手札がない」
                            Emit(new GameEvent { Type = EventType.EffectFizzled, Player = owner, SourceId = sourceId,
                                Message = i == 0 ? PlayerNames[opp.Index] + "の手札がないため不発"
                                                 : PlayerNames[opp.Index] + "にはこれ以上捨てる手札がない（" + i + "枚捨てた）" });
                            break;
                        }
                        int idx = State.NextRandom(opp.Hand.Count);
                        var dc = opp.Hand[idx];
                        opp.Hand.RemoveAt(idx);
                        dc.Zone = Zone.Graveyard;
                        opp.Graveyard.Add(dc);
                        Emit(new GameEvent { Type = EventType.CardDiscarded, Player = opp.Index, CardId = dc.Id, DefId = dc.Def.Id, SourceId = sourceId,
                            Message = PlayerNames[opp.Index] + "：" + dc.Def.Name + "を捨てさせられた" });
                    }
                    break;
                case EffectKind.Summon:
                    {
                        var tok = CardDatabase.Get(e.TokenId);
                        for (int i = 0; i < e.Amount; i++)
                        {
                            if (me.Battle.Count >= Rules.BoardLimit) break;
                            var c = new CardInstance { Id = State.NextInstanceId++, Def = tok, Owner = owner, Zone = Zone.Battle, Sick = true, EnterOrder = ++State.EnterCounter };
                            me.Battle.Add(c);
                            Emit(new GameEvent { Type = EventType.TokenSummoned, Player = owner, CardId = c.Id, DefId = tok.Id, Value = c.Atk, Value2 = c.Health, Extra = c.MaxHp });
                        }
                    }
                    break;
            }
        }

        bool TargetStillValid(int owner, int sourceId, EffectSpec e, Target t)
        {
            var list = new List<Target>();
            CollectTargets(owner, e, sourceId, list);
            foreach (var v in list) if (v.SameAs(t)) return true;
            return false;
        }

        List<CardInstance> UnitsFor(int owner, TargetRule r)
        {
            var l = new List<CardInstance>();
            var me = State.Players[owner];
            var opp = State.Opponent(owner);
            // 解決の決定性: ターンプレイヤー側 → 相手側、各陣営は場の左から
            if (r == TargetRule.AllUnits)
            {
                var first = State.Players[State.Active];
                var second = State.Opponent(State.Active);
                l.AddRange(first.Battle); l.AddRange(second.Battle);
            }
            else if (r == TargetRule.AllEnemyUnits) l.AddRange(opp.Battle);
            else if (r == TargetRule.AllFriendlyUnits) l.AddRange(me.Battle);
            return l;
        }

        void DamageUnit(CardInstance u, int amount)
        {
            if (u == null || amount <= 0) return;
            if (u.Has(Keyword.Sturdy))
            {
                // v0.8 堅牢: 受けるダメージを毎回 1 減らす（0 未満にはしない）。0 になっても DamageReduced は出す
                Emit(new GameEvent { Type = EventType.DamageReduced, Player = u.Owner, CardId = u.Id, DefId = u.Def.Id, Amount = 1, Value = u.Health, Extra = u.MaxHp,
                    Message = u.Def.Name + "は堅牢でダメージを1軽減" });
                amount -= 1;
                if (amount <= 0) return;
            }
            u.Damage += amount;
            Emit(new GameEvent { Type = EventType.UnitDamaged, Player = u.Owner, CardId = u.Id, DefId = u.Def.Id, Amount = amount, Value = u.Health, Extra = u.MaxHp });
        }

        void DamagePlayer(int p, int amount, int source)
        {
            if (amount <= 0) return;
            var ps = State.Players[p];
            ps.Life -= amount;
            if (source >= 0 && source != p) State.Players[source].DamageDealt += amount;
            Emit(new GameEvent { Type = EventType.PlayerDamaged, Player = p, Amount = amount, Value = ps.Life,
                Message = PlayerNames[p] + "に" + amount + "ダメージ（ライフ " + Math.Max(0, ps.Life) + "）" });
        }

        void HealPlayer(int p, int amount)
        {
            var ps = State.Players[p];
            int before = ps.Life;
            ps.Life = Math.Min(Rules.MaxLife, ps.Life + amount);
            int healed = ps.Life - before;
            Emit(new GameEvent { Type = EventType.PlayerHealed, Player = p, Amount = healed, Value = ps.Life,
                Message = PlayerNames[p] + "のライフが" + healed + "回復（ライフ " + ps.Life + "）" });
        }

        void BuffUnit(CardInstance u, int atk, int hp)
        {
            if (u == null) return;
            u.AtkBuff += atk; u.HpBuff += hp;
            Emit(new GameEvent { Type = EventType.UnitBuffed, Player = u.Owner, CardId = u.Id, DefId = u.Def.Id, Amount = atk, Value = u.Atk, Value2 = u.Health, Extra = u.MaxHp });
        }

        void Bounce(CardInstance u)
        {
            if (u == null) return;
            var owner = State.Players[u.Owner];
            owner.Battle.Remove(u);
            u.ResetBattleState();
            if (u.Def.IsToken)
            {
                u.Zone = Zone.Removed;
                Emit(new GameEvent { Type = EventType.UnitBounced, Player = u.Owner, CardId = u.Id, DefId = u.Def.Id, Value = 0, Message = u.Def.Name + "は手札に戻り消滅した" });
                return;
            }
            if (owner.Hand.Count >= Rules.HandLimit)
            {
                u.Zone = Zone.Graveyard;
                owner.Graveyard.Add(u);
                Emit(new GameEvent { Type = EventType.UnitBounced, Player = u.Owner, CardId = u.Id, DefId = u.Def.Id, Value = 2, Message = u.Def.Name + "は手札があふれて墓地へ" });
                return;
            }
            u.Zone = Zone.Hand;
            owner.Hand.Add(u);
            Emit(new GameEvent { Type = EventType.UnitBounced, Player = u.Owner, CardId = u.Id, DefId = u.Def.Id, Value = 1, Message = u.Def.Name + "は手札に戻った" });
        }

        void DrawCard(int player, bool emitLog)
        {
            var p = State.Players[player];
            if (p.Deck.Count == 0) return;
            var c = p.Deck[0];
            p.Deck.RemoveAt(0);
            if (p.Hand.Count >= Rules.HandLimit)
            {
                c.Zone = Zone.Graveyard;
                p.Graveyard.Add(c);
                Emit(new GameEvent { Type = EventType.HandOverflow, Player = player, CardId = c.Id, DefId = c.Def.Id, Message = PlayerNames[player] + "：手札があふれた（" + c.Def.Name + "は墓地へ）" });
                return;
            }
            c.Zone = Zone.Hand;
            p.Hand.Add(c);
            Emit(new GameEvent { Type = EventType.CardDrawn, Player = player, CardId = c.Id, DefId = c.Def.Id });
        }

        // ------------------------------------------------------------------ 状態チェック

        /// <summary>破壊 → ライフ判定 → 破壊時効果をキューへ（仕様 §10）。</summary>
        void StateCheck()
        {
            if (State.IsOver) return;
            var dead = new List<CardInstance>();
            int first = State.Active;
            foreach (int pi in new[] { first, 1 - first })
            {
                var list = new List<CardInstance>();
                foreach (var u in State.Players[pi].Battle) if (u.Health <= 0 || u.PendingDestroy) list.Add(u);
                list.Sort((x, y) => x.EnterOrder.CompareTo(y.EnterOrder));
                dead.AddRange(list);
            }
            foreach (var u in dead)
            {
                var owner = State.Players[u.Owner];
                owner.Battle.Remove(u);
                u.PendingDestroy = false;
                if (u.Def.IsToken) u.Zone = Zone.Removed;
                else { u.Zone = Zone.Graveyard; owner.Graveyard.Add(u); }
                Emit(new GameEvent { Type = EventType.UnitDestroyed, Player = u.Owner, CardId = u.Id, DefId = u.Def.Id, Message = u.Def.Name + "は破壊された" });
            }

            // ライフ判定
            bool dead0 = State.Players[0].Life <= 0, dead1 = State.Players[1].Life <= 0;
            if (dead0 && dead1) { EndGame(-1, GameOverReason.Draw); return; }
            if (dead0) { EndGame(1, GameOverReason.LifeZero); return; }
            if (dead1) { EndGame(0, GameOverReason.LifeZero); return; }

            foreach (var u in dead)
            {
                foreach (var e in u.Def.Effects)
                    if (e.Trigger == Trigger.OnDestroy)
                    {
                        triggerQueue.Enqueue(new PendingTrigger { Owner = u.Owner, SourceId = u.Id, Def = u.Def });
                        break;
                    }
            }
        }

        void ProcessTriggers()
        {
            while (triggerQueue.Count > 0)
            {
                if (State.IsOver) { triggerQueue.Clear(); return; }
                var t = triggerQueue.Dequeue();
                if (++chainCount > Rules.TriggerChainLimit) throw new InvalidOperationException("Trigger chain limit exceeded");
                Emit(new GameEvent { Type = EventType.TriggerResolved, Player = t.Owner, SourceId = t.SourceId, DefId = t.Def.Id, Message = t.Def.Name + "の破壊時効果" });
                foreach (var e in t.Def.Effects)
                {
                    if (e.Trigger != Trigger.OnDestroy) continue;
                    if (State.IsOver) break;
                    ResolveEffect(t.Owner, t.SourceId, t.Def, e, Target.None);
                    StateCheck();
                }
            }
        }

        void EndGame(int winner, GameOverReason reason)
        {
            if (State.IsOver) return;
            State.IsOver = true;
            State.Winner = winner;
            State.OverReason = reason;
            triggerQueue.Clear();
            string msg = winner < 0 ? "引き分け" : PlayerNames[winner] + "の勝利";
            Emit(new GameEvent { Type = EventType.GameOver, Player = winner, Value = (int)reason, Message = "ゲーム終了：" + msg + "（" + ReasonText(reason) + "）" });
        }

        public static string ReasonText(GameOverReason r)
        {
            switch (r)
            {
                case GameOverReason.LifeZero: return "ライフが0になった";
                case GameOverReason.DeckOut: return "山札切れ";
                case GameOverReason.Draw: return "同時にライフが0";
                case GameOverReason.TurnLimit: return "ターン上限";
                case GameOverReason.Concede: return "降参";
                default: return "";
            }
        }

        // ------------------------------------------------------------------ util

        void Emit(GameEvent e)
        {
            // 決着後はイベントを発行しない（GameOver が最後のイベント）
            if (State != null && State.IsOver && e.Type != EventType.GameOver) return;
            ev.Add(e);
        }

        List<GameEvent> Flush() { var l = ev; ev = new List<GameEvent>(); return l; }

        static CardInstance FindIn(List<CardInstance> l, int id)
        {
            foreach (var c in l) if (c.Id == id) return c;
            return null;
        }

        public string TargetName(Target t)
        {
            if (t.Kind == TargetKind.Player) return PlayerNames[t.Player];
            if (t.Kind == TargetKind.Unit) { var u = State.Find(t.UnitId); return u != null ? u.Def.Name : "?"; }
            return null;
        }
    }
}
