using System;
using System.Collections.Generic;

namespace MiraesChronicle.Core
{
    public sealed class ActionResult
    {
        public bool Ok;
        public FailReason Reason;
        public List<GameEvent> Events = new List<GameEvent>();
    }

    /// <summary>
    /// ルールエンジン（ミラエス・クロニクル v2 基盤）。状態は即時に更新し、View 用に GameEvent を返す。
    /// 操作口は Apply(GameAction) だけ。合法性判定は Check* / GetLegalActions で UI と AI が共有する。
    /// 残響・属性反応・境界融合を含む。選択待ち（残響消去・交錯・誘発順序・手札破壊の選択）は
    /// GameState.Pending で表し、対応する Choose* 行動で解決するまで他の行動を受け付けない。
    /// </summary>
    public sealed class GameEngine
    {
        public GameState State { get; private set; }
        public string[] PlayerNames = { "プレイヤー1", "プレイヤー2" };

        List<GameEvent> ev = new List<GameEvent>();
        int chainCount;
        bool lastDiscardSucceeded;
        int lastDamageDealtTotal;

        /// <summary>解決待ちの作業 1 件（カード効果の続き・誘発効果）。</summary>
        sealed class WorkItem
        {
            public int Owner;
            public int SourceId;
            public CardDefinition Def;
            public int EffectIndex;          // 次に解決する効果の添字
            public Trigger TriggerKind;      // 解決する効果のトリガー種別
            public Target Target;
            public Target Target2;
            public List<Target> Targets;
            public int PaidAmount;           // 実支払い（2 個生成判定用）
            public GameAction Action;        // 選択情報（消費・捨てるカード等）
            public bool IsTrigger;
        }

        readonly List<WorkItem> workQueue = new List<WorkItem>();

        public GameEngine() { }

        GameEngine(GameState s, string[] names) { State = s; PlayerNames = (string[])names.Clone(); }

        /// <summary>AI の先読み用の深いコピー（誘発キュー・選択待ち・カウンタを含む）。</summary>
        public GameEngine CloneEngine() { return new GameEngine(State.Clone(), PlayerNames); }

        /// <summary>CPU 用の複製（相手の手札の中身と山札の順序を伏せる）。</summary>
        public GameEngine CloneForPlayer(int player) { return new GameEngine(State.CloneForPlayer(player), PlayerNames); }

        /// <summary>テスト用: 任意の状態を注入する。</summary>
        public static GameEngine FromState(GameState s) { return new GameEngine(s, new[] { "プレイヤー1", "プレイヤー2" }); }

        /// <summary>プレイヤー視点の状態（隠匿情報を伏せた複製）。表示層と CPU はこれを使う。</summary>
        public GameState GetPlayerView(int player) { return State.CloneForPlayer(player); }

        /// <summary>リプレイ用ログ（シードと適用した行動の記録）。</summary>
        public string ExportReplay()
        {
            return string.Join("\n", State.ActionLog.ToArray());
        }

        // ------------------------------------------------------------------ 開始

        public List<GameEvent> StartGame(int seed, IList<string> deck0, IList<string> deck1, int firstPlayer = -1)
        {
            return StartGame(seed, deck0, deck1, firstPlayer, null);
        }

        public List<GameEvent> StartGame(int seed, IList<string> deck0, IList<string> deck1, int firstPlayer, GameConfig config)
        {
            var rng = new GameRng(seed);
            State = new GameState { Seed = seed };
            if (config != null) State.Config = config.Clone();
            for (int i = 0; i < 2; i++) State.Players[i] = new PlayerState { Index = i };
            BuildDeck(State.Players[0], deck0, rng);
            BuildDeck(State.Players[1], deck1, rng);
            State.FirstPlayer = firstPlayer >= 0 ? firstPlayer : rng.Next(2);
            State.RngState = GameState.InitialRngState(seed);
            ev = new List<GameEvent>();
            State.ActionLog.Add("START seed=" + seed + " first=" + State.FirstPlayer
                + " deck0=" + string.Join(",", ToArray(deck0)) + " deck1=" + string.Join(",", ToArray(deck1)));
            Emit(new GameEvent { Type = EventType.GameStarted, Player = State.FirstPlayer, Value = seed, Message = "対戦開始（seed " + seed + "）。先攻: " + PlayerNames[State.FirstPlayer] });
            for (int i = 0; i < 2; i++)
                for (int k = 0; k < Rules.StartingHand; k++) DrawCard(i, false);
            State.Active = State.FirstPlayer;
            State.TurnNumber = 0;
            if (State.Config.MulliganEnabled)
            {
                State.InMulligan = true;
            }
            else
            {
                State.Players[0].MulliganDone = true;
                State.Players[1].MulliganDone = true;
                BeginTurn();
            }
            return Flush();
        }

        static string[] ToArray(IList<string> l)
        {
            var a = new string[l.Count];
            for (int i = 0; i < l.Count; i++) a[i] = l[i];
            return a;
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

        void DoMulligan(int player, int[] ids)
        {
            var p = State.Players[player];
            int returned = 0;
            if (ids != null)
            {
                foreach (var id in ids)
                {
                    var c = FindIn(p.Hand, id);
                    if (c == null) continue;
                    p.Hand.Remove(c);
                    c.Zone = Zone.Deck;
                    p.Deck.Add(c);
                    returned++;
                    Emit(new GameEvent { Type = EventType.CardToDeckBottom, Player = player, CardId = c.Id, DefId = c.Def.Id, Message = PlayerNames[player] + "：マリガンで" + c.Def.Name + "を山札に戻した" });
                }
            }
            // 戻したカードはシャッフルして山札に戻す（決定的乱数）
            for (int i = p.Deck.Count - 1; i > 0; i--)
            {
                int j = State.NextRandom(i + 1);
                var tmp = p.Deck[i]; p.Deck[i] = p.Deck[j]; p.Deck[j] = tmp;
            }
            for (int i = 0; i < returned; i++) DrawCard(player, false);
            p.MulliganDone = true;
            Emit(new GameEvent { Type = EventType.MulliganDone, Player = player, Amount = returned, Message = PlayerNames[player] + "：マリガン（" + returned + "枚引き直し）" });
            if (State.Players[0].MulliganDone && State.Players[1].MulliganDone)
            {
                State.InMulligan = false;
                BeginTurn();
            }
        }

        // ------------------------------------------------------------------ 判定 API

        /// <summary>
        /// MC-20261215-05: マリガンで山札に戻せるカード（候補）。マリガン中で未完了のプレイヤーなら手札全部、それ以外は空。
        /// 戻す組は、この候補から任意の枚数（0 枚を含む）を重複なく選んだものなら合法（CheckMulligan）。
        /// 組の列挙ではなく候補カードの列挙にしたのは、組の数が手札枚数の 2 の累乗で増え、また「候補の任意の部分集合が合法」という
        /// 規則をそのまま表せるため。合否の最終判定は従来どおり Apply が行う（Apply の挙動は変えていない）。
        /// </summary>
        public List<int> GetMulliganCandidates(int player)
        {
            var list = new List<int>();
            var s = State;
            if (s.IsOver || !s.InMulligan || player < 0 || player > 1 || s.Players[player].MulliganDone) return list;
            foreach (var c in s.Players[player].Hand) list.Add(c.Id);
            return list;
        }

        /// <summary>MC-20261215-05: マリガンの組が候補（GetMulliganCandidates）の範囲内か。引き直しは 1 回だけ（完了後は MulliganPhase）。</summary>
        public FailReason CheckMulligan(int player, IList<int> ids)
        {
            var s = State;
            if (s.IsOver) return FailReason.GameOver;
            if (!s.InMulligan || player < 0 || player > 1 || s.Players[player].MulliganDone) return FailReason.MulliganPhase;
            var cand = GetMulliganCandidates(player);
            var seen = new HashSet<int>();
            if (ids != null)
                foreach (var id in ids)
                    if (!cand.Contains(id) || !seen.Add(id)) return FailReason.InvalidTarget;
            return FailReason.None;
        }

        bool ChoicePendingFor(int player)
        {
            return State.Pending.Kind != PendingChoiceKind.None;
        }

        public FailReason CheckCharge(int player, int cardId)
        {
            var s = State;
            if (s.IsOver) return FailReason.GameOver;
            if (s.InMulligan) return FailReason.MulliganPhase;
            if (ChoicePendingFor(player)) return FailReason.PendingChoice;
            if (s.Active != player) return FailReason.NotYourTurn;
            if (s.ActionsThisTurn >= Rules.ActionLimitPerTurn) return FailReason.ActionLimit;
            var p = s.Players[player];
            if (FindIn(p.Hand, cardId) == null) return FailReason.NotInHand;
            if (p.ChargesUsed >= p.ChargeAllowance) return FailReason.AlreadyCharged;
            return FailReason.None;
        }

        /// <summary>カード使用時のコスト軽減量（接触の -1 とカード固有の軽減）。接触枠は消費しない判定用。</summary>
        public int CostReductionFor(int player, CardInstance c)
        {
            var p = State.Players[player];
            int red = c.CostReductionThisTurn;
            if (State.Stage >= FusionStage.Contact && c.Def.IsMultiFaction && !p.ContactDiscountUsed) red += 1;
            return red;
        }

        public int EffectiveCostFor(int player, CardInstance c)
        {
            return EnergyPayment.EffectiveCost(State.Players[player], c.Def, CostReductionFor(player, c));
        }

        /// <summary>カードを使えるか（対象は問わない。対象必須の効果は有効対象の有無を見る）。</summary>
        public FailReason CheckPlay(int player, int cardId) { int s; return CheckPlay(player, cardId, out s); }

        public FailReason CheckPlay(int player, int cardId, out int shortage)
        {
            shortage = 0;
            var s = State;
            if (s.IsOver) return FailReason.GameOver;
            if (s.InMulligan) return FailReason.MulliganPhase;
            if (ChoicePendingFor(player)) return FailReason.PendingChoice;
            if (s.Active != player) return FailReason.NotYourTurn;
            if (s.ActionsThisTurn >= Rules.ActionLimitPerTurn) return FailReason.ActionLimit;
            var p = s.Players[player];
            var c = FindIn(p.Hand, cardId);
            if (c == null) return FailReason.NotInHand;
            var r = EnergyPayment.Check(p, c.Def, CostReductionFor(player, c), out shortage);
            if (r != FailReason.None) return r;
            // 必須の残響消費（消費型カード）
            int needConsume = 0;
            foreach (var e in c.Def.Effects)
                if (e.Trigger != Trigger.OnDestroy && !e.ConsumeOptional) needConsume += e.ResonanceConsume;
            if (p.ResonanceTotal < needConsume) return FailReason.NotEnoughResonance;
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
            CollectTargets(player, e.Target, e.Kind, e.Amount, e.DamagedOnly, sourceId, list);
        }

        void CollectTargets(int player, TargetRule rule, EffectKind kind, int amount, bool damagedOnly, int sourceId, List<Target> list)
        {
            var me = State.Players[player];
            var opp = State.Opponent(player);
            switch (rule)
            {
                case TargetRule.EnemyUnit:
                case TargetRule.EnemyUnitsUpTo:
                    foreach (var u in opp.Battle) AddUnitTarget(kind, amount, damagedOnly, player, u, list);
                    break;
                case TargetRule.FriendlyUnit:
                case TargetRule.FriendlyUnitsUpTo:
                    foreach (var u in me.Battle) AddUnitTarget(kind, amount, damagedOnly, player, u, list);
                    break;
                case TargetRule.AnyUnit:
                case TargetRule.AnyOtherUnit:
                    foreach (var u in me.Battle) if (!(rule == TargetRule.AnyOtherUnit && u.Id == sourceId)) AddUnitTarget(kind, amount, damagedOnly, player, u, list);
                    foreach (var u in opp.Battle) if (!(rule == TargetRule.AnyOtherUnit && u.Id == sourceId)) AddUnitTarget(kind, amount, damagedOnly, player, u, list);
                    break;
                case TargetRule.EnemyUnitOrPlayer:
                    foreach (var u in opp.Battle) AddUnitTarget(kind, amount, damagedOnly, player, u, list);
                    list.Add(Target.ToPlayer(opp.Index));
                    break;
                case TargetRule.GraveyardUnit:
                    foreach (var u in me.Graveyard) if (u.Def.Type == CardType.Unit) list.Add(Target.ToUnit(u.Id, u.Owner));
                    break;
            }
        }

        void AddUnitTarget(EffectKind kind, int amount, bool damagedOnly, int effectOwner, CardInstance u, List<Target> list)
        {
            if (kind == EffectKind.DestroyAtkLE && u.Atk > amount) return;
            if (damagedOnly && u.Damage <= 0) return;
            if (kind == EffectKind.DelayUnit && u.ActionsUsed > 0) return; // 行動済みには宣言できない
            // 相手の効果からは保護・隠匿の対象にならない
            if (u.Owner != effectOwner && (u.HasProtection || u.HasStealth)) return;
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
            if (s.InMulligan) return FailReason.MulliganPhase;
            if (ChoicePendingFor(player)) return FailReason.PendingChoice;
            if (s.Active != player) return FailReason.NotYourTurn;
            if (s.ActionsThisTurn >= Rules.ActionLimitPerTurn) return FailReason.ActionLimit;
            var a = FindIn(s.Players[player].Battle, attackerId);
            if (a == null) return FailReason.NotOnBattle;
            if (a.DelayedUntilTurn == s.TurnNumber) return FailReason.CannotAttack;
            int allowance = a.ExtraActionUsed ? 2 : 1;
            if (a.ActionsUsed >= allowance) return FailReason.AlreadyAttacked;
            if (a.Sick && !a.Has(Keyword.Haste)) return FailReason.SummoningSick;
            if (a.Atk <= 0) return FailReason.CannotAttack;
            return FailReason.None;
        }

        /// <summary>相手に攻撃誘引（隠匿でない）ユニットがいるか。</summary>
        public bool OpponentHasGuard(int player)
        {
            foreach (var u in State.Opponent(player).Battle) if (u.IsAttackLure) return true;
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
                if (d.HasStealth) return FailReason.InvalidTarget;
                if (guard && !d.IsAttackLure) return FailReason.MustAttackGuard;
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
            foreach (var u in opp.Battle)
            {
                if (u.HasStealth) continue;
                if (!guard || u.IsAttackLure) list.Add(Target.ToUnit(u.Id, u.Owner));
            }
            if (!guard) list.Add(Target.ToPlayer(opp.Index));
            return list;
        }

        // ------------------------------------------------------------------ 反応の判定 API

        /// <summary>反応スロットの有効対象一覧（FromSlot は slot0 の選択済み対象で絞る）。</summary>
        public List<Target> GetValidReactionTargets(int player, ReactionDefinition r, int slotIndex, List<Target> slot0Chosen)
        {
            var list = new List<Target>();
            if (r == null || slotIndex < 0 || slotIndex >= r.Slots.Count) return list;
            var slot = r.Slots[slotIndex];
            if (slot.FromSlot >= 0)
            {
                if (slot0Chosen == null) return list;
                foreach (var t in slot0Chosen)
                {
                    var u = State.FindOnBattle(t.UnitId);
                    if (u != null) list.Add(t);
                }
                return list;
            }
            var kind = SlotStepKind(r, slotIndex);
            CollectTargets(player, slot.Rule, kind, 0, slot.DamagedOnly, 0, list);
            return list;
        }

        static EffectKind SlotStepKind(ReactionDefinition r, int slotIndex)
        {
            foreach (var s in r.Steps)
            {
                if (s.Slot != slotIndex) continue;
                switch (s.Kind)
                {
                    case ReactionStepKind.Delay: return EffectKind.DelayUnit;
                    case ReactionStepKind.Damage: return EffectKind.Damage;
                    case ReactionStepKind.ReviveToHand: return EffectKind.ReviveToHand;
                    default: return EffectKind.Buff;
                }
            }
            return EffectKind.Buff;
        }

        bool ReactionMainSatisfiable(int player, ReactionDefinition r)
        {
            if (r.RequiresEnemyUnit && State.Opponent(player).Battle.Count == 0) return false;
            if (r.RequiresHand && State.Players[player].Hand.Count == 0) return false;
            foreach (var slot in r.Slots)
            {
                if (!slot.Main) continue;
                if (GetValidReactionTargets(player, r, r.Slots.IndexOf(slot), null).Count == 0) return false;
            }
            return true;
        }

        bool ReactionIndependentSatisfiable(int player, ReactionDefinition r)
        {
            foreach (var s in r.Steps)
            {
                if (!s.Independent) continue;
                if (s.Kind == ReactionStepKind.RevealHand && State.Opponent(player).Hand.Count > 0) return true;
            }
            return false;
        }

        /// <summary>単独反応を宣言できるか（残響と対象の有無）。</summary>
        public FailReason CheckReact(int player, CardColor a, CardColor b)
        {
            var s = State;
            if (s.IsOver) return FailReason.GameOver;
            if (s.InMulligan) return FailReason.MulliganPhase;
            if (ChoicePendingFor(player)) return FailReason.PendingChoice;
            if (s.Active != player) return FailReason.NotYourTurn;
            if (s.ActionsThisTurn >= Rules.ActionLimitPerTurn) return FailReason.ActionLimit;
            var r = Reactions.Get(a, b);
            if (r == null) return FailReason.ReactionNotDeclarable;
            var p = s.Players[player];
            if (a == b) { if (p.ResonanceOf(a) < 2) return FailReason.NotEnoughResonance; }
            else if (p.ResonanceOf(a) < 1 || p.ResonanceOf(b) < 1) return FailReason.NotEnoughResonance;
            if (!ReactionMainSatisfiable(player, r) && !ReactionIndependentSatisfiable(player, r))
                return FailReason.ReactionNotDeclarable;
            return FailReason.None;
        }

        /// <summary>スロット対象を決定的に自動選択する（合法手列挙と既定値用）。</summary>
        List<Target>[] AutoFillReactionTargets(int player, ReactionDefinition r)
        {
            var result = new List<Target>[r.Slots.Count];
            for (int i = 0; i < r.Slots.Count; i++)
            {
                var valid = GetValidReactionTargets(player, r, i, i > 0 ? result[0] : null);
                var picked = new List<Target>();
                foreach (var t in valid)
                {
                    if (picked.Count >= r.Slots[i].Max) break;
                    bool dup = false;
                    foreach (var q in picked) if (q.SameAs(t)) dup = true;
                    if (!dup) picked.Add(t);
                }
                result[i] = picked;
            }
            return result;
        }

        GameAction MakeReactAction(int player, ReactionDefinition r)
        {
            var a = GameAction.React(player, r.A, r.B);
            var filled = AutoFillReactionTargets(player, r);
            if (filled.Length > 0) a.Targets = filled[0];
            if (filled.Length > 1) a.Targets2 = filled[1];
            // 捨てるカードの既定選択（コスト最小→ID最小）
            var p = State.Players[player];
            CardInstance best = null;
            foreach (var c in p.Hand)
                if (best == null || c.Def.Cost < best.Def.Cost || (c.Def.Cost == best.Def.Cost && c.Id < best.Id)) best = c;
            a.DiscardId = best != null ? best.Id : 0;
            return a;
        }

        /// <summary>合法手の列挙（AI とテストで使用）。EndTurn は常に含む。</summary>
        public List<GameAction> GetLegalActions(int player)
        {
            var list = new List<GameAction>();
            var s = State;
            if (s.IsOver) return list;
            if (s.InMulligan)
            {
                if (!s.Players[player].MulliganDone)
                {
                    list.Add(GameAction.Mulligan(player, new int[0]));
                    foreach (var c in s.Players[player].Hand)
                        list.Add(GameAction.Mulligan(player, new[] { c.Id }));
                }
                return list;
            }
            if (s.Pending.Kind != PendingChoiceKind.None)
            {
                if (s.Pending.Player != player) return list;
                switch (s.Pending.Kind)
                {
                    case PendingChoiceKind.ResonanceErase:
                        foreach (var c in Rules.ColorOrder)
                        {
                            int have = s.Players[player].ResonanceOf(c) + (c == s.Pending.PendingGenColor ? s.Pending.PendingGenAmount : 0);
                            if (have >= s.Pending.EraseCount)
                            {
                                var a = GameAction.EndTurn(player);
                                a.Type = ActionType.ChooseErase;
                                var er = new int[s.Pending.EraseCount];
                                for (int i = 0; i < er.Length; i++) er[i] = (int)c;
                                a.EraseColors = er;
                                list.Add(a);
                            }
                        }
                        // MC-20261215-05: 属性を混ぜた消し方（同じ属性 N 個の組の後ろに足す。先頭の選択肢は従来と同じ）
                        AddMixedEraseChoices(player, list);
                        break;
                    case PendingChoiceKind.Contact:
                        foreach (var f in s.Players[player].ResolvingFactions)
                            list.Add(new GameAction { Player = player, Type = ActionType.ChooseContact, ContactFaction = f });
                        list.Add(new GameAction { Player = player, Type = ActionType.ChooseContact });
                        break;
                    case PendingChoiceKind.Synergy:
                        AddSynergyChoices(player, list);
                        break;
                    case PendingChoiceKind.Draft:
                        foreach (var id in s.Pending.OfferedDefIds)
                        {
                            var a = GameAction.EndTurn(player);
                            a.Type = ActionType.ChooseDraft; a.DraftDefId = id;
                            list.Add(a);
                        }
                        break;
                    case PendingChoiceKind.TriggerOrder:
                        for (int i = 0; i < s.TriggerQueue.Count; i++)
                        {
                            var a = GameAction.EndTurn(player);
                            a.Type = ActionType.ChooseTrigger; a.TriggerIndex = i;
                            list.Add(a);
                        }
                        break;
                    case PendingChoiceKind.DiscardChoice:
                        foreach (var c in s.Players[player].Hand)
                        {
                            var a = GameAction.EndTurn(player);
                            a.Type = ActionType.ChooseDiscard; a.DiscardId = c.Id;
                            list.Add(a);
                        }
                        break;
                }
                return list;
            }
            if (s.Active != player) return list;
            var p = s.Players[player];
            foreach (var c in p.Hand)
            {
                if (CheckCharge(player, c.Id) == FailReason.None)
                {
                    var genColors = GenColorChoices(c.Def);
                    if (genColors.Count == 0)
                    {
                        list.Add(GameAction.Charge(player, c.Id));
                    }
                    else
                    {
                        foreach (var gc in genColors)
                        {
                            var a = GameAction.Charge(player, c.Id);
                            a.ColorChoice = (int)gc;
                            if (p.ResonanceTotal >= Rules.ResonanceCap)
                            {
                                foreach (var ec in Rules.ColorOrder)
                                {
                                    if (p.ResonanceOf(ec) + (ec == gc ? 1 : 0) <= 0) continue;
                                    var a2 = a; a2.EraseColors = new[] { (int)ec };
                                    list.Add(a2);
                                }
                            }
                            else list.Add(a);
                        }
                    }
                }
                if (CheckPlay(player, c.Id) == FailReason.None)
                {
                    var te = c.Def.PlayTargetEffect;
                    var bases = new List<GameAction>();
                    if (te == null) bases.Add(GameAction.Play(player, c.Id, Target.None));
                    else
                    {
                        var ts = GetValidTargets(player, c.Id);
                        foreach (var t in ts) bases.Add(GameAction.Play(player, c.Id, t));
                        if (c.Def.Type == CardType.Unit) bases.Add(GameAction.Play(player, c.Id, Target.None)); // 登場時の不発
                    }
                    bool cardDiscard = HasOwnDiscardChoice(c.Def);
                    foreach (var b in bases)
                    {
                        list.Add(b);
                        if (cardDiscard) AddOwnDiscardVariants(list, b, player, c.Id);
                        // 連動反応の候補
                        foreach (var lc in GenColorChoices(c.Def))
                        {
                            foreach (var other in Rules.NonNeutralColors)
                            {
                                if (p.ResonanceOf(other) < 1) continue;
                                var r = Reactions.Get(lc, other);
                                if (r == null) continue;
                                if (!ReactionMainSatisfiable(player, r) && !ReactionIndependentSatisfiable(player, r)) continue;
                                var la = b;
                                la.LinkedA = (int)lc; la.LinkedB = (int)other; la.ColorChoice = (int)lc;
                                var filled = AutoFillReactionTargets(player, r);
                                la.LinkedTargets = filled.Length > 0 ? filled[0] : new List<Target>();
                                if (filled.Length > 1) la.Targets2 = filled[1];
                                list.Add(la);
                                bool reactDiscard = HasOwnDiscardChoice(r);
                                // MC-20261215-07A: 連動反応とカードの両方に自分が選ぶ捨てる札があれば、2 回分の組（DiscardId・DiscardId2）を足す
                                if (cardDiscard && reactDiscard) AddOwnDiscardPairVariants(list, la, player, c.Id);
                                else if (cardDiscard || reactDiscard) AddOwnDiscardVariants(list, la, player, c.Id);
                            }
                        }
                    }
                }
            }
            foreach (var u in p.Battle)
                foreach (var t in GetAttackTargets(player, u.Id)) list.Add(GameAction.Attack(player, u.Id, t));
            // 単独反応
            foreach (var r in Reactions.All)
            {
                if (CheckReact(player, r.A, r.B) == FailReason.None)
                {
                    var ra = MakeReactAction(player, r);
                    list.Add(ra);
                    if (HasOwnDiscardChoice(r)) AddOwnDiscardVariants(list, ra, player, 0);
                }
            }
            list.Add(GameAction.EndTurn(player));
            return list;
        }

        /// <summary>
        /// MC-20261215-05: 効果生成の消去選択で、2 属性以上を混ぜた消し方を列挙する（属性ごとの上限＝保管数＋生成待ちの分）。
        /// 各組の EraseColors は属性表示順（Rules.ColorOrder）に並べる。組の順も表示順の辞書順（先の属性を多く消す組が先）。
        /// 合否は従来どおり DoChooseErase が判定する（判定は変えていない）。
        /// </summary>
        void AddMixedEraseChoices(int player, List<GameAction> list)
        {
            var s = State;
            int n = s.Pending.EraseCount;
            if (n < 2) return;
            var colors = new List<CardColor>();
            var caps = new List<int>();
            foreach (var c in Rules.ColorOrder)
            {
                int have = s.Players[player].ResonanceOf(c) + (c == s.Pending.PendingGenColor ? s.Pending.PendingGenAmount : 0);
                if (have <= 0) continue;
                colors.Add(c); caps.Add(Math.Min(have, n));
            }
            if (colors.Count < 2) return;
            var counts = new int[colors.Count];
            EnumerateErase(player, 0, n, colors, caps, counts, list);
        }

        void EnumerateErase(int player, int index, int remaining, List<CardColor> colors, List<int> caps, int[] counts, List<GameAction> list)
        {
            if (index == colors.Count)
            {
                if (remaining != 0) return;
                int kinds = 0;
                foreach (var k in counts) if (k > 0) kinds++;
                if (kinds < 2) return; // 同じ属性 N 個の組は列挙済み
                var er = new List<int>();
                for (int i = 0; i < counts.Length; i++) for (int j = 0; j < counts[i]; j++) er.Add((int)colors[i]);
                var a = GameAction.EndTurn(player);
                a.Type = ActionType.ChooseErase;
                a.EraseColors = er.ToArray();
                list.Add(a);
                return;
            }
            for (int k = Math.Min(caps[index], remaining); k >= 0; k--)
            {
                counts[index] = k;
                EnumerateErase(player, index + 1, remaining - k, colors, caps, counts, list);
            }
            counts[index] = 0;
        }

        /// <summary>MC-20261215-05: 使用時に「自分が選ぶ」手札を捨てる／山札の下に置く効果を持つカードか（OnPlay／OnEnter。行動の DiscardId で選ぶ）。</summary>
        public static bool HasOwnDiscardChoice(CardDefinition def)
        {
            if (def == null) return false;
            foreach (var e in def.Effects)
                if ((e.Kind == EffectKind.DiscardSelf || e.Kind == EffectKind.PutHandToDeckBottom) && (e.Trigger == Trigger.OnPlay || e.Trigger == Trigger.OnEnter))
                    return true;
            return false;
        }

        /// <summary>MC-20261215-05: 「自分が選ぶ」手札を捨てる／山札の下に置くステップを持つ反応か。</summary>
        public static bool HasOwnDiscardChoice(ReactionDefinition r)
        {
            if (r == null) return false;
            foreach (var st in r.Steps)
                if (st.Kind == ReactionStepKind.DiscardSelf || st.Kind == ReactionStepKind.PutHandToDeckBottom) return true;
            return false;
        }

        /// <summary>
        /// MC-20261215-05: 自分が選ぶ捨てる札の選択肢（DiscardChosen = true）を、元の行動の直後に足す。
        /// 候補は解決時に手札にあるカード（使用するカード自身は除く）。元の行動（DiscardChosen = false）は従来どおり残す。
        /// </summary>
        void AddOwnDiscardVariants(List<GameAction> list, GameAction a, int player, int excludeId)
        {
            foreach (var c in State.Players[player].Hand)
            {
                if (c.Id == excludeId) continue;
                var v = a;
                v.DiscardId = c.Id;
                v.DiscardChosen = true;
                list.Add(v);
            }
        }

        /// <summary>
        /// MC-20261215-07A: 捨てる札の選択が 2 回ある行動（連動反応とカードの両方に自分が選ぶ捨てる札がある）の選択肢。
        /// 1 回目（DiscardId：先に解決する連動反応）と 2 回目（DiscardId2：カードの効果）の組を、元の行動の直後に足す。
        /// 候補は解決時に手札にあるカード（使用するカード自身を除く）で、2 回目は 1 回目と別の札。
        /// 2 回目の候補が無い（使用するカード以外の手札が 1 枚）ときは 1 回目だけの選択肢を足す（2 回目はエンジンの既定）。
        /// </summary>
        void AddOwnDiscardPairVariants(List<GameAction> list, GameAction a, int player, int excludeId)
        {
            var hand = State.Players[player].Hand;
            int others = 0;
            foreach (var c in hand) if (c.Id != excludeId) others++;
            if (others < 2) { AddOwnDiscardVariants(list, a, player, excludeId); return; }
            foreach (var c1 in hand)
            {
                if (c1.Id == excludeId) continue;
                foreach (var c2 in hand)
                {
                    if (c2.Id == excludeId || c2.Id == c1.Id) continue;
                    var v = a;
                    v.DiscardId = c1.Id;
                    v.DiscardId2 = c2.Id;
                    v.DiscardChosen = true;
                    list.Add(v);
                }
            }
        }

        /// <summary>生成属性として選択できる属性（無以外）。</summary>
        static List<CardColor> GenColorChoices(CardDefinition def)
        {
            var list = new List<CardColor>();
            foreach (var c in def.AllColors)
                if (c != CardColor.Neutral && !list.Contains(c)) list.Add(c);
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
                LogAction(a);
                return res;
            }
            if (s.InMulligan)
            {
                if (a.Type != ActionType.Mulligan || s.Players[a.Player].MulliganDone)
                { res.Reason = FailReason.MulliganPhase; return res; }
                DoMulligan(a.Player, a.MulliganIds);
                res.Ok = true;
                LogAction(a);
                return res;
            }
            if (s.Pending.Kind != PendingChoiceKind.None)
            {
                var pr = ApplyPendingChoice(a);
                res.Reason = pr;
                res.Ok = pr == FailReason.None;
                if (res.Ok) { FinishPlay(); LogAction(a); }
                return res;
            }
            if (a.Player != s.Active) { res.Reason = FailReason.NotYourTurn; return res; }

            FailReason r;
            switch (a.Type)
            {
                case ActionType.Charge:
                    r = CheckCharge(a.Player, a.CardId);
                    if (r == FailReason.None) r = CheckChargeChoice(a);
                    if (r != FailReason.None) { res.Reason = r; return res; }
                    s.ActionsThisTurn++;
                    DoCharge(a);
                    break;
                case ActionType.Play:
                    r = CheckPlay(a.Player, a.CardId);
                    if (r == FailReason.None) r = CheckPlayTarget(a.Player, a.CardId, a.Target);
                    if (r == FailReason.None) r = CheckLinked(a);
                    if (r != FailReason.None) { res.Reason = r; return res; }
                    s.ActionsThisTurn++;
                    var factions = s.Players[a.Player].ResolvingFactions;
                    foreach (var f in s.Find(a.CardId).Def.Factions)
                        if (f != Faction.None && !factions.Contains(f)) factions.Add(f);
                    DoPlay(a);
                    FinishPlay();
                    break;
                case ActionType.Attack:
                    r = CheckAttack(a.Player, a.CardId, a.Target);
                    if (r != FailReason.None) { res.Reason = r; return res; }
                    s.ActionsThisTurn++;
                    DoAttack(a.Player, a.CardId, a.Target);
                    break;
                case ActionType.React:
                    r = CheckReact(a.Player, (CardColor)a.ReactionA, (CardColor)a.ReactionB);
                    if (r != FailReason.None) { res.Reason = r; return res; }
                    s.ActionsThisTurn++;
                    DoReact(a.Player, (CardColor)a.ReactionA, (CardColor)a.ReactionB, a, false, CardColor.Neutral);
                    ProcessWork();
                    break;
                case ActionType.EndTurn:
                    DoEndTurn();
                    break;
                default:
                    res.Reason = FailReason.InvalidTarget;
                    return res;
            }
            res.Ok = true;
            LogAction(a);
            return res;
        }

        // 選択待ちが解けるまでプレイしたカードの勢力を保持する。
        // MC-20261223-08: 条件は「このターンに動かした同じ勢力のカードが 2 枚以上」（使用、またはチャージ。チャージは各勢力 1 枚まで）。
        // 判定は従来どおりカードの使用が解決した時点だけで、使用したカードの勢力について行う（チャージだけでは発動しない）。
        void FinishPlay()
        {
            var s = State;
            var p = s.Players[s.Active];
            if (s.IsOver || s.Pending.Kind != PendingChoiceKind.None) return;
            if (p.ResolvingFactions.Count == 0 && p.SynergyQueue.Count == 0 && p.ContactCandidates.Count == 0) return;
            foreach (var f in p.ResolvingFactions)
            {
                p.Plays.TryGetValue(f, out int count);
                p.Plays[f] = count + 1;
                if (p.MovedCount(f) < 2) p.ContactCandidates.Add(f);
                else if (!p.Synergies.Contains(f)) p.SynergyQueue.Add(f);
            }
            p.ResolvingFactions.Clear();
            while (p.SynergyQueue.Count > 0)
            {
                var f = p.SynergyQueue[0];
                p.SynergyQueue.RemoveAt(0);
                Activate(p, f, false);
                if (s.IsOver || s.Pending.Kind != PendingChoiceKind.None) return; // 選択が済んだら続きから処理する
            }
            var candidates = p.ContactCandidates;
            p.ContactCandidates = new List<Faction>();
            if (s.Stage < FusionStage.Contact || p.ContactSubstituteUsed) { ProcessTriggers(); return; }
            foreach (var f in candidates)
                if (CanActivate(p, f)) p.ResolvingFactions.Add(f);
            if (p.ResolvingFactions.Count == 0) { ProcessTriggers(); return; }
            s.Pending = new PendingChoice { Player = p.Index, Kind = PendingChoiceKind.Contact };
            Emit(new GameEvent { Type = EventType.PendingChoiceRequired, Player = p.Index,
                Value = (int)PendingChoiceKind.Contact, Message = "接触：代用する勢力を選んでください" });
        }

        public const int BlazeDamage = 1, PaladinHeal = 2, PaladinGuardHp = 2, GaiaEnergy = 1,
            CharonPenalty = 1, NomadHeal = 1, NomadResonance = 1, GateBuff = 1;

        /// <summary>自動で選ぶ対象（最初に見つかった 1 体）。パラディン＝攻撃誘引を持つ味方、カロン＝相手のユニット。</summary>
        CardInstance SynergyUnit(PlayerState p, Faction f)
        {
            if (f == Faction.Paladin) return p.Battle.Find(u => u.IsAttackLure);
            return State.Opponent(p.Index).Battle.Find(u => !u.HasStealth && !u.HasProtection);
        }

        /// <summary>ゲートのシナジーの対象にできるユニット（複数勢力・融合）。</summary>
        static bool IsGateTarget(CardInstance u) { return u.Def.IsMultiFaction || u.Def.IsFusionCard; }

        /// <summary>シナジーの選択肢（アビス＝戻す手札か「しない」、ノマド＝消費する残響か「しない」、ゲート＝対象）。</summary>
        void AddSynergyChoices(int player, List<GameAction> list)
        {
            var p = State.Players[player];
            var skip = GameAction.EndTurn(player);
            skip.Type = ActionType.ChooseSynergy;
            switch (State.Pending.SynergyFaction)
            {
                case Faction.Abyss:
                    foreach (var c in p.Hand) { var a = skip; a.DiscardId = c.Id; list.Add(a); }
                    list.Add(skip);
                    break;
                case Faction.Nomad:
                    foreach (var c in Rules.ColorOrder)
                    {
                        if (c == CardColor.Neutral || p.ResonanceOf(c) < NomadResonance) continue;
                        var a = skip; a.ConsumeResonance = true; a.ConsumeColor = (int)c; list.Add(a);
                    }
                    list.Add(skip);
                    break;
                case Faction.Gate:
                    foreach (var u in p.Battle)
                        if (IsGateTarget(u)) { var a = skip; a.Target = Target.ToUnit(u.Id, u.Owner); list.Add(a); }
                    break;
            }
        }

        void RequestSynergyChoice(PlayerState p, Faction f)
        {
            State.Pending = new PendingChoice { Player = p.Index, Kind = PendingChoiceKind.Synergy, SynergyFaction = f };
            Emit(new GameEvent { Type = EventType.PendingChoiceRequired, Player = p.Index,
                Value = (int)PendingChoiceKind.Synergy, Message = PlayerNames[p.Index] + "：" + Rules.FactionName(f) + "のシナジーの内容を選んでください" });
        }

        FailReason DoChooseSynergy(GameAction a)
        {
            var p = State.Players[a.Player];
            var f = State.Pending.SynergyFaction;
            // 検証がすべて済むまで状態を変えない
            CardInstance unit = null, card = null;
            if (f == Faction.Gate)
            {
                if (a.Target.Kind == TargetKind.Unit) unit = FindIn(p.Battle, a.Target.UnitId);
                if (unit == null || !IsGateTarget(unit)) return FailReason.InvalidTarget;
            }
            else if (f == Faction.Abyss && a.DiscardId > 0)
            {
                card = FindIn(p.Hand, a.DiscardId);
                if (card == null) return FailReason.InvalidTarget;
            }
            else if (f == Faction.Nomad && a.ConsumeResonance)
            {
                if (a.ConsumeColor < 0 || a.ConsumeColor >= Rules.ColorCount || a.ConsumeColor == (int)CardColor.Neutral) return FailReason.InvalidTarget;
                if (p.ResonanceOf((CardColor)a.ConsumeColor) < NomadResonance) return FailReason.NotEnoughResonance;
            }
            State.Pending = new PendingChoice();
            switch (f)
            {
                case Faction.Gate:
                    BuffUnit(unit, GateBuff, GateBuff, DurationKind.UntilTurnEnd, EffectOrigin.Stage);
                    break;
                case Faction.Abyss:
                    if (card == null) break;
                    p.Hand.Remove(card);
                    card.Revealed = false;
                    card.Zone = Zone.Deck;
                    p.Deck.Add(card);
                    Emit(new GameEvent { Type = EventType.CardToDeckBottom, Player = p.Index, CardId = card.Id, DefId = card.Def.Id,
                        Message = PlayerNames[p.Index] + "：" + card.Def.Name + "を山札の下に置いた" });
                    DrawCard(p.Index, true);
                    break;
                case Faction.Nomad:
                    if (a.ConsumeResonance)
                    {
                        ConsumeResonance(p.Index, NomadResonance, a.ConsumeColor);
                        DrawCard(p.Index, true);
                    }
                    else HealPlayer(p.Index, NomadHeal);
                    break;
            }
            StateCheck();
            // 本来の条件の処理が残っていれば、呼び出し元の FinishPlay が続ける
            if (p.SynergyQueue.Count == 0 && p.ContactCandidates.Count == 0) ProcessTriggers();
            return FailReason.None;
        }

        bool CanActivate(PlayerState p, Faction f)
        {
            switch (f)
            {
                case Faction.Abyss: return p.Hand.Count > 0;
                case Faction.Charon: return SynergyUnit(p, f) != null;
                case Faction.Gate: return p.Battle.Exists(IsGateTarget);
                case Faction.Gaia: return p.Energy.Exists(e => e.Tapped);
                default: return true;
            }
        }

        void Activate(PlayerState p, Faction f, bool contact)
        {
            if (!CanActivate(p, f)) return;
            p.Synergies.Add(f);
            if (contact) p.ContactSubstituteUsed = true;
            Emit(new GameEvent { Type = EventType.SynergyActivated, Player = p.Index, Value = (int)f,
                Value2 = contact ? 1 : 0, Message = Rules.FactionName(f) + "のシナジー発動" });
            switch (f)
            {
                case Faction.Blaze: DamagePlayer(1 - p.Index, BlazeDamage, p.Index, EffectOrigin.Stage); break;
                case Faction.Paladin:
                    var guard = SynergyUnit(p, f);
                    if (guard != null) BuffUnit(guard, 0, PaladinGuardHp, DurationKind.UntilNextTurnStart, EffectOrigin.Stage);
                    else HealPlayer(p.Index, PaladinHeal);
                    break;
                case Faction.Nomad:
                    if (p.ResonanceTotal >= NomadResonance) { RequestSynergyChoice(p, f); return; }
                    HealPlayer(p.Index, NomadHeal);
                    break;
                case Faction.Gaia:
                    foreach (var e in EnergyPayment.ChooseUntap(p, GaiaEnergy))
                    {
                        e.Tapped = false;
                        Emit(new GameEvent { Type = EventType.EnergyUntapped, Player = p.Index, CardId = e.Id, DefId = e.Def.Id });
                    }
                    break;
                case Faction.Abyss: RequestSynergyChoice(p, f); return;
                case Faction.Charon:
                    BuffUnit(SynergyUnit(p, f), 0, -CharonPenalty, DurationKind.UntilTurnEnd, EffectOrigin.Stage);
                    break;
                case Faction.Gate:
                    var targets = p.Battle.FindAll(IsGateTarget);
                    if (targets.Count > 1) { RequestSynergyChoice(p, f); return; }
                    BuffUnit(targets[0], GateBuff, GateBuff, DurationKind.UntilTurnEnd, EffectOrigin.Stage);
                    break;
            }
            StateCheck();
        }

        void LogAction(GameAction a)
        {
            State.ActionLog.Add("A " + a.Type + " p=" + a.Player + " c=" + a.CardId + " t=" + a.Target
                + " t2=" + a.Target2 + " col=" + a.ColorChoice + " ra=" + a.ReactionA + " rb=" + a.ReactionB
                + " la=" + a.LinkedA + " lb=" + a.LinkedB + " dis=" + a.DiscardId + " con=" + (a.ConsumeResonance ? 1 : 0)
                + " ts=" + TargetsText(a.Targets) + " ts2=" + TargetsText(a.Targets2) + " lts=" + TargetsText(a.LinkedTargets)
                + " er=" + IntsText(a.EraseColors) + " mul=" + IntsText(a.MulliganIds) + " draft=" + (a.DraftDefId ?? "") + " ti=" + a.TriggerIndex
                + (a.Type == ActionType.ChooseContact ? " contact=" + a.ContactFaction : "")
                + (a.Type == ActionType.ChooseSynergy ? " cc=" + a.ConsumeColor : "")
                + (a.DiscardId2 > 0 ? " dis2=" + a.DiscardId2 : "")); // MC-20261215-07A: 指定時だけ足す（従来の記録は変えない）
        }

        static string TargetsText(List<Target> ts)
        {
            if (ts == null || ts.Count == 0) return "-";
            var parts = new List<string>();
            foreach (var t in ts) parts.Add(t.ToString());
            return string.Join(",", parts.ToArray());
        }

        static string IntsText(int[] xs)
        {
            if (xs == null || xs.Length == 0) return "-";
            var parts = new List<string>();
            foreach (var x in xs) parts.Add(x.ToString());
            return string.Join(",", parts.ToArray());
        }

        FailReason ApplyPendingChoice(GameAction a)
        {
            var s = State;
            if (a.Player != s.Pending.Player) return FailReason.PendingChoice;
            switch (s.Pending.Kind)
            {
                case PendingChoiceKind.ResonanceErase:
                    if (a.Type != ActionType.ChooseErase) return FailReason.PendingChoice;
                    return DoChooseErase(a);
                case PendingChoiceKind.Contact:
                    if (a.Type != ActionType.ChooseContact) return FailReason.PendingChoice;
                    var p = s.Players[a.Player];
                    if (a.ContactFaction != Faction.None && !p.ResolvingFactions.Contains(a.ContactFaction))
                        return FailReason.InvalidTarget;
                    p.ResolvingFactions.Clear();
                    s.Pending = new PendingChoice();
                    if (a.ContactFaction != Faction.None) Activate(p, a.ContactFaction, true);
                    ProcessTriggers();
                    return FailReason.None;
                case PendingChoiceKind.Synergy:
                    if (a.Type != ActionType.ChooseSynergy) return FailReason.PendingChoice;
                    return DoChooseSynergy(a);
                case PendingChoiceKind.Draft:
                    if (a.Type != ActionType.ChooseDraft) return FailReason.PendingChoice;
                    return DoChooseDraft(a);
                case PendingChoiceKind.TriggerOrder:
                    if (a.Type != ActionType.ChooseTrigger) return FailReason.PendingChoice;
                    return DoChooseTrigger(a);
                case PendingChoiceKind.DiscardChoice:
                    if (a.Type != ActionType.ChooseDiscard) return FailReason.PendingChoice;
                    return DoChooseDiscard(a);
            }
            return FailReason.PendingChoice;
        }

        FailReason CheckPlayTarget(int player, int cardId, Target t)
        {
            var c = State.Find(cardId);
            var te = c.Def.PlayTargetEffect;
            if (te == null) return t.IsNone ? FailReason.None : FailReason.InvalidTarget;
            if (t.IsNone) return c.Def.Type == CardType.Unit ? FailReason.None : FailReason.NoValidTarget;
            return IsValidPlayTarget(player, cardId, t) ? FailReason.None : FailReason.InvalidTarget;
        }

        FailReason CheckChargeChoice(GameAction a)
        {
            var p = State.Players[a.Player];
            var c = FindIn(p.Hand, a.CardId);
            var choices = GenColorChoices(c.Def);
            if (choices.Count == 0) return FailReason.None;
            CardColor gen = a.ColorChoice >= 0 ? (CardColor)a.ColorChoice : choices[0];
            if (!choices.Contains(gen)) return FailReason.InvalidTarget;
            if (p.ResonanceTotal >= Rules.ResonanceCap)
            {
                if (a.EraseColors == null || a.EraseColors.Length < 1) return FailReason.NeedEraseChoice;
                foreach (var e in a.EraseColors)
                {
                    var ec = (CardColor)e;
                    int have = p.ResonanceOf(ec) + (ec == gen ? 1 : 0);
                    if (have <= 0) return FailReason.InvalidTarget;
                }
            }
            return FailReason.None;
        }

        FailReason CheckLinked(GameAction a)
        {
            if (a.LinkedA < 0) return FailReason.None;
            var p = State.Players[a.Player];
            var c = FindIn(p.Hand, a.CardId);
            var cardColor = (CardColor)a.LinkedA;
            var other = (CardColor)a.LinkedB;
            if (!c.Def.HasColor(cardColor) || cardColor == CardColor.Neutral) return FailReason.ReactionNotDeclarable;
            if (other == CardColor.Neutral) return FailReason.ReactionNotDeclarable;
            var r = Reactions.Get(cardColor, other);
            if (r == null) return FailReason.ReactionNotDeclarable;
            if (p.ResonanceOf(other) < 1) return FailReason.NotEnoughResonance;
            if (!ReactionMainSatisfiable(a.Player, r) && !ReactionIndependentSatisfiable(a.Player, r))
                return FailReason.ReactionNotDeclarable;
            return FailReason.None;
        }

        // ------------------------------------------------------------------ 残響

        void GenerateResonanceRaw(int player, CardColor color, int amount)
        {
            var p = State.Players[player];
            p.Resonance[(int)color] += amount;
            Emit(new GameEvent { Type = EventType.ResonanceGenerated, Player = player, Value = (int)color, Amount = amount, Value2 = p.ResonanceTotal,
                Message = PlayerNames[player] + "：" + Rules.ColorName(color) + "の残響を" + amount + "個生成（合計" + p.ResonanceTotal + "）" });
        }

        void EraseResonance(int player, CardColor color, int amount)
        {
            var p = State.Players[player];
            int n = Math.Min(amount, p.Resonance[(int)color]);
            if (n <= 0) return;
            p.Resonance[(int)color] -= n;
            Emit(new GameEvent { Type = EventType.ResonanceErased, Player = player, Value = (int)color, Amount = n, Value2 = p.ResonanceTotal,
                Message = PlayerNames[player] + "：" + Rules.ColorName(color) + "の残響を" + n + "個消去" });
        }

        bool ConsumeResonance(int player, int amount, int colorChoice)
        {
            var p = State.Players[player];
            if (p.ResonanceTotal < amount) return false;
            int remaining = amount;
            while (remaining > 0)
            {
                CardColor pick = CardColor.Neutral;
                int best = -1;
                if (colorChoice >= 0 && p.Resonance[colorChoice] > 0) pick = (CardColor)colorChoice;
                else
                {
                    foreach (var c in Rules.ColorOrder)
                    {
                        if (c == CardColor.Neutral) continue;
                        if (p.ResonanceOf(c) > best) { best = p.ResonanceOf(c); pick = c; }
                    }
                }
                if (pick == CardColor.Neutral) return false;
                int take = Math.Min(remaining, p.Resonance[(int)pick]);
                if (take <= 0) return false;
                p.Resonance[(int)pick] -= take;
                remaining -= take;
                Emit(new GameEvent { Type = EventType.ResonanceConsumed, Player = player, Value = (int)pick, Amount = take, Value2 = p.ResonanceTotal,
                    Message = PlayerNames[player] + "：" + Rules.ColorName(pick) + "の残響を" + take + "個消費" });
                colorChoice = -1;
            }
            return true;
        }

        /// <summary>
        /// 残響生成（上限超過時は消去選択待ちにし、生成を保留する）。
        /// 戻り値 false = 消去選択待ちで保留中（呼び出し側は解決を止める）。
        /// </summary>
        bool GenerateResonance(int player, CardColor color, int amount)
        {
            var p = State.Players[player];
            if (amount <= 0 || color == CardColor.Neutral) return true;
            int overflow = p.ResonanceTotal + amount - Rules.ResonanceCap;
            if (overflow > 0)
            {
                State.Pending = new PendingChoice
                {
                    Kind = PendingChoiceKind.ResonanceErase,
                    Player = player,
                    EraseCount = overflow,
                    PendingGenColor = color,
                    PendingGenAmount = amount,
                };
                Emit(new GameEvent { Type = EventType.PendingChoiceRequired, Player = player, Value = (int)PendingChoiceKind.ResonanceErase,
                    Message = PlayerNames[player] + "：消す残響を選んでください" });
                return false;
            }
            GenerateResonanceRaw(player, color, amount);
            return true;
        }

        FailReason DoChooseErase(GameAction a)
        {
            var s = State;
            var p = s.Players[a.Player];
            if (a.EraseColors == null || a.EraseColors.Length != s.Pending.EraseCount) return FailReason.InvalidTarget;
            // 検証（生成分を含めた個数で数える）
            var counts = new Dictionary<int, int>();
            foreach (var e in a.EraseColors)
            {
                int have = p.Resonance[e] + (e == (int)s.Pending.PendingGenColor ? s.Pending.PendingGenAmount : 0);
                int used; counts.TryGetValue(e, out used);
                if (used + 1 > have) return FailReason.InvalidTarget;
                counts[e] = used + 1;
            }
            var genColor = s.Pending.PendingGenColor;
            int genAmount = s.Pending.PendingGenAmount;
            s.Pending = new PendingChoice();
            GenerateResonanceRaw(a.Player, genColor, genAmount);
            foreach (var e in a.EraseColors) EraseResonance(a.Player, (CardColor)e, 1);
            ProcessWork();
            return FailReason.None;
        }

        // ------------------------------------------------------------------ 実行

        void DoCharge(GameAction a)
        {
            var p = State.Players[a.Player];
            var c = FindIn(p.Hand, a.CardId);
            p.Hand.Remove(c);
            c.Revealed = false;
            c.Zone = Zone.Energy; c.Tapped = false;
            var choices = GenColorChoices(c.Def);
            CardColor gen = choices.Count == 0 ? CardColor.Neutral
                : (a.ColorChoice >= 0 ? (CardColor)a.ColorChoice : choices[0]);
            c.ChargeColor = gen;
            p.Energy.Add(c);
            p.ChargesUsed++;
            foreach (var f in c.Def.Factions) if (f != Faction.None) p.ChargedFactions.Add(f);
            Emit(new GameEvent { Type = EventType.Charged, Player = a.Player, CardId = c.Id, DefId = c.Def.Id, Value = (int)gen, Message = PlayerNames[a.Player] + "：" + c.Def.Name + "をチャージ（" + Rules.ColorName(gen) + "エネルギー）" });
            Emit(new GameEvent { Type = EventType.ChargeAllowanceChanged, Player = a.Player, Value = p.ChargeAllowance, Value2 = p.ChargesUsed });
            if (gen != CardColor.Neutral)
            {
                // 生成と消去はまとめて確定する（消去指定は検証済み）
                GenerateResonanceRaw(a.Player, gen, 1);
                if (a.EraseColors != null)
                    foreach (var e in a.EraseColors) EraseResonance(a.Player, (CardColor)e, 1);
            }
            // チャージ時トリガー
            foreach (var e in c.Def.Effects)
                if (e.Trigger == Trigger.OnCharge)
                {
                    workQueue.Add(new WorkItem { Owner = a.Player, SourceId = c.Id, Def = c.Def, EffectIndex = c.Def.Effects.IndexOf(e), TriggerKind = Trigger.OnCharge, Target = Target.None, Action = a });
                    break;
                }
            ProcessWork();
        }

        void DoPlay(GameAction a)
        {
            var p = State.Players[a.Player];
            var c = FindIn(p.Hand, a.CardId);
            // コスト計算パイプライン（接触枠は宣言時に消費する）
            int reduction = CostReductionFor(a.Player, c);
            if (State.Stage >= FusionStage.Contact && c.Def.IsMultiFaction && !p.ContactDiscountUsed)
            {
                p.ContactDiscountUsed = true;
                Emit(new GameEvent { Type = EventType.ContactDiscountUsed, Player = a.Player, CardId = c.Id, DefId = c.Def.Id });
            }
            int paid = EnergyPayment.EffectiveCost(p, c.Def, reduction);
            var pay = EnergyPayment.Choose(p, c.Def, c.Id, reduction);
            if (pay == null) throw new InvalidOperationException("payment failed after check");
            p.Hand.Remove(c);
            c.Revealed = false;
            c.Zone = Zone.Resolving;
            string tname = TargetName(a.Target);
            Emit(new GameEvent { Type = EventType.CardPlayed, Player = a.Player, CardId = c.Id, DefId = c.Def.Id, Target = a.Target, Amount = paid,
                Message = PlayerNames[a.Player] + "：" + c.Def.Name + "を使用" + (tname != null ? "（対象: " + tname + "）" : "") });
            foreach (var e in pay)
            {
                e.Tapped = true;
                Emit(new GameEvent { Type = EventType.EnergyTapped, Player = a.Player, CardId = e.Id, DefId = e.Def.Id });
            }
            chainCount = 0;
            lastDiscardSucceeded = false;

            // 連動反応は通常効果より先に解決する
            if (a.LinkedA >= 0)
            {
                DoReact(a.Player, (CardColor)a.LinkedA, (CardColor)a.LinkedB, a, true, (CardColor)a.LinkedA);
                if (State.IsOver) return;
            }

            if (c.Def.Type == CardType.Unit)
            {
                c.Zone = Zone.Battle;
                c.ResetBattleState();
                c.Sick = true;
                c.EnterOrder = ++State.EnterCounter;
                p.Battle.Add(c);
                Emit(new GameEvent { Type = EventType.UnitEntered, Player = a.Player, CardId = c.Id, DefId = c.Def.Id, Value = c.Atk, Value2 = c.Health, Extra = c.MaxHp, Amount = c.Has(Keyword.Haste) ? 1 : 0 });
                RefreshFusionBuffs();
                workQueue.Add(new WorkItem { Owner = a.Player, SourceId = c.Id, Def = c.Def, EffectIndex = 0, TriggerKind = Trigger.OnEnter, Target = a.Target, Target2 = a.Target2, Targets = a.Targets, PaidAmount = paid, Action = a });
            }
            else
            {
                p.Resolving.Add(c);
                workQueue.Add(new WorkItem { Owner = a.Player, SourceId = c.Id, Def = c.Def, EffectIndex = 0, TriggerKind = Trigger.OnPlay, Target = a.Target, Target2 = a.Target2, Targets = a.Targets, PaidAmount = paid, Action = a });
                // 呪文は解決後に墓地へ（作業完了時に処理する）
                workQueue.Add(new WorkItem { Owner = a.Player, SourceId = c.Id, Def = c.Def, EffectIndex = int.MaxValue, TriggerKind = Trigger.OnPlay, Action = a });
            }
            ProcessWork();
        }

        /// <summary>作業キューを処理する（選択待ち・決着で止まる）。</summary>
        void ProcessWork()
        {
            while (workQueue.Count > 0)
            {
                if (State.IsOver) { workQueue.Clear(); return; }
                if (State.Pending.Kind != PendingChoiceKind.None) return;
                var w = workQueue[0];
                workQueue.RemoveAt(0);
                if (w.EffectIndex == int.MaxValue)
                {
                    // 呪文の墓地送り
                    var c = State.Find(w.SourceId);
                    if (c != null && c.Zone == Zone.Resolving)
                    {
                        State.Players[w.Owner].Resolving.Remove(c);
                        c.Zone = Zone.Graveyard;
                        State.Players[w.Owner].Graveyard.Add(c);
                        Emit(new GameEvent { Type = EventType.SpellResolved, Player = w.Owner, CardId = c.Id, DefId = c.Def.Id });
                    }
                    continue;
                }
                // 対象トリガーの効果を 1 つ解決し、続きがあれば再投入する
                int idx = w.EffectIndex;
                EffectSpec e = null;
                for (int i = idx; i < w.Def.Effects.Count; i++)
                {
                    if (w.Def.Effects[i].Trigger == w.TriggerKind) { e = w.Def.Effects[i]; idx = i; break; }
                }
                if (e == null) continue;
                w.EffectIndex = idx + 1;
                bool completed = ResolveEffect(w, e);
                if (!completed)
                {
                    // 選択待ちで保留：続きを先頭へ戻す（生成は保留分として別途適用される）
                    workQueue.Insert(0, w);
                    return;
                }
                StateCheck();
                if (State.IsOver) { workQueue.Clear(); return; }
                // 続きの効果があれば再投入
                bool hasMore = false;
                for (int i = w.EffectIndex; i < w.Def.Effects.Count; i++)
                    if (w.Def.Effects[i].Trigger == w.TriggerKind) { hasMore = true; break; }
                if (hasMore) workQueue.Insert(0, w);
                ProcessTriggers();
            }
        }

        void ProcessTriggers()
        {
            if (State.IsOver) { State.TriggerQueue.Clear(); return; }
            if (State.Pending.Kind != PendingChoiceKind.None) return;
            if (State.TriggerQueue.Count == 0) return;
            if (State.TriggerQueue.Count >= 2)
            {
                // 同時誘発はターンプレイヤーが処理順序を選ぶ
                State.Pending = new PendingChoice { Kind = PendingChoiceKind.TriggerOrder, Player = State.Active };
                Emit(new GameEvent { Type = EventType.PendingChoiceRequired, Player = State.Active, Value = (int)PendingChoiceKind.TriggerOrder,
                    Message = PlayerNames[State.Active] + "：誘発効果の処理順序を選んでください" });
                return;
            }
            var t = State.TriggerQueue[0];
            State.TriggerQueue.RemoveAt(0);
            ResolveTrigger(t);
            ProcessWork();
        }

        FailReason DoChooseTrigger(GameAction a)
        {
            var s = State;
            if (a.TriggerIndex < 0 || a.TriggerIndex >= s.TriggerQueue.Count) return FailReason.InvalidTarget;
            var t = s.TriggerQueue[a.TriggerIndex];
            s.TriggerQueue.RemoveAt(a.TriggerIndex);
            s.Pending = new PendingChoice();
            ResolveTrigger(t);
            ProcessWork();
            return FailReason.None;
        }

        void ResolveTrigger(PendingTriggerData t)
        {
            if (++chainCount > Rules.TriggerChainLimit) throw new InvalidOperationException("Trigger chain limit exceeded");
            var def = CardDatabase.Get(t.DefId);
            Emit(new GameEvent { Type = EventType.TriggerResolved, Player = t.Owner, SourceId = t.SourceId, DefId = t.DefId, Message = def.Name + "の誘発効果" });
            workQueue.Insert(0, new WorkItem { Owner = t.Owner, SourceId = t.SourceId, Def = def, EffectIndex = 0, TriggerKind = t.Trigger, Target = Target.None, IsTrigger = true });
        }

        void EnqueueTrigger(int owner, int sourceId, CardDefinition def, Trigger kind, int watchUnitId = 0)
        {
            State.TriggerQueue.Add(new PendingTriggerData { Owner = owner, SourceId = sourceId, DefId = def.Id, Trigger = kind, WatchUnitId = watchUnitId });
        }

        // ------------------------------------------------------------------ 効果解決

        /// <summary>効果 1 件を解決する。戻り値 false = 選択待ちで保留（続きは再投入される）。</summary>
        bool ResolveEffect(WorkItem w, EffectSpec e)
        {
            var me = State.Players[w.Owner];
            var opp = State.Opponent(w.Owner);
            var chosen = w.Target;

            // 成立条件
            if (e.Condition == EffectCondition.IfPreviousDiscarded && !lastDiscardSucceeded) return true;
            if (e.Condition == EffectCondition.FriendlyUnitsAtLeast && me.Battle.Count < e.ConditionAmount) return true;

            // 残響消費
            if (e.ResonanceConsume > 0)
            {
                if (e.ConsumeOptional && !w.Action.ConsumeResonance) return true;
                if (!ConsumeResonance(w.Owner, e.ResonanceConsume, w.Action.ConsumeColor))
                {
                    Emit(new GameEvent { Type = EventType.EffectFizzled, Player = w.Owner, SourceId = w.SourceId, Message = w.Def.Name + "の効果は残響不足で不発" });
                    return true;
                }
            }

            // 対象の成立確認
            CardInstance targetUnit = null;
            if (e.IsTargeted)
            {
                if (e.Target == TargetRule.FriendlyUnitsUpTo || e.Target == TargetRule.EnemyUnitsUpTo)
                {
                    // 多対象は解決時に有効なものへ絞る（0 体なら不発）
                    var targets = ResolveMultiTargets(w, e);
                    if (targets.Count == 0)
                    {
                        Emit(new GameEvent { Type = EventType.EffectFizzled, Player = w.Owner, SourceId = w.SourceId, Message = w.Def.Name + "の効果は不発" });
                        return true;
                    }
                    foreach (var t in targets)
                    {
                        var u = State.FindOnBattle(t.UnitId);
                        if (u != null) ApplyUnitEffect(w, e, u);
                    }
                    return ApplySecondary(w, e);
                }
                if (chosen.IsNone || !TargetStillValid(w.Owner, w.SourceId, e, chosen))
                {
                    Emit(new GameEvent { Type = EventType.EffectFizzled, Player = w.Owner, SourceId = w.SourceId, Message = w.Def.Name + "の効果は不発" });
                    return true;
                }
                if (chosen.Kind == TargetKind.Unit) targetUnit = State.FindOnBattle(chosen.UnitId);
                // 回避（対象効果の無効化）
                if (targetUnit != null && targetUnit.EvasionCharges > 0 && IsHostile(e))
                {
                    targetUnit.EvasionCharges--;
                    Emit(new GameEvent { Type = EventType.DamageEvaded, Player = targetUnit.Owner, CardId = targetUnit.Id, DefId = targetUnit.Def.Id, Message = targetUnit.Def.Name + "は回避で効果を無効化した" });
                    return true;
                }
            }

            switch (e.Kind)
            {
                case EffectKind.Damage:
                    if (e.IsTargeted)
                    {
                        if (chosen.Kind == TargetKind.Player) DamagePlayer(chosen.Player, e.Amount, w.Owner, EffectOrigin.Card);
                        else DamageUnit(targetUnit, e.Amount);
                    }
                    else if (e.Target == TargetRule.EnemyPlayer) DamagePlayer(opp.Index, e.Amount, w.Owner, EffectOrigin.Card);
                    else foreach (var u in UnitsFor(w.Owner, e.Target)) DamageUnit(u, e.Amount);
                    break;
                case EffectKind.Heal:
                    if (e.IsTargeted && targetUnit != null) HealUnit(targetUnit, e.Amount);
                    else HealPlayer(w.Owner, e.Amount);
                    break;
                case EffectKind.Draw:
                    for (int i = 0; i < e.Amount; i++)
                    {
                        if (!DrawCard(w.Owner, true)) break;
                    }
                    break;
                case EffectKind.Boost:
                    {
                        int can = Math.Min(e.Amount, Rules.BoostCapPerTurn - me.BoostPlacedThisTurn);
                        for (int i = 0; i < can; i++)
                        {
                            if (me.Deck.Count == 0) break;
                            var c = me.Deck[0];
                            me.Deck.RemoveAt(0);
                            c.Zone = Zone.Energy; c.Tapped = true;
                            c.ChargeColor = c.Def.Color; // Boost 配置は主属性の色状態（実装設計で固定）
                            me.Energy.Add(c);
                            me.BoostPlacedThisTurn++;
                            Emit(new GameEvent { Type = EventType.Boosted, Player = w.Owner, CardId = c.Id, DefId = c.Def.Id, Message = PlayerNames[w.Owner] + "：エネルギーブースト（" + c.Def.Name + "）" });
                        }
                        if (can < e.Amount)
                            Emit(new GameEvent { Type = EventType.EffectFizzled, Player = w.Owner, SourceId = w.SourceId, Message = "Boostは1ターン合計" + Rules.BoostCapPerTurn + "枚まで" });
                    }
                    break;
                case EffectKind.DestroyAtkLE:
                case EffectKind.DestroyUnit:
                    if (targetUnit != null) targetUnit.PendingDestroy = true;
                    break;
                case EffectKind.Bounce:
                    Bounce(targetUnit);
                    break;
                case EffectKind.Buff:
                    if (e.IsTargeted) BuffUnit(targetUnit, e.Amount, e.Amount2, e.Duration, EffectOrigin.Card);
                    else if (e.Target == TargetRule.None)
                    {
                        var self = State.FindOnBattle(w.SourceId);
                        if (self != null) BuffUnit(self, e.Amount, e.Amount2, e.Duration, EffectOrigin.Card);
                    }
                    else foreach (var u in UnitsFor(w.Owner, e.Target)) BuffUnit(u, e.Amount, e.Amount2, e.Duration, EffectOrigin.Card);
                    break;
                case EffectKind.ExtraCharge:
                    {
                        int before = me.ChargeAllowance;
                        me.ChargeAllowance = Math.Min(Rules.MaxChargesPerTurn, me.ChargeAllowance + e.Amount);
                        if (me.ChargeAllowance == before)
                            Emit(new GameEvent { Type = EventType.EffectFizzled, Player = w.Owner, SourceId = w.SourceId, Message = "これ以上チャージ回数は増えない（1ターン最大" + Rules.MaxChargesPerTurn + "回）" });
                        else
                            Emit(new GameEvent { Type = EventType.ChargeAllowanceChanged, Player = w.Owner, Value = me.ChargeAllowance, Value2 = me.ChargesUsed,
                                Message = PlayerNames[w.Owner] + "：このターン、もう1回チャージできる" });
                    }
                    break;
                case EffectKind.UntapEnergy:
                    {
                        var list = EnergyPayment.ChooseUntap(me, e.Amount);
                        foreach (var en in list)
                        {
                            en.Tapped = false;
                            Emit(new GameEvent { Type = EventType.EnergyUntapped, Player = w.Owner, CardId = en.Id, DefId = en.Def.Id });
                        }
                        Emit(new GameEvent { Type = EventType.TriggerResolved, Player = w.Owner, SourceId = w.SourceId, Message = PlayerNames[w.Owner] + "：エネルギーを" + list.Count + "枚アンタップ" });
                    }
                    break;
                case EffectKind.Drain:
                    DamagePlayer(opp.Index, e.Amount, w.Owner, EffectOrigin.Card);
                    HealPlayer(w.Owner, e.Amount);
                    break;
                case EffectKind.Discard:
                    if (e.DiscardMode == DiscardMode.OpponentChoice)
                    {
                        if (opp.Hand.Count == 0)
                        {
                            Emit(new GameEvent { Type = EventType.EffectFizzled, Player = w.Owner, SourceId = w.SourceId, Message = PlayerNames[opp.Index] + "の手札がないため不発" });
                            break;
                        }
                        State.Pending = new PendingChoice { Kind = PendingChoiceKind.DiscardChoice, Player = opp.Index, DiscardCount = e.Amount, DiscardSourceId = w.SourceId, DiscardSourceDefId = w.Def.Id };
                        Emit(new GameEvent { Type = EventType.PendingChoiceRequired, Player = opp.Index, Value = (int)PendingChoiceKind.DiscardChoice, Message = PlayerNames[opp.Index] + "：捨てるカードを選んでください" });
                        return false;
                    }
                    for (int i = 0; i < e.Amount; i++)
                    {
                        if (opp.Hand.Count == 0)
                        {
                            Emit(new GameEvent { Type = EventType.EffectFizzled, Player = w.Owner, SourceId = w.SourceId,
                                Message = i == 0 ? PlayerNames[opp.Index] + "の手札がないため不発"
                                                 : PlayerNames[opp.Index] + "にはこれ以上捨てる手札がない（" + i + "枚捨てた）" });
                            break;
                        }
                        int idx = State.NextRandom(opp.Hand.Count);
                        DiscardFromHand(opp, opp.Hand[idx], w.SourceId, true);
                    }
                    break;
                case EffectKind.Summon:
                    {
                        var tok = CardDatabase.Get(e.TokenId);
                        for (int i = 0; i < e.Amount; i++)
                        {
                            var c = new CardInstance { Id = State.NextInstanceId++, Def = tok, Owner = w.Owner, Zone = Zone.Battle, Sick = true, EnterOrder = ++State.EnterCounter };
                            me.Battle.Add(c);
                            Emit(new GameEvent { Type = EventType.TokenSummoned, Player = w.Owner, CardId = c.Id, DefId = tok.Id, Value = c.Atk, Value2 = c.Health, Extra = c.MaxHp });
                        }
                        RefreshFusionBuffs();
                    }
                    break;
                case EffectKind.GenerateResonance:
                    {
                        // 頻度制限（カード名＋効果グループ）
                        string key = (e.EffectGroupId != null ? e.EffectGroupId : w.Def.Id);
                        if (me.UsedGenKeys.Contains(key))
                        {
                            Emit(new GameEvent { Type = EventType.EffectFizzled, Player = w.Owner, SourceId = w.SourceId, Message = w.Def.Name + "の生成はこのターン使用済み" });
                            break;
                        }
                        int remaining = Rules.EffectGenCapPerTurn - me.EffectGenUsedThisTurn;
                        if (remaining <= 0)
                        {
                            // 生成枠 0 の場合は頻度枠も消費しない
                            Emit(new GameEvent { Type = EventType.EffectFizzled, Player = w.Owner, SourceId = w.SourceId, Message = "効果生成は1ターン合計" + Rules.EffectGenCapPerTurn + "個まで" });
                            break;
                        }
                        if (e.Amount >= 2 && w.PaidAmount < 4)
                        {
                            // 2 個生成の不合格：生成節のみ不発、頻度枠は消費する
                            me.UsedGenKeys.Add(key);
                            Emit(new GameEvent { Type = EventType.EffectGenerationUsed, Player = w.Owner, SourceId = w.SourceId, DefId = key, Amount = 0, Value = me.EffectGenUsedThisTurn });
                            Emit(new GameEvent { Type = EventType.EffectFizzled, Player = w.Owner, SourceId = w.SourceId, Message = "2個生成は実支払い4以上が必要" });
                            break;
                        }
                        int gen = Math.Min(e.Amount, remaining);
                        me.UsedGenKeys.Add(key);
                        me.EffectGenUsedThisTurn += gen;
                        Emit(new GameEvent { Type = EventType.EffectGenerationUsed, Player = w.Owner, SourceId = w.SourceId, DefId = key, Amount = gen, Value = me.EffectGenUsedThisTurn });
                        var genColor = GenColorFor(w, e);
                        if (genColor == CardColor.Neutral) break;
                        if (!GenerateResonance(w.Owner, genColor, gen)) return false;
                    }
                    break;
                case EffectKind.SelfDamage:
                    DamagePlayer(w.Owner, e.Amount, w.Owner, EffectOrigin.Card);
                    break;
                case EffectKind.DiscardSelf:
                    {
                        lastDiscardSucceeded = false;
                        for (int i = 0; i < e.Amount; i++)
                        {
                            var dc = ChooseOwnDiscard(w);
                            if (dc == null) break;
                            DiscardFromHand(me, dc, w.SourceId, false);
                            lastDiscardSucceeded = true;
                        }
                    }
                    break;
                case EffectKind.PutHandToDeckBottom:
                    {
                        lastDiscardSucceeded = false;
                        for (int i = 0; i < e.Amount; i++)
                        {
                            var dc = ChooseOwnDiscard(w);
                            if (dc == null) break;
                            me.Hand.Remove(dc);
                            dc.Revealed = false;
                            dc.Zone = Zone.Deck;
                            me.Deck.Add(dc);
                            Emit(new GameEvent { Type = EventType.CardToDeckBottom, Player = w.Owner, CardId = dc.Id, DefId = dc.Def.Id, Message = PlayerNames[w.Owner] + "：" + dc.Def.Name + "を山札の下に置いた" });
                            lastDiscardSucceeded = true;
                        }
                    }
                    break;
                case EffectKind.ExtraAction:
                    if (targetUnit != null) GrantExtraAction(targetUnit, EffectOrigin.Card);
                    break;
                case EffectKind.GrantKeyword:
                    if (e.Target == TargetRule.None) targetUnit = State.FindOnBattle(w.SourceId);
                    if (targetUnit != null) GrantKeyword(targetUnit, e.GrantedKeyword);
                    break;
                case EffectKind.DelayUnit:
                    if (targetUnit != null) ApplyDelay(targetUnit);
                    break;
                case EffectKind.RevealHand:
                    RevealOpponentHand(w.Owner, e.Amount);
                    break;
                case EffectKind.ReviveToHand:
                    if (chosen.Kind == TargetKind.Unit)
                    {
                        var g = FindIn(me.Graveyard, chosen.UnitId);
                        if (g != null) ReviveToHand(me, g, 0);
                    }
                    break;
            }
            return ApplySecondary(w, e);
        }

        bool ApplySecondary(WorkItem w, EffectSpec e)
        {
            if (!e.IsTargeted2) return true;
            var sub = e.Clone();
            sub.Kind = e.Kind2; sub.Amount = e.Amount2nd; sub.Amount2 = e.Amount2nd2; sub.Target = e.Target2;
            sub.Target2 = TargetRule.None; sub.ResonanceConsume = 0; sub.ConsumeOptional = false;
            var w2 = new WorkItem { Owner = w.Owner, SourceId = w.SourceId, Def = w.Def, Target = w.Target2, PaidAmount = w.PaidAmount, Action = w.Action };
            return ResolveEffect(w2, sub);
        }

        void ApplyUnitEffect(WorkItem w, EffectSpec e, CardInstance u)
        {
            switch (e.Kind)
            {
                case EffectKind.Buff: BuffUnit(u, e.Amount, e.Amount2, e.Duration, EffectOrigin.Card); break;
                case EffectKind.ExtraAction: GrantExtraAction(u, EffectOrigin.Card); break;
                case EffectKind.GrantKeyword: GrantKeyword(u, e.GrantedKeyword); break;
                case EffectKind.Damage: DamageUnit(u, e.Amount); break;
                case EffectKind.Heal: HealUnit(u, e.Amount); break;
                case EffectKind.DelayUnit: ApplyDelay(u); break;
                case EffectKind.DestroyAtkLE:
                case EffectKind.DestroyUnit: u.PendingDestroy = true; break;
                case EffectKind.Bounce: Bounce(u); break;
            }
        }

        List<Target> ResolveMultiTargets(WorkItem w, EffectSpec e)
        {
            var valid = new List<Target>();
            CollectTargets(w.Owner, e, w.SourceId, valid);
            var result = new List<Target>();
            var chosenList = w.Targets;
            if (chosenList != null)
            {
                foreach (var t in chosenList)
                {
                    foreach (var v in valid)
                        if (v.SameAs(t) && result.Count < e.Amount2) { result.Add(t); break; }
                }
            }
            if (result.Count == 0)
            {
                foreach (var v in valid)
                {
                    if (result.Count >= e.Amount2) break;
                    result.Add(v);
                }
            }
            return result;
        }

        static bool IsHostile(EffectSpec e)
        {
            switch (e.Kind)
            {
                case EffectKind.Damage:
                case EffectKind.DestroyAtkLE:
                case EffectKind.DestroyUnit:
                case EffectKind.Bounce:
                case EffectKind.DelayUnit:
                    return true;
                case EffectKind.Buff:
                    return e.Amount < 0 || e.Amount2 < 0;
                default:
                    return false;
            }
        }

        CardColor GenColorFor(WorkItem w, EffectSpec e)
        {
            var choices = GenColorChoices(w.Def);
            if (choices.Count == 0) return CardColor.Neutral;
            if (w.Action.ColorChoice >= 0 && choices.Contains((CardColor)w.Action.ColorChoice))
                return (CardColor)w.Action.ColorChoice;
            return choices[0];
        }

        CardInstance ChooseOwnDiscard(WorkItem w)
        {
            var me = State.Players[w.Owner];
            if (me.Hand.Count == 0) return null;
            // MC-20261215-07A: 2 回目の捨てる札（連動反応の後に解決するカードの効果）。手札に無ければ従来どおり
            if (w.Action.DiscardId2 > 0)
            {
                var c2 = FindIn(me.Hand, w.Action.DiscardId2);
                if (c2 != null) return c2;
            }
            if (w.Action.DiscardId > 0)
            {
                var c = FindIn(me.Hand, w.Action.DiscardId);
                if (c != null) return c;
            }
            CardInstance best = null;
            foreach (var c in me.Hand)
                if (best == null || c.Def.Cost < best.Def.Cost || (c.Def.Cost == best.Def.Cost && c.Id < best.Id)) best = c;
            return best;
        }

        void DiscardFromHand(PlayerState p, CardInstance dc, int sourceId, bool forced)
        {
            p.Hand.Remove(dc);
            dc.Revealed = false;
            dc.Zone = Zone.Graveyard;
            p.Graveyard.Add(dc);
            Emit(new GameEvent { Type = EventType.CardDiscarded, Player = p.Index, CardId = dc.Id, DefId = dc.Def.Id, SourceId = sourceId,
                Message = PlayerNames[p.Index] + "：" + dc.Def.Name + (forced ? "を捨てさせられた" : "を捨てた") });
        }

        FailReason DoChooseDiscard(GameAction a)
        {
            var s = State;
            var p = s.Players[a.Player];
            var dc = FindIn(p.Hand, a.DiscardId);
            if (dc == null) return FailReason.InvalidTarget;
            int sourceId = s.Pending.DiscardSourceId;
            s.Pending.DiscardCount--;
            DiscardFromHand(p, dc, sourceId, true);
            if (s.Pending.DiscardCount <= 0 || p.Hand.Count == 0)
            {
                s.Pending = new PendingChoice();
                ProcessWork();
            }
            return FailReason.None;
        }

        void RevealOpponentHand(int player, int amount)
        {
            var opp = State.Opponent(player);
            for (int i = 0; i < amount; i++)
            {
                var hidden = new List<CardInstance>();
                foreach (var c in opp.Hand) if (!c.Revealed) hidden.Add(c);
                if (hidden.Count == 0) break;
                var pick = hidden[State.NextRandom(hidden.Count)];
                pick.Revealed = true;
                Emit(new GameEvent { Type = EventType.HandRevealed, Player = opp.Index, CardId = pick.Id, DefId = pick.Def.Id, Message = PlayerNames[opp.Index] + "の手札「" + pick.Def.Name + "」が公開された" });
            }
        }

        void ReviveToHand(PlayerState p, CardInstance g, int costReduction)
        {
            p.Graveyard.Remove(g);
            g.ResetBattleState();
            g.Zone = Zone.Hand;
            g.CostReductionThisTurn += costReduction;
            p.Hand.Add(g);
            Emit(new GameEvent { Type = EventType.CardReturnedToHand, Player = p.Index, CardId = g.Id, DefId = g.Def.Id, Extra = g.CostReductionThisTurn, Message = PlayerNames[p.Index] + "：" + g.Def.Name + "を手札に戻した" });
        }

        void GrantKeyword(CardInstance u, Keyword k)
        {
            if (u == null) return;
            if ((k & Keyword.Protection) != 0) u.GrantedProtection = true;
            if ((k & Keyword.Stealth) != 0) u.GrantedStealth = true;
            if ((k & Keyword.Evasion) != 0) u.EvasionCharges++;
            if ((k & Keyword.Delay) != 0) ApplyDelay(u);
            Emit(new GameEvent { Type = EventType.KeywordGranted, Player = u.Owner, CardId = u.Id, DefId = u.Def.Id, Value = (int)k, Message = u.Def.Name + "に" + Rules.KeywordNames(k) + "を与えた" });
        }

        void GrantReduction(CardInstance u, int amount)
        {
            if (u == null) return;
            u.GrantedReduction = Math.Max(u.GrantedReduction, amount);
            Emit(new GameEvent { Type = EventType.KeywordGranted, Player = u.Owner, CardId = u.Id, DefId = u.Def.Id, Value = (int)Keyword.Sturdy, Amount = amount, Message = u.Def.Name + "に軽減" + amount + "を与えた" });
        }

        bool GrantExtraAction(CardInstance u, EffectOrigin origin)
        {
            if (u == null) return false;
            if (u.ExtraActionUsed) return false;
            var p = State.Players[u.Owner];
            if (origin == EffectOrigin.Reaction)
            {
                if (p.ReactionExtraActionsUsed >= Rules.ReactionExtraActionCap) return false;
                p.ReactionExtraActionsUsed++;
            }
            u.ExtraActionUsed = true;
            u.Tapped = false;
            Emit(new GameEvent { Type = EventType.ExtraActionGranted, Player = u.Owner, CardId = u.Id, DefId = u.Def.Id, Message = u.Def.Name + "は追加行動できる" });
            return true;
        }

        void ApplyDelay(CardInstance u)
        {
            if (u == null) return;
            int nextTurn = State.TurnNumber + 1;
            int streak = (u.LastDelayTurn == State.TurnNumber - 1) ? u.DelayStreak + 1 : 1;
            if (streak > Rules.DelayStreakCap)
            {
                Emit(new GameEvent { Type = EventType.EffectFizzled, Player = u.Owner, CardId = u.Id, DefId = u.Def.Id, Message = u.Def.Name + "への遅延は連続" + Rules.DelayStreakCap + "ターンまで" });
                return;
            }
            u.DelayStreak = streak;
            u.LastDelayTurn = State.TurnNumber;
            u.DelayedUntilTurn = nextTurn;
            Emit(new GameEvent { Type = EventType.KeywordGranted, Player = u.Owner, CardId = u.Id, DefId = u.Def.Id, Value = (int)Keyword.Delay, Message = u.Def.Name + "に遅延を与えた" });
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

        // ------------------------------------------------------------------ 反応解決

        List<Target> SlotTargets(GameAction a, int slotIndex, bool linked)
        {
            if (slotIndex == 0)
            {
                var l = linked ? a.LinkedTargets : a.Targets;
                return l != null ? new List<Target>(l) : new List<Target>();
            }
            if (a.Targets2 != null && a.Targets2.Count > 0) return new List<Target>(a.Targets2);
            var single = new List<Target>();
            if (!a.Target2.IsNone) single.Add(a.Target2);
            return single;
        }

        /// <summary>反応を解決する（単独・連動共通）。残響消費→効果解決→死亡判定→誘発→融合度上昇の順。</summary>
        void DoReact(int player, CardColor a, CardColor b, GameAction act, bool linked, CardColor cardColor)
        {
            var r = Reactions.Get(a, b);
            if (r == null) return;
            var p = State.Players[player];
            // 残響消費（宣言時の対象存在確認は Check 済み）
            if (linked)
            {
                var other = cardColor == a ? b : a;
                ConsumeResonance(player, 1, (int)other);
            }
            else
            {
                ConsumeResonance(player, 1, (int)a);
                ConsumeResonance(player, 1, (int)b);
            }
            Emit(new GameEvent { Type = EventType.ReactionDeclared, Player = player, DefId = r.Id, Value = (int)a, Value2 = (int)b,
                Message = PlayerNames[player] + "：反応「" + r.Name + "」を発動" });
            chainCount = 0;
            lastDiscardSucceeded = false;
            lastDamageDealtTotal = 0;

            // スロット対象の確定（無効な対象は選び直す）
            var slotTargets = new List<Target>[r.Slots.Count];
            bool mainFailed = false;
            for (int i = 0; i < r.Slots.Count; i++)
            {
                var chosen = SlotTargets(act, i, linked);
                var valid = GetValidReactionTargets(player, r, i, i > 0 ? slotTargets[0] : null);
                var resolved = new List<Target>();
                foreach (var t in chosen)
                {
                    foreach (var v in valid)
                        if (v.SameAs(t) && resolved.Count < r.Slots[i].Max && !ContainsTarget(resolved, t)) { resolved.Add(t); break; }
                }
                // MC-20261215-05: 「最大 N 体まで」のスロットでプレイヤーが明示的に 0 体を選んだ場合は、そのスロットの対象節を使わない
                bool declined = act.ReactTargetsExplicit && r.Slots[i].UpTo && chosen.Count == 0;
                if (resolved.Count == 0 && valid.Count > 0 && r.Slots[i].Main && !declined)
                {
                    // 選び直し（決定的に先頭から）
                    foreach (var v in valid)
                    {
                        if (resolved.Count >= r.Slots[i].Max) break;
                        resolved.Add(v);
                    }
                }
                slotTargets[i] = resolved;
                if (r.Slots[i].Main && resolved.Count == 0 && !declined) mainFailed = true;
            }
            if (r.RequiresEnemyUnit && State.Opponent(player).Battle.Count == 0) mainFailed = true;
            if (r.RequiresHand && p.Hand.Count == 0) mainFailed = true;

            foreach (var step in r.Steps)
            {
                if (State.IsOver) break;
                if (mainFailed && !step.Independent) continue;
                if (step.RequiresDiscard && !lastDiscardSucceeded) continue;
                ResolveReactionStep(player, r, step, slotTargets, act);
                StateCheck();
            }
            // 融合度上昇（各プレイヤー 1 ターン最大 +1）。ReactionResolved の Value は上昇後のゲージ値
            // （BoardMirror がイベントだけで状態を再現できるよう、確定した値を載せる）。
            if (!p.FusionRoseThisTurn && State.FusionGauge < State.Config.MaxFusionGauge)
            {
                p.FusionRoseThisTurn = true;
                var before = State.Stage;
                State.FusionGauge++;
                if (State.FusionGauge == 12) State.SingularityFromTurn = State.TurnNumber + 4;
                if (State.Stage != before)
                {
                    Emit(new GameEvent { Type = EventType.FusionStageChanged, Value = (int)State.Stage, Value2 = State.FusionGauge,
                        Message = "境界融合が「" + StageName(State.Stage) + "」に到達した" });
                    RefreshFusionBuffs();
                }
            }
            Emit(new GameEvent { Type = EventType.ReactionResolved, Player = player, DefId = r.Id, Value = State.FusionGauge,
                Message = "反応「" + r.Name + "」が解決した" });
            ProcessTriggers();
            if (State.IsOver) return;
            // 反応解決時トリガー
            foreach (var u in new List<CardInstance>(p.Battle))
                foreach (var e in u.Def.Effects)
                    if (e.Trigger == Trigger.OnReactionResolved)
                    {
                        EnqueueTrigger(player, u.Id, u.Def, Trigger.OnReactionResolved);
                        break;
                    }
            ProcessTriggers();
        }

        static bool ContainsTarget(List<Target> list, Target t)
        {
            foreach (var x in list) if (x.SameAs(t)) return true;
            return false;
        }

        static string StageName(FusionStage s)
        {
            switch (s)
            {
                case FusionStage.Contact: return "接触";
                case FusionStage.Crossing: return "交錯";
                case FusionStage.Fusion: return "融合";
                case FusionStage.Singularity: return "特異点";
                default: return "無";
            }
        }

        void ResolveReactionStep(int player, ReactionDefinition r, ReactionStep step, List<Target>[] slotTargets, GameAction act)
        {
            var p = State.Players[player];
            var opp = State.Opponent(player);
            var targets = step.Slot >= 0 && step.Slot < slotTargets.Length ? slotTargets[step.Slot] : new List<Target>();
            switch (step.Kind)
            {
                case ReactionStepKind.Damage:
                    foreach (var t in targets)
                    {
                        var u = State.FindOnBattle(t.UnitId);
                        if (u != null) DamageUnit(u, step.Amount);
                    }
                    break;
                case ReactionStepKind.DamageAllEnemy:
                    {
                        int total = 0;
                        foreach (var u in new List<CardInstance>(opp.Battle)) total += DamageUnit(u, step.Amount);
                        lastDamageDealtTotal = total;
                    }
                    break;
                case ReactionStepKind.HealUnit:
                    {
                        int amount = step.HealByDamageDealt ? Math.Min(step.Amount, lastDamageDealtTotal) : step.Amount;
                        foreach (var t in targets)
                        {
                            var u = State.FindOnBattle(t.UnitId);
                            if (u != null) HealUnit(u, amount);
                        }
                    }
                    break;
                case ReactionStepKind.Buff:
                    foreach (var t in targets)
                    {
                        var u = State.FindOnBattle(t.UnitId);
                        if (u != null) BuffUnitReaction(u, step.Amount, step.Amount2);
                    }
                    break;
                case ReactionStepKind.Debuff:
                    foreach (var t in targets)
                    {
                        var u = State.FindOnBattle(t.UnitId);
                        if (u != null) BuffUnit(u, -step.Amount, -step.Amount2, DurationKind.UntilTurnEnd, EffectOrigin.Reaction);
                    }
                    break;
                case ReactionStepKind.Draw:
                    for (int i = 0; i < step.Amount; i++)
                        if (!DrawCard(player, true)) break;
                    break;
                case ReactionStepKind.DiscardSelf:
                    {
                        lastDiscardSucceeded = false;
                        for (int i = 0; i < step.Amount; i++)
                        {
                            CardInstance dc = null;
                            if (act.DiscardId > 0) dc = FindIn(p.Hand, act.DiscardId);
                            if (dc == null)
                            {
                                foreach (var c in p.Hand)
                                    if (dc == null || c.Def.Cost < dc.Def.Cost || (c.Def.Cost == dc.Def.Cost && c.Id < dc.Id)) dc = c;
                            }
                            if (dc == null) break;
                            DiscardFromHand(p, dc, 0, false);
                            lastDiscardSucceeded = true;
                        }
                    }
                    break;
                case ReactionStepKind.PutHandToDeckBottom:
                    {
                        lastDiscardSucceeded = false;
                        for (int i = 0; i < step.Amount; i++)
                        {
                            CardInstance dc = null;
                            if (act.DiscardId > 0) dc = FindIn(p.Hand, act.DiscardId);
                            if (dc == null)
                            {
                                foreach (var c in p.Hand)
                                    if (dc == null || c.Def.Cost < dc.Def.Cost || (c.Def.Cost == dc.Def.Cost && c.Id < dc.Id)) dc = c;
                            }
                            if (dc == null) break;
                            p.Hand.Remove(dc);
                            dc.Revealed = false;
                            dc.Zone = Zone.Deck;
                            p.Deck.Add(dc);
                            Emit(new GameEvent { Type = EventType.CardToDeckBottom, Player = player, CardId = dc.Id, DefId = dc.Def.Id, Message = PlayerNames[player] + "：" + dc.Def.Name + "を山札の下に置いた" });
                            lastDiscardSucceeded = true;
                        }
                    }
                    break;
                case ReactionStepKind.ExtraAction:
                    foreach (var t in targets)
                    {
                        var u = State.FindOnBattle(t.UnitId);
                        if (u != null) GrantExtraAction(u, EffectOrigin.Reaction);
                    }
                    break;
                case ReactionStepKind.GrantProtection:
                    foreach (var t in targets) { var u = State.FindOnBattle(t.UnitId); if (u != null) GrantKeyword(u, Keyword.Protection); }
                    break;
                case ReactionStepKind.GrantEvasion:
                    foreach (var t in targets) { var u = State.FindOnBattle(t.UnitId); if (u != null) GrantKeyword(u, Keyword.Evasion); }
                    break;
                case ReactionStepKind.GrantStealth:
                    foreach (var t in targets) { var u = State.FindOnBattle(t.UnitId); if (u != null) GrantKeyword(u, Keyword.Stealth); }
                    break;
                case ReactionStepKind.GrantReduction:
                    foreach (var t in targets) { var u = State.FindOnBattle(t.UnitId); if (u != null) GrantReduction(u, step.Amount); }
                    break;
                case ReactionStepKind.Delay:
                    foreach (var t in targets) { var u = State.FindOnBattle(t.UnitId); if (u != null) ApplyDelay(u); }
                    break;
                case ReactionStepKind.RevealHand:
                    RevealOpponentHand(player, step.Amount);
                    break;
                case ReactionStepKind.SelfDamage:
                    DamagePlayer(player, step.Amount, player, EffectOrigin.Reaction);
                    break;
                case ReactionStepKind.DeathWatchDraw:
                    foreach (var t in targets) { var u = State.FindOnBattle(t.UnitId); if (u != null) u.DeathWatchDraw = true; }
                    break;
                case ReactionStepKind.AttackPlayerBonus:
                    foreach (var t in targets) { var u = State.FindOnBattle(t.UnitId); if (u != null) u.AttackPlayerBonus += step.Amount; }
                    break;
                case ReactionStepKind.ReviveToHand:
                    if (p.ReactionReviveUsed >= Rules.ReactionReviveCap) break;
                    foreach (var t in targets)
                    {
                        var g = FindIn(p.Graveyard, t.UnitId);
                        if (g != null) { ReviveToHand(p, g, step.Amount); p.ReactionReviveUsed++; }
                    }
                    break;
            }
        }

        /// <summary>反応由来の強化（総量上限 +6/+6・同一ユニット +4/+4 で部分解決）。</summary>
        void BuffUnitReaction(CardInstance u, int atk, int hp)
        {
            var p = State.Players[u.Owner];
            int a = atk, h = hp;
            if (a > 0)
            {
                a = Math.Min(a, Rules.ReactionBuffCapTotal - p.ReactionBuffAtkUsed);
                a = Math.Min(a, Rules.ReactionBuffCapPerUnit - u.ReactionAtkBuff);
                if (a < 0) a = 0;
            }
            if (h > 0)
            {
                h = Math.Min(h, Rules.ReactionBuffCapTotal - p.ReactionBuffHpUsed);
                h = Math.Min(h, Rules.ReactionBuffCapPerUnit - u.ReactionHpBuff);
                if (h < 0) h = 0;
            }
            if (a == 0 && h == 0) return;
            if (a > 0) { p.ReactionBuffAtkUsed += a; u.ReactionAtkBuff += a; }
            if (h > 0) { p.ReactionBuffHpUsed += h; u.ReactionHpBuff += h; }
            BuffUnit(u, a, h, DurationKind.UntilTurnEnd, EffectOrigin.Reaction);
        }

        // ------------------------------------------------------------------ 戦闘・ダメージ

        void DoAttack(int player, int attackerId, Target t)
        {
            var me = State.Players[player];
            var opp = State.Opponent(player);
            var a = FindIn(me.Battle, attackerId);
            a.ActionsUsed++;
            a.Tapped = a.ActionsUsed >= (a.ExtraActionUsed ? 2 : 1);
            Emit(new GameEvent { Type = EventType.Attack, Player = player, SourceId = a.Id, DefId = a.Def.Id, Target = t,
                Message = PlayerNames[player] + "：" + a.Def.Name + "で" + TargetName(t) + "を攻撃" });

            chainCount = 0;
            // 攻撃時トリガー（ダメージ解決の前）
            foreach (var e in a.Def.Effects)
                if (e.Trigger == Trigger.OnAttack)
                {
                    EnqueueTrigger(player, a.Id, a.Def, Trigger.OnAttack);
                    break;
                }
            ProcessTriggers();
            if (State.IsOver) return;
            a = FindIn(me.Battle, attackerId);
            if (a == null) return; // 攻撃時効果で場を離れた

            int atk = a.Atk;
            // 炎上連撃「そのユニットの攻撃は相手本体にも1ダメージ」。攻撃先が本体でもユニットでも足す（MC-20261231-02）。反応の本体ダメージの上限（1ターン3点）に数える
            int bonus = Math.Min(a.AttackPlayerBonus, Math.Max(0, Rules.ReactionDirectDamageCap - me.ReactionDirectDamageUsed));
            if (t.Kind == TargetKind.Player)
            {
                int dealt = DamagePlayer(opp.Index, atk + bonus, player, EffectOrigin.Card);
                if (bonus > 0) me.ReactionDirectDamageUsed += Math.Min(bonus, dealt);
                if (a.Has(Keyword.Lifesteal) && dealt > 0) HealPlayer(player, dealt);
            }
            else
            {
                var d = FindIn(opp.Battle, t.UnitId);
                if (d == null) { StateCheck(); ProcessTriggers(); return; }
                int healthBefore = d.Health;
                int datk = d.Atk;
                int dealtToDef = DamageUnit(d, atk);
                int dealtToAtk = DamageUnit(a, datk);
                if (a.Has(Keyword.Pierce))
                {
                    int excess = dealtToDef - healthBefore;
                    if (excess > 0) DamagePlayer(opp.Index, excess, player, EffectOrigin.Card);
                }
                int bonusDealt = DamagePlayer(opp.Index, bonus, player, EffectOrigin.Reaction);
                me.ReactionDirectDamageUsed += bonusDealt;
                // 吸収は、本体への攻撃と同じく、このユニットの攻撃で実際に与えたダメージの合計で数える
                if (a.Has(Keyword.Lifesteal) && dealtToDef + bonusDealt > 0) HealPlayer(player, dealtToDef + bonusDealt);
                if (d.Has(Keyword.Lifesteal) && dealtToAtk > 0) HealPlayer(opp.Index, dealtToAtk);
            }
            StateCheck();
            ProcessTriggers();
        }

        /// <summary>ユニットへダメージを与える。戻り値は実際に与えたダメージ（回避・軽減の適用後）。</summary>
        int DamageUnit(CardInstance u, int amount)
        {
            if (u == null || amount <= 0) return 0;
            if (u.EvasionCharges > 0)
            {
                u.EvasionCharges--;
                Emit(new GameEvent { Type = EventType.DamageEvaded, Player = u.Owner, CardId = u.Id, DefId = u.Def.Id, Message = u.Def.Name + "は回避でダメージを無効化した" });
                return 0;
            }
            int red = u.Reduction;
            if (red > 0)
            {
                Emit(new GameEvent { Type = EventType.DamageReduced, Player = u.Owner, CardId = u.Id, DefId = u.Def.Id, Amount = Math.Min(red, amount), Value = u.Health, Extra = u.MaxHp,
                    Message = u.Def.Name + "は軽減" + red + "でダメージを軽減" });
                amount -= red;
                if (amount <= 0) return 0;
            }
            u.Damage += amount;
            Emit(new GameEvent { Type = EventType.UnitDamaged, Player = u.Owner, CardId = u.Id, DefId = u.Def.Id, Amount = amount, Value = u.Health, Extra = u.MaxHp });
            return amount;
        }

        int DamagePlayer(int p, int amount, int source, EffectOrigin origin)
        {
            if (amount <= 0) return 0;
            var ps = State.Players[p];
            ps.Life -= amount;
            if (source >= 0 && source != p) State.Players[source].DamageDealt += amount;
            Emit(new GameEvent { Type = EventType.PlayerDamaged, Player = p, Amount = amount, Value = ps.Life,
                Message = PlayerNames[p] + "に" + amount + "ダメージ（ライフ " + Math.Max(0, ps.Life) + "）" });
            return amount;
        }

        void HealPlayer(int p, int amount)
        {
            if (amount <= 0) return;
            var ps = State.Players[p];
            ps.Life += amount; // ライフ上限は設けない
            Emit(new GameEvent { Type = EventType.PlayerHealed, Player = p, Amount = amount, Value = ps.Life,
                Message = PlayerNames[p] + "のライフが" + amount + "回復（ライフ " + ps.Life + "）" });
        }

        void HealUnit(CardInstance u, int amount)
        {
            if (u == null || amount <= 0) return;
            int healed = Math.Min(amount, u.Damage);
            if (healed <= 0) return;
            u.Damage -= healed;
            Emit(new GameEvent { Type = EventType.UnitHealed, Player = u.Owner, CardId = u.Id, DefId = u.Def.Id, Amount = healed, Value = u.Health, Extra = u.MaxHp,
                Message = u.Def.Name + "が" + healed + "回復" });
        }

        void BuffUnit(CardInstance u, int atk, int hp, DurationKind duration, EffectOrigin origin)
        {
            if (u == null) return;
            if (duration == DurationKind.Permanent)
            {
                u.AtkBuff += atk; u.HpBuff += hp;
            }
            else
            {
                u.Buffs.Add(new BuffEntry { Atk = atk, Hp = hp, Duration = duration, Origin = origin, ExpiresAtTurn = State.TurnNumber + 2 });
            }
            Emit(BuffEvent(u, atk));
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
            u.Zone = Zone.Hand;
            owner.Hand.Add(u);
            Emit(new GameEvent { Type = EventType.UnitBounced, Player = u.Owner, CardId = u.Id, DefId = u.Def.Id, Value = 1, Extra = u.CostReductionThisTurn, Message = u.Def.Name + "は手札に戻った" });
        }

        /// <summary>カードを引く。山札が空なら敗北判定待ちにして false を返す。</summary>
        bool DrawCard(int player, bool emitLog)
        {
            var p = State.Players[player];
            if (p.Deck.Count == 0)
            {
                p.DeckOutPending = true;
                return false;
            }
            var c = p.Deck[0];
            p.Deck.RemoveAt(0);
            c.Zone = Zone.Hand;
            p.Hand.Add(c);
            Emit(new GameEvent { Type = EventType.CardDrawn, Player = player, CardId = c.Id, DefId = c.Def.Id, Extra = c.CostReductionThisTurn });
            return true;
        }

        // ------------------------------------------------------------------ ターン進行

        void DoEndTurn()
        {
            int p = State.Active;
            Emit(new GameEvent { Type = EventType.TurnEnded, Player = p });
            // 終了フェーズ：ターン終了までの修正の消滅 → 死亡判定 → 誘発
            foreach (var pl in State.Players)
            {
                foreach (var u in pl.Battle)
                {
                    int ba = u.Atk, bh = u.Health, bm = u.MaxHp; long bk = TempKey(u);
                    u.Buffs.RemoveAll(b => b.Duration == DurationKind.UntilTurnEnd);
                    u.DeathWatchDraw = false;
                    u.AttackPlayerBonus = 0;
                    EmitBuffIfChanged(u, ba, bh, bm, bk);
                }
                foreach (var c in pl.Hand) c.CostReductionThisTurn = 0;
            }
            StateCheck();
            ProcessTriggers();
            if (State.IsOver) return;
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
            // 持続効果の解除（次の自ターン開始まで）
            foreach (var u in p.Battle)
            {
                int ba = u.Atk, bh = u.Health, bm = u.MaxHp; long bk = TempKey(u);
                u.Buffs.RemoveAll(b => b.Duration == DurationKind.UntilNextTurnStart);
                u.GrantedProtection = false;
                u.GrantedStealth = false;
                u.EvasionCharges = 0;
                u.GrantedReduction = 0;
                if (u.DelayedUntilTurn != s.TurnNumber) u.DelayStreak = 0;
                EmitBuffIfChanged(u, ba, bh, bm, bk);
            }
            // カウンタのリセット
            p.ChargesUsed = 0;
            p.ChargeAllowance = 1;
            p.EffectGenUsedThisTurn = 0;
            p.UsedGenKeys.Clear();
            p.BoostPlacedThisTurn = 0;
            p.ReactionBuffAtkUsed = 0;
            p.ReactionBuffHpUsed = 0;
            p.ReactionExtraActionsUsed = 0;
            p.ReactionHandInterferenceUsed = 0;
            p.ReactionReviveUsed = 0;
            p.ReactionDirectDamageUsed = 0;
            p.FusionRoseThisTurn = false;
            p.ContactDiscountUsed = false;
            p.ContactSubstituteUsed = false;
            p.Plays.Clear();
            p.ChargedFactions.Clear();
            p.SynergyQueue.Clear();
            p.ContactCandidates.Clear();
            p.Synergies.Clear();
            p.ResolvingFactions.Clear();
            Emit(new GameEvent { Type = EventType.ChargeAllowanceChanged, Player = p.Index, Value = 1, Value2 = 0 });
            foreach (var e in p.Energy) e.Tapped = false;
            foreach (var u in p.Battle)
            {
                u.Tapped = false; u.Sick = false; u.ActionsUsed = 0; u.ExtraActionUsed = false;
                u.ReactionAtkBuff = 0; u.ReactionHpBuff = 0;
            }
            Emit(new GameEvent { Type = EventType.TurnStarted, Player = p.Index, Value = s.TurnNumber, Value2 = s.PlayerTurnOf(p.Index),
                Message = "―― " + PlayerNames[p.Index] + "のターン（" + s.PlayerTurnOf(p.Index) + "ターン目）――" });
            Emit(new GameEvent { Type = EventType.Untapped, Player = p.Index });
            // MC-20261223-08: 「次の自ターン開始まで」の体力修正（パラディンのシナジー）が切れて倒れるユニットの死亡判定。
            // ターン終了時の「修正の消滅 → 死亡判定」と同じ。誘発は開始フェーズの最後にまとめて処理する。
            StateCheck();
            if (s.IsOver) return;

            // 特異点の決着圧（到達から 2 ラウンド後）
            if (s.SingularityFromTurn > 0 && s.TurnNumber >= s.SingularityFromTurn)
            {
                foreach (var u in p.Battle)
                {
                    int ba = u.Atk, bh = u.Health, bm = u.MaxHp; long bk = TempKey(u);
                    u.Buffs.Add(new BuffEntry { Atk = 1, Hp = 0, Duration = DurationKind.UntilTurnEnd, Origin = EffectOrigin.Stage, StageBuff = true });
                    EmitBuffIfChanged(u, ba, bh, bm, bk);
                }
            }

            // ドロー（先攻 1 ターン目はなし）
            if (s.TurnNumber > 1)
            {
                if (!DrawCard(p.Index, true))
                {
                    StateCheck();
                    return;
                }
            }
            // 先攻補償 C1（2026-12-17 裁定）: 後攻は自分の第 1 ターン（通算 2 手番目）に、通常ドローの直後で
            // 交錯の選択・開始時誘発より前に、追加で 1 枚引く。通常ドローと同じ経路（山札切れは敗北）。
            if (p.Index != s.FirstPlayer && s.PlayerTurnOf(p.Index) == 1)
            {
                if (!DrawCard(p.Index, true))
                {
                    StateCheck();
                    return;
                }
            }
            // 交錯の選択
            if (s.Stage >= FusionStage.Crossing && s.Config.FusionPoolIds.Count > 0)
            {
                OfferDraft(p.Index);
                if (s.Pending.Kind == PendingChoiceKind.Draft) return;
            }
            // ターン開始時トリガー
            foreach (var u in new List<CardInstance>(p.Battle))
                foreach (var e in u.Def.Effects)
                    if (e.Trigger == Trigger.OnTurnStart)
                    {
                        EnqueueTrigger(p.Index, u.Id, u.Def, Trigger.OnTurnStart);
                        break;
                    }
            ProcessTriggers();
        }

        void OfferDraft(int player)
        {
            var pool = State.Config.FusionPoolIds;
            if (pool.Count == 0) return;
            var offered = new List<string>();
            var idxs = new List<int>();
            for (int i = 0; i < pool.Count; i++) idxs.Add(i);
            int n = Math.Min(2, pool.Count);
            for (int i = 0; i < n; i++)
            {
                int j = State.NextRandom(idxs.Count);
                offered.Add(pool[idxs[j]]);
                idxs.RemoveAt(j);
            }
            State.Pending = new PendingChoice { Kind = PendingChoiceKind.Draft, Player = player, OfferedDefIds = offered };
            Emit(new GameEvent { Type = EventType.DraftOffered, Player = player, Message = PlayerNames[player] + "：交錯の融合カードを選んでください（" + DraftOfferText(offered) + "）" });
            Emit(new GameEvent { Type = EventType.PendingChoiceRequired, Player = player, Value = (int)PendingChoiceKind.Draft });
        }

        /// <summary>交錯の提示カードをログ用のカード名（「名前」 / 「名前」）にする（MC-20261216-07：内部 ID を出さない）。</summary>
        public static string DraftOfferText(IList<string> defIds)
        {
            var names = new List<string>();
            foreach (var id in defIds)
                names.Add("「" + (CardDatabase.Exists(id) ? CardDatabase.Get(id).Name : id) + "」");
            return string.Join(" / ", names.ToArray());
        }

        FailReason DoChooseDraft(GameAction a)
        {
            var s = State;
            if (a.DraftDefId == null || !s.Pending.OfferedDefIds.Contains(a.DraftDefId)) return FailReason.InvalidTarget;
            var p = s.Players[a.Player];
            var c = new CardInstance { Id = s.NextInstanceId++, Def = CardDatabase.Get(a.DraftDefId), Owner = a.Player, Zone = Zone.Hand };
            p.Hand.Add(c);
            Emit(new GameEvent { Type = EventType.DraftChosen, Player = a.Player, CardId = c.Id, DefId = c.Def.Id, Extra = c.CostReductionThisTurn, Message = PlayerNames[a.Player] + "：融合カード「" + c.Def.Name + "」を選んだ" });
            s.Pending = new PendingChoice();
            // ターン開始時トリガーの続き
            foreach (var u in new List<CardInstance>(p.Battle))
                foreach (var e in u.Def.Effects)
                    if (e.Trigger == Trigger.OnTurnStart)
                    {
                        EnqueueTrigger(a.Player, u.Id, u.Def, Trigger.OnTurnStart);
                        break;
                    }
            ProcessTriggers();
            return FailReason.None;
        }

        /// <summary>融合ユニットへの +1/+1（段階「融合」）を貼り直す。</summary>
        void RefreshFusionBuffs()
        {
            bool active = State.Stage >= FusionStage.Fusion;
            foreach (var pl in State.Players)
            {
                foreach (var u in pl.Battle)
                {
                    int ba = u.Atk, bh = u.Health, bm = u.MaxHp; long bk = TempKey(u);
                    u.Buffs.RemoveAll(b => b.StageBuff && b.Duration == DurationKind.Permanent);
                    if (active && (u.Def.IsMultiFaction || u.Def.IsFusionCard))
                        u.Buffs.Add(new BuffEntry { Atk = 1, Hp = 1, Duration = DurationKind.Permanent, Origin = EffectOrigin.Stage, StageBuff = true });
                    EmitBuffIfChanged(u, ba, bh, bm, bk);
                }
            }
        }

        /// <summary>ステータスが変わった場合に UnitBuffed を発行する（持続効果の消滅・段階効果の貼り直し用）。</summary>
        void EmitBuffIfChanged(CardInstance u, int beforeAtk, int beforeHealth, int beforeMaxHp, long beforeKey)
        {
            if (u.Atk == beforeAtk && u.Health == beforeHealth && u.MaxHp == beforeMaxHp && TempKey(u) == beforeKey) return;
            Emit(BuffEvent(u, u.Atk - beforeAtk));
        }

        /// <summary>持続区分ごとの一時修正の鍵（変化の検出用）。</summary>
        static long TempKey(CardInstance u)
        {
            long k = 0;
            k = k * 1024 + 512 + u.TempAtk(DurationKind.UntilTurnEnd);
            k = k * 1024 + 512 + u.TempHp(DurationKind.UntilTurnEnd);
            k = k * 1024 + 512 + u.TempAtk(DurationKind.UntilNextTurnStart);
            k = k * 1024 + 512 + u.TempHp(DurationKind.UntilNextTurnStart);
            return k;
        }

        /// <summary>UnitBuffed（事後の値と、持続区分ごとの一時修正の内訳を持つ）。</summary>
        static GameEvent BuffEvent(CardInstance u, int amount)
        {
            return new GameEvent { Type = EventType.UnitBuffed, Player = u.Owner, CardId = u.Id, DefId = u.Def.Id, Amount = amount, Value = u.Atk, Value2 = u.Health, Extra = u.MaxHp,
                TurnEndAtk = u.TempAtk(DurationKind.UntilTurnEnd), TurnEndHp = u.TempHp(DurationKind.UntilTurnEnd),
                NextTurnAtk = u.TempAtk(DurationKind.UntilNextTurnStart), NextTurnHp = u.TempHp(DurationKind.UntilNextTurnStart) };
        }

        // ------------------------------------------------------------------ 状態チェック

        /// <summary>死亡判定 → 勝敗判定 → 誘発効果をキューへ。</summary>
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

            // 勝敗判定（ライフ・山札切れ。同時は引き分け）
            bool lose0 = State.Players[0].Life <= 0 || State.Players[0].DeckOutPending;
            bool lose1 = State.Players[1].Life <= 0 || State.Players[1].DeckOutPending;
            if (lose0 && lose1) { EndGame(-1, GameOverReason.Draw); return; }
            if (lose0) { EndGame(1, State.Players[0].DeckOutPending ? GameOverReason.DeckOut : GameOverReason.LifeZero); return; }
            if (lose1) { EndGame(0, State.Players[1].DeckOutPending ? GameOverReason.DeckOut : GameOverReason.LifeZero); return; }

            // 死亡監視（このターン中に死亡したら引く）は同時死亡でも 1 回
            var watchOwners = new HashSet<int>();
            foreach (var u in dead)
            {
                if (u.DeathWatchDraw) watchOwners.Add(1 - u.Owner);
                u.DeathWatchDraw = false;
            }
            foreach (var owner in watchOwners) DrawCard(owner, true);

            // 破壊時・死亡監視トリガー
            foreach (var u in dead)
            {
                foreach (var e in u.Def.Effects)
                    if (e.Trigger == Trigger.OnDestroy)
                    {
                        EnqueueTrigger(u.Owner, u.Id, u.Def, Trigger.OnDestroy);
                        break;
                    }
            }
            if (dead.Count > 0)
            {
                foreach (var pl in State.Players)
                    foreach (var u in pl.Battle)
                        foreach (var e in u.Def.Effects)
                            if (e.Trigger == Trigger.OnDeathWatch)
                            {
                                EnqueueTrigger(u.Owner, u.Id, u.Def, Trigger.OnDeathWatch, dead[0].Id);
                                break;
                            }
            }
            RefreshFusionBuffs();
        }

        void EndGame(int winner, GameOverReason reason)
        {
            if (State.IsOver) return;
            State.IsOver = true;
            State.Winner = winner;
            State.OverReason = reason;
            State.TriggerQueue.Clear();
            workQueue.Clear();
            string msg = winner < 0 ? "引き分け" : PlayerNames[winner] + "の勝利";
            Emit(new GameEvent { Type = EventType.GameOver, Player = winner, Value = (int)reason, Message = "ゲーム終了：" + msg + "（" + ReasonText(reason) + "）" });
        }

        public static string ReasonText(GameOverReason r)
        {
            switch (r)
            {
                case GameOverReason.LifeZero: return "ライフが0になった";
                case GameOverReason.DeckOut: return "山札切れ";
                case GameOverReason.Draw: return "同時に敗北条件を満たした";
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
