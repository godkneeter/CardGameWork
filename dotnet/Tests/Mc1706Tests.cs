using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using MiraesChronicle.AI;
using MiraesChronicle.Core;
using MiraesChronicle.Core.Interaction;
using MiraesChronicle.Core.Presentation;

namespace MiraesChronicle.Tests
{
    /// <summary>
    /// MC-20261217-06 効果音3点（ドロー・エネルギー・残響）、相手（CPU）のテンポ、対戦ログとカードの結び付け。
    /// 画面（拡大表示・準備画面のスクロール）は Player AutoTest で確かめる。
    /// </summary>
    static partial class Program
    {
        static List<string> SoundsOf(IEnumerable<GameEvent> events, BoardMirror mirror)
        {
            var calls = new List<string>();
            var p = DeckSpec.FromPreset(DeckDefinitions.All[0]);
            var c = DeckSpec.FromPreset(DeckDefinitions.All[1]);
            foreach (var e in events)
            {
                BattleSounds.OnEvent(e, mirror, 0, p, c, calls.Add);
                mirror.Apply(e);
            }
            return calls;
        }

        static void RunMc1706Tests()
        {
            var board = new BoardMirror(0, 0);
            var player = DeckSpec.FromPreset(DeckDefinitions.All[0]);
            var cpu = DeckSpec.FromPreset(DeckDefinitions.All[1]);

            T("MC1706 SE3点 イベントごとの音", () =>
            {
                string One(GameEvent e)
                {
                    var calls = new List<string>();
                    BattleSounds.OnEvent(e, board, 0, player, cpu, calls.Add);
                    return string.Join(",", calls);
                }
                foreach (int pl in new[] { 0, 1 })
                {
                    Eq("draw", One(new GameEvent { Type = EventType.CardDrawn, Player = pl, CardId = 5 }), "ドロー P" + pl);
                    Eq("charge", One(new GameEvent { Type = EventType.Charged, Player = pl, CardId = 5 }), "チャージ P" + pl);
                    Eq("charge", One(new GameEvent { Type = EventType.Boosted, Player = pl, CardId = 5 }), "ブースト P" + pl);
                    Eq("resonance", One(new GameEvent { Type = EventType.ResonanceGenerated, Player = pl, Value = (int)CardColor.Fire, Amount = 1 }), "残響 P" + pl);
                    Eq("", One(new GameEvent { Type = EventType.ResonanceGenerated, Player = pl, Value = (int)CardColor.Fire, Amount = 0 }), "残響 0 個は鳴らさない P" + pl);
                }
                // 似た場面でも鳴らさない（消費・消去・エネルギーのタップ／アンタップ・手札に戻る）
                foreach (var t in new[] { EventType.ResonanceConsumed, EventType.ResonanceErased, EventType.EnergyTapped, EventType.EnergyUntapped, EventType.CardReturnedToHand, EventType.ChargeAllowanceChanged })
                    Eq("", One(new GameEvent { Type = t, Player = 0, CardId = 5, Amount = 1 }), t.ToString());
            });

            T("MC1706 SE3点 3つは別の音源", () =>
            {
                var keys = new[] { BattleSounds.DrawKey, BattleSounds.ChargeKey, BattleSounds.ResonanceKey };
                Eq(3, keys.Distinct().Count(), "キーが別");
                var hashes = new HashSet<string>();
                foreach (var k in keys)
                {
                    string path = Path.Combine(ProjectRoot, "MiraesChronicle/Assets/Resources/Audio/SE/se_" + k + ".wav");
                    Check(File.Exists(path), path);
                    using (var sha = SHA256.Create()) hashes.Add(Convert.ToBase64String(sha.ComputeHash(File.ReadAllBytes(path))));
                }
                Eq(3, hashes.Count, "中身が別");
            });

            T("MC1706 SE3点 実際の対戦で起きた回数だけ鳴る", () =>
            {
                var g = new GameEngine();
                var d = DeckDefinitions.All[0].Cards;
                var mirror = new BoardMirror(d.Count, d.Count);
                var all = new List<GameEvent>();
                all.AddRange(g.StartGame(7, d, d, 0));
                var ais = new[] { new CpuPlayer(0), new CpuPlayer(1) };
                int steps = 0;
                while (!g.State.IsOver && steps++ < 400)
                {
                    int actor = InteractionStateMachine.NextActor(g.State);
                    var r = g.Apply(ais[actor].Decide(g));
                    if (!r.Ok) { r = g.Apply(GameAction.EndTurn(g.State.Active)); if (!r.Ok) break; }
                    all.AddRange(r.Events);
                }
                var sounds = SoundsOf(all, mirror);
                int draws = all.Count(e => e.Type == EventType.CardDrawn);
                int energy = all.Count(e => e.Type == EventType.Charged || e.Type == EventType.Boosted);
                int res = all.Count(e => e.Type == EventType.ResonanceGenerated && e.Amount > 0);
                Check(draws > 10 && energy > 0 && res > 0, "対戦で 3 場面が起きる draw=" + draws + " energy=" + energy + " res=" + res);
                Eq(draws, sounds.Count(x => x == "draw"), "ドローの音の数");
                Eq(energy, sounds.Count(x => x == "charge"), "エネルギーの音の数");
                Eq(res, sounds.Count(x => x == "resonance"), "残響の音の数");
            });

            T("MC1706 SE3点 チャージ失敗では鳴らない", () =>
            {
                var g = StartNoMulligan(4300, 0);
                var hand = g.State.Players[0].Hand;
                var first = g.Apply(GameAction.Charge(0, hand[0].Id));
                Check(first.Ok, "1 回目のチャージ");
                int left = g.State.Players[0].ChargeAllowance - g.State.Players[0].ChargesUsed;
                if (left <= 0)
                {
                    var fail = g.Apply(GameAction.Charge(0, g.State.Players[0].Hand[0].Id));
                    Check(!fail.Ok, "回数を使い切った後のチャージは失敗");
                    Eq(0, SoundsOf(fail.Events, BoardMirror.FromState(g.State)).Count, "失敗では効果音 3 点を鳴らさない");
                    var calls = new List<string>();
                    BattleSounds.OnAction(fail, calls.Add);
                    Eq("error", string.Join(",", calls), "失敗は操作不可の音だけ");
                }
                // 山札が空ならドローのイベントは出ない（音も出ない）
                g.State.Players[1].Deck.Clear();
                var r = g.Apply(GameAction.EndTurn(0));
                Eq(0, r.Events.Count(e => e.Type == EventType.CardDrawn), "山札切れでドローのイベントなし");
            });

            T("MC1706 CPU の所作の間", () =>
            {
                foreach (ActionType t in Enum.GetValues(typeof(ActionType)))
                {
                    float a = CpuPacing.After(t, false);
                    Check(a >= 0f && a <= 1.0f, t + " の間は 0〜1 秒: " + a);
                    Eq(0f, CpuPacing.After(t, true), t + " 高速は間なし");
                }
                foreach (var t in new[] { ActionType.Charge, ActionType.Play, ActionType.Attack, ActionType.React })
                    Check(CpuPacing.After(t, false) >= 0.5f, t + " は結果を読める間（0.5 秒以上）");
                Eq(0f, CpuPacing.After(ActionType.Concede, false), "投了は間なし");
                Check(CpuPacing.Think(true) < CpuPacing.Think(false), "高速は考える間も短い");
                Eq(0.6f, CpuPacing.Think(false), "通常の考える間は従来どおり");
            });

            T("MC1706 相手の速さの設定（既定は通常）", () =>
            {
                Check(!SettingsCodec.CpuPaceIsFast(null), "ファイルなし＝通常");
                Check(!SettingsCodec.CpuPaceIsFast(SettingsCodec.Parse("")), "キーなし＝通常");
                Check(SettingsCodec.CpuPaceIsFast(SettingsCodec.Parse("battle.cpu_pace=fast\n")), "fast");
                Check(SettingsCodec.CpuPaceIsFast(SettingsCodec.Parse("battle.cpu_pace = FAST\n")), "大文字・空白");
                Check(!SettingsCodec.CpuPaceIsFast(SettingsCodec.Parse("battle.cpu_pace=normal\n")), "normal");
                Check(!SettingsCodec.CpuPaceIsFast(SettingsCodec.Parse("battle.cpu_pace=turbo\n")), "知らない値は通常");
                var doc = SettingsCodec.Parse("version=1\naudio.se=40\n");
                doc.Set(SettingsCodec.KeyCpuPace, SettingsCodec.CpuPaceFast);
                var back = SettingsCodec.Parse(SettingsCodec.Encode(doc));
                Check(SettingsCodec.CpuPaceIsFast(back), "書いて読み直す");
                Eq(40, SettingsCodec.Volume(back, SettingsCodec.KeySe), "ほかの設定は保つ");
            });

            T("MC1706 ログの行とカードの結び付け", () =>
            {
                var def = DeckDefinitions.All[0].Cards.Select(CardDatabase.Get).First(x => !x.IsToken);
                Eq(def.Id, LogCardLink.Find(new GameEvent { Type = EventType.Charged, DefId = def.Id, Message = "CPU：" + def.Name + "をチャージ" }, null), "DefId と名前");
                Eq(null, LogCardLink.Find(new GameEvent { Type = EventType.Charged, DefId = def.Id, Message = "CPU：カードをチャージ" }, null), "名前が出ていない行は結び付けない");
                Eq(null, LogCardLink.Find(new GameEvent { Type = EventType.Charged, DefId = def.Id }, null), "文のない行");
                Eq(null, LogCardLink.Find(new GameEvent { Type = EventType.ReactionDeclared, DefId = "no_such_card", Message = "反応" }, null), "カードでない ID");
                var m = new BoardMirror(0, 0);
                m.P[1].Battle.Add(new MirrorCard { Id = 77, DefId = def.Id, Owner = 1 });
                Eq(def.Id, LogCardLink.Find(new GameEvent { Type = EventType.UnitDestroyed, CardId = 77, Message = def.Name + "は破壊された" }, m), "写しから CardId で引く");
                Eq(def.Id, LogCardLink.Find(new GameEvent { Type = EventType.TriggerResolved, SourceId = 77, Message = def.Name + "の効果" }, m), "写しから SourceId で引く");
            });

            T("MC1706 実際の対戦のログに結び付く行がある", () =>
            {
                var g = new GameEngine();
                var d = DeckDefinitions.All[0].Cards;
                var mirror = new BoardMirror(d.Count, d.Count);
                var events = new List<GameEvent>(g.StartGame(11, d, d, 0));
                var ais = new[] { new CpuPlayer(0), new CpuPlayer(1) };
                for (int i = 0; i < 120 && !g.State.IsOver; i++)
                {
                    int actor = InteractionStateMachine.NextActor(g.State);
                    var r = g.Apply(ais[actor].Decide(g));
                    if (!r.Ok) break;
                    events.AddRange(r.Events);
                }
                int lines = 0, linked = 0;
                foreach (var e in events)
                {
                    if (!string.IsNullOrEmpty(e.Message))
                    {
                        lines++;
                        string id = LogCardLink.Find(e, mirror);
                        if (id != null) { linked++; Check(e.Message.Contains(CardDatabase.Get(id).Name), "結び付けたカードの名前が行にある"); }
                    }
                    mirror.Apply(e);
                }
                Check(lines > 0 && linked > 0 && linked <= lines, "結び付いた行 " + linked + "/" + lines);
            });
        }
    }
}
