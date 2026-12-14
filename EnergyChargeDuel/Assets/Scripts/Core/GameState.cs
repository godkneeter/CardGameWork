using System;
using System.Collections.Generic;

namespace EnergyCharge.Core
{
    /// <summary>対戦中のカード 1 枚。</summary>
    public sealed class CardInstance
    {
        public int Id;
        public CardDefinition Def;
        public int Owner;
        public Zone Zone;
        public int Damage;
        public int AtkBuff;
        public int HpBuff;
        public bool Tapped;
        public bool Sick;
        public long EnterOrder;
        public bool PendingDestroy;

        public int Atk { get { return Math.Max(0, Def.Atk + AtkBuff); } }
        public int MaxHp { get { return Def.Hp + HpBuff; } }
        public int Health { get { return MaxHp - Damage; } }
        public bool Has(Keyword k) { return Def.Has(k); }

        public void ResetBattleState()
        {
            Damage = 0; AtkBuff = 0; HpBuff = 0; Tapped = false; Sick = false; PendingDestroy = false;
        }

        public CardInstance Clone()
        {
            return (CardInstance)MemberwiseClone();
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

        public int UntappedEnergy
        {
            get { int n = 0; foreach (var e in Energy) if (!e.Tapped) n++; return n; }
        }

        public int UntappedEnergyOf(CardColor c)
        {
            int n = 0; foreach (var e in Energy) if (!e.Tapped && e.Def.Color == c) n++; return n;
        }

        public int EnergyOf(CardColor c)
        {
            int n = 0; foreach (var e in Energy) if (e.Def.Color == c) n++; return n;
        }

        public PlayerState Clone(Dictionary<int, CardInstance> map)
        {
            var p = (PlayerState)MemberwiseClone();
            p.Deck = CloneList(Deck, map);
            p.Hand = CloneList(Hand, map);
            p.Energy = CloneList(Energy, map);
            p.Battle = CloneList(Battle, map);
            p.Graveyard = CloneList(Graveyard, map);
            return p;
        }

        static List<CardInstance> CloneList(List<CardInstance> src, Dictionary<int, CardInstance> map)
        {
            var l = new List<CardInstance>(src.Count);
            foreach (var c in src) { var cc = c.Clone(); map[cc.Id] = cc; l.Add(cc); }
            return l;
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
        public int Player;
        public int CardId;
        public Target Target;

        public static GameAction Charge(int p, int cardId) { return new GameAction { Type = ActionType.Charge, Player = p, CardId = cardId, Target = Target.None }; }
        public static GameAction Play(int p, int cardId, Target t) { return new GameAction { Type = ActionType.Play, Player = p, CardId = cardId, Target = t }; }
        public static GameAction Attack(int p, int attackerId, Target t) { return new GameAction { Type = ActionType.Attack, Player = p, CardId = attackerId, Target = t }; }
        public static GameAction EndTurn(int p) { return new GameAction { Type = ActionType.EndTurn, Player = p, Target = Target.None }; }
        public static GameAction Concede(int p) { return new GameAction { Type = ActionType.Concede, Player = p, Target = Target.None }; }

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
