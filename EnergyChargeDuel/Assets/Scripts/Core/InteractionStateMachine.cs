using System.Collections.Generic;

namespace EnergyCharge.Core.Interaction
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

        // 選びかけの合法手（連動：選んだ属性ペアの Play 合法手、単独：React 合法手）
        List<GameAction> linkedBases = new List<GameAction>();
        GameAction reactBase;
        // 選択待ちの同一性（同じ選択待ちの間は選びかけを保持する）
        string pendingStamp;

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
                        return true;
                    case UiState.Mulligan:
                        return MulliganPicks.Count > 0;
                    case UiState.PendingErase:
                    case UiState.DiscardChoice:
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
                    case UiState.Mulligan: return true; // 0 枚なら「このまま」
                    case UiState.ChargeErase:
                    case UiState.PendingErase:
                    case UiState.Draft:
                    case UiState.TriggerOrder:
                    case UiState.DiscardChoice:
                        return SelectedOption >= 0 && SelectedOption < Options.Count && Options[SelectedOption].Enabled;
                    case UiState.ReactTarget:
                        return ReactPicks != null && ReactSlot >= 0 && ReactSlot < ReactPicks.Length && ReactPicks[ReactSlot].Count > 0;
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
            foreach (var a in Legal())
            {
                if (a.Type != ActionType.Mulligan || a.MulliganIds == null) continue;
                foreach (var id in a.MulliganIds) if (!MulliganCandidates.Contains(id)) MulliganCandidates.Add(id);
            }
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
                case PendingChoiceKind.TriggerOrder: target = UiState.TriggerOrder; break;
                case PendingChoiceKind.DiscardChoice: target = UiState.DiscardChoice; break;
                default: target = UiState.Busy; break;
            }
            if (State == target && st == pendingStamp) return;
            Reset(target);
            pendingStamp = st;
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
                    return "残響が上限" + Rules.ResonanceCap + "個を超えます（生成：" + Rules.ColorName(p.PendingGenColor) + "×" + p.PendingGenAmount + "）。消す残響を" + p.EraseCount + "個選んでください";
                case UiState.DiscardChoice:
                    return "相手のカードの効果で手札を捨てます。捨てるカードを選んでください（残り" + p.DiscardCount + "枚）";
                case UiState.Draft:
                    return "交錯：融合カードを1枚選んで手札に加えます（選ばなかったカードはプールに戻ります）";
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
                case UiState.ChargeErase:
                case UiState.PendingErase:
                case UiState.Draft:
                case UiState.TriggerOrder:
                case UiState.DiscardChoice:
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
                case UiState.ChargeErase:
                case UiState.PendingErase:
                case UiState.Draft:
                case UiState.TriggerOrder:
                case UiState.DiscardChoice:
                    if (!CanConfirm) return null;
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
            if (State == UiState.DiscardChoice)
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
            return Submit(GameAction.Play(Human, c.Id, Target.None));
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
                foreach (var b in linkedBases) if (b.Target.IsNone) return Submit(ComposeLinked(b));
                return null;
            }
            return Submit(GameAction.Play(Human, SelectedCard, Target.None));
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

        /// <summary>次のスロットへ。対象を選ぶ余地がない（候補が上限以下）スロットは候補をそのまま採る。</summary>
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
                if (uniq.Count <= r.Slots[ReactSlot].Max) { ReactPicks[ReactSlot] = uniq; continue; }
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
                return Submit(a);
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
            foreach (var b in linkedBases) if (b.Target.IsNone) return Submit(ComposeLinked(b));
            return Submit(ComposeLinked(linkedBases[0]));
        }

        GameAction ComposeLinked(GameAction b)
        {
            var a = b;
            if (ReactPicks != null)
            {
                a.LinkedTargets = new List<Target>(ReactPicks.Length > 0 ? ReactPicks[0] : new List<Target>());
                if (ReactPicks.Length > 1) a.Targets2 = new List<Target>(ReactPicks[1]);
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
                foreach (var b in linkedBases) if (!b.Target.IsNone && b.Target.SameAs(t)) return Submit(ComposeLinked(b));
                Toast = Rules.FailText(FailReason.InvalidTarget);
                return null;
            }
            if (!engine.IsValidPlayTarget(Human, SelectedCard, t)) { Toast = Rules.FailText(FailReason.InvalidTarget); return null; }
            return Submit(GameAction.Play(Human, SelectedCard, t));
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
                    // エンジンの選択待ちそのものは取り消せない。確定前の選びかけを取り消す
                    SelectedOption = -1;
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
                case UiState.TriggerOrder:
                case UiState.DiscardChoice:
                    return PendingInfo();
                case UiState.ReactMenu: return "宣言する反応を選んでください";
                case UiState.LinkMenu: return "カードと連動させる反応を選んでください（反応 → カードの効果 の順に解決）";
                case UiState.ReactTarget:
                    {
                        string head = ActiveReaction != null ? "反応「" + ActiveReaction.Name + "」" : "反応";
                        int max = ActiveReaction != null && ReactSlot >= 0 && ReactSlot < ActiveReaction.Slots.Count ? ActiveReaction.Slots[ReactSlot].Max : 1;
                        return head + "の対象を選んでください（最大" + max + "）" + (ReactLinked ? "　" + LinkOrderText() : "");
                    }
                case UiState.Targeting:
                    return ReactLinked ? "カードの対象を選んでください　" + LinkOrderText() : "対象を選んでください（右クリックでキャンセル）";
                case UiState.AttackSelect: return "攻撃対象を選んでください（右クリックでキャンセル）";
                default: return "";
            }
        }
    }
}
