using System;
using System.Collections.Generic;
using MiraesChronicle.Core;

namespace MiraesChronicle.AI
{
    /// <summary>
    /// CPU プレイヤー。1 アクションずつ決める（仕様 §13）。
    /// 合法手はエンジンから列挙し、カード使用と攻撃は「エンジンの複製で実行して盤面評価」する貪欲法。
    /// 評価には公開情報（盤面・ライフ・自分の手札枚数）だけを使い、相手の手札・山札の中身は見ない。
    /// 強さの段階（弱い・普通・強い）は「MC-20261223-02: 強さの段階」から下。どの段階も手札・資源の上乗せはなく、違いは読みと選び方だけ。
    /// 手札破壊は複製の中で実際に捨てるが、Evaluate は相手の手札を見ないので、何が捨てられたかは判断に影響しない。
    /// </summary>
    public sealed class CpuPlayer
    {
        public readonly int Me;
        /// <summary>採用するのに必要な最低評価上昇量。</summary>
        public double PlayThreshold = 0.25;
        /// <summary>v0.8 手札破壊 1 枚あたりの補正（PlayBias に足す）。</summary>
        public const double DiscardBias = 1.0;
        /// <summary>v0.8 堅牢を持つユニットの評価の上乗せ。</summary>
        public const double SturdyValue = 0.8;

        /// <summary>MC-20261223-02: 強さの段階。null は段階を入れる前の CPU（baseline・比較用に判断を変えない）。</summary>
        public readonly CpuLevel? Level;

        public CpuPlayer(int me) { Me = me; }
        public CpuPlayer(int me, CpuLevel level) { Me = me; Level = level; }

        public GameAction Decide(GameEngine engine)
        {
            // MC-20261214-01: 隠匿情報（相手の手札・山札の順序）を構造的に参照できないよう、
            // 判断は必ず自分視点の複製（CloneForPlayer）に対して行う。
            if (!Level.HasValue) return DecideGreedy(engine.CloneForPlayer(Me));
            uint noise;
            var view = SealedView(engine, out noise);
            switch (Level.Value)
            {
                case CpuLevel.Weak: return DecideWeak(view, new GameRng((int)(noise & 0x7fffffff)));
                case CpuLevel.Strong: return DecideStrong(view);
                default: return DecideNormal(view);
            }
        }

        GameAction DecideGreedy(GameEngine engine)
        {
            var s = engine.State;
            if (s.IsOver) return GameAction.EndTurn(Me);

            // マリガン：コスト6以上のカードを引き直す（簡易ヒューリスティック）
            if (s.InMulligan)
            {
                if (s.Players[Me].MulliganDone) return GameAction.EndTurn(Me);
                var back = new List<int>();
                foreach (var c in s.Players[Me].Hand) if (c.Def.Cost >= 6) back.Add(c.Id);
                return GameAction.Mulligan(Me, back.ToArray());
            }

            // 選択待ち（残響消去・交錯・誘発順序・手札破壊の選択）：合法手から決定的に選ぶ
            if (s.Pending.Kind != PendingChoiceKind.None)
            {
                if (s.Pending.Player != Me) return GameAction.EndTurn(Me);
                var choices = engine.GetLegalActions(Me);
                if (choices.Count == 0) return GameAction.EndTurn(Me);
                if (s.Pending.Kind == PendingChoiceKind.Contact)
                {
                    var pick = choices[choices.Count - 1]; // 見送り
                    double value = Simulate(engine, pick);
                    foreach (var option in choices)
                    {
                        if (option.ContactFaction == Faction.None) continue;
                        double score = Simulate(engine, option);
                        if (score > value || (score == value && pick.ContactFaction == Faction.None))
                        { pick = option; value = score; }
                    }
                    return pick;
                }
                if (s.Pending.Kind == PendingChoiceKind.Synergy) return ChooseSynergy(s, choices);
                if (s.Pending.Kind == PendingChoiceKind.DiscardChoice)
                {
                    GameAction best = choices[0]; int bestCost = int.MaxValue;
                    foreach (var a in choices)
                    {
                        var c = s.Find(a.DiscardId);
                        int cost = c != null ? c.Def.Cost : int.MaxValue;
                        if (cost < bestCost) { bestCost = cost; best = a; }
                    }
                    return best;
                }
                return choices[0];
            }

            if (s.Active != Me) return GameAction.EndTurn(Me);
            if (s.ActionsThisTurn >= Rules.ActionLimitPerTurn - 1) return GameAction.EndTurn(Me);

            var legal = Canonical(engine.GetLegalActions(Me));

            int remaining = 128; // 盤面枚数に上限がないため、誘引の組合せ探索に上限を設ける
            var lethal = Lethal(engine, ref remaining);
            if (lethal.HasValue) return lethal.Value;

            // 1. チャージ
            var charge = DecideCharge(engine, legal);
            if (charge.HasValue) return charge.Value;

            double baseline = Evaluate(s, Me);

            // 1.5 属性反応（MC-20261214-01）：複製で実行して盤面評価し、得なら発動する
            GameAction? bestReact = null; double bestReactGain = PlayThreshold;
            foreach (var a in legal)
            {
                if (a.Type != ActionType.React) continue;
                foreach (var candidate in ReactionTargets(engine, a))
                {
                    if (Level == CpuLevel.Normal && IsWastedReaction(engine, candidate)) continue;
                    double gain = Simulate(engine, candidate) - baseline;
                    if (gain > bestReactGain) { bestReactGain = gain; bestReact = candidate; }
                }
            }
            if (bestReact.HasValue) return bestReact.Value;

            // 2. カード使用（シミュレーション評価）
            GameAction? bestPlay = null; double bestPlayGain = PlayThreshold;
            foreach (var a in legal)
            {
                if (a.Type != ActionType.Play) continue;
                double gain = SimulatePlay(engine, a) - baseline + PlayBias(engine, a);
                if (IsBadBoardWipe(engine, a)) continue;
                if (gain > bestPlayGain) { bestPlayGain = gain; bestPlay = a; }
            }
            if (bestPlay.HasValue)
            {
                // 全体除去の前に、それで死ぬ自軍ユニットで先に攻撃しておく
                var pre = AttackBeforeWipe(engine, bestPlay.Value, legal, baseline);
                if (pre.HasValue) return pre.Value;
                return bestPlay.Value;
            }

            // 3. 攻撃
            GameAction? bestAtk = null; double bestAtkGain = 0.0;
            foreach (var a in legal)
            {
                if (a.Type != ActionType.Attack) continue;
                var after = engine.CloneEngine();
                if (!after.Apply(a).Ok) continue;
                double gain = Evaluate(after.State, Me) - baseline;
                if (engine.OpponentHasGuard(Me) && after.State.FindOnBattle(a.CardId) == null
                    && after.State.FindOnBattle(a.Target.UnitId) == null) gain -= UnitValue(s.Find(a.CardId));
                if (gain > bestAtkGain) { bestAtkGain = gain; bestAtk = a; }
            }
            if (bestAtk.HasValue) return bestAtk.Value;

            return GameAction.EndTurn(Me);
        }

        /// <summary>残響がこの数以上あるときだけ、ノマドのシナジーで残響を消費して引く（反応の分を残す）。</summary>
        const int NomadConsumeFrom = 3;

        /// <summary>
        /// MC-20261223-08: 勢力シナジーの選択。評価関数は残響や手札の質を見ないので、簡単な決まりで選ぶ。
        /// ゲート＝まだ攻撃できるユニットのうち攻撃力が最も高い 1 体。ノマド＝残響 3 個以上なら最も多い属性を消費して引く。
        /// アビス＝当分使えない重い札、エネルギーが足りた後は軽い札を戻す。どちらも無ければしない。
        /// </summary>
        GameAction ChooseSynergy(GameState s, List<GameAction> choices)
        {
            var p = s.Players[Me];
            var best = choices[choices.Count - 1]; // アビス・ノマドの末尾は「しない」
            double bestScore = double.NegativeInfinity;
            if (s.Pending.SynergyFaction != Faction.Gate && p.Deck.Count == 0) return best;
            if (s.Pending.SynergyFaction == Faction.Nomad && p.ResonanceTotal < NomadConsumeFrom) return best;
            foreach (var a in choices)
            {
                double score;
                if (s.Pending.SynergyFaction == Faction.Gate)
                {
                    var u = s.FindOnBattle(a.Target.UnitId);
                    score = u.Atk + (CanStillAct(u, s) ? 100 : 0);
                }
                else if (s.Pending.SynergyFaction == Faction.Nomad)
                {
                    if (!a.ConsumeResonance) continue;
                    score = p.ResonanceOf((CardColor)a.ConsumeColor);
                }
                else
                {
                    var c = s.Find(a.DiscardId);
                    if (c == null) continue;
                    int energy = p.Energy.Count;
                    if (c.Def.Cost > energy + 2) score = 100 + c.Def.Cost;
                    else if (energy >= 6 && c.Def.Cost <= 2) score = 10 - c.Def.Cost;
                    else continue;
                }
                if (score > bestScore) { bestScore = score; best = a; }
            }
            return best;
        }

        /// <summary>
        /// MC-20261215-05: 自分が選ぶ捨てる札の選択肢（DiscardChosen）を除いた合法手。
        /// CPU は従来どおりエンジンの既定（コスト最小）で捨てる札を決める（判断と対局結果を変えないため）。
        /// </summary>
        static List<GameAction> Canonical(List<GameAction> legal)
        {
            var list = new List<GameAction>(legal.Count);
            foreach (var a in legal) if (!a.DiscardChosen) list.Add(a);
            return list;
        }

        // 直接攻撃が通るときは順序を固定。誘引中は突破できる攻撃順を複製で確認する。
        GameAction? Lethal(GameEngine engine, ref int remaining)
        {
            var s = engine.State;
            int potential = 0;
            foreach (var u in s.Players[Me].Battle)
                if (engine.CheckAttacker(Me, u.Id) == FailReason.None)
                    potential += (u.Atk + u.AttackPlayerBonus) * ((u.ExtraActionUsed ? 2 : 1) - u.ActionsUsed);
            if (potential < s.Opponent(Me).Life) return null;
            bool guard = engine.OpponentHasGuard(Me);
            if (guard)
            {
                int shields = 0, pierce = 0;
                foreach (var d in s.Opponent(Me).Battle) if (d.IsAttackLure) shields += d.Health;
                foreach (var u in s.Players[Me].Battle)
                    if (u.Has(Keyword.Pierce) && engine.CheckAttacker(Me, u.Id) == FailReason.None)
                        pierce += u.Atk * ((u.ExtraActionUsed ? 2 : 1) - u.ActionsUsed);
                if (potential - shields < s.Opponent(Me).Life && pierce < s.Opponent(Me).Life) return null;
            }
            foreach (var u in s.Players[Me].Battle)
            {
                foreach (var target in engine.GetAttackTargets(Me, u.Id))
                {
                    if (!guard && target.Kind != TargetKind.Player) continue;
                    if (--remaining < 0) return null;
                    var attack = GameAction.Attack(Me, u.Id, target);
                    var next = engine.CloneEngine();
                    if (!next.Apply(attack).Ok) continue;
                    if (next.State.Winner == Me || (!next.State.IsOver && Lethal(next, ref remaining).HasValue)) return attack;
                    if (!guard) return null;
                }
            }
            return null;
        }

        // 自動選択の先頭が無傷・軽減持ちでも、他の有効な対象を評価する。
        IEnumerable<GameAction> ReactionTargets(GameEngine engine, GameAction action)
        {
            yield return action;
            var r = Reactions.Get((CardColor)action.ReactionA, (CardColor)action.ReactionB);
            if (r.Slots.Count != 1 || r.Slots[0].Max != 1) yield break;
            foreach (var t in engine.GetValidReactionTargets(Me, r, 0, null))
            {
                if (action.Targets != null && action.Targets.Exists(x => x.SameAs(t))) continue;
                var candidate = action;
                candidate.Targets = new List<Target> { t };
                yield return candidate;
            }
        }

        static bool HasKind(CardDefinition d, EffectKind k)
        {
            foreach (var e in d.Effects) if (e.Kind == k) return true;
            return false;
        }

        static int MaxHandCost(PlayerState p, int excludeId)
        {
            int m = 0;
            foreach (var h in p.Hand) if (h.Id != excludeId) m = Math.Max(m, h.Def.Cost);
            return m;
        }

        /// <summary>カード使用の評価。アンタップ効果は 1 手先（次のカード使用）まで読む。</summary>
        double SimulatePlay(GameEngine engine, GameAction a)
        {
            var clone = engine.CloneEngine();
            var r = clone.Apply(a);
            if (!r.Ok) return double.NegativeInfinity;
            SettleSynergy(clone);
            double v = Evaluate(clone.State, Me);
            var c = engine.State.Find(a.CardId);
            if (c == null || clone.State.IsOver) return v;
            var me = engine.State.Players[Me];
            var after = clone.State.Players[Me];
            if (HasKind(c.Def, EffectKind.UntapEnergy))
            {
                // 1 手先: アンタップしたエネルギーで使えるカードの最善
                double best = v;
                foreach (var b in clone.GetLegalActions(Me))
                {
                    if (b.Type != ActionType.Play || b.DiscardChosen) continue;
                    var c2 = clone.CloneEngine();
                    if (!c2.Apply(b).Ok) continue;
                    best = Math.Max(best, Evaluate(c2.State, Me) + PlayBias(clone, b));
                }
                v = best;
            }
            if (HasKind(c.Def, EffectKind.ExtraCharge))
            {
                // 追加チャージの権利: 手札が残り、まだエネルギーが足りないときだけ価値がある
                bool increased = after.ChargeAllowance > me.ChargeAllowance;
                if (increased && after.Hand.Count >= 1 && after.Energy.Count < Math.Max(6, MaxHandCost(after, -1))) v += 1.5;
            }
            return v;
        }

        double Simulate(GameEngine engine, GameAction a)
        {
            var clone = engine.CloneEngine();
            var r = clone.Apply(a);
            if (!r.Ok) return double.NegativeInfinity;
            SettleSynergy(clone);
            return Evaluate(clone.State, Me);
        }

        /// <summary>試した手でシナジーの選択が残ったら、実際に選ぶ内容まで進めてから評価する。</summary>
        void SettleSynergy(GameEngine e)
        {
            while (!e.State.IsOver && e.State.Pending.Kind == PendingChoiceKind.Synergy && e.State.Pending.Player == Me)
                if (!e.Apply(ChooseSynergy(e.State, e.GetLegalActions(Me))).Ok) return;
        }

        /// <summary>評価値の小さな補正（同点時は高コストを先に、対象なし不発は避ける）。</summary>
        static double PlayBias(GameEngine engine, GameAction a)
        {
            var c = engine.State.Find(a.CardId);
            if (c == null) return 0;
            double b = c.Def.Cost * 0.05;
            var me = engine.State.Players[c.Owner];
            foreach (var e in c.Def.Effects)
                if (e.Kind == EffectKind.Boost && me.Energy.Count < Math.Max(5, MaxHandCost(me, c.Id))) b += 0.6 * e.Amount;
            if (c.Def.Type == CardType.Unit && c.Def.PlayTargetEffect != null && a.Target.IsNone) b -= 0.3;
            // v0.8 手札破壊（PROPOSAL_v0.8 §9.2）: 相手の手札の「枚数」（公開情報）だけで評価する。中身は見ない
            int oppHand = engine.State.Opponent(c.Owner).Hand.Count;
            foreach (var e in c.Def.Effects)
                if (e.Kind == EffectKind.Discard) b += DiscardBias * Math.Min(e.Amount, oppHand);
            return b;
        }

        // ------------------------------------------------------------ 評価関数

        public static double Evaluate(GameState s, int me)
        {
            if (s.IsOver)
            {
                if (s.Winner == me) return 100000;
                if (s.Winner == 1 - me) return -100000;
                return -5000;
            }
            var my = s.Players[me];
            var op = s.Players[1 - me];
            double v = 0;
            v += LifeValue(my.Life) - LifeValue(op.Life) * 1.05;
            foreach (var u in my.Battle) v += UnitValue(u);
            foreach (var u in op.Battle) v -= UnitValue(u) * 1.1;
            v += 1.3 * Math.Min(my.Hand.Count, 8);
            v += 0.6 * Math.Min(my.Energy.Count, 9);
            return v;
        }

        static double LifeValue(int life)
        {
            // ライフが少ないほど 1 点の価値が高い
            if (life <= 0) return -50;
            return life <= 8 ? life * 1.4 + (8 * -0.4) : life;
        }

        public static double UnitValue(CardInstance u)
        {
            double v = 0.6 + u.Atk + u.Health * 0.75;
            if (u.Has(Keyword.Guard)) v += 1.0;
            if (u.Has(Keyword.Lifesteal)) v += u.Atk * 0.4;
            if (u.Has(Keyword.Pierce)) v += 0.5;
            if (u.Has(Keyword.Haste)) v += 0.2;
            if (u.Has(Keyword.Sturdy)) v += SturdyValue;
            return v;
        }


        static bool HitsOwnUnits(CardDefinition d)
        {
            foreach (var e in d.Effects) if (e.Kind == EffectKind.Damage && e.Target == TargetRule.AllUnits) return true;
            return false;
        }

        /// <summary>自軍の損失が相手の損失より大きい全体ダメージは使わない（勝ちになる場合を除く）。</summary>
        bool IsBadBoardWipe(GameEngine engine, GameAction a)
        {
            var c = engine.State.Find(a.CardId);
            if (c == null || !HitsOwnUnits(c.Def)) return false;
            var clone = engine.CloneEngine();
            if (!clone.Apply(a).Ok) return true;
            if (clone.State.IsOver && clone.State.Winner == Me) return false;
            double myLoss = LostValue(engine.State, clone.State, Me);
            double opLoss = LostValue(engine.State, clone.State, 1 - Me);
            return myLoss > opLoss;
        }

        static double LostValue(GameState before, GameState after, int p)
        {
            double lost = 0;
            foreach (var u in before.Players[p].Battle)
            {
                bool alive = false;
                foreach (var v in after.Players[p].Battle) if (v.Id == u.Id) { alive = true; break; }
                if (!alive) lost += UnitValue(u);
            }
            return lost;
        }

        GameAction? AttackBeforeWipe(GameEngine engine, GameAction play, List<GameAction> legal, double baseline)
        {
            var c = engine.State.Find(play.CardId);
            if (c == null || !HitsOwnUnits(c.Def)) return null;
            var clone = engine.CloneEngine();
            if (!clone.Apply(play).Ok) return null;
            var survivors = new HashSet<int>();
            foreach (var v in clone.State.Players[Me].Battle) survivors.Add(v.Id);
            GameAction? best = null; double bestGain = double.NegativeInfinity;
            foreach (var a in legal)
            {
                if (a.Type != ActionType.Attack || survivors.Contains(a.CardId)) continue;
                double g = Simulate(engine, a) - baseline;
                if (g > bestGain) { bestGain = g; best = a; }
            }
            return best;
        }

        // ------------------------------------------------------------ チャージ判断（レビュー A の R-3）

        GameAction? DecideCharge(GameEngine engine, List<GameAction> legal)
        {
            var s = engine.State;
            var p = s.Players[Me];
            if (p.ChargedThisTurn || p.Hand.Count == 0) return null;
            bool second = p.ChargesUsed >= 1;
            bool anyCharge = false;
            foreach (var a in legal) if (a.Type == ActionType.Charge) { anyCharge = true; break; }
            if (!anyCharge) return null;

            int energy = p.Energy.Count;
            int maxCost = 0;
            foreach (var h in p.Hand) maxCost = Math.Max(maxCost, h.Def.Cost);

            // チャージしない条件
            if (second && !(p.Hand.Count >= 2 && (energy < maxCost || energy < 6))) return null;
            if (energy >= maxCost && energy >= 6) return null;
            if (energy >= 9) return null;
            if (p.Hand.Count == 1 && engine.CheckPlay(Me, p.Hand[0].Id) == FailReason.None) return null;

            // 手札の属性需要
            var need = new int[Rules.ColorCount];
            foreach (var h in p.Hand) need[(int)h.Def.Color]++;

            CardInstance best = null; double bestScore = double.NegativeInfinity;
            foreach (var h in p.Hand)
            {
                double sc = 0;
                var col = h.Def.Color;
                bool missing = col != CardColor.Neutral && p.EnergyOf(col) == 0;
                // 足りない属性を補う（他にその属性のカードがある）
                if (missing && need[(int)col] >= 2) sc += 4;
                else if (missing) sc += 1.5;
                // 同名カードが 2 枚以上
                int dup = 0; foreach (var o in p.Hand) if (o.Def.Id == h.Def.Id) dup++;
                if (dup >= 2) sc += 1.5;
                // 現エネルギー +2 でも使えない高コスト
                if (h.Def.Cost > energy + 2) sc += 2 + (h.Def.Cost - energy - 2) * 0.3;
                // 低コストの小粒は終盤チャージ要員
                if (energy >= 5 && h.Def.Cost <= 2) sc += 1.5;
                // 無属性は属性を満たせないので優先度を下げる
                if (col == CardColor.Neutral) sc -= 2.5;
                // 今使えるカードは残したい
                if (engine.CheckPlay(Me, h.Id) == FailReason.None) sc -= 1.0 + h.Def.Cost * 0.3;
                // 価値の低いカードほどチャージしやすい
                sc -= h.Def.Cost * 0.1;
                if (sc > bestScore || (sc == bestScore && best != null && h.Id < best.Id)) { bestScore = sc; best = h; }
            }
            if (best == null) return null;
            // MC-20261214-01: 生成属性の選択と残響上限時の消去選択を含む合法手をそのまま使う
            GameAction? chosen = null;
            foreach (var a in legal)
            {
                if (a.Type != ActionType.Charge || a.CardId != best.Id) continue;
                if (a.EraseColors == null || a.EraseColors.Length == 0) { chosen = a; break; }
                if (chosen == null) { chosen = a; continue; }
                // 消去は最も多く持っている属性から（同数は先に見つけた方）
                int cur = p.ResonanceOf((CardColor)a.EraseColors[0]);
                int prev = p.ResonanceOf((CardColor)chosen.Value.EraseColors[0]);
                if (cur > prev) chosen = a;
            }
            return chosen ?? GameAction.Charge(Me, best.Id);
        }

        // ============================================================ MC-20261223-02: 強さの段階

        /// <summary>
        /// 段階つき CPU が見る状態。CloneForPlayer に加えて、両者の山札の中身（自分の山札の並びを含む）を未知カードにし、
        /// 本番の乱数・seed・行動ログを消す。人のプレイヤーが知り得ないものは、どの段階からも構造的に見えない。
        /// noise は「弱い」の手のぶれに使う値（同じ局面なら同じ値なので、対局は seed で再現できる）。
        /// </summary>
        GameEngine SealedView(GameEngine engine, out uint noise)
        {
            var src = engine.State;
            noise = Mix(Mix(Mix(0x51ED270Bu, (uint)src.Seed), (uint)(src.TurnNumber * 64 + src.ActionsThisTurn)), (uint)(src.ActionLog.Count * 2 + Me));
            var view = engine.CloneForPlayer(Me);
            var s = view.State;
            foreach (var p in s.Players) foreach (var c in p.Deck) c.Def = CardDatabase.UnknownDef;
            s.RngState = Mix(noise, 0xA5A5A5A5u) | 1u;
            s.Seed = 0;
            s.ActionLog.Clear();
            return view;
        }

        static uint Mix(uint h, uint v)
        {
            unchecked
            {
                h ^= v; h *= 0x9E3779B1u; h ^= h >> 15; h *= 0x85EBCA77u; h ^= h >> 13;
                return h;
            }
        }

        static bool IsUnknown(GameState s, int cardId)
        {
            var c = s.Find(cardId);
            return c != null && c.Def == CardDatabase.UnknownDef;
        }

        bool CanStillAct(CardInstance u, GameState s)
        {
            return u.ActionsUsed < (u.ExtraActionUsed ? 2 : 1) && (!u.Sick || u.Has(Keyword.Haste)) && u.DelayedUntilTurn != s.TurnNumber;
        }

        // ------------------------------------------------------------ 普通

        /// <summary>
        /// 普通：従来の貪欲法。違いは 2 つだけ。交錯は 2 枚を見比べて選ぶ。
        /// このターンしか続かない攻撃強化の反応を、もう攻撃できないユニットに使わない（残響の無駄遣いをしない）。
        /// </summary>
        GameAction DecideNormal(GameEngine view)
        {
            var s = view.State;
            if (s.Pending.Kind == PendingChoiceKind.Draft && s.Pending.Player == Me) return PickDraft(view);
            return DecideGreedy(view);
        }

        GameAction PickDraft(GameEngine view)
        {
            var choices = view.GetLegalActions(Me);
            var best = choices[0]; double bestScore = double.NegativeInfinity;
            var me = view.State.Players[Me];
            foreach (var a in choices)
            {
                var d = CardDatabase.Get(a.DraftDefId);
                double sc = d.Atk + d.Hp * 0.75 - Math.Max(0, d.Cost - me.Energy.Count - 1) * 3; // このターンのチャージ 1 枚までは待たずに使える
                bool color = false;
                foreach (var c in d.AllColors) if (me.EnergyOf(c) > 0) color = true;
                if (!color) sc -= 3;
                if (sc > bestScore) { bestScore = sc; best = a; }
            }
            return best;
        }

        /// <summary>攻撃力だけの一時強化・追加行動を、攻撃を終えた（またはまだ攻撃できない）ユニットに使う反応か。</summary>
        bool IsWastedReaction(GameEngine engine, GameAction a)
        {
            var r = Reactions.Get((CardColor)a.ReactionA, (CardColor)a.ReactionB);
            if (r == null || a.Targets == null || r.Slots.Count == 0 || r.Slots[0].Rule == TargetRule.EnemyUnit) return false;
            bool attackBuff = false, extra = false;
            foreach (var st in r.Steps)
            {
                if (st.Kind == ReactionStepKind.Buff && st.Amount > 0) attackBuff = true;
                if (st.Kind == ReactionStepKind.ExtraAction) extra = true;
            }
            if (!attackBuff && !extra) return false;
            foreach (var t in a.Targets)
            {
                var u = engine.State.FindOnBattle(t.UnitId);
                if (u == null) continue;
                if (CanStillAct(u, engine.State)) return false;
                if (extra && !u.ExtraActionUsed && (!u.Sick || u.Has(Keyword.Haste)) && u.DelayedUntilTurn != engine.State.TurnNumber) return false;
            }
            return true;
        }

        // ------------------------------------------------------------ 弱い

        /// <summary>「弱い」が最善でない手を選ぶ割合（％）。</summary>
        public const int WeakSlipPercent = 35;

        /// <summary>
        /// 弱い：1 手だけ試して選び、ときどき「得ではあるが最善でない手」を選ぶ。攻撃は相手本体に向かいがち。
        /// 反応は、相手ユニット 1 体を倒せる単純な場面でだけ使う（カード連動・温存・接触の見極めはしない）。
        /// </summary>
        GameAction DecideWeak(GameEngine view, GameRng rng)
        {
            var s = view.State;
            if (s.IsOver) return GameAction.EndTurn(Me);
            if (s.InMulligan) return s.Players[Me].MulliganDone ? GameAction.EndTurn(Me) : GameAction.Mulligan(Me, new int[0]);
            if (s.Pending.Kind != PendingChoiceKind.None)
            {
                var choices = s.Pending.Player == Me ? view.GetLegalActions(Me) : null;
                return choices == null || choices.Count == 0 ? GameAction.EndTurn(Me) : choices[rng.Next(choices.Count)];
            }
            if (s.Active != Me || s.ActionsThisTurn >= Rules.ActionLimitPerTurn - 1) return GameAction.EndTurn(Me);

            var legal = Canonical(view.GetLegalActions(Me));
            if (!view.OpponentHasGuard(Me))
            {
                int budget = 1;
                var lethal = Lethal(view, ref budget);
                if (lethal.HasValue) return lethal.Value;
            }
            var charge = DecideCharge(view, legal);
            if (charge.HasValue) return charge.Value;

            double baseline = Evaluate(s, Me);
            foreach (var a in legal)
                if (a.Type == ActionType.React && KillsOneTarget(view, a)) return a;

            var plays = new List<KeyValuePair<double, GameAction>>();
            var attacks = new List<KeyValuePair<double, GameAction>>();
            foreach (var a in legal)
            {
                if (a.Type == ActionType.Play && a.LinkedA < 0)
                {
                    double gain = SimulatePlay(view, a) - baseline + PlayBias(view, a);
                    if (gain > PlayThreshold && !IsBadBoardWipe(view, a)) plays.Add(new KeyValuePair<double, GameAction>(gain, a));
                }
                else if (a.Type == ActionType.Attack)
                {
                    double gain = Simulate(view, a) - baseline;
                    if (gain > 0) attacks.Add(new KeyValuePair<double, GameAction>(gain, a));
                }
            }
            if (plays.Count > 0) return PickWithSlips(plays, rng, false);
            if (attacks.Count > 0) return PickWithSlips(attacks, rng, true);
            return GameAction.EndTurn(Me);
        }

        static GameAction PickWithSlips(List<KeyValuePair<double, GameAction>> options, GameRng rng, bool preferFace)
        {
            if (rng.Next(100) < WeakSlipPercent)
            {
                if (preferFace) foreach (var o in options) if (o.Value.Target.Kind == TargetKind.Player) return o.Value;
                return options[rng.Next(options.Count)].Value;
            }
            var best = options[0];
            foreach (var o in options) if (o.Key > best.Key) best = o;
            return best.Value;
        }

        bool KillsOneTarget(GameEngine view, GameAction a)
        {
            var r = Reactions.Get((CardColor)a.ReactionA, (CardColor)a.ReactionB);
            if (r == null || r.Category != ReactionCategoryKind.Attack || r.Slots.Count == 0 || r.Slots[0].Rule != TargetRule.EnemyUnit) return false;
            if (a.Targets == null || a.Targets.Count != 1) return false;
            var next = view.CloneEngine();
            return next.Apply(a).Ok && !(next.State.IsOver && next.State.Winner != Me) && next.State.FindOnBattle(a.Targets[0].UnitId) == null;
        }

        // ------------------------------------------------------------ 強い

        /// <summary>1 回の判断で試す手の上限（考え時間の上限。時計ではなく回数なので、対局は seed で再現できる）。</summary>
        public int NodeBudget = 500;
        public int BeamWidth = 8;
        public int MaxPlanDepth = 9;
        /// <summary>相手の返しのターンまで読む候補の数。</summary>
        public int ReplyWidth = 8;
        /// <summary>直前の判断で試した手の数（測定・テスト用）。</summary>
        public int LastNodes { get; private set; }

        sealed class Plan
        {
            public GameEngine Engine;
            public GameAction First;
            public double Score;
        }

        /// <summary>
        /// 強い：自分のターンの手順（チャージ・使用・反応・攻撃・選択）を組で探し、有望な手順については
        /// 相手の返しのターン（いま盤面にいるユニットの攻撃）まで進めてから比べ、最善の手順の 1 手目を打つ。
        /// </summary>
        GameAction DecideStrong(GameEngine view)
        {
            LastNodes = 0;
            var s = view.State;
            if (s.IsOver) return GameAction.EndTurn(Me);
            if (s.InMulligan) return s.Players[Me].MulliganDone ? GameAction.EndTurn(Me) : StrongMulligan(s);
            bool choosing = s.Pending.Kind != PendingChoiceKind.None;
            if (choosing ? s.Pending.Player != Me : s.Active != Me || s.ActionsThisTurn >= Rules.ActionLimitPerTurn - 1) return GameAction.EndTurn(Me);
            if (!choosing)
            {
                int remaining = 128;
                var lethal = Lethal(view, ref remaining);
                if (lethal.HasValue) return lethal.Value;
            }

            var finals = new List<Plan>();
            var beam = new List<Plan> { new Plan { Engine = view, First = GameAction.EndTurn(Me), Score = StrongValue(s, true) } };
            var seen = new HashSet<ulong>();
            if (!choosing) finals.Add(beam[0]);
            for (int depth = 0; depth < MaxPlanDepth && beam.Count > 0 && LastNodes < NodeBudget; depth++)
            {
                var next = new List<Plan>();
                foreach (var plan in beam)
                {
                    foreach (var a in StrongMoves(plan.Engine))
                    {
                        if (LastNodes >= NodeBudget && next.Count > 0) break;
                        var e = plan.Engine.CloneEngine();
                        LastNodes++;
                        if (!e.Apply(a).Ok) continue;
                        SettleOpponentChoices(e);
                        var first = depth == 0 ? a : plan.First;
                        if (e.State.IsOver)
                        {
                            if (e.State.Winner == Me) return first;
                            continue;
                        }
                        if (!seen.Add(Fingerprint(e.State))) continue;
                        next.Add(new Plan { Engine = e, First = first, Score = StrongValue(e.State, true) });
                    }
                }
                next.Sort((x, y) => y.Score.CompareTo(x.Score));
                if (next.Count > BeamWidth) next.RemoveRange(BeamWidth, next.Count - BeamWidth);
                foreach (var n in next) if (n.Engine.State.Pending.Kind == PendingChoiceKind.None) finals.Add(n);
                beam = next;
            }
            if (finals.Count == 0)
            {
                if (beam.Count > 0) return beam[0].First;
                var any = view.GetLegalActions(Me); // 選択待ちで候補がすべて負けになるとき
                return any.Count > 0 ? any[0] : GameAction.EndTurn(Me);
            }

            foreach (var f in finals) f.Score = StrongValue(f.Engine.State, false);
            var root = choosing ? null : finals[0];
            finals.Sort((x, y) => y.Score.CompareTo(x.Score));
            if (finals.Count > ReplyWidth) finals.RemoveRange(ReplyWidth, finals.Count - ReplyWidth);
            if (root != null && !finals.Contains(root)) finals.Add(root);
            Plan best = null; double bestScore = double.NegativeInfinity;
            foreach (var f in finals)
            {
                double sc = ScoreAfterReply(f.Engine);
                if (best == null || sc > bestScore) { best = f; bestScore = sc; }
            }
            return best.First;
        }

        /// <summary>引き直し：コスト 5 以上と、重なったコスト 4 を戻す（序盤に動ける手札を優先する）。</summary>
        GameAction StrongMulligan(GameState s)
        {
            var back = new List<int>(); int fours = 0;
            foreach (var c in s.Players[Me].Hand)
                if (c.Def.Cost >= 5 || (c.Def.Cost == 4 && ++fours > 1)) back.Add(c.Id);
            return GameAction.Mulligan(Me, back.ToArray());
        }

        IEnumerable<GameAction> StrongMoves(GameEngine e)
        {
            var s = e.State;
            bool choosing = s.Pending.Kind != PendingChoiceKind.None;
            if (!choosing && s.ActionsThisTurn >= Rules.ActionLimitPerTurn - 1) yield break;
            foreach (var a in e.GetLegalActions(Me))
            {
                if (choosing) { yield return a; continue; }
                if (a.Type == ActionType.EndTurn || a.DiscardChosen) continue;
                // 読みの途中で引いたカードは中身を知らないので使わない
                if ((a.Type == ActionType.Play || a.Type == ActionType.Charge) && IsUnknown(s, a.CardId)) continue;
                if (a.Type != ActionType.React) { yield return a; continue; }
                foreach (var t in ReactionTargets(e, a)) if (!IsWastedReaction(e, t)) yield return t;
            }
        }

        /// <summary>読みの途中で相手に選択が回ったら（手札を捨てる選択など）、先頭の合法手で進める。相手の手札の中身は未知のまま。</summary>
        void SettleOpponentChoices(GameEngine e)
        {
            for (int i = 0; i < 8 && !e.State.IsOver && e.State.Pending.Kind != PendingChoiceKind.None && e.State.Pending.Player != Me; i++)
            {
                var c = e.GetLegalActions(1 - Me);
                if (c.Count == 0 || !e.Apply(c[0]).Ok) return;
            }
        }

        /// <summary>手順の違いだけで同じになる局面をまとめるための値。</summary>
        static ulong Fingerprint(GameState s)
        {
            unchecked
            {
                ulong h = (ulong)s.Pending.Kind * 1000003UL + (ulong)s.FusionGauge * 7919UL;
                foreach (var p in s.Players)
                {
                    ulong z = 0;
                    foreach (var c in p.Hand) z += Scramble((ulong)c.Id * 4 + 1 + DefKey(c));
                    foreach (var c in p.Energy) z += Scramble((ulong)c.Id * 64 + (ulong)c.EffectiveChargeColor * 4 + (c.Tapped ? 3UL : 2UL));
                    foreach (var u in p.Battle)
                        z += Scramble(DefKey(u) + ((((((ulong)u.Id * 64 + (ulong)u.Atk) * 128 + (ulong)u.Health) * 4 + (ulong)u.ActionsUsed) * 2 + (u.ExtraActionUsed ? 1UL : 0UL)) * 8
                            + (ulong)u.EvasionCharges) * 16 + (u.HasProtection ? 1UL : 0UL) + (u.HasStealth ? 2UL : 0UL) + (ulong)u.Reduction * 4);
                    foreach (var r in p.Resonance) z = z * 31 + (ulong)r;
                    z = z * 1009 + (ulong)(p.Life + 1000);
                    z = z * 31 + (ulong)p.ChargesUsed;
                    foreach (var f in p.ResolvingFactions) z = z * 31 + (ulong)f;
                    ulong moved = 0; // 勢力シナジーの条件に数えるチャージ（置いた枚数が同じでも、どの勢力かで先が変わる）
                    foreach (var f in p.ChargedFactions) moved |= 1UL << (int)f;
                    z = z * 257 + moved;
                    h = Scramble(h + z);
                }
                return h;
            }
        }

        /// <summary>
        /// カードの種類の値。交錯で受け取るカードとトークンは、枝が違うと別の種類でも同じ個体 ID になるので、ID だけでは区別できない。
        /// 実行ごとに変わり得る値だが、同じ局面かどうかの判定にだけ使うので、選ぶ手には影響しない。
        /// </summary>
        static ulong DefKey(CardInstance c) { return (ulong)(uint)c.Def.Id.GetHashCode() << 32; }

        static ulong Scramble(ulong x)
        {
            unchecked { x ^= x >> 30; x *= 0xBF58476D1CE4E5B9UL; x ^= x >> 27; x *= 0x94D049BB133111EBUL; return x ^ (x >> 31); }
        }

        /// <summary>自分のターンを終え、相手の返し（盤面の攻撃。手札は見えないので読まない）を進めた後の評価。</summary>
        double ScoreAfterReply(GameEngine plan)
        {
            var e = plan.CloneEngine();
            LastNodes++;
            if (!e.Apply(GameAction.EndTurn(Me)).Ok) return double.NegativeInfinity;
            SettleOpponentChoices(e);
            if (e.State.IsOver) return Evaluate(e.State, Me);
            int op = 1 - Me;
            for (int i = 0; i < 16 && !e.State.IsOver; i++)
            {
                var attack = BestReplyAttack(e, op);
                if (!attack.HasValue) break;
                LastNodes++;
                if (!e.Apply(attack.Value).Ok) break;
                SettleOpponentChoices(e);
            }
            if (e.State.IsOver) return Evaluate(e.State, Me);
            return StrongValue(e.State, false);
        }

        /// <summary>相手の攻撃を 1 つ選ぶ（複製を使わず見積もる）。倒せるなら本体、そうでなければ得な交換か本体。</summary>
        static GameAction? BestReplyAttack(GameEngine e, int op)
        {
            var s = e.State;
            var me = s.Players[1 - op];
            int potential = 0;
            bool guard = e.OpponentHasGuard(op);
            foreach (var u in s.Players[op].Battle)
                if (e.CheckAttacker(op, u.Id) == FailReason.None) potential += u.Atk * ((u.ExtraActionUsed ? 2 : 1) - u.ActionsUsed);
            bool faceOnly = !guard && potential >= me.Life;
            GameAction? best = null; double bestGain = 0;
            foreach (var u in s.Players[op].Battle)
            {
                if (e.CheckAttacker(op, u.Id) != FailReason.None) continue;
                foreach (var t in e.GetAttackTargets(op, u.Id))
                {
                    double gain;
                    if (t.Kind == TargetKind.Player) gain = faceOnly ? 1000 + u.Atk : LifeValue(me.Life) - LifeValue(me.Life - u.Atk);
                    else
                    {
                        var d = s.FindOnBattle(t.UnitId);
                        int hit = d.EvasionCharges > 0 ? 0 : Math.Max(0, u.Atk - d.Reduction);
                        int back = u.EvasionCharges > 0 ? 0 : Math.Max(0, d.Atk - u.Reduction);
                        gain = (hit >= d.Health ? UnitValue(d) : hit * 0.75) - (back >= u.Health ? UnitValue(u) : back * 0.75);
                    }
                    if (gain > bestGain) { bestGain = gain; best = GameAction.Attack(op, u.Id, t); }
                }
            }
            return best;
        }

        static readonly double[] EnergyWorth = { 0, 1.9, 3.7, 5.4, 6.9, 8.2, 9.3, 10.1, 10.7, 11.1 };
        static readonly double[] ResonanceWorth = { 0, 0.6, 1.2, 1.7, 2.1, 2.4, 2.5 };

        /// <summary>
        /// 強いの評価。ターン終了で消える修正は数えない（手順を探している途中＝planning のときだけ、まだ攻撃できるユニットの攻撃力を少し見込む）。
        /// 残響・使える手札・エネルギーに価値を付け、反応とチャージの温存・見極めを評価の差で決める。
        /// </summary>
        double StrongValue(GameState s, bool planning)
        {
            if (s.IsOver) return Evaluate(s, Me);
            var my = s.Players[Me]; var op = s.Players[1 - Me];
            double v = LifeValue(my.Life) - LifeValue(op.Life) * 1.05;
            foreach (var u in my.Battle)
            {
                v += LastingValue(u);
                if (planning && CanStillAct(u, s)) v += u.Atk * 0.5;
            }
            foreach (var u in op.Battle) v -= LastingValue(u) * 1.1;
            v += EnergyWorth[Math.Min(my.Energy.Count, 9)];
            v += ResonanceWorth[Math.Min(my.ResonanceTotal, 6)];
            int counted = 0;
            foreach (var c in my.Hand)
            {
                if (++counted > 9) break;
                double w = 1.4;
                if (c.Def != CardDatabase.UnknownDef)
                {
                    w += c.Def.Cost * 0.05 - Math.Min(0.8, Math.Max(0, c.Def.Cost - my.Energy.Count - 1) * 0.2);
                    if (!HasSource(my, c.Def)) w -= 0.4;
                }
                v += w;
            }
            v -= Math.Min(op.Hand.Count, 9) * 1.0;
            if (my.Deck.Count < 4) v -= (4 - my.Deck.Count) * 4;
            return v;
        }

        static bool HasSource(PlayerState p, CardDefinition d)
        {
            foreach (var c in d.AllColors) if (c == CardColor.Neutral || p.EnergyOf(c) > 0) return true;
            return false;
        }

        static double LastingValue(CardInstance u)
        {
            int atk = Math.Max(0, u.Atk - u.TempAtk(DurationKind.UntilTurnEnd)), hp = u.Health - u.TempHp(DurationKind.UntilTurnEnd);
            if (hp <= 0) return 0; // ターンの終わりに倒れる
            return UnitValue(u) + (atk - u.Atk) + (hp - u.Health) * 0.75;
        }
    }
}
