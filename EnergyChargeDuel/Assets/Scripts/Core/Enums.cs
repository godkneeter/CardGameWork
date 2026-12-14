using System;

namespace EnergyCharge.Core
{
    /// <summary>属性。値は保存・baseline に関わるので変えない。v0.8 で Earth・Dark を末尾に追加。表示の順は Rules.ColorOrder。</summary>
    public enum CardColor { Fire = 0, Water = 1, Nature = 2, Light = 3, Neutral = 4, Earth = 5, Dark = 6 }

    public enum CardType { Unit, Spell }

    [Flags]
    public enum Keyword
    {
        None = 0,
        Haste = 1,      // 速攻
        Guard = 2,      // 守護
        Lifesteal = 4,  // 吸収
        Pierce = 8,     // 貫通
        Sturdy = 16,    // 堅牢（v0.8。ユニットが受けるダメージを毎回 1 減らす）
    }

    public enum Trigger { OnPlay, OnEnter, OnDestroy }

    /// <summary>効果。末尾に追加する（v0.8: Drain＝吸命、Discard＝手札破壊）。</summary>
    public enum EffectKind { Damage, Heal, Draw, Boost, DestroyAtkLE, Bounce, Buff, Summon, ExtraCharge, UntapEnergy, Drain, Discard }

    public enum TargetRule
    {
        None,
        // 対象を取る
        EnemyUnit,
        FriendlyUnit,
        AnyUnit,
        AnyOtherUnit,
        EnemyUnitOrPlayer,
        // 対象を取らない
        EnemyPlayer,
        Self,
        AllEnemyUnits,
        AllUnits,
        AllFriendlyUnits,
    }

    public enum Zone { Deck, Hand, Energy, Battle, Graveyard, Removed, Resolving }

    public enum FailReason
    {
        None,
        GameOver,
        NotYourTurn,
        NotInHand,
        NotEnoughEnergy,
        NeedColor,
        BoardFull,
        NoValidTarget,
        InvalidTarget,
        AlreadyCharged,
        NotOnBattle,
        SummoningSick,
        AlreadyAttacked,
        CannotAttack,
        MustAttackGuard,
        ActionLimit,
    }

    public enum GameOverReason { None, LifeZero, DeckOut, Draw, TurnLimit, Concede }

    public enum ActionType { Charge, Play, Attack, EndTurn, Concede }

    public enum TargetKind { None, Player, Unit }
}
