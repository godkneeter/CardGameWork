using System;
using System.Collections.Generic;
using System.IO;
using MiraesChronicle.Core;
using MiraesChronicle.Core.Presentation;

// MC-20261214-01 基盤テスト（dotnet で実行する検証プログラム。失敗があれば終了コード 1）
static class T
{
    public static int Pass, Fail;
    public static void Eq<Tv>(Tv expected, Tv actual, string name)
    {
        if (EqualityComparer<Tv>.Default.Equals(expected, actual)) { Pass++; }
        else { Fail++; Console.WriteLine("FAIL " + name + ": expected=" + expected + " actual=" + actual); }
    }
    public static void True(bool cond, string name) { Eq(true, cond, name); }
}

static class Program
{
    static int nextId = 1000;
    static CardInstance Inst(string defId, int owner, Zone z)
    {
        return new CardInstance { Id = nextId++, Def = CardDatabase.Get(defId), Owner = owner, Zone = z };
    }
    static CardInstance UnitOn(string defId, int owner)
    {
        var u = Inst(defId, owner, Zone.Battle);
        u.Sick = false; u.EnterOrder = nextId;
        return u;
    }
    static GameState BaseState()
    {
        var s = new GameState { Seed = 42, TurnNumber = 3, Active = 0, FirstPlayer = 0 };
        for (int i = 0; i < 2; i++)
        {
            s.Players[i] = new PlayerState { Index = i, Life = 20 };
            for (int k = 0; k < 20; k++) s.Players[i].Deck.Add(Inst("fire_imp", i, Zone.Deck));
        }
        s.RngState = GameState.InitialRngState(42);
        return s;
    }
    static void GiveEnergy(GameState s, int p, string defId, int n, CardColor chargeColor)
    {
        for (int i = 0; i < n; i++)
        {
            var c = Inst(defId, p, Zone.Energy);
            c.ChargeColor = chargeColor;
            s.Players[p].Energy.Add(c);
        }
    }

    static int Main()
    {
        // ---------- データ検証 ----------
        T.Eq(0, CardDatabase.Validate().Count, "CardDatabase.Validate");
        T.Eq(0, DeckDefinitions.Validate().Count, "DeckDefinitions.Validate");
        T.Eq(21, Reactions.All.Count, "reactions=21");
        bool allN = true; foreach (var d in CardDatabase.All) if (d.Rarity != Rarity.N) allN = false;
        T.True(allN, "rarity initial value N for all cards");
        T.Eq("SSR", Rules.RarityLabel(Rarity.SSR), "rarity label");

        var expected = new List<string>();
        foreach (var l in File.ReadAllLines("expected_ids.txt")) if (l.Trim().Length > 0) expected.Add(l.Trim());
        var all = CardDatabase.All;
        T.Eq(157, all.Count, "card count 157 (107+14+6+30)");
        var nonToken = new List<string>();
        foreach (var d in all) if (!d.IsToken) nonToken.Add(d.Id);
        bool prefix = nonToken.Count >= expected.Count;
        for (int i = 0; prefix && i < expected.Count; i++) if (nonToken[i] != expected[i]) prefix = false;
        T.True(prefix, "registration order of existing 106 preserved");
        T.Eq("soldier", CardDatabase.SoldierToken, "token id unchanged");
        T.True(CardDatabase.Exists("soldier"), "token exists");

        // ---------- デッキ規則 ----------
        var preset = DeckDefinitions.All[0].Cards;
        T.True(DeckRules.Check(preset).IsValid, "preset deck valid");
        var short39 = new List<string>(preset); short39.RemoveAt(0);
        T.True(!DeckRules.Check(short39).IsValid, "39 cards invalid");
        var long61 = new List<string>(preset);
        while (long61.Count < 61) long61.Add("fire_imp");
        T.True(!DeckRules.Check(long61).IsValid, "61 cards invalid");
        var five = new List<string>(preset);
        five[0] = five[1] = five[2] = five[3] = five[4] = "fire_imp";
        bool tooMany = false;
        foreach (var i in DeckRules.Check(five).Issues) if (i.Code == DeckIssueCode.TooManyCopies) tooMany = true;
        T.True(tooMany, "5 copies error");

        // ---------- セーブ移行（ECD-DECKS 1） ----------
        string oldSave = "ECD-DECKS\t1\ndeck\tdeck-abc\tテストデッキ\t1700000000000\ncard\tfire_imp\t3\ncard\tflame_bolt\t2\nend\n";
        var dec = UserDeckCodec.Decode(oldSave);
        T.True(dec.HeaderOk, "old save header ok");
        T.Eq(1, dec.Decks.Count, "old save deck count");
        T.Eq("deck-abc", dec.Decks[0].Id, "deck id unchanged");
        T.Eq(5, dec.Decks[0].Cards.Count, "old save cards");
        string round = UserDeckCodec.Encode(dec.Decks);
        var dec2 = UserDeckCodec.Decode(round);
        T.Eq(5, dec2.Decks[0].Cards.Count, "roundtrip cards");
        T.Eq("deck-abc", dec2.Decks[0].Id, "roundtrip deck id");
        string huge = "ECD-DECKS\t1\ndeck\tx\tn\t1\ncard\tfire_imp\t99\nend\n";
        var dec3 = UserDeckCodec.Decode(huge);
        T.Eq(60, dec3.Decks[0].Cards.Count, "clamp to 60");

        // ---------- マリガンと先攻初回ドローなし ----------
        var deckA = DeckDefinitions.All[0].Cards;
        var deckB = DeckDefinitions.All[1].Cards;
        var eng = new GameEngine();
        eng.StartGame(7, deckA, deckB, 0);
        T.True(eng.State.InMulligan, "mulligan phase");
        T.Eq(5, eng.State.Players[0].Hand.Count, "initial hand 5");
        var mullIds = new[] { eng.State.Players[0].Hand[0].Id, eng.State.Players[0].Hand[1].Id };
        var mr = eng.Apply(GameAction.Mulligan(0, mullIds));
        T.True(mr.Ok, "mulligan ok");
        T.Eq(5, eng.State.Players[0].Hand.Count, "hand still 5 after mulligan");
        eng.Apply(GameAction.Mulligan(1, new int[0]));
        T.True(!eng.State.InMulligan, "mulligan done");
        T.Eq(5, eng.State.Players[0].Hand.Count, "first player no draw");
        eng.Apply(GameAction.EndTurn(0));
        T.Eq(7, eng.State.Players[1].Hand.Count, "second player draws 2 on first turn (C1)");

        // ---------- チャージと残響 ----------
        var s1 = BaseState();
        var fireCard = Inst("fire_imp", 0, Zone.Hand); s1.Players[0].Hand.Add(fireCard);
        var e1 = GameEngine.FromState(s1);
        var cr = e1.Apply(GameAction.Charge(0, fireCard.Id));
        T.True(cr.Ok, "charge ok");
        T.Eq(1, s1.Players[0].ResonanceOf(CardColor.Fire), "resonance generated on charge");
        T.Eq(CardColor.Fire, s1.Players[0].Energy[0].ChargeColor, "charge color");

        var s2 = BaseState();
        s2.Players[0].Resonance[(int)CardColor.Fire] = 6;
        var fc2 = Inst("fire_imp", 0, Zone.Hand); s2.Players[0].Hand.Add(fc2);
        var e2 = GameEngine.FromState(s2);
        var cr2 = e2.Apply(GameAction.Charge(0, fc2.Id));
        T.True(!cr2.Ok && cr2.Reason == FailReason.NeedEraseChoice, "cap needs erase choice");
        var ch = GameAction.Charge(0, fc2.Id);
        ch.EraseColors = new[] { (int)CardColor.Fire };
        var cr3 = e2.Apply(ch);
        T.True(cr3.Ok, "charge with erase ok");
        T.Eq(6, s2.Players[0].ResonanceTotal, "resonance stays at cap 6");

        // 無は残響を生成しない
        var s3 = BaseState();
        var nc = Inst("mana_crystal", 0, Zone.Hand); s3.Players[0].Hand.Add(nc);
        var e3 = GameEngine.FromState(s3);
        e3.Apply(GameAction.Charge(0, nc.Id));
        T.Eq(0, s3.Players[0].ResonanceTotal, "neutral charge generates no resonance");

        // ---------- 反応（火＋闇：3ダメージ＋自傷2） ----------
        var s4 = BaseState();
        var enemy = UnitOn("lava_giant", 1); s4.Players[1].Battle.Add(enemy);
        s4.Players[0].Resonance[(int)CardColor.Fire] = 1;
        s4.Players[0].Resonance[(int)CardColor.Dark] = 1;
        var e4 = GameEngine.FromState(s4);
        var ra = GameAction.React(0, CardColor.Fire, CardColor.Dark);
        ra.Targets = new List<Target> { Target.ToUnit(enemy.Id, 1) };
        var rr = e4.Apply(ra);
        T.True(rr.Ok, "react ok");
        T.Eq(3, enemy.Damage, "reaction damage 3");
        T.Eq(18, s4.Players[0].Life, "reaction self damage 2");
        T.Eq(0, s4.Players[0].ResonanceTotal, "resonance consumed");
        T.Eq(1, s4.FusionGauge, "fusion gauge +1");
        T.True(e4.CheckReact(0, CardColor.Fire, CardColor.Dark) != FailReason.None, "react needs resonance");

        // ---------- 反応由来の強化上限（火＋火 +4、同一ユニット上限+4） ----------
        var s5 = BaseState();
        var mine = UnitOn("fire_imp", 0); s5.Players[0].Battle.Add(mine);
        s5.Players[0].Resonance[(int)CardColor.Fire] = 6;
        var e5 = GameEngine.FromState(s5);
        for (int i = 0; i < 2; i++)
        {
            var a5 = GameAction.React(0, CardColor.Fire, CardColor.Fire);
            a5.Targets = new List<Target> { Target.ToUnit(mine.Id, 0) };
            e5.Apply(a5);
        }
        T.Eq(mine.Def.Atk + 4, mine.Atk, "per-unit reaction buff cap +4");

        // ---------- 攻撃誘引（守護） ----------
        var s6 = BaseState();
        var guard = UnitOn("granite_armadillo", 1); s6.Players[1].Battle.Add(guard);
        var atk6 = UnitOn("fire_imp", 0); s6.Players[0].Battle.Add(atk6);
        var e6 = GameEngine.FromState(s6);
        T.True(e6.CheckAttack(0, atk6.Id, Target.ToPlayer(1)) != FailReason.None, "guard blocks player attack");
        T.Eq(FailReason.None, e6.CheckAttack(0, atk6.Id, Target.ToUnit(guard.Id, 1)), "attack guard ok");

        // ---------- 疾風（召喚酔い無視） ----------
        var s7 = BaseState();
        var hasty = UnitOn("swift_scout", 0); hasty.Sick = true; s7.Players[0].Battle.Add(hasty);
        var slow = UnitOn("wave_sprite", 0); slow.Sick = true; s7.Players[0].Battle.Add(slow);
        var e7 = GameEngine.FromState(s7);
        T.Eq(FailReason.None, e7.CheckAttack(0, hasty.Id, Target.ToPlayer(1)), "haste attacks while sick");
        T.True(e7.CheckAttack(0, slow.Id, Target.ToPlayer(1)) != FailReason.None, "sick cannot attack");

        // ---------- 貫通・吸収（実ダメージ基準） ----------
        var s8 = BaseState();
        var piercer = UnitOn("gaia_mammoth", 0); s8.Players[0].Battle.Add(piercer); // 貫通 6/7
        var sturdyDef = UnitOn("clay_gnome", 1); s8.Players[1].Battle.Add(sturdyDef); // 軽減1 1/1
        var e8 = GameEngine.FromState(s8);
        e8.Apply(GameAction.Attack(0, piercer.Id, Target.ToUnit(sturdyDef.Id, 1)));
        // 実ダメージ = 6-1 = 5、体力1 → 余剰4が本体へ
        T.Eq(16, s8.Players[1].Life, "pierce excess uses post-reduction damage");

        var s9 = BaseState();
        s9.Players[0].Life = 10;
        var drainer = UnitOn("dawn_cleric", 0); s9.Players[0].Battle.Add(drainer); // 吸収 2/4
        var e9 = GameEngine.FromState(s9);
        e9.Apply(GameAction.Attack(0, drainer.Id, Target.ToPlayer(1)));
        T.Eq(12, s9.Players[0].Life, "lifesteal heals dealt damage");
        // ライフ上限なし：20を超えて回復できる
        s9.Players[0].Life = 20;
        var drainer2 = UnitOn("dawn_cleric", 0); s9.Players[0].Battle.Add(drainer2);
        e9.Apply(GameAction.Attack(0, drainer2.Id, Target.ToPlayer(1)));
        T.Eq(22, s9.Players[0].Life, "life can exceed 20");

        // ---------- Boost 上限 ----------
        var s10 = BaseState();
        GiveEnergy(s10, 0, "squirrel", 4, CardColor.Nature);
        var pulse = Inst("earth_pulse", 0, Zone.Hand); s10.Players[0].Hand.Add(pulse);
        var e10 = GameEngine.FromState(s10);
        var pr = e10.Apply(GameAction.Play(0, pulse.Id, Target.None));
        T.True(pr.Ok, "earth_pulse play ok");
        T.Eq(2, s10.Players[0].BoostPlacedThisTurn, "boost placed 2");
        T.Eq(0, s10.Players[0].ResonanceTotal, "boost generates no resonance");

        // ---------- 山札切れ敗北 ----------
        var s11 = BaseState();
        s11.Players[1].Deck.Clear();
        var e11 = GameEngine.FromState(s11);
        e11.Apply(GameAction.EndTurn(0));
        T.True(s11.IsOver && s11.Winner == 0, "deck-out loses");

        // ---------- 境界融合：接触の割引と融合の +1/+1 ----------
        var s12 = BaseState();
        s12.FusionGauge = 3;
        var multi = Inst("mind_eater", 0, Zone.Hand); s12.Players[0].Hand.Add(multi); // 複数勢力
        var e12 = GameEngine.FromState(s12);
        T.True(multi.Def.IsMultiFaction, "mind_eater multi-faction");
        T.Eq(multi.Def.Cost - 1, e12.EffectiveCostFor(0, multi), "contact discount -1");

        var s13 = BaseState();
        s13.FusionGauge = 8;
        var mf = UnitOn("mind_eater", 0); s13.Players[0].Battle.Add(mf);
        s13.Players[0].Resonance[(int)CardColor.Water] = 2;
        var hc = Inst("fire_imp", 0, Zone.Hand); s13.Players[0].Hand.Add(hc);
        var e13 = GameEngine.FromState(s13);
        var a13 = GameAction.React(0, CardColor.Water, CardColor.Water);
        a13.DiscardId = hc.Id;
        var r13 = e13.Apply(a13);
        T.True(r13.Ok, "water reaction ok");
        T.Eq(9, s13.FusionGauge, "gauge reaches fusion");
        T.Eq(mf.Def.Atk + 1, mf.Atk, "fusion stage +1/+1 atk");
        T.Eq(mf.Def.Hp + 1, mf.MaxHp, "fusion stage +1/+1 hp");

        // ---------- 隠匿情報（CloneForPlayer） ----------
        var s14 = BaseState();
        var secret = Inst("mind_eater", 1, Zone.Hand); s14.Players[1].Hand.Add(secret);
        var shown = Inst("fire_imp", 1, Zone.Hand); shown.Revealed = true; s14.Players[1].Hand.Add(shown);
        var e14 = GameEngine.FromState(s14);
        var view = e14.GetPlayerView(0);
        T.Eq(CardDatabase.UnknownDef.Id, view.Players[1].Hand[0].Def.Id, "opponent hand hidden");
        T.Eq("fire_imp", view.Players[1].Hand[1].Def.Id, "revealed card visible");

        // ---------- 決定論・リプレイ ----------
        string RunScripted()
        {
            var g = new GameEngine();
            g.StartGame(99, DeckDefinitions.All[0].Cards, DeckDefinitions.All[1].Cards, 0);
            g.Apply(GameAction.Mulligan(0, new int[0]));
            g.Apply(GameAction.Mulligan(1, new int[0]));
            var mirror = new BoardMirror(DeckDefinitions.All[0].Cards.Count, DeckDefinitions.All[1].Cards.Count);
            // 開始イベントは StartGame の戻り値で適用済み前提のため、ここではミラー整合は行動分だけ見る
            for (int step = 0; step < 60 && !g.State.IsOver; step++)
            {
                int p = g.State.Active;
                var acts = g.GetLegalActions(p);
                GameAction? chosen = null;
                foreach (var a in acts) if (a.Type == ActionType.Charge) { chosen = a; break; }
                if (chosen == null) foreach (var a in acts) if (a.Type == ActionType.Play) { chosen = a; break; }
                if (chosen == null) foreach (var a in acts) if (a.Type == ActionType.Attack) { chosen = a; break; }
                if (chosen == null) chosen = GameAction.EndTurn(p);
                var res = g.Apply(chosen.Value);
                if (!res.Ok) { g.Apply(GameAction.EndTurn(p)); }
            }
            return g.ExportReplay() + "|" + g.State.Players[0].Life + "," + g.State.Players[1].Life + "," + g.State.TurnNumber;
        }
        var run1 = RunScripted();
        var run2 = RunScripted();
        T.Eq(run1, run2, "deterministic replay with same seed");

        // ---------- ミラー整合 ----------
        {
            var g = new GameEngine();
            var evs = g.StartGame(5, DeckDefinitions.All[0].Cards, DeckDefinitions.All[1].Cards, 0);
            var mirror = new BoardMirror(DeckDefinitions.All[0].Cards.Count, DeckDefinitions.All[1].Cards.Count);
            foreach (var e in evs) mirror.Apply(e);
            var m0 = g.Apply(GameAction.Mulligan(0, new[] { g.State.Players[0].Hand[0].Id }));
            foreach (var e in m0.Events) mirror.Apply(e);
            var m1 = g.Apply(GameAction.Mulligan(1, new int[0]));
            foreach (var e in m1.Events) mirror.Apply(e);
            for (int step = 0; step < 30 && !g.State.IsOver; step++)
            {
                int p = g.State.Active;
                var acts = g.GetLegalActions(p);
                GameAction? chosen = null;
                foreach (var a in acts) if (a.Type == ActionType.Charge) { chosen = a; break; }
                if (chosen == null) foreach (var a in acts) if (a.Type == ActionType.Play) { chosen = a; break; }
                if (chosen == null) chosen = GameAction.EndTurn(p);
                var res = g.Apply(chosen.Value);
                foreach (var e in res.Events) mirror.Apply(e);
                if (!res.Ok) { var et = g.Apply(GameAction.EndTurn(p)); foreach (var e in et.Events) mirror.Apply(e); }
            }
            T.Eq("", mirror.Diff(g.State), "board mirror diff empty");
        }

        Console.WriteLine("PASS=" + T.Pass + " FAIL=" + T.Fail);
        return T.Fail == 0 ? 0 : 1;
    }
}
