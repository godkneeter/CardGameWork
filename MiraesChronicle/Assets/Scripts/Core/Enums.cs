using System;

namespace MiraesChronicle.Core
{
    /// <summary>属性。値は保存・baseline に関わるので変えない。v0.8 で Earth・Dark を末尾に追加。表示の順は Rules.ColorOrder（火・水・風・土・光・闇・無）。</summary>
    public enum CardColor { Fire = 0, Water = 1, Nature = 2, Light = 3, Neutral = 4, Earth = 5, Dark = 6 }

    public enum CardType { Unit, Spell }

    /// <summary>
    /// キーワード。既存の値は変えない（Haste＝疾風、Guard＝攻撃誘引、Sturdy＝軽減1（恒常）へ表示名を置換）。
    /// Protection 以降は反応・カード効果で付与される状態（付与の持続は CardInstance 側で管理する）。
    /// </summary>
    [Flags]
    public enum Keyword
    {
        None = 0,
        Haste = 1,      // 疾風（旧: 速攻。召喚酔いを持たない）
        Guard = 2,      // 攻撃誘引（旧: 守護。相手はこのユニットを攻撃しなければならない）
        Lifesteal = 4,  // 吸収（実際に与えたダメージ分だけ自分のライフを回復）
        Pierce = 8,     // 貫通（余剰ダメージを相手本体へ）
        Sturdy = 16,    // 軽減1（恒常）（旧: 堅牢。受けるダメージを毎回 1 減らす）
        Protection = 32, // 保護（相手の効果の対象にならない）
        Stealth = 64,    // 隠匿（相手の効果と攻撃の対象にならない）
        Evasion = 128,   // 回避（次に受けるダメージまたは効果を 1 回だけ無効にする）
        Delay = 256,     // 遅延（次の相手ターンに行動できない）
    }

    /// <summary>効果の発動タイミング。末尾に追加する。</summary>
    public enum Trigger { OnPlay, OnEnter, OnDestroy, OnAttack, OnTurnStart, OnCharge, OnReactionResolved, OnDeathWatch }

    /// <summary>効果。末尾に追加する（v0.8: Drain＝吸命、Discard＝手札破壊）。</summary>
    public enum EffectKind
    {
        Damage, Heal, Draw, Boost, DestroyAtkLE, Bounce, Buff, Summon, ExtraCharge, UntapEnergy, Drain, Discard,
        // MC-20261214-01 で追加
        GenerateResonance,   // 残響を Amount 個生成する（生成属性はカード自身の属性から選択）
        DestroyUnit,         // 対象ユニットを破壊する（無条件）
        SelfDamage,          // 自分が Amount ダメージを受ける
        DiscardSelf,         // 自分の手札を Amount 枚捨てる（自分が選ぶ）
        PutHandToDeckBottom, // 自分の手札を Amount 枚、山札の下に置く（自分が選ぶ）
        ExtraAction,         // 対象ユニットを追加行動させる
        GrantKeyword,        // 対象ユニットにキーワード（EffectSpec.GrantedKeyword）を付与する
        DelayUnit,           // 対象ユニットに遅延を与える
        RevealHand,          // 相手の手札 Amount 枚を公開する
        ReviveToHand,        // 自分の墓地のユニットを手札に戻す（対象は墓地）
    }

    public enum TargetRule
    {
        None,
        // 対象を取る
        EnemyUnit,
        FriendlyUnit,
        AnyUnit,
        AnyOtherUnit,
        EnemyUnitOrPlayer,
        FriendlyUnitsUpTo,   // 自軍ユニット最大 Amount2 体
        EnemyUnitsUpTo,      // 相手ユニット最大 Amount2 体
        GraveyardUnit,       // 自分の墓地のユニット 1 体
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
        // MC-20261214-01 で追加
        NeedEraseChoice,       // 残響の保管上限を超えるため消去選択が必要
        PendingChoice,         // 選択待ち（消去・交錯・誘発順序など）の解決が先
        NotEnoughResonance,    // 残響が足りない
        ReactionNotDeclarable, // 反応を宣言できない（対象不在など）
        MulliganPhase,         // マリガン中は他の行動ができない
    }

    public enum GameOverReason { None, LifeZero, DeckOut, Draw, TurnLimit, Concede }

    public enum ActionType { Charge, Play, Attack, EndTurn, Concede, React, Mulligan, ChooseErase, ChooseDraft, ChooseTrigger, ChooseDiscard, ChooseContact, ChooseSynergy }

    public enum TargetKind { None, Player, Unit }

    /// <summary>勢力（仮割り当て。確定仕様ではない。勢力設計フェーズで正式決定する）。値は末尾に追加する。</summary>
    public enum Faction { None = 0, Blaze, Paladin, Abyss, Gaia, Charon, Nomad, Gate }

    /// <summary>レアリティ（将来実装のための器。2026-12-15 ユーザー指定の5段階）。
    /// 初期値は全カード N。割り当て自体は将来の設計事項であり、ルールには影響しない（表示のみ）。</summary>
    public enum Rarity { N = 0, R = 1, SR = 2, SSR = 3, UR = 4 }

    /// <summary>種族（仮割り当て。確定仕様ではない）。値は末尾に追加する。</summary>
    public enum Race
    {
        None = 0, Human, Fairy, Gnome, Spirit, Familiar, Beast, Dragon, SeaBeast, Bird, Reptile,
        Plant, Giant, Angel, Ghoul, Vampire, Golem, Mermaid, Idea, Divine,
    }

    /// <summary>効果・修正の持続区分（仕様書 2.2 持続時間モデル）。</summary>
    public enum DurationKind { Permanent, UntilTurnEnd, UntilNextTurnStart }

    /// <summary>手札を捨てさせる効果の選択方式（カードごとに定義する）。</summary>
    public enum DiscardMode { Random, OpponentChoice, SelfChoice }

    /// <summary>効果の成立条件。</summary>
    public enum EffectCondition
    {
        None,
        IfPreviousDiscarded,    // 直前の DiscardSelf / PutHandToDeckBottom が成功した場合のみ
        FriendlyUnitsAtLeast,   // 自軍ユニットが ConditionAmount 体以上いる場合のみ
    }

    /// <summary>効果・修正の出自（総量上限とログの区分に使う）。</summary>
    public enum EffectOrigin { Card, Reaction, Stage }

    /// <summary>選択待ちの種類。</summary>
    public enum PendingChoiceKind { None, ResonanceErase, Draft, TriggerOrder, DiscardChoice, Contact, Synergy }

    /// <summary>境界融合の段階。</summary>
    public enum FusionStage { None = 0, Contact = 3, Crossing = 6, Fusion = 9, Singularity = 12 }
}
