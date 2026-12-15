using System;
using System.Collections.Generic;
using MiraesChronicle.Core;

namespace MiraesChronicle.AI
{
    /// <summary>
    /// CPU プレイヤー。1 アクションずつ決める（仕様 §13）。
    /// 合法手はエンジンから列挙し、カード使用と攻撃は「エンジンの複製で実行して盤面評価」する貪欲法。
    /// 評価には公開情報（盤面・ライフ・自分の手札枚数）だけを使い、相手の手札・山札の中身は見ない。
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

        public CpuPlayer(int me) { Me = me; }

        public GameAction Decide(GameEngine engine)
        {
            // MC-20261214-01: 隠匿情報（相手の手札・山札の順序）を構造的に参照できないよう、
            // 判断は必ず自分視点の複製（CloneForPlayer）に対して行う。
            engine = engine.CloneForPlayer(Me);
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
            return Evaluate(clone.State, Me);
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
    }
}
