using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using MiraesChronicle.AI;
using MiraesChronicle.Core;
using MiraesChronicle.Core.Interaction;
using MiraesChronicle.Core.Presentation;
using MiraesChronicle.Sim;

namespace MiraesChronicle.Tests
{
    /// <summary>テスト用の状態ビルダー。</summary>
    sealed class B
    {
        public GameState S = new GameState();
        public B(int active = 0)
        {
            S.Players[0] = new PlayerState { Index = 0 };
            S.Players[1] = new PlayerState { Index = 1 };
            S.Active = active; S.FirstPlayer = 0; S.TurnNumber = 3;
            for (int p = 0; p < 2; p++) for (int i = 0; i < 10; i++) Deck(p, "old_golem");
        }
        CardInstance New(int p, string id, Zone z) { return new CardInstance { Id = S.NextInstanceId++, Def = CardDatabase.Get(id), Owner = p, Zone = z }; }
        public CardInstance Hand(int p, string id) { var c = New(p, id, Zone.Hand); S.Players[p].Hand.Add(c); return c; }
        public CardInstance Energy(int p, string id, bool tapped = false) { var c = New(p, id, Zone.Energy); c.Tapped = tapped; S.Players[p].Energy.Add(c); return c; }
        public CardInstance Unit(int p, string id, bool sick = false, bool tapped = false) { var c = New(p, id, Zone.Battle); c.Sick = sick; c.Tapped = tapped; c.EnterOrder = ++S.EnterCounter; S.Players[p].Battle.Add(c); return c; }
        public CardInstance Deck(int p, string id) { var c = New(p, id, Zone.Deck); S.Players[p].Deck.Add(c); return c; }
        public void Energies(int p, string id, int n) { for (int i = 0; i < n; i++) Energy(p, id); }
        public GameEngine E() { return GameEngine.FromState(S); }
    }

    static partial class Program
    {
        static int passed, failed;
        static readonly List<string> failures = new List<string>();

        static void Check(bool cond, string msg)
        {
            if (!cond) throw new Exception("ASSERT: " + msg);
        }
        static void Eq<T>(T expected, T actual, string msg)
        {
            if (!EqualityComparer<T>.Default.Equals(expected, actual)) throw new Exception("ASSERT " + msg + ": expected " + expected + " got " + actual);
        }

        static void T(string name, Action body)
        {
            try { body(); passed++; }
            catch (Exception ex) { failed++; failures.Add(name + " :: " + ex.Message); }
        }

        const int SimSeed = 1000;            // v0.6 と同じ（最初の試合は 1001）
        const int BaselineGamesPerPair = 400; // baseline_v06.csv は旧 4 種×4×400
        const int V08GamesPerPair = 100;      // baseline_v08.csv は 16×16×100（check_all を短くするため。判定用の 400 戦は --balance）
        static SimResult LastSim;             // v06 回帰（SimConfig.Legacy）
        static DeckSimResult LastDeckSim;     // v06 回帰（DeckSim.Run(旧 4 種, legacy)）
        static SimResult LastSim08;
        static DeckSimResult LastDeckSim08;

        /// <summary>
        /// 使い方: dotnet out/Tests.dll [旧 4 種の 1 組の試合数=400] [--csv v06 の出力先] [--csv08 v08 の出力先]
        ///   [--baseline 照合先（既定 ../baseline_v06.csv）] [--baseline08 照合先（既定 ../baseline_v08.csv）] [--v08-games 100] [--no-v08]
        ///   [--root プロジェクトのルート] [--balance 出力先ディレクトリ [1 組の試合数=400]]（14 種の総当たりの md・csv を書いて終わる）
        ///   [--decks id,id,…]（--balance のデッキを絞る） [--per-pair-seed]（--balance を組ごとの seed で回す。PROPOSAL_v0.7b §9）
        ///   [--catalog 出力先]（カードカタログの CSV を書いて終わる。docs/cards.csv の正本はこれで作る。単体テストより前に終わる）
        ///   --levels &lt;A&gt; &lt;B&gt; [組ごとの seed の数=1] [seed の始まり]（CPU の段階どうしの対戦。weak・normal・strong・current。MC-20261223-02）
        ///   --tutorial-match [試合数=400]（チュートリアルの初戦の代理測定。MC-20261223-07）
        /// v06 の CSV は sim → extreme → random（random は v0.8 のカードが入ると変わるので照合しない）。
        /// </summary>
        /// <summary>プロジェクトのルート（--root。既定は out/ の 2 つ上）。fixtures・docs のパスはここから作る。</summary>
        static string ProjectRoot;

        static int Main(string[] args)
        {
            // 比較元は上書きせず、random を含む全行を別ファイルに再生成する。
            if (args.Length == 2 && args[0] == "--generate-v06")
            {
                var sim = BalanceSim.Run(SimConfig.Legacy(BaselineGamesPerPair, SimSeed));
                var decks = DeckSim.Run(LegacyDecks.V06Definitions(), true);
                if (PrintSimulation(sim, "V06 ") != 0 || PrintDeckSimulation(decks, "V06 ") != 0) return 1;
                System.IO.File.WriteAllText(args[1], GamesCsv(sim, decks));
                return 0;
            }
            if (args.Length >= 1 && args[0] == "--levels") return RunLevels(args); // MC-20261223-02
            if (args.Length >= 1 && args[0] == "--tutorial-match") return RunTutorialMatch(args); // MC-20261223-07
            if (args.Length == 1 && args[0] == "--puzzles") return RunPuzzlesOnly(); // MC-20261231-02
            int simGames = 400, v08Games = V08GamesPerPair; string csvOut = null, csv08Out = null, baselinePath = null, baseline08Path = null, root = null, balanceDir = null; int balanceGames = 400; bool noV08 = false; string catalogOut = null;
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == "--csv" && i + 1 < args.Length) csvOut = args[++i];
                else if (args[i] == "--csv08" && i + 1 < args.Length) csv08Out = args[++i];
                else if (args[i] == "--baseline" && i + 1 < args.Length) baselinePath = args[++i];
                else if (args[i] == "--baseline08" && i + 1 < args.Length) baseline08Path = args[++i];
                else if (args[i] == "--v08-games" && i + 1 < args.Length) v08Games = int.Parse(args[++i]);
                else if (args[i] == "--no-v08") noV08 = true;
                else if (args[i] == "--decks" && i + 1 < args.Length) balanceDecks = args[++i].Split(',');
                else if (args[i] == "--root" && i + 1 < args.Length) root = args[++i];
                else if (args[i] == "--per-pair-seed") balancePerPair = true;
                else if (args[i] == "--catalog" && i + 1 < args.Length) catalogOut = args[++i];
                else if (args[i] == "--balance" && i + 1 < args.Length) { balanceDir = args[++i]; if (i + 1 < args.Length && int.TryParse(args[i + 1], out balanceGames)) i++; else balanceGames = 400; }
                else if (args[i].StartsWith("--", StringComparison.Ordinal)) Console.Error.WriteLine("警告: 知らない引数を無視します: " + args[i]);
                else if (!int.TryParse(args[i], out simGames)) { simGames = 400; Console.Error.WriteLine("警告: 知らない引数を無視します: " + args[i]); }
            }
            string dotnetDir = System.IO.Path.GetFullPath(System.IO.Path.Combine(AppContext.BaseDirectory, ".."));
            if (baselinePath == null) baselinePath = System.IO.Path.Combine(dotnetDir, "baseline_v06.csv");
            if (baseline08Path == null) baseline08Path = System.IO.Path.Combine(dotnetDir, "baseline_v08.csv");
            if (root == null) root = System.IO.Path.GetFullPath(System.IO.Path.Combine(dotnetDir, ".."));
            ProjectRoot = System.IO.Path.GetFullPath(root);
            if (catalogOut != null) return RunCatalog(ProjectRoot, catalogOut);
            if (balanceDir != null) return RunBalance(balanceDir, balanceGames);

            RunUnitTests();
            RunDeckTests();
            RunSimApiTests();
            RunValidationTests();
            RunV08Tests();
            RunV08bTests();
            RunV07bTests();
            RunUiChoiceTests(); // MC-20261215-02
            RunUiFollowupTests(); // MC-20261215-05
            RunMc07aTests(); // MC-20261215-07A
            RunMc11Tests();
            RunSoundTests();
            RunMc10Tests(); // MC-20261215-10
            RunMc1607Tests(); // MC-20261216-07
            RunMc1704Tests(); // MC-20261217-04
            RunMc1706Tests(); // MC-20261217-06
            RunMc1223Tests(); // MC-20261223-01
            RunMc2302Tests(); // MC-20261223-02
            RunMc2307Tests(); // MC-20261223-07
            RunMc2308Tests(); // MC-20261223-08
            RunMc2309Tests(); // MC-20261223-09
            RunMc2402Tests(); // MC-20261224-02
            RunMc3102Tests(); // MC-20261231-02
            RunProjectValidationOnFiles(root);
            Console.WriteLine("Unit tests: passed " + passed + ", failed " + failed);
            foreach (var f in failures) Console.WriteLine("  FAIL " + f);

            // ---- v06 回帰（凍結した旧 4 種。PROPOSAL_v0.8 §9.4）
            Console.WriteLine();
            Console.WriteLine("########## v06 回帰（凍結した旧 4 種、SimConfig.Legacy） ##########");
            LastSim = BalanceSim.Run(SimConfig.Legacy(simGames, SimSeed));
            int simFail = PrintSimulation(LastSim, "V06 ");
            LastDeckSim = DeckSim.Run(LegacyDecks.V06Definitions(), true);
            int deckSimFail = PrintDeckSimulation(LastDeckSim, "V06 ");
            int baseFail = CheckBaselineV06(simGames, baselinePath, csvOut);

            // ---- v08（今のプリセット全部）
            int sim8 = 0, deck8 = 0, base8 = 0, crit8 = 0;
            if (!noV08)
            {
                Console.WriteLine();
                Console.WriteLine("########## v08（プリセット " + DeckDefinitions.All.Count + " 種、SimConfig.Presets） ##########");
                LastSim08 = BalanceSim.Run(SimConfig.Presets(v08Games, SimSeed));
                sim8 = PrintSimulation(LastSim08, "");
                crit8 = PrintCriteria94(LastSim08, DeckDefinitions.All, true);
                LastDeckSim08 = DeckSim.Run();
                deck8 = PrintDeckSimulation(LastDeckSim08, "");
                base8 = CheckBaselineV08(v08Games, baseline08Path, csv08Out);
            }
            return (failed == 0 && simFail == 0 && deckSimFail == 0 && baseFail == 0 && sim8 == 0 && deck8 == 0 && base8 == 0 && crit8 == 0) ? 0 : 1;
        }

        /// <summary>試合ごとの CSV（sim → extreme → random の順）。</summary>
        static string GamesCsv(SimResult sim, DeckSimResult deck, bool includeRandom = true)
        {
            var sb = new System.Text.StringBuilder();
            sb.Append(SimReport.GamesCsvHeader).Append('\n');
            SimReport.AppendGames(sb, sim.Records);
            SimReport.AppendGames(sb, includeRandom ? deck.Records : deck.Records.Where(r => r.Kind != "random").ToList());
            return sb.ToString();
        }

        static string WithoutRandom(string csv)
        {
            var lines = csv.Replace("\r\n", "\n").Split('\n').Where(l => l.Length > 0 && !l.StartsWith("random,")).ToList();
            return string.Join("\n", lines) + "\n";
        }

        static string OnlyRandom(string csv)
        {
            var lines = csv.Replace("\r\n", "\n").Split('\n').Where(l => l.StartsWith("random,")).ToList();
            return string.Join("\n", lines) + "\n";
        }

        /// <summary>
        /// v06 回帰: sim と extreme の行が baseline_v06.csv と 1 行も違わないこと（PROPOSAL_v0.8 §9.4、round2_B ⑥）。
        /// random の行は v0.8 のカードが入るとカードの母集団が変わるので、一致するかを表示するだけにする。
        /// --csv には sim と extreme だけを書く（check_all はこれを baseline_v06.csv の random 以外と cmp する）。
        /// </summary>
        static int CheckBaselineV06(int simGames, string baselinePath, string csvOut)
        {
            string full = GamesCsv(LastSim, LastDeckSim);
            string csv = WithoutRandom(full);
            if (csvOut != null) System.IO.File.WriteAllText(csvOut, csv);
            Console.WriteLine();
            if (simGames != BaselineGamesPerPair) { Console.WriteLine("BASELINE V06 SKIP（1 組の試合数が " + BaselineGamesPerPair + " でないので照合しない）"); return 0; }
            if (!System.IO.File.Exists(baselinePath)) { Console.WriteLine("BASELINE V06 FAIL（" + baselinePath + " が無い）"); return 1; }
            string baseText = System.IO.File.ReadAllText(baselinePath);
            var diffs = SimReport.DiffGamesCsv(WithoutRandom(baseText), csv);
            int lines = csv.Split('\n').Length - 2;
            bool randomSame = SimReport.DiffGamesCsv(OnlyRandom(baseText), OnlyRandom(full)).Count == 0;
            Console.WriteLine("  （参考）random の行: " + (randomSame ? "baseline_v06 と一致" : "baseline_v06 と違う（v0.8 のカードで母集団が変わったため。照合の対象外）"));
            if (diffs.Count == 0) { Console.WriteLine("BASELINE V06 PASS（" + lines + " 試合、baseline_v06.csv の sim・extreme と全行一致）"); return 0; }
            foreach (var d in diffs.Take(10)) Console.WriteLine("  BASELINE V06 DIFF " + d);
            Console.WriteLine("BASELINE V06 FAIL");
            return 1;
        }

        /// <summary>v08: 16 種の総当たり（100 戦）と極端・ランダムデッキの CSV が baseline_v08.csv と 1 行も違わないこと。</summary>
        static int CheckBaselineV08(int games, string baselinePath, string csvOut)
        {
            string csv = GamesCsv(LastSim08, LastDeckSim08);
            if (csvOut != null) System.IO.File.WriteAllText(csvOut, csv);
            Console.WriteLine();
            if (games != V08GamesPerPair) { Console.WriteLine("BASELINE V08 SKIP（1 組の試合数が " + V08GamesPerPair + " でないので照合しない）"); return 0; }
            if (!System.IO.File.Exists(baselinePath)) { Console.WriteLine("BASELINE V08 FAIL（" + baselinePath + " が無い）"); return 1; }
            var diffs = SimReport.DiffGamesCsv(System.IO.File.ReadAllText(baselinePath), csv);
            int lines = csv.Split('\n').Length - 2;
            if (diffs.Count == 0) { Console.WriteLine("BASELINE V08 PASS（" + lines + " 試合、baseline_v08.csv と全行一致）"); return 0; }
            foreach (var d in diffs.Take(10)) Console.WriteLine("  BASELINE V08 DIFF " + d);
            Console.WriteLine("BASELINE V08 FAIL");
            return 1;
        }

        /// <summary>判定用の総当たり（既定 400 戦）。md と csv を dir に書き、勝率表を出す。</summary>
        static string[] balanceDecks;
        static bool balancePerPair;

        static int RunBalance(string dir, int games)
        {
            System.IO.Directory.CreateDirectory(dir);
            var cfg = SimConfig.Presets(games, SimSeed);
            if (balancePerPair) cfg.SeedMode = SeedMode.PerPair;
            if (balanceDecks != null) cfg.Decks = cfg.Decks.Where(d => balanceDecks.Contains(d.Id)).ToList();
            var r = BalanceSim.Run(cfg);
            PrintSimulation(r, "");
            int crit = PrintCriteria94(r, DeckDefinitions.All, balanceDecks == null);
            string stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
            System.IO.File.WriteAllText(System.IO.Path.Combine(dir, "balance_" + stamp + ".md"), SimReport.ToMarkdown(r));
            System.IO.File.WriteAllText(System.IO.Path.Combine(dir, "balance_" + stamp + ".csv"), SimReport.ToCsv(r));
            Console.WriteLine("BALANCE written: " + System.IO.Path.Combine(dir, "balance_" + stamp) + ".md/.csv  (" + r.Seconds.ToString("F0") + " s)");
            return r.Passed && crit == 0 ? 0 : 1;
        }

        // =====================================================================
        static void RunUnitTests()
        {
            T("交錯専用札の登録順・構築制限・ランダム生成", () =>
            {
                var ids = new GameConfig().FusionPoolIds;
                Check(ids.SequenceEqual(new[] { "fusion_steam_runner", "fusion_dune_sentinel", "fusion_twilight_watcher",
                    "fusion_ember_shadow_beast", "fusion_tide_rock_giant", "fusion_sun_wing" }), "絵のIDと順序");
                Check(CardDatabase.All.Skip(121).Take(6).Select(d => d.Id).SequenceEqual(ids), "登録順（121〜126番）");
                foreach (var id in ids)
                {
                    var d = CardDatabase.Get(id);
                    Check(d.IsFusionCard && d.RulesText.Contains("交錯専用") && d.Effects.Count > 0, id); // MC-20261223-09: 固有効果を持つ
                    Eq(AddBlock.FusionOnly, DeckRules.CanAdd(new List<string>(), id), id);
                    var deck = new List<string>(DeckDefinitions.All[0].Cards);
                    deck[0] = id;
                    Check(DeckRules.Check(deck).Issues.Any(i => i.IsError && i.Code == DeckIssueCode.FusionOnly), id);
                }
                var rng = new Random(42);
                for (int i = 0; i < 100; i++) Check(!DeckSim.RandomValidDeck(rng).Any(ids.Contains), "通常札のみ");
            });
            T("交錯の抽選・復元・選択ログ・プール復帰", () =>
            {
                var b = new B();
                b.S.FusionGauge = 6;
                b.S.RngState = GameState.InitialRngState(17);
                var g = b.E();
                var pool = g.State.Config.FusionPoolIds.ToArray();
                for (int i = 0; i < 6; i++)
                {
                    var copy = GameEngine.FromState(g.State.Clone());
                    var end = GameAction.EndTurn(g.State.Active);
                    Check(g.Apply(end).Ok && copy.Apply(end).Ok, "手番交代");
                    var p = g.State.Pending;
                    Eq(PendingChoiceKind.Draft, p.Kind, "交錯");
                    Eq(2, p.OfferedDefIds.Distinct().Count(), "重複なし");
                    Check(p.OfferedDefIds.SequenceEqual(copy.State.Pending.OfferedDefIds), "復元後の提示");
                    Eq(copy.State.RngState, g.State.RngState, "乱数");
                    var pick = g.GetLegalActions(p.Player)[i % 2];
                    var result = g.Apply(pick);
                    Check(result.Ok && result.Events.Any(e => e.Type == EventType.DraftChosen && e.DefId == pick.DraftDefId), "選択ログ");
                    Check(g.State.Players[p.Player].Hand.Any(c => c.Def.Id == pick.DraftDefId), "手札へ");
                    Check(pool.SequenceEqual(g.State.Config.FusionPoolIds), "選択・未選択とも次回候補");
                }
            });
            T("DATA-01 card db valid", () => { var e = CardDatabase.Validate(); Check(e.Count == 0, string.Join(",", e)); Eq(157, CardDatabase.All.Count, "card count incl token"); });
            T("DATA-02 decks valid", () => { var e = DeckDefinitions.Validate(); Check(e.Count == 0, string.Join(",", e)); Eq(21, DeckDefinitions.All.Count, "decks"); foreach (var d in DeckDefinitions.All) Eq(40, d.Cards.Count, d.Id); });
            T("DATA-03 rules text for all", () => { foreach (var c in CardDatabase.All) { var t = c.RulesText; Check(t != null, c.Id); foreach (char ch in t) Check(ch < 0xD800 || ch > 0xDFFF, "no emoji/surrogate " + c.Id); } });

            T("SET-01 start hands", () =>
            {
                var g = new GameEngine();
                var d = DeckDefinitions.All[0].Cards;
                g.StartGame(123, d, d, 0);
                Check(g.State.InMulligan, "マリガン開始");
                foreach (var player in g.State.Players) Eq(5, player.Hand.Count, "初期手札");
                for (int p = 0; p < 2; p++) Check(g.Apply(GameAction.Mulligan(p, Array.Empty<int>())).Ok, "交換なし");
                Check(!g.State.InMulligan, "マリガン終了");
                Eq(5, g.State.Players[0].Hand.Count, "先攻初回ドローなし");
                Eq(Rules.DeckSize - Rules.StartingHand, g.State.Players[0].Deck.Count, "deck"); Eq(Rules.DeckSize - Rules.StartingHand, g.State.Players[1].Deck.Count, "deck p1");
                Eq(0, g.State.Active, "active");
                g.Apply(GameAction.EndTurn(0));
                Eq(7, g.State.Players[1].Hand.Count, "後攻は第1ターンに2枚引く（先攻補償C1）");
                g.Apply(GameAction.EndTurn(1));
                Eq(Rules.StartingHand + 1, g.State.Players[0].Hand.Count, "first player draws 1 on turn 2");
            });
            T("SET-02 deterministic seed", () =>
            {
                var d = DeckDefinitions.All[1].Cards;
                var a = new GameEngine(); a.StartGame(77, d, d);
                var b = new GameEngine(); b.StartGame(77, d, d);
                Eq(a.State.FirstPlayer, b.State.FirstPlayer, "first");
                Check(a.State.Players[0].Hand.Select(c => c.Def.Id).SequenceEqual(b.State.Players[0].Hand.Select(c => c.Def.Id)), "same hand");
            });

            T("CHG-01 charge once per turn", () =>
            {
                var b = new B(); var h1 = b.Hand(0, "fire_imp"); var h2 = b.Hand(0, "squire"); var g = b.E();
                Check(g.Apply(GameAction.Charge(0, h1.Id)).Ok, "first charge");
                Eq(1, g.State.Players[0].Energy.Count, "energy");
                Check(!g.State.Players[0].Energy[0].Tapped, "untapped");
                var r = g.Apply(GameAction.Charge(0, h2.Id));
                Check(!r.Ok && r.Reason == FailReason.AlreadyCharged, "second charge refused");
            });
            T("CHG-02 charged energy usable same turn", () =>
            {
                var b = new B(); var h1 = b.Hand(0, "squire"); var imp = b.Hand(0, "fire_imp"); var g = b.E();
                g.Apply(GameAction.Charge(0, h1.Id));
                Eq(FailReason.NeedColor, g.CheckPlay(0, imp.Id), "light energy cannot pay fire");
                var b2 = new B(); var f = b2.Hand(0, "flame_bolt"); var imp2 = b2.Hand(0, "fire_imp"); var g2 = b2.E();
                g2.Apply(GameAction.Charge(0, f.Id));
                Check(g2.Apply(GameAction.Play(0, imp2.Id, Target.None)).Ok, "play with charged energy");
            });

            T("COST-01 not enough energy", () =>
            {
                var b = new B(); b.Energies(0, "fire_imp", 2); var c = b.Hand(0, "berserker"); var g = b.E();
                int sh; Eq(FailReason.NotEnoughEnergy, g.CheckPlay(0, c.Id, out sh), "reason"); Eq(1, sh, "shortage");
            });
            T("COST-02 neutral energy does not satisfy color", () =>
            {
                var b = new B(); b.Energies(0, "old_golem", 3); var c = b.Hand(0, "fire_imp"); var g = b.E();
                Eq(FailReason.NeedColor, g.CheckPlay(0, c.Id), "neutral can't pay fire");
                var n = b.Hand(0, "watchdog"); Eq(FailReason.None, g.CheckPlay(0, n.Id), "neutral card playable");
            });
            T("COST-08 payment algorithm", () =>
            {
                var b = new B();
                var n1 = b.Energy(0, "old_golem"); var f1 = b.Energy(0, "fire_imp"); var f2 = b.Energy(0, "fire_imp"); var w1 = b.Energy(0, "wave_sprite");
                var c = b.Hand(0, "flame_bolt"); var g = b.E();
                var pay = EnergyPayment.Choose(g.State.Players[0], c.Def, c.Id);
                Eq(2, pay.Count, "count");
                Check(pay.Contains(f1) && pay.Contains(n1), "fire(lowest id) + neutral tapped");
            });
            T("COST-09 keep color variety", () =>
            {
                var b = new B();
                var f1 = b.Energy(0, "fire_imp"); var f2 = b.Energy(0, "fire_imp"); var w1 = b.Energy(0, "wave_sprite"); var f3 = b.Energy(0, "fire_imp");
                var c = b.Hand(0, "berserker"); b.Hand(0, "tide_scholar"); var g = b.E();
                var pay = EnergyPayment.Choose(g.State.Players[0], c.Def, c.Id);
                Check(!pay.Contains(w1), "water kept for water card in hand");
                Check(g.Apply(GameAction.Play(0, c.Id, Target.None)).Ok, "play");
                Eq(1, g.State.Players[0].UntappedEnergyOf(CardColor.Water), "water untapped");
            });
            T("COST-10 6体目を出せる", () =>
            {
                var b = new B(); b.Energies(0, "fire_imp", 5); for (int i = 0; i < 5; i++) b.Unit(0, "squirrel"); var c = b.Hand(0, "fire_imp"); var r = b.Hand(0, "rally_call"); b.Energy(0, "squire"); var g = b.E();
                Eq(FailReason.None, g.CheckPlay(0, c.Id), "6体目");
                Eq(FailReason.None, g.CheckPlay(0, r.Id), "token spell still playable");
            });

            T("ATK-01 summoning sickness & haste", () =>
            {
                var b = new B(); b.Energies(0, "fire_imp", 3); var s = b.Hand(0, "powder_boy"); var h = b.Hand(0, "fire_imp"); var g = b.E();
                g.Apply(GameAction.Play(0, s.Id, Target.None)); g.Apply(GameAction.Play(0, h.Id, Target.None));
                Eq(FailReason.SummoningSick, g.CheckAttacker(0, s.Id), "sick");
                Eq(FailReason.None, g.CheckAttacker(0, h.Id), "haste");
            });
            T("ATK-02 guard restricts and works while tapped", () =>
            {
                var b = new B(); var a = b.Unit(0, "old_golem"); var gd = b.Unit(1, "squire", false, true); var o = b.Unit(1, "squirrel"); var g = b.E();
                Eq(FailReason.MustAttackGuard, g.CheckAttack(0, a.Id, Target.ToPlayer(1)), "player blocked");
                Eq(FailReason.MustAttackGuard, g.CheckAttack(0, a.Id, Target.ToUnit(o.Id, 1)), "non-guard blocked");
                Eq(FailReason.None, g.CheckAttack(0, a.Id, Target.ToUnit(gd.Id, 1)), "tapped guard attackable");
                Eq(1, g.GetAttackTargets(0, a.Id).Count, "only guard listed");
            });
            T("ATK-03 combat simultaneous & tapped defender counterattacks", () =>
            {
                var b = new B(); var a = b.Unit(0, "old_golem"); var d = b.Unit(1, "berserker", false, true); var g = b.E();
                g.Apply(GameAction.Attack(0, a.Id, Target.ToUnit(d.Id, 1)));
                Eq(0, g.State.Players[1].Battle.Count, "defender died");
                Eq(a.Id, g.State.Players[0].Battle.Single().Id, "攻撃側が生存");
                Eq(1, a.Health, "反撃で4から3減る");
            });
            T("ATK-04 attack player & tap", () =>
            {
                var b = new B(); var a = b.Unit(0, "old_golem"); var g = b.E();
                g.Apply(GameAction.Attack(0, a.Id, Target.ToPlayer(1)));
                Eq(17, g.State.Players[1].Life, "life");
                Eq(FailReason.AlreadyAttacked, g.CheckAttacker(0, a.Id), "tapped");
            });
            T("KW-01 吸収で20超", () =>
            {
                var b = new B(); var a = b.Unit(0, "white_knight"); b.S.Players[0].Life = 18; var g = b.E();
                var r = g.Apply(GameAction.Attack(0, a.Id, Target.ToPlayer(1)));
                Eq(21, g.State.Players[0].Life, "18+3");
                var heal = r.Events.First(e => e.Type == EventType.PlayerHealed); Eq(3, heal.Amount, "actual healed");
            });
            T("KW-02 pierce excess", () =>
            {
                var b = new B(); var a = b.Unit(0, "mercenary"); var d = b.Unit(1, "squirrel"); var g = b.E();
                g.Apply(GameAction.Attack(0, a.Id, Target.ToUnit(d.Id, 1)));
                Eq(17, g.State.Players[1].Life, "4-1=3 pierce");
            });
            T("KW-03 defender lifesteal", () =>
            {
                var b = new B(); var a = b.Unit(0, "old_golem"); var d = b.Unit(1, "white_knight"); b.S.Players[1].Life = 10; var g = b.E();
                g.Apply(GameAction.Attack(0, a.Id, Target.ToUnit(d.Id, 1)));
                Eq(13, g.State.Players[1].Life, "defender heals 3");
            });

            T("EFF-01 targeted spell needs target", () =>
            {
                var b = new B(); b.Energies(0, "squire", 4); var j = b.Hand(0, "judgment_light"); b.Unit(1, "lava_giant"); var g = b.E();
                Eq(FailReason.NoValidTarget, g.CheckPlay(0, j.Id), "atk 6 not valid for <=4");
                var small = b.Unit(1, "squirrel");
                Eq(FailReason.None, g.CheckPlay(0, j.Id), "now valid");
                Eq(1, g.GetValidTargets(0, j.Id).Count, "only small");
                Check(g.Apply(GameAction.Play(0, j.Id, Target.ToUnit(small.Id, 1))).Ok, "destroy");
                Eq(1, g.State.Players[1].Battle.Count, "one left");
            });
            T("EFF-02 enter effect fizzles without target", () =>
            {
                var b = new B(); b.Energies(0, "fire_imp", 3); var c = b.Hand(0, "flamethrower"); var g = b.E();
                Eq(FailReason.None, g.CheckPlay(0, c.Id), "unit playable without targets");
                var r = g.Apply(GameAction.Play(0, c.Id, Target.None));
                Check(r.Ok, "ok"); Check(r.Events.Any(e => e.Type == EventType.EffectFizzled), "fizzled");
            });
            T("EFF-03 AnyOtherUnit excludes self", () =>
            {
                var b = new B(); b.Energies(0, "wave_sprite", 4); var c = b.Hand(0, "torrent_swordsman"); var g = b.E();
                Eq(0, g.GetValidTargets(0, c.Id).Count, "no other units");
                var e = b.Unit(1, "squirrel");
                Eq(1, g.GetValidTargets(0, c.Id).Count, "enemy only");
                g.Apply(GameAction.Play(0, c.Id, Target.ToUnit(e.Id, 1)));
                Eq(0, g.State.Players[1].Battle.Count, "bounced");
                Check(g.State.Players[1].Hand.Any(x => x.Id == e.Id), "in hand");
            });
            T("EFF-04 bounce token vanishes, 11枚目も手札へ", () =>
            {
                var b = new B(); b.Energies(0, "wave_sprite", 4); var w = b.Hand(0, "whirlpool"); var w2 = b.Hand(0, "whirlpool");
                var tok = b.Unit(1, "soldier"); var big = b.Unit(1, "lava_giant");
                for (int i = 0; i < 10; i++) b.Hand(1, "squirrel");
                var g = b.E();
                g.Apply(GameAction.Play(0, w.Id, Target.ToUnit(tok.Id, 1)));
                Check(g.State.Find(tok.Id) == null, "token gone");
                g.Apply(GameAction.Play(0, w2.Id, Target.ToUnit(big.Id, 1)));
                Check(g.State.Players[1].Hand.Any(x => x.Id == big.Id), "11枚目も手札へ");
            });
            T("EFF-05 effect draw on empty deck loses", () =>
            {
                var b = new B(); b.Energies(0, "wave_sprite", 3); var k = b.Hand(0, "knowledge_spring"); b.S.Players[0].Deck.Clear(); b.Deck(0, "squirrel"); var g = b.E();
                g.Apply(GameAction.Play(0, k.Id, Target.None));
                Check(g.State.IsOver && g.State.Winner == 1, "引けない側の敗北");
                Eq(GameOverReason.DeckOut, g.State.OverReason, "山札切れ");
                Eq(0, g.State.Players[0].Deck.Count, "deck empty");
            });
            T("EFF-06 deck out at draw phase loses", () =>
            {
                var b = new B(); b.S.Players[1].Deck.Clear(); var g = b.E();
                g.Apply(GameAction.EndTurn(0));
                Check(g.State.IsOver, "over"); Eq(0, g.State.Winner, "p0 wins"); Eq(GameOverReason.DeckOut, g.State.OverReason, "reason");
            });
            T("EFF-07 20を超える回復とドロー", () =>
            {
                var b = new B(); b.Energies(0, "squire", 2); var h = b.Hand(0, "healing_prayer"); b.S.Players[0].Life = 19; var g = b.E();
                g.Apply(GameAction.Play(0, h.Id, Target.None));
                Eq(23, g.State.Players[0].Life, "19+4"); Eq(1, g.State.Players[0].Hand.Count, "drew 1");
            });
            T("EFF-08 boost puts tapped energy", () =>
            {
                var b = new B(); b.Energies(0, "squirrel", 2); var h = b.Hand(0, "harvest_prayer"); var g = b.E();
                g.Apply(GameAction.Play(0, h.Id, Target.None));
                Eq(3, g.State.Players[0].Energy.Count, "3 energy"); Eq(0, g.State.Players[0].UntappedEnergy, "all tapped");
            });
            T("EFF-09 3体すべて召喚", () =>
            {
                var b = new B(); b.Energies(0, "squire", 4); for (int i = 0; i < 3; i++) b.Unit(0, "squirrel"); var r = b.Hand(0, "rally_call"); var g = b.E();
                g.Apply(GameAction.Play(0, r.Id, Target.None));
                Eq(6, g.State.Players[0].Battle.Count, "3+3");
            });
            T("EFF-10 temporary buff and kills check uses current atk", () =>
            {
                var b = new B(); b.Energies(0, "squirrel", 2); var gg = b.Hand(0, "giant_growth"); var u = b.Unit(0, "squirrel"); var g = b.E();
                var attack = GameAction.Attack(0, u.Id, Target.ToPlayer(1));
                Check(g.Apply(attack).Ok && u.Tapped, "通常攻撃");
                Check(g.Apply(GameAction.Play(0, gg.Id, Target.ToUnit(u.Id, 0))).Ok, "強化");
                Check(u.ExtraActionUsed && g.Apply(attack).Ok, "追加攻撃");
                Check(!g.Apply(attack).Ok, "3回目は不可");
                Eq(5, u.Atk, "atk"); Eq(1, u.Health, "HP不変");
                Check(g.Apply(GameAction.EndTurn(0)).Ok, "終了");
                Eq(2, u.Atk, "ターン終了で解除");
                var b2 = new B(1); b2.Energies(1, "squire", 4); var j = b2.Hand(1, "judgment_light"); var u2 = b2.Unit(0, "squirrel"); u2.AtkBuff = 3; var g2 = b2.E();
                Eq(FailReason.None, g2.CheckPlay(1, j.Id), "攻撃力5は対象");
                u2.AtkBuff = 4;
                Eq(FailReason.NoValidTarget, g2.CheckPlay(1, j.Id), "攻撃力6は対象外");
            });

            T("END-01 同時誘発の順序選択", () =>
            {
                var b = new B(); b.Energies(0, "wave_sprite", 5); var m = b.Hand(0, "maelstrom");
                b.Unit(0, "powder_boy"); b.Unit(1, "powder_boy");
                b.S.Players[0].Life = 2; b.S.Players[1].Life = 2; var g = b.E();
                g.Apply(GameAction.Play(0, m.Id, Target.None));
                Eq(PendingChoiceKind.TriggerOrder, g.State.Pending.Kind, "順序選択");
                Eq(0, g.State.Pending.Player, "手番側が選ぶ");
                int index = g.State.TriggerQueue.FindIndex(t => t.Owner == 1);
                Check(g.Apply(g.GetLegalActions(0).Single(a => a.Type == ActionType.ChooseTrigger && a.TriggerIndex == index)).Ok, "相手側を先に解決");
                Check(g.State.IsOver, "over"); Eq(1, g.State.Winner, "選択した誘発で決着");
            });
            T("END-02 life check before destroy trigger", () =>
            {
                var b = new B(); var a = b.Unit(0, "lava_giant"); var ang = b.Unit(1, "guardian_angel"); b.S.Players[1].Life = 1; var g = b.E();
                g.Apply(GameAction.Attack(0, a.Id, Target.ToUnit(ang.Id, 1)));
                Check(g.State.IsOver, "pierce 1 kills"); Eq(0, g.State.Winner, "angel heal not applied");
            });
            T("END-03 draw via mutual lethal", () =>
            {
                var b = new B(); var a = b.Unit(0, "white_knight"); b.S.Players[0].Life = 1; b.S.Players[1].Life = 3;
                var g = b.E();
                // 炎上で両者 0 にはできないので、直接状態を作る: 全ユニットダメージで両プレイヤーの破壊時
                var b2 = new B(); b2.Energies(0, "wave_sprite", 5); var m = b2.Hand(0, "maelstrom");
                b2.S.Players[0].Life = 0; // 異常状態からでも StateCheck は引き分け
                b2.S.Players[1].Life = 0;
                var g2 = b2.E(); g2.Apply(GameAction.Play(0, m.Id, Target.None));
                Check(g2.State.IsOver && g2.State.Winner == -1 && g2.State.OverReason == GameOverReason.Draw, "draw");
            });
            T("END-04 concede any time", () =>
            {
                var b = new B(); var g = b.E();
                Check(g.Apply(GameAction.Concede(1)).Ok, "ok"); Eq(0, g.State.Winner, "winner");
            });
            T("END-05 turn limit draw", () =>
            {
                var b = new B(); b.S.TurnNumber = Rules.TurnLimit; var g = b.E();
                g.Apply(GameAction.EndTurn(0));
                Check(g.State.IsOver && g.State.OverReason == GameOverReason.TurnLimit, "turn limit");
            });
            T("END-06 no events after game over", () =>
            {
                var b = new B(); var a = b.Unit(0, "old_golem"); b.S.Players[1].Life = 3; var g = b.E();
                var r = g.Apply(GameAction.Attack(0, a.Id, Target.ToPlayer(1)));
                Eq(EventType.GameOver, r.Events.Last().Type, "last event GameOver");
                Check(!g.Apply(GameAction.EndTurn(0)).Ok, "rejected after over");
            });
            T("LIM-01 action limit", () =>
            {
                var b = new B(); b.S.ActionsThisTurn = Rules.ActionLimitPerTurn; var c = b.Hand(0, "squirrel"); var g = b.E();
                Eq(FailReason.ActionLimit, g.CheckCharge(0, c.Id), "limit");
                Eq(1, g.GetLegalActions(0).Count, "only end turn");
            });

            T("ISM-01 hand -> menu -> target -> submit", () =>
            {
                var b = new B(); b.Energies(0, "fire_imp", 2); var f = b.Hand(0, "flame_bolt"); var e = b.Unit(1, "squirrel"); var g = b.E();
                var m = new InteractionStateMachine(g, 0);
                Eq(UiState.Idle, m.State, "idle");
                m.ClickHandCard(f.Id); Eq(UiState.CardMenu, m.State, "menu");
                Check(m.UseBlockReason() == null, "usable");
                Check(m.ChooseUse() == null, "needs target"); Eq(UiState.Targeting, m.State, "targeting");
                Eq(2, m.Highlights.Count, "unit + player");
                var a = m.ClickPlayer(1); Check(a.HasValue && a.Value.Type == ActionType.Play, "submitted"); Eq(UiState.Busy, m.State, "busy");
                g.Apply(a.Value); m.Sync(); Eq(UiState.Idle, m.State, "back idle");
            });
            T("ISM-02 cancel keeps cost unpaid", () =>
            {
                var b = new B(); b.Energies(0, "fire_imp", 2); var f = b.Hand(0, "flame_bolt"); b.Unit(1, "squirrel"); var g = b.E();
                var m = new InteractionStateMachine(g, 0);
                m.ClickHandCard(f.Id); m.ChooseUse(); m.Cancel();
                Eq(UiState.Idle, m.State, "idle"); Eq(2, g.State.Players[0].UntappedEnergy, "unpaid");
            });
            T("ISM-03 attack select & guard toast", () =>
            {
                var b = new B(); var a = b.Unit(0, "old_golem"); b.Unit(1, "squire"); var o = b.Unit(1, "squirrel"); var g = b.E();
                var m = new InteractionStateMachine(g, 0);
                m.ClickUnit(a.Id, 0); Eq(UiState.AttackSelect, m.State, "attack select");
                var r = m.ClickUnit(o.Id, 1); Check(!r.HasValue, "blocked"); Check(m.Toast != null && m.Toast.Contains("攻撃誘引"), "guard toast");
                m.ClickUnit(a.Id, 0); Eq(UiState.Idle, m.State, "reclick cancels");
            });
            T("ISM-04 CPU turn locks input", () =>
            {
                var b = new B(1); var c = b.Hand(0, "squirrel"); var g = b.E();
                var m = new InteractionStateMachine(g, 0);
                Eq(UiState.CpuTurn, m.State, "cpu turn"); m.ClickHandCard(c.Id); Eq(UiState.CpuTurn, m.State, "still locked");
                Check(!m.EndTurnPressed().HasValue, "no end turn");
            });
            T("ISM-05 optional enter target skip", () =>
            {
                var b = new B(); b.Energies(0, "fire_imp", 3); var c = b.Hand(0, "flamethrower"); b.Unit(1, "squirrel"); var g = b.E();
                var m = new InteractionStateMachine(g, 0);
                m.ClickHandCard(c.Id); m.ChooseUse(); Eq(UiState.Targeting, m.State, "targeting"); Check(m.TargetOptional, "optional");
                var a = m.SkipTarget(); Check(a.HasValue && a.Value.Target.IsNone, "skip");
                Check(g.Apply(a.Value).Ok, "applied");
            });
            T("ISM-06 sick unit toast", () =>
            {
                var b = new B(); var u = b.Unit(0, "squirrel", true); var g = b.E();
                var m = new InteractionStateMachine(g, 0);
                m.ClickUnit(u.Id, 0); Eq(UiState.Idle, m.State, "idle"); Check(m.Toast.Contains("召喚酔い"), "toast");
            });


            T("FUZZ-01 rejected actions do not change state", () =>
            {
                var rnd = new Random(5);
                var decks = DeckDefinitions.All;
                for (int gi = 0; gi < 40; gi++)
                {
                    var g = new GameEngine(); g.StartGame(900 + gi, decks[gi % 4].Cards, decks[(gi + 1) % 4].Cards);
                    var ai = new[] { new CpuPlayer(0), new CpuPlayer(1) };
                    int steps = 0;
                    while (!g.State.IsOver && steps++ < 3000)
                    {
                        // ランダムな（多くは不正な）行動を投げる
                        for (int k = 0; k < 5; k++)
                        {
                            var all = new List<int>();
                            foreach (var pl in g.State.Players) { foreach (var c in pl.Hand) all.Add(c.Id); foreach (var c in pl.Battle) all.Add(c.Id); foreach (var c in pl.Energy) all.Add(c.Id); }
                            int pid = rnd.Next(2);
                            int cid = all.Count > 0 ? all[rnd.Next(all.Count)] : 0;
                            Target t = rnd.Next(3) == 0 ? Target.None : rnd.Next(2) == 0 ? Target.ToPlayer(rnd.Next(2)) : Target.ToUnit(all.Count > 0 ? all[rnd.Next(all.Count)] : 0, rnd.Next(2));
                            var type = (ActionType)rnd.Next(3);
                            var act = new GameAction { Type = type, Player = pid, CardId = cid, Target = t };
                            string before = Fingerprint(g.State);
                            var r = g.Apply(act);
                            if (!r.Ok) { Eq(before, Fingerprint(g.State), "state changed by rejected " + act); Eq(0, r.Events.Count, "events on reject"); }
                            if (g.State.IsOver) break;
                        }
                        if (g.State.IsOver) break;
                        var s = g.State;
                        int actor = s.Active;
                        if (s.InMulligan) actor = s.Players[0].MulliganDone ? 1 : 0;
                        else if (s.Pending.Kind != PendingChoiceKind.None) actor = s.Pending.Player;
                        var a2 = ai[actor].Decide(g);
                        Check(g.Apply(a2).Ok, "ai action ok");
                    }
                }
            });
            T("EFF-11 通常ドローで11枚", () =>
            {
                var b = new B(1); for (int i = 0; i < 10; i++) b.Hand(0, "squirrel"); var g = b.E();
                int grave = g.State.Players[0].Graveyard.Count;
                var r = g.Apply(GameAction.EndTurn(1));
                Eq(11, g.State.Players[0].Hand.Count, "10+1");
                Eq(grave, g.State.Players[0].Graveyard.Count, "墓地不変");
                Check(!r.Events.Any(e => e.Type == EventType.HandOverflow), "event");
            });
            T("KW-04 lifesteal heal resolves after simultaneous damage", () =>
            {
                var b = new B(); var a = b.Unit(0, "white_knight"); var d = b.Unit(1, "berserker"); b.S.Players[0].Life = 10; var g = b.E();
                var r = g.Apply(GameAction.Attack(0, a.Id, Target.ToUnit(d.Id, 1)));
                int iDmg = r.Events.FindLastIndex(e => e.Type == EventType.UnitDamaged);
                int iHeal = r.Events.FindIndex(e => e.Type == EventType.PlayerHealed);
                Check(iHeal > iDmg, "heal after damage"); Eq(13, g.State.Players[0].Life, "healed by atk 3");
            });
            T("V3-01 extra charge allows second charge, capped at 2, resets", () =>
            {
                var b = new B(); b.Energies(0, "wave_sprite", 2); var t1 = b.Hand(0, "tidal_cycle"); var t2 = b.Hand(0, "mana_crystal");
                var h1 = b.Hand(0, "squirrel"); var h2 = b.Hand(0, "squirrel"); var h3 = b.Hand(0, "squirrel"); var g = b.E();
                Check(g.Apply(GameAction.Charge(0, h1.Id)).Ok, "1st");
                Eq(FailReason.AlreadyCharged, g.CheckCharge(0, h2.Id), "blocked");
                Check(g.Apply(GameAction.Play(0, t1.Id, Target.None)).Ok, "tidal");
                Eq(2, g.State.Players[0].ChargeAllowance, "allowance 2");
                Check(g.Apply(GameAction.Charge(0, h2.Id)).Ok, "2nd charge");
                Check(g.Apply(GameAction.Play(0, t2.Id, Target.None)).Ok, "crystal playable at cap");
                Eq(2, g.State.Players[0].ChargeAllowance, "capped");
                Eq(FailReason.AlreadyCharged, g.CheckCharge(0, h3.Id), "3rd blocked");
                g.Apply(GameAction.EndTurn(0)); g.Apply(GameAction.EndTurn(1));
                Eq(1, g.State.Players[0].ChargeAllowance, "reset allowance"); Eq(0, g.State.Players[0].ChargesUsed, "reset used");
            });
            T("V3-02 untap energy incl. own payment, demand priority", () =>
            {
                var b = new B(); var f1 = b.Energy(0, "fire_imp"); var w1 = b.Energy(0, "wave_sprite", true); var n1 = b.Energy(0, "old_golem", true);
                var fur = b.Hand(0, "furnace"); b.Hand(0, "tide_scholar"); var g = b.E();
                var r = g.Apply(GameAction.Play(0, fur.Id, Target.None)); Check(r.Ok, "furnace");
                Check(!w1.Tapped, "water untapped (demand, 0 untapped)");
                Check(!f1.Tapped, "own payment untapped");
                Check(n1.Tapped, "neutral stays tapped");
                Eq(2, r.Events.Count(e => e.Type == EventType.EnergyUntapped), "2 untap events");
            });
            T("V3-03 untap with nothing else tapped still playable", () =>
            {
                var b = new B(); b.Energy(0, "fire_imp"); var fur = b.Hand(0, "furnace"); var g = b.E();
                Check(g.Apply(GameAction.Play(0, fur.Id, Target.None)).Ok, "ok");
                Eq(1, g.State.Players[0].UntappedEnergy, "payment returned only");
            });
            T("V3-05 card texts for new effects", () =>
            {
                Check(CardDatabase.Get("tidal_cycle").RulesText.Contains("もう1回チャージできる"), "extra text");
                Check(CardDatabase.Get("deep_sage").RulesText.StartsWith("登場時：1枚ドロー。このターン"), "merged: " + CardDatabase.Get("deep_sage").RulesText);
                Check(CardDatabase.Get("furnace").RulesText.Contains("2枚アンタップする"), "untap text");
            });
            T("V3-06 ISM second charge reason", () =>
            {
                var b = new B(); var h1 = b.Hand(0, "squirrel"); var h2 = b.Hand(0, "squirrel"); var g = b.E();
                g.Apply(GameAction.Charge(0, h1.Id));
                var m = new InteractionStateMachine(g, 0); m.ClickHandCard(h2.Id);
                Check(m.ChargeBlockReason() != null && m.ChargeBlockReason().Contains("使い切った"), "reason");
            });
            T("V3-07 AI uses furnace only when it enables a play", () =>
            {
                var b = new B(); b.Energy(0, "fire_imp"); b.Energy(0, "fire_imp", true); var fur = b.Hand(0, "furnace"); b.Hand(0, "elder_oak");
                b.S.Players[0].ChargedThisTurn = true; var g = b.E();
                var a = new CpuPlayer(0).Decide(g); Check(!(a.Type == ActionType.Play && a.CardId == fur.Id), "no pointless furnace");
                var b2 = new B(); b2.Energy(0, "fire_imp"); b2.Energy(0, "fire_imp", true); var fur2 = b2.Hand(0, "furnace"); b2.Hand(0, "powder_boy");
                b2.S.Players[0].ChargedThisTurn = true; var g2 = b2.E();
                var a2 = new CpuPlayer(0).Decide(g2); Eq(fur2.Id, a2.CardId, "furnace enables powder boy");
            });
            T("AI-01 takes lethal", () =>
            {
                var b = new B(); var a = b.Unit(0, "old_golem"); b.Unit(0, "squirrel"); b.S.Players[1].Life = 3; b.Hand(0, "elder_oak"); b.S.Players[0].ChargedThisTurn = true; var g = b.E();
                var act = new CpuPlayer(0).Decide(g);
                Eq(ActionType.Attack, act.Type, "attack"); Eq(TargetKind.Player, act.Target.Kind, "face");
            });
            T("AI-02 does not peek opponent hand", () =>
            {
                var b = new B(); b.Energies(0, "fire_imp", 3); b.Hand(0, "berserker"); b.Hand(0, "flame_bolt"); b.Unit(1, "squirrel");
                b.Hand(1, "squirrel"); var g = b.E();
                var a1 = new CpuPlayer(0).Decide(g);
                var b2 = new B(); b2.Energies(0, "fire_imp", 3); b2.Hand(0, "berserker"); b2.Hand(0, "flame_bolt"); b2.Unit(1, "squirrel");
                b2.Hand(1, "volcanos"); var g2 = b2.E();
                var a2 = new CpuPlayer(0).Decide(g2);
                Eq(a1.ToString(), a2.ToString(), "same decision");
            });
            T("AI-03 charges when nothing to do", () =>
            {
                var b = new B(); b.Hand(0, "elder_oak"); b.Hand(0, "squirrel"); var g = b.E();
                var a = new CpuPlayer(0).Decide(g); Eq(ActionType.Charge, a.Type, "charge");
            });
        }

        // =====================================================================
        // シミュレーション本体は MiraesChronicle.Sim（BalanceSim）。ここは v0.6 と同じ書式で出力するだけ。
        static int PrintSimulation(SimResult r, string tag)
        {
            var decks = r.Config.Decks;
            int n = decks.Count;
            foreach (var m in r.ExceptionMessages) Console.WriteLine("  " + tag + "SIM EXCEPTION " + m);
            Console.WriteLine();
            Console.WriteLine("===== 40-card decks =====");
            Console.WriteLine("Simulation: " + r.Games + " games in " + (long)(r.Seconds * 1000) + " ms");
            Console.WriteLine("  exceptions=" + r.Exceptions + " turnLimit=" + r.TurnLimitHits + " actionLimitHits=" + r.ActionLimitHits + " draws=" + r.Draws + " deckOuts=" + r.DeckOuts + " over60turns=" + r.Over60Turns);
            Console.WriteLine("  avg total turns=" + r.AvgTurns.ToString("F1") + "  first-player winrate=" + (r.Decided > 0 ? 100.0 * r.FirstPlayerWins / r.Decided : 0).ToString("F1") + "%");
            Console.WriteLine("  empty hand at own turn 6: " + (r.T6Samples > 0 ? 100.0 * r.EmptyHandT6 / r.T6Samples : 0).ToString("F1") + "%");
            Console.WriteLine("  Winrate of row deck (P0) vs column deck (P1):");
            Console.Write("  " + "".PadRight(14));
            for (int j = 0; j < n; j++) Console.Write(decks[j].Id.PadLeft(14));
            Console.WriteLine();
            for (int i = 0; i < n; i++)
            {
                Console.Write("  " + decks[i].Id.PadRight(14));
                for (int j = 0; j < n; j++) { var p = r.Pair(decks[i].Id, decks[j].Id); Console.Write(((p.Games > 0 ? 100.0 * p.AWins / p.Games : 0).ToString("F0") + "%").PadLeft(14)); }
                Console.WriteLine();
            }
            // デッキ総合（ミラー除く、両サイド）
            foreach (var d in r.Decks)
                Console.WriteLine("  " + d.Id.PadRight(14) + " overall " + (d.Games > 0 ? 100.0 * d.Wins / d.Games : 0).ToString("F1") + "%  first " + (100.0 * d.FirstWinRate).ToString("F1") + "%  avgTurns " + d.AvgTurns.ToString("F1") + "  " + d.Verdict);
            Console.Write("  usage played/charged:");
            foreach (var id in new[] { "ember_scout", "furnace", "tidal_cycle", "deep_sage", "earth_pulse", "root_keeper", "harvest_spirit", "guiding_light", "pilgrim_priest", "mana_crystal", "archive_keeper", "energy_golem", "harvest_prayer" })
            { CardStat c; r.Cards.TryGetValue(id, out c); Console.Write(" " + id + "=" + (c != null ? c.Played : 0) + "/" + (c != null ? c.Charged : 0)); }
            Console.WriteLine();
            Console.WriteLine("  deckout rate=" + (r.Games > 0 ? 100.0 * r.DeckOuts / r.Games : 0).ToString("F1") + "%");
            int fail = r.Exceptions + r.TurnLimitHits + r.ActionLimitHits;
            Console.WriteLine(fail == 0 ? tag + "SIM PASS" : tag + "SIM FAIL");
            return fail;
        }

        static string Fingerprint(GameState s) { return SimGame.Fingerprint(s); }

        // =====================================================================
        // v0.6 デッキ編集（DeckRules / UserDeckCodec / DeckSpec）— PROPOSAL_v0.6 §9.5
        // =====================================================================
        static readonly string IdeoSp = ((char)0x3000).ToString();
        static readonly string Bom = ((char)0xFEFF).ToString();
        static readonly string Emoji = char.ConvertFromUtf32(0x1F600); // サロゲートペア（2 char）

        /// <summary>(枚数, ID) の組からデッキを作る。</summary>
        static List<string> L(params object[] pairs)
        {
            var l = new List<string>();
            for (int i = 0; i < pairs.Length; i += 2) for (int k = 0; k < (int)pairs[i]; k++) l.Add((string)pairs[i + 1]);
            return l;
        }

        /// <summary>指定の属性ごとの枚数で、トークン以外を 3 枚ずつ（定義順）詰めたデッキ。</summary>
        static List<string> ByColor(int fire, int water, int nature, int light, int neutral)
        {
            var want = new[] { fire, water, nature, light, neutral };
            var l = new List<string>();
            for (int c = 0; c < 5; c++)
            {
                int left = want[c];
                foreach (var d in CardDatabase.All)
                {
                    if (left == 0) break;
                    if (d.IsToken || (int)d.Color != c) continue;
                    int k = Math.Min(Rules.MaxCopies, left);
                    for (int i = 0; i < k; i++) l.Add(d.Id);
                    left -= k;
                }
                if (left != 0) throw new Exception("ByColor: not enough cards of color " + c);
            }
            return l;
        }

        static int CountCode(DeckCheck c, DeckIssueCode code) { return c.Issues.Count(i => i.Code == code); }
        static DeckIssueItem One(DeckCheck c, DeckIssueCode code) { var l = c.Issues.Where(i => i.Code == code).ToList(); Eq(1, l.Count, "one " + code); return l[0]; }
        static List<string> P(int i) { return new List<string>(DeckDefinitions.All[i].Cards); }

        static string SampleFile()
        {
            return "ECD-DECKS\t1\n"
                 + "deck\tid1\tテスト\t1700000000000\n"
                 + "card\tfire_imp\t3\n"
                 + "card\tsquirrel\t2\n"
                 + "end\n";
        }

        static List<UserDeck> SampleDecks()
        {
            return new List<UserDeck>
            {
                new UserDeck { Id = "a1", Name = "灼熱の猛進（コピー）", Cards = new List<string>(DeckDefinitions.All[0].Cards), UpdatedMs = 1700000000123 },
                new UserDeck { Id = "b2", Name = "空 デッキ", Cards = new List<string>(), UpdatedMs = 0 },
                new UserDeck { Id = "c3", Name = "Mixed " + Emoji + "名", Cards = L(1, "volcanos", 3, "fire_imp", 1, "soldier", 4, "squirrel"), UpdatedMs = 42 },
                new UserDeck { Id = "d4", Name = "深緑", Cards = new List<string>(DeckDefinitions.All[3].Cards), UpdatedMs = long.MaxValue },
            };
        }

        static void SameDecks(IList<UserDeck> a, IList<UserDeck> b, bool sortA)
        {
            Eq(a.Count, b.Count, "deck count");
            for (int i = 0; i < a.Count; i++)
            {
                Eq(a[i].Id, b[i].Id, "id " + i); Eq(a[i].Name, b[i].Name, "name " + i); Eq(a[i].UpdatedMs, b[i].UpdatedMs, "ms " + i);
                var ca = new List<string>(a[i].Cards); if (sortA) ca.Sort(DeckRules.CanonicalOrder);
                Check(ca.SequenceEqual(b[i].Cards), "cards " + i + ": " + string.Join(",", b[i].Cards));
            }
        }

        static void RunDeckTests()
        {
            // ---------------- DeckRules
            T("DR-00 CardColor order", () =>
            {
                Eq(0, (int)CardColor.Fire, "fire"); Eq(1, (int)CardColor.Water, "water"); Eq(2, (int)CardColor.Nature, "nature");
                Eq(3, (int)CardColor.Light, "light"); Eq(4, (int)CardColor.Neutral, "neutral");
                Eq(5, (int)CardColor.Earth, "earth"); Eq(6, (int)CardColor.Dark, "dark"); // v0.8 末尾に追加
                Eq(30, Rules.DeckWarnMinCards, "c1"); Eq(6, Rules.ManyColorsMinPerColor, "c2"); Eq(5, Rules.LowColorMax, "c3");
                Eq(16, Rules.NeutralHeavyMin, "c4"); Eq(30, Rules.MaxUserDecks, "c5"); Eq(16, Rules.DeckNameMax, "c6");
            });
            T("DR-01 size 0/39/40/41/60/61", () =>
            {
                var c0 = DeckRules.Check(new List<string>());
                Check(!c0.IsValid, "0 invalid"); Eq(0, c0.Count, "count"); Eq(0, One(c0, DeckIssueCode.WrongSize).Value, "value"); Eq(0, c0.WarningCount, "no warn"); Eq(0.0, c0.AvgCost, "avg");
                Check(!DeckRules.Check(null).IsValid, "null invalid");
                var d39 = P(0); d39.RemoveAt(0);
                var c39 = DeckRules.Check(d39);
                Check(!c39.IsValid, "39 invalid"); Eq(1, c39.ErrorCount, "only size"); var w = One(c39, DeckIssueCode.WrongSize);
                Check(w.IsError && w.Text.StartsWith("エラー：") && w.Text.Contains("あと1枚"), w.Text); Eq(39, w.Value, "39");
                var c40 = DeckRules.Check(P(0)); Check(c40.IsValid, "40 valid"); Eq(0, c40.Issues.Count, "no issues");
                var d41 = P(1); d41.Add("blessing");
                var c41 = DeckRules.Check(d41);
                Check(c41.IsValid, "41枚");
                var d60 = ByColor(30, 30, 0, 0, 0);
                Check(DeckRules.Check(d60).IsValid, "60枚");
                d60.Add("blessing");
                var c61 = DeckRules.Check(d60);
                Check(!c61.IsValid, "61枚"); Eq(1, c61.ErrorCount, "only size"); Check(One(c61, DeckIssueCode.WrongSize).Text.Contains("1枚減らして"), "61 text");
            });
            T("DR-02 copies 4 ok / 5 ng", () =>
            {
                var d = P(0); Eq(3, DeckRules.CountOf(d, "fire_imp"), "preset has 3 imps"); Check(DeckRules.Check(d).IsValid, "3 ok");
                d[d.IndexOf("squirrel")] = "fire_imp";
                Check(DeckRules.Check(d).IsValid, "4枚");
                d[d.IndexOf("squirrel")] = "fire_imp";
                var c = DeckRules.Check(d); Check(!c.IsValid, "5枚"); Eq(1, c.ErrorCount, "one error");
                var e = One(c, DeckIssueCode.TooManyCopies); Eq("fire_imp", e.CardId, "card"); Eq(5, e.Value, "5"); Check(e.Text.Contains("火花の小鬼") && e.Text.Contains("4枚まで"), e.Text);
            });
            T("DR-03 token", () =>
            {
                var d = P(0); d[0] = CardDatabase.SoldierToken;
                var c = DeckRules.Check(d); Check(!c.IsValid, "invalid"); Eq(1, c.ErrorCount, "one");
                var e = One(c, DeckIssueCode.Token); Eq("soldier", e.CardId, "id"); Check(e.Text.Contains("トークン"), e.Text);
                var d4 = L(4, "soldier"); var c4 = DeckRules.Check(d4); Eq(0, CountCode(c4, DeckIssueCode.TooManyCopies), "token not double-reported");
            });
            T("DR-04 unknown id", () =>
            {
                var d = P(0); d[0] = "no_such_card"; d[1] = null;
                var c = DeckRules.Check(d); Check(!c.IsValid, "invalid"); Eq(2, CountCode(c, DeckIssueCode.UnknownCard), "2 unknown");
                Check(c.Issues.Any(i => i.CardId == "no_such_card" && i.Text.Contains("no_such_card")), "text has id");
                Eq(38, c.ColorCounts.Sum() - c.MultiColorCards, "stats skip unknown（複合は2属性に数える）"); Eq(38, c.Units + c.Spells, "u+s"); Eq(38, c.CostCurve.Sum(), "curve");
            });
            T("DR-05 W1/W2 boundaries and 29 cards", () =>
            {
                var d29 = ByColor(6, 6, 6, 2, 9); Eq(29, d29.Count, "29");
                var c29 = DeckRules.Check(d29); Eq(0, c29.WarningCount, "29 no warnings"); Eq(1, c29.ErrorCount, "size only");
                var d30 = ByColor(6, 6, 6, 2, 10);
                var c30 = DeckRules.Check(d30);
                Eq(1, CountCode(c30, DeckIssueCode.ManyColors), "W1 once"); Eq(3, One(c30, DeckIssueCode.ManyColors).Value, "3 colors");
                var w2 = One(c30, DeckIssueCode.LowColorCount); Eq(CardColor.Light, w2.Color, "light"); Eq(2, w2.Value, "2"); Check(!w2.IsError && w2.Text.StartsWith("注意：") && w2.Text.Contains("光属性が2枚"), w2.Text);
                Check(!One(c30, DeckIssueCode.ManyColors).Text.Contains("光"), "W1 does not count W2 color");
                // 5 枚は W2、6 枚は W2 でない（W1 と W2 は重ならない）
                var c5 = DeckRules.Check(ByColor(15, 15, 5, 0, 5)); Eq(1, CountCode(c5, DeckIssueCode.LowColorCount), "5 -> W2"); Eq(0, CountCode(c5, DeckIssueCode.ManyColors), "5 not many");
                var c6 = DeckRules.Check(ByColor(15, 15, 6, 0, 4)); Eq(0, CountCode(c6, DeckIssueCode.LowColorCount), "6 no W2"); Eq(1, CountCode(c6, DeckIssueCode.ManyColors), "6 many");
                Check(c6.IsValid && c5.IsValid, "warnings do not invalidate");
                foreach (var cc in new[] { c5, c6, c30 }) foreach (var col in new[] { CardColor.Fire, CardColor.Water, CardColor.Nature, CardColor.Light })
                        Check(!(cc.Issues.Any(i => i.Code == DeckIssueCode.LowColorCount && i.Color == col) && cc.ColorCount(col) >= 6), "no overlap");
                // 4 色均等 → W1 が 1 件だけ
                var c4 = DeckRules.Check(ByColor(10, 10, 10, 10, 0)); Eq(1, CountCode(c4, DeckIssueCode.ManyColors), "4 colors W1 once"); Eq(4, One(c4, DeckIssueCode.ManyColors).Value, "4"); Eq(1, c4.WarningCount, "only W1");
                // 2 色＋差し色 1 枚 → W2 と勢力警告
                var dSplash = P(0); dSplash[dSplash.IndexOf("squirrel")] = "blessing";
                var cs = DeckRules.Check(dSplash); Eq(1, CountCode(cs, DeckIssueCode.LowColorCount), "splash"); Eq(1, CountCode(cs, DeckIssueCode.SynergyDisconnected), "勢力警告"); Eq(1, One(cs, DeckIssueCode.LowColorCount).Value, "1 light");
            });
            T("DR-06 W3 neutral and neutral not in W2", () =>
            {
                var c16 = DeckRules.Check(ByColor(12, 12, 0, 0, 16)); Eq(16, One(c16, DeckIssueCode.NeutralHeavy).Value, "16 -> W3");
                var c15 = DeckRules.Check(ByColor(13, 12, 0, 0, 15)); Eq(0, CountCode(c15, DeckIssueCode.NeutralHeavy), "15 no W3");
                var c21 = DeckRules.Check(ByColor(10, 9, 0, 0, 21)); Eq(1, CountCode(c21, DeckIssueCode.NeutralHeavy), "21");
                var c2 = DeckRules.Check(ByColor(19, 19, 0, 0, 2)); Eq(0, c2.WarningCount, "neutral 2 is fine"); Eq(2, c2.ColorCount(CardColor.Neutral), "count");
                var w15 = DeckRules.Check(ByColor(0, 0, 0, 0, 15)); Eq(0, w15.WarningCount, "15 cards: no warnings");
            });
            T("DR-07 CanAdd priority and texts", () =>
            {
                var full = ByColor(30, 30, 0, 0, 0);
                Eq(AddBlock.Token, DeckRules.CanAdd(full, "soldier"), "token first");
                Eq(AddBlock.UnknownCard, DeckRules.CanAdd(full, "nope"), "unknown before full");
                Eq(AddBlock.UnknownCard, DeckRules.CanAdd(full, null), "null");
                Eq(AddBlock.DeckFull, DeckRules.CanAdd(full, "fire_imp"), "full before max copies");
                Eq(AddBlock.DeckFull, DeckRules.CanAdd(full, "blessing"), "full");
                var d = P(0); d.Add("fire_imp");
                Eq(AddBlock.MaxCopies, DeckRules.CanAdd(d, "fire_imp"), "max copies");
                Eq(AddBlock.None, DeckRules.CanAdd(d, "blessing"), "ok");
                Eq(AddBlock.None, DeckRules.CanAdd(new List<string>(), "fire_imp"), "empty ok"); Eq(AddBlock.None, DeckRules.CanAdd(null, "fire_imp"), "null deck ok");
                Eq("デッキは60枚までです", DeckRules.AddBlockText(AddBlock.DeckFull), "t1"); Eq("同じカードは4枚までです", DeckRules.AddBlockText(AddBlock.MaxCopies), "t2");
                Eq("トークンはデッキに入れられません", DeckRules.AddBlockText(AddBlock.Token), "t3"); Eq("存在しないカードです", DeckRules.AddBlockText(AddBlock.UnknownCard), "t4"); Eq("", DeckRules.AddBlockText(AddBlock.None), "t5");
            });
            T("DR-08 CostCurve / Units / Spells / AvgCost", () =>
            {
                var c = DeckRules.Check(L(1, "soldier", 2, "fire_imp", 1, "flame_bolt", 1, "lava_giant", 1, "seraphina", 2, "volcanos", 1, "mana_crystal"));
                Check(c.CostCurve.SequenceEqual(new[] { 4, 1, 0, 0, 0, 1, 3 }), "curve " + string.Join(",", c.CostCurve));
                Eq(7, c.CostCurve.Length, "len"); Eq(Rules.ColorCount, c.ColorCounts.Length, "colors len");
                Eq(7, c.Units, "units"); Eq(2, c.Spells, "spells");
                Eq((0 + 1 + 1 + 2 + 6 + 7 + 8 + 8 + 1) / 9.0, c.AvgCost, "avg");
                Eq(2, c.ColorCount(CardColor.Neutral), "neutral incl token"); Eq(6, c.ColorCount(CardColor.Fire), "fire");
                var p = DeckRules.Check(P(0)); Eq(40, p.CostCurve.Sum(), "preset curve sum"); Eq(40, p.Units + p.Spells, "preset u+s");
            });
            T("DR-09 全プリセットの妥当性と警告", () =>
            {
                foreach (var d in DeckDefinitions.All)
                {
                    var c = DeckRules.Check(d.Cards);
                    Check(c.IsValid, d.Id);
                    bool thin = d.Id == "mono_nature" || d.Id == "mono_light" || d.Id == "earth_dark" || d.Id == "nature_dark"
                        || d.Id == "composite_bridge"; // MC-20261231-01: 3色への作り直しで勢力警告（合否外）が出る
                    Eq(thin ? 1 : 0, c.Issues.Count(i => i.Code == DeckIssueCode.SynergyDisconnected), d.Id + " 勢力警告");
                    if (d.Id == "composite_bridge")
                        Eq(3, One(c, DeckIssueCode.ManyColors).Value, "3色の橋渡し"); // MC-20261231-01: 6属性から3色へ
                    else if (d.Id == "nature_earth_light")
                        Eq(3, One(c, DeckIssueCode.ManyColors).Value, "3色デッキ"); // MC-20261224-02
                    else
                        Eq(0, c.Issues.Count(i => i.Code != DeckIssueCode.SynergyDisconnected), d.Id);
                }
                Eq(0, DeckDefinitions.Validate().Count, "Validate");
            });
            T("DR-10 TopColors / CanonicalOrder", () =>
            {
                var t = DeckRules.TopColors(L(3, "squire", 3, "fire_imp", 5, "wave_sprite", 3, "old_golem", 1, "nope"));
                Check(t.SequenceEqual(new[] { CardColor.Water, CardColor.Fire, CardColor.Light }), "top " + string.Join(",", t));
                Eq(0, DeckRules.TopColors(L(3, "old_golem")).Count, "neutral only");
                var l = new List<string> { "zzz", "squirrel", "fire_imp", "aaa", "soldier", "powder_boy" };
                l.Sort(DeckRules.CanonicalOrder);
                Check(l.SequenceEqual(new[] { "fire_imp", "powder_boy", "squirrel", "soldier", "aaa", "zzz" }), string.Join(",", l));
            });

            // ---------------- Codec
            T("CD-01 round trip", () =>
            {
                var decks = SampleDecks();
                var text = UserDeckCodec.Encode(decks);
                Check(text.StartsWith("ECD-DECKS\t1\n") && !text.Contains("\r"), "header/LF");
                Check(text.Contains("card\tfire_imp\t3\n"), "tab separated card line");
                var r = UserDeckCodec.Decode(text);
                Check(r.HeaderOk && !r.ReadOnly && !r.NeedsBackup, "ok"); Eq(0, r.SkippedLines, "skip"); Eq(0, r.DroppedUnknown, "unk");
                SameDecks(decks, r.Decks, true);
                Eq(UserDeckCodec.Encode(new List<UserDeck>()), "ECD-DECKS\t1\n", "empty list");
            });
            T("CD-02 save-load-save byte identical", () =>
            {
                var t1 = UserDeckCodec.Encode(SampleDecks());
                var t2 = UserDeckCodec.Encode(UserDeckCodec.Decode(t1).Decks);
                var b1 = new System.Text.UTF8Encoding(false).GetBytes(t1); var b2 = new System.Text.UTF8Encoding(false).GetBytes(t2);
                Check(b1.SequenceEqual(b2), "bytes differ");
                var t3 = UserDeckCodec.Encode(UserDeckCodec.Decode(t2).Decks); Eq(t2, t3, "stable");
            });
            T("CD-03 BOM / CRLF / no trailing newline", () =>
            {
                var baseR = UserDeckCodec.Decode(SampleFile());
                Eq(1, baseR.Decks.Count, "base"); Eq(5, baseR.Decks[0].Cards.Count, "5 cards"); Eq(1700000000000L, baseR.Decks[0].UpdatedMs, "ms");
                foreach (var variant in new[] { Bom + SampleFile(), SampleFile().Replace("\n", "\r\n"), Bom + SampleFile().Replace("\n", "\r\n").TrimEnd(), SampleFile().TrimEnd('\n') })
                {
                    var r = UserDeckCodec.Decode(variant);
                    Check(r.HeaderOk && !r.NeedsBackup, "ok"); SameDecks(baseR.Decks, r.Decks, false);
                }
            });
            T("CD-04 count edge cases", () =>
            {
                string t = "ECD-DECKS\t1\ndeck\tx\tA\t1\n"
                    + "card\tfire_imp\t-1\n" + "card\tsquirrel\t0\n" + "card\tberserker\tabc\n" + "card\tinferno\t+2\n" + "card\tmercenary\t3x\n" + "card\tvolcanos\t\n" + "card\tlava_giant\n"
                    + "card\tflame_bolt\t41\n" + "card\tpowder_boy\t99999999999999999999\n" + "card\twave_sprite\t2147483647\n" + "card\tsquire\t 2 \n" + "end\n";
                var r = UserDeckCodec.Decode(t);
                Eq(7, r.SkippedLines, "skipped"); Eq(2, r.ClampedCounts, "clamped"); Check(r.NeedsBackup, "backup");
                var c = r.Decks[0].Cards;
                Eq(41, DeckRules.CountOf(c, "flame_bolt"), "41"); Eq(60, DeckRules.CountOf(c, "powder_boy"), "huge->60"); Eq(60, DeckRules.CountOf(c, "wave_sprite"), "intmax->60");
                Eq(2, DeckRules.CountOf(c, "squire"), "spaces trimmed"); Eq(0, DeckRules.CountOf(c, "fire_imp"), "neg ignored"); Eq(0, DeckRules.CountOf(c, "inferno"), "+2 ignored");
                Eq(163, c.Count, "total");
            });
            T("CD-05 merge duplicate card rows / duplicate deck id", () =>
            {
                string t = "ECD-DECKS\t1\ndeck\tsame\tA\t1\ncard\tfire_imp\t2\ncard\tsquirrel\t1\ncard\tfire_imp\t1\nend\n"
                    + "deck\tsame\tB\t2\ncard\tfire_imp\t30\ncard\tfire_imp\t31\nend\n" + "deck\t\tC\t3\nend\n";
                int k = 0;
                var r = UserDeckCodec.Decode(t, () => "fixed" + (++k));
                Eq(3, r.Decks.Count, "3 decks"); Eq(3, DeckRules.CountOf(r.Decks[0].Cards, "fire_imp"), "merged");
                Check(r.Decks[0].Cards.SequenceEqual(new[] { "fire_imp", "fire_imp", "fire_imp", "squirrel" }), "canonical");
                Eq("same", r.Decks[0].Id, "first keeps id"); Eq("fixed1", r.Decks[1].Id, "dup gets new id"); Eq("fixed2", r.Decks[2].Id, "empty id gets new id");
                Eq(60, r.Decks[1].Cards.Count, "merged sum clamped"); Eq(1, r.ClampedCounts, "clamp counted");
                Check(r.Notes.Any(n => n.Contains("重複")), "note");
                // newId が既存と衝突しても一意になる
                var r2 = UserDeckCodec.Decode("ECD-DECKS\t1\ndeck\tfixed\tA\t1\nend\ndeck\tfixed\tB\t1\nend\n", () => "fixed");
                Check(r2.Decks[1].Id != "fixed" && r2.Decks[1].Id.Length == 32, "guid fallback " + r2.Decks[1].Id);
            });
            T("CD-06 missing end / unknown lines / card outside deck / unknown card", () =>
            {
                string t = "ECD-DECKS\t1\nmeta\tfoo\n# comment\ncard\tfire_imp\t1\nend\n"
                    + "deck\ta\tA\t1\ncard\tfire_imp\t2\nfuture\tx\ty\n\n   \ncard\tremoved_card\t3\n"
                    + "deck\tb\tB\t1\ncard\tsquirrel\t1";
                var r = UserDeckCodec.Decode(t);
                Eq(2, r.Decks.Count, "both adopted"); Eq(2, r.Decks[0].Cards.Count, "A"); Eq(1, r.Decks[1].Cards.Count, "B (EOF)");
                Eq(1, r.SkippedLines, "card outside deck only"); Eq(3, r.DroppedUnknown, "unknown dropped"); Check(r.NeedsBackup, "backup");
                Check(r.Notes.Any(n => n.Contains("end")), "end note"); Check(r.Notes.Any(n => n.Contains("存在しないカード3枚")), "unknown note");
                // 半角スペース区切り（手で編集）も救済
                var r2 = UserDeckCodec.Decode("ECD-DECKS 1\ndeck id9 My Deck 123\ncard fire_imp 3\nend\n");
                Check(r2.HeaderOk, "space header"); Eq("My Deck", r2.Decks[0].Name, "name"); Eq(123L, r2.Decks[0].UpdatedMs, "ms"); Eq(3, r2.Decks[0].Cards.Count, "cards");
            });
            T("CD-07 newer version -> ReadOnly / header mismatch / empty", () =>
            {
                var r = UserDeckCodec.Decode("ECD-DECKS\t2\ndeck\ta\tA\t1\ncard\tfire_imp\t1\nend\n");
                Check(r.HeaderOk && r.ReadOnly, "readonly"); Eq(2, r.Version, "ver"); Eq(1, r.Decks.Count, "still readable");
                foreach (var bad in new[] { "ECD-DECK\t1\n", "ECD-DECKS\t0\n", "ECD-DECKS\tx\n", "ECD-DECKS\n", "ECD-DECKS\t-1\n", "deck\ta\tA\t1\nend\n", "garbage", "{\"json\":1}" })
                {
                    var b = UserDeckCodec.Decode(bad + "deck\tz\tZ\t1\ncard\tfire_imp\t1\nend\n");
                    Check(!b.HeaderOk && b.NeedsBackup, "bad header: " + bad); Eq(0, b.Decks.Count, "no decks"); Check(b.Notes.Count > 0, "note");
                }
                foreach (var empty in new[] { "", null, "\n\n", Bom, "  \r\n" })
                {
                    var e = UserDeckCodec.Decode(empty);
                    Check(e.HeaderOk && !e.NeedsBackup && !e.ReadOnly, "empty ok"); Eq(0, e.Decks.Count, "0");
                }
            });
            T("CD-08 31st deck is dropped", () =>
            {
                var decks = new List<UserDeck>();
                for (int i = 0; i < 31; i++) decks.Add(new UserDeck { Id = "id" + i, Name = "D" + i, Cards = L(2, "fire_imp"), UpdatedMs = i });
                var r = UserDeckCodec.Decode(UserDeckCodec.Encode(decks));
                Eq(30, r.Decks.Count, "30"); Eq("id29", r.Decks[29].Id, "last kept"); Eq(1, r.DroppedDecks, "dropped"); Eq(3, r.SkippedLines, "its 3 lines");
                Check(r.NeedsBackup, "backup"); Check(r.Notes.Any(n => n.Contains("最大30個")), "note");
                var r30 = UserDeckCodec.Decode(UserDeckCodec.Encode(decks.Take(30).ToList())); Eq(30, r30.Decks.Count, "30 ok"); Check(!r30.NeedsBackup, "no backup");
            });
            T("CD-09 encode sanitizes name and id", () =>
            {
                var t = UserDeckCodec.Encode(new List<UserDeck> { new UserDeck { Id = "a\tb c", Name = "x\ty\nz", Cards = L(1, "fire_imp"), UpdatedMs = -5 } });
                var lines = t.Split('\n'); Eq("deck\tabc\txyz\t-5", lines[1], "deck line");
                var r = UserDeckCodec.Decode(t); Eq("xyz", r.Decks[0].Name, "name"); Eq(-5L, r.Decks[0].UpdatedMs, "neg ms");
                // 名前が空のデッキは読み込み時に既定名になる
                var r2 = UserDeckCodec.Decode("ECD-DECKS\t1\ndeck\ta\tマイデッキ1\t1\nend\ndeck\tb\t" + IdeoSp + "\t1\nend\ndeck\tc\nend\n");
                Eq("マイデッキ2", r2.Decks[1].Name, "default 2"); Eq("マイデッキ3", r2.Decks[2].Name, "default 3");
            });

            // ---------------- 名前
            T("NM-01 SanitizeName", () =>
            {
                Eq("abc", UserDeckCodec.SanitizeName("a\tb\nc\r"), "tab/newline");
                Eq("名前 テスト", UserDeckCodec.SanitizeName(IdeoSp + " 名前 テスト " + IdeoSp + "\t"), "trim incl U+3000");
                Eq("", UserDeckCodec.SanitizeName(IdeoSp + "  \t"), "blank");
                Eq("", UserDeckCodec.SanitizeName(null), "null");
                Eq("あいうえおかきくけこさしすせそた", UserDeckCodec.SanitizeName("あいうえおかきくけこさしすせそたち"), "17 -> 16");
                Eq(16, UserDeckCodec.SanitizeName(new string('x', 16)).Length, "16 kept");
                var s15 = new string('a', 15) + Emoji; // 17 char: ペアの途中で切らない
                Eq(new string('a', 15), UserDeckCodec.SanitizeName(s15), "surrogate boundary");
                var s14 = new string('a', 14) + Emoji; // 16 char: そのまま
                Eq(s14, UserDeckCodec.SanitizeName(s14), "pair fits");
                Eq("ab", UserDeckCodec.SanitizeName("a" + (char)0xD800 + "b" + (char)0xDC00), "lone surrogates removed");
                Eq("ab", UserDeckCodec.SanitizeName("a" + (char)0x2028 + (char)0x0007 + "b"), "line sep / bell");
                Eq("abcdefghijklmno", UserDeckCodec.SanitizeName("abcdefghijklmno p"), "trailing space after cut trimmed");
            });
            T("NM-02 DefaultName", () =>
            {
                Eq("マイデッキ1", UserDeckCodec.DefaultName(new string[0]), "first"); Eq("マイデッキ1", UserDeckCodec.DefaultName(null), "null");
                Eq("マイデッキ2", UserDeckCodec.DefaultName(new[] { "マイデッキ1", "マイデッキ3" }), "smallest unused");
                Eq("マイデッキ4", UserDeckCodec.DefaultName(new[] { "マイデッキ1 ", "マイデッキ2", "マイデッキ3" }), "sanitized compare");
            });
            T("NM-03 CopyName", () =>
            {
                Eq("灼熱の猛進（コピー）", UserDeckCodec.CopyName("灼熱の猛進", new string[0]), "basic");
                var c = UserDeckCodec.CopyName("あいうえおかきくけこさしすせそた", null); Eq(16, c.Length, "fits 16"); Eq("あいうえおかきくけこさ（コピー）", c, "cut");
                Eq("灼熱の猛進（コピー2）", UserDeckCodec.CopyName("灼熱の猛進", new[] { "灼熱の猛進（コピー）" }), "second copy");
                var e = UserDeckCodec.CopyName(new string('a', 10) + Emoji, null); Eq(new string('a', 10) + "（コピー）", e, "pair at cut");
                Eq("マイデッキ（コピー）", UserDeckCodec.CopyName("  ", null), "empty base");
                Check(UserDeckCodec.CopyName(UserDeckCodec.CopyName("長い名前のデッキですよね", null), null).Length <= 16, "nested copy fits");
            });
            T("UD-01 UserDeck Clone / Create", () =>
            {
                var u = UserDeck.Create(IdeoSp + "名前\t", L(1, "squirrel", 2, "fire_imp"), () => "ID1", () => 123L);
                Eq("ID1", u.Id, "id"); Eq("名前", u.Name, "sanitized"); Eq(123L, u.UpdatedMs, "clock"); Check(u.Cards.SequenceEqual(new[] { "fire_imp", "fire_imp", "squirrel" }), "sorted");
                var c = u.Clone(); c.Cards.Add("x"); c.Name = "z"; Eq(3, u.Cards.Count, "clone deep"); Eq("名前", u.Name, "name");
                Eq(32, UserDeck.Create("a", null).Id.Length, "guid N");
                Check(UserDeck.Create("a", null).UpdatedMs > 1600000000000L, "now");
            });

            // ---------------- DeckSpec
            T("DS-01 DeckSpec is a copy and canonical", () =>
            {
                var u = new UserDeck { Id = "u1", Name = "マイ", Cards = L(1, "squirrel", 3, "fire_imp", 1, "volcanos", 1, "nope") };
                var s = DeckSpec.FromUser(u);
                Check(!ReferenceEquals(s.Cards, u.Cards), "copy"); u.Cards.Clear(); u.Name = "x"; Eq(6, s.Cards.Count, "unchanged"); Eq("マイ", s.Name, "name kept");
                Check(s.Cards.SequenceEqual(new[] { "fire_imp", "fire_imp", "fire_imp", "volcanos", "squirrel", "nope" }), "canonical " + string.Join(",", s.Cards));
                Eq("u1", s.UserDeckId, "uid"); Check(!s.IsPreset && s.PresetId == null, "not preset"); Eq(CardColor.Fire, s.MainColorA.Value, "A"); Eq(CardColor.Nature, s.MainColorB.Value, "B");
                var def = DeckDefinitions.All[1]; var p = DeckSpec.FromPreset(def);
                Check(!ReferenceEquals(p.Cards, def.Cards), "preset copy"); Check(p.IsPreset && p.PresetId == def.Id && p.UserDeckId == null, "preset ids"); Eq(def.Name, p.Name, "name");
                var sorted = new List<string>(def.Cards); sorted.Sort(DeckRules.CanonicalOrder); Check(p.Cards.SequenceEqual(sorted), "preset canonical");
                p.Cards.Add("x"); Eq(40, def.Cards.Count, "preset untouched"); Check(DeckSpec.FromPreset(def).Check().IsValid, "valid");
                var f = DeckSpec.FromCards("名", L(3, "old_golem")); Check(!f.MainColorA.HasValue && !f.MainColorB.HasValue, "no colors"); Check(!f.IsPreset && f.UserDeckId == null, "plain");
            });
            T("DS-02 same multiset -> same order -> same game", () =>
            {
                var a = P(0); var b = new List<string>(a); b.Reverse();
                var sa = DeckSpec.FromCards("a", a); var sb = DeckSpec.FromCards("b", b);
                Check(sa.Cards.SequenceEqual(sb.Cards), "same order");
                var ga = new GameEngine(); ga.StartGame(77, sa.Cards, P(1), 0); var gb = new GameEngine(); gb.StartGame(77, sb.Cards, P(1), 0);
                Eq(Fingerprint(ga.State), Fingerprint(gb.State), "same game");
            });
        }

        // =====================================================================
        // 極端デッキ・ランダムデッキのシミュレーション（本体は MiraesChronicle.Sim の DeckSim）
        // =====================================================================
        static int PrintDeckSimulation(DeckSimResult r, string tag)
        {
            Console.WriteLine();
            Console.WriteLine("===== v0.6 extreme decks (vs presets, both sides, 50 games each) =====");
            for (int i = 0; i < r.Failures.Count && i < 10; i++) Console.WriteLine("  " + tag + "DECKSIM FAIL " + r.Failures[i]);
            foreach (var e in r.Extremes)
            {
                var perPreset = e.PerPreset.Select(kv => kv.Key + "=" + (kv.Value[1] > 0 ? 100.0 * kv.Value[0] / kv.Value[1] : 0).ToString("F0") + "%");
                Console.WriteLine("  " + e.Name.PadRight(14) + " win " + (e.Games > 0 ? 100.0 * e.Wins / e.Games : 0).ToString("F1").PadLeft(5) + "%  avg turns " + (e.Games > 0 ? (double)e.Turns / e.Games : 0).ToString("F1").PadLeft(5)
                    + "  deckOut " + e.DeckOuts + " draws " + e.Draws + "  [" + string.Join(" ", perPreset) + "]" + (e.Warnings.Count > 0 ? "  warn:" + string.Join(",", e.Warnings) : ""));
            }
            // v06 回帰（tag = "V06 "）のランダムデッキは v0.8 のカードが候補に入るので v0.6 と同じ条件ではない。照合（baseline_v06）からも外している
            Console.WriteLine("===== v0.6 random valid decks (200 decks x 5 games vs random preset, seed 20260601)" + (tag == "V06 " ? "（ランダムは参考・照合外）" : "") + " =====");
            Console.WriteLine("  random decks: games " + r.RandomGames + "  win " + (r.RandomGames > 0 ? 100.0 * r.RandomWins / r.RandomGames : 0).ToString("F1") + "%  avg turns " + (r.RandomGames > 0 ? (double)r.RandomTurns / r.RandomGames : 0).ToString("F1")
                + "  max turns " + r.RandomMaxTurns + "  deckOut " + r.RandomDeckOuts);
            int fail = r.FailCount;
            Console.WriteLine("Deck simulation: " + r.Total + " games in " + (long)(r.Seconds * 1000) + " ms  exceptions=" + r.Exceptions + " turnLimit=" + r.TurnLimit + " actionLimitHits=" + r.ActionLimitHits + " notOver=" + r.NotOver + " invalidDecks=" + r.InvalidDecks);
            Console.WriteLine(fail == 0 ? tag + "DECK SIM PASS" : tag + "DECK SIM FAIL");
            return fail;
        }
    }
}
