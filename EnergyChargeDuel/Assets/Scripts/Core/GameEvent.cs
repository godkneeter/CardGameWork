namespace EnergyCharge.Core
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
        DamageReduced,    // v0.8 Player=ユニットの持ち主, CardId, DefId, Amount=軽減した量（堅牢。UnitDamaged の前に出す）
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
        /// <summary>最大体力など補助値。</summary>
        public int Extra;
        public string Message;

        public override string ToString()
        {
            return Type + " p" + Player + " c" + CardId + " " + DefId + " src" + SourceId + " t" + Target + " a" + Amount + " v" + Value + "/" + Value2 + (Message != null ? " : " + Message : "");
        }
    }
}
