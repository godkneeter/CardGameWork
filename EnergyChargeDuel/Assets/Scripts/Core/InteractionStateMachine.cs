using System.Collections.Generic;

namespace EnergyCharge.Core.Interaction
{
    public enum UiState { Idle, CardMenu, Targeting, AttackSelect, Busy, CpuTurn, GameOver }

    /// <summary>
    /// 人間プレイヤーの入力状態遷移（仕様 §14 / レビュー C の U-01）。UnityEngine 非依存で dotnet テスト可能。
    /// 各操作メソッドは、エンジンへ送るべきアクションがあれば返す（その時点で Busy になる）。
    /// View はアクションを Apply してイベント演出を終えたら Sync() を呼ぶ。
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

        public InteractionStateMachine(GameEngine engine, int human)
        {
            this.engine = engine;
            Human = human;
            Highlights = new List<Target>();
            Sync();
        }

        public void ClearToast() { Toast = null; }

        bool MyTurn { get { return !engine.State.IsOver && engine.State.Active == Human; } }
        bool Interactive { get { return MyTurn && State != UiState.Busy && State != UiState.GameOver && State != UiState.CpuTurn; } }

        /// <summary>演出完了後などに呼び、エンジンの状態に合わせる。</summary>
        public void Sync()
        {
            if (engine.State.IsOver) { Reset(UiState.GameOver); return; }
            if (engine.State.Active != Human) { Reset(UiState.CpuTurn); return; }
            if (State == UiState.Busy || State == UiState.CpuTurn || State == UiState.GameOver) Reset(UiState.Idle);
        }

        /// <summary>CPU の手番の演出開始などで入力をロックする。</summary>
        public void Lock() { Reset(UiState.Busy); }

        void Reset(UiState s)
        {
            State = s; SelectedCard = 0; SelectedAttacker = 0; TargetOptional = false; Highlights = new List<Target>();
        }

        // -------------------------------------------------------------- 手札

        public void ClickHandCard(int cardId)
        {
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

        public GameAction? ChooseCharge()
        {
            if (State != UiState.CardMenu) return null;
            string why = ChargeBlockReason();
            if (why != null) { Toast = why; return null; }
            return Submit(GameAction.Charge(Human, SelectedCard));
        }

        /// <summary>登場時効果の対象を選ばずにユニットを出す。</summary>
        public GameAction? SkipTarget()
        {
            if (State != UiState.Targeting || !TargetOptional) return null;
            return Submit(GameAction.Play(Human, SelectedCard, Target.None));
        }

        // -------------------------------------------------------------- 盤面

        public GameAction? ClickUnit(int unitId, int owner)
        {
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
                default:
                    if (owner == Human) return SelectAttacker(unitId);
                    Reset(UiState.Idle);
                    return null;
            }
        }

        public GameAction? ClickPlayer(int player)
        {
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
            if (!engine.IsValidPlayTarget(Human, SelectedCard, t)) { Toast = Rules.FailText(FailReason.InvalidTarget); return null; }
            return Submit(GameAction.Play(Human, SelectedCard, t));
        }

        // -------------------------------------------------------------- その他

        public void Cancel()
        {
            if (State == UiState.CardMenu || State == UiState.Targeting || State == UiState.AttackSelect) Reset(UiState.Idle);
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
    }
}
