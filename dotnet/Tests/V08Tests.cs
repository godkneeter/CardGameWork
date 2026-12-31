using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using MiraesChronicle.AI;
using MiraesChronicle.Core;
using MiraesChronicle.Core.Presentation;
using MiraesChronicle.Sim;

namespace MiraesChronicle.Tests
{
    /// <summary>v0.8: 属性の API・堅牢・吸命・手札破壊・RngState・CPU の隠し情報・凍結リスト（PROPOSAL_v0.8 §9.2・§9.6）。</summary>
    static partial class Program
    {
        // ---- テスト専用のカード（CardDatabase には登録しない）
        static CardDefinition TUnit(string id, int cost, CardColor c, int atk, int hp, Keyword kw = Keyword.None, params EffectSpec[] effects)
        {
            var d = new CardDefinition { Id = id, Name = "テスト" + id, Cost = cost, Color = c, Type = CardType.Unit, Atk = atk, Hp = hp, Keywords = kw, ArtKey = id };
            d.Effects.AddRange(effects); return d;
        }
        static CardDefinition TSpell(string id, int cost, CardColor c, params EffectSpec[] effects)
        {
            var d = new CardDefinition { Id = id, Name = "テスト" + id, Cost = cost, Color = c, Type = CardType.Spell, ArtKey = id };
            d.Effects.AddRange(effects); return d;
        }
        static EffectSpec OnPlay(EffectKind k, int a, TargetRule t) { return new EffectSpec(Trigger.OnPlay, k, a, t); }
        static EffectSpec OnEnter(EffectKind k, int a, TargetRule t) { return new EffectSpec(Trigger.OnEnter, k, a, t); }

        static CardInstance Put(B b, int p, CardDefinition def, Zone z)
        {
            var c = new CardInstance { Id = b.S.NextInstanceId++, Def = def, Owner = p, Zone = z };
            var ps = b.S.Players[p];
            if (z == Zone.Hand) ps.Hand.Add(c);
            else if (z == Zone.Battle) { c.EnterOrder = ++b.S.EnterCounter; ps.Battle.Add(c); }
            else if (z == Zone.Energy) ps.Energy.Add(c);
            return c;
        }

        /// <summary>行動の前に盤面の写しを作り、行動のイベントを適用して状態と一致することを確かめる。</summary>
        static ActionResult ApplyMirrored(GameEngine g, GameAction a)
        {
            var m = BoardMirror.FromState(g.State);
            var r = g.Apply(a);
            Check(r.Ok, "apply " + a + " " + r.Reason);
            foreach (var e in r.Events) m.Apply(e);
            Eq("", m.Diff(g.State), "mirror diff");
            return r;
        }

        static string Sha(string s)
        {
            using (var sha = SHA256.Create())
            {
                var h = sha.ComputeHash(Encoding.UTF8.GetBytes(s));
                return string.Concat(h.Take(8).Select(x => x.ToString("x2")));
            }
        }

        /// <summary>凍結した旧 4 種（LegacyDecks.V06）の指紋。v0.7 の DeckDefinitions の 4 本と同じ中身。</summary>
        const string LegacyDecksSha = "af6fc7e1e0394ea5";

        static string LegacyText()
        {
            return string.Join("\n", LegacyDecks.V06.Select(d => d.Id + "|" + d.Name + "|" + string.Join(",", d.Cards)));
        }

        static void RunV08Tests()
        {
            // ---------------- ① enum（値を固定）
            T("V8-01 enum values", () =>
            {
                Eq(5, (int)CardColor.Earth, "earth"); Eq(6, (int)CardColor.Dark, "dark");
                Eq(16, (int)Keyword.Sturdy, "sturdy");
                Eq(10, (int)EffectKind.Drain, "drain"); Eq(11, (int)EffectKind.Discard, "discard");
                Eq((int)EventType.ChargeAllowanceChanged + 1, (int)EventType.CardDiscarded, "CardDiscarded at end");
                Eq((int)EventType.ChargeAllowanceChanged + 2, (int)EventType.DamageReduced, "DamageReduced at end");
            });
            // ---------------- ② Rules の API
            T("V8-02 ColorOrder / ColorCount / NonNeutralColors / DisplayIndex", () =>
            {
                var all = Enum.GetValues(typeof(CardColor)).Cast<CardColor>().ToList();
                Eq(Rules.ColorCount, all.Count, "count = enum values");
                Eq(Rules.ColorCount - 1, all.Max(c => (int)c), "max enum = ColorCount-1");
                Eq(Rules.ColorCount, Rules.ColorOrder.Count, "order len");
                foreach (var c in all) Eq(1, Rules.ColorOrder.Count(x => x == c), "once " + c);
                Check(Rules.ColorOrder.SequenceEqual(new[] { CardColor.Fire, CardColor.Water, CardColor.Nature, CardColor.Earth, CardColor.Light, CardColor.Dark, CardColor.Neutral }), "order");
                Check(Rules.NonNeutralColors.SequenceEqual(Rules.ColorOrder.Where(c => c != CardColor.Neutral)), "non-neutral");
                for (int i = 0; i < Rules.ColorOrder.Count; i++) Eq(i, Rules.DisplayIndex(Rules.ColorOrder[i]), "display index " + i);
                Eq(Rules.ColorCount, Rules.DisplayIndex((CardColor)99), "out of range");
                bool threw = false;
                try { ((IList<CardColor>)Rules.ColorOrder)[0] = CardColor.Dark; } catch (NotSupportedException) { threw = true; } catch (InvalidCastException) { threw = true; }
                Check(threw && Rules.ColorOrder[0] == CardColor.Fire, "ColorOrder is read-only");
            });
            T("V8-03 ColorName / ColorIconKey / KeywordNames / extra art", () =>
            {
                var names = Rules.ColorOrder.Select(Rules.ColorName).ToList();
                Check(names.SequenceEqual(new[] { "火", "水", "風", "土", "光", "闇", "無" }), string.Join(",", names));
                Eq(names.Count, names.Distinct().Count(), "distinct names");
                foreach (var c in Rules.NonNeutralColors) Check(Rules.ColorName(c) != "無", "only neutral is 無: " + c);
                var keys = Rules.ColorOrder.Select(Rules.ColorIconKey).ToList();
                Eq(keys.Count, keys.Distinct().Count(), "distinct icon keys");
                foreach (var c in Rules.NonNeutralColors) Check(Rules.ColorIconKey(c) != "icon_neutral" && Rules.ColorIconKey(c) != null, "icon " + c);
                Eq("icon_earth", Rules.ColorIconKey(CardColor.Earth), "earth icon"); Eq("icon_dark", Rules.ColorIconKey(CardColor.Dark), "dark icon");
                foreach (Keyword k in Enum.GetValues(typeof(Keyword))) if (k != Keyword.None) Check(Rules.KeywordNames(k).Length > 0, "keyword name " + k);
                Eq("軽減1", Rules.KeywordNames(Keyword.Sturdy), "sturdy name");
                Eq("攻撃誘引・軽減1", Rules.KeywordNames(Keyword.Guard | Keyword.Sturdy), "guard+sturdy");
                var extra = ValidationInput.DefaultExtraArt();
                Check(extra.SequenceEqual(new[] { "card_back", "icon_fire", "icon_water", "icon_nature", "icon_earth", "icon_light", "icon_dark", "icon_neutral" }), string.Join(",", extra));
                Eq("土属性のエネルギーが必要", Rules.FailText(FailReason.NeedColor, 0, CardColor.Earth), "fail text earth");
            });
            T("V8-04 effect texts", () =>
            {
                Eq("相手プレイヤーに2ダメージを与え、自分のライフを2回復", CardText.Describe(TSpell("t_drain", 2, CardColor.Dark, OnPlay(EffectKind.Drain, 2, TargetRule.EnemyPlayer))), "drain");
                Eq("相手の手札をランダムに1枚捨てさせる", CardText.Describe(TSpell("t_disc", 3, CardColor.Dark, OnPlay(EffectKind.Discard, 1, TargetRule.EnemyPlayer))), "discard");
                Eq("軽減1\n登場時：相手の手札をランダムに1枚捨てさせる", CardText.Describe(TUnit("t_u", 3, CardColor.Dark, 2, 2, Keyword.Sturdy, OnEnter(EffectKind.Discard, 1, TargetRule.EnemyPlayer))), "unit");
            });

            // ---------------- 堅牢
            var sturdy = TUnit("t_sturdy", 4, CardColor.Earth, 2, 5, Keyword.Sturdy);
            T("V8-10 sturdy reduces combat damage by 1, DamageReduced before UnitDamaged", () =>
            {
                var b = new B(); var a = b.Unit(0, "old_golem"); var d = Put(b, 1, sturdy, Zone.Battle); var g = b.E();
                var r = ApplyMirrored(g, GameAction.Attack(0, a.Id, Target.ToUnit(d.Id, 1)));
                Eq(2, d.Damage, "3-1 = 2 damage"); Eq(2, a.Damage, "counter 2");
                int iRed = r.Events.FindIndex(e => e.Type == EventType.DamageReduced && e.CardId == d.Id);
                int iDmg = r.Events.FindIndex(e => e.Type == EventType.UnitDamaged && e.CardId == d.Id);
                Check(iRed >= 0 && iDmg > iRed, "order"); Eq(1, r.Events[iRed].Amount, "amount 1"); Eq(2, r.Events[iDmg].Amount, "damaged 2");
            });
            T("V8-11 sturdy: 1 damage becomes 0 (DamageReduced only) and every hit is reduced", () =>
            {
                var b = new B(); var a = b.Unit(0, "squirrel"); var d = Put(b, 1, sturdy, Zone.Battle); var g = b.E();
                // squirrel 2/1 → 1 ダメージ
                var r = ApplyMirrored(g, GameAction.Attack(0, a.Id, Target.ToUnit(d.Id, 1)));
                Eq(1, d.Damage, "2-1");
                var b2 = new B(); var d2 = Put(b2, 1, sturdy, Zone.Battle); b2.Energies(0, "fire_imp", 4); var sp = b2.Hand(0, "inferno"); var g2 = b2.E();
                var r2 = ApplyMirrored(g2, GameAction.Play(0, sp.Id, Target.None));
                Eq(1, d2.Damage, "inferno 2 -> 1");
                var b3 = new B(); var d3 = Put(b3, 1, sturdy, Zone.Battle); b3.Energies(0, "fire_imp", 3); var ft = b3.Hand(0, "flamethrower"); var g3 = b3.E();
                var r3 = ApplyMirrored(g3, GameAction.Play(0, ft.Id, Target.ToUnit(d3.Id, 1)));
                Eq(0, d3.Damage, "1 -> 0");
                Check(r3.Events.Any(e => e.Type == EventType.DamageReduced && e.CardId == d3.Id), "reduced shown");
                Check(!r3.Events.Any(e => e.Type == EventType.UnitDamaged && e.CardId == d3.Id), "no UnitDamaged at 0");
            });
            T("V8-12 sturdy: pierce uses reduced damage, 吸収も実ダメージ基準", () =>
            {
                var weak = TUnit("t_sturdy_weak", 2, CardColor.Earth, 1, 2, Keyword.Sturdy);
                var b = new B(); var a = b.Unit(0, "mercenary"); var d = Put(b, 1, weak, Zone.Battle); var g = b.E(); // 4/3 貫通 vs 1/2 堅牢
                Check(g.Apply(GameAction.Attack(0, a.Id, Target.ToUnit(d.Id, 1))).Ok, "attack"); // 写しはテスト用カードの破壊を引けないので使わない
                Eq(Rules.StartingLife - 1, g.State.Players[1].Life, "pierce excess (4-1)-2 = 1");
                var b2 = new B(); var w = b2.Unit(0, "white_knight"); var d2 = Put(b2, 1, sturdy, Zone.Battle); b2.S.Players[0].Life = 10; var g2 = b2.E(); // 3/4 吸収
                ApplyMirrored(g2, GameAction.Attack(0, w.Id, Target.ToUnit(d2.Id, 1)));
                Eq(2, d2.Damage, "3-1"); Eq(12, g2.State.Players[0].Life, "吸収は3-1");
                var b3 = new B(); var att = Put(b3, 0, sturdy, Zone.Battle); var def = b3.Unit(1, "squirrel"); var g3 = b3.E();
                ApplyMirrored(g3, GameAction.Attack(0, att.Id, Target.ToUnit(def.Id, 1)));
                Eq(1, att.Damage, "attacker with sturdy also reduced (2-1)");
                Check(Math.Abs(CpuPlayer.UnitValue(new CardInstance { Def = sturdy }) - CpuPlayer.UnitValue(new CardInstance { Def = TUnit("t_plain", 4, CardColor.Earth, 2, 5) }) - 0.8) < 1e-9, "UnitValue +0.8");
            });

            // ---------------- 吸命
            T("V8-20 drain: damage then heal then state check", () =>
            {
                var drain = TSpell("t_drain", 2, CardColor.Dark, OnPlay(EffectKind.Drain, 2, TargetRule.EnemyPlayer));
                var b = new B(); Put(b, 0, TUnit("t_dark_e", 1, CardColor.Dark, 1, 1), Zone.Energy); b.Energy(0, "old_golem"); var c = Put(b, 0, drain, Zone.Hand);
                b.S.Players[0].Life = 19; var g = b.E();
                var r = ApplyMirrored(g, GameAction.Play(0, c.Id, Target.None));
                Eq(Rules.StartingLife - 2, g.State.Players[1].Life, "opp -2"); Eq(21, g.State.Players[0].Life, "19+2");
                int iD = r.Events.FindIndex(e => e.Type == EventType.PlayerDamaged), iH = r.Events.FindIndex(e => e.Type == EventType.PlayerHealed);
                Check(iD >= 0 && iH > iD, "damage before heal"); Eq(2, r.Events[iH].Amount, "回復2");
                var b2 = new B(); Put(b2, 0, TUnit("t_dark_e", 1, CardColor.Dark, 1, 1), Zone.Energy); b2.Energy(0, "old_golem"); var c2 = Put(b2, 0, drain, Zone.Hand);
                b2.S.Players[1].Life = 2; var g2 = b2.E();
                var r2 = g2.Apply(GameAction.Play(0, c2.Id, Target.None));
                Check(g2.State.IsOver && g2.State.Winner == 0, "lethal drain wins"); Eq(EventType.GameOver, r2.Events.Last().Type, "GameOver last");
            });

            // ---------------- 手札破壊・RngState
            var disc1 = TSpell("t_disc1", 3, CardColor.Dark, OnPlay(EffectKind.Discard, 1, TargetRule.EnemyPlayer));
            var disc2 = TSpell("t_disc2", 7, CardColor.Dark, OnPlay(EffectKind.Discard, 2, TargetRule.EnemyPlayer));
            Func<CardDefinition, int, uint, B> discSetup = (card, oppHand, rng) =>
            {
                var b = new B(); Put(b, 0, TUnit("t_dark_e", 1, CardColor.Dark, 1, 1), Zone.Energy); b.Energies(0, "old_golem", 6); Put(b, 0, card, Zone.Hand);
                var ids = new[] { "fire_imp", "squirrel", "wave_sprite", "squire", "watchdog" };
                for (int i = 0; i < oppHand; i++) b.Hand(1, ids[i % ids.Length]);
                b.S.RngState = rng; return b;
            };
            T("V8-30 discard: random card from opponent hand to graveyard, mirror in sync", () =>
            {
                var b = discSetup(disc1, 3, 12345u); var g = b.E(); var card = b.S.Players[0].Hand[0];
                var r = ApplyMirrored(g, GameAction.Play(0, card.Id, Target.None));
                Eq(2, g.State.Players[1].Hand.Count, "hand 3 -> 2"); Eq(1, g.State.Players[1].Graveyard.Count, "grave +1");
                var ev = r.Events.Single(e => e.Type == EventType.CardDiscarded);
                Eq(1, ev.Player, "discarding side"); Eq(card.Id, ev.SourceId, "source"); Eq(g.State.Players[1].Graveyard[0].Id, ev.CardId, "card");
                Eq(g.State.Players[1].Graveyard[0].Def.Id, ev.DefId, "def"); Check(ev.Message.Contains("捨てさせられた"), ev.Message);
                Check(g.State.RngState != 12345u, "rng advanced");
                var b2 = discSetup(disc2, 3, 777u); var g2 = b2.E();
                ApplyMirrored(g2, GameAction.Play(0, b2.S.Players[0].Hand[0].Id, Target.None));
                Eq(1, g2.State.Players[1].Hand.Count, "discard 2");
            });
            T("V8-31 discard on empty hand fizzles with message; partial when 1 card", () =>
            {
                var b = discSetup(disc1, 0, 1u); var g = b.E();
                var r = ApplyMirrored(g, GameAction.Play(0, b.S.Players[0].Hand[0].Id, Target.None));
                var f = r.Events.Single(e => e.Type == EventType.EffectFizzled); Check(f.Message.Contains("手札がないため不発"), f.Message);
                Eq(1u, g.State.RngState, "rng not advanced when fizzled");
                var b2 = discSetup(disc2, 1, 1u); var g2 = b2.E();
                var r2 = ApplyMirrored(g2, GameAction.Play(0, b2.S.Players[0].Hand[0].Id, Target.None));
                Eq(1, r2.Events.Count(e => e.Type == EventType.CardDiscarded), "1 discarded"); Eq(1, r2.Events.Count(e => e.Type == EventType.EffectFizzled), "then fizzles");
                var f2 = r2.Events.Single(e => e.Type == EventType.EffectFizzled);
                Check(f2.Message.Contains("これ以上捨てる手札がない") && !f2.Message.Contains("不発"), "partial: not 'fizzled' after 1 discard: " + f2.Message);
            });
            T("V8-32 RngState: reproducible, cloned by value, StartGame from seed", () =>
            {
                Func<uint, string> pick = rng => { var b = discSetup(disc1, 5, rng); var g = b.E(); var r = g.Apply(GameAction.Play(0, b.S.Players[0].Hand[0].Id, Target.None)); return r.Events.Single(e => e.Type == EventType.CardDiscarded).CardId + "/" + g.State.RngState; };
                Eq(pick(42u), pick(42u), "same RngState -> same discard");
                var picks = new HashSet<string>(); for (uint s = 1; s <= 40; s++) picks.Add(pick(s).Split('/')[0]);
                Check(picks.Count >= 3, "different states pick different cards: " + picks.Count);
                var st = new B().S; st.RngState = 99u; var cl = st.Clone(); cl.NextRandom(10); cl.NextRandom(10);
                Eq(99u, st.RngState, "clone does not advance original"); Check(cl.RngState != 99u, "clone advanced");
                var ga = new GameEngine(); ga.StartGame(123, P(0), P(1)); var gb = new GameEngine(); gb.StartGame(123, P(0), P(1)); var gc = new GameEngine(); gc.StartGame(124, P(0), P(1));
                Eq(ga.State.RngState, gb.State.RngState, "same seed"); Check(ga.State.RngState != gc.State.RngState && ga.State.RngState != 0, "seed dependent, non-zero");
                Eq(GameState.InitialRngState(123), ga.State.RngState, "InitialRngState");
                var z = new GameState(); int v = z.NextRandom(5); Check(v >= 0 && v < 5 && z.RngState != 0, "zero state handled");
                Eq(0, z.NextRandom(0), "max 0");
                // 乱数の分布がおおむね一様（0〜4 が各 2000 回 ±15%）
                var u = new GameState { RngState = GameState.InitialRngState(7) }; var hist = new int[5]; for (int i = 0; i < 10000; i++) hist[u.NextRandom(5)]++;
                Check(hist.All(h => h > 1700 && h < 2300), string.Join(",", hist));
            });
            T("V8-33 CPU does not look at opponent hand contents (discard)", () =>
            {
                var discUnit = TUnit("t_disc_unit", 3, CardColor.Dark, 2, 2, Keyword.None, OnEnter(EffectKind.Discard, 1, TargetRule.EnemyPlayer));
                var vanilla = TUnit("t_vanilla", 3, CardColor.Dark, 2, 2);
                Func<string[], uint, B> setup = (oppHand, rng) =>
                {
                    var b = new B(); Put(b, 0, TUnit("t_dark_e", 1, CardColor.Dark, 1, 1), Zone.Energy); b.Energies(0, "old_golem", 2);
                    Put(b, 0, vanilla, Zone.Hand); Put(b, 0, discUnit, Zone.Hand); b.S.Players[0].ChargedThisTurn = true;
                    foreach (var id in oppHand) b.Hand(1, id); b.Unit(1, "squirrel"); b.S.RngState = rng; return b;
                };
                var decisions = new HashSet<string>();
                foreach (var hand in new[] { new[] { "fire_imp", "squirrel", "volcanos" }, new[] { "seraphina", "elder_oak", "watchdog" }, new[] { "mana_crystal", "furnace", "abyss_beast" } })
                    foreach (var rng in new uint[] { 1u, 2u, 0xDEADBEEFu })
                    {
                        var b = setup(hand, rng); var g = b.E(); string before = Fingerprint(g.State); uint rb = g.State.RngState;
                        var a = new CpuPlayer(0).Decide(g);
                        Eq(before, Fingerprint(g.State), "decide does not change state"); Eq(rb, g.State.RngState, "decide does not advance rng");
                        Check(g.State.Find(a.CardId) != null && g.State.Find(a.CardId).Def.Id == "t_disc_unit", "prefers discard unit: " + a);
                        decisions.Add(a.ToString());
                    }
                Eq(1, decisions.Count, "same decision regardless of hand contents / rng: " + string.Join(" ", decisions));
                // 相手の手札が 0 枚なら補正は 0（同じ性能のバニラと同点 → 先に並ぶバニラ）
                var b0 = setup(new string[0], 1u); var g0 = b0.E(); var a0 = new CpuPlayer(0).Decide(g0);
                Eq("t_vanilla", g0.State.Find(a0.CardId).Def.Id, "no bias with empty opponent hand");
            });

            // ---------------- データの検証（Validate の新しい規則）
            T("V8-40 CardDatabase.Validate rules for v0.8", () =>
            {
                // 上限の検査を独立に見るため、堅牢・吸命・手札破壊を持つ既存カードを除いた一覧に足す
                var baseCards = CardDatabase.All.Where(c => !c.Has(Keyword.Sturdy) && !c.Effects.Any(e => e.Kind == EffectKind.Drain || e.Kind == EffectKind.Discard)).ToList();
                Func<CardDefinition[], List<string>> V = extra => CardDatabase.Validate(new List<CardDefinition>(baseCards.Concat(extra)));
                Eq(0, V(new CardDefinition[0]).Count, "base ok");
                Check(V(new[] { TSpell("x1", 2, CardColor.Dark, OnPlay(EffectKind.Discard, 1, TargetRule.EnemyPlayer)) }).Count == 0, "discard cost");
                Check(V(new[] { TSpell("x2", 6, CardColor.Dark, OnPlay(EffectKind.Discard, 2, TargetRule.EnemyPlayer)) }).Count == 0, "discard 2 cost");
                Check(V(new[] { TSpell("x3", 9, CardColor.Dark, OnPlay(EffectKind.Discard, 3, TargetRule.EnemyPlayer)) }).Any(e => e.Contains("amount > 2")), "discard 3");
                Check(V(new[] { TUnit("x4", 4, CardColor.Dark, 1, 1, Keyword.None, new EffectSpec(Trigger.OnDestroy, EffectKind.Discard, 1, TargetRule.EnemyPlayer)) }).Any(e => e.Contains("OnDestroy")), "discard on destroy");
                Check(V(new[] { TSpell("x5", 3, CardColor.Dark, OnPlay(EffectKind.Drain, 2, TargetRule.EnemyUnit)) }).Any(e => e.Contains("target must be EnemyPlayer")), "drain target");
                Check(V(new[] { TSpell("x6", 3, CardColor.Fire, OnPlay(EffectKind.Drain, 2, TargetRule.EnemyPlayer)) }).Any(e => e.Contains("only in Dark")), "drain color");
                Check(V(new[] { TUnit("x7", 4, CardColor.Earth, 1, 5, Keyword.Guard | Keyword.Sturdy) }).Any(e => e.Contains("guard+sturdy needs cost >= 5")), "guard+sturdy cost");
                Check(V(new[] { TUnit("x8", 5, CardColor.Earth, 1, 5, Keyword.Guard | Keyword.Sturdy), TUnit("x9", 6, CardColor.Earth, 1, 5, Keyword.Guard | Keyword.Sturdy) }).Any(e => e.Contains("guard+sturdy cards 2")), "guard+sturdy count");
                var six = Enumerable.Range(0, 6).Select(i => TUnit("s" + i, 3, CardColor.Earth, 1, 3, Keyword.Sturdy)).ToArray();
                Check(V(six).Any(e => e.Contains("sturdy cards 6")), "sturdy max 5");
                Eq(0, V(six.Take(5).ToArray()).Count, "5 sturdy ok");
                var drains = Enumerable.Range(0, 5).Select(i => TSpell("d" + i, 2, CardColor.Dark, OnPlay(EffectKind.Drain, 2, TargetRule.EnemyPlayer))).ToArray();
                Check(V(drains).Any(e => e.Contains("drain cards 5")), "drain max 4");
                var discs = Enumerable.Range(0, 4).Select(i => TSpell("q" + i, 3, CardColor.Dark, OnPlay(EffectKind.Discard, 1, TargetRule.EnemyPlayer))).ToArray();
                Check(V(discs).Any(e => e.Contains("discard cards 4")), "discard max 3");
            });
            T("V8-41 DeckDefinition: IsMono / ColorLabel / mono allowed by Validate", () =>
            {
                var mono = new DeckDefinition { Id = "m", Name = "m", ColorA = CardColor.Fire, ColorB = CardColor.Fire, KeyCardId = "fire_imp", Archetype = "速攻",
                    Cards = DeckSim.L(3, "fire_imp", 3, "powder_boy", 3, "flame_bolt", 3, "flamethrower", 3, "berserker", 3, "inferno", 3, "mercenary", 3, "lava_giant", 3, "volcanos", 3, "ember_scout", 3, "furnace", 3, "old_golem", 3, "merchant", 1, "watchdog") };
                Check(mono.IsMono, "mono"); Eq("火（単色）", mono.ColorLabel, "mono label"); Eq(1, mono.Colors.Count, "colors");
                Eq(0, DeckDefinitions.Validate(new List<DeckDefinition> { mono }).Count, string.Join(",", DeckDefinitions.Validate(new List<DeckDefinition> { mono })));
                var off = new DeckDefinition { Id = "m2", Name = "m2", ColorA = CardColor.Fire, ColorB = CardColor.Fire, KeyCardId = "fire_imp", Archetype = "速攻", Cards = new List<string>(mono.Cards) };
                off.Cards[off.Cards.Count - 1] = "squire";
                Check(DeckDefinitions.Validate(new List<DeckDefinition> { off }).Any(e => e.Contains("off-color squire")), "off color in mono");
                var dup = DeckDefinitions.Validate(new List<DeckDefinition> { mono, mono }); Check(dup.Any(e => e.Contains("duplicate preset id")), "dup id");
                var nokey = new DeckDefinition { Id = "m3", Name = "m3", ColorA = CardColor.Fire, ColorB = CardColor.Fire, KeyCardId = "seraphina", Archetype = "x", Cards = new List<string>(mono.Cards) };
                Check(DeckDefinitions.Validate(new List<DeckDefinition> { nokey }).Any(e => e.Contains("KeyCardId")), "key card must be in deck");
                var p0 = DeckDefinitions.All[0]; Check(!p0.IsMono, "fire_nature not mono"); Eq("火 × 風", p0.ColorLabel, "label");
                foreach (var d in DeckDefinitions.All) Check(!string.IsNullOrEmpty(d.KeyCardId) && d.Cards.Contains(d.KeyCardId) && !string.IsNullOrEmpty(d.Archetype), "meta " + d.Id);
            });


            // ---------------- 段階 2: カード 107 種・プリセット 14 種・旧版のマイデッキ
            T("V8-50 card counts and ids (14 new + 6 fusion + 30 multicolor, 157 total)", () =>
            {
                Eq(157, CardDatabase.All.Count, "total incl token");
                foreach (var c in Rules.NonNeutralColors)
                {
                    int added = c == CardColor.Water || c == CardColor.Earth ? 1 : 3;
                    Eq(16 + added + (c == CardColor.Fire ? 6 : c == CardColor.Water ? 4 : 5), CardDatabase.All.Count(d => d.Color == c && d.IsDeckCard), "主属性 " + c); // MC-20261224-02: 主属性は火6・水4・ほか5
                }
                Eq(10, CardDatabase.All.Count(d => d.Color == CardColor.Neutral && d.IsDeckCard), "neutral 10");
                Eq(1, CardDatabase.All.Count(d => d.IsToken), "1 token");
                Eq(5, CardDatabase.All.Count(d => d.Has(Keyword.Sturdy)), "sturdy 5");
                Eq(4, CardDatabase.All.Count(d => d.Effects.Any(e => e.Kind == EffectKind.Drain)), "drain 4");
                Eq(3, CardDatabase.All.Count(d => d.Effects.Any(e => e.Kind == EffectKind.Discard)), "discard 3");
                foreach (var d in CardDatabase.All) Eq(d.Id, d.ArtKey, "ArtKey = Id " + d.Id);
                // 既存カードの定義順は変えない（マイデッキのシャッフル結果を保つ）。v0.8 のカードは後ろ
                int firstNew = CardDatabase.All.ToList().FindIndex(d => d.Id == "fire_lance");
                Eq(53, firstNew, "new cards after the 53 old ones");
                var addedIds = new[] {
                    "ember_priestess", "ember_forge", "dawn_priestess", "unity_cathedral",
                    "shadow_altar_keeper", "blood_contractor", "breeze_spirit", "swift_scout",
                    "tailwind_sprite", "light_shield", "shadow_hide", "gale_rider",
                    "radiant_wallkeeper", "mist_priestess"
                };
                Check(CardDatabase.All.Skip(107).Take(14).Select(d => d.Id).SequenceEqual(addedIds), "新規14種の登録順");
                // 旧54種は v08_cards.tsv に変換表21の差分を適用して照合する。
                string tsv = System.IO.Path.Combine(ProjectRoot, "docs", "v08_cards.tsv"); // --root（既定は out/ の 2 つ上）
                if (System.IO.File.Exists(tsv))
                {
                    var lines = System.IO.File.ReadAllLines(tsv).Skip(1).Where(l => l.Trim().Length > 0).ToList();
                    Eq(54, lines.Count, "tsv rows");
                    foreach (var l in lines)
                    {
                        var f = l.Split('\t');
                        Check(CardDatabase.Exists(f[0]), "exists " + f[0]);
                        var d = CardDatabase.Get(f[0]);
                        f[9] = f[9].Replace("速攻", "疾風").Replace("守護", "攻撃誘引").Replace("堅牢", "軽減1");
                        switch (d.Id)
                        {
                            case "forge_smith": f[5] = "3"; f[6] = "3"; break;
                            case "mermaid_singer": f[6] = "3"; break; // MC-20261231-01: 2/2→2/3
                            case "blaze_knight": f[5] = "6"; f[6] = "4"; break;
                            case "leviathan": f[5] = "8"; f[6] = "9"; break;
                            case "jungle_serpent": f[6] = "6"; break;
                            case "clay_gnome":
                            case "shadow_familiar":
                            case "grave_robber":
                            case "temple_porter": f[6] = "1"; break;
                            case "mind_eater": f[5] = "6"; f[6] = "7"; break;
                            // MC-20261215-07A: 条件は文頭（「そうした場合、」「自軍ユニットがN体以上いる場合、」）、「最大N体」を表示する
                            case "wisdom_tide": f[9] = "手札を1枚捨てる。そうした場合、3枚ドロー"; break;
                            case "stag_king": f[9] = "登場時：自軍ユニット全体に+1/+0（そのターン中）。自軍ユニットが4体以上いる場合、自軍ユニット最大2体を追加行動させる"; break;
                            case "stone_skin": f[9] = "自軍ユニット1体に+0/+3"; break;
                            case "death_sentence": f[3] = "5"; f[9] = "相手ユニット1体を破壊する。自分は1ダメージを受ける。1枚ドロー"; break;
                            case "masked_colossus":
                                f[5] = "7"; f[6] = "8";
                                // MC-20261215-07A: 対象なし＝このユニット。正式文と完全一致
                                f[9] = "登場時：残響2個を消費してもよい。そうした場合、このユニットは永続+2/+2を得る";
                                break;
                        }
                        Eq(f[1], d.Name, "name " + f[0]); Eq(f[2], d.Color.ToString(), "color " + f[0]); Eq(int.Parse(f[3]), d.Cost, "cost " + f[0]); Eq(f[4], d.Type.ToString(), "type " + f[0]);
                        if (d.Type == CardType.Unit) { Eq(int.Parse(f[5]), d.Atk, "atk " + f[0]); Eq(int.Parse(f[6]), d.Hp, "hp " + f[0]); }
                        Eq(f[7].Length == 0 ? Keyword.None : (Keyword)Enum.Parse(typeof(Keyword), f[7].Replace("|", ",")), d.Keywords, "kw " + f[0]);
                        Eq(f[9].Replace("／", "\n"), d.RulesText, "text " + f[0]);
                    }
                }
            });
            T("V8-51 21種の順序・単色6種・プリセット検証", () =>
            {
                var ids = DeckDefinitions.All.Select(d => d.Id).ToList();
                Check(ids.SequenceEqual(new[] { "fire_nature", "water_light", "fire_light", "water_nature", "mono_fire", "mono_water", "mono_nature", "mono_earth", "mono_light", "mono_dark",
                    "earth_dark", "fire_earth", "water_dark", "nature_dark", "neutral_axis", "composite_bridge",
                    "fire_water", "fire_dark", "water_earth", "light_dark", "nature_earth_light" }), string.Join(",", ids));
                Eq(6, DeckDefinitions.All.Count(d => d.IsMono), "6 mono");
                foreach (var c in Rules.NonNeutralColors) Eq(1, DeckDefinitions.All.Count(d => d.IsMono && d.ColorA == c), "one mono deck of " + c);
                foreach (var d in DeckDefinitions.All.Where(x => x.IsMono))
                {
                    int own = d.Cards.Count(id => CardDatabase.Get(id).Color == d.ColorA), neu = d.Cards.Count(id => CardDatabase.Get(id).Color == CardColor.Neutral);
                    Check(own >= 34 && own + neu == 40 && neu <= 6, d.Id + " own " + own + " neutral " + neu);
                    Eq(Rules.ColorName(d.ColorA) + "（単色）", d.ColorLabel, "label " + d.Id);
                }
                Eq(3, DeckDefinitions.Get("water_dark").Cards.Count(id => CardDatabase.Get(id).Effects.Any(e => e.Kind == EffectKind.Discard)), "water_dark discard <= 3");
                Eq(0, DeckDefinitions.Validate().Count, string.Join(",", DeckDefinitions.Validate()));
                foreach (var d in DeckDefinitions.All) Check(DeckRules.Check(d.Cards).IsValid, d.Id);
                var colorUse = new Dictionary<CardColor, int>();
                foreach (var d in DeckDefinitions.All) foreach (var c in d.Colors) { int n; colorUse.TryGetValue(c, out n); colorUse[c] = n + 1; }
                foreach (var c in Rules.NonNeutralColors) Check(colorUse[c] >= 3, "each color used by 3+ presets: " + c);
                var unused = CardDatabase.All.Where(cd => cd.IsDeckCard && !DeckDefinitions.All.Any(d => d.Cards.Contains(cd.Id)));
                Check(!unused.Any(), "プリセット未投入: " + string.Join(", ", unused.Select(cd => cd.Id)));
            });
            T("V8-52 DeckRules with earth and dark (W1/W2/TopColors)", () =>
            {
                var w2 = DeckRules.Check(L(3, "clay_gnome", 3, "vein_digger", 3, "rockfall", 3, "stone_tower_guard", 3, "stoneaxe_brute", 3, "rock_ram", 3, "rock_crusher", 3, "mountain_giant", 3, "moving_wall", 3, "shell_tortoise", 3, "cave_miner", 2, "earthquake", 2, "curse", 3, "merchant"));
                var low = One(w2, DeckIssueCode.LowColorCount); Eq(CardColor.Dark, low.Color, "dark low"); Eq(2, low.Value, "2"); Check(low.Text.Contains("闇属性が2枚"), low.Text);
                Eq(35, w2.ColorCount(CardColor.Earth), "earth count");
                var w1 = DeckRules.Check(L(3, "clay_gnome", 3, "vein_digger", 3, "rockfall", 3, "curse", 3, "ambush", 3, "ghoul", 3, "fire_imp", 3, "flame_bolt", 3, "berserker", 3, "merchant", 3, "old_golem", 3, "watchdog", 3, "wandering_bard", 1, "iron_gate"));
                var many = One(w1, DeckIssueCode.ManyColors); Eq(3, many.Value, "3 colors (earth, dark, fire)"); Check(many.Text.Contains("火・土・闇"), "display order: " + many.Text);
                Check(DeckRules.TopColors(L(3, "curse", 3, "clay_gnome", 3, "fire_imp")).SequenceEqual(new[] { CardColor.Fire, CardColor.Earth, CardColor.Dark }), "tie -> ColorOrder");
            });
            T("V8-53 my-deck file saved by v1.2.0 (fixtures/decks_v120.txt)", () =>
            {
                string path = System.IO.Path.Combine(ProjectRoot, "dotnet", "fixtures", "decks_v120.txt"); // --root で決める（ビルド先に依存しない）
                Check(System.IO.File.Exists(path), "fixture " + path);
                string text = System.IO.File.ReadAllText(path);
                var r = UserDeckCodec.Decode(text);
                Check(r.HeaderOk && !r.ReadOnly && !r.NeedsBackup, "reads cleanly: " + string.Join(" / ", r.Notes));
                Eq(4, r.Decks.Count, "4 decks"); Eq(0, r.DroppedUnknown, "no unknown cards");
                Eq("灼熱の猛進（コピー）", r.Decks[0].Name, "name");
                for (int i = 0; i < 2; i++)
                {
                    var a = new List<string>(r.Decks[i].Cards); a.Sort(DeckRules.CanonicalOrder);
                    var b = new List<string>(LegacyDecks.V06[i].Cards); b.Sort(DeckRules.CanonicalOrder);
                    Check(a.SequenceEqual(b), "same cards as v0.7 preset " + i);
                    var chk = DeckRules.Check(r.Decks[i].Cards); Check(chk.IsValid && chk.WarningCount == 0, "valid " + i);
                }
                Check(!DeckRules.Check(r.Decks[2].Cards).IsValid && r.Decks[3].Cards.Count == 0, "incomplete decks stay as they are");
                Eq(text, UserDeckCodec.Encode(r.Decks), "save after load is byte identical to the v1.2.0 file");
                // 旧カードだけのデッキは、v0.8 でも同じ並び（CanonicalOrder）→ 同じ試合になる
                var spec = DeckSpec.FromCards("u", r.Decks[0].Cards);
                var order = CardDatabase.All.Take(53).Select(d => d.Id).ToList();
                Check(spec.Cards.Select(id => order.IndexOf(id)).Zip(spec.Cards.Skip(1).Select(id => order.IndexOf(id)), (x, y) => x <= y).All(v => v), "canonical order = v1.2.0 db order");
            });

            // ---------------- 回帰（凍結リスト・Sim の API）
            T("REG-01 frozen legacy decks (LegacyDecks.V06) unchanged", () =>
            {
                Eq(LegacyDecksSha, Sha(LegacyText()), "legacy decks sha");
                Check(LegacyDecks.V06.Select(d => d.Id).SequenceEqual(new[] { "fire_nature", "water_light", "fire_light", "water_nature" }), "ids");
                foreach (var d in LegacyDecks.V06) Check(DeckRules.Check(d.Cards).IsValid, d.Id);
                var cfg = SimConfig.Legacy(3, 1000); Eq(4, cfg.Decks.Count, "legacy config"); Eq(1000, cfg.Seed, "seed");
                cfg.Decks[0].Cards[0] = "x"; Check(LegacyDecks.V06[0].Cards[0] != "x", "Legacy() returns copies");
                for (int i = 0; i < 4; i++) Eq(DeckDefinitions.All[i].Id, LegacyDecks.V06[i].Id, "preset order 0-3 keeps v0.6 ids");
                Eq(7, DeckSim.ExtremeDecks(true).Count, "legacy extremes");
                Check(DeckSim.ExtremeDecks(false).Select(k => k.Key).Skip(7).SequenceEqual(new[] { "sturdy_wall", "discard_rush", "drain_burn" }), "v08 extremes");
                foreach (var kv in DeckSim.ExtremeDecks(false)) Check(DeckRules.Check(kv.Value).IsValid, "extreme valid " + kv.Key);
                Check(DeckSim.ExtremeDecks(false).Take(7).Select(k => k.Key).SequenceEqual(DeckSim.ExtremeDecks(true).Select(k => k.Key)), "v08 extremes start with legacy 7");
            });
        }
    }
}
