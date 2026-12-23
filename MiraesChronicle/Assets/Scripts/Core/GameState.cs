using System;
using System.Collections.Generic;

namespace MiraesChronicle.Core
{
    /// <summary>持続するステータス修正 1 件（修正台帳の要素）。</summary>
    public sealed class BuffEntry
    {
        public int Atk;
        public int Hp;
        public DurationKind Duration;
        public EffectOrigin Origin;
        /// <summary>UntilNextTurnStart の失効ターン（持ち主の次のターン番号）。</summary>
        public int ExpiresAtTurn;
        /// <summary>境界融合「融合」の段階修正か（段階変化時に貼り直す）。</summary>
        public bool StageBuff;

        public BuffEntry Clone() { return (BuffEntry)MemberwiseClone(); }
    }

    /// <summary>対戦中のカード 1 枚。</summary>
    public sealed class CardInstance
    {
        public int Id;
        public CardDefinition Def;
        public int Owner;
        public Zone Zone;
        public int Damage;
        public int AtkBuff;   // 永続修正（カード効果由来）
        public int HpBuff;
        public bool Tapped;   // 互換用（行動済みは ActionsUsed で管理する）
        public bool Sick;
        public long EnterOrder;
        public bool PendingDestroy;

        // MC-20261214-01 で追加
        /// <summary>エネルギーゾーンでの属性状態（チャージ時の選択属性。生成属性とコスト属性で同一）。</summary>
        public CardColor ChargeColor = CardColor.Neutral;
        /// <summary>実効の属性状態。未設定（Neutral）の単属性カードは主属性として扱う（手組みの状態でも支払い判定が成立する）。</summary>
        public CardColor EffectiveChargeColor
        {
            get { return ChargeColor != CardColor.Neutral || Def == null || Def.IsMultiColor ? ChargeColor : Def.Color; }
        }
        /// <summary>このターンの行動回数（攻撃・能力起動）。</summary>
        public int ActionsUsed;
        /// <summary>持続修正の台帳（ターン終了まで／次の自ターン開始まで）。</summary>
        public List<BuffEntry> Buffs = new List<BuffEntry>();
        /// <summary>付与された保護（次の自ターン開始まで）。</summary>
        public bool GrantedProtection;
        /// <summary>付与された隠匿（次の自ターン開始まで）。</summary>
        public bool GrantedStealth;
        /// <summary>回避の残回数。</summary>
        public int EvasionCharges;
        /// <summary>付与された軽減量（恒常の軽減1と重複せず、上限 2）。</summary>
        public int GrantedReduction;
        /// <summary>遅延で行動できないターン番号（全体ターン番号。0 = なし）。</summary>
        public int DelayedUntilTurn;
        /// <summary>遅延の連続ターン数（上限 2）。</summary>
        public int DelayStreak;
        /// <summary>最後に遅延を受けたターン番号。</summary>
        public int LastDelayTurn;
        /// <summary>このターン追加行動を受けたか（同一ユニット 1 回まで）。</summary>
        public bool ExtraActionUsed;
        /// <summary>反応由来の攻撃力修正の累計（同一ユニット上限 +4 の台帳）。</summary>
        public int ReactionAtkBuff;
        /// <summary>反応由来の体力修正の累計（同一ユニット上限 +4 の台帳）。</summary>
        public int ReactionHpBuff;
        /// <summary>このターン中に死亡したら持ち主が 1 枚引く（闇＋闇／火＋闇）。</summary>
        public bool DeathWatchDraw;
        /// <summary>攻撃時に相手本体へ追加で与えるダメージ（火＋火。そのターン中）。</summary>
        public int AttackPlayerBonus;
        /// <summary>手札で公開状態か（公開は手札を離れたら消える）。</summary>
        public bool Revealed;
        /// <summary>このターンのコスト軽減量（土＋闇など）。</summary>
        public int CostReductionThisTurn;

        public int Atk
        {
            get
            {
                int v = Def.Atk + AtkBuff;
                foreach (var b in Buffs) v += b.Atk;
                return Math.Max(0, v);
            }
        }
        public int MaxHp
        {
            get
            {
                int v = Def.Hp + HpBuff;
                foreach (var b in Buffs) v += b.Hp;
                return v;
            }
        }
        public int Health { get { return MaxHp - Damage; } }
        public bool Has(Keyword k) { return Def.Has(k); }

        /// <summary>持続区分 d の一時修正（攻撃力）の合計（MC-20261216-07：持続表示用）。</summary>
        public int TempAtk(DurationKind d) { int v = 0; foreach (var b in Buffs) if (b.Duration == d && !b.StageBuff) v += b.Atk; return v; }
        /// <summary>持続区分 d の一時修正（体力）の合計（MC-20261216-07：持続表示用）。</summary>
        public int TempHp(DurationKind d) { int v = 0; foreach (var b in Buffs) if (b.Duration == d && !b.StageBuff) v += b.Hp; return v; }

        /// <summary>現在の軽減量（恒常の軽減1と付与分は重複せず大きい方、上限 2）。</summary>
        public int Reduction { get { int r = Math.Max(Has(Keyword.Sturdy) ? 1 : 0, GrantedReduction); return r > 2 ? 2 : r; } }
        public bool HasProtection { get { return GrantedProtection || Has(Keyword.Protection); } }
        public bool HasStealth { get { return GrantedStealth || Has(Keyword.Stealth); } }
        /// <summary>攻撃誘引を持つか（隠匿を持つ場合は攻撃誘引の対象候補から外れる）。</summary>
        public bool IsAttackLure { get { return Has(Keyword.Guard) && !HasStealth; } }

        public void ResetBattleState()
        {
            Damage = 0; AtkBuff = 0; HpBuff = 0; Tapped = false; Sick = false; PendingDestroy = false;
            ActionsUsed = 0; Buffs.Clear();
            GrantedProtection = false; GrantedStealth = false; EvasionCharges = 0; GrantedReduction = 0;
            DelayedUntilTurn = 0; DelayStreak = 0; LastDelayTurn = 0; ExtraActionUsed = false;
            ReactionAtkBuff = 0; ReactionHpBuff = 0; DeathWatchDraw = false; AttackPlayerBonus = 0;
        }

        public CardInstance Clone()
        {
            var c = (CardInstance)MemberwiseClone();
            c.Buffs = new List<BuffEntry>(Buffs.Count);
            foreach (var b in Buffs) c.Buffs.Add(b.Clone());
            return c;
        }

        public override string ToString() { return Def.Name + "#" + Id; }
    }

    public sealed class PlayerState
    {
        public int Index;
        public int Life = Rules.StartingLife;
        /// <summary>山札。index 0 が一番上。</summary>
        public List<CardInstance> Deck = new List<CardInstance>();
        public List<CardInstance> Hand = new List<CardInstance>();
        public List<CardInstance> Energy = new List<CardInstance>();
        public List<CardInstance> Battle = new List<CardInstance>();
        public List<CardInstance> Graveyard = new List<CardInstance>();
        /// <summary>解決中の呪文（Zone.Resolving）。解決完了で墓地へ移る。カード保存の照合対象。</summary>
        public List<CardInstance> Resolving = new List<CardInstance>();
        public int ChargesUsed;
        public int ChargeAllowance = 1;
        /// <summary>このターンのチャージ回数を使い切ったか（互換用）。</summary>
        public bool ChargedThisTurn
        {
            get { return ChargesUsed >= ChargeAllowance; }
            set { ChargesUsed = value ? ChargeAllowance : 0; }
        }
        public string DeckId;
        public int DamageDealt;

        // MC-20261214-01 で追加
        /// <summary>残響の保管数（CardColor の値で引く。両プレイヤーに公開）。</summary>
        public int[] Resonance = new int[Rules.ColorCount];
        /// <summary>このターンのカード効果による生成数（上限 2。ターンプレイヤーのターン開始時にリセット）。</summary>
        public int EffectGenUsedThisTurn;
        /// <summary>生成効果の使用済みキー（カード名＋効果グループ ID）。</summary>
        public HashSet<string> UsedGenKeys = new HashSet<string>();
        /// <summary>このターンの Boost 配置枚数（上限 2）。</summary>
        public int BoostPlacedThisTurn;
        /// <summary>反応由来の攻撃力修正の累計（上限 +6）。</summary>
        public int ReactionBuffAtkUsed;
        /// <summary>反応由来の体力修正の累計（上限 +6）。</summary>
        public int ReactionBuffHpUsed;
        /// <summary>反応由来の追加行動の合計回数（上限 2）。</summary>
        public int ReactionExtraActionsUsed;
        /// <summary>反応由来の手札干渉回数（上限 1）。</summary>
        public int ReactionHandInterferenceUsed;
        /// <summary>反応由来の蘇生・再利用回数（上限 1）。</summary>
        public int ReactionReviveUsed;
        /// <summary>反応由来の本体直接ダメージ累計（上限 3）。</summary>
        public int ReactionDirectDamageUsed;
        /// <summary>このターン融合度を上昇させたか（各プレイヤー 1 ターン最大 +1）。</summary>
        public bool FusionRoseThisTurn;
        /// <summary>このターン「接触」の軽減枠を使ったか。</summary>
        public bool ContactDiscountUsed;
        public bool ContactSubstituteUsed;
        public Dictionary<Faction, int> Plays = new Dictionary<Faction, int>();
        public HashSet<Faction> Synergies = new HashSet<Faction>();
        public List<Faction> ResolvingFactions = new List<Faction>();
        /// <summary>MC-20261223-08: このターンにチャージしたカードの勢力（勢力シナジーの条件に各勢力 1 枚まで数える）。</summary>
        public HashSet<Faction> ChargedFactions = new HashSet<Faction>();
        /// <summary>本来の条件を満たし、発動を待っている勢力（シナジーの選択で中断しても続きから処理する）。</summary>
        public List<Faction> SynergyQueue = new List<Faction>();
        /// <summary>本来の条件の処理が終わったら接触の代用を尋ねる勢力。</summary>
        public List<Faction> ContactCandidates = new List<Faction>();

        /// <summary>このターンに動かした勢力 f のカードの枚数（使用した枚数＋チャージ 1 枚まで）。</summary>
        public int MovedCount(Faction f)
        {
            Plays.TryGetValue(f, out int n);
            return n + (ChargedFactions.Contains(f) ? 1 : 0);
        }
        /// <summary>マリガンを終えたか。</summary>
        public bool MulliganDone;
        /// <summary>山札切れで引けなかった（敗北判定待ち）。</summary>
        public bool DeckOutPending;

        public int ResonanceTotal
        {
            get { int n = 0; foreach (var v in Resonance) n += v; return n; }
        }

        public int ResonanceOf(CardColor c) { return Resonance[(int)c]; }

        public int UntappedEnergy
        {
            get { int n = 0; foreach (var e in Energy) if (!e.Tapped) n++; return n; }
        }

        public int UntappedEnergyOf(CardColor c)
        {
            int n = 0; foreach (var e in Energy) if (!e.Tapped && e.EffectiveChargeColor == c) n++; return n;
        }

        public int EnergyOf(CardColor c)
        {
            int n = 0; foreach (var e in Energy) if (e.EffectiveChargeColor == c) n++; return n;
        }

        public PlayerState Clone(Dictionary<int, CardInstance> map)
        {
            var p = (PlayerState)MemberwiseClone();
            p.Plays = new Dictionary<Faction, int>(Plays);
            p.Synergies = new HashSet<Faction>(Synergies);
            p.ResolvingFactions = new List<Faction>(ResolvingFactions);
            p.ChargedFactions = new HashSet<Faction>(ChargedFactions);
            p.SynergyQueue = new List<Faction>(SynergyQueue);
            p.ContactCandidates = new List<Faction>(ContactCandidates);
            p.Deck = CloneList(Deck, map);
            p.Hand = CloneList(Hand, map);
            p.Energy = CloneList(Energy, map);
            p.Battle = CloneList(Battle, map);
            p.Graveyard = CloneList(Graveyard, map);
            p.Resolving = CloneList(Resolving, map);
            p.Resonance = (int[])Resonance.Clone();
            p.UsedGenKeys = new HashSet<string>(UsedGenKeys);
            return p;
        }

        static List<CardInstance> CloneList(List<CardInstance> src, Dictionary<int, CardInstance> map)
        {
            var l = new List<CardInstance>(src.Count);
            foreach (var c in src) { var cc = c.Clone(); map[cc.Id] = cc; l.Add(cc); }
            return l;
        }
    }

    /// <summary>保留中の誘発効果 1 件。</summary>
    public sealed class PendingTriggerData
    {
        public int Owner;
        public int SourceId;
        public string DefId;
        public Trigger Trigger;
        /// <summary>死亡監視で監視対象だったユニット ID（該当する場合）。</summary>
        public int WatchUnitId;

        public PendingTriggerData Clone() { return (PendingTriggerData)MemberwiseClone(); }
    }

    /// <summary>選択待ちの状態（消去・交錯・誘発順序・手札破壊の選択）。</summary>
    public sealed class PendingChoice
    {
        public PendingChoiceKind Kind = PendingChoiceKind.None;
        public int Player = -1;
        /// <summary>消去すべき残響の個数（ResonanceErase）。</summary>
        public int EraseCount;
        /// <summary>消去後に適用する生成（属性と個数）。</summary>
        public CardColor PendingGenColor = CardColor.Neutral;
        public int PendingGenAmount;
        /// <summary>交錯で提示された融合カードの定義 ID（Draft）。</summary>
        public List<string> OfferedDefIds = new List<string>();
        /// <summary>手札破壊で選ぶ側（DiscardChoice：捨てるプレイヤー）。</summary>
        public int DiscardCount;
        public int DiscardSourceId;
        public string DiscardSourceDefId;
        /// <summary>選択を求めているシナジーの勢力（Synergy）。</summary>
        public Faction SynergyFaction;

        public PendingChoice Clone()
        {
            var p = (PendingChoice)MemberwiseClone();
            p.OfferedDefIds = new List<string>(OfferedDefIds);
            return p;
        }
    }

    /// <summary>対戦設定（段階導入・交錯プールなど）。</summary>
    public sealed class GameConfig
    {
        /// <summary>融合度の上限（チュートリアルは 3 で止める）。</summary>
        public int MaxFusionGauge = 12;
        /// <summary>交錯の専用プール（融合カードの定義 ID）。既定は交錯専用カードの登録順。</summary>
        public List<string> FusionPoolIds = DefaultFusionPool();

        static List<string> DefaultFusionPool()
        {
            var ids = new List<string>();
            foreach (var d in CardDatabase.All) if (d.IsFusionCard) ids.Add(d.Id);
            return ids;
        }
        /// <summary>マリガンを行うか。</summary>
        public bool MulliganEnabled = true;

        public GameConfig Clone()
        {
            var c = (GameConfig)MemberwiseClone();
            c.FusionPoolIds = new List<string>(FusionPoolIds);
            return c;
        }
    }

    public sealed class GameState
    {
        public PlayerState[] Players = new PlayerState[2];
        public int Active;
        public int FirstPlayer;
        /// <summary>開始した手番の合計（1 から）。</summary>
        public int TurnNumber;
        public int ActionsThisTurn;
        public bool IsOver;
        /// <summary>-1 = なし / 引き分け。</summary>
        public int Winner = -1;
        public GameOverReason OverReason;
        public int NextInstanceId = 1;
        public long EnterCounter;
        public int Seed;
        /// <summary>
        /// v0.8 試合中の乱数（手札破壊など）の状態。xorshift32。値型なので Clone で値ごと複製され、
        /// CPU の先読み（複製した状態）で引いても本番の乱数は進まない。StartGame で seed から作る（GameRng は進めない）。
        /// </summary>
        public uint RngState;

        // MC-20261214-01 で追加
        public GameConfig Config = new GameConfig();
        /// <summary>境界融合の融合度（両者共有）。</summary>
        public int FusionGauge;
        /// <summary>特異点の決着圧が始まるターン番号（0 = 未到達）。</summary>
        public int SingularityFromTurn;
        /// <summary>保留中の誘発効果キュー（複製対象）。</summary>
        public List<PendingTriggerData> TriggerQueue = new List<PendingTriggerData>();
        /// <summary>選択待ちの状態。</summary>
        public PendingChoice Pending = new PendingChoice();
        /// <summary>リプレイ用行動ログ（シードと適用した行動の記録）。</summary>
        public List<string> ActionLog = new List<string>();
        /// <summary>マリガン中か。</summary>
        public bool InMulligan;

        public FusionStage Stage { get { return StageOf(FusionGauge); } }

        /// <summary>融合度から段階を求める（MC-20261215-05: BoardMirror と共用するため静的関数に切り出し。値は従来どおり）。</summary>
        public static FusionStage StageOf(int gauge)
        {
            if (gauge >= 12) return FusionStage.Singularity;
            if (gauge >= 9) return FusionStage.Fusion;
            if (gauge >= 6) return FusionStage.Crossing;
            if (gauge >= 3) return FusionStage.Contact;
            return FusionStage.None;
        }

        /// <summary>seed から RngState の初期値を作る（0 にはならない）。</summary>
        public static uint InitialRngState(int seed)
        {
            uint x = unchecked((uint)seed * 2654435761u) ^ 0x9E3779B9u;
            return x == 0 ? 0x6D2B79F5u : x;
        }

        /// <summary>0 以上 max 未満の乱数を引き、RngState を進める（max ≤ 0 なら 0 を返し、進めない）。</summary>
        public int NextRandom(int max)
        {
            if (max <= 0) return 0;
            uint x = RngState == 0 ? 0x6D2B79F5u : RngState;
            x ^= x << 13; x ^= x >> 17; x ^= x << 5;
            RngState = x;
            return (int)(x % (uint)max);
        }

        public PlayerState ActivePlayer { get { return Players[Active]; } }
        public PlayerState Opponent(int p) { return Players[1 - p]; }

        /// <summary>この手番が、そのプレイヤーにとって何ターン目か（1 から）。</summary>
        public int PlayerTurnOf(int p)
        {
            int t = TurnNumber;
            return p == FirstPlayer ? (t + 1) / 2 : t / 2;
        }

        public CardInstance Find(int id)
        {
            foreach (var p in Players)
            {
                foreach (var c in p.Battle) if (c.Id == id) return c;
                foreach (var c in p.Hand) if (c.Id == id) return c;
                foreach (var c in p.Energy) if (c.Id == id) return c;
                foreach (var c in p.Graveyard) if (c.Id == id) return c;
                foreach (var c in p.Resolving) if (c.Id == id) return c;
                foreach (var c in p.Deck) if (c.Id == id) return c;
            }
            return null;
        }

        public CardInstance FindOnBattle(int id)
        {
            foreach (var p in Players) foreach (var c in p.Battle) if (c.Id == id) return c;
            return null;
        }

        public GameState Clone()
        {
            var g = (GameState)MemberwiseClone();
            var map = new Dictionary<int, CardInstance>();
            g.Players = new PlayerState[2];
            g.Players[0] = Players[0].Clone(map);
            g.Players[1] = Players[1].Clone(map);
            g.Config = Config != null ? Config.Clone() : new GameConfig();
            g.TriggerQueue = new List<PendingTriggerData>(TriggerQueue.Count);
            foreach (var t in TriggerQueue) g.TriggerQueue.Add(t.Clone());
            g.Pending = Pending != null ? Pending.Clone() : new PendingChoice();
            g.ActionLog = new List<string>(ActionLog);
            return g;
        }

        /// <summary>
        /// 指定プレイヤー視点の複製（CPU の先読み用）。相手の手札の中身と山札の順序を伏せる。
        /// 相手手札は枚数だけを保ち、定義を未知カードに置き換える。相手山札は決定的にシャッフルする。
        /// </summary>
        public GameState CloneForPlayer(int player)
        {
            var g = Clone();
            var opp = g.Players[1 - player];
            var unknown = CardDatabase.UnknownDef;
            foreach (var c in opp.Hand) c.Def = unknown;
            // 公開済みのカードは定義を戻す（公開は両者に見える情報）
            var srcOpp = Players[1 - player];
            for (int i = 0; i < opp.Hand.Count && i < srcOpp.Hand.Count; i++)
                if (srcOpp.Hand[i].Revealed) opp.Hand[i].Def = srcOpp.Hand[i].Def;
            // 相手山札の順序を伏せる（複製側の乱数でシャッフル。本番の乱数は進まない）
            for (int i = opp.Deck.Count - 1; i > 0; i--)
            {
                int j = g.NextRandom(i + 1);
                var tmp = opp.Deck[i]; opp.Deck[i] = opp.Deck[j]; opp.Deck[j] = tmp;
            }
            return g;
        }
    }

    public struct Target
    {
        public TargetKind Kind;
        public int Player;
        public int UnitId;

        public static readonly Target None = new Target { Kind = TargetKind.None, Player = -1, UnitId = 0 };
        public static Target ToPlayer(int p) { return new Target { Kind = TargetKind.Player, Player = p, UnitId = 0 }; }
        public static Target ToUnit(int id, int owner) { return new Target { Kind = TargetKind.Unit, Player = owner, UnitId = id }; }
        public bool IsNone { get { return Kind == TargetKind.None; } }

        public bool SameAs(Target o) { return Kind == o.Kind && (Kind == TargetKind.None || (Kind == TargetKind.Player ? Player == o.Player : UnitId == o.UnitId)); }

        public override string ToString()
        {
            return Kind == TargetKind.None ? "-" : Kind == TargetKind.Player ? "P" + Player : "U" + UnitId;
        }
    }

    public struct GameAction
    {
        public ActionType Type;
        public Faction ContactFaction;
        public int Player;
        public int CardId;
        public Target Target;

        // MC-20261214-01 で追加（選択を伴う行動用）
        /// <summary>副次対象（多対象スロット 2）。</summary>
        public Target Target2;
        /// <summary>3 つ目の対象（多対象スロット 3）。</summary>
        public Target Target3;
        /// <summary>最大 N 体スロットの対象一覧（反応・多対象効果用）。</summary>
        public List<Target> Targets;
        /// <summary>2 つ目のスロットの対象一覧。</summary>
        public List<Target> Targets2;
        /// <summary>チャージ・生成・連動で選択した属性（-1 = 未指定）。</summary>
        public int ColorChoice;
        /// <summary>残響消去で消す属性の列（保管上限超過時）。</summary>
        public int[] EraseColors;
        /// <summary>単独反応の属性ペア（CardColor の値。-1 = 反応なし）。</summary>
        public int ReactionA;
        public int ReactionB;
        /// <summary>カード連動反応の属性ペア（-1 = 連動なし）。</summary>
        public int LinkedA;
        public int LinkedB;
        /// <summary>連動反応の対象一覧。</summary>
        public List<Target> LinkedTargets;
        /// <summary>捨てる手札のカード ID（自分で選ぶ捨てる効果・選択方式の指定）。</summary>
        public int DiscardId;
        /// <summary>任意の残響消費を行うか（消費型効果）。</summary>
        public bool ConsumeResonance;
        /// <summary>消費する残響の属性（-1 = 自動選択）。</summary>
        public int ConsumeColor;
        /// <summary>マリガンで戻すカード ID の列。</summary>
        public int[] MulliganIds;
        /// <summary>交錯で選ぶ融合カードの定義 ID。</summary>
        public string DraftDefId;
        /// <summary>誘発順序の選択（TriggerQueue の添字）。</summary>
        public int TriggerIndex;

        // MC-20261215-05 で追加
        /// <summary>
        /// 反応の対象をプレイヤーが明示的に選んだか。true のとき、「最大 N 体まで」のスロット（ReactionSlot.UpTo）で
        /// 0 体を選んだ指定をそのまま採用する（そのスロットの対象節を使わない）。false（既定）は従来どおり、主対象が空なら選び直す。
        /// </summary>
        public bool ReactTargetsExplicit;
        /// <summary>
        /// DiscardId を合法手の選択肢として指定した行動か（自分が選ぶ手札を捨てる／山札の下に置く効果の選択）。
        /// false の行動は従来どおり（未指定ならエンジンの既定＝コスト最小）。CPU は false の行動だけを判断に使う。
        /// </summary>
        public bool DiscardChosen;

        // MC-20261215-07A で追加
        /// <summary>
        /// 2 回目の捨てる札（カード ID。0 = 未指定）。カード連動反応とカードの両方に「自分が選ぶ捨てる札」があるとき、
        /// 連動反応（先に解決する）が DiscardId を、カードの効果（後に解決する）がこの札を捨てる／山札の下に置く。
        /// 0 または解決時に手札に無い場合は従来どおり（DiscardId、無ければエンジンの既定＝コスト最小）。CPU は指定しない。
        /// </summary>
        public int DiscardId2;

        public static GameAction Charge(int p, int cardId) { return new GameAction { Type = ActionType.Charge, Player = p, CardId = cardId, Target = Target.None, ColorChoice = -1, ReactionA = -1, ReactionB = -1, LinkedA = -1, LinkedB = -1, ConsumeColor = -1 }; }
        public static GameAction Play(int p, int cardId, Target t) { return new GameAction { Type = ActionType.Play, Player = p, CardId = cardId, Target = t, ColorChoice = -1, ReactionA = -1, ReactionB = -1, LinkedA = -1, LinkedB = -1, ConsumeColor = -1 }; }
        public static GameAction Attack(int p, int attackerId, Target t) { return new GameAction { Type = ActionType.Attack, Player = p, CardId = attackerId, Target = t, ColorChoice = -1, ReactionA = -1, ReactionB = -1, LinkedA = -1, LinkedB = -1, ConsumeColor = -1 }; }
        public static GameAction EndTurn(int p) { return new GameAction { Type = ActionType.EndTurn, Player = p, Target = Target.None, ColorChoice = -1, ReactionA = -1, ReactionB = -1, LinkedA = -1, LinkedB = -1, ConsumeColor = -1 }; }
        public static GameAction Concede(int p) { return new GameAction { Type = ActionType.Concede, Player = p, Target = Target.None, ColorChoice = -1, ReactionA = -1, ReactionB = -1, LinkedA = -1, LinkedB = -1, ConsumeColor = -1 }; }
        public static GameAction React(int p, CardColor a, CardColor b) { return new GameAction { Type = ActionType.React, Player = p, Target = Target.None, ColorChoice = -1, ReactionA = (int)a, ReactionB = (int)b, LinkedA = -1, LinkedB = -1, ConsumeColor = -1, Targets = new List<Target>() }; }
        public static GameAction Mulligan(int p, int[] ids) { return new GameAction { Type = ActionType.Mulligan, Player = p, Target = Target.None, ColorChoice = -1, ReactionA = -1, ReactionB = -1, LinkedA = -1, LinkedB = -1, ConsumeColor = -1, MulliganIds = ids }; }

        public override string ToString() { return Type + "(p" + Player + ",c" + CardId + "," + Target + ")"; }
    }

    /// <summary>seed 付き乱数。</summary>
    public sealed class GameRng
    {
        readonly Random rnd;
        public readonly int Seed;
        public GameRng(int seed) { Seed = seed; rnd = new Random(seed); }
        public int Next(int maxExclusive) { return rnd.Next(maxExclusive); }
        public int Next(int min, int maxExclusive) { return rnd.Next(min, maxExclusive); }
        public double NextDouble() { return rnd.NextDouble(); }
        public void Shuffle<T>(IList<T> list)
        {
            for (int i = list.Count - 1; i > 0; i--)
            {
                int j = rnd.Next(i + 1);
                T tmp = list[i]; list[i] = list[j]; list[j] = tmp;
            }
        }
    }
}
