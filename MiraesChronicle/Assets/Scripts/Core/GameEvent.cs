namespace MiraesChronicle.Core
{
    public enum EventType
    {
        GameStarted,
        TurnStarted,      // Player
        Untapped,         // Player
        CardDrawn,        // Player, CardId
        HandOverflow,     // Player, CardId（墓地へ）
        Charged,          // Player, CardId
        Boosted,          // Player, CardId（タップ状態でエネルギーへ）
        EnergyTapped,     // Player, CardId
        CardPlayed,       // Player, CardId, Target
        UnitEntered,      // Player, CardId
        SpellResolved,    // Player, CardId（墓地へ）
        Attack,           // Player, SourceId=attacker, Target
        UnitDamaged,      // CardId, Amount, Value=残り体力
        PlayerDamaged,    // Player, Amount, Value=残りライフ
        PlayerHealed,     // Player, Amount=実回復量, Value=ライフ
        UnitBuffed,       // CardId, Amount=+atk, Value=atk, Value2=health
        UnitDestroyed,    // Player, CardId（墓地へ／トークンは消滅）
        UnitBounced,      // Player, CardId（手札へ／トークンは消滅）
        TokenSummoned,    // Player, CardId
        EffectFizzled,    // Player, SourceId
        TriggerResolved,  // Player, SourceId（破壊時効果）
        TurnEnded,        // Player
        GameOver,         // Player=勝者(-1=引き分け), Value=(int)GameOverReason
        EnergyUntapped,   // Player, CardId（効果で 1 枚アンタップ）
        ChargeAllowanceChanged, // Player, Value=チャージ可能回数, Value2=使用済み回数
        CardDiscarded,    // v0.8 Player=捨てた側, CardId, DefId, SourceId（手札から墓地へ。手札破壊）
        DamageReduced,    // v0.8 Player=ユニットの持ち主, CardId, DefId, Amount=軽減した量（軽減1。UnitDamaged の前に出す）
        // MC-20261214-01 で追加
        ResonanceGenerated, // Player, Value=(int)CardColor, Amount=生成数, Value2=保管合計
        ResonanceConsumed,  // Player, Value=(int)CardColor, Amount=消費数, Value2=保管合計
        ResonanceErased,    // Player, Value=(int)CardColor, Amount=消去数, Value2=保管合計
        ReactionDeclared,   // Player, Value=(int)属性A, Value2=(int)属性B, DefId=反応ID
        ReactionResolved,   // Player, DefId=反応ID, Value=融合度
        FusionStageChanged, // Value=(int)FusionStage, Value2=融合度
        MulliganDone,       // Player, Amount=戻した枚数
        DraftOffered,       // Player, Message=提示カード
        DraftChosen,        // Player, DefId=選んだカード
        UnitHealed,         // CardId, Amount=回復量, Value=残り体力
        KeywordGranted,     // CardId, Value=(int)Keyword
        ExtraActionGranted, // CardId
        HandRevealed,       // Player=公開された側, CardId, DefId
        CardReturnedToHand, // Player, CardId, DefId（墓地から手札へ）
        PendingChoiceRequired, // Player, Value=(int)PendingChoiceKind
        DamageEvaded,       // CardId（回避で無効化）
        CardToDeckBottom,   // Player, CardId, DefId（手札から山札の下へ）
        // MC-20261215-05 で追加（BoardMirror が表示用の値をイベントだけで再現するため。状態は変えない）
        EffectGenerationUsed, // Player, SourceId, DefId=頻度枠の鍵（カード ID または効果グループ ID）, Amount=生成数（不発は 0）, Value=このターンの効果生成の合計
        SynergyActivated, // Player, Value=勢力, Value2=代用の有無
        ContactDiscountUsed,  // Player, CardId（接触のコスト −1 をこのターン使った）
    }

    /// <summary>View に通知するイベント。参照ではなく ID と事後値を持つ。</summary>
    public sealed class GameEvent
    {
        public EventType Type;
        public int Player = -1;
        public int CardId;
        public string DefId;
        public int SourceId;
        public Target Target;
        public int Amount;
        public int Value;
        public int Value2;
        /// <summary>最大体力など補助値。手札に入るイベント（CardDrawn・CardReturnedToHand・UnitBounced（手札へ）・DraftChosen）では、
        /// そのカードのこのターンのコスト軽減（MC-20261215-05。BoardMirror の実効コスト表示用）。</summary>
        public int Extra;
        /// <summary>
        /// UnitBuffed のみ（MC-20261216-07：修正の持続表示用。状態は変えない）：発行時点の一時修正の内訳。
        /// TurnEnd* は「ターン終了まで」、NextTurn* は「次の自ターン開始まで」の修正の合計（段階効果の修正は含めない）。
        /// </summary>
        public int TurnEndAtk, TurnEndHp, NextTurnAtk, NextTurnHp;
        public string Message;

        public override string ToString()
        {
            return Type + " p" + Player + " c" + CardId + " " + DefId + " src" + SourceId + " t" + Target + " a" + Amount + " v" + Value + "/" + Value2 + (Message != null ? " : " + Message : "");
        }
    }
}
