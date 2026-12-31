using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using MiraesChronicle.Core;
using MiraesChronicle.Core.Interaction;
using MiraesChronicle.Core.Presentation;
using MiraesChronicle.Core.Puzzle;
using MiraesChronicle.Core.Tutorial;

namespace MiraesChronicle.Tests
{
    /// <summary>MC-20261231-02: 固定局面（パズル）と、炎上連撃の「攻撃時に相手本体へも1ダメージ」。12 問は全手順を総当たりで調べる。</summary>
    static partial class Program
    {
        // ---------------------------------------------------------------- 総当たり

        /// <summary>局面の同一判定に使う文字列。全フィールドをたどる（行動の記録だけ除く）ので、状態の項目が増えても漏れない。</summary>
        static class StateText3102
        {
            static readonly System.Collections.Concurrent.ConcurrentDictionary<Type, FieldInfo[]> fields = new System.Collections.Concurrent.ConcurrentDictionary<Type, FieldInfo[]>();
            public static string Of(GameState s) { var sb = new StringBuilder(4096); Write(sb, s); return sb.ToString(); }

            static void Write(StringBuilder sb, object o)
            {
                if (o == null) { sb.Append('~'); return; }
                if (o is string str) { sb.Append(str).Append(';'); return; }
                if (o is CardDefinition d) { sb.Append(d.Id).Append(';'); return; }
                if (o is bool b) { sb.Append(b ? '1' : '0'); return; }
                if (o is int i) { sb.Append(i).Append(','); return; }
                var t = o.GetType();
                if (t.IsEnum) { sb.Append(Convert.ToInt64(o)).Append(','); return; }
                if (t.IsPrimitive) { sb.Append(o).Append(','); return; }
                if (o is IDictionary dic)
                {
                    var l = new List<string>();
                    foreach (DictionaryEntry e in dic) { var x = new StringBuilder(); Write(x, e.Key); Write(x, e.Value); l.Add(x.ToString()); }
                    l.Sort(string.CompareOrdinal); sb.Append('{'); foreach (var x in l) sb.Append(x); sb.Append('}'); return;
                }
                if (o is IEnumerable en)
                {
                    var l = new List<string>();
                    foreach (var e in en) { var x = new StringBuilder(); Write(x, e); l.Add(x.ToString()); }
                    if (t.IsGenericType && t.GetGenericTypeDefinition() == typeof(HashSet<>)) l.Sort(string.CompareOrdinal);
                    sb.Append('['); foreach (var x in l) sb.Append(x); sb.Append(']'); return;
                }
                sb.Append('(');
                foreach (var f in fields.GetOrAdd(t, k => k.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).Where(f => f.Name != "ActionLog" && f.Name != "Config").ToArray()))
                    Write(sb, f.GetValue(o));
                sb.Append(')');
            }
        }

        sealed class Solve3102
        {
            public PuzzleScenario Scenario;
            public int Visited;
            /// <summary>届かなかった手順の、組（対象なし）ごとの相手の残りライフの最小。</summary>
            public readonly Dictionary<string, int> Missed = new Dictionary<string, int>();
            /// <summary>正解の組（チャージ・使用・反応。対象つき）→ 手順の例。</summary>
            public readonly Dictionary<string, List<GameAction>> Found = new Dictionary<string, List<GameAction>>();
            public bool Solvable { get { return Found.Count > 0; } }

            /// <summary>次点：正解の組を含まない、別の組での相手の残りライフの最小（設計書 3.6 の「次点」と同じ数え方。正解の組の打ち間違いは数えない）。</summary>
            public int NextBest()
            {
                var sets = Sets();
                return Missed.Where(m => !sets.Any(x => Subset(x, m.Key))).Min(m => m.Value);
            }

            public static string Coarse(string key) { return string.Join("|", key.Split('|').Select(x => x.Split('@')[0]).OrderBy(x => x, StringComparer.Ordinal)); }

            /// <summary>対象を除いた組のうち、余分な操作を含まないもの。</summary>
            public List<string> Sets()
            {
                var all = Found.Keys.Select(Coarse).Distinct().ToList();
                return all.Where(x => !all.Any(y => y != x && Subset(y, x))).ToList();
            }
            static bool Subset(string small, string big) { var l = big.Split('|').ToList(); return small.Split('|').All(l.Remove); }
        }

        static IEnumerable<List<Target>> Picks3102(List<Target> valid, ReactionSlot slot)
        {
            int max = Math.Min(slot.Max, valid.Count);
            for (int n = slot.UpTo ? 0 : max; n <= max; n++)
                foreach (var p in Permute3102(valid, n)) yield return p;
        }

        static IEnumerable<List<Target>> Permute3102(List<Target> from, int n)
        {
            if (n == 0) { yield return new List<Target>(); yield break; }
            foreach (var t in from)
                foreach (var rest in Permute3102(from.Where(x => !x.SameAs(t)).ToList(), n - 1)) { rest.Insert(0, t); yield return rest; }
        }

        /// <summary>選べる行動のすべて。エンジンの列挙は反応の対象を 1 通りしか入れないので、対象の選び方を全部に広げる。</summary>
        static IEnumerable<GameAction> Moves3102(GameEngine e, bool react)
        {
            foreach (var a in e.GetLegalActions(0))
            {
                bool linked = a.LinkedA >= 0, single = a.Type == ActionType.React;
                if (!linked && !single) { yield return a; continue; }
                if (!react) continue;
                var r = single ? Reactions.Get((CardColor)a.ReactionA, (CardColor)a.ReactionB) : Reactions.Get((CardColor)a.LinkedA, (CardColor)a.LinkedB);
                Check(r.Slots.Count <= 2, r.Id + " の対象の枠");
                var none = new List<List<Target>> { new List<Target>() };
                foreach (var first in r.Slots.Count > 0 ? Picks3102(e.GetValidReactionTargets(0, r, 0, null), r.Slots[0]) : none)
                    foreach (var second in r.Slots.Count > 1 ? Picks3102(e.GetValidReactionTargets(0, r, 1, first), r.Slots[1]) : none)
                    {
                        var v = a;
                        v.ReactTargetsExplicit = true;
                        if (single) v.Targets = first; else v.LinkedTargets = first;
                        v.Targets2 = second;
                        yield return v;
                    }
            }
        }

        /// <summary>組の 1 項目。@ の後ろは対象。攻撃・終了・選択は組に数えない。</summary>
        static string Item3102(GameState s, GameAction a)
        {
            string Names(IEnumerable<Target> l) { return l == null ? "" : string.Join("+", l.Select(t => t.Kind == TargetKind.Unit ? t.Player + s.Find(t.UnitId).Def.Id : t.ToString())); }
            switch (a.Type)
            {
                case ActionType.Charge: return "charge " + s.Find(a.CardId).Def.Id + ":" + a.ColorChoice;
                case ActionType.React: return "react " + Reactions.Get((CardColor)a.ReactionA, (CardColor)a.ReactionB).Id + "@" + Names(a.Targets) + "/" + Names(a.Targets2);
                case ActionType.Play:
                    return "play " + s.Find(a.CardId).Def.Id + (a.LinkedA >= 0 ? "*" + Reactions.Get((CardColor)a.LinkedA, (CardColor)a.LinkedB).Id : "") + "@" + Names(new[] { a.Target }) + "/" + Names(a.LinkedTargets) + "/" + Names(a.Targets2);
                default: return null;
            }
        }

        static Solve3102 SolveAll3102(PuzzleScenario sc, bool react = true, int? fusion = null)
        {
            var res = new Solve3102 { Scenario = sc };
            var start = Puzzles.Build(sc);
            if (fusion.HasValue) start.FusionGauge = fusion.Value;
            var allies = start.Players[0].Battle.Select(u => u.Id).ToList();
            var seen = new HashSet<string>();
            var path = new List<GameAction>();
            var items = new List<string>();

            // clean は選択待ちの無い最後の局面。選択待ちの途中は複製できないので、clean からの行動を適用し直す
            void Walk(GameEngine clean, List<GameAction> since, GameEngine now)
            {
                string set = string.Join("|", items.OrderBy(x => x, StringComparer.Ordinal));
                if (!seen.Add(StateText3102.Of(now.State) + set)) return;
                res.Visited++;
                foreach (var a in Moves3102(now, react))
                {
                    var e = clean.CloneEngine();
                    foreach (var b in since) Check(e.Apply(b).Ok, "適用し直し");
                    string item = Item3102(e.State, a);
                    var r = e.Apply(a);
                    Check(r.Ok, sc.Id + " " + a + " → " + r.Reason);
                    path.Add(a); if (item != null) items.Add(item);
                    var o = PuzzleSession.Judge(sc, e.State, allies);
                    if (o == PuzzleOutcome.Cleared) res.Found.TryAdd(string.Join("|", items.OrderBy(x => x, StringComparer.Ordinal)), path.ToList());
                    else if (o == PuzzleOutcome.Missed)
                    {
                        string k = Solve3102.Coarse(string.Join("|", items));
                        res.Missed[k] = Math.Min(res.Missed.TryGetValue(k, out int old) ? old : int.MaxValue, e.State.Players[1].Life);
                    }
                    else if (e.State.Pending.Kind == PendingChoiceKind.None) Walk(e, new List<GameAction>(), e);
                    else Walk(clean, new List<GameAction>(since) { a }, e);
                    path.RemoveAt(path.Count - 1); if (item != null) items.RemoveAt(items.Count - 1);
                }
            }
            var root = GameEngine.FromState(start);
            Walk(root, new List<GameAction>(), root);
            return res;
        }

        // ---------------------------------------------------------------- 案内

        static PuzzleSession FollowCues3102(PuzzleScenario sc)
        {
            var t = new PuzzleSession(sc, 3);
            var ism = new InteractionStateMachine(t.Engine, 0);
            var mirror = BoardMirror.FromState(t.Engine.State);
            for (int guard = 0; t.Outcome == PuzzleOutcome.Playing; guard++)
            {
                Check(guard < 90, sc.Id + " の案内が進まない（" + ism.State + "）");
                ism.Sync();
                GameAction? a = null;
                var cue = TutorialCue.For(ism, t.NextStep());
                switch (cue.Kind)
                {
                    case TutorialCueKind.HandCard: ism.ClickHandCard(cue.Id); break;
                    case TutorialCueKind.Unit: a = ism.ClickUnit(cue.Id, t.Engine.State.FindOnBattle(cue.Id).Owner); break;
                    case TutorialCueKind.Leader: a = ism.ClickPlayer(cue.Id); break;
                    case TutorialCueKind.UseButton: a = ism.ChooseUse(); break;
                    case TutorialCueKind.ChargeButton: a = ism.ChooseCharge(); break;
                    case TutorialCueKind.LinkButton: ism.ChooseUseLinked(); break;
                    case TutorialCueKind.ReactButton: ism.OpenReactMenu(); break;
                    case TutorialCueKind.Option: a = ism.ChooseOption(cue.Id); break;
                    case TutorialCueKind.Confirm: a = ism.Confirm(); break;
                    case TutorialCueKind.EndTurn: a = ism.EndTurnPressed(); break;
                    case TutorialCueKind.Cancel: ism.Cancel(); break;
                    default: throw new Exception(sc.Id + " で案内が無い（" + ism.State + "、" + t.HintText(3) + "）");
                }
                if (!a.HasValue) continue;
                var r = t.Apply(a.Value);
                Check(r.Ok, sc.Id + " " + a.Value + " → " + r.Reason);
                foreach (var e in r.Events) mirror.Apply(e);
                Eq("", mirror.Diff(t.Engine.State), sc.Id + " の表示の写し");
            }
            return t;
        }

        static void Do3102(PuzzleSession t, PuzzleMove m)
        {
            var a = m.ToAction(t.Engine.State, 0);
            Check(a.HasValue, t.Scenario.Id + " の手が作れない：" + m.Text);
            var r = t.Apply(a.Value);
            Check(r.Ok, t.Scenario.Id + " " + m.Text + " → " + r.Reason);
        }

        // ---------------------------------------------------------------- 炎上連撃

        static CardInstance Put3102(GameState s, int player, string def)
        {
            var c = new CardInstance { Id = s.NextInstanceId++, Def = CardDatabase.Get(def), Owner = player, Zone = Zone.Battle, EnterOrder = ++s.EnterCounter };
            s.Players[player].Battle.Add(c);
            return c;
        }

        static GameState Field3102()
        {
            var s = new GameState { Active = 0, FirstPlayer = 0, TurnNumber = 5 };
            for (int p = 0; p < 2; p++) s.Players[p] = new PlayerState { Index = p, Life = p == 0 ? 10 : 20, MulliganDone = true };
            s.Players[0].Resonance[(int)CardColor.Fire] = 2;
            return s;
        }

        static void Ok3102(GameEngine e, GameAction a) { var r = e.Apply(a); Check(r.Ok, a + " → " + r.Reason); }
        static void Blaze3102(GameEngine e, CardInstance u)
        {
            var r = GameAction.React(0, CardColor.Fire, CardColor.Fire); r.Targets = new List<Target> { Target.ToUnit(u.Id, 0) };
            Ok3102(e, r);
        }

        /// <summary>--puzzles：パズルと炎上連撃のテストだけを行う（局面を変えたときの検証用）。</summary>
        static int RunPuzzlesOnly()
        {
            RunMc3102Tests();
            Console.WriteLine("Puzzle tests: passed " + passed + ", failed " + failed);
            foreach (var f in failures) Console.WriteLine("  FAIL " + f);
            return failed == 0 ? 0 : 1;
        }

        static void RunMc3102Tests()
        {
            T("MC3102 炎上連撃：ユニットを攻撃しても相手本体に1ダメージ（反応なしでは0）", () =>
            {
                foreach (bool react in new[] { true, false })
                {
                    var s = Field3102(); var u = Put3102(s, 0, "old_golem"); var d = Put3102(s, 1, "old_golem");
                    var e = GameEngine.FromState(s);
                    if (react) Blaze3102(e, u);
                    Ok3102(e, GameAction.Attack(0, u.Id, Target.ToUnit(d.Id, 1)));
                    Eq(react ? 19 : 20, e.State.Players[1].Life, "ユニットへの攻撃");
                    Eq(react ? 1 : 0, e.State.Players[0].ReactionDirectDamageUsed, "反応の本体ダメージの累計");
                }
                var s2 = Field3102(); var u2 = Put3102(s2, 0, "old_golem"); var e2 = GameEngine.FromState(s2);
                Blaze3102(e2, u2); Ok3102(e2, GameAction.Attack(0, u2.Id, Target.ToPlayer(1)));
                Eq(20 - 3 - 4 - 1, e2.State.Players[1].Life, "本体への攻撃は従来どおり");
            });

            T("MC3102 炎上連撃：1ターン3点の上限・貫通・吸収・決着", () =>
            {
                foreach (int used in new[] { 2, 3 })
                {
                    var s = Field3102(); var u = Put3102(s, 0, "old_golem"); var d = Put3102(s, 1, "old_golem"); s.Players[0].ReactionDirectDamageUsed = used;
                    var e = GameEngine.FromState(s); Blaze3102(e, u); Ok3102(e, GameAction.Attack(0, u.Id, Target.ToUnit(d.Id, 1)));
                    Eq(used == 2 ? 19 : 20, e.State.Players[1].Life, "上限 " + used); Eq(3, e.State.Players[0].ReactionDirectDamageUsed, "累計");
                }
                {
                    var s = Field3102(); var u = Put3102(s, 0, "horned_boar"); var d = Put3102(s, 1, "squire");
                    var e = GameEngine.FromState(s); Blaze3102(e, u); Ok3102(e, GameAction.Attack(0, u.Id, Target.ToUnit(d.Id, 1)));
                    Eq(20 - 5 - 1, e.State.Players[1].Life, "貫通5＋1");
                }
                {
                    var s = Field3102(); var u = Put3102(s, 0, "white_knight"); var d = Put3102(s, 1, "old_golem");
                    Check(u.Has(Keyword.Lifesteal), "白翼の騎士は吸収");
                    var e = GameEngine.FromState(s); int hp = d.Health; Blaze3102(e, u); int atk = u.Atk;
                    Ok3102(e, GameAction.Attack(0, u.Id, Target.ToUnit(d.Id, 1)));
                    Check(e.State.Players[0].Life > 10 + Math.Min(atk, hp), "吸収は本体への1も数える（" + e.State.Players[0].Life + "）");
                }
                {
                    var s = Field3102(); var u = Put3102(s, 0, "old_golem"); var d = Put3102(s, 1, "old_golem"); s.Players[1].Life = 1;
                    var e = GameEngine.FromState(s); Blaze3102(e, u); Ok3102(e, GameAction.Attack(0, u.Id, Target.ToUnit(d.Id, 1)));
                    Check(e.State.IsOver && e.State.Winner == 0, "追加の1点で決着");
                }
            });

            T("MC3102 12問の定義：4段階×3・既存のカードだけ・合法な盤面", () =>
            {
                Eq("p101,p102,p103,p201,p202,p203,p301,p302,p303,p401,p402,p403", string.Join(",", Puzzles.All.Select(p => p.Id)), "並び");
                foreach (var p in Puzzles.All)
                {
                    Eq(p.Id[1] - '0', p.Level, p.Id + " の段階");
                    foreach (var side in new[] { p.Me, p.Opponent }) foreach (var id in side.Hand.Concat(side.Board).Concat(side.Graveyard)) Check(CardDatabase.Exists(id), id);
                    Check(p.Hint1.Length > 0 && p.Hint2.Length > 0 && p.Note.Length > 0 && p.Title.Length > 0, p.Id + " の文");
                    var s = Puzzles.Build(p);
                    Eq("", BoardMirror.FromState(s).Diff(s), p.Id + " の表示の写し");
                    Check(!s.IsOver && s.Players[0].ResonanceTotal <= Rules.ResonanceCap, p.Id);
                    foreach (var ps in s.Players)
                    {
                        Eq("old_golem*8", string.Join(",", ps.Deck.GroupBy(c => c.Def.Id).Select(g => g.Key + "*" + g.Count())), p.Id + " の山札");
                        Check(ps.Battle.All(u => !u.Sick && u.Health > 0), p.Id + " の場");
                    }
                    Eq(p.Id == "p303", p.Intro != null, p.Id + " の始めの説明");
                    Check(p.Fusion < 3 || p.Level >= 3, "融合度3以上は上級から");
                }
            });

            T("MC3102 12問とも解ける・反応なしでは解けない・正解の組は設計時と同じ（全手順の総当たり）", () =>
            {
                // 次点での相手の残りライフ。設計書 3.6 と同じ。P401・P402 だけは、炎上連撃の修正（ユニットへの攻撃でも本体に1）で設計時の 3 から 2 になった
                var best = new Dictionary<string, int> { { "p101", 1 }, { "p102", 2 }, { "p201", 1 }, { "p202", 1 }, { "p301", 4 }, { "p302", 1 }, { "p303", 5 }, { "p401", 2 }, { "p402", 2 } };
                var full = new Solve3102[12]; var plain = new Solve3102[12];
                Parallel.For(0, 24, k =>
                {
                    int i = 11 - k / 2;
                    if (k % 2 == 0) full[i] = SolveAll3102(Puzzles.All[i]); else plain[i] = SolveAll3102(Puzzles.All[i], false);
                });
                var bad = new List<string>();
                for (int i = 0; i < 12; i++)
                {
                    var p = Puzzles.All[i]; var f = full[i]; var sets = f.Sets();
                    int minimal = f.Found.Keys.Count(k => sets.Contains(Solve3102.Coarse(k)));
                    Console.WriteLine("PUZZLE " + p.Label + " solvable=" + f.Solvable + " sets=" + sets.Count + " assignments=" + minimal + " noReact=" + plain[i].Solvable + " next=" + f.NextBest() + " visited=" + f.Visited + "/" + plain[i].Visited);
                    if (!f.Solvable) bad.Add(p.Id + " が解けない");
                    if (plain[i].Solvable) bad.Add(p.Id + " が反応なしで解ける");
                    if (sets.Count != 1) bad.Add(p.Id + " の正解の組が " + sets.Count + "：" + string.Join(" // ", sets));
                    if (p.Id == "p403" && minimal != 6) bad.Add("p403 の割り当てが " + minimal + "：" + string.Join(" // ", f.Found.Keys));
                    if (best.TryGetValue(p.Id, out int b) && b != f.NextBest()) bad.Add(p.Id + " の次点の残りライフ " + f.NextBest() + "（期待 " + b + "）");
                    // 見つけた正解はどれも、画面が使う PuzzleSession で成功になる
                    foreach (var path in f.Found.Values)
                    {
                        var t = new PuzzleSession(p);
                        foreach (var a in path) { var r = t.Apply(a); if (!r.Ok) bad.Add(p.Id + " " + a + " " + r.Reason); }
                        if (t.Outcome != PuzzleOutcome.Cleared) bad.Add(p.Id + " の正解が " + t.Outcome);
                    }
                }
                Check(bad.Count == 0, string.Join("\n", bad));
            });

            T("MC3102 P302・P303 は融合度0では解けない", () =>
            {
                foreach (var id in new[] { "p302", "p303" }) Check(!SolveAll3102(Puzzles.Get(id), true, 0).Solvable, id);
            });

            T("MC3102 想定解で12問とも成功し、ヒント③は1手ずつ想定解を示す", () =>
            {
                foreach (var p in Puzzles.All)
                {
                    var t = new PuzzleSession(p, 3);
                    foreach (var m in p.Solution)
                    {
                        Eq(PuzzleOutcome.Playing, t.Outcome, p.Id);
                        Eq("次の手：" + m.Text, t.HintText(3), p.Id + " のヒント③");
                        Do3102(t, m);
                    }
                    Eq(PuzzleOutcome.Cleared, t.Outcome, p.Id);
                    Eq(p.Note, t.ResultText, p.Id + " の解説");
                    Check(t.NextMove() == null, "終わったら案内は無い");
                }
            });

            T("MC3102 光の案内だけをたどって12問とも解ける（画面と同じ操作の状態機械）", () =>
            {
                foreach (var p in Puzzles.All) Eq(PuzzleOutcome.Cleared, FollowCues3102(p).Outcome, p.Id);
            });

            T("MC3102 失敗の判定と文・道を外れたときのヒント③", () =>
            {
                var t = new PuzzleSession(Puzzles.Get("p101"));
                Do3102(t, PuzzleMove.Charge("fire_imp", CardColor.Fire));
                Check(t.HintText(3).StartsWith("今の盤面からは"), t.HintText(3));
                Check(!t.NextStep().HasValue, "光も出さない");
                Do3102(t, PuzzleMove.Attack("old_golem", "!squire"));
                Do3102(t, PuzzleMove.React(CardColor.Fire, CardColor.Nature, new[] { "old_golem" }));
                Do3102(t, PuzzleMove.Attack("old_golem", "!"));
                Eq(PuzzleOutcome.Playing, t.Outcome, "ターン終了までは続けられる");
                Do3102(t, PuzzleMove.End());
                Eq(PuzzleOutcome.Missed, t.Outcome, "届かない"); Eq("相手のライフが1残りました。", t.ResultText, "文");

                var w = new PuzzleSession(Puzzles.Get("p103"));
                Do3102(w, PuzzleMove.End());
                Eq("相手のユニットが3体残りました。", w.ResultText, "制圧の文");
                // 全滅させても味方が倒れたら失敗
                var s = Puzzles.Build(Puzzles.Get("p103")); s.Players[1].Battle.Clear(); s.TurnNumber++;
                var id = s.Players[0].Battle[0].Id;
                Eq(PuzzleOutcome.Cleared, PuzzleSession.Judge(Puzzles.Get("p103"), s, new[] { id }), "残っていれば成功");
                s.Players[0].Battle.Clear();
                Eq(PuzzleOutcome.Missed, PuzzleSession.Judge(Puzzles.Get("p103"), s, new[] { id }), "味方が欠けたら失敗");
                // 順番を入れ替えても案内は続く（P402：反応より先に攻撃しない手順の入れ替え）
                var o = new PuzzleSession(Puzzles.Get("p201"));
                Do3102(o, o.Scenario.Solution[0]); Do3102(o, o.Scenario.Solution[1]); Do3102(o, o.Scenario.Solution[2]);
                Do3102(o, o.Scenario.Solution[4]);
                Eq("次の手：" + o.Scenario.Solution[3].Text, o.HintText(3), "入れ替え");
                // 降参は失敗とも成功とも数えない経路（画面は「問題を選ぶ」へ戻る）
                Eq(0, new PuzzleSession(Puzzles.Get("p101")).HintLevel, "ヒントの初期値");
                var h = new PuzzleSession(Puzzles.Get("p101")); for (int i = 0; i < 5; i++) h.OpenHint(); Eq(3, h.HintLevel, "3段階まで");
            });

            T("MC3102 進行：段階の解放・ヒントなしの記録・読み書き", () =>
            {
                var p = new PuzzleProgress();
                Check(p.IsOpen(1) && !p.IsOpen(2) && !p.IsOpen(3) && !p.IsOpen(4), "最初は初級だけ");
                p.Clear("p101", true); Check(!p.IsOpen(2), "1問では開かない");
                p.Clear("p103", false); Check(p.IsOpen(2) && !p.IsOpen(3), "2問で次が開く");
                Eq(PuzzleStatus.Clear, p.StatusOf("p101"), "ヒントありもクリア");
                p.Clear("p101", false); Eq(PuzzleStatus.ClearNoHint, p.StatusOf("p101"), "あとからヒントなしにできる");
                p.Clear("p101", true); Eq(PuzzleStatus.ClearNoHint, p.StatusOf("p101"), "消えない");
                p.Clear("p999", false); Eq(2, p.ClearedCount, "知らない問題は数えない");
                p.Clear("p201", true);
                var doc = SettingsCodec.Parse("tutorial.version=1\nfuture.key=x\npuzzle.p302=broken\n");
                p.Write(doc);
                string text = SettingsCodec.Encode(doc);
                Check(text.Contains("future.key=x") && text.Contains("tutorial.version=1"), "ほかのキーは残る：" + text);
                Check(text.Contains("puzzle.p103=clear_nohint") && text.Contains("puzzle.p201=clear\n") && !text.Contains("puzzle.p302"), text);
                var q = PuzzleProgress.Read(SettingsCodec.Parse(text));
                foreach (var sc in Puzzles.All) Eq(p.StatusOf(sc.Id), q.StatusOf(sc.Id), sc.Id);
                Check(!q.UnlockAll && !q.IsOpen(3), "すべて開くは切");
                q.UnlockAll = true; Check(q.IsOpen(4), "すべて開く"); q.Write(doc); Check(PuzzleProgress.Read(doc).UnlockAll, "保存");
                q.UnlockAll = false; q.Write(doc); Check(!PuzzleProgress.Read(doc).IsOpen(4), "切に戻すと元の解放状態");
                Eq(0, PuzzleProgress.Read(null).ClearedCount, "設定が無い");
            });
        }
    }
}
