using System.Collections.Generic;

namespace MiraesChronicle.Core.Interaction
{
    /// <summary>
    /// 入力状態。既存の値は変えない（MC-20261215-02 で選択待ち・反応の状態を末尾に追加）。
    /// </summary>
    public enum UiState
    {
        Idle, CardMenu, Targeting, AttackSelect, Busy, CpuTurn, GameOver,
        // MC-20261215-02
        Mulligan,      // マリガン（手札から任意枚数を選んで引き直す）
        ChargeColor,   // 複合属性カードのチャージ属性（＝生成属性）の選択
        ChargeErase,   // チャージで残響が上限を超えるときの消去選択
        PendingErase,  // 効果生成で残響が上限を超えたときの消去選択（エンジンの選択待ち）
        Draft,         // 交錯：提示 2 枚から 1 枚を選ぶ（エンジンの選択待ち）
        TriggerOrder,  // 同時誘発の処理順序（エンジンの選択待ち）
        DiscardChoice, // 手札破壊（相手選択）で自分の手札から捨てるカードを選ぶ（エンジンの選択待ち）
        ReactMenu,     // 単独反応の候補一覧
        ReactTarget,   // 反応のスロット対象の選択
        LinkMenu,      // カード連動反応の候補一覧
        // MC-20261215-05
        OwnDiscard,    // 自分が選ぶ「手札を捨てる／山札の下に置く」効果（反応・カード）の対象カードの選択（確定前は戻れる）
        Contact,
        Synergy,       // MC-20261223-08: 勢力シナジーの選択（アビス＝戻す手札、ノマド＝残響の消費、ゲート＝対象）
    }

    /// <summary>選択肢 1 件（ボタン 1 つ分）。Action はエンジンの合法手列挙（GetLegalActions）から取ったもの。</summary>
    public sealed class ChoiceOption
    {
        public string Label = "";
        /// <summary>補足（反応の効果の要約・選べない理由など）。</summary>
        public string Detail = "";
        public bool Enabled = true;
        public GameAction Action;
        public CardColor Color = CardColor.Neutral;
        /// <summary>2 つ目の属性（反応・連動の属性ペア表示用）。</summary>
        public CardColor Color2 = CardColor.Neutral;
        public string DefId;
        public int CardId;
        public Target Target = Target.None;
        public ReactionDefinition Reaction;
        /// <summary>反応の分類アイコン（Rules.ReactionCategory）。</summary>
        public string Category;
    }

    /// <summary>
    /// 人間プレイヤーの入力状態遷移（仕様 §14 / レビュー C の U-01）。UnityEngine 非依存で dotnet テスト可能。
    /// 各操作メソッドは、エンジンへ送るべきアクションがあれば返す（その時点で Busy になる）。
    /// View はアクションを Apply してイベント演出を終えたら Sync() を呼ぶ。
    /// MC-20261215-02: マリガン・選択待ち（残響消去・交錯・誘発順序・手札破壊の相手選択）・チャージ属性・反応宣言に対応。
    /// 選択肢と合否はすべてエンジン（GetLegalActions・Check*・GetValid*Targets）から取り、ここでは合法性を判定し直さない。
    /// 選択待ちの種類はエンジンの State.Pending から決め、UI 独自の進行状態を持たない（持つのは確定前の選びかけだけ）。
    /// </summary>
    public sealed class InteractionStateMachine
    {
        readonly GameEngine engine;
        public readonly int Human;

        public UiState State { get; private set; }
        public int SelectedCard { get; private set; }
        public int SelectedAttacker { get; private set; }
        public bool TargetOptional { get; private set; }
        public List<Target> Highlights { get; private set; }
        /// <summary>直近の通知（操作できない理由など）。View が表示後に ClearToast する。</summary>
        public string Toast { get; private set; }

        // ---- MC-20261215-02: 選択の表示用
        /// <summary>今の状態の選択肢（チャージ属性・消去・交錯・誘発順序・捨てる札・反応・連動・反応の対象）。</summary>
        public List<ChoiceOption> Options { get; private set; }
        /// <summary>確定前に選んでいる選択肢（-1 = なし）。</summary>
        public int SelectedOption { get; private set; }
        /// <summary>マリガンで選べる手札（エンジンの合法手に現れるカード）。</summary>
        public List<int> MulliganCandidates { get; private set; }
        /// <summary>マリガンで戻すと選んだ手札。</summary>
        public List<int> MulliganPicks { get; private set; }
        /// <summary>対象を選んでいる反応（ReactTarget のとき）。</summary>
        public ReactionDefinition ActiveReaction { get; private set; }
        /// <summary>選んでいる反応スロットの添字。</summary>
        public int ReactSlot { get; private set; }
        /// <summary>反応がカード連動か（連動なら「反応→カードの効果」の順に解決される）。</summary>
        public bool ReactLinked { get; private set; }
        /// <summary>選んだ反応スロット対象（スロットごと）。</summary>
        public List<Target>[] ReactPicks { get; private set; }

        // ---- MC-20261215-05
        /// <summary>効果生成の消去で 2 個以上消すとき（属性を混ぜて選べる）、属性ごとに選んだ個数（CardColor の値で引く）。それ以外は null。</summary>
        public int[] ErasePicks { get; private set; }
        /// <summary>OwnDiscard の効果が「山札の下に置く」か（false = 捨てる）。</summary>
        public bool OwnDiscardToBottom { get; private set; }

        // ---- MC-20261215-07A: 捨てる札の 2 回選択
        /// <summary>OwnDiscard の選択の回数（1 = 従来の 1 回、2 = 連動反応とカードの両方で選ぶ）。OwnDiscard 以外は 0。</summary>
        public int OwnDiscardStepCount { get; private set; }
        /// <summary>OwnDiscard の今の選択が何回目か（0 = 1 回目、1 = 2 回目）。</summary>
        public int OwnDiscardStep { get; private set; }
        /// <summary>1 回目に選んだ札（2 回目の選択中だけ。それ以外は 0）。</summary>
        public int OwnDiscardFirstPick { get; private set; }
        /// <summary>1 回目の札が「山札の下に置く」か（2 回目の選択中の表示用）。</summary>
        public bool OwnDiscardFirstToBottom { get; private set; }
        /// <summary>今の選択で札を捨てる効果の出どころ（「反応「清流循環」」「知恵の大潮」など。表示用）。</summary>
        public string OwnDiscardSource { get; private set; }

        // 選びかけの合法手（連動：選んだ属性ペアの Play 合法手、単独：React 合法手）
        List<GameAction> linkedBases = new List<GameAction>();
        GameAction reactBase;
        // 選択待ちの同一性（同じ選択待ちの間は選びかけを保持する）
        string pendingStamp;
        // MC-20261215-05: 効果生成の消去（2 個以上）の合法手（ChooseErase）
        List<GameAction> eraseLegal = new List<GameAction>();
        // MC-20261215-07A: 捨てる札の選択の基になる行動と、その合法手（DiscardChosen）
        GameAction ownDiscardBase;
        List<GameAction> ownDiscardLegal = new List<GameAction>();

        public InteractionStateMachine(GameEngine engine, int human)
        {
            this.engine = engine;
            Human = human;
            Highlights = new List<Target>();
            Options = new List<ChoiceOption>();
            MulliganCandidates = new List<int>();
            MulliganPicks = new List<int>();
            SelectedOption = -1;
            Sync();
        }

        public void ClearToast() { Toast = null; }

        /// <summary>
        /// 次に行動する（入力を待つ）プレイヤー。マリガン中は未完了のプレイヤー（0 → 1 の順）、
        /// 選択待ちは選択するプレイヤー、それ以外は手番プレイヤー。決着後は -1。
        /// </summary>
        public static int NextActor(GameState s)
        {
            if (s == null || s.IsOver) return -1;
            if (s.InMulligan)
            {
                if (!s.Players[0].MulliganDone) return 0;
                if (!s.Players[1].MulliganDone) return 1;
                return s.Active;
            }
            if (s.Pending != null && s.Pending.Kind != PendingChoiceKind.None) return s.Pending.Player;
            return s.Active;
        }

        bool MyTurn { get { return !engine.State.IsOver && engine.State.Active == Human; } }
        /// <summary>通常の行動（チャージ・使用・攻撃・反応・ターン終了）ができる局面か。</summary>
        bool NormalPhase
        {
            get
            {
                var s = engine.State;
                return MyTurn && !s.InMulligan && (s.Pending == null || s.Pending.Kind == PendingChoiceKind.None);
            }
        }
        bool Interactive { get { return NormalPhase && IsNormalState(State); } }

        static bool IsNormalState(UiState s)
        {
            switch (s)
            {
                case UiState.Idle:
                case UiState.CardMenu:
                case UiState.Targeting:
                case UiState.AttackSelect:
                case UiState.ChargeColor:
                case UiState.ChargeErase:
                case UiState.ReactMenu:
                case UiState.ReactTarget:
                case UiState.LinkMenu:
                case UiState.OwnDiscard:
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>エンジンの選択待ちに対応する状態か（マリガンを含む）。</summary>
        public bool IsChoiceState
        {
            get
            {
                switch (State)
                {
                    case UiState.Mulligan:
                    case UiState.PendingErase:
                    case UiState.Draft:
                    case UiState.Contact:
                    case UiState.Synergy:
                    case UiState.TriggerOrder:
                    case UiState.DiscardChoice:
                        return true;
                    default:
                        return false;
                }
            }
        }

        /// <summary>今の状態でキャンセル（選びかけの取り消し・前の段階へ戻る）ができるか。</summary>
        public bool CanCancel
        {
            get
            {
                switch (State)
                {
                    case UiState.CardMenu:
                    case UiState.Targeting:
                    case UiState.AttackSelect:
                    case UiState.ChargeColor:
                    case UiState.ChargeErase:
                    case UiState.ReactMenu:
                    case UiState.ReactTarget:
                    case UiState.LinkMenu:
                    case UiState.OwnDiscard:
                        return true;
                    case UiState.Mulligan:
                        return MulliganPicks.Count > 0;
                    case UiState.PendingErase:
                        return ErasePicks != null ? ErasePickTotal > 0 : SelectedOption >= 0;
                    case UiState.DiscardChoice:
                    case UiState.Synergy:
                        return SelectedOption >= 0;
                    default:
                        return false; // 交錯・誘発順序は取り消せない（必ずどれかを選ぶ）
                }
            }
        }

        /// <summary>確定ボタンを押せるか。</summary>
        public bool CanConfirm
        {
            get
            {
                switch (State)
                {
                    case UiState.Mulligan: return engine.CheckMulligan(Human, MulliganPicks) == FailReason.None; // 0 枚なら「このまま」
                    case UiState.PendingErase:
                        if (ErasePicks != null) return MatchingErase().HasValue;
                        return SelectedOption >= 0 && SelectedOption < Options.Count && Options[SelectedOption].Enabled;
                    case UiState.ChargeErase:
                    case UiState.Draft:
                    case UiState.Contact:
                    case UiState.Synergy:
                    case UiState.TriggerOrder:
                    case UiState.DiscardChoice:
                    case UiState.OwnDiscard:
                        return SelectedOption >= 0 && SelectedOption < Options.Count && Options[SelectedOption].Enabled;
                    case UiState.ReactTarget:
                        if (ReactPicks == null || ReactSlot < 0 || ReactSlot >= ReactPicks.Length) return false;
                        // 「最大 N 体まで」のスロットは 0 体でも決定できる（MC-20261215-05：仕様の明確化）
                        return ReactPicks[ReactSlot].Count > 0 || ActiveReaction.Slots[ReactSlot].UpTo;
                    default: return false;
                }
            }
        }

        /// <summary>演出完了後などに呼び、エンジンの状態に合わせる。</summary>
        public void Sync()
        {
            var s = engine.State;
            if (s.IsOver) { Reset(UiState.GameOver); return; }
            int actor = NextActor(s);
            if (actor != Human)
            {
                if (State != UiState.CpuTurn) Reset(UiState.CpuTurn);
                return;
            }
            if (s.InMulligan) { EnterMulligan(); return; }
            if (s.Pending != null && s.Pending.Kind != PendingChoiceKind.None) { EnterPending(); return; }
            pendingStamp = null;
            if (!IsNormalState(State)) Reset(UiState.Idle);
        }

        /// <summary>CPU の手番の演出開始などで入力をロックする。</summary>
        public void Lock() { Reset(UiState.Busy); pendingStamp = null; }

        void Reset(UiState s)
        {
            State = s; SelectedCard = 0; SelectedAttacker = 0; TargetOptional = false; Highlights = new List<Target>();
            Options = new List<ChoiceOption>(); SelectedOption = -1;
            MulliganCandidates = new List<int>(); MulliganPicks = new List<int>();
            ActiveReaction = null; ReactSlot = -1; ReactLinked = false; ReactPicks = null;
            linkedBases = new List<GameAction>();
            reactBase = default(GameAction);
            ErasePicks = null; eraseLegal = new List<GameAction>(); OwnDiscardToBottom = false;
            OwnDiscardStepCount = 0; OwnDiscardStep = 0; OwnDiscardFirstPick = 0; OwnDiscardFirstToBottom = false; OwnDiscardSource = null;
            ownDiscardBase = default(GameAction); ownDiscardLegal = new List<GameAction>();
        }

        string Stamp()
        {
            var s = engine.State;
            return (s.InMulligan ? "M" : s.Pending.Kind.ToString()) + ":" + s.Pending.Player + ":" + s.ActionLog.Count + ":" + s.Players[Human].Hand.Count;
        }

        List<GameAction> Legal() { return engine.GetLegalActions(Human); }

        // -------------------------------------------------------------- マリガン

        void EnterMulligan()
        {
            string st = Stamp();
            if (State == UiState.Mulligan && st == pendingStamp) return;
            Reset(UiState.Mulligan);
            pendingStamp = st;
            // MC-20261215-05: 候補はエンジンの候補提示（GetMulliganCandidates）。この範囲内で選んだ組だけを確定できる
            MulliganCandidates = engine.GetMulliganCandidates(Human);
        }

        /// <summary>マリガンで戻すカードの選択を切り替える。</summary>
        public void ToggleMulligan(int cardId)
        {
            if (State != UiState.Mulligan) return;
            if (!MulliganCandidates.Contains(cardId)) return;
            if (MulliganPicks.Contains(cardId)) MulliganPicks.Remove(cardId); else MulliganPicks.Add(cardId);
        }

        public bool IsMulliganPicked(int cardId) { return State == UiState.Mulligan && MulliganPicks.Contains(cardId); }

        /// <summary>マリガンを確定する（選んだ札を山札に戻して引き直す。0 枚ならこのまま）。引き直しは 1 回だけ（エンジンが管理）。</summary>
        public GameAction? ConfirmMulligan()
        {
            if (State != UiState.Mulligan) return null;
            if (engine.CheckMulligan(Human, MulliganPicks) != FailReason.None) return null;
            return Submit(GameAction.Mulligan(Human, MulliganPicks.ToArray()));
        }

        // -------------------------------------------------------------- 選択待ち（エンジンの Pending）

        void EnterPending()
        {
            var s = engine.State;
            string st = Stamp();
            UiState target;
            switch (s.Pending.Kind)
            {
                case PendingChoiceKind.ResonanceErase: target = UiState.PendingErase; break;
                case PendingChoiceKind.Draft: target = UiState.Draft; break;
                case PendingChoiceKind.Contact: target = UiState.Contact; break;
                case PendingChoiceKind.Synergy: target = UiState.Synergy; break;
                case PendingChoiceKind.TriggerOrder: target = UiState.TriggerOrder; break;
                case PendingChoiceKind.DiscardChoice: target = UiState.DiscardChoice; break;
                default: target = UiState.Busy; break;
            }
            if (State == target && st == pendingStamp) return;
            Reset(target);
            pendingStamp = st;
            if (target == UiState.PendingErase && s.Pending.EraseCount >= 2) { EnterEraseMulti(); return; }
            foreach (var a in Legal())
            {
                var o = new ChoiceOption { Action = a };
                switch (a.Type)
                {
                    case ActionType.ChooseErase:
                        {
                            var c = a.EraseColors != null && a.EraseColors.Length > 0 ? (CardColor)a.EraseColors[0] : CardColor.Neutral;
                            o.Color = c;
                            o.Label = Rules.ColorName(c) + "の残響を" + (a.EraseColors != null ? a.EraseColors.Length : 0) + "個消す";
                        }
                        break;
                    case ActionType.ChooseDraft:
                        o.DefId = a.DraftDefId;
                        o.Label = CardDatabase.Exists(a.DraftDefId) ? CardDatabase.Get(a.DraftDefId).Name : a.DraftDefId;
                        break;
                    case ActionType.ChooseContact:
                        o.Label = a.ContactFaction == Faction.None ? "使わない" : Rules.FactionName(a.ContactFaction) + "に代用";
                        break;
                    case ActionType.ChooseSynergy:
                        SetSynergyOption(o, a, s);
                        break;
                    case ActionType.ChooseTrigger:
                        {
                            var t = a.TriggerIndex >= 0 && a.TriggerIndex < s.TriggerQueue.Count ? s.TriggerQueue[a.TriggerIndex] : null;
                            if (t != null)
                            {
                                o.DefId = t.DefId; o.CardId = t.SourceId;
                                o.Label = (CardDatabase.Exists(t.DefId) ? CardDatabase.Get(t.DefId).Name : t.DefId) + "（" + TriggerName(t.Trigger) + "）";
                            }
                            else o.Label = "誘発 " + (a.TriggerIndex + 1);
                        }
                        break;
                    case ActionType.ChooseDiscard:
                        {
                            var c = s.Find(a.DiscardId);
                            o.CardId = a.DiscardId;
                            o.DefId = c != null ? c.Def.Id : null;
                            o.Label = c != null ? c.Def.Name : "#" + a.DiscardId;
                        }
                        break;
                    default:
                        continue;
                }
                Options.Add(o);
            }
        }

        static void SetSynergyOption(ChoiceOption o, GameAction a, GameState s)
        {
            switch (s.Pending.SynergyFaction)
            {
                case Faction.Abyss:
                    var card = a.DiscardId > 0 ? s.Find(a.DiscardId) : null;
                    if (card == null) { o.Label = "手札を戻さない"; break; }
                    o.CardId = card.Id; o.DefId = card.Def.Id;
                    o.Label = card.Def.Name + "（コスト" + card.Def.Cost + "）を戻して1枚引く";
                    break;
                case Faction.Nomad:
                    if (!a.ConsumeResonance) { o.Label = "消費しない（自分を" + GameEngine.NomadHeal + "回復）"; break; }
                    o.Color = (CardColor)a.ConsumeColor;
                    o.Label = Rules.ColorName(o.Color) + "の残響を" + GameEngine.NomadResonance + "個消費して1枚引く";
                    break;
                case Faction.Gate:
                    var u = s.FindOnBattle(a.Target.UnitId);
                    o.Target = a.Target;
                    if (u == null) break;
                    o.CardId = u.Id; o.DefId = u.Def.Id;
                    bool canAttack = u.ActionsUsed < (u.ExtraActionUsed ? 2 : 1) && (!u.Sick || u.Has(Keyword.Haste)) && u.DelayedUntilTurn != s.TurnNumber;
                    o.Label = u.Def.Name + "（" + u.Atk + "/" + u.Health + (canAttack ? "" : "・このターンは攻撃できない") + "）";
                    break;
            }
        }

        // -------------------------------------------------------------- MC-20261215-05: 効果生成の消去（2 個以上・属性を混ぜて選べる）

        /// <summary>
        /// 消す個数が 2 個以上のときは、属性ごとに個数を選ぶ（選択肢は属性ごと 1 行）。選べる属性・個数と確定できる組は、
        /// エンジンの合法手（ChooseErase の組。属性を混ぜた組を含む）の範囲に限る。UI では合否を判定し直さない。
        /// </summary>
        void EnterEraseMulti()
        {
            ErasePicks = new int[Rules.ColorCount];
            foreach (var a in Legal()) if (a.Type == ActionType.ChooseErase && a.EraseColors != null) eraseLegal.Add(a);
            foreach (var c in Rules.ColorOrder)
            {
                if (EraseMaxOf(c) <= 0) continue;
                Options.Add(new ChoiceOption { Color = c });
            }
            RefreshEraseLabels();
        }

        static int CountOf(int[] colors, CardColor c)
        {
            int n = 0;
            foreach (var x in colors) if (x == (int)c) n++;
            return n;
        }

        /// <summary>合法手の組の中で、その属性を消せる最大個数。</summary>
        int EraseMaxOf(CardColor c)
        {
            int m = 0;
            foreach (var a in eraseLegal) { int n = CountOf(a.EraseColors, c); if (n > m) m = n; }
            return m;
        }

        public int ErasePickTotal { get { int n = 0; if (ErasePicks != null) foreach (var v in ErasePicks) n += v; return n; } }

        /// <summary>選んでいる個数（属性別）。消去の複数選択中でなければ 0。</summary>
        public int ErasePickCount(CardColor c) { return ErasePicks != null ? ErasePicks[(int)c] : 0; }

        /// <summary>今の選びかけを含む（各属性の個数が選んだ個数以上の）合法手の組があるか。</summary>
        bool EraseReachable(int[] picks)
        {
            foreach (var a in eraseLegal)
            {
                bool ok = true;
                foreach (var c in Rules.ColorOrder) if (CountOf(a.EraseColors, c) < picks[(int)c]) { ok = false; break; }
                if (ok) return true;
            }
            return false;
        }

        /// <summary>選びかけと完全に一致する合法手（無ければ null）。</summary>
        GameAction? MatchingErase()
        {
            if (ErasePicks == null) return null;
            foreach (var a in eraseLegal)
            {
                bool ok = a.EraseColors.Length == ErasePickTotal;
                foreach (var c in Rules.ColorOrder) if (CountOf(a.EraseColors, c) != ErasePicks[(int)c]) { ok = false; break; }
                if (ok) return a;
            }
            return null;
        }

        /// <summary>属性を 1 個足す（足せないときは、その属性を選んでいれば 1 個外す）。</summary>
        void ToggleErasePick(CardColor c)
        {
            var next = (int[])ErasePicks.Clone();
            next[(int)c]++;
            if (EraseReachable(next)) ErasePicks = next;
            else if (ErasePicks[(int)c] > 0) ErasePicks[(int)c]--;
            else Toast = "その属性はこれ以上消せません";
            RefreshEraseLabels();
        }

        void RefreshEraseLabels()
        {
            foreach (var o in Options)
            {
                int n = ErasePicks[(int)o.Color];
                o.Label = Rules.ColorName(o.Color) + "の残響を消す" + (n > 0 ? "（" + n + "個選択中）" : "");
                o.Detail = "最大" + EraseMaxOf(o.Color) + "個";
            }
        }

        static string TriggerName(Trigger t)
        {
            switch (t)
            {
                case Trigger.OnEnter: return "登場時";
                case Trigger.OnDestroy: return "破壊時";
                case Trigger.OnAttack: return "攻撃時";
                case Trigger.OnTurnStart: return "ターン開始時";
                case Trigger.OnCharge: return "チャージ時";
                case Trigger.OnReactionResolved: return "反応解決時";
                case Trigger.OnDeathWatch: return "死亡監視";
                default: return "誘発";
            }
        }

        /// <summary>選択待ちの補足（生成待ちの属性・捨てる残り枚数など）。</summary>
        public string PendingInfo()
        {
            var p = engine.State.Pending;
            switch (State)
            {
                case UiState.PendingErase:
                    return "残響が上限" + Rules.ResonanceCap + "個を超えます（生成：" + Rules.ColorName(p.PendingGenColor) + "×" + p.PendingGenAmount + "）。消す残響を" + p.EraseCount + "個選んでください"
                        + (ErasePicks != null ? "（属性を混ぜて選べます。選択中 " + ErasePickTotal + "/" + p.EraseCount + "）" : "");
                case UiState.DiscardChoice:
                    return "相手のカードの効果で手札を捨てます。捨てるカードを選んでください（残り" + p.DiscardCount + "枚）";
                case UiState.Draft:
                    return "交錯：融合カードを1枚選んで手札に加えます（選ばなかったカードはプールに戻ります）";
                case UiState.Contact: return "接触：代用する勢力を選択（各ターン1回）";
                case UiState.Synergy:
                    switch (p.SynergyFaction)
                    {
                        case Faction.Abyss: return "アビスのシナジー：手札1枚を山札の下に置き、1枚引けます（しなくてもよい）";
                        case Faction.Nomad: return "ノマドのシナジー：残響" + GameEngine.NomadResonance + "個を消費して1枚引くか、自分を" + GameEngine.NomadHeal + "回復します";
                        default: return "ゲートのシナジー：ターン終了まで+" + GameEngine.GateBuff + "/+" + GameEngine.GateBuff + "するユニットを1体選んでください";
                    }
                case UiState.TriggerOrder:
                    return "同時に誘発した効果があります。先に処理する効果を選んでください";
                default:
                    return "";
            }
        }

        /// <summary>選択肢を選ぶ。一覧から選んで次の段階へ進む状態（チャージ属性・反応・連動）では、その場で進む／送信する。</summary>
        public GameAction? ChooseOption(int index)
        {
            if (index < 0 || index >= Options.Count) return null;
            var o = Options[index];
            switch (State)
            {
                case UiState.ChargeColor:
                    return PickChargeColor(o.Color);
                case UiState.ReactMenu:
                    if (!o.Enabled) { Toast = o.Detail; return null; }
                    reactBase = o.Action;
                    return BeginReactTargeting(o.Reaction, false);
                case UiState.LinkMenu:
                    if (!o.Enabled) { Toast = o.Detail; return null; }
                    return PickLinked(o);
                case UiState.ReactTarget:
                    return ToggleReactTarget(o.Target);
                case UiState.PendingErase:
                    if (ErasePicks != null) { ToggleErasePick(o.Color); return null; }
                    if (!o.Enabled) return null;
                    SelectedOption = SelectedOption == index && CanCancelSelection ? -1 : index;
                    return null;
                case UiState.ChargeErase:
                case UiState.Draft:
                case UiState.Contact:
                case UiState.Synergy:
                case UiState.TriggerOrder:
                case UiState.DiscardChoice:
                case UiState.OwnDiscard:
                    if (!o.Enabled) return null;
                    SelectedOption = SelectedOption == index && CanCancelSelection ? -1 : index;
                    return null;
            }
            return null;
        }

        bool CanCancelSelection { get { return State != UiState.Draft && State != UiState.TriggerOrder; } }

        /// <summary>確定ボタン。</summary>
        public GameAction? Confirm()
        {
            switch (State)
            {
                case UiState.Mulligan:
                    return ConfirmMulligan();
                case UiState.PendingErase:
                    if (!CanConfirm) return null;
                    if (ErasePicks != null) return Submit(MatchingErase().Value);
                    return Submit(Options[SelectedOption].Action);
                case UiState.ChargeErase:
                case UiState.Draft:
                case UiState.Contact:
                case UiState.Synergy:
                case UiState.TriggerOrder:
                case UiState.DiscardChoice:
                    if (!CanConfirm) return null;
                    return Submit(Options[SelectedOption].Action);
                case UiState.OwnDiscard:
                    if (!CanConfirm) return null;
                    // MC-20261215-07A: 2 回選ぶ行動は、1 回目の確定で 2 回目の選択へ進む（行動はまだ送らない）
                    if (OwnDiscardStepCount == 2 && OwnDiscardStep == 0)
                    {
                        EnterOwnDiscardStep(1, Options[SelectedOption].CardId);
                        return null;
                    }
                    return Submit(Options[SelectedOption].Action);
                case UiState.ReactTarget:
                    if (!CanConfirm) return null;
                    return AdvanceReactSlot();
            }
            return null;
        }

        // -------------------------------------------------------------- 手札

        public void ClickHandCard(int cardId)
        {
            if (State == UiState.Mulligan) { ToggleMulligan(cardId); return; }
            if (State == UiState.DiscardChoice || State == UiState.OwnDiscard
                || (State == UiState.Synergy && engine.State.Pending.SynergyFaction == Faction.Abyss))
            {
                for (int i = 0; i < Options.Count; i++)
                    if (Options[i].CardId == cardId) { SelectedOption = SelectedOption == i ? -1 : i; return; }
                Toast = Rules.FailText(FailReason.InvalidTarget);
                return;
            }
            if (IsChoiceState) return;
            if (!MyTurn) { if (State == UiState.CpuTurn) Toast = Rules.FailText(FailReason.NotYourTurn); return; }
            if (!Interactive) return;
            if (State == UiState.CardMenu && SelectedCard == cardId) { Cancel(); return; }
            Reset(UiState.CardMenu);
            SelectedCard = cardId;
        }

        /// <summary>CardMenu 表示用: 「使う」の可否と理由。</summary>
        public string UseBlockReason()
        {
            if (State != UiState.CardMenu) return "";
            int shortage;
            var r = engine.CheckPlay(Human, SelectedCard, out shortage);
            if (r == FailReason.None) return null;
            var c = engine.State.Find(SelectedCard);
            return Rules.FailText(r, shortage, c != null ? c.Def.Color : CardColor.Neutral);
        }

        public string ChargeBlockReason()
        {
            if (State != UiState.CardMenu) return "";
            var r = engine.CheckCharge(Human, SelectedCard);
            return r == FailReason.None ? null : Rules.FailText(r);
        }

        public GameAction? ChooseUse()
        {
            if (State != UiState.CardMenu) return null;
            string why = UseBlockReason();
            if (why != null) { Toast = why; return null; }
            var c = engine.State.Find(SelectedCard);
            if (c.Def.PlayTargetEffect != null)
            {
                var ts = engine.GetValidTargets(Human, c.Id);
                if (ts.Count > 0)
                {
                    int id = SelectedCard;
                    Reset(UiState.Targeting);
                    SelectedCard = id;
                    TargetOptional = c.Def.Type == CardType.Unit;
                    Highlights = ts;
                    return null;
                }
                // ユニットで対象がいない場合は不発で出す
            }
            return SubmitOwnDiscard(GameAction.Play(Human, c.Id, Target.None));
        }

        /// <summary>選んでいるカードの、連動反応つきの合法手（Play かつ LinkedA ≥ 0）。</summary>
        List<GameAction> LinkedLegal(int cardId)
        {
            var list = new List<GameAction>();
            foreach (var a in Legal())
                if (a.Type == ActionType.Play && a.CardId == cardId && a.LinkedA >= 0) list.Add(a);
            return list;
        }

        /// <summary>CardMenu 表示用: 連動反応の候補（宣言できないものを含む）があるか。</summary>
        public bool HasLinkCandidates()
        {
            if (State != UiState.CardMenu) return false;
            return BuildLinkOptions().Count > 0;
        }

        List<ChoiceOption> BuildLinkOptions()
        {
            var opts = new List<ChoiceOption>();
            var c = engine.State.Find(SelectedCard);
            if (c == null || engine.CheckPlay(Human, SelectedCard) != FailReason.None) return opts;
            var legal = LinkedLegal(SelectedCard);
            var p = engine.State.Players[Human];
            foreach (var lc in Rules.NonNeutralColors)
            {
                if (!c.Def.HasColor(lc)) continue;
                foreach (var other in Rules.NonNeutralColors)
                {
                    if (p.ResonanceOf(other) < 1) continue;
                    var r = Reactions.Get(lc, other);
                    if (r == null) continue;
                    bool ok = false;
                    foreach (var a in legal) if (a.LinkedA == (int)lc && a.LinkedB == (int)other) { ok = true; break; }
                    opts.Add(new ChoiceOption
                    {
                        Label = "反応「" + r.Name + "」（カードの" + Rules.ColorName(lc) + "＋残響の" + Rules.ColorName(other) + "1個）",
                        Detail = ok ? "反応 → カードの効果 の順に解決" : NotDeclarableText,
                        Enabled = ok,
                        Color = lc, Color2 = other, Reaction = r, Category = Rules.ReactionCategory(r),
                    });
                }
            }
            return opts;
        }

        /// <summary>反応を宣言できない理由（対象不在。宣言できないので残響は消費されない）。</summary>
        public const string NotDeclarableText = "対象がいないため宣言できません（残響は消費されません）";

        /// <summary>カード連動反応の候補を開く。</summary>
        public void ChooseUseLinked()
        {
            if (State != UiState.CardMenu) return;
            string why = UseBlockReason();
            if (why != null) { Toast = why; return; }
            var opts = BuildLinkOptions();
            if (opts.Count == 0) { Toast = "連動できる反応がありません（残響が必要です）"; return; }
            int id = SelectedCard;
            Reset(UiState.LinkMenu);
            SelectedCard = id;
            Options = opts;
        }

        GameAction? PickLinked(ChoiceOption o)
        {
            linkedBases = new List<GameAction>();
            foreach (var a in LinkedLegal(SelectedCard))
                if (a.LinkedA == (int)o.Color && a.LinkedB == (int)o.Color2) linkedBases.Add(a);
            if (linkedBases.Count == 0) { Toast = NotDeclarableText; return null; }
            return BeginReactTargeting(o.Reaction, true);
        }

        public GameAction? ChooseCharge()
        {
            if (State != UiState.CardMenu) return null;
            string why = ChargeBlockReason();
            if (why != null) { Toast = why; return null; }
            var legal = new List<GameAction>();
            foreach (var a in Legal()) if (a.Type == ActionType.Charge && a.CardId == SelectedCard) legal.Add(a);
            if (legal.Count == 0) { Toast = Rules.FailText(FailReason.InvalidTarget); return null; }
            if (legal.Count == 1) return Submit(legal[0]);
            var colors = new List<CardColor>();
            foreach (var c in Rules.ColorOrder)
                foreach (var a in legal)
                    if (a.ColorChoice == (int)c) { if (!colors.Contains(c)) colors.Add(c); }
            if (colors.Count <= 1) return EnterChargeErase(legal);
            int id = SelectedCard;
            Reset(UiState.ChargeColor);
            SelectedCard = id;
            foreach (var c in colors)
                Options.Add(new ChoiceOption { Color = c, Label = Rules.ColorName(c) + "としてチャージ", Detail = Rules.ColorName(c) + "エネルギーになり、" + Rules.ColorName(c) + "の残響を生成" });
            return null;
        }

        GameAction? PickChargeColor(CardColor color)
        {
            var legal = new List<GameAction>();
            foreach (var a in Legal()) if (a.Type == ActionType.Charge && a.CardId == SelectedCard && a.ColorChoice == (int)color) legal.Add(a);
            if (legal.Count == 0) { Toast = Rules.FailText(FailReason.InvalidTarget); return null; }
            if (legal.Count == 1) return Submit(legal[0]);
            return EnterChargeErase(legal);
        }

        GameAction? EnterChargeErase(List<GameAction> legal)
        {
            int id = SelectedCard;
            Reset(UiState.ChargeErase);
            SelectedCard = id;
            foreach (var a in legal)
            {
                var ec = a.EraseColors != null && a.EraseColors.Length > 0 ? (CardColor)a.EraseColors[0] : CardColor.Neutral;
                var gc = a.ColorChoice >= 0 ? (CardColor)a.ColorChoice : CardColor.Neutral;
                Options.Add(new ChoiceOption { Action = a, Color = ec, Color2 = gc, Label = Rules.ColorName(ec) + "の残響を1個消す", Detail = "生成：" + Rules.ColorName(gc) });
            }
            return null;
        }

        /// <summary>登場時効果の対象を選ばずにユニットを出す。</summary>
        public GameAction? SkipTarget()
        {
            if (State != UiState.Targeting || !TargetOptional) return null;
            if (linkedBases.Count > 0)
            {
                foreach (var b in linkedBases) if (b.Target.IsNone) return SubmitOwnDiscard(ComposeLinked(b));
                return null;
            }
            return SubmitOwnDiscard(GameAction.Play(Human, SelectedCard, Target.None));
        }

        // -------------------------------------------------------------- 反応

        /// <summary>単独反応の候補を開く（残響が足りる反応を表示し、宣言できるものだけ選べる）。</summary>
        public void OpenReactMenu()
        {
            if (!Interactive) { if (!MyTurn && State == UiState.CpuTurn) Toast = Rules.FailText(FailReason.NotYourTurn); return; }
            var p = engine.State.Players[Human];
            var legal = new List<GameAction>();
            foreach (var a in Legal()) if (a.Type == ActionType.React) legal.Add(a);
            var opts = new List<ChoiceOption>();
            foreach (var r in Reactions.All)
            {
                bool afford = r.A == r.B ? p.ResonanceOf(r.A) >= 2 : (p.ResonanceOf(r.A) >= 1 && p.ResonanceOf(r.B) >= 1);
                if (!afford) continue;
                GameAction? found = null;
                foreach (var a in legal) if (a.ReactionA == (int)r.A && a.ReactionB == (int)r.B) { found = a; break; }
                var why = engine.CheckReact(Human, r.A, r.B);
                opts.Add(new ChoiceOption
                {
                    Label = "反応「" + r.Name + "」（" + Rules.ColorName(r.A) + "＋" + Rules.ColorName(r.B) + "：残響2個）",
                    Detail = found.HasValue ? "単独発動" : (why == FailReason.ReactionNotDeclarable ? NotDeclarableText : Rules.FailText(why)),
                    Enabled = found.HasValue,
                    Action = found.HasValue ? found.Value : default(GameAction),
                    Color = r.A, Color2 = r.B, Reaction = r, Category = Rules.ReactionCategory(r),
                });
            }
            if (opts.Count == 0) { Toast = "反応に使える残響がありません（単独発動は残響2個）"; return; }
            Reset(UiState.ReactMenu);
            Options = opts;
        }

        GameAction? BeginReactTargeting(ReactionDefinition r, bool linked)
        {
            if (r == null) return null;
            int id = SelectedCard;
            var bases = linkedBases;
            var rb = reactBase;
            Reset(UiState.ReactTarget);
            SelectedCard = id; linkedBases = bases; reactBase = rb;
            ActiveReaction = r; ReactLinked = linked;
            ReactPicks = new List<Target>[r.Slots.Count];
            for (int i = 0; i < ReactPicks.Length; i++) ReactPicks[i] = new List<Target>();
            ReactSlot = -1;
            return AdvanceReactSlot();
        }

        /// <summary>
        /// 次のスロットへ。対象数が定まっているスロットで、選ぶ余地がない（候補が上限以下）ときは候補をそのまま採る。
        /// MC-20261215-05（仕様の明確化）：「最大 N 体まで」のスロット（ReactionSlot.UpTo）は、候補が上限以下でも必ず選ばせ、
        /// 対象の数（0 体を含む）と対象をプレイヤーが決める。
        /// </summary>
        GameAction? AdvanceReactSlot()
        {
            var r = ActiveReaction;
            while (true)
            {
                ReactSlot++;
                if (ReactSlot >= r.Slots.Count) return FinishReact();
                var valid = engine.GetValidReactionTargets(Human, r, ReactSlot, ReactSlot > 0 ? ReactPicks[0] : null);
                var uniq = new List<Target>();
                foreach (var t in valid) { bool dup = false; foreach (var u in uniq) if (u.SameAs(t)) dup = true; if (!dup) uniq.Add(t); }
                bool choose = r.Slots[ReactSlot].UpTo ? uniq.Count > 0 : uniq.Count > r.Slots[ReactSlot].Max;
                if (!choose) { ReactPicks[ReactSlot] = uniq; continue; }
                State = UiState.ReactTarget;
                Highlights = uniq;
                Options = new List<ChoiceOption>();
                foreach (var t in uniq) Options.Add(new ChoiceOption { Target = t, Label = engine.TargetName(t) ?? t.ToString(), CardId = t.Kind == TargetKind.Unit ? t.UnitId : 0 });
                return null;
            }
        }

        GameAction? ToggleReactTarget(Target t)
        {
            if (State != UiState.ReactTarget) return null;
            if (!IsHighlighted(t)) { Toast = Rules.FailText(FailReason.InvalidTarget); return null; }
            var picks = ReactPicks[ReactSlot];
            for (int i = 0; i < picks.Count; i++) if (picks[i].SameAs(t)) { picks.RemoveAt(i); return null; }
            picks.Add(t);
            if (picks.Count >= ActiveReaction.Slots[ReactSlot].Max) return AdvanceReactSlot();
            return null;
        }

        public bool IsReactPicked(Target t)
        {
            if (State != UiState.ReactTarget || ReactPicks == null || ReactSlot < 0 || ReactSlot >= ReactPicks.Length) return false;
            foreach (var p in ReactPicks[ReactSlot]) if (p.SameAs(t)) return true;
            return false;
        }

        GameAction? FinishReact()
        {
            if (!ReactLinked)
            {
                var a = reactBase;
                a.Targets = new List<Target>(ReactPicks.Length > 0 ? ReactPicks[0] : new List<Target>());
                a.Targets2 = new List<Target>(ReactPicks.Length > 1 ? ReactPicks[1] : new List<Target>());
                a.ReactTargetsExplicit = true;
                return SubmitOwnDiscard(a);
            }
            // 連動：反応の対象を決めたら、カード自身の対象を選ぶ（解決は反応 → カードの効果の順）
            var c = engine.State.Find(SelectedCard);
            var cardTargets = new List<Target>();
            bool canNone = false;
            foreach (var b in linkedBases)
            {
                if (b.Target.IsNone) { canNone = true; continue; }
                bool dup = false; foreach (var t in cardTargets) if (t.SameAs(b.Target)) dup = true;
                if (!dup) cardTargets.Add(b.Target);
            }
            if (c != null && c.Def.PlayTargetEffect != null && cardTargets.Count > 0)
            {
                State = UiState.Targeting;
                TargetOptional = canNone;
                Highlights = cardTargets;
                Options = new List<ChoiceOption>();
                return null;
            }
            foreach (var b in linkedBases) if (b.Target.IsNone) return SubmitOwnDiscard(ComposeLinked(b));
            return SubmitOwnDiscard(ComposeLinked(linkedBases[0]));
        }

        GameAction ComposeLinked(GameAction b)
        {
            var a = b;
            if (ReactPicks != null)
            {
                a.LinkedTargets = new List<Target>(ReactPicks.Length > 0 ? ReactPicks[0] : new List<Target>());
                if (ReactPicks.Length > 1) a.Targets2 = new List<Target>(ReactPicks[1]);
                a.ReactTargetsExplicit = true;
            }
            return a;
        }

        /// <summary>連動反応の解決順の表示（反応 → カードの効果）。連動の対象選択中のみ。</summary>
        public string LinkOrderText()
        {
            if (!ReactLinked || ActiveReaction == null) return "";
            var c = engine.State.Find(SelectedCard);
            return "解決順：①反応「" + ActiveReaction.Name + "」 → ②" + (c != null ? c.Def.Name : "カード") + "の効果";
        }

        // -------------------------------------------------------------- 盤面

        public GameAction? ClickUnit(int unitId, int owner)
        {
            if (State == UiState.ReactTarget) return ToggleReactTarget(Target.ToUnit(unitId, owner));
            if (State == UiState.Synergy) // MC-20261223-08: ゲートのシナジーは盤面のユニットを直接クリックしても選べる
            {
                var pick = Target.ToUnit(unitId, owner);
                for (int i = 0; i < Options.Count; i++) if (Options[i].Target.SameAs(pick)) return ChooseOption(i);
                return null;
            }
            if (IsChoiceState) return null;
            if (!MyTurn) { if (State == UiState.CpuTurn) Toast = Rules.FailText(FailReason.NotYourTurn); return null; }
            if (!Interactive) return null;
            var t = Target.ToUnit(unitId, owner);
            switch (State)
            {
                case UiState.Targeting:
                    return ChooseTarget(t);
                case UiState.AttackSelect:
                    if (owner == Human)
                    {
                        if (unitId == SelectedAttacker) { Cancel(); return null; }
                        return SelectAttacker(unitId);
                    }
                    return TryAttack(t);
                case UiState.ChargeColor:
                case UiState.ChargeErase:
                case UiState.ReactMenu:
                case UiState.LinkMenu:
                case UiState.OwnDiscard:
                    return null;
                default:
                    if (owner == Human) return SelectAttacker(unitId);
                    Reset(UiState.Idle);
                    return null;
            }
        }

        public GameAction? ClickPlayer(int player)
        {
            if (State == UiState.ReactTarget) return ToggleReactTarget(Target.ToPlayer(player));
            if (!Interactive) return null;
            var t = Target.ToPlayer(player);
            if (State == UiState.Targeting) return ChooseTarget(t);
            if (State == UiState.AttackSelect) return TryAttack(t);
            return null;
        }

        GameAction? SelectAttacker(int unitId)
        {
            var r = engine.CheckAttacker(Human, unitId);
            if (r != FailReason.None) { Toast = Rules.FailText(r); Reset(UiState.Idle); return null; }
            Reset(UiState.AttackSelect);
            SelectedAttacker = unitId;
            Highlights = engine.GetAttackTargets(Human, unitId);
            return null;
        }

        GameAction? TryAttack(Target t)
        {
            var r = engine.CheckAttack(Human, SelectedAttacker, t);
            if (r != FailReason.None) { Toast = Rules.FailText(r); return null; }
            return Submit(GameAction.Attack(Human, SelectedAttacker, t));
        }

        GameAction? ChooseTarget(Target t)
        {
            if (linkedBases.Count > 0)
            {
                foreach (var b in linkedBases) if (!b.Target.IsNone && b.Target.SameAs(t)) return SubmitOwnDiscard(ComposeLinked(b));
                Toast = Rules.FailText(FailReason.InvalidTarget);
                return null;
            }
            if (!engine.IsValidPlayTarget(Human, SelectedCard, t)) { Toast = Rules.FailText(FailReason.InvalidTarget); return null; }
            return SubmitOwnDiscard(GameAction.Play(Human, SelectedCard, t));
        }

        // -------------------------------------------------------------- その他

        public void Cancel()
        {
            switch (State)
            {
                case UiState.CardMenu:
                case UiState.AttackSelect:
                case UiState.ReactMenu:
                    Reset(UiState.Idle);
                    break;
                case UiState.Targeting:
                case UiState.ReactTarget:
                    // 連動の途中なら CardMenu へ戻る（残響は消費されていない）。単独・通常の対象選択は Idle へ
                    if (linkedBases.Count > 0) BackToCardMenu();
                    else Reset(UiState.Idle);
                    break;
                case UiState.ChargeColor:
                case UiState.ChargeErase:
                case UiState.LinkMenu:
                    // 生成属性・消去の選択は確定前ならキャンセルできる（カードは手札に残る）
                    BackToCardMenu();
                    break;
                case UiState.Mulligan:
                    MulliganPicks = new List<int>();
                    break;
                case UiState.PendingErase:
                case UiState.DiscardChoice:
                case UiState.Synergy:
                    // エンジンの選択待ちそのものは取り消せない。確定前の選びかけを取り消す
                    SelectedOption = -1;
                    if (ErasePicks != null) { ErasePicks = new int[Rules.ColorCount]; RefreshEraseLabels(); }
                    break;
                case UiState.OwnDiscard:
                    // MC-20261215-07A: 2 回目の選択中なら 1 回目の選択へ戻る（1 回目に選んだ札を選んだ状態で。選び直せる）
                    if (OwnDiscardStepCount == 2 && OwnDiscardStep == 1)
                    {
                        EnterOwnDiscardStep(0, OwnDiscardFirstPick);
                        break;
                    }
                    // 確定前なら戻れる（行動はまだ送っていない。カード使用・連動は CardMenu、単独反応は Idle へ）
                    if (SelectedCard > 0) BackToCardMenu(); else Reset(UiState.Idle);
                    break;
            }
        }

        void BackToCardMenu()
        {
            int id = SelectedCard;
            Reset(UiState.CardMenu);
            SelectedCard = id;
        }

        public GameAction? EndTurnPressed()
        {
            if (!Interactive) return null;
            return Submit(GameAction.EndTurn(Human));
        }

        public GameAction? Concede()
        {
            if (engine.State.IsOver || State == UiState.Busy) return null;
            return Submit(GameAction.Concede(Human));
        }

        // -------------------------------------------------------------- MC-20261215-05: 自分が選ぶ捨てる札

        /// <summary>
        /// カード使用・反応の行動を送る前に、自分が選ぶ「手札を捨てる／山札の下に置く」効果があれば、対象カードの選択（OwnDiscard）を挟む。
        /// 選択肢はエンジンの合法手（DiscardChosen の行動）から、組み立てた行動と同じ行動（カード・対象・属性・反応）のものを取る。
        /// 該当しなければ（効果が無い・捨てられる手札が無い）そのまま送る。
        /// </summary>
        GameAction? SubmitOwnDiscard(GameAction a)
        {
            var variants = new List<GameAction>();
            foreach (var l in Legal())
                if (l.DiscardChosen && SameChoiceBase(l, a)) variants.Add(l);
            if (variants.Count == 0) return Submit(a);
            int id = SelectedCard;
            Reset(UiState.OwnDiscard);
            SelectedCard = id;
            ownDiscardBase = a;
            ownDiscardLegal = variants;
            // MC-20261215-07A: 2 回目の札（DiscardId2）を指定した合法手があれば 2 回選ぶ（1 回目＝連動反応、2 回目＝カードの効果）
            bool two = false;
            foreach (var v in variants) if (v.DiscardId2 > 0) { two = true; break; }
            OwnDiscardStepCount = two ? 2 : 1;
            EnterOwnDiscardStep(0, 0);
            return null;
        }

        /// <summary>
        /// MC-20261215-07A: 捨てる札の選択の段階に入る（step 0 = 1 回目、1 = 2 回目）。
        /// pick は、step 0 では選んだ状態にしておく札（2 回目から戻ったときの 1 回目の札。0 = なし）、step 1 では 1 回目に選んだ札。
        /// 1 回目の候補は合法手の DiscardId、2 回目の候補は 1 回目の札と組になる合法手の DiscardId2。
        /// </summary>
        void EnterOwnDiscardStep(int step, int pick)
        {
            Options = new List<ChoiceOption>();
            SelectedOption = -1;
            OwnDiscardStep = step;
            var a = ownDiscardBase;
            bool two = OwnDiscardStepCount == 2;
            var ids = new List<int>();
            if (step == 0)
            {
                OwnDiscardFirstPick = 0;
                OwnDiscardFirstToBottom = false;
                foreach (var l in ownDiscardLegal) if (!ids.Contains(l.DiscardId)) ids.Add(l.DiscardId);
                // 1 回目：単独反応・連動反応は反応のステップ、反応が無ければカードの効果（反応は効果より先に解決する）
                OwnDiscardToBottom = two ? ReactionIsBottom(a) == true : OwnChoiceIsBottom(a);
                bool fromReaction = two || ReactionIsBottom(a).HasValue;
                OwnDiscardSource = fromReaction ? ReactionSourceText(a) : CardSourceText(a);
            }
            else
            {
                OwnDiscardFirstPick = pick;
                OwnDiscardFirstToBottom = ReactionIsBottom(a) == true;
                foreach (var l in ownDiscardLegal)
                    if (l.DiscardId == pick && l.DiscardId2 > 0 && !ids.Contains(l.DiscardId2)) ids.Add(l.DiscardId2);
                OwnDiscardToBottom = CardIsBottom(a) == true;
                OwnDiscardSource = CardSourceText(a);
            }
            foreach (var did in ids)
            {
                var c = engine.State.Find(did);
                var v = a; v.DiscardChosen = true;
                if (step == 0) v.DiscardId = did;
                else { v.DiscardId = pick; v.DiscardId2 = did; }
                Options.Add(new ChoiceOption
                {
                    Action = v, CardId = did, DefId = c != null ? c.Def.Id : null,
                    Label = c != null ? c.Def.Name : "#" + did,
                    Detail = c != null ? "コスト" + c.Def.Cost : "",
                    Color = c != null ? c.Def.Color : CardColor.Neutral,
                });
            }
            if (step == 0 && pick > 0)
                for (int i = 0; i < Options.Count; i++) if (Options[i].CardId == pick) SelectedOption = i;
        }

        static ReactionDefinition ReactionOf(GameAction a)
        {
            if (a.Type == ActionType.React) return Reactions.Get((CardColor)a.ReactionA, (CardColor)a.ReactionB);
            if (a.LinkedA >= 0) return Reactions.Get((CardColor)a.LinkedA, (CardColor)a.LinkedB);
            return null;
        }

        /// <summary>反応の自分が選ぶ札のステップが「山札の下に置く」か（null = そのステップが無い）。</summary>
        static bool? ReactionIsBottom(GameAction a)
        {
            var r = ReactionOf(a);
            if (r != null)
                foreach (var st in r.Steps)
                {
                    if (st.Kind == ReactionStepKind.PutHandToDeckBottom) return true;
                    if (st.Kind == ReactionStepKind.DiscardSelf) return false;
                }
            return null;
        }

        /// <summary>カードの自分が選ぶ札の効果が「山札の下に置く」か（null = その効果が無い）。</summary>
        bool? CardIsBottom(GameAction a)
        {
            var c = engine.State.Find(a.CardId);
            if (c != null)
                foreach (var e in c.Def.Effects)
                {
                    if (e.Kind == EffectKind.PutHandToDeckBottom) return true;
                    if (e.Kind == EffectKind.DiscardSelf) return false;
                }
            return null;
        }

        static string ReactionSourceText(GameAction a)
        {
            var r = ReactionOf(a);
            return r != null ? "反応「" + r.Name + "」" : "";
        }

        string CardSourceText(GameAction a)
        {
            var c = engine.State.Find(a.CardId);
            return c != null ? "「" + c.Def.Name + "」" : "";
        }

        static bool SameChoiceBase(GameAction x, GameAction y)
        {
            return x.Type == y.Type && x.Player == y.Player && x.CardId == y.CardId && x.Target.SameAs(y.Target)
                && x.ColorChoice == y.ColorChoice && x.ReactionA == y.ReactionA && x.ReactionB == y.ReactionB
                && x.LinkedA == y.LinkedA && x.LinkedB == y.LinkedB;
        }

        /// <summary>選ぶ効果が「山札の下に置く」か（反応は効果より先に解決するので反応のステップを優先して見る）。</summary>
        bool OwnChoiceIsBottom(GameAction a)
        {
            var r = ReactionIsBottom(a);
            if (r.HasValue) return r.Value;
            return CardIsBottom(a) == true;
        }

        GameAction? Submit(GameAction a)
        {
            Reset(UiState.Busy);
            return a;
        }

        public bool IsHighlighted(Target t)
        {
            foreach (var h in Highlights) if (h.SameAs(t)) return true;
            return false;
        }

        /// <summary>バナーに出す案内（状態ごと）。</summary>
        public string Prompt()
        {
            switch (State)
            {
                case UiState.Mulligan: return "マリガン：引き直すカードを選んで「確定」（引き直しは1回だけ）";
                case UiState.ChargeColor: return "チャージする属性を選んでください（エネルギーの属性と生成する残響の属性になります）";
                case UiState.ChargeErase: return "残響が上限" + Rules.ResonanceCap + "個です。消す残響を選んで「確定」";
                case UiState.PendingErase:
                case UiState.Draft:
                case UiState.Contact:
                case UiState.Synergy:
                case UiState.TriggerOrder:
                case UiState.DiscardChoice:
                    return PendingInfo();
                case UiState.ReactMenu: return "宣言する反応を選んでください";
                case UiState.OwnDiscard:
                    if (OwnDiscardStepCount == 2)
                        return "（" + (OwnDiscardStep + 1) + "/2）" + OwnDiscardSource + "で" + (OwnDiscardToBottom ? "山札の下に置く" : "捨てる") + "手札を1枚選んで「確定」"
                            + (OwnDiscardStep == 0 ? "（確定すると2枚目の選択へ）" : "（「戻る」で1枚目を選び直し）");
                    return (OwnDiscardToBottom ? "山札の下に置く" : "捨てる") + "手札を1枚選んで「確定」（「戻る」で選び直し）";
                case UiState.LinkMenu: return "カードと連動させる反応を選んでください（反応 → カードの効果 の順に解決）";
                case UiState.ReactTarget:
                    {
                        string head = ActiveReaction != null ? "反応「" + ActiveReaction.Name + "」" : "反応";
                        bool valid = ActiveReaction != null && ReactSlot >= 0 && ReactSlot < ActiveReaction.Slots.Count;
                        int max = valid ? ActiveReaction.Slots[ReactSlot].Max : 1;
                        bool upTo = valid && ActiveReaction.Slots[ReactSlot].UpTo;
                        return head + "の対象を選んでください（" + (upTo ? "最大" + max + "体まで・0体も可" : "最大" + max) + "）" + (ReactLinked ? "　" + LinkOrderText() : "");
                    }
                case UiState.Targeting:
                    return ReactLinked ? "カードの対象を選んでください　" + LinkOrderText() : "対象を選んでください（右クリックでキャンセル）";
                case UiState.AttackSelect: return "攻撃対象を選んでください（右クリックでキャンセル）";
                default: return "";
            }
        }
    }
}
