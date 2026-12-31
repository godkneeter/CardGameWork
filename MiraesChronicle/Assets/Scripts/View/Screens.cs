using System;
using System.Collections;
using System.Collections.Generic;
using MiraesChronicle.Core;
using MiraesChronicle.Core.Presentation;
using MiraesChronicle.Core.Puzzle;
using MiraesChronicle.Core.Tutorial;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace MiraesChronicle.View
{
    public enum ReturnTo { Title, DeckList, BattleSetup, Tutorial, Puzzle }

    /// <summary>画面遷移（タイトル / 対戦の準備 / マイデッキ一覧 / デッキ編集 / 対戦）。</summary>
    public static class ScreenRouter
    {
        static RectTransform stage;
        static GameObject current;
        /// <summary>対戦後の戻り先（ResultPanel と EscMenu が参照）。</summary>
        public static ReturnTo Return = ReturnTo.Title;
        /// <summary>マイデッキ一覧で選択中のデッキ ID（戻ったときに復元）。</summary>
        public static string SelectedUserDeckId;

        // v0.8 対戦の準備画面の前回の選択。v0.8b から settings.txt にも保存する（読むのは起動して最初の ShowBattleSetup、
        // 書くのは準備画面の「対戦開始」の後だけ: SettingsStore、PROPOSAL_v0.8b §5 §2）
        /// <summary>自分のデッキ（"preset:&lt;id&gt;" か "user:&lt;id&gt;"。null は未選択）。</summary>
        public static string SetupPlayer;
        /// <summary>CPU のデッキ（プリセット ID。null = ランダム）。</summary>
        public static string SetupCpu;
        /// <summary>MC-20261223-02: CPU の強さ（準備画面で選ぶ。settings.txt の setup.cpu_level）。</summary>
        public static CpuLevel SetupLevel = CpuLevels.Default;
        /// <summary>準備画面の「戻る」の行き先（タイトルかマイデッキ一覧）。</summary>
        public static ReturnTo SetupFrom = ReturnTo.Title;

        public const string PresetPrefix = "preset:", UserPrefix = "user:";
        public static string PresetKey(string id) { return PresetPrefix + id; }
        public static string UserKey(string id) { return UserPrefix + id; }

        public static void Init(RectTransform s) { stage = s; }
        public static RectTransform Stage { get { return stage; } }
        public static GameObject Current { get { return current; } }

        static void ClearCurrent()
        {
            if (current != null) UnityEngine.Object.Destroy(current);
            current = null;
            SfxPlayer.Menu();
            // MC-20261215-10: 画面切り替えの暗転（明けるまでクリックを受け付けない。新しい画面はすぐに作るので API は同期のまま）
            ScreenFader.FadeIn();
        }

        public static void ShowTitle()
        {
            ClearCurrent();
            Return = ReturnTo.Title;
            current = TitleScreen.Create(stage).gameObject;
        }

        // ---- MC-20261223-07: チュートリアル
        /// <summary>局面ごとの、続けて目標に届かなかった回数（起動中だけ覚える。2 回で次から手順を光で示す）。</summary>
        public static readonly int[] TutorialMisses = new int[TutorialSteps.Count + 1];

        /// <summary>チュートリアルの目次。matchIntro なら初戦の前の説明を開いた状態で出す。</summary>
        public static TutorialScreen ShowTutorial(bool matchIntro = false)
        {
            ClearCurrent();
            Return = ReturnTo.Tutorial;
            var s = TutorialScreen.Create(stage, matchIntro);
            current = s.gameObject;
            return s;
        }

        /// <summary>ステップを始める（1〜5 は固定局面、6 は初戦）。始めたことを保存し、途中でやめても「続きから」で戻れるようにする。</summary>
        public static BattleScreen StartTutorial(int step)
        {
            SettingsStore.Tutorial.Start(step);
            SettingsStore.SaveTutorial();
            ClearCurrent();
            Return = ReturnTo.Tutorial;
            var bs = BattleScreen.CreateTutorial(stage, step, Environment.TickCount & 0x7fffffff);
            current = bs != null ? bs.gameObject : null;
            if (bs == null) ShowTutorial();
            return bs;
        }

        /// <summary>次のステップへ（初戦の前には説明を挟む。最後まで終わっていれば目次）。</summary>
        public static void NextTutorial(int finished)
        {
            int next = finished + 1;
            var step = TutorialSteps.Get(next);
            if (step == null) ShowTutorial();
            else if (step.IsMatch) ShowTutorial(true);
            else StartTutorial(next);
        }

        // ---- MC-20261231-02: 固定局面（パズル）
        /// <summary>問題を選ぶ画面。</summary>
        public static PuzzleScreen ShowPuzzles()
        {
            ClearCurrent();
            Return = ReturnTo.Puzzle;
            var s = PuzzleScreen.Create(stage);
            current = s.gameObject;
            return s;
        }

        /// <summary>
        /// 問題を始める。hintLevel は「最初から」で引き継ぐヒントの段階（一覧から開いたときは 0）、
        /// retry はやり直しか（始めの説明を出さない）、showHint はヒントの枠を開いた状態で始めるか。
        /// </summary>
        public static BattleScreen StartPuzzle(PuzzleScenario p, int hintLevel = 0, bool retry = false, bool showHint = false)
        {
            ClearCurrent();
            Return = ReturnTo.Puzzle;
            var bs = BattleScreen.CreatePuzzle(stage, p, hintLevel, retry, showHint);
            current = bs != null ? bs.gameObject : null;
            if (bs == null) ShowPuzzles();
            return bs;
        }

        public static DeckListScreen ShowDeckList(string selectId = null)
        {
            ClearCurrent();
            if (selectId != null) SelectedUserDeckId = selectId;
            var s = DeckListScreen.Create(stage, SelectedUserDeckId);
            current = s.gameObject;
            return s;
        }

        public static DeckEditScreen ShowDeckEdit(UserDeck deck, bool isNew)
        {
            ClearCurrent();
            var s = DeckEditScreen.Create(stage, deck, isNew);
            current = s.gameObject;
            return s;
        }

        /// <summary>
        /// 対戦の準備画面（インタフェース ⑦）。playerKey を渡すとそのデッキを選んだ状態で開く（null なら前回の選択）。
        /// from は準備画面の「戻る」の行き先。ReturnTo.BattleSetup（対戦後に戻ったとき）は前の行き先を保つ。
        /// </summary>
        public static BattleSetupScreen ShowBattleSetup(string playerKey = null, ReturnTo from = ReturnTo.Title)
        {
            ClearCurrent();
            if (from != ReturnTo.BattleSetup) SetupFrom = from;
            // 保存していた選択はこの起動で 1 回だけ読む。マイデッキ一覧の「このデッキで対戦」でも CPU を戻せるよう、playerKey の上書きより前（B M-1）
            SettingsStore.LoadSetupOnce();
            if (playerKey != null) SetupPlayer = playerKey;
            var s = BattleSetupScreen.Create(stage);
            current = s.gameObject;
            return s;
        }

        /// <summary>選択のキーから対戦用のデッキを作る（見つからなければ null）。</summary>
        public static DeckSpec ResolveKey(string key)
        {
            if (string.IsNullOrEmpty(key)) return null;
            if (key.StartsWith(PresetPrefix, StringComparison.Ordinal))
            {
                var d = DeckDefinitions.Get(key.Substring(PresetPrefix.Length));
                return d != null ? DeckSpec.FromPreset(d) : null;
            }
            if (key.StartsWith(UserPrefix, StringComparison.Ordinal))
            {
                DeckStore.EnsureInit();
                var u = DeckStore.Find(key.Substring(UserPrefix.Length));
                return u != null ? DeckSpec.FromUser(u) : null;
            }
            return null;
        }

        /// <summary>「ランダム」の相手。自分がプリセットなら同じデッキは除く（明示的に選んだときは同じでもよい: review_C S-8）。</summary>
        public static DeckSpec PickRandomCpu(DeckSpec player)
        {
            var others = new List<DeckDefinition>();
            foreach (var d in DeckDefinitions.All) if (!(player != null && player.IsPreset && d.Id == player.PresetId)) others.Add(d);
            if (others.Count == 0) others.AddRange(DeckDefinitions.All);
            return DeckSpec.FromPreset(others[UnityEngine.Random.Range(0, others.Count)]);
        }

        /// <summary>対戦開始。デッキは入口で再検証し、無効なら理由を出して戻る。cpu が null ならランダム。</summary>
        public static bool StartBattle(DeckSpec player, DeckSpec cpu, ReturnTo ret)
        {
            string why = BattleBlockReason(player);
            if (why != null)
            {
                Debug.LogWarning("[EnergyCharge] 対戦を開始できません: " + why);
                ShowStartFailure(player, ret, "このデッキは対戦に使えません", why);
                return false;
            }
            if (cpu == null) cpu = PickRandomCpu(player);
            ClearCurrent();
            Return = ret;
            int seed = Environment.TickCount & 0x7fffffff;
            var fieldColor = BattleField.MainColor(player.Cards);
            var bs = BattleScreen.Create(stage, player, cpu, false, seed, fieldColor, SetupLevel);
            if (bs == null)
            {
                ShowStartFailure(player, ret, "対戦を開始できませんでした", "対戦相手のデッキが無効です。");
                return false;
            }
            current = bs.gameObject;
            return true;
        }

        static void ShowStartFailure(DeckSpec player, ReturnTo ret, string title, string body)
        {
            if (ret == ReturnTo.DeckList)
            {
                var list = ShowDeckList(player != null ? player.UserDeckId : null);
                list.ShowNotice(title, body);
            }
            else
            {
                var setup = ShowBattleSetup(null, ReturnTo.BattleSetup);
                setup.ShowNotice(title, body);
            }
        }

        /// <summary>対戦に使えない理由（使えるなら null）。</summary>
        public static string BattleBlockReason(DeckSpec d)
        {
            if (d == null || d.Cards == null) return "デッキがありません";
            var chk = DeckRules.Check(d.Cards);
            if (chk.IsValid) return null;
            var sb = new System.Text.StringBuilder();
            foreach (var i in chk.Issues) if (i.IsError) { if (sb.Length > 0) sb.Append("\n"); sb.Append(i.Text); }
            return sb.ToString();
        }

        public static BattleScreen StartAuto(string deckA, string deckB, int seed)
        {
            return StartAuto(DeckSpec.FromPreset(DeckDefinitions.Get(deckA)), DeckSpec.FromPreset(DeckDefinitions.Get(deckB)), seed);
        }

        public static BattleScreen StartAuto(DeckSpec a, DeckSpec b, int seed)
        {
            ClearCurrent();
            var bs = BattleScreen.Create(stage, a, b, true, seed);
            current = bs != null ? bs.gameObject : null;
            return bs;
        }

        /// <summary>対戦後の戻り先へ。準備画面は前回の選択のまま開く。</summary>
        public static void GoBack()
        {
            if (Return == ReturnTo.DeckList) ShowDeckList();
            else if (Return == ReturnTo.BattleSetup) ShowBattleSetup(null, ReturnTo.BattleSetup);
            else if (Return == ReturnTo.Tutorial) ShowTutorial();
            else if (Return == ReturnTo.Puzzle) ShowPuzzles();
            else ShowTitle();
        }

        /// <summary>戻り先のボタンの文言。</summary>
        public static string BackLabel(ReturnTo r)
        {
            switch (r)
            {
                case ReturnTo.DeckList: return "デッキ一覧へ戻る";
                case ReturnTo.BattleSetup: return "対戦の準備へ戻る";
                case ReturnTo.Tutorial: return "目次へ戻る";
                case ReturnTo.Puzzle: return "問題を選ぶ";
                default: return "タイトルへ戻る";
            }
        }
    }

    /// <summary>
    /// タイトル画面（MC-20261215-10 裁定2：起動時の最初の画面。メニューは「対戦開始」「デッキ編集」「設定」。
    /// MC-20261223-07 で「チュートリアル」、MC-20261231-02 で「パズル」を足した）。
    /// 遊び方・クレジット・音量は「設定」の中に入れた。ロゴと背景は Resources/Graphics/logo・bg_title があれば使い、
    /// 無ければ現行の仮表示（文字のタイトルとグラデーション＋属性アイコン）のまま。
    /// </summary>
    public static class TitleScreen
    {
        /// <summary>設定パネルの名前（AutoTest が「設定 → クレジット」の導線をたどる）。</summary>
        public const string SettingsPanelPath = "SettingsShade/Settings";
        /// <summary>設定パネルの「相手の速さ」ボタンの名前（MC-20261217-06。AutoTest 用）。</summary>
        public const string CpuPaceButtonName = "CpuPace";
        /// <summary>チュートリアルの解説の切り替えと、記録を消すボタンの名前（MC-20261223-07）。</summary>
        public const string HintsButtonName = "TutorialHints", HintsAgainButtonName = "TutorialHintsAgain";
        /// <summary>パズルの段階を「すべて開く」の切り替えボタンの名前（MC-20261231-02）。</summary>
        public const string PuzzleOpenButtonName = "PuzzleUnlockAll";

        public static RectTransform Create(RectTransform stage)
        {
            var root = UIFactory.Rect(stage, "TitleScreen");
            UIFactory.Stretch(root);
            var bgTex = GraphicsProvider.Get(CardSkin.TitleBackgroundKey);
            if (bgTex != null)
            {
                var bgArt = UIFactory.Raw(root, "BgArt", bgTex, Color.white);
                UIFactory.Stretch(bgArt.rectTransform);
                bgArt.raycastTarget = true;
            }
            else
            {
                // 素材の差し替え箇所：Resources/Graphics/bg_title.png（未納品のため仮表示）
                var bg = UIFactory.Image(root, "Bg", new Color(0.10f, 0.09f, 0.16f), SpriteFactory.Gradient, true);
                UIFactory.Stretch(bg.rectTransform);

                // 装飾: 属性のアイコン（無属性以外。ColorOrder の順。v0.8 で 6 色）
                var deco = Rules.NonNeutralColors;
                float size = 240, pitch = deco.Count > 1 ? (1920f - 120 - size) / (deco.Count - 1) : 0;
                for (int i = 0; i < deco.Count; i++)
                {
                    var col = deco[i];
                    var tex = CardArtProvider.ColorIcon(col);
                    if (tex == null) continue;
                    var k = Palette.Of(col);
                    var r = UIFactory.Raw(root, "Deco" + i, tex, new Color(k.r, k.g, k.b, 0.18f));
                    UIFactory.Place(r.rectTransform, 60 + i * pitch, 30, size, size);
                }
            }

            var logoTex = GraphicsProvider.Get(CardSkin.TitleLogoKey);
            if (logoTex != null)
            {
                var logo = UIFactory.Raw(root, "Logo", logoTex, Color.white);
                float lh = 230, lw = Mathf.Min(1400f, lh * logoTex.width / Mathf.Max(1f, logoTex.height));
                UIFactory.Place(logo.rectTransform, (1920 - lw) / 2, 40, lw, lh);
            }
            else
            {
                // 素材の差し替え箇所：Resources/Graphics/logo.png（未納品のため文字のタイトル）
                var title = UIFactory.Text(root, "Title", "ミラエス・クロニクル", 84, Palette.Accent, TextAnchor.MiddleCenter, FontStyle.Bold);
                UIFactory.Place(title.rectTransform, 0, 70, 1920, 120);
                UIFactory.AddOutline(title, new Color(0.3f, 0.1f, 0f), 3f);
                var sub = UIFactory.Text(root, "Sub", "手札をエネルギーにチャージして戦う、1対1のカードバトル", 30, Palette.Text);
                UIFactory.Place(sub.rectTransform, 0, 190, 1920, 50);
            }

            var pick = UIFactory.Text(root, "Pick", "「対戦開始」で自分のデッキと CPU のデッキを選んで対戦／「デッキ編集」で自作デッキの作成と編集", 26, Palette.TextDim);
            UIFactory.Place(pick.rectTransform, 0, 282, 1920, 50);
            UIFactory.AddOutline(pick, new Color(0, 0, 0, 0.6f), 1.5f);

            // メニュー（縦に 5 個。中央 x=730、幅 460）。ボタン素材があれば 3 状態の絵にする
            float bx = 730, bw = 460, bh = 96, by = 392, gap = 22;
            var battle = UIFactory.Button(root, "Battle", "対戦開始", 40, new Color(0.20f, 0.55f, 0.32f), () => StartOrPrompt(root));
            UIFactory.Place((RectTransform)battle.transform, bx, by, bw, bh);
            UIFactory.AddOutline(battle.targetGraphic, Palette.Accent, 2f);
            var tutorial = UIFactory.Button(root, "Tutorial", "チュートリアル", 36, Palette.Button, () => ScreenRouter.ShowTutorial());
            UIFactory.Place((RectTransform)tutorial.transform, bx, by + (bh + gap), bw, bh);
            UIFactory.ApplyButtonArt(tutorial);
            var puzzles = UIFactory.Button(root, "Puzzle", "パズル", 36, Palette.Button, () => ScreenRouter.ShowPuzzles());
            UIFactory.Place((RectTransform)puzzles.transform, bx, by + 2 * (bh + gap), bw, bh);
            UIFactory.ApplyButtonArt(puzzles);
            var mine = UIFactory.Button(root, "MyDecks", "デッキ編集", 36, Palette.Button, () => ScreenRouter.ShowDeckList());
            UIFactory.Place((RectTransform)mine.transform, bx, by + 3 * (bh + gap), bw, bh);
            var settings = UIFactory.Button(root, "Settings", "設定", 36, Palette.PanelLight, () => ShowSettings(root));
            UIFactory.Place((RectTransform)settings.transform, bx, by + 4 * (bh + gap), bw, bh);
            UIFactory.ApplyButtonArt(battle);
            UIFactory.ApplyButtonArt(mine);
            UIFactory.ApplyButtonArt(settings);

            var quit = UIFactory.Button(root, "Quit", "終了", 24, Palette.Danger, () => Application.Quit());
            UIFactory.Place((RectTransform)quit.transform, 1660, 980, 200, 64);

            var ver = UIFactory.Text(root, "Ver", GameVersion.Label + "  ／  Unity 6.3", 18, Palette.TextDim, TextAnchor.LowerLeft);
            UIFactory.Place(ver.rectTransform, 24, 1020, 600, 40);
            return root;
        }

        /// <summary>AutoTest でも初回の案内を出す（既定は出さない。既存の準備画面のテストは「対戦開始」で直接進む）。</summary>
        public static bool PromptInAutoTest;

        /// <summary>MC-20261223-07: 初めての「対戦開始」で 1 回だけチュートリアルを勧める。どちらを選んでも次からは出さない。</summary>
        static void StartOrPrompt(RectTransform root)
        {
            if ((AutoTestRunner.Active && !PromptInAutoTest) || !SettingsStore.ShouldPromptTutorial) { ScreenRouter.ShowBattleSetup(null, ReturnTo.Title); return; }
            var modals = root.GetComponent<ModalStack>();
            if (modals == null) modals = ModalStack.Attach(root, null);
            if (modals.Count > 0) return;
            void Done() { SettingsStore.Tutorial.FirstPromptDone = true; SettingsStore.SaveTutorial(); }
            modals.Confirm("はじめての方へ", "はじめての方はチュートリアル（約25分）がおすすめです。\n出し方・攻撃・反応を順に練習できます。\nあとでタイトルの「チュートリアル」からいつでも遊べます。",
                new ModalStack.Choice("チュートリアルへ", new Color(0.20f, 0.55f, 0.32f), () => { Done(); ScreenRouter.ShowTutorial(); }),
                new ModalStack.Choice("そのまま対戦する", Palette.Button, () => { Done(); ScreenRouter.ShowBattleSetup(null, ReturnTo.Title); }));
        }

        /// <summary>設定（音量・遊び方・クレジット）。タイトルの上に重ね、「閉じる」でタイトルへ戻る。</summary>
        public static RectTransform ShowSettings(RectTransform root)
        {
            var existing = root.Find(SettingsPanelPath);
            if (existing != null) return (RectTransform)existing;
            var panel = HowToPanel.Modal(root, "Settings", 900, 836);
            var head = UIFactory.Text(panel, "Head", "設定", 44, Palette.Accent, TextAnchor.MiddleCenter, FontStyle.Bold);
            UIFactory.Place(head.rectTransform, 0, 20, 900, 70);
            void Row(string key, string label, float y)
            {
                int Read() => key == SettingsCodec.KeyBgm ? SettingsStore.Bgm : SettingsStore.Se;
                var text = UIFactory.Text(panel, key, label + " " + Read() + "%", 30, Palette.Text);
                UIFactory.Place(text.rectTransform, 280, y, 340, 76);
                void Change(int delta)
                {
                    bool saved = SettingsStore.SaveVolume(key, Read() + delta);
                    text.text = label + " " + Read() + (saved ? "%" : "%（保存不可）");
                }
                var minus = UIFactory.Button(panel, "Minus", "−", 36, Palette.Button, () => Change(-10));
                var plus = UIFactory.Button(panel, "Plus", "＋", 36, Palette.Button, () => Change(10));
                UIFactory.Place((RectTransform)minus.transform, 160, y, 100, 76);
                UIFactory.Place((RectTransform)plus.transform, 640, y, 100, 76);
            }
            Row(SettingsCodec.KeyBgm, "BGM", 110);
            Row(SettingsCodec.KeySe, "効果音", 210);
            var how = UIFactory.Button(panel, "HowTo", "遊び方", 30, Palette.PanelLight, () => HowToPanel.Show(root, true));
            UIFactory.Place((RectTransform)how.transform, 160, 330, 280, 80);
            var credits = UIFactory.Button(panel, "Credits", "クレジット", 30, Palette.PanelLight, () => CreditsPanel.Show(root));
            UIFactory.Place((RectTransform)credits.transform, 460, 330, 280, 80);
            // MC-20261217-06: 開発者用の加速。相手（CPU）の所作の間を入れない「高速」と、既定の「通常」を切り替える（対戦中は F8 でも切り替え）
            Button pace = null;
            string PaceLabel() => "相手の速さ：" + (SettingsStore.CpuFast ? "高速（開発者用）" : "通常");
            pace = UIFactory.Button(panel, CpuPaceButtonName, PaceLabel(), 26, Palette.PanelLight, () =>
            {
                bool saved = SettingsStore.SaveCpuPace(!SettingsStore.CpuFast);
                UIFactory.SetButtonLabel(pace, PaceLabel() + (saved ? "" : "（保存不可）"));
            });
            UIFactory.Place((RectTransform)pace.transform, 160, 426, 580, 70);
            // MC-20261223-07: チュートリアルの解説（吹き出し）を出すか／出し終えた記録を消す
            Button hints = null, again = null;
            string HintLabel() => "解説：" + (SettingsStore.Tutorial.HintsEnabled ? "出す" : "出さない");
            hints = UIFactory.Button(panel, HintsButtonName, HintLabel(), 24, Palette.PanelLight, () =>
            {
                SettingsStore.Tutorial.HintsEnabled = !SettingsStore.Tutorial.HintsEnabled;
                bool saved = SettingsStore.SaveTutorial();
                UIFactory.SetButtonLabel(hints, HintLabel() + (saved ? "" : "（保存不可）"));
            });
            UIFactory.Place((RectTransform)hints.transform, 160, 512, 230, 70);
            again = UIFactory.Button(panel, HintsAgainButtonName, "解説をもう一度すべて出す", 24, Palette.PanelLight, () =>
            {
                SettingsStore.Tutorial.ClearHints();
                bool saved = SettingsStore.SaveTutorial();
                UIFactory.SetButtonLabel(again, saved ? "次から、もう一度出します" : "もう一度出します（保存不可）");
            });
            UIFactory.Place((RectTransform)again.transform, 406, 512, 334, 70);
            // MC-20261231-02: パズルの段階を、前の段階を解かなくても開く（切に戻すと、クリアの記録で決まる元の状態に戻る）
            Button open = null;
            string OpenLabel() => "パズルの段階：" + (SettingsStore.Puzzle.UnlockAll ? "すべて開く" : "解いて順に開く");
            open = UIFactory.Button(panel, PuzzleOpenButtonName, OpenLabel(), 26, Palette.PanelLight, () =>
            {
                SettingsStore.Puzzle.UnlockAll = !SettingsStore.Puzzle.UnlockAll;
                bool saved = SettingsStore.SavePuzzle();
                UIFactory.SetButtonLabel(open, OpenLabel() + (saved ? "" : "（保存不可）"));
            });
            UIFactory.Place((RectTransform)open.transform, 160, 598, 580, 70);
            var close = UIFactory.Button(panel, "Close", "閉じる", 28, Palette.Danger, () => UnityEngine.Object.Destroy(panel.parent.gameObject));
            UIFactory.Place((RectTransform)close.transform, 300, 706, 300, 80);
            return panel;
        }
    }

    public static class HowToPanel
    {
        static readonly string[] Pages =
        {
            "<b>勝利条件</b>\n\n相手のライフ（初期20）を0にすれば勝ち。山札が空のときにカードを引こうとすると負けになります。\n\nタイトルの「対戦開始」で、自分とCPUのデッキを選びます。「デッキ編集」では、40〜60枚で自分のデッキを作れます。同じカードは4枚までです。\n\n最初の手札は5枚。マリガンで引き直すカードを選べます。先攻は最初のターンだけカードを引きません。後攻は、自分の最初のターンのはじめに、カードを追加でもう1枚引きます。",
            "<b>チャージとエネルギー</b>\n\n通常は自分のターンに1回、手札を1枚「チャージ」すると、そのターンから使えるエネルギーになります。複合属性のカードは、どの属性でチャージするか選びます。\n\nカードを使うには、コストぶんのエネルギーを使います。火のカードなら火を1枚以上、火と風のカードなら火と風をそれぞれ1枚以上使います。無属性のカードには属性の条件がありません。\n\nエネルギーは毎ターン使い直せます。",
            "<b>属性（7つ）</b>\n\nカードの属性は、カード詳細の種別の行で確認できます。\n\n火：燃やして、一気に決める\n水：流して、長く戦う\n風：巡らせて、手数を増やす\n土：支えて、蓄えて、崩れない\n光：照らして、結んで、全体を押し上げる\n闇：隠して、払って、相手の計算を崩す\n無：属性の条件が無く、どのエネルギーでも使える。残響は生まれない",
            "<b>残響と反応</b>\n\n無以外の属性でチャージすると、その属性の「残響」が1個生まれます。残響は合計6個まで。あふれるときは、消す残響を選びます。\n\n残響が2個たまったら「反応を宣言」を選んでみましょう。同じ属性でも違う属性でも、2個の組み合わせで効果が変わります。\n\n「反応と連動して使う」なら、使うカードの属性と残響1個を組み合わせて反応を起こせます。\n\n反応は自分のターンだけ起こせます。相手は割り込めません。",
            "<b>境界融合</b>\n\n反応を起こすと融合度が上がり、境界融合が進みます。段階は4つです。\n\n" + StageLines() + "\n「交錯」で選んだ融合カードは手札に加わります。融合カードはデッキ編集では入れられません。\n\nチュートリアルの対戦は「接触」で止まります。通常の対戦では、すべての段階に進みます。",
            "<b>ユニットと攻撃</b>\n\nユニットは場に出たターンは攻撃できません。次の自分のターンから、相手プレイヤーか相手ユニットを攻撃できます。攻撃したユニットは、そのターンはもう行動できません（行動済み）。\n\nユニット同士は互いの攻撃力ぶんダメージを与え合い、体力が0以下になると破壊されます。\n\n<b>疾風</b>：出たターンから攻撃できる\n<b>攻撃誘引</b>：相手はこの能力を持つユニットを先に攻撃する（隠匿中は無効）",
            "<b>ダメージと効果</b>\n\n<b>貫通</b>：ユニットを攻撃して余ったダメージを相手プレイヤーに与える\n<b>吸収</b>：戦闘で実際に与えたダメージぶん自分のライフを回復する。ライフは20を超えてもよい\n<b>軽減1（恒常）</b>：受けるダメージを毎回1減らす\n<b>吸命</b>：相手にダメージを与え、自分のライフを回復する\n<b>手札破壊</b>：相手の手札を捨てさせる\n<b>登場時／破壊時</b>：場に出た時／破壊された時に効果を発揮する",
            "<b>操作方法</b>\n\n・手札をクリック →「使う」か「チャージ」を選ぶ\n・対象が必要なカードは、赤く光る対象をクリック\n・光っている自分のユニットをクリック → 攻撃対象をクリック\n・右クリック / ESC でキャンセル、ESC でメニュー（降参など）\n・カードにマウスを乗せると右側に詳細を表示\n・やることが終わったら「ターン終了」",
        };

        /// <summary>各ページに対応するチュートリアルのステップ（無いページは null）。</summary>
        static readonly string[] Related =
        {
            "S1", "S1・S2", "S2", "S3・S4", "S5", "S1・S3", null, "S1・S2",
        };

        /// <summary>境界融合の 4 段階の効果（文は Rules.StageEffectText と同じ）。</summary>
        static string StageLines()
        {
            var sb = new System.Text.StringBuilder();
            foreach (var st in Rules.StageOrder) sb.Append("<b>").Append((int)st).Append(" ").Append(Rules.StageName(st)).Append("</b>：").Append(Rules.StageEffectText(st)).Append("\n");
            return sb.ToString();
        }

        /// <summary>ページ数（AutoTest 用）。</summary>
        public static int PageCount { get { return Pages.Length; } }
        /// <summary>ページの本文（AutoTest と配置の確認用）。</summary>
        public static string PageText(int i) { return Pages[i]; }

        /// <summary>toTutorial なら、最初のページに「はじめての方はチュートリアルへ」を出す（タイトルから開いたとき）。</summary>
        public static void Show(RectTransform parent, bool toTutorial = false)
        {
            var root = Modal(parent, "HowTo", 1200, 760);
            int page = 0;
            var body = UIFactory.Text(root, "Body", "", 30, Palette.Text, TextAnchor.UpperLeft);
            UIFactory.Place(body.rectTransform, 60, 40, 1080, 530);
            body.resizeTextForBestFit = true; body.resizeTextMinSize = 20; body.resizeTextMaxSize = 30;
            var related = UIFactory.Text(root, "Related", "", 22, Palette.Accent, TextAnchor.MiddleLeft);
            UIFactory.Place(related.rectTransform, 60, 578, 560, 44);
            var tut = UIFactory.Button(root, "ToTutorial", "はじめての方はチュートリアルへ", 24, new Color(0.20f, 0.55f, 0.32f), () => ScreenRouter.ShowTutorial());
            UIFactory.Place((RectTransform)tut.transform, 700, 574, 440, 54);
            var list = UIFactory.Button(root, "Reactions", "反応21種の一覧", 24, new Color(0.45f, 0.30f, 0.70f), () => ShowReactions(parent));
            UIFactory.Place((RectTransform)list.transform, 700, 574, 440, 54);
            var pageText = UIFactory.Text(root, "Page", "", 24, Palette.TextDim);
            UIFactory.Place(pageText.rectTransform, 500, 640, 200, 60);
            UnityAction refresh = () => { body.text = Pages[page]; pageText.text = (page + 1) + " / " + Pages.Length;
                related.text = Related[page] != null ? "→ チュートリアルの " + Related[page] + " で体験できます" : "";
                tut.gameObject.SetActive(toTutorial && page == 0); list.gameObject.SetActive(page == ReactionPage); };
            var prev = UIFactory.Button(root, "Prev", "前へ", 26, Palette.PanelLight, () => { page = Mathf.Max(0, page - 1); refresh(); });
            UIFactory.Place((RectTransform)prev.transform, 280, 640, 200, 64);
            var next = UIFactory.Button(root, "Next", "次へ", 26, Palette.Button, () => { page = Mathf.Min(Pages.Length - 1, page + 1); refresh(); });
            UIFactory.Place((RectTransform)next.transform, 720, 640, 200, 64);
            var close = UIFactory.Button(root, "Close", "閉じる", 24, Palette.Danger, () => UnityEngine.Object.Destroy(root.parent.gameObject));
            UIFactory.Place((RectTransform)close.transform, 1000, 640, 160, 64);
            refresh();
        }

        /// <summary>「残響と反応」のページ（0 始まり）。</summary>
        const int ReactionPage = 3;

        /// <summary>反応 21 種の一覧（属性の表示順）。チュートリアルで体験した反応には印を付ける。</summary>
        public static RectTransform ShowReactions(RectTransform parent)
        {
            var root = Modal(parent, "ReactionList", 1500, 980);
            var head = UIFactory.Text(root, "Head", "反応21種の一覧", 34, Palette.Accent, TextAnchor.MiddleCenter, FontStyle.Bold);
            UIFactory.Place(head.rectTransform, 0, 10, 1500, 50);
            var note = UIFactory.Text(root, "Note", "残響2個、または カードの属性1つ＋残響1個 で起こせます。特に記載がなければ、そのターン中だけ続きます。★＝チュートリアルで体験した反応", 18, Palette.TextDim);
            UIFactory.Place(note.rectTransform, 40, 58, 1420, 30);
            var done = new List<string>();
            var p = SettingsStore.Tutorial;
            if (p.StatusOf(3) == TutorialStepStatus.Done) done.Add("fire_light");
            if (p.StatusOf(4) == TutorialStepStatus.Done) done.Add("fire_water");
            if (p.StatusOf(5) == TutorialStepStatus.Done) done.Add("wind_earth");
            float y = 94;
            const float rowH = 37;
            int n = 0;
            for (int i = 0; i < Rules.NonNeutralColors.Count; i++)
                for (int j = i; j < Rules.NonNeutralColors.Count; j++)
                {
                    var r = Reactions.Get(Rules.NonNeutralColors[i], Rules.NonNeutralColors[j]);
                    if (r == null) continue;
                    var row = UIFactory.Image(root, "Row" + n, new Color(1, 1, 1, n % 2 == 0 ? 0.05f : 0.10f), null);
                    UIFactory.Place(row.rectTransform, 30, y, 1440, rowH - 2);
                    var name = UIFactory.Text(row.transform, "Name", (done.Contains(r.Id) ? "★ " : "") + Rules.ColorName(Rules.NonNeutralColors[i]) + "＋" + Rules.ColorName(Rules.NonNeutralColors[j]) + "　" + r.Name, 19, Color.white, TextAnchor.MiddleLeft, FontStyle.Bold);
                    UIFactory.Place(name.rectTransform, 12, 0, 330, rowH - 2);
                    var text = UIFactory.Text(row.transform, "Text", Rules.ReactionEffectText(r), 17, Palette.Text, TextAnchor.MiddleLeft);
                    UIFactory.Place(text.rectTransform, 350, 0, 1080, rowH - 2);
                    text.resizeTextForBestFit = true; text.resizeTextMinSize = 11; text.resizeTextMaxSize = 17;
                    y += rowH; n++;
                }
            var close = UIFactory.Button(root, "Close", "閉じる", 26, Palette.Danger, () => UnityEngine.Object.Destroy(root.parent.gameObject));
            UIFactory.Place((RectTransform)close.transform, 640, 896, 220, 64);
            return root;
        }

        public static RectTransform Modal(RectTransform parent, string name, float w, float h)
        {
            var shade = UIFactory.Image(parent, name + "Shade", new Color(0, 0, 0, 0.7f), null, true);
            UIFactory.Stretch(shade.rectTransform);
            var panel = UIFactory.Panel(shade.transform, name, new Color(0.10f, 0.11f, 0.17f, 0.98f));
            UIFactory.Center(panel.rectTransform, w, h);
            UIFactory.AddOutline(panel, Palette.Accent, 2f);
            var rt = panel.rectTransform;
            return rt;
        }
    }

    public static class CreditsPanel
    {
        /// <summary>開いたクレジットの部品（AutoTest が本文・スクロール・閉じる処理に届くように。PROPOSAL_v0.7b §9 B-AT-1）。</summary>
        public sealed class Handle
        {
            /// <summary>モーダル全体（影。Destroy すると閉じる）。</summary>
            public GameObject Root;
            public List<Text> Parts;
            public Text Body => Parts[0];
            public ScrollRect Scroll;
            public RectTransform Viewport;
            public RectTransform Content;
            public Button Close;
            /// <summary>表示している本文（Resources/Credits.txt。無ければ代わりの文）。</summary>
            public string Source;
            public bool IsOpen { get { return Root != null; } }
        }

        /// <summary>最後に開いたクレジット（タイトルのボタンから開いたときに AutoTest が参照する）。</summary>
        public static Handle Last { get; private set; }

        public static Handle Show(RectTransform parent)
        {
            var root = HowToPanel.Modal(parent, "Credits", 1300, 860);
            var title = UIFactory.Text(root, "Title", "クレジット", 40, Palette.Accent, TextAnchor.MiddleCenter, FontStyle.Bold);
            UIFactory.Place(title.rectTransform, 0, 20, 1300, 60);
            var asset = Resources.Load<TextAsset>("Credits");
            string text = asset != null && !string.IsNullOrEmpty(asset.text) ? asset.text : "Credits.txt が見つかりません";

            var viewport = UIFactory.Rect(root, "Viewport");
            UIFactory.Place(viewport, 40, 90, 1220, 660);
            viewport.gameObject.AddComponent<RectMask2D>();
            var vimg = viewport.gameObject.AddComponent<Image>(); vimg.color = new Color(0, 0, 0, 0.25f);
            var content = UIFactory.Rect(viewport, "Content");
            content.anchorMin = new Vector2(0, 1); content.anchorMax = new Vector2(1, 1); content.pivot = new Vector2(0.5f, 1);
            content.offsetMin = new Vector2(16, 0); content.offsetMax = new Vector2(-16, 0);
            // uGUI の 1 メッシュあたりの頂点数制限を超えないよう、行の境目で分ける。
            const int maxChars = 8000;
            var parts = new List<Text>();
            for (int start = 0; start < text.Length;)
            {
                int end = Math.Min(start + maxChars, text.Length);
                if (end < text.Length)
                {
                    int newline = text.LastIndexOf('\n', end - 1, end - start);
                    if (newline >= start) end = newline + 1;
                }
                var part = UIFactory.Text(content, "Text", text.Substring(start, end - start), 22, Palette.Text, TextAnchor.UpperLeft);
                part.supportRichText = false;
                parts.Add(part);
                start = end;
            }
            var vl = content.gameObject.AddComponent<VerticalLayoutGroup>();
            vl.childControlHeight = true; vl.childControlWidth = true; vl.childForceExpandHeight = false;
            vl.padding = new RectOffset(0, 0, 12, 12);
            content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            var sr = viewport.parent.gameObject.AddComponent<ScrollRect>();
            sr.viewport = viewport; sr.content = content; sr.horizontal = false; sr.scrollSensitivity = 40; sr.movementType = ScrollRect.MovementType.Clamped;

            var close = UIFactory.Button(root, "Close", "閉じる", 26, Palette.Danger, () => UnityEngine.Object.Destroy(root.parent.gameObject));
            UIFactory.Place((RectTransform)close.transform, 550, 770, 200, 64);

            var h = new Handle { Root = root.parent.gameObject, Parts = parts, Scroll = sr, Viewport = viewport, Content = content, Close = close, Source = text };
            Last = h;
            return h;
        }
    }

    public static class ResultPanel
    {
        /// <summary>
        /// 結果画面。back は戻り先（タイトル以外のとき）のボタン、backLabel はその文言。
        /// 準備画面から来たときは「デッキを変えて対戦」（前回の選択のまま準備画面へ: review_C S-7）。
        /// </summary>
        public static void Show(RectTransform overlay, GameState s, UnityAction rematch, UnityAction title, UnityAction back = null, string matchInfo = null, string backLabel = null)
        {
            float h = back != null ? 640 : 560;
            var root = HowToPanel.Modal(overlay, "Result", 900, h);
            string head; Color c;
            if (s.Winner == BattleScreen.Human) { head = "勝利！"; c = Palette.Accent; }
            else if (s.Winner == BattleScreen.Cpu) { head = "敗北…"; c = new Color(0.6f, 0.65f, 0.9f); }
            else { head = "引き分け"; c = Palette.Text; }
            // MC-20261215-10: 勝敗が一目で分かる演出（見出しの後ろの光、パネルの拡大表示、見出しの脈動）。入力は止めない
            var glow = UIFactory.Image(root, "HeadGlow", new Color(c.r, c.g, c.b, 0.30f), SpriteFactory.Circle);
            UIFactory.Place(glow.rectTransform, 150, 10, 600, 170);
            var t = UIFactory.Text(root, "Head", head, 96, c, TextAnchor.MiddleCenter, FontStyle.Bold);
            UIFactory.Place(t.rectTransform, 0, 20, 900, 150);
            UIFactory.AddOutline(t, Color.black, 3f);
            if (CoroutineHost.Instance != null) CoroutineHost.Start(Reveal(root, t.rectTransform, glow, s.Winner == BattleScreen.Human));
            var me = s.Players[BattleScreen.Human];
            string info = GameEngine.ReasonText(s.OverReason) + "\n\n" +
                "ターン数：" + s.PlayerTurnOf(BattleScreen.Human) + "　／　あなたが与えたダメージ：" + me.DamageDealt + "\n" +
                (matchInfo != null ? matchInfo + "\n" : "") +
                "seed：" + s.Seed;
            var body = UIFactory.Text(root, "Info", info, 26, Palette.Text);
            body.supportRichText = false;
            UIFactory.Place(body.rectTransform, 40, 170, 820, 230);
            var b1 = UIFactory.Button(root, "Rematch", "もう一度（同じデッキ・同じ相手）", 24, Palette.Button, rematch);
            if (back == null)
            {
                UIFactory.Place((RectTransform)b1.transform, 60, 430, 400, 80);
                UIFactory.ApplyButtonArt(b1);
                var b2 = UIFactory.Button(root, "Title", "タイトルへ", 26, Palette.PanelLight, title);
                UIFactory.Place((RectTransform)b2.transform, 480, 430, 360, 80);
            }
            else
            {
                // 2 段: 上段 = もう一度（幅広）、下段 = 戻り先 / タイトルへ
                UIFactory.Place((RectTransform)b1.transform, 150, 420, 600, 76);
                UIFactory.ApplyButtonArt(b1);
                var b3 = UIFactory.Button(root, "Back", backLabel ?? "デッキ一覧へ", 26, Palette.Button, back);
                UIFactory.Place((RectTransform)b3.transform, 150, 520, 290, 76);
                var b2 = UIFactory.Button(root, "Title", "タイトルへ", 26, Palette.PanelLight, title);
                UIFactory.Place((RectTransform)b2.transform, 460, 520, 290, 76);
            }
        }

        /// <summary>結果パネルの登場（拡大）と見出しの演出（勝ちは大きく弾み、負けは沈む）。光は 3 秒脈動する。</summary>
        static IEnumerator Reveal(RectTransform panel, RectTransform head, Image glow, bool win)
        {
            var shade = panel != null ? panel.parent : null;
            var g = shade != null ? shade.gameObject.AddComponent<CanvasGroup>() : null;
            float d = PresentationTiming.ResultReveal;
            yield return Tweener.Run(d, k =>
            {
                float e = Tweener.EaseOut(k);
                if (g != null) g.alpha = k;
                if (panel != null) panel.localScale = Vector3.one * Mathf.LerpUnclamped(0.75f, 1f, e);
                if (head != null && win) head.localScale = Vector3.one * Mathf.LerpUnclamped(1.6f, 1f, e);
                if (head != null && !win) head.anchoredPosition = new Vector2(0, -20 - 30f * (1 - e));
            });
            float t = 0;
            while (glow != null && t < 3f)
            {
                t += Time.unscaledDeltaTime;
                var col = glow.color;
                glow.color = new Color(col.r, col.g, col.b, 0.22f + 0.12f * Mathf.Sin(t * 4f));
                yield return null;
            }
        }
    }

    /// <summary>
    /// MC-20261215-10: 画面遷移の基本演出（暗転から明ける）。最前面の専用キャンバスに幕を置き、明けるまで（PresentationTiming.ScreenFadeIn）
    /// クリックを幕で受け止めて、遷移中にボタンが二重に押されないようにする。画面の生成は同期のまま（ScreenRouter の戻り値・AutoTest に影響しない）。
    /// </summary>
    public static class ScreenFader
    {
        static CanvasGroup group;
        static Coroutine running;
        /// <summary>幕が出ている（遷移中）。</summary>
        public static bool Busy { get; private set; }

        static void Ensure()
        {
            if (group != null) return;
            var canvas = UIFactory.Canvas("FadeCanvas", 1000);
            var curtain = UIFactory.Image(canvas.transform, "Curtain", Color.black, null, true);
            UIFactory.Stretch(curtain.rectTransform);
            group = curtain.gameObject.AddComponent<CanvasGroup>();
            group.alpha = 0;
            curtain.gameObject.SetActive(false);
        }

        public static void FadeIn()
        {
            if (CoroutineHost.Instance == null) return;
            Ensure();
            if (running != null) CoroutineHost.Instance.StopCoroutine(running);
            running = CoroutineHost.Start(Run());
        }

        static IEnumerator Run()
        {
            Busy = true;
            group.gameObject.SetActive(true);
            group.blocksRaycasts = true;
            group.alpha = PresentationTiming.ScreenFadeStartAlpha;
            yield return Tweener.Fade(group, PresentationTiming.ScreenFadeStartAlpha, 0f, PresentationTiming.ScreenFadeIn);
            group.blocksRaycasts = false;
            group.gameObject.SetActive(false);
            Busy = false;
            running = null;
        }
    }

    /// <summary>ESC メニュー（続ける / 降参 / タイトルへ）。</summary>
    public sealed class EscMenu : MonoBehaviour
    {
        GameObject panel;
        BattleScreen owner;

        public static EscMenu Create(RectTransform overlay, BattleScreen owner)
        {
            var host = UIFactory.Rect(overlay, "EscMenuHost");
            UIFactory.Stretch(host);
            var m = host.gameObject.AddComponent<EscMenu>();
            m.owner = owner;
            var root = HowToPanel.Modal(host, "EscMenu", 520, 420);
            m.panel = root.parent.gameObject;
            var t = UIFactory.Text(root, "Title", "メニュー", 38, Palette.Accent, TextAnchor.MiddleCenter, FontStyle.Bold);
            UIFactory.Place(t.rectTransform, 0, 20, 520, 60);
            var b1 = UIFactory.Button(root, "Resume", "続ける", 28, Palette.Button, () => m.Toggle());
            UIFactory.Place((RectTransform)b1.transform, 90, 100, 340, 72);
            // 固定局面に降参は無い（MC-20261223-07）。代わりに最初からやり直す
            var b2 = owner.InPuzzle
                ? UIFactory.Button(root, "Restart", "最初からやり直す", 28, Palette.Button, () => owner.RestartPuzzle())
                : owner.IsTutorialScenario
                ? UIFactory.Button(root, "Restart", "最初からやり直す", 28, Palette.Button, () => ScreenRouter.StartTutorial(owner.TutorialStepNumber))
                : UIFactory.Button(root, "Concede", "降参する", 28, Palette.Danger, () => { m.Toggle(); owner.Concede(); });
            UIFactory.Place((RectTransform)b2.transform, 90, 190, 340, 72);
            var b3 = UIFactory.Button(root, "Title", ScreenRouter.BackLabel(ScreenRouter.Return), 28, Palette.PanelLight, () => ScreenRouter.GoBack());
            UIFactory.Place((RectTransform)b3.transform, 90, 280, 340, 72);
            m.panel.SetActive(false);
            return m;
        }

        public bool IsOpen { get { return panel != null && panel.activeSelf; } }

        public void Toggle()
        {
            if (panel == null) return;
            panel.SetActive(!panel.activeSelf);
            panel.transform.parent.SetAsLastSibling();
        }
    }

    // ==================================================================== MC-20261223-07: チュートリアルの画面

    /// <summary>チュートリアルの目次（6 ステップ・続きから・飛ばす）と、初戦の前の説明。</summary>
    public sealed class TutorialScreen : MonoBehaviour
    {
        ModalStack modals;
        public ModalStack Modals { get { return modals; } }

        public static TutorialScreen Create(RectTransform stage, bool matchIntro)
        {
            var root = UIFactory.Rect(stage, "TutorialScreen");
            UIFactory.Stretch(root);
            var s = root.gameObject.AddComponent<TutorialScreen>();
            s.modals = ModalStack.Attach(root, () => ScreenRouter.ShowTitle());
            s.Build(root);
            if (matchIntro) s.ShowMatchIntro();
            return s;
        }

        /// <summary>状態の札の文。</summary>
        public static string StatusLabel(TutorialProgress p, int number)
        {
            switch (p.StatusOf(number))
            {
                case TutorialStepStatus.Done: return "完了";
                case TutorialStepStatus.Skipped: return "飛ばした";
                default: return p.Current == number ? "途中" : p.Next == number ? "おすすめ" : "まだ";
            }
        }

        void Build(RectTransform root)
        {
            var p = SettingsStore.Tutorial;
            var bg = UIFactory.Image(root, "Bg", new Color(0.10f, 0.09f, 0.16f), SpriteFactory.Gradient, true);
            UIFactory.Stretch(bg.rectTransform);
            var title = UIFactory.Text(root, "Title", "チュートリアル", 52, Palette.Accent, TextAnchor.MiddleCenter, FontStyle.Bold);
            UIFactory.Place(title.rectTransform, 0, 24, 1920, 70);
            var sub = UIFactory.Text(root, "Sub", p.Complete ? "すべてのステップが終わっています。どのステップも、いつでも練習できます。" : "全6ステップ・約25分。ステップごとに保存するので、途中でやめても続きから始められます。", 24, Palette.TextDim);
            UIFactory.Place(sub.rectTransform, 0, 92, 1920, 40);

            int next = p.Next;
            var cont = UIFactory.Button(root, "Continue", next == 0 ? "すべて完了しました" : (p.Untouched ? "はじめる" : "続きから") + "（S" + next + " " + TutorialSteps.Get(next).Title + "）", 30, new Color(0.20f, 0.55f, 0.32f), () => Open(next));
            UIFactory.Place((RectTransform)cont.transform, 510, 146, 900, 76);
            UIFactory.SetInteractable(cont, next != 0);

            float y = 244;
            foreach (var step in TutorialSteps.All)
            {
                int n = step.Number;
                var status = p.StatusOf(n);
                var row = UIFactory.Panel(root, "Step" + n, n == next ? new Color(0.20f, 0.24f, 0.36f, 0.95f) : Palette.Panel);
                UIFactory.Place(row.rectTransform, 210, y, 1500, 102);
                if (n == next) UIFactory.AddOutline(row, Palette.Accent, 2f);
                var no = UIFactory.Text(row.transform, "No", "S" + n, 34, Palette.Accent, TextAnchor.MiddleCenter, FontStyle.Bold);
                UIFactory.Place(no.rectTransform, 14, 0, 80, 102);
                var t = UIFactory.Text(row.transform, "Title", step.Title, 28, Palette.Text, TextAnchor.MiddleLeft, FontStyle.Bold);
                UIFactory.Place(t.rectTransform, 110, 10, 640, 42);
                var l = UIFactory.Text(row.transform, "Learn", "覚えること：" + step.Learn + "　／　" + step.Minutes, 20, Palette.TextDim, TextAnchor.MiddleLeft);
                UIFactory.Place(l.rectTransform, 110, 54, 760, 36);
                var st = UIFactory.Text(row.transform, "Status", StatusLabel(p, n), 24, status == TutorialStepStatus.Done ? Palette.Highlight : n == next ? Palette.Accent : Palette.TextDim, TextAnchor.MiddleCenter, FontStyle.Bold);
                UIFactory.Place(st.rectTransform, 880, 0, 150, 102);
                var start = UIFactory.Button(row.transform, "Start", status != TutorialStepStatus.None ? "もう一度" : p.Current == n ? "最初から" : "はじめる", 24, Palette.Button, () => Open(n));
                UIFactory.Place((RectTransform)start.transform, 1040, 18, 190, 66);
                if (status == TutorialStepStatus.None)
                {
                    var skip = UIFactory.Button(row.transform, "Skip", "このステップを飛ばす", 19, Palette.PanelLight, () => { p.Skip(n); SettingsStore.SaveTutorial(); ScreenRouter.ShowTutorial(); });
                    UIFactory.Place((RectTransform)skip.transform, 1246, 18, 236, 66);
                }
                y += 112;
            }

            var all = UIFactory.Button(root, "SkipAll", "チュートリアルをすべて飛ばす", 22, Palette.PanelLight, () =>
                modals.Confirm("すべて飛ばしますか？", "まだのステップをすべて「飛ばした」にします。\nあとでタイトルの「チュートリアル」からいつでも遊べます。",
                    new ModalStack.Choice("やめる", Palette.PanelLight, null, true),
                    new ModalStack.Choice("すべて飛ばす", Palette.Button, () => { p.SkipAll(); SettingsStore.SaveTutorial(); ScreenRouter.ShowTutorial(); })));
            UIFactory.Place((RectTransform)all.transform, 210, 950, 420, 70);
            UIFactory.SetInteractable(all, !p.Complete);
            var back = UIFactory.Button(root, "Back", "タイトルへ戻る", 26, Palette.PanelLight, () => ScreenRouter.ShowTitle());
            UIFactory.Place((RectTransform)back.transform, 1390, 950, 320, 70);
        }

        /// <summary>ステップを開く（初戦は説明を先に出す）。</summary>
        public void Open(int number)
        {
            var step = TutorialSteps.Get(number);
            if (step == null) return;
            if (step.IsMatch) ShowMatchIntro();
            else ScreenRouter.StartTutorial(number);
        }

        /// <summary>初戦の前の説明（デッキ・相手の方針・境界融合の上限・勝利条件）。</summary>
        public void ShowMatchIntro()
        {
            RectTransform p;
            var d = modals.Push("MatchIntro", 1200, 800, out p);
            var head = UIFactory.Text(p, "Head", "S6 " + TutorialSteps.Get(6).Title, 40, Palette.Accent, TextAnchor.MiddleCenter, FontStyle.Bold);
            UIFactory.Place(head.rectTransform, 0, 20, 1200, 60);
            var mine = DeckDefinitions.Get(TutorialSteps.MatchPlayerDeck); var cpu = DeckDefinitions.Get(TutorialSteps.MatchCpuDeck);
            var sb = new System.Text.StringBuilder();
            sb.Append("勝利条件：相手のライフを0にする（山札が引けなくなると負け）\n\n");
            sb.Append("あなた：").Append(mine.Name).Append("（").Append(mine.ColorLabel).Append("）\n");
            sb.Append("CPU（練習）：").Append(cpu.Name).Append("（").Append(cpu.ColorLabel).Append("）\n\n");
            sb.Append("この対戦では、境界融合は「接触」（融合度3）まで進みます。\n\n");
            sb.Append("CPU（練習）の方針\n");
            foreach (var line in TutorialSteps.CpuPolicy) sb.Append("・").Append(line).Append("\n");
            sb.Append("\n勝っても負けても、最後まで対戦すればチュートリアルは完了です。");
            var body = UIFactory.Text(p, "Body", sb.ToString(), 26, Palette.Text, TextAnchor.UpperLeft);
            UIFactory.Place(body.rectTransform, 90, 104, 1020, 560);
            var start = UIFactory.Button(p, "Start", "対戦をはじめる", 30, new Color(0.20f, 0.55f, 0.32f), () => ScreenRouter.StartTutorial(TutorialSteps.Count));
            UIFactory.Place((RectTransform)start.transform, 250, 690, 400, 80);
            var back = UIFactory.Button(p, "Back", "目次へ", 26, Palette.PanelLight, () => d.Close());
            UIFactory.Place((RectTransform)back.transform, 690, 690, 260, 80);
        }
    }

    /// <summary>チュートリアルの結果（固定局面と初戦）。目標に届かなくても「失敗」とは書かない。</summary>
    public static class TutorialResultPanel
    {
        public const string Name = "TutorialResult";

        internal static void Buttons(RectTransform root, float w, float y, params ModalStack.Choice[] choices)
        {
            float gap = 20, bw = (w - 80 - gap * (choices.Length - 1)) / choices.Length;
            for (int i = 0; i < choices.Length; i++)
            {
                var c = choices[i];
                var b = UIFactory.Button(root, "Choice" + i, c.Label, 24, c.Color, () => c.Action());
                UIFactory.Place((RectTransform)b.transform, 40 + i * (bw + gap), y, bw, 80);
            }
        }

        /// <summary>固定局面の結果。points は出す前に局面が終わった解説（無ければ空）。</summary>
        public static void ShowScenario(RectTransform overlay, int step, bool cleared, string text, string points)
        {
            var root = HowToPanel.Modal(overlay, Name, 1100, 520);
            var head = UIFactory.Text(root, "Head", cleared ? "目標達成！" : "目標まであと少し！", 56, cleared ? Palette.Accent : new Color(0.6f, 0.75f, 0.95f), TextAnchor.MiddleCenter, FontStyle.Bold);
            UIFactory.Place(head.rectTransform, 0, 24, 1100, 90);
            UIFactory.AddOutline(head, Color.black, 2f);
            var body = UIFactory.Text(root, "Info", text + (points.Length > 0 ? "\n\nポイント：" + points : ""), 26, Palette.Text, TextAnchor.UpperLeft);
            UIFactory.Place(body.rectTransform, 80, 134, 940, 240);
            body.resizeTextForBestFit = true; body.resizeTextMinSize = 18; body.resizeTextMaxSize = 26;
            void Next() { SettingsStore.Tutorial.Finish(step); SettingsStore.SaveTutorial(); ScreenRouter.TutorialMisses[step] = 0; ScreenRouter.NextTutorial(step); }
            var again = new ModalStack.Choice("もう一度", cleared ? Palette.PanelLight : new Color(0.20f, 0.55f, 0.32f), () => ScreenRouter.StartTutorial(step));
            var next = new ModalStack.Choice(cleared ? "次へ（S" + (step + 1) + "）" : "解説を見て次へ", cleared ? new Color(0.20f, 0.55f, 0.32f) : Palette.Button, Next);
            var menu = new ModalStack.Choice("目次へ", Palette.PanelLight, () => ScreenRouter.ShowTutorial());
            if (cleared) Buttons(root, 1100, 404, next, again, menu);
            else Buttons(root, 1100, 404, again, next, menu);
        }

        /// <summary>初戦の結果。降参のときは完了にしない。</summary>
        public static void ShowMatch(RectTransform overlay, GameState s, int reactions, string review)
        {
            bool conceded = s.OverReason == GameOverReason.Concede, win = s.Winner == BattleScreen.Human;
            var root = HowToPanel.Modal(overlay, Name, 1200, 640);
            string text = conceded ? "対戦を終えました" : win ? "チュートリアル完了！" : "おしかった！ チュートリアルは完了です";
            var head = UIFactory.Text(root, "Head", text, 48, win ? Palette.Accent : new Color(0.6f, 0.75f, 0.95f), TextAnchor.MiddleCenter, FontStyle.Bold);
            UIFactory.Place(head.rectTransform, 0, 24, 1200, 90);
            UIFactory.AddOutline(head, Color.black, 2f);
            var sb = new System.Text.StringBuilder();
            sb.Append(conceded ? "途中で終えたので、まだ完了ではありません。目次の「続きから」で、もう一度始められます。" : win ? "あなたの勝ち：" + GameEngine.ReasonText(s.OverReason) : (s.Winner == BattleScreen.Cpu ? "CPUの勝ち：" : "引き分け：") + GameEngine.ReasonText(s.OverReason)).Append("\n\n");
            sb.Append("ターン数：").Append(s.PlayerTurnOf(BattleScreen.Human)).Append("　／　この対戦で使った反応：").Append(reactions).Append("回\n");
            sb.Append("到達した段階：").Append(s.Stage == FusionStage.None ? "まだ接触の前" : Rules.StageName(s.Stage)).Append("（融合度 ").Append(s.FusionGauge).Append("）\n");
            if (!win && !conceded) sb.Append("\n振り返りのヒント：").Append(review).Append("\n");
            sb.Append("\n通常の対戦では、境界融合が「交錯」より先の段階にも進みます。");
            var body = UIFactory.Text(root, "Info", sb.ToString(), 26, Palette.Text, TextAnchor.UpperLeft);
            UIFactory.Place(body.rectTransform, 80, 134, 1040, 350);
            var again = new ModalStack.Choice("もう一度初戦をする", Palette.Button, () => ScreenRouter.StartTutorial(TutorialSteps.Count));
            var setup = new ModalStack.Choice("対戦の準備へ", new Color(0.20f, 0.55f, 0.32f), () => ScreenRouter.ShowBattleSetup(null, ReturnTo.Title));
            var menu = new ModalStack.Choice("目次へ", Palette.PanelLight, () => ScreenRouter.ShowTutorial());
            var title = new ModalStack.Choice("タイトルへ", Palette.PanelLight, () => ScreenRouter.ShowTitle());
            if (win) Buttons(root, 1200, 520, setup, again, menu, title);
            else Buttons(root, 1200, 520, again, setup, menu, title);
        }
    }

    // ==================================================================== MC-20261231-02: 固定局面（パズル）の画面

    /// <summary>問題を選ぶ画面（4 段階 × 3 問。段階の解放状態とクリアの記録）。</summary>
    public sealed class PuzzleScreen : MonoBehaviour
    {
        public static PuzzleScreen Create(RectTransform stage)
        {
            var root = UIFactory.Rect(stage, "PuzzleScreen");
            UIFactory.Stretch(root);
            var s = root.gameObject.AddComponent<PuzzleScreen>();
            ModalStack.Attach(root, () => ScreenRouter.ShowTitle()); // ESC でタイトルへ
            s.Build(root);
            return s;
        }

        /// <summary>記録の札の文。</summary>
        public static string StatusLabel(PuzzleStatus s)
        {
            return s == PuzzleStatus.ClearNoHint ? "ヒントなしでクリア" : s == PuzzleStatus.Clear ? "クリア" : "未クリア";
        }

        void Build(RectTransform root)
        {
            var p = SettingsStore.Puzzle;
            var bg = UIFactory.Image(root, "Bg", new Color(0.10f, 0.09f, 0.16f), SpriteFactory.Gradient, true);
            UIFactory.Stretch(bg.rectTransform);
            var title = UIFactory.Text(root, "Title", "パズル", 52, Palette.Accent, TextAnchor.MiddleCenter, FontStyle.Bold);
            UIFactory.Place(title.rectTransform, 0, 20, 1920, 70);
            var sub = UIFactory.Text(root, "Sub", "決まった盤面から、1ターンで目標を達成しましょう。何度でもやり直せます。"
                + (SettingsStore.Tutorial.Complete ? "" : "\nチャージや反応がはじめてなら、先に「チュートリアル」がおすすめです。"), 24, Palette.TextDim);
            UIFactory.Place(sub.rectTransform, 0, 88, 1920, 66);

            for (int level = 1; level <= Puzzles.LevelCount; level++)
            {
                bool open = p.IsOpen(level);
                var row = UIFactory.Panel(root, "Level" + level, open ? Palette.Panel : new Color(0.08f, 0.09f, 0.12f, 0.95f));
                UIFactory.Place(row.rectTransform, 160, 164 + (level - 1) * 200, 1600, 188);
                var name = UIFactory.Text(row.transform, "Name", Puzzles.LevelName(level), 40, open ? Palette.Accent : Palette.TextDim, TextAnchor.MiddleCenter, FontStyle.Bold);
                UIFactory.Place(name.rectTransform, 10, 24, 220, 60);
                var state = UIFactory.Text(row.transform, "State", open ? "クリア " + p.ClearedIn(level) + "／" + Puzzles.PerLevel
                    : Puzzles.LevelName(level - 1) + "を" + Puzzles.NeededToUnlock + "問解くと\n開きます（あと" + (Puzzles.NeededToUnlock - p.ClearedIn(level - 1)) + "問）", open ? 24 : 20, Palette.TextDim);
                UIFactory.Place(state.rectTransform, 10, 92, 220, 60);
                var list = Puzzles.OfLevel(level);
                for (int i = 0; i < list.Count; i++)
                {
                    var sc = list[i];
                    var st = p.StatusOf(sc.Id);
                    var b = UIFactory.Button(row.transform, sc.Label, "", 24, open ? Palette.Button : Palette.ButtonDisabled, () => ScreenRouter.StartPuzzle(sc));
                    UIFactory.Place((RectTransform)b.transform, 244 + i * 450, 16, 436, 156);
                    UIFactory.SetInteractable(b, open);
                    var t = UIFactory.Text(b.transform, "Name", sc.Label + (open ? "　" + sc.Title : "　？？？"), 28, open ? Palette.Text : Palette.TextDim, TextAnchor.MiddleCenter, FontStyle.Bold);
                    UIFactory.Place(t.rectTransform, 10, 14, 416, 44);
                    var g = UIFactory.Text(b.transform, "Goal", sc.Goal == PuzzleGoal.LifeZero ? "とどめ" : "制圧", 22, open ? Palette.Text : Palette.TextDim);
                    UIFactory.Place(g.rectTransform, 10, 60, 416, 34);
                    var c = UIFactory.Text(b.transform, "Status", open || st != PuzzleStatus.None ? StatusLabel(st) : "まだ開いていません", 22,
                        st == PuzzleStatus.ClearNoHint ? Palette.Accent : st == PuzzleStatus.Clear ? Palette.Highlight : open ? Palette.Text : Palette.TextDim, TextAnchor.MiddleCenter, FontStyle.Bold);
                    UIFactory.Place(c.rectTransform, 10, 102, 416, 36);
                }
            }

            var note = UIFactory.Text(root, "Note", "とどめ＝相手のライフを0にする　／　制圧＝相手を全滅させ、最初からいる味方を全員残す", 22, Palette.TextDim, TextAnchor.MiddleLeft);
            UIFactory.Place(note.rectTransform, 170, 978, 1200, 60);
            var back = UIFactory.Button(root, "Back", "タイトルへ戻る", 26, Palette.PanelLight, () => ScreenRouter.ShowTitle());
            UIFactory.Place((RectTransform)back.transform, 1440, 976, 320, 70);
        }
    }

    /// <summary>パズルの結果（解けた・届かなかった）。opened は、この 1 問で新しく開いた段階（無ければ 0）。</summary>
    public static class PuzzleResultPanel
    {
        public const string Name = "PuzzleResult";

        public static void Show(RectTransform overlay, PuzzleSession session, int opened, bool saved)
        {
            var sc = session.Scenario;
            bool cleared = session.Outcome == PuzzleOutcome.Cleared;
            var root = HowToPanel.Modal(overlay, Name, 1100, 520);
            var head = UIFactory.Text(root, "Head", cleared ? "クリア！" : "目標まであと少し！", 56, cleared ? Palette.Accent : new Color(0.6f, 0.75f, 0.95f), TextAnchor.MiddleCenter, FontStyle.Bold);
            UIFactory.Place(head.rectTransform, 0, 24, 1100, 90);
            UIFactory.AddOutline(head, Color.black, 2f);
            var name = UIFactory.Text(root, "Name", sc.Label + "「" + sc.Title + "」" + (cleared && session.HintLevel == 0 ? "　ヒントなしでクリア" : ""), 26, Palette.TextDim);
            UIFactory.Place(name.rectTransform, 0, 112, 1100, 40);
            string text = session.ResultText;
            if (opened > 0) text += "\n\n「" + Puzzles.LevelName(opened) + "」の問題が開きました！";
            if (cleared && !saved) text += "\n\n（記録を保存できませんでした。このゲームを閉じるまでは覚えています）";
            var body = UIFactory.Text(root, "Info", text, 26, Palette.Text, TextAnchor.UpperLeft);
            UIFactory.Place(body.rectTransform, 80, 172, 940, 210);
            body.resizeTextForBestFit = true; body.resizeTextMinSize = 18; body.resizeTextMaxSize = 26;

            var green = new Color(0.20f, 0.55f, 0.32f);
            var after = Puzzles.After(sc);
            var choices = new List<ModalStack.Choice>();
            if (cleared && after != null && SettingsStore.Puzzle.IsOpen(after.Level))
                choices.Add(new ModalStack.Choice("次の問題へ（" + after.Label + "）", green, () => ScreenRouter.StartPuzzle(after)));
            choices.Add(new ModalStack.Choice(cleared ? "もう一度" : "最初から", cleared ? Palette.PanelLight : green, () => ScreenRouter.StartPuzzle(sc, cleared ? 0 : session.HintLevel, true)));
            if (!cleared) choices.Add(new ModalStack.Choice("ヒントを見て最初から", Palette.Button, () => ScreenRouter.StartPuzzle(sc, session.HintLevel + 1, true, true)));
            choices.Add(new ModalStack.Choice("問題を選ぶ", Palette.PanelLight, () => ScreenRouter.ShowPuzzles()));
            TutorialResultPanel.Buttons(root, 1100, 404, choices.ToArray());
        }
    }
}
