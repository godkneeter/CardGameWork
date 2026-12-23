using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using MiraesChronicle.AI;
using MiraesChronicle.Core;
using MiraesChronicle.Core.Interaction;
using MiraesChronicle.Core.Presentation;
using MiraesChronicle.Core.Tutorial;

namespace MiraesChronicle.Tests
{
    /// <summary>MC-20261223-07: チュートリアル（局面・判定・案内・解説・進行の保存・初戦）。画面は Player AutoTest（31 番台の写真）で確かめる。</summary>
    static partial class Program
    {
        static CardInstance Unit2307(TutorialSession t, int player, string def) { return t.Engine.State.Players[player].Battle.First(u => u.Def.Id == def); }
        static CardInstance Hand2307(TutorialSession t, string def) { return t.Engine.State.Players[0].Hand.First(c => c.Def.Id == def); }

        static void Do2307(TutorialSession t, GameAction a)
        {
            var r = t.Apply(a);
            Check(r.Ok, a + " → " + r.Reason);
        }

        static void Charge2307(TutorialSession t, string def)
        {
            int id = Hand2307(t, def).Id;
            Do2307(t, t.Engine.GetLegalActions(0).First(a => a.Type == ActionType.Charge && a.CardId == id));
        }

        static void Attack2307(TutorialSession t, string attacker, string target)
        {
            Do2307(t, GameAction.Attack(0, Unit2307(t, 0, attacker).Id, target == null ? Target.ToPlayer(1) : Target.ToUnit(Unit2307(t, 1, target).Id, 1)));
        }

        static void React2307(TutorialSession t, CardColor a, CardColor b, Target first)
        {
            var r = GameAction.React(0, a, b);
            r.Targets = new List<Target> { first };
            Do2307(t, r);
        }

        static void Miss2307(int step, string result, Action<TutorialSession> play)
        {
            var t = new TutorialSession(step);
            play(t);
            if (t.Outcome == TutorialOutcome.Playing) Do2307(t, GameAction.EndTurn(0));
            Eq(TutorialOutcome.Missed, t.Outcome, result + " の結果");
            Eq(result, t.ResultId, "S" + step + " の解説");
        }

        /// <summary>案内（光っている所）だけを画面と同じ操作の状態機械で押して、局面を最後まで進める。</summary>
        static TutorialSession FollowCues2307(int step, TutorialProgress progress, List<string> hints)
        {
            var t = new TutorialSession(step);
            var ism = new InteractionStateMachine(t.Engine, 0);
            var coach = new TutorialCoach(t.Engine, progress, step);
            var mirror = BoardMirror.FromState(t.Engine.State);
            void Note(List<TutorialHintShown> l) { foreach (var h in l) { hints.Add(h.Hint.Id); Check(h.Body.IndexOf('{') < 0, h.Body); } }
            Note(coach.OnStart());
            for (int guard = 0; t.Outcome == TutorialOutcome.Playing; guard++)
            {
                Check(guard < 60, "S" + step + " の案内が進まない（" + ism.State + "）");
                GameAction? a = null;
                if (t.Engine.State.Active == 1) a = GameAction.EndTurn(1);
                else
                {
                    ism.Sync();
                    Note(coach.OnUi(ism));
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
                        default: throw new Exception("S" + step + " で案内が無い（" + ism.State + "）");
                    }
                }
                if (!a.HasValue) continue;
                var r = t.Apply(a.Value);
                Check(r.Ok, "S" + step + " " + a.Value + " → " + r.Reason);
                foreach (var e in r.Events) mirror.Apply(e);
                Eq("", mirror.Diff(t.Engine.State), "S" + step + " の表示の写し");
                Note(coach.OnEvents(r.Events));
            }
            return t;
        }

        static void RunMc2307Tests()
        {
            T("MC2307 局面は既存のカードだけ・合法な盤面", () =>
            {
                Eq(5, TutorialScenarios.All.Count, "局面の数");
                foreach (var sc in TutorialScenarios.All)
                {
                    foreach (var side in new[] { sc.Me, sc.Opponent })
                        foreach (var id in side.Hand.Concat(side.Energy).Concat(side.Board.Select(u => u.DefId))) Check(CardDatabase.Exists(id), id);
                    var s = TutorialScenarios.Build(sc);
                    Check(s.Players[0].ResonanceTotal <= Rules.ResonanceCap && !s.IsOver, "残響の上限");
                    foreach (var p in s.Players) foreach (var u in p.Battle) Check(u.Health > 0 && !u.Sick, u.ToString());
                    Eq(3, s.Config.MaxFusionGauge, "接触まで");
                    Eq("", BoardMirror.FromState(s).Diff(s), "表示の写し");
                }
                var c = TutorialScenarios.Build(TutorialScenarios.Get(4));
                Eq(1, c.Players[0].Battle[0].Health, "S4 角イノシシの残り体力");
            });

            T("MC2307 光の案内をたどると S1〜S5 が全部成功する（画面と同じ操作の状態機械）", () =>
            {
                var progress = new TutorialProgress(); var hints = new List<string>();
                foreach (var sc in TutorialScenarios.All)
                {
                    var t = FollowCues2307(sc.Step, progress, hints);
                    Eq(TutorialOutcome.Cleared, t.Outcome, "S" + sc.Step);
                    Check(t.ResultText.StartsWith("成功"), t.ResultText);
                    Eq(sc.Step == 3 ? 1 : sc.Step == 4 ? 2 : sc.Step == 5 ? 3 : 0, t.Engine.State.FusionGauge, "S" + sc.Step + " の融合度");
                }
                Eq(hints.Count, hints.Distinct().Count(), "同じ解説は 2 回出ない");
                foreach (var id in new[] { "H01", "H02", "H03", "H05", "H06", "H07", "H10", "H11", "H20", "H22", "H23", "H27", "H24", "H30", "H31", "H40", "H41", "H50", "H51", "H62" })
                    Check(hints.Contains(id), "出ていない解説 " + id + "（" + string.Join(",", hints) + "）");
                foreach (var id in new[] { "H52", "H60", "H63" }) Check(!hints.Contains(id), "初戦の解説が局面で出た " + id);
                hints.Clear();
                FollowCues2307(3, progress, hints);
                Eq(0, hints.Count, "やり直しでは解説を繰り返さない");
            });

            T("MC2307 目標に届かない手順と、その解説", () =>
            {
                Miss2307(1, "s1_miss", t => { Do2307(t, GameAction.EndTurn(0)); Do2307(t, GameAction.EndTurn(1)); });
                Miss2307(2, "s2_charged_berserker", t => Charge2307(t, "berserker"));
                Miss2307(2, "s2_no_charge", t => { });
                Miss2307(2, "s2_no_attack", t => { Charge2307(t, "watchdog"); Do2307(t, GameAction.Play(0, Hand2307(t, "berserker").Id, Target.None)); });
                Miss2307(3, "s3_traded", t => Attack2307(t, "berserker", "squire"));
                Miss2307(3, "s3_no_charge", t => { });
                Miss2307(3, "s3_no_react", t => Charge2307(t, "fire_imp"));
                Miss2307(3, "s3_no_attack", t => { Charge2307(t, "fire_imp"); React2307(t, CardColor.Fire, CardColor.Light, Target.ToUnit(Unit2307(t, 1, "squire").Id, 1)); });
                Miss2307(3, "s3_wrong_target", t =>
                {
                    Charge2307(t, "fire_imp");
                    React2307(t, CardColor.Fire, CardColor.Light, Target.ToUnit(Unit2307(t, 1, "wave_sprite").Id, 1));
                    Eq(FailReason.MustAttackGuard, t.Engine.CheckAttack(0, Unit2307(t, 0, "berserker").Id, Target.ToPlayer(1)), "攻撃誘引が残る");
                });
                Miss2307(4, "s4_not_linked", t => Do2307(t, GameAction.Play(0, Hand2307(t, "tide_scholar").Id, Target.None)));
                Miss2307(4, "s4_attacked", t => { Attack2307(t, "horned_boar", "soldier"); Eq(0, t.Engine.State.Players[0].Battle.Count, "角イノシシも倒れる"); Eq(2, t.Engine.State.Players[1].Battle.Count, "兵士は 2 体残る"); });
                Miss2307(4, "s4_nothing", t => { });
                Miss2307(5, "s5_traded", t => { Attack2307(t, "stag_king", "blaze_knight"); Eq(0, t.Engine.State.Players[0].Battle.Count, "相打ち"); });
                Miss2307(5, "s5_no_react", t => { });
                Miss2307(5, "s5_no_attack", t => React2307(t, CardColor.Nature, CardColor.Earth, Target.ToUnit(Unit2307(t, 0, "stag_king").Id, 0)));
                Miss2307(5, "s5_gale", t => { React2307(t, CardColor.Fire, CardColor.Nature, Target.ToUnit(Unit2307(t, 0, "stag_king").Id, 0)); Attack2307(t, "stag_king", "blaze_knight"); });
                Miss2307(5, "s5_face", t =>
                {
                    React2307(t, CardColor.Fire, CardColor.Nature, Target.ToUnit(Unit2307(t, 0, "stag_king").Id, 0));
                    Attack2307(t, "stag_king", null); Attack2307(t, "stag_king", null);
                    Eq(8, t.Engine.State.Players[1].Life, "12 点では削り切れない");
                });
            });

            T("MC2307 S5 は 2 通りの正解（溶岩要塞は体力 1、砂塵の陣は無傷）", () =>
            {
                foreach (var lava in new[] { true, false })
                {
                    var t = new TutorialSession(5);
                    React2307(t, lava ? CardColor.Fire : CardColor.Nature, CardColor.Earth, Target.ToUnit(Unit2307(t, 0, "stag_king").Id, 0));
                    Attack2307(t, "stag_king", "blaze_knight");
                    Eq(TutorialOutcome.Playing, t.Outcome, "ターン終了までは決まらない");
                    Do2307(t, GameAction.EndTurn(0));
                    Eq(TutorialOutcome.Cleared, t.Outcome, "成功");
                    Eq(lava ? "s5_ok_lava" : "s5_ok_dust", t.ResultId, "解説");
                    Eq(lava ? 1 : 6, Unit2307(t, 0, "stag_king").Health, "ターン終了後の体力");
                }
            });

            T("MC2307 反応なしでは S3〜S5 の目標に届かない（全手順を総当たり）", () =>
            {
                foreach (int step in new[] { 3, 4, 5 })
                {
                    int leaves = 0;
                    void Walk(List<GameAction> path)
                    {
                        var t = new TutorialSession(step);
                        foreach (var a in path) Do2307(t, a);
                        if (t.Outcome != TutorialOutcome.Playing) { leaves++; Eq(TutorialOutcome.Missed, t.Outcome, "S" + step + "：" + string.Join(" ", path)); return; }
                        foreach (var a in t.Engine.GetLegalActions(0))
                            if (a.Type != ActionType.React && a.Type != ActionType.Concede && a.LinkedA < 0) Walk(new List<GameAction>(path) { a });
                    }
                    Walk(new List<GameAction>());
                    Check(leaves > 1, "S" + step + " の手順の数 " + leaves);
                }
            });

            T("MC2307 目標に届かなくなったら案内は消える・途中の寄り道は取り消しを案内", () =>
            {
                var t = new TutorialSession(2);
                Charge2307(t, "berserker");
                Check(!t.NextStep().HasValue, "狂戦士をチャージした後は正解が無い");
                t = new TutorialSession(2);
                var ism = new InteractionStateMachine(t.Engine, 0);
                ism.ClickHandCard(Hand2307(t, "berserker").Id);
                Eq(TutorialCueKind.Cancel, TutorialCue.For(ism, t.NextStep()).Kind, "別のカードを選んでいる");
                Check(new TutorialSession(1).Forced && !new TutorialSession(2).Forced, "案内付きの操作は S1 だけ");
                t = new TutorialSession(1);
                Do2307(t, t.NextStep().Value); Check(t.Forced, "1 操作目の後"); Do2307(t, t.NextStep().Value); Check(!t.Forced, "2 操作で終わり");
            });

            T("MC2307 進行の保存：往復・再開・飛ばす・ほかの設定を壊さない", () =>
            {
                var doc = SettingsCodec.Parse("# memo\nversion=1\nsetup.player=preset:fire_light\nsetup.cpu=\naudio.bgm=30\nbattle.cpu_pace=fast\nsetup.cpu_level=strong\nfuture.key=x\n");
                var p = TutorialProgress.Read(doc);
                Check(p.Untouched && p.Next == 1 && p.HintsEnabled && !p.FirstPromptDone, "既定");
                p.Finish(1); p.Skip(2); p.Finish(3); p.Start(4); p.MarkHint("H01"); p.MarkHint("H20"); p.HintsEnabled = false; p.FirstPromptDone = true;
                p.Skip(1); Eq(TutorialStepStatus.Done, p.StatusOf(1), "完了は飛ばすで消えない");
                p.Write(doc);
                string text = SettingsCodec.Encode(doc);
                foreach (var line in new[] { "# memo", "setup.player=preset:fire_light", "audio.bgm=30", "battle.cpu_pace=fast", "setup.cpu_level=strong", "future.key=x",
                    "tutorial.version=1", "tutorial.s1=done", "tutorial.s2=skipped", "tutorial.current=s4", "tutorial.hints_seen=H01,H20", "tutorial.hints_enabled=0", "tutorial.first_prompt_done=1" })
                    Check(("\n" + text).Contains("\n" + line + "\n"), line + " が無い\n" + text);
                Check(!text.Contains("tutorial.s4") && !text.Contains("tutorial.s5"), "未完了は行を作らない");
                var q = TutorialProgress.Read(SettingsCodec.Parse(text));
                Eq(4, q.Next, "途中のステップから再開"); Eq(TutorialStepStatus.Skipped, q.StatusOf(2), "飛ばした");
                Check(!q.HintsEnabled && q.FirstPromptDone && q.HintSeen("H20") && q.HintsSeenCount == 2, "解説の記録");
                Eq(CpuLevel.Strong, SettingsCodec.CpuLevelOf(SettingsCodec.Parse(text)), "強さ"); Check(SettingsCodec.CpuPaceIsFast(SettingsCodec.Parse(text)), "相手の速さ");
                q.Finish(4); Eq(5, q.Next, "次のステップへ"); Check(!q.Complete, "未完了");
                q.Start(1); Eq(5, q.Next, "完了済みの練習では続きからを動かさない"); q.Finish(1); Eq(5, q.Next, "やり直しの後も元の続きへ");
                q.Unmark("H20"); Check(!q.HintSeen("H20") && q.HintSeen("H01"), "出さずに終わった解説は次の機会に出す"); q.MarkHint("H20");
                q.SkipAll(); Check(q.Complete && q.Next == 0 && q.StatusOf(4) == TutorialStepStatus.Done && q.StatusOf(6) == TutorialStepStatus.Skipped, "すべて飛ばす");
                q.Write(doc); q.ClearHints(); q.Write(doc);
                Check(!doc.Has(TutorialProgress.KeyCurrent) && !doc.Has(TutorialProgress.KeyHintsSeen), "空の値は行を消す");
            });

            T("MC2307 進行の保存：壊れた値・初回の案内の条件", () =>
            {
                var p = TutorialProgress.Read(SettingsCodec.Parse("tutorial.s1=yes\ntutorial.s9=done\ntutorial.current=zzz\ntutorial.hints_seen=,H01,??,H01\n"));
                Check(p.Next == 1 && p.Current == 0 && p.HintsSeenCount == 1, "知らない値は未完了");
                Check(TutorialProgress.Read(null).Untouched, "文書なし");
                Check(TutorialProgress.Read(SettingsCodec.ParseBytes(new byte[] { 0xFF, 0xFE, 0x00 })).Untouched, "壊れたファイル");
                Check(new TutorialProgress().ShouldPromptFirst(null) && new TutorialProgress().ShouldPromptFirst(SettingsCodec.Parse("audio.bgm=10\n")), "初回は案内する");
                Check(!new TutorialProgress().ShouldPromptFirst(SettingsCodec.Parse("setup.player=preset:fire_light\n")), "対戦したことがあれば案内しない");
                var done = new TutorialProgress { FirstPromptDone = true };
                Check(!done.ShouldPromptFirst(null), "1 回だけ");
                var started = new TutorialProgress(); started.Start(1);
                Check(!started.ShouldPromptFirst(null), "始めた後は案内しない");
            });

            T("MC2307 解説の文：長さ・旧用語・ID の重複", () =>
            {
                Eq(TutorialHints.All.Count, TutorialHints.All.Select(h => h.Id).Distinct().Count(), "ID の重複");
                var texts = TutorialHints.All.Select(h => new { h.Id, Text = h.Title + h.Body }).Concat(TutorialResults.All.Select(r => new { Id = r.Key, Text = r.Value }))
                    .Concat(TutorialSteps.All.Select(s => new { Id = s.Key, Text = s.Title + s.Learn + s.Goal })).ToList();
                foreach (var t in texts)
                    foreach (var old in new[] { "速攻", "守護", "堅牢", "文明", "タップ" }) Check(!t.Text.Contains(old), t.Id + " に旧用語 " + old);
                foreach (var h in TutorialHints.All) Check(h.Body.Length <= TutorialHints.MaxBody && h.Title.Length <= TutorialHints.MaxTitle, h.Id + " が長い " + h.Body.Length);
                foreach (var r in TutorialResults.All) Check(r.Value.Length <= 90, r.Key + " が長い " + r.Value.Length);
                foreach (var n in new[] { "鋼鉄の巨兵", "古びたゴーレム" }) Check(CardDatabase.All.Any(c => c.Name == n), n);
            });

            T("MC2307 吹き出しと目標の帯の配置", () =>
            {
                var screen = new LayoutBox(0, 0, BattleLayout.ScreenW, BattleLayout.ScreenH);
                var anchors = new List<LayoutBox> { TutorialLayout.Goal, BattleLayout.MyHand, BattleLayout.MyEnergy, BattleLayout.MyBattle, BattleLayout.OppBattle, BattleLayout.EndTurnButton,
                    BattleLayout.MyResonance, BattleLayout.ReactButton, BattleLayout.Banner, BattleLayout.Fusion, new LayoutBox(510, 200, 760, 640), new LayoutBox(700, 600, 300, 262), new LayoutBox(300, 600, 300, 262) };
                foreach (var a in anchors)
                    foreach (var h in TutorialHints.All)
                    {
                        var b = TutorialLayout.Place(a, TutorialLayout.HintW, TutorialLayout.HintHeight(h.Body, h.Blocking));
                        Check(screen.Contains(b) && !b.Overlaps(a), h.Id + " " + a + " → " + b);
                    }
                var goal = TutorialLayout.Goal; var detail = TutorialLayout.Detail;
                Check(!goal.Overlaps(BattleLayout.Turn) && !goal.Overlaps(detail) && !detail.Overlaps(BattleLayout.Log) && BattleLayout.RightPanel.Contains(goal) && BattleLayout.RightPanel.Contains(detail), "目標の帯");
            });

            T("MC2307 初戦：接触で止まり、反応は使え、勝敗どちらでも終わる・水増しなし", () =>
            {
                var a = DeckDefinitions.Get(TutorialSteps.MatchPlayerDeck).Cards; var b = DeckDefinitions.Get(TutorialSteps.MatchCpuDeck).Cards;
                int wins = 0, losses = 0, afterCap = 0;
                for (int seed = 1; seed <= 40; seed++)
                {
                    var g = new GameEngine();
                    g.StartGame(seed, a, b, -1, TutorialSteps.MatchConfig());
                    var plain = new GameEngine(); plain.StartGame(seed, a, b, -1);
                    for (int p = 0; p < 2; p++)
                    {
                        Eq(plain.State.Players[p].Life, g.State.Players[p].Life, "ライフは通常と同じ");
                        Check(plain.State.Players[p].Deck.Select(c => c.Def.Id).SequenceEqual(g.State.Players[p].Deck.Select(c => c.Def.Id))
                            && plain.State.Players[p].Hand.Select(c => c.Def.Id).SequenceEqual(g.State.Players[p].Hand.Select(c => c.Def.Id)) && g.State.Players[p].Energy.Count == 0, "山札・手札・エネルギーは通常と同じ");
                    }
                    Eq(plain.State.FirstPlayer, g.State.FirstPlayer, "先攻の決め方は通常と同じ");
                    var ai = new[] { new CpuPlayer(0, CpuLevel.Normal), new CpuPlayer(1, TutorialSteps.MatchLevel) };
                    for (int guard = 0; !g.State.IsOver && guard < 3000; guard++)
                    {
                        int actor = InteractionStateMachine.NextActor(g.State);
                        bool capped = g.State.FusionGauge == 3;
                        var act = ai[actor].Decide(g);
                        if (actor == 1 && act.Type == ActionType.Mulligan) Eq(0, act.MulliganIds.Length, "練習CPUは引き直さない");
                        if (actor == 1) Check(act.LinkedA < 0 || act.Type != ActionType.Play, "練習CPUは連動しない");
                        var r = g.Apply(act);
                        Check(r.Ok, act + " " + r.Reason);
                        if (capped && r.Events.Any(e => e.Type == EventType.ReactionResolved)) afterCap++;
                        Check(g.State.FusionGauge <= 3 && g.State.Stage <= FusionStage.Contact && g.State.Pending.Kind != PendingChoiceKind.Draft, "接触で止まる");
                    }
                    Check(g.State.IsOver, "終わる");
                    if (g.State.Winner == 0) wins++; else if (g.State.Winner == 1) losses++;
                }
                Check(afterCap > 0, "止まった後も反応は解決する");
                Check(wins > losses && losses > 0, "勝ち " + wins + " 負け " + losses);
                Eq(12, new GameConfig().MaxFusionGauge, "通常の対戦の上限は変えない");
            });

            T("MC2307 初戦の解説：引き直し・相手のターン・接触・上限・反応のすすめ", () =>
            {
                var hints = new HashSet<string>(); int nudges = 0, idle = 0;
                for (int seed = 1; seed <= 12; seed++)
                {
                    var progress = new TutorialProgress(); var g = new GameEngine();
                    var start = g.StartGame(seed, DeckDefinitions.Get(TutorialSteps.MatchPlayerDeck).Cards, DeckDefinitions.Get(TutorialSteps.MatchCpuDeck).Cards, -1, TutorialSteps.MatchConfig());
                    var coach = new TutorialCoach(g, progress, 6); var ism = new InteractionStateMachine(g, 0);
                    bool neverReact = seed % 3 == 0; int perGame = 0;
                    var ai = new[] { new CpuPlayer(0, CpuLevel.Normal), new CpuPlayer(1, TutorialSteps.MatchLevel) };
                    void Note(List<TutorialHintShown> l) { foreach (var h in l) { hints.Add(h.Hint.Id); if (h.Hint.Id == "H90") perGame++; } }
                    Note(coach.OnStart()); Note(coach.OnEvents(start));
                    for (int guard = 0; !g.State.IsOver && guard < 3000; guard++)
                    {
                        int actor = InteractionStateMachine.NextActor(g.State);
                        if (actor == 0) { ism.Sync(); Note(coach.OnUi(ism)); }
                        var act = ai[actor].Decide(g);
                        if (neverReact && actor == 0 && act.Type == ActionType.React) act = GameAction.EndTurn(0);
                        var r = g.Apply(act); Check(r.Ok, act.ToString());
                        Note(coach.OnEvents(r.Events));
                    }
                    nudges += perGame; idle = Math.Max(idle, coach.IdleReactionTurns);
                    Check(perGame <= 2, "H90 は 2 回まで");
                    Check(coach.Review.Length > 0, "振り返り");
                }
                foreach (var id in new[] { "H51", "H52", "H53", "H60", "H63", "H64", "H26" }) Check(hints.Contains(id), "出ていない " + id + "（" + string.Join(",", hints) + "）");
                Check(nudges > 0 && idle >= 3, "反応のすすめ " + nudges + " / " + idle);
                var off = new TutorialProgress { HintsEnabled = false };
                Eq(0, new TutorialCoach(new TutorialSession(1).Engine, off, 1).OnStart().Count, "解説を出さない設定");
            });
        }

        /// <summary>--tutorial-match [試合数=400]：初戦の釣り合いの代理測定（あなた側を普通・弱い・従来の CPU に任せ、練習CPU と対戦させる）。</summary>
        static int RunTutorialMatch(string[] args)
        {
            int games = args.Length > 1 ? int.Parse(args[1]) : 400;
            var a = DeckDefinitions.Get(TutorialSteps.MatchPlayerDeck).Cards; var b = DeckDefinitions.Get(TutorialSteps.MatchCpuDeck).Cards;
            foreach (var level in new CpuLevel?[] { CpuLevel.Weak, null, CpuLevel.Normal })
            {
                int wins = 0, draws = 0, reached = 0; long turns = 0;
                Parallel.For(0, games, new ParallelOptions { MaxDegreeOfParallelism = Environment.ProcessorCount }, i =>
                {
                    var g = new GameEngine();
                    g.StartGame(20261223 + i, a, b, -1, TutorialSteps.MatchConfig());
                    var ai = new[] { level.HasValue ? new CpuPlayer(0, level.Value) : new CpuPlayer(0), new CpuPlayer(1, TutorialSteps.MatchLevel) };
                    while (!g.State.IsOver)
                    {
                        var act = ai[InteractionStateMachine.NextActor(g.State)].Decide(g);
                        var r = g.Apply(act);
                        if (!r.Ok) throw new Exception(act + " " + r.Reason);
                    }
                    lock (a) { if (g.State.Winner == 0) wins++; if (g.State.Winner < 0) draws++; if (g.State.FusionGauge >= 3) reached++; turns += g.State.TurnNumber; }
                });
                double p = (double)wins / games;
                Console.WriteLine("初戦 あなた側=" + (level.HasValue ? CpuLevels.Name(level.Value) : "従来CPU") + "：" + games + " 戦 勝率 " + (p * 100).ToString("F1") + "% ±" + (196 * Math.Sqrt(p * (1 - p) / games)).ToString("F1")
                    + "  引分 " + draws + "  平均手番 " + ((double)turns / games).ToString("F1") + "  接触に到達 " + (100.0 * reached / games).ToString("F1") + "%");
            }
            return 0;
        }
    }
}
