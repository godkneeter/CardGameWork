using System;
using System.Collections;
using System.Collections.Generic;
using MiraesChronicle.AI;
using MiraesChronicle.Core;
using MiraesChronicle.Core.Interaction;
using MiraesChronicle.Core.Presentation;
using MiraesChronicle.Core.Puzzle;
using MiraesChronicle.Core.Tutorial;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using EventType = MiraesChronicle.Core.EventType;

namespace MiraesChronicle.View
{
    /// <summary>プレイヤー（リーダー）表示のクリック受け付け。</summary>
    public sealed class LeaderClick : MonoBehaviour, IPointerClickHandler
    {
        public int Player;
        public Action<int, PointerEventData> Clicked;
        public void OnPointerClick(PointerEventData e) { if (Clicked != null) Clicked(Player, e); }
    }

    /// <summary>MC-20261223-07: マウスを乗せた／外したことの受け付け（クリックは同じ物の LeaderClick が受ける）。</summary>
    public sealed class HoverArea : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        public Action<bool> Changed;
        public void OnPointerEnter(PointerEventData e) { if (Changed != null) Changed(true); }
        public void OnPointerExit(PointerEventData e) { if (Changed != null) Changed(false); }
    }

    /// <summary>MC-20261217-06: 対戦ログの 1 行（結び付いたカードの ID。null ならクリックしても何もしない）。</summary>
    public sealed class LogRowLink : MonoBehaviour, IPointerClickHandler
    {
        public string DefId;
        public Action<LogRowLink> Clicked;
        public void OnPointerClick(PointerEventData e)
        {
            if (e.button == PointerEventData.InputButton.Left && !e.dragging && Clicked != null) Clicked(this);
        }
    }

    /// <summary>
    /// 対戦画面。GameController（進行・入力）と BoardView（描画）を兼ねる。
    /// 描画は BoardMirror（イベントから組み立てた盤面）だけを見る。
    /// </summary>
    public sealed partial class BattleScreen : MonoBehaviour
    {
        public const int Human = 0, Cpu = 1;
        // MC-20261215-10: 配置は全属性共通の固定座標（Core の BattleLayout）。盤面画像を差し替えても配置は動かない
        const float BoardX = BattleLayout.LaneX, BoardW = BattleLayout.LaneW;

        // 進行
        GameEngine engine;
        InteractionStateMachine ism;
        CpuPlayer cpu;
        CpuPlayer autoHuman;
        /// <summary>MC-20261223-02: この対戦の CPU の強さ（自動対戦 AutoPlay では使わず、従来の CPU どうしで進める）。</summary>
        public CpuLevel Level { get; private set; }
        /// <summary>実際に対戦している CPU の段階（AutoTest 用。対戦が始まる前・自動対戦では null）。</summary>
        public CpuLevel? ActiveCpuLevel { get { return cpu != null ? cpu.Level : null; } }
        BoardMirror mirror;
        /// <summary>レイアウト構築前に確定し、フィールド画像と戦闘BGMで共有する舞台属性。</summary>
        public CardColor? FieldColor { get; private set; }
        GameAction? pending;
        bool playing;
        DeckSpec playerDeck, cpuDeck;
        public DeckSpec PlayerDeck { get { return playerDeck; } }
        public DeckSpec CpuDeck { get { return cpuDeck; } }
        int seed;
        public bool AutoPlay;
        public Action<BattleScreen> OnGameFinished;
        public GameState FinalState { get { return engine != null ? engine.State : null; } }
        public float CpuDelay = CpuPacing.ThinkNormal;
        /// <summary>MC-20261217-06: CPU の所作の後に間を入れるか（AutoTest と自動対戦では入れない）。</summary>
        public bool CpuPacingEnabled { get { return !AutoPlay && !AutoTestRunner.Active; } }
        /// <summary>MC-20261217-06: 直前に入れた CPU の所作の後の間（秒。AutoTest の記録用）。</summary>
        public float LastCpuPause { get; private set; }

        // v0.8 新しい仕組みが画面で起きた回数（AutoTest の report 用: review_C T-2）
        public int CountDiscarded { get; private set; }
        public int CountReduced { get; private set; }
        public int CountDrainPlayed { get; private set; }
        public int CountFizzled { get; private set; }
        /// <summary>エネルギー欄のチップの幅（最後に作ったもの。計算上の値。AutoTest の記録用）。</summary>
        public float LastEnergyChipWidth { get; private set; }
        /// <summary>エネルギー欄の中身の合計幅（最後に作ったもの。計算上の値なので、判定には MeasureEnergyRow の実測を使う）。</summary>
        public float LastEnergyRowWidth { get; private set; }
        public const float BoardWidth = BoardW;
        /// <summary>エネルギー欄で属性名を出す最小のチップ幅（2 桁の「闇 10/12」でもアイコンに重ならない幅: review_C E-c）。</summary>
        public const float EnergyNameMinChipW = 116;
        /// <summary>AutoTest 用: true の間、次の行動の前で進行を止める（PausedAtCheckpoint が true になる）。</summary>
        public bool TestPaused;
        public bool PausedAtCheckpoint { get; private set; }

        // 描画
        RectTransform stage, overlay, modal;
        Vector2 oppLeaderPos, myLeaderPos;
        bool logDirty;
        readonly Dictionary<RectTransform, string> energySig = new Dictionary<RectTransform, string>();
        RectTransform oppHandRow, myHandRow, oppBattleRow, myBattleRow, oppEnergyRow, myEnergyRow;
        HorizontalLayoutGroup myHandLayout;
        Image oppLeaderGlow, myLeaderGlow;
        // MC-20261215-02: 選べない対象の減光（本体）・残響・境界融合・選択パネル・反応ボタン
        Image oppLeaderDim, myLeaderDim;
        RectTransform oppResPanel, myResPanel, fusionPanel, choicePanel;
        string resSig0, resSig1, fusionSig, choiceSig;
        Button reactButton;
        Text oppLeaderText, myLeaderText, oppLifeText, myLifeText, turnText, bannerText, toastText;
        RectTransform oppLeaderRT, myLeaderRT;
        Button endTurnButton, skipTargetButton, cancelButton, speedButton;
        RectTransform detailHolder;
        Text detailHint;
        ScrollRect logScroll;
        RectTransform popup;
        CanvasGroup toastGroup;
        Coroutine toastRoutine;
        // MC-20261217-06: ログは 1 行ずつの Text（行をクリックすると、その行に名前が出ているカードを拡大表示する）
        RectTransform logContent;
        readonly List<Text> logRows = new List<Text>();
        const int MaxLogRows = 120;
        // MC-20261217-06: 右上の詳細表示のカードと、その拡大表示（前面）
        CardDefinition detailDef;
        int detailInstance, detailOwner;
        RectTransform zoomRoot;
        /// <summary>拡大表示が開いているか（AutoTest 用）。</summary>
        public bool ZoomOpen { get { return zoomRoot != null; } }
        /// <summary>拡大表示しているカードの ID（開いていなければ null。AutoTest 用）。</summary>
        public string ZoomDefId { get; private set; }
        /// <summary>ログの行数とカードに結び付いた行数（AutoTest 用）。</summary>
        public int LogRowCount { get { return logRows.Count; } }
        public int LinkedLogRowCount { get { int n = 0; foreach (var r in logRows) if (r != null && r.GetComponent<LogRowLink>() != null && r.GetComponent<LogRowLink>().DefId != null) n++; return n; } }
        readonly Dictionary<string, CardView> views = new Dictionary<string, CardView>();
        // 盤面の同名スタック表示（View だけの圧縮。エンジンの個体は別々のまま）：個体 ID → 代表 ID、代表 ID → 構成個体（並び順）
        readonly Dictionary<int, int> stackRep = new Dictionary<int, int>();
        readonly Dictionary<int, List<int>> stackMembers = new Dictionary<int, List<int>>();
        EscMenu escMenu;
        int hoveredId;
        // MC-20261215-10: 墓地（行の左）と山札（行の右）の置き場、対戦背景、再生中のイベント列（反応の単独／連動の判別用）
        Text oppDeckText, myDeckText, oppGraveText, myGraveText;
        RectTransform oppDeckRT, myDeckRT, oppGraveRT, myGraveRT;
        List<GameEvent> playingBatch;
        int playingIndex = -1;
        /// <summary>対戦背景の属性（自分のデッキの最多属性）。</summary>
        public CardColor BackgroundTheme { get; private set; }
        /// <summary>対戦背景に素材（Resources/Graphics/bg_battle_*）を使っているか。</summary>
        public bool UsesBackgroundArt { get; private set; }

        public static BattleScreen Create(RectTransform stage, string playerDeckId, string cpuDeckId, bool autoPlay, int seed)
        {
            return Create(stage, DeckSpec.FromPreset(DeckDefinitions.Get(playerDeckId)), DeckSpec.FromPreset(DeckDefinitions.Get(cpuDeckId)), autoPlay, seed);
        }

        /// <summary>対戦画面を作る。デッキが無効なら作らずに null を返す（CardDatabase.Get の例外で画面が固まるのを防ぐ）。</summary>
        public static BattleScreen Create(RectTransform stage, DeckSpec player, DeckSpec cpu, bool autoPlay, int seed, CardColor? fieldColor = null, CpuLevel level = CpuLevels.Default, TutorialStep tutorial = null, PuzzleSession puzzleSession = null, bool retry = false, bool showHint = false)
        {
            string w1 = ScreenRouter.BattleBlockReason(player), w2 = ScreenRouter.BattleBlockReason(cpu);
            if (w1 != null || w2 != null)
            {
                Debug.LogError("[EnergyCharge] 無効なデッキで対戦を開始しようとしました: " + (w1 ?? "") + " " + (w2 ?? ""));
                return null;
            }
            var root = UIFactory.Rect(stage, "BattleScreen");
            UIFactory.Stretch(root);
            var bs = root.gameObject.AddComponent<BattleScreen>();
            bs.stage = root;
            bs.playerDeck = player;
            bs.cpuDeck = cpu;
            bs.AutoPlay = autoPlay;
            bs.Level = level;
            bs.tutorialStep = tutorial;
            bs.puzzle = puzzleSession; bs.puzzleRetry = retry; bs.puzzleShowHint = showHint;
            bs.seed = seed;
            bs.FieldColor = fieldColor ?? BattleField.MainColor(player.Cards);
            bs.BuildLayout();
            bs.StartCoroutine(bs.MainLoop());
            return bs;
        }

        // ================================================================== レイアウト

        static RectTransform PlaceBox(RectTransform rt, LayoutBox b) { return UIFactory.Place(rt, b.X, b.Y, b.W, b.H); }

        void BuildLayout()
        {
            // 対戦背景（盤面画像）：戦闘BGMと共有する舞台属性（FieldColor。MC-20261216-01 の裁定）の素材を全面に敷き、暗幕を重ねて盤面の視認性を保つ。
            // 配置は BattleLayout の固定座標だけで決め、画像には依存しない。
            BackgroundTheme = CardSkin.BattleBackgroundColor(FieldColor);
            var bgTex = GraphicsProvider.Get(CardSkin.BattleBackgroundKey(BackgroundTheme));
            UsesBackgroundArt = bgTex != null;
            if (bgTex != null)
            {
                var bgArt = UIFactory.Raw(stage, "BgArt", bgTex, Color.white);
                UIFactory.Place(bgArt.rectTransform, 0, 0, BattleLayout.ScreenW, BattleLayout.ScreenH);
                var shade = UIFactory.Image(stage, "BgShade", new Color(0, 0, 0, PresentationTiming.BattleBackgroundShade), null);
                UIFactory.Place(shade.rectTransform, 0, 0, BattleLayout.ScreenW, BattleLayout.ScreenH);
            }
            float bandAlpha = bgTex != null ? 0.35f : 1f;
            var bgTop = UIFactory.Image(stage, "BgTop", WithAlpha(Palette.BoardTop, bandAlpha), SpriteFactory.Gradient);
            UIFactory.Place(bgTop.rectTransform, 0, 0, BattleLayout.BoardRight, BattleLayout.DividerY);
            bgTop.raycastTarget = true; // 盤面の空白クリックでキャンセル
            bgTop.gameObject.AddComponent<LeaderClick>().Clicked = (p, e) => BackgroundClicked(e);
            var bgBot = UIFactory.Image(stage, "BgBottom", WithAlpha(Palette.BoardBottom, bandAlpha), SpriteFactory.Gradient);
            UIFactory.Place(bgBot.rectTransform, 0, BattleLayout.DividerY, BattleLayout.BoardRight, BattleLayout.ScreenH - BattleLayout.DividerY);
            bgBot.raycastTarget = true;
            bgBot.gameObject.AddComponent<LeaderClick>().Clicked = (p, e) => BackgroundClicked(e);
            var line = UIFactory.Image(stage, "MidLine", new Color(1, 1, 1, 0.12f));
            PlaceBox(line.rectTransform, BattleLayout.Divider);

            var right = UIFactory.Image(stage, "RightPanel", new Color(0.06f, 0.07f, 0.10f, bgTex != null ? 0.93f : 1f), null, true);
            PlaceBox(right.rectTransform, BattleLayout.RightPanel);

            // ライフ（相手＝左上、自分＝右下）
            oppLeaderRT = BuildLeader(Cpu, BattleLayout.OppLife, out oppLeaderGlow, out oppLeaderText, out oppLifeText);
            myLeaderRT = BuildLeader(Human, BattleLayout.MyLife, out myLeaderGlow, out myLeaderText, out myLifeText);
            oppLeaderPos = oppLeaderRT.anchoredPosition; myLeaderPos = myLeaderRT.anchoredPosition;
            oppLeaderDim = LeaderDim(oppLeaderRT); myLeaderDim = LeaderDim(myLeaderRT);

            // 残響（両者公開。属性表示順 火・水・風・土・光・闇）と境界融合（中心地ゲージと段階効果の常時表示）
            oppResPanel = UIFactory.Rect(stage, "OppResonance");
            PlaceBox(oppResPanel, BattleLayout.OppResonance);
            fusionPanel = UIFactory.Rect(stage, "Fusion");
            PlaceBox(fusionPanel, BattleLayout.Fusion);
            myResPanel = UIFactory.Rect(stage, "MyResonance");
            PlaceBox(myResPanel, BattleLayout.MyResonance);

            // 墓地（行の左）と山札（行の右）
            oppGraveRT = BuildPile("OppGrave", BattleLayout.OppGrave, false, out oppGraveText);
            oppDeckRT = BuildPile("OppDeck", BattleLayout.OppDeck, true, out oppDeckText);
            myGraveRT = BuildPile("MyGrave", BattleLayout.MyGrave, false, out myGraveText);
            myDeckRT = BuildPile("MyDeck", BattleLayout.MyDeck, true, out myDeckText);

            // 行
            oppHandRow = Row("OppHand", BattleLayout.OppHand, -22);
            oppEnergyRow = Row("OppEnergy", BattleLayout.OppEnergy, 8);
            oppBattleRow = Row("OppBattle", BattleLayout.OppBattle, 16);
            myBattleRow = Row("MyBattle", BattleLayout.MyBattle, 16);
            myEnergyRow = Row("MyEnergy", BattleLayout.MyEnergy, 8);
            myHandRow = Row("MyHand", BattleLayout.MyHand, 8);
            myHandLayout = myHandRow.GetComponent<HorizontalLayoutGroup>();
            myHandLayout.childAlignment = TextAnchor.LowerCenter;

            // 仕切りの帯のバナー
            var bannerBg = UIFactory.Panel(stage, "BannerBg", new Color(0, 0, 0, 0.0f), false);
            PlaceBox(bannerBg.rectTransform, BattleLayout.Banner);
            bannerText = UIFactory.Text(bannerBg.transform, "Banner", "", 24, Palette.Accent, TextAnchor.MiddleCenter, FontStyle.Bold);
            UIFactory.Stretch(bannerText.rectTransform, 10, 0, 10, 0);
            UIFactory.AddOutline(bannerText, Color.black, 1.5f);

            skipTargetButton = UIFactory.Button(stage, "SkipTarget", "対象を選ばずに出す", 20, Palette.Button, () => Submit(ism.SkipTarget()));
            PlaceBox((RectTransform)skipTargetButton.transform, BattleLayout.SkipTargetButton);
            cancelButton = UIFactory.Button(stage, "CancelTarget", "キャンセル", 20, Palette.Danger, () => { ism.Cancel(); RefreshInteraction(); });
            PlaceBox((RectTransform)cancelButton.transform, BattleLayout.CancelButton);

            // 右パネル
            turnText = UIFactory.Text(stage, "Turn", "", 24, Palette.Text, TextAnchor.MiddleCenter, FontStyle.Bold);
            PlaceBox(turnText.rectTransform, BattleLayout.Turn);

            detailHolder = UIFactory.Rect(stage, "Detail");
            PlaceBox(detailHolder, DetailBox);
            detailHint = UIFactory.Text(detailHolder, "Hint", DetailHintText, 20, Palette.TextDim);
            UIFactory.Stretch(detailHint.rectTransform);
            // MC-20261217-06: 詳細表示の上に透明の受け口を重ね、クリックで拡大表示を開く（詳細のカード自体はクリックを受けない）
            var detailClick = UIFactory.Image(stage, "DetailClick", new Color(0, 0, 0, 0), null, true);
            PlaceBox(detailClick.rectTransform, DetailBox);
            detailClick.gameObject.AddComponent<LeaderClick>().Clicked = (p, e) => { if (e.button == PointerEventData.InputButton.Left) OpenDetailZoom(); };

            var logBg = UIFactory.Panel(stage, "LogBg", Palette.Panel);
            PlaceBox(logBg.rectTransform, BattleLayout.Log);
            BuildLog(logBg.rectTransform);

            reactButton = UIFactory.Button(stage, "React", "反応を宣言（残響2個）", 22, new Color(0.45f, 0.30f, 0.70f), () => { if (!TutorialAllows(TutorialCueKind.ReactButton)) return; ism.OpenReactMenu(); RefreshInteraction(); });
            PlaceBox((RectTransform)reactButton.transform, BattleLayout.ReactButton);
            endTurnButton = UIFactory.Button(stage, "EndTurn", "ターン終了", 30, new Color(0.85f, 0.55f, 0.15f), () => { if (TutorialAllows(TutorialCueKind.EndTurn)) Submit(ism.EndTurnPressed()); });
            PlaceBox((RectTransform)endTurnButton.transform, BattleLayout.EndTurnButton);
            UIFactory.ApplyButtonArt(endTurnButton);
            speedButton = UIFactory.Button(stage, "Speed", "演出速度 x1", 18, Palette.PanelLight, ToggleSpeed);
            PlaceBox((RectTransform)speedButton.transform, BattleLayout.SpeedButton);
            var menuBtn = UIFactory.Button(stage, "Menu", "メニュー(ESC)", 18, Palette.PanelLight, () => escMenu.Toggle());
            PlaceBox((RectTransform)menuBtn.transform, BattleLayout.MenuButton);
            UIFactory.SetButtonLabel(speedButton, "演出速度 x" + (Tweener.Speed > 1.5f ? "2" : "1"));

            // オーバーレイ
            overlay = UIFactory.Rect(stage, "Overlay");
            UIFactory.Stretch(overlay);

            var toastBg = UIFactory.Panel(overlay, "Toast", new Color(0.05f, 0.05f, 0.08f, 0.92f), false);
            UIFactory.Center(toastBg.rectTransform, 760, 64, -210, 60);
            toastText = UIFactory.Text(toastBg.transform, "Text", "", 24, Color.white);
            UIFactory.Stretch(toastText.rectTransform, 10, 0, 10, 0);
            toastGroup = toastBg.gameObject.AddComponent<CanvasGroup>();
            toastGroup.alpha = 0; toastGroup.blocksRaycasts = false;

            modal = UIFactory.Rect(stage, "Modal");
            UIFactory.Stretch(modal);
            escMenu = EscMenu.Create(modal, this);
            if (InTutorial) BuildTutorialLayout();
            if (InPuzzle) BuildPuzzleLayout();
        }

        static Color WithAlpha(Color c, float a) { return new Color(c.r, c.g, c.b, a); }

        /// <summary>墓地・山札の置き場（枚数の表示。山札は裏面の絵）。</summary>
        RectTransform BuildPile(string name, LayoutBox box, bool deck, out Text count)
        {
            var bg = UIFactory.Panel(stage, name, deck ? new Color(0.18f, 0.16f, 0.32f, 0.92f) : new Color(0.08f, 0.08f, 0.11f, 0.85f), false);
            PlaceBox(bg.rectTransform, box);
            UIFactory.AddOutline(bg, deck ? new Color(0.65f, 0.55f, 1f, 0.8f) : new Color(1, 1, 1, 0.25f), 1.5f);
            if (deck)
            {
                var tex = CardArtProvider.Get("card_back");
                if (tex != null)
                {
                    var r = UIFactory.Raw(bg.transform, "Emblem", tex, new Color(1f, 0.85f, 0.45f, 0.55f));
                    UIFactory.Center(r.rectTransform, box.W * 0.7f, box.W * 0.7f, 0, 8);
                }
            }
            var label = UIFactory.Text(bg.transform, "Label", deck ? "山札" : "墓地", 18, Palette.TextDim, TextAnchor.UpperCenter, FontStyle.Bold);
            UIFactory.Place(label.rectTransform, 0, 6, box.W, 24);
            count = UIFactory.Text(bg.transform, "Count", "0", 34, Color.white, TextAnchor.MiddleCenter, FontStyle.Bold);
            UIFactory.Place(count.rectTransform, 0, box.H - 52, box.W, 44);
            UIFactory.AddOutline(count, Color.black, 1.5f);
            return bg.rectTransform;
        }

        RectTransform Row(string name, LayoutBox box, float spacing)
        {
            var rt = UIFactory.Rect(stage, name);
            PlaceBox(rt, box);
            var hl = rt.gameObject.AddComponent<HorizontalLayoutGroup>();
            hl.childAlignment = TextAnchor.MiddleCenter;
            hl.spacing = spacing;
            hl.childControlWidth = false; hl.childControlHeight = false;
            hl.childForceExpandWidth = false; hl.childForceExpandHeight = false;
            return rt;
        }

        RectTransform BuildLeader(int player, LayoutBox box, out Image glow, out Text info, out Text life)
        {
            var rt = UIFactory.Rect(stage, player == Human ? "MyLeader" : "OppLeader");
            PlaceBox(rt, box);
            glow = UIFactory.Image(rt, "Glow", Palette.Target, SpriteFactory.Rounded);
            UIFactory.Stretch(glow.rectTransform, -7, -7, -7, -7);
            glow.enabled = false;
            var bg = UIFactory.Panel(rt, "Bg", player == Human ? new Color(0.14f, 0.24f, 0.36f) : new Color(0.34f, 0.15f, 0.18f));
            UIFactory.Stretch(bg.rectTransform);
            UIFactory.AddOutline(bg, new Color(1, 1, 1, 0.25f), 2f);
            bg.gameObject.AddComponent<LeaderClick>().Clicked = (p, e) => OnLeaderClicked(player, e);
            bg.GetComponent<LeaderClick>().Player = player;
            var name = UIFactory.Text(rt, "Name", player == Human ? "あなた" : "CPU", 24, Palette.Text, TextAnchor.UpperLeft, FontStyle.Bold);
            UIFactory.Place(name.rectTransform, 14, 8, 220, 34);
            Graphic heart;
            var heartTex = GraphicsProvider.Get(CardSkin.HeartKey);
            if (heartTex != null)
            {
                // ライフの記号（Resources/Graphics/heart.png）
                heart = UIFactory.Raw(rt, "LifeBg", heartTex, Color.white);
                UIFactory.Place(heart.rectTransform, 140, 2, 104, 104);
            }
            else
            {
                heart = UIFactory.Image(rt, "LifeBg", Palette.HpColor, SpriteFactory.Circle);
                UIFactory.Place(heart.rectTransform, 150, 10, 88, 88);
                UIFactory.AddOutline(heart, Color.white, 2f);
            }
            life = UIFactory.Text(heart.transform, "Life", "20", 44, Color.white, TextAnchor.MiddleCenter, FontStyle.Bold);
            UIFactory.Stretch(life.rectTransform);
            life.horizontalOverflow = HorizontalWrapMode.Overflow;
            UIFactory.AddOutline(life, Color.black, 1.5f);
            var lifeLabel = UIFactory.Text(rt, "LifeLabel", "ライフ", 16, Palette.TextDim, TextAnchor.MiddleLeft);
            UIFactory.Place(lifeLabel.rectTransform, 92, 40, 60, 30);
            info = UIFactory.Text(rt, "Info", "", 18, Palette.TextDim, TextAnchor.LowerLeft);
            UIFactory.Place(info.rectTransform, 14, 100, 230, box.H - 105);
            return rt;
        }

        Image LeaderDim(RectTransform leader)
        {
            var d = UIFactory.Image(leader, "Unselectable", new Color(0, 0, 0, 0.55f), SpriteFactory.Rounded);
            UIFactory.Stretch(d.rectTransform);
            d.raycastTarget = false;
            d.enabled = false;
            return d;
        }

        void BuildLog(RectTransform parent)
        {
            var title = UIFactory.Text(parent, "Title", "ログ（カード名の行をクリックで拡大）", 18, Palette.TextDim, TextAnchor.UpperLeft);
            UIFactory.Place(title.rectTransform, 12, 6, 400, 26);
            var viewport = UIFactory.Rect(parent, "Viewport");
            UIFactory.Stretch(viewport, 10, 32, 10, 8);
            viewport.gameObject.AddComponent<RectMask2D>();
            var vimg = viewport.gameObject.AddComponent<Image>(); vimg.color = new Color(0, 0, 0, 0.01f);
            var content = UIFactory.Rect(viewport, "Content");
            content.anchorMin = new Vector2(0, 1); content.anchorMax = new Vector2(1, 1); content.pivot = new Vector2(0.5f, 1);
            content.offsetMin = Vector2.zero; content.offsetMax = Vector2.zero;
            logContent = content;
            var fitter = content.gameObject.AddComponent<ContentSizeFitter>();
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            var vl = content.gameObject.AddComponent<VerticalLayoutGroup>();
            vl.childControlHeight = true; vl.childControlWidth = true; vl.childForceExpandHeight = false; vl.childForceExpandWidth = true;
            logScroll = parent.gameObject.AddComponent<ScrollRect>();
            logScroll.viewport = viewport; logScroll.content = content;
            logScroll.horizontal = false; logScroll.vertical = true;
            logScroll.movementType = ScrollRect.MovementType.Clamped;
            logScroll.scrollSensitivity = 30;
        }

        // ================================================================== 進行

        IEnumerator MainLoop()
        {
            if (tutorialStep != null && !tutorialStep.IsMatch) session = new TutorialSession(tutorialStep.Number); // MC-20261223-07: 固定局面
            bool fixedField = session != null || puzzle != null; // 局面から始める（開始の処理・マリガンは無い）
            engine = puzzle != null ? puzzle.Engine : session != null ? session.Engine : new GameEngine();
            if (puzzle == null) engine.PlayerNames = new[] { "あなた", "CPU" };
            cpu = AutoPlay ? new CpuPlayer(Cpu) : new CpuPlayer(Cpu, Level);
            if (AutoPlay) autoHuman = new CpuPlayer(Human);
            var pc = new List<string>(playerDeck.Cards); var cc = new List<string>(cpuDeck.Cards);
            mirror = fixedField ? BoardMirror.FromState(engine.State) : new BoardMirror(pc.Count, cc.Count);
            SfxPlayer.Battle(mirror, FieldColor);
            var startEvents = fixedField ? new List<GameEvent>()
                : InTutorial ? engine.StartGame(seed, pc, cc, -1, TutorialSteps.MatchConfig()) // 初戦は境界融合を接触で止める
                : engine.StartGame(seed, pc, cc, -1);
            ism = new InteractionStateMachine(engine, Human);
            ism.Lock();
            if (puzzle != null) AddLog("パズル " + puzzle.Scenario.Label + "「" + puzzle.Scenario.Title + "」" + puzzle.Scenario.GoalText);
            else if (session != null) AddLog("練習 S" + tutorialStep.Number + "「" + tutorialStep.Title + "」");
            else AddLog("あなた：「" + UIFactory.SafeText(playerDeck.Name) + "」 / CPU：「" + UIFactory.SafeText(cpuDeck.Name) + "」" + (AutoPlay ? "" : "（強さ：" + CpuLevels.Name(Level) + "）"));
            yield return PlayEvents(startEvents);
            if (InTutorial) yield return TutorialOpening(startEvents);
            if (InPuzzle) PuzzleOpening();

            while (!engine.State.IsOver && !ScenarioEnded && !PuzzleEnded)
            {
                while (TestPaused && !engine.State.IsOver) { PausedAtCheckpoint = true; yield return null; }
                PausedAtCheckpoint = false;
                // MC-20261215-02: マリガンと選択待ちは手番プレイヤー以外も行動する（行動するのは NextActor）
                int actor = InteractionStateMachine.NextActor(engine.State);
                if (actor == Cpu || AutoPlay)
                {
                    // CPU が行動する間は入力を受け付けない（CPU の選択待ち中は「CPUが選択中…」を出す）
                    if (AutoPlay) ism.Lock(); else ism.Sync();
                    RefreshInteraction();
                    yield return Tweener.Wait(CpuPacingEnabled && SettingsStore.CpuFast ? Mathf.Min(CpuDelay, CpuPacing.ThinkFast) : CpuDelay);
                    while (escMenu != null && escMenu.IsOpen && !engine.State.IsOver) yield return null;
                    if (engine.State.IsOver) break;
                    var ai = actor == Cpu ? cpu : autoHuman;
                    var action = session != null ? GameAction.EndTurn(Cpu) : ai.Decide(engine); // 固定局面の相手は動かない
                    var res = engine.Apply(action);
                    if (!res.Ok && engine.State.IsOver) break;
                    if (!res.Ok)
                    {
                        Debug.LogError("[EnergyCharge] CPU の不正な行動: " + action + " " + res.Reason);
                        // 選択待ち・マリガン中はターン終了で抜けられないので、合法手の先頭で進める
                        var legal = engine.GetLegalActions(actor);
                        res = engine.Apply(legal.Count > 0 ? legal[legal.Count - 1] : GameAction.EndTurn(actor));
                        if (!res.Ok && legal.Count > 0) res = engine.Apply(legal[0]);
                    }
                    yield return PlayEvents(res.Events);
                    // MC-20261217-06: CPU の所作の結果を人が読み取れるよう、所作の種類ごとの間を入れる（開発者用の高速・AutoTest では入れない）
                    LastCpuPause = actor == Cpu && CpuPacingEnabled ? CpuPacing.After(action.Type, SettingsStore.CpuFast) : 0f;
                    if (LastCpuPause > 0 && !engine.State.IsOver) yield return Tweener.Wait(LastCpuPause);
                    if (InTutorial) QueueHints(coach.OnEvents(res.Events));
                }
                else
                {
                    ism.Sync();
                    pending = null;
                    RefreshInteraction();
                    while (pending == null && !engine.State.IsOver) yield return null;
                    if (pending == null) break;
                    var action = pending.Value;
                    pending = null;
                    var res = puzzle != null ? puzzle.Apply(action) : session != null ? session.Apply(action) : engine.Apply(action);
                    BattleSounds.OnAction(res, SfxPlayer.PlayEffect);
                    if (!res.Ok)
                    {
                        ShowToast(Rules.FailText(res.Reason));
                        ism.Sync();
                        continue;
                    }
                    ClearPopup();
                    yield return PlayEvents(res.Events);
                    if (InTutorial) TutorialAfterAction(res.Events);
                    if (InPuzzle) PuzzleAfterAction();
                }
            }
            if (fixedField) ism.Lock(); else ism.Sync();
            SyncBoard();
            if (InPuzzle) { ShowPuzzleResult(); yield break; }
            if (InTutorial) { ShowTutorialResult(); yield break; }
            if (OnGameFinished != null) OnGameFinished(this);
            else
            {
                string info = "あなた：" + playerDeck.Name + "　／　CPU（" + CpuLevels.Name(Level) + "）：" + cpuDeck.Name;
                if (ScreenRouter.Return == ReturnTo.DeckList)
                    ResultPanel.Show(modal, engine.State, () => Restart(), () => ScreenRouter.ShowTitle(), () => ScreenRouter.ShowDeckList(), info, "デッキ一覧へ");
                else if (ScreenRouter.Return == ReturnTo.BattleSetup)
                    ResultPanel.Show(modal, engine.State, () => Restart(), () => ScreenRouter.ShowTitle(), () => ScreenRouter.ShowBattleSetup(null, ReturnTo.BattleSetup), info, "デッキを変えて対戦");
                else
                    ResultPanel.Show(modal, engine.State, () => Restart(), () => ScreenRouter.ShowTitle(), null, info);
            }
        }

        void Restart()
        {
            ScreenRouter.StartBattle(playerDeck, cpuDeck, ScreenRouter.Return);
        }

        void Submit(GameAction? a)
        {
            if (a.HasValue) { pending = a; ClearPopup(); }
            ConsumeToast();
            RefreshInteraction();
        }

        public void Concede()
        {
            if (engine == null || engine.State.IsOver) return;
            if (playing || pending != null || engine.State.Active == Cpu)
            {
                // 演出中・CPU 手番中でも降参は受け付ける: 直接適用し、ループは IsOver で抜ける
                var res = engine.Apply(GameAction.Concede(Human));
                if (res.Ok) foreach (var e in res.Events)
                {
                    string link = LogCardLink.Find(e, mirror);
                    mirror.Apply(e);
                    AddLog(e.Message, link);
                    if (e.Type == EventType.GameOver) SfxPlayer.Result(e.Player, Human);
                }
                return;
            }
            Submit(ism.Concede());
        }

        // ================================================================== 演出

        IEnumerator PlayEvents(List<GameEvent> events)
        {
            playing = true;
            playingBatch = events;
            for (int ei = 0; ei < events.Count; ei++)
            {
                var e = events[ei];
                playingIndex = ei;
                // 演出途中の降参: 残りの演出は打ち切る（状態は下の自己修復で揃える）
                if (engine.State.IsOver && engine.State.OverReason == GameOverReason.Concede && e.Type != EventType.GameOver) continue;
                try
                {
                    BattleSounds.OnEvent(e, mirror, Human, playerDeck, cpuDeck, SfxPlayer.PlayEffect);
                }
                catch (Exception ex) { Debug.LogException(ex); }
                try
                {
                    string link = LogCardLink.Find(e, mirror); // 破壊・手札へ戻るなどで写しから消える前に引く
                    mirror.Apply(e);
                    SfxPlayer.Battle(mirror, FieldColor);
                    if (!string.IsNullOrEmpty(e.Message)) AddLog(e.Message, link);
                }
                catch (Exception ex) { Debug.LogException(ex); }
                // 演出中の例外で進行が止まらないよう、MoveNext を保護して回す
                var it = Animate(e);
                while (true)
                {
                    object cur;
                    try
                    {
                        if (!it.MoveNext()) break;
                        cur = it.Current;
                    }
                    catch (Exception ex) { Debug.LogException(ex); break; }
                    yield return cur;
                }
            }
            playingBatch = null; playingIndex = -1;
            // 自己修復
            string diff = mirror.Diff(engine.State);
            if (diff != "")
            {
                Debug.LogWarning("[EnergyCharge] 表示と状態のずれを修正: " + diff);
                mirror = BoardMirror.FromState(engine.State);
            }
            SyncBoard();
            playing = false;
        }

        IEnumerator Animate(GameEvent e)
        {
            switch (e.Type)
            {
                case EventType.TurnStarted:
                    SyncBoard();
                    SpawnBanner(e.Player == Human ? "あなたのターン" : "CPUのターン", e.Player == Human ? Palette.Highlight : Palette.Target, PresentationTiming.TurnBannerShow, turn: true);
                    yield return Tweener.Wait(PresentationTiming.TurnBannerBlock);
                    break;
                case EventType.CardDrawn:
                    SyncBoard(); // 効果音は BattleSounds（MC-20261217-06）
                    if (e.Player == Human) { var v = Find(e.CardId, "hand"); if (v != null) yield return Tweener.Scale(v.Body, 0.6f, 1f, 0.18f); }
                    else yield return Tweener.Wait(0.06f);
                    break;
                case EventType.Charged:
                case EventType.Boosted:
                    SyncBoard(); // 効果音は BattleSounds（MC-20261217-06）
                    yield return PopupAt(e.Player == Human ? myEnergyRow : oppEnergyRow, "+エネルギー", Palette.Accent, 0.45f);
                    break;
                case EventType.CardPlayed:
                    {
                        // MC-20261215-10: 手札のカードを盤面（ユニット）または対象（スペル）へ飛ばす（入力を止めずに並行して再生）
                        string handKey = (e.Player == Human ? "hand" : "ohand") + e.CardId;
                        CardView src;
                        if (views.TryGetValue(handKey, out src) && src != null)
                        {
                            views.Remove(handKey);
                            if (hoveredId == src.InstanceId) ClearDetail();
                            StartCoroutine(FlyCard(src, CardFlyDestination(e)));
                        }
                        SyncBoard();
                        SfxPlayer.Play(Sfx.Play);
                        if (HasEffect(e.DefId, EffectKind.Drain)) CountDrainPlayed++;
                        SpawnPlayedCard(e.DefId, e.Player);
                        yield return Tweener.Wait(e.Player == Human ? PresentationTiming.PlayedCardBlockHuman : PresentationTiming.PlayedCardBlockCpu);
                    }
                    break;
                case EventType.EnergyTapped:
                    break;
                case EventType.UnitEntered:
                case EventType.TokenSummoned:
                    {
                        SyncBoard();
                        var v = Find(e.CardId, "battle");
                        if (v != null) yield return Tweener.Scale(v.Body, 1.35f, 1f, 0.25f);
                    }
                    break;
                case EventType.Attack:
                    {
                        SyncBoard();
                        SfxPlayer.Play(Sfx.Attack);
                        var a = Find(e.SourceId, "battle");
                        RectTransform target = e.Target.Kind == TargetKind.Player ? (e.Target.Player == Human ? myLeaderRT : oppLeaderRT) : (Find(e.Target.UnitId, "battle") != null ? Find(e.Target.UnitId, "battle").Root : null);
                        if (a != null && target != null)
                        {
                            Vector2 dir = (Vector2)(target.position - a.Root.position);
                            float dist = Mathf.Min(PresentationTiming.AttackLungeMaxDistance, dir.magnitude * 0.5f / Mathf.Max(0.0001f, stage.lossyScale.x));
                            yield return Tweener.Lunge(a.Body, dir, dist, PresentationTiming.AttackLungeBlock);
                        }
                    }
                    break;
                case EventType.UnitDamaged:
                    {
                        SfxPlayer.Play(Sfx.Damage);
                        var v = Find(e.CardId, "battle");
                        SyncBoard();
                        if (v != null) { CoroutineHost.Start(Tweener.Shake(v.Body, 8, 0.25f, Vector2.zero)); yield return DamagePopup(v.Root, e.Amount, PresentationTiming.DamagePopupBlock); }
                    }
                    break;
                case EventType.PlayerDamaged:
                    SfxPlayer.Play(Sfx.Damage);
                    SyncBoard();
                    CoroutineHost.Start(Tweener.Shake(e.Player == Human ? myLeaderRT : oppLeaderRT, 10, 0.3f, e.Player == Human ? myLeaderPos : oppLeaderPos));
                    yield return DamagePopup(e.Player == Human ? myLeaderRT : oppLeaderRT, e.Amount, PresentationTiming.PlayerDamagePopupBlock);
                    break;
                case EventType.PlayerHealed:
                    SfxPlayer.Play(Sfx.Heal);
                    SyncBoard();
                    yield return PopupAt(e.Player == Human ? myLeaderRT : oppLeaderRT, "+" + e.Amount, Palette.Highlight, 0.4f);
                    break;
                case EventType.UnitBuffed:
                    {
                        SyncBoard();
                        var v = Find(e.CardId, "battle");
                        if (v != null) yield return PopupAt(v.Root, "強化", Palette.Highlight, 0.3f);
                    }
                    break;
                case EventType.UnitDestroyed:
                    {
                        SfxPlayer.Play(Sfx.Destroy);
                        // MC-20261215-10: 砕け散る演出（破片を属性色で飛ばす。並行して再生）
                        var dv = Find(e.CardId, "battle");
                        if (dv != null)
                        {
                            var dd = dv.Def;
                            SpawnShatter(dv.Root, dd != null ? Palette.Of(dd.Color) : Color.white);
                        }
                        SyncBoard(); // 消えるビューはフェードアウト
                        yield return Tweener.Wait(PresentationTiming.DestroyBlock);
                    }
                    break;
                case EventType.UnitBounced:
                    SyncBoard();
                    yield return Tweener.Wait(0.3f);
                    break;
                case EventType.EffectFizzled:
                    // 不発も画面に出す（手札破壊で相手の手札が 0 のときなど: PROPOSAL_v0.8 §9.2）
                    CountFizzled++;
                    ShowToast(e.Message);
                    yield return Tweener.Wait(0.35f);
                    break;
                case EventType.CardDiscarded:
                    // v0.8 手札破壊: 捨てたカードを表向きで 1 秒見せる（ログは e.Message で双方の視点の文になる）
                    CountDiscarded++;
                    SyncBoard();
                    SpawnDiscardedCard(e.DefId, e.Player);
                    yield return Tweener.Wait(PresentationTiming.DiscardBlock);
                    break;
                case EventType.DamageReduced:
                    {
                        // v0.8 堅牢: 「−1 堅牢」を出す（続く UnitDamaged の数字と重ならないよう上にずらす）
                        CountReduced++;
                        var v = Find(e.CardId, "battle");
                        if (v != null) yield return PopupAt(v.Root, "−" + e.Amount + " 堅牢（軽減）", new Color(0.70f, 0.85f, 1f), PresentationTiming.GuardPopupBlock, new Vector2(0, 60), 30);
                    }
                    break;
                case EventType.DamageEvaded:
                    {
                        // MC-20261215-10: 回避で無効化したことを数字の代わりに出す
                        var v = Find(e.CardId, "battle");
                        if (v != null) yield return PopupAt(v.Root, "回避", new Color(0.55f, 0.95f, 1f), PresentationTiming.GuardPopupBlock, new Vector2(0, 30), 40);
                    }
                    break;
                case EventType.HandOverflow:
                    SyncBoard();
                    ShowToast(e.Message);
                    yield return Tweener.Wait(0.4f);
                    break;
                case EventType.TriggerResolved:
                    yield return Tweener.Wait(0.25f);
                    break;
                case EventType.GameOver:
                    SyncBoard();
                    SfxPlayer.Result(e.Player, Human);
                    SpawnResultFlash(e.Player); // 勝敗が一目で分かる全面の光（結果画面の演出は ResultPanel）
                    break;
                // MC-20261215-02
                case EventType.UnitHealed:
                    SfxPlayer.Play(Sfx.Heal);
                    SyncBoard();
                    break;
                case EventType.ResonanceGenerated:
                    {
                        // MC-20261215-10: 生成した属性色の小さなマーカー（残響アイコン）を残響欄のその属性に出す。入力は止めない
                        SyncBoard(); // 効果音は BattleSounds（MC-20261217-06）
                        SpawnEchoMarker(e.Player, (CardColor)e.Value, e.Amount);
                        float echoBlock = PresentationTiming.EchoMarkerBlock; // 既定 0（入力を止めない）
                        if (echoBlock > 0) yield return Tweener.Wait(echoBlock);
                    }
                    break;
                case EventType.ResonanceConsumed:
                case EventType.ResonanceErased:
                    {
                        SyncBoard();
                        var col = (CardColor)e.Value;
                        string sign = e.Type == EventType.ResonanceGenerated ? "+" : "−";
                        yield return PopupAt(e.Player == Human ? myResPanel : oppResPanel, "残響 " + Rules.ColorName(col) + sign + e.Amount,
                            e.Type == EventType.ResonanceGenerated ? Palette.Light(col) : new Color(0.8f, 0.8f, 0.85f), 0.3f, Vector2.zero, 26);
                    }
                    break;
                case EventType.ReactionDeclared:
                    {
                        SyncBoard();
                        var r = FindReaction(e.DefId);
                        string name = r != null ? r.Name : e.DefId;
                        // MC-20261215-10: 属性色の光と、単独発動／カード連動の別（イベント列から判別。エンジンは変えない）
                        var ca = (CardColor)e.Value; var cb = (CardColor)e.Value2;
                        int li = PresentationCues.LinkedCardIndex(playingBatch, playingIndex);
                        string kind = "単独発動";
                        if (li >= 0)
                        {
                            var ld = playingBatch[li].DefId;
                            kind = "カード連動" + (ld != null && CardDatabase.Exists(ld) ? "：" + CardDatabase.Get(ld).Name : "");
                        }
                        SpawnReactionGlow(ca, cb);
                        SpawnBanner("反応「" + name + "」　" + Rules.ColorName(ca) + "＋" + Rules.ColorName(cb) + "\n<size=30>" + kind + "</size>",
                            e.Player == Human ? Palette.Highlight : Palette.Target, PresentationTiming.ReactionShow, Color.Lerp(Palette.Of(ca), Palette.Of(cb), 0.5f));
                        yield return Tweener.Wait(PresentationTiming.ReactionBlock);
                    }
                    break;
                case EventType.FusionStageChanged:
                    {
                        // 段階到達の即時告知
                        SyncBoard();
                        var st = (FusionStage)e.Value;
                        SpawnBanner("境界融合「" + Rules.StageName(st) + "」到達：" + Rules.StageEffectText(st), Palette.Accent, PresentationTiming.FusionBannerShow);
                        yield return Tweener.Wait(PresentationTiming.FusionBannerBlock);
                    }
                    break;
                case EventType.MulliganDone:
                    SyncBoard();
                    yield return Tweener.Wait(0.2f);
                    break;
                case EventType.DraftChosen:
                    {
                        SyncBoard();
                        var v = Find(e.CardId, "hand");
                        if (v != null) yield return Tweener.Scale(v.Body, 0.6f, 1f, 0.2f);
                    }
                    break;
                default:
                    SyncBoard();
                    break;
            }
        }

        static ReactionDefinition FindReaction(string id)
        {
            foreach (var r in Reactions.All) if (r.Id == id) return r;
            return null;
        }

        // ------------------------------------------------------------ MC-20261215-10 演出（入力を止めずに並行して再生する部品）
        // 長さ・強さは PresentationTiming（Core）の定数。同じ演出が続いたら前のものを消して短縮する（重ねない）。

        void RemoveOverlayChildren(string name)
        {
            if (overlay == null) return;
            for (int i = overlay.childCount - 1; i >= 0; i--)
            {
                var c = overlay.GetChild(i);
                if (c.name == name) Destroy(c.gameObject);
            }
        }

        /// <summary>全幅のバナー（ターン開始・反応・境界融合）。表示は並行、呼び出し側が入力を止める長さだけ待つ。</summary>
        void SpawnBanner(string text, Color color, float duration, Color? band = null, bool turn = false)
        {
            RemoveOverlayChildren("TurnBanner");
            var bg = UIFactory.Panel(overlay, "TurnBanner", new Color(0, 0, 0, 0.75f), false);
            if (turn) PlaceBox(bg.rectTransform, BattleLayout.Banner);
            else UIFactory.Center(bg.rectTransform, 1920, 140, 0, 0);
            if (band.HasValue)
            {
                var b = band.Value;
                var stripe = UIFactory.Image(bg.transform, "Band", new Color(b.r, b.g, b.b, 0.35f), SpriteFactory.Gradient);
                UIFactory.Stretch(stripe.rectTransform, 0, 0, 0, 0);
            }
            var t = UIFactory.Text(bg.transform, "Text", text, turn ? 40 : 54, color, TextAnchor.MiddleCenter, FontStyle.Bold);
            UIFactory.Stretch(t.rectTransform);
            UIFactory.AddOutline(t, Color.black, 2f);
            var g = bg.gameObject.AddComponent<CanvasGroup>();
            g.blocksRaycasts = false;
            StartCoroutine(BannerRoutine(g, duration));
        }

        IEnumerator BannerRoutine(CanvasGroup g, float duration)
        {
            yield return Tweener.Fade(g, 0, 1, 0.15f);
            yield return Tweener.Wait(duration * 0.6f);
            yield return Tweener.Fade(g, 1, 0, 0.2f);
            if (g != null) Destroy(g.gameObject);
        }

        /// <summary>使ったカードの拡大表示（並行。次のカードが来たら前の表示を消す）。</summary>
        void SpawnPlayedCard(string defId, int player)
        {
            if (defId == null || !CardDatabase.Exists(defId)) return;
            RemoveOverlayChildren("Played");
            var def = CardDatabase.Get(defId);
            var holder = UIFactory.Rect(overlay, "Played");
            UIFactory.Center(holder, 260, 364, -210, 0);
            var cv = CardView.Create(holder, def, 0, player, CardViewMode.Full, 260, 364);
            UIFactory.Stretch(cv.Root);
            cv.GetComponent<Image>().raycastTarget = false;
            var label = UIFactory.Text(holder, "Who", player == Human ? "あなたが使用" : "CPUが使用", 24, player == Human ? Palette.Highlight : Palette.Target, TextAnchor.MiddleCenter, FontStyle.Bold);
            label.rectTransform.anchorMin = new Vector2(0, 1); label.rectTransform.anchorMax = new Vector2(1, 1);
            label.rectTransform.pivot = new Vector2(0.5f, 0); label.rectTransform.sizeDelta = new Vector2(0, 40); label.rectTransform.anchoredPosition = new Vector2(0, 6);
            UIFactory.AddOutline(label, Color.black, 1.5f);
            var g = holder.gameObject.AddComponent<CanvasGroup>();
            g.blocksRaycasts = false;
            StartCoroutine(ShowAndFade(holder, g, 0.5f, PresentationTiming.PlayedCardShow));
        }

        IEnumerator ShowAndFade(RectTransform holder, CanvasGroup g, float fromScale, float total)
        {
            yield return Tweener.Scale(holder, fromScale, 1f, 0.18f);
            yield return Tweener.Wait(Mathf.Max(0f, total - 0.38f));
            yield return Tweener.Fade(g, 1, 0, 0.2f);
            if (holder != null) Destroy(holder.gameObject);
        }

        /// <summary>カードの移動先（ユニット＝その持ち主の行の右端、対象つき＝対象、それ以外＝盤面の中央）。ワールド座標。</summary>
        Vector3 CardFlyDestination(GameEvent e)
        {
            var def = e.DefId != null && CardDatabase.Exists(e.DefId) ? CardDatabase.Get(e.DefId) : null;
            if (def != null && def.Type == CardType.Unit)
            {
                var row = e.Player == Human ? myBattleRow : oppBattleRow;
                int n = row.childCount;
                float x = row.rect.center.x + Mathf.Min(row.rect.width / 2f - BattleLayout.BattleCardW / 2f, n * (BattleLayout.BattleCardW + 16f) / 2f);
                return row.TransformPoint(new Vector3(x, row.rect.center.y, 0));
            }
            if (e.Target.Kind == TargetKind.Player) { var l = e.Target.Player == Human ? myLeaderRT : oppLeaderRT; return l.TransformPoint(l.rect.center); }
            if (e.Target.Kind == TargetKind.Unit) { var tv = Find(e.Target.UnitId, "battle"); if (tv != null) return tv.Root.TransformPoint(tv.Root.rect.center); }
            return overlay.TransformPoint(Vector3.zero);
        }

        /// <summary>手札のビューを盤面・対象へ飛ばして消す（入力は止めない）。</summary>
        IEnumerator FlyCard(CardView v, Vector3 to)
        {
            if (v == null) yield break;
            Vector3 from = v.Root.TransformPoint(v.Root.rect.center);
            v.transform.SetParent(overlay, true);
            v.Clicked = null; v.HoverEnter = null; v.HoverExit = null;
            var img = v.GetComponent<Image>(); if (img != null) img.raycastTarget = false;
            var le = v.GetComponent<LayoutElement>(); if (le != null) le.ignoreLayout = true;
            var g = v.gameObject.AddComponent<CanvasGroup>();
            g.blocksRaycasts = false;
            var rt = v.Root;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            v.Body.anchoredPosition = Vector2.zero;
            float endScale = PresentationTiming.CardFlyEndScale;
            yield return Tweener.Run(PresentationTiming.CardFly, k =>
            {
                if (v == null) return;
                float e2 = Tweener.EaseInOut(k);
                rt.position = Vector3.Lerp(from, to, e2) + new Vector3(0, Mathf.Sin(k * Mathf.PI) * 40f * stage.lossyScale.y, 0);
                rt.localScale = Vector3.one * Mathf.Lerp(1f, endScale, e2);
                g.alpha = k < 0.7f ? 1f : 1f - (k - 0.7f) / 0.3f;
            });
            if (v != null) Destroy(v.gameObject);
        }

        /// <summary>ダメージ数字（大きさはダメージ量で変える。並行して浮き上がり、呼び出し側は block 秒だけ待つ）。</summary>
        IEnumerator DamagePopup(RectTransform anchor, int amount, float block)
        {
            if (anchor == null) yield break;
            bool big = amount >= PresentationTiming.DamagePopupBigThreshold;
            string text = amount > 0 ? "-" + amount : "0";
            var color = amount > 0 ? (big ? new Color(1f, 0.25f, 0.15f) : new Color(1f, 0.38f, 0.30f)) : new Color(0.8f, 0.8f, 0.85f);
            var t = MakePopup(anchor, text, color, big ? PresentationTiming.DamagePopupBigFontSize : PresentationTiming.DamagePopupFontSize, Vector2.zero);
            var rt = t.rectTransform;
            Vector2 p0 = rt.anchoredPosition;
            var g = t.GetComponent<CanvasGroup>();
            StartCoroutine(Tweener.Run(PresentationTiming.DamagePopupRise + 0.3f, k =>
            {
                if (rt == null) return;
                float punch = k < 0.15f ? Mathf.Lerp(1.8f, 1f, k / 0.15f) : 1f;
                rt.localScale = Vector3.one * punch;
                rt.anchoredPosition = p0 + new Vector2(0, 60f * Tweener.EaseOut(k));
                if (g != null) g.alpha = k < 0.65f ? 1f : 1f - (k - 0.65f) / 0.35f;
            }));
            StartCoroutine(DestroyAfter(t.gameObject, PresentationTiming.DamagePopupRise + 0.35f));
            yield return Tweener.Wait(block);
        }

        Text MakePopup(RectTransform anchor, string text, Color color, int fontSize, Vector2 offset)
        {
            var t = UIFactory.Text(overlay, "Popup", text, fontSize, color, TextAnchor.MiddleCenter, FontStyle.Bold);
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            UIFactory.AddOutline(t, Color.black, 2.5f);
            var rt = t.rectTransform;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(240, 80);
            Vector3 world = anchor.TransformPoint(anchor.rect.center);
            rt.anchoredPosition = (Vector2)overlay.InverseTransformPoint(world) + offset;
            t.gameObject.AddComponent<CanvasGroup>().blocksRaycasts = false;
            return t;
        }

        IEnumerator DestroyAfter(GameObject go, float seconds)
        {
            yield return Tweener.Wait(seconds);
            if (go != null) Destroy(go);
        }

        /// <summary>ユニット破壊：破片を属性色で放射状に飛ばす。</summary>
        void SpawnShatter(RectTransform anchor, Color c)
        {
            if (anchor == null || overlay == null) return;
            Vector2 center = overlay.InverseTransformPoint(anchor.TransformPoint(anchor.rect.center));
            int n = Mathf.Max(1, PresentationTiming.DestroyShards);
            for (int i = 0; i < n; i++)
            {
                float ang = (i + 0.5f) / n * Mathf.PI * 2f;
                var dir = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang));
                var shard = UIFactory.Image(overlay, "Shard", i % 2 == 0 ? c : Color.Lerp(c, Color.white, 0.5f), null);
                var rt = shard.rectTransform;
                rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
                float size = 14f + (i % 3) * 6f;
                rt.sizeDelta = new Vector2(size, size * 1.4f);
                rt.anchoredPosition = center;
                float dist = 90f + (i % 4) * 25f, spin = (i % 2 == 0 ? 1 : -1) * (180f + i * 40f);
                StartCoroutine(ShardRoutine(rt, center, dir * dist, spin));
            }
        }

        IEnumerator ShardRoutine(RectTransform rt, Vector2 from, Vector2 delta, float spin)
        {
            var g = rt.gameObject.AddComponent<CanvasGroup>();
            g.blocksRaycasts = false;
            yield return Tweener.Run(PresentationTiming.DestroyShatter, k =>
            {
                if (rt == null) return;
                rt.anchoredPosition = from + delta * Tweener.EaseOut(k) + new Vector2(0, -60f * k * k);
                rt.localRotation = Quaternion.Euler(0, 0, spin * k);
                g.alpha = 1f - k;
            });
            if (rt != null) Destroy(rt.gameObject);
        }

        /// <summary>反応：盤面を 2 属性の色で光らせる（左＝属性 A、右＝属性 B）。</summary>
        void SpawnReactionGlow(CardColor a, CardColor b)
        {
            RemoveOverlayChildren("ReactionGlow");
            var holder = UIFactory.Rect(overlay, "ReactionGlow");
            UIFactory.Place(holder, 0, 0, BattleLayout.BoardRight, BattleLayout.ScreenH);
            float alpha = PresentationTiming.ReactionGlowAlpha;
            var ka = Palette.Of(a); var kb = Palette.Of(b);
            var left = UIFactory.Image(holder, "A", new Color(ka.r, ka.g, ka.b, alpha), SpriteFactory.Gradient);
            UIFactory.Place(left.rectTransform, 0, 0, BattleLayout.BoardRight / 2f, BattleLayout.ScreenH);
            var right = UIFactory.Image(holder, "B", new Color(kb.r, kb.g, kb.b, alpha), SpriteFactory.Gradient);
            UIFactory.Place(right.rectTransform, BattleLayout.BoardRight / 2f, 0, BattleLayout.BoardRight / 2f, BattleLayout.ScreenH);
            var g = holder.gameObject.AddComponent<CanvasGroup>();
            g.blocksRaycasts = false;
            holder.SetAsFirstSibling(); // バナー・数字より下
            StartCoroutine(GlowRoutine(g, PresentationTiming.ReactionGlow));
        }

        IEnumerator GlowRoutine(CanvasGroup g, float duration)
        {
            yield return Tweener.Fade(g, 0, 1, duration * 0.25f);
            yield return Tweener.Fade(g, 1, 0, duration * 0.75f);
            if (g != null) Destroy(g.gameObject);
        }

        /// <summary>残響の生成：残響欄のその属性の位置に、属性色の小さなマーカー（残響アイコン）を出す。</summary>
        void SpawnEchoMarker(int player, CardColor col, int amount)
        {
            var panel = player == Human ? myResPanel : oppResPanel;
            if (panel == null) return;
            var cell = panel.Find("Res_" + col) as RectTransform;
            var anchor = cell != null ? cell : panel;
            Vector2 at = overlay.InverseTransformPoint(anchor.TransformPoint(anchor.rect.center));
            var k = Palette.Of(col);
            var marker = UIFactory.Image(overlay, "EchoMarker", Palette.Dark(col), SpriteFactory.Circle);
            var rt = marker.rectTransform;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(40, 40);
            rt.anchoredPosition = at;
            UIFactory.AddOutline(marker, k, 2f);
            var tex = GraphicsProvider.Get(CardSkin.EchoIconKey(col));
            if (tex != null) { var r = UIFactory.Raw(marker.transform, "Icon", tex, Color.white); UIFactory.Center(r.rectTransform, 36, 36); }
            else { var ic = CardArtProvider.ColorIcon(col); if (ic != null) { var r = UIFactory.Raw(marker.transform, "Icon", ic, Palette.Light(col)); UIFactory.Center(r.rectTransform, 28, 28); } }
            var num = UIFactory.Text(marker.transform, "N", "+" + amount, 20, Palette.Light(col), TextAnchor.MiddleLeft, FontStyle.Bold);
            num.horizontalOverflow = HorizontalWrapMode.Overflow;
            UIFactory.Place(num.rectTransform, 42, 8, 60, 24);
            UIFactory.AddOutline(num, Color.black, 1.5f);
            var g = marker.gameObject.AddComponent<CanvasGroup>();
            g.blocksRaycasts = false;
            StartCoroutine(Tweener.Run(PresentationTiming.EchoMarkerShow, t =>
            {
                if (rt == null) return;
                float s = t < 0.2f ? Mathf.Lerp(0.3f, 1.25f, t / 0.2f) : Mathf.Lerp(1.25f, 1f, Mathf.Min(1f, (t - 0.2f) / 0.2f));
                rt.localScale = Vector3.one * s;
                rt.anchoredPosition = at + new Vector2(0, 46f * Tweener.EaseOut(t));
                g.alpha = t < 0.7f ? 1f : 1f - (t - 0.7f) / 0.3f;
            }));
            StartCoroutine(DestroyAfter(marker.gameObject, PresentationTiming.EchoMarkerShow + 0.05f));
        }

        /// <summary>決着：勝ち＝金、負け＝青灰、引き分け＝灰の全面の光。</summary>
        void SpawnResultFlash(int winner)
        {
            if (overlay == null) return;
            Color c = winner == Human ? Palette.Accent : winner == Cpu ? new Color(0.35f, 0.42f, 0.70f) : new Color(0.7f, 0.7f, 0.75f);
            var img = UIFactory.Image(overlay, "ResultFlash", new Color(c.r, c.g, c.b, 0.55f), SpriteFactory.Gradient);
            UIFactory.Stretch(img.rectTransform);
            var g = img.gameObject.AddComponent<CanvasGroup>();
            g.blocksRaycasts = false;
            StartCoroutine(GlowRoutine(g, PresentationTiming.ResultFlash));
        }

        /// <summary>手札破壊で捨てたカードを表向きで見せる（約 1 秒。並行）。</summary>
        void SpawnDiscardedCard(string defId, int player)
        {
            var def = defId != null && CardDatabase.Exists(defId) ? CardDatabase.Get(defId) : null;
            if (def == null) return;
            RemoveOverlayChildren("Discarded");
            var holder = UIFactory.Rect(overlay, "Discarded");
            UIFactory.Center(holder, 220, 308, 210, 0);
            var cv = CardView.Create(holder, def, 0, player, CardViewMode.Full, 220, 308);
            UIFactory.Stretch(cv.Root);
            cv.GetComponent<Image>().raycastTarget = false;
            var label = UIFactory.Text(holder, "Who", player == Human ? "あなたの手札から捨てられた" : "CPUの手札から捨てられた", 22, player == Human ? Palette.Target : Palette.Highlight, TextAnchor.MiddleCenter, FontStyle.Bold);
            label.horizontalOverflow = HorizontalWrapMode.Overflow;
            label.rectTransform.anchorMin = new Vector2(0, 1); label.rectTransform.anchorMax = new Vector2(1, 1);
            label.rectTransform.pivot = new Vector2(0.5f, 0); label.rectTransform.sizeDelta = new Vector2(0, 40); label.rectTransform.anchoredPosition = new Vector2(0, 6);
            UIFactory.AddOutline(label, Color.black, 1.5f);
            var g = holder.gameObject.AddComponent<CanvasGroup>();
            g.blocksRaycasts = false;
            StartCoroutine(ShowAndFade(holder, g, 0.6f, PresentationTiming.DiscardShow));
        }

        static bool HasEffect(string defId, EffectKind kind)
        {
            var def = defId != null && CardDatabase.Exists(defId) ? CardDatabase.Get(defId) : null;
            if (def == null) return false;
            foreach (var ef in def.Effects) if (ef.Kind == kind) return true;
            return false;
        }

        IEnumerator PopupAt(RectTransform anchor, string text, Color color, float duration)
        {
            return PopupAt(anchor, text, color, duration, Vector2.zero, 40);
        }

        IEnumerator PopupAt(RectTransform anchor, string text, Color color, float duration, Vector2 offset, int fontSize)
        {
            if (anchor == null) yield break;
            var t = UIFactory.Text(overlay, "Popup", text, fontSize, color, TextAnchor.MiddleCenter, FontStyle.Bold);
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            UIFactory.AddOutline(t, Color.black, 2f);
            var rt = t.rectTransform;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(240, 60);
            Vector3 world = anchor.TransformPoint(anchor.rect.center);
            Vector2 local = (Vector2)overlay.InverseTransformPoint(world) + offset;
            rt.anchoredPosition = local;
            var g = t.gameObject.AddComponent<CanvasGroup>();
            g.blocksRaycasts = false;
            CoroutineHost.Start(Tweener.Move(rt, local, local + new Vector2(0, 50), duration + 0.3f));
            CoroutineHost.Start(DelayedFadeDestroy(g, duration, 0.3f));
            yield return Tweener.Wait(duration);
        }

        IEnumerator DelayedFadeDestroy(CanvasGroup g, float delay, float fade)
        {
            yield return Tweener.Wait(delay);
            yield return Tweener.Fade(g, 1, 0, fade);
            if (g != null) Destroy(g.gameObject);
        }

        void ShowToast(string msg)
        {
            if (string.IsNullOrEmpty(msg)) return;
            toastText.text = msg;
            if (toastRoutine != null) StopCoroutine(toastRoutine);
            toastRoutine = StartCoroutine(ToastRoutine());
        }

        IEnumerator ToastRoutine()
        {
            toastGroup.alpha = 1;
            yield return new WaitForSecondsRealtime(1.6f);
            float t = 0;
            while (t < 0.3f) { t += Time.unscaledDeltaTime; toastGroup.alpha = 1 - t / 0.3f; yield return null; }
            toastGroup.alpha = 0;
        }

        void AddLog(string line, string linkDefId = null)
        {
            if (string.IsNullOrEmpty(line) || logContent == null) return;
            var t = UIFactory.Text(logContent, "LogRow", line, 16, Palette.Text, TextAnchor.UpperLeft);
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            t.raycastTarget = true; // ホイールのスクロールは親の ScrollRect に届く
            var link = t.gameObject.AddComponent<LogRowLink>();
            link.DefId = linkDefId;
            link.Clicked = OnLogRowClicked;
            logRows.Add(t);
            while (logRows.Count > MaxLogRows)
            {
                if (logRows[0] != null) Destroy(logRows[0].gameObject);
                logRows.RemoveAt(0);
            }
            logDirty = true;
        }

        void LateUpdate()
        {
            if (!logDirty || logContent == null) return;
            logDirty = false;
            Canvas.ForceUpdateCanvases();
            if (logScroll != null) logScroll.verticalNormalizedPosition = 0f;
        }

        void OnLogRowClicked(LogRowLink row)
        {
            if (row == null || row.DefId == null || !CardDatabase.Exists(row.DefId)) return;
            OpenZoom(CardDatabase.Get(row.DefId), 0, Human, false);
        }

        /// <summary>AutoTest 用: カードに結び付いたログの行のうち最後のものをクリックしたことにする。開けたら true。</summary>
        public bool ClickLastLinkedLogRow()
        {
            for (int i = logRows.Count - 1; i >= 0; i--)
            {
                var l = logRows[i] != null ? logRows[i].GetComponent<LogRowLink>() : null;
                if (l != null && l.DefId != null) { OnLogRowClicked(l); return ZoomOpen; }
            }
            return false;
        }

        // ================================================================== 盤面の同期

        CardView Find(int id, string zone)
        {
            CardView v;
            if (views.TryGetValue(zone + id, out v)) return v;
            // スタックに圧縮された個体は、そのスタックを表すビューで演出する
            int r;
            if (zone == "battle" && stackRep.TryGetValue(id, out r) && views.TryGetValue(zone + r, out v)) return v;
            return null;
        }

        /// <summary>スタックを構成する個体 ID（並び順）。スタックでなければその個体だけ。</summary>
        List<int> StackOf(int repId)
        {
            List<int> list;
            return stackMembers.TryGetValue(repId, out list) ? list : new List<int> { repId };
        }

        /// <summary>
        /// スタックをクリックしたときに操作する 1 体を選ぶ。合否はエンジンの列挙（ISM の強調・攻撃可否）に従い、UI では判定し直さない。
        /// 末尾の個体から選ぶ（行動した個体が別スタックに分かれても、元のスタックのビューが残るように）。
        /// </summary>
        int PickStackMember(CardView v)
        {
            var members = StackOf(v.InstanceId);
            if (members.Count <= 1) return v.InstanceId;
            var st = ism.State;
            int owner = v.Owner;
            if (st == UiState.ReactTarget)
            {
                int pick = UnitStacks.PickMember(members, id => ism.IsHighlighted(Target.ToUnit(id, owner)) && !ism.IsReactPicked(Target.ToUnit(id, owner)));
                if (pick < 0) pick = UnitStacks.PickMember(members, id => ism.IsReactPicked(Target.ToUnit(id, owner)));
                if (pick >= 0) return pick;
            }
            else if (st == UiState.Targeting || st == UiState.AttackSelect)
            {
                if (st == UiState.AttackSelect && members.Contains(ism.SelectedAttacker))
                {
                    // 攻撃者を選んだスタック自身をもう一度押した（候補でなければ ISM が取り消す）
                    bool anyTarget = false;
                    foreach (var id in members) if (ism.IsHighlighted(Target.ToUnit(id, v.Owner))) anyTarget = true;
                    if (!anyTarget) return ism.SelectedAttacker;
                }
                int pick = UnitStacks.PickMember(members, id => ism.IsHighlighted(Target.ToUnit(id, owner)));
                if (pick >= 0) return pick;
            }
            else if (v.Owner == Human)
            {
                int pick = UnitStacks.PickMember(members, id => engine.CheckAttacker(Human, id) == FailReason.None);
                if (pick >= 0) return pick;
            }
            return members[members.Count - 1];
        }

        void SyncBoard()
        {
            if (mirror == null) return;
            var keep = new HashSet<string>();
            SyncZone(mirror.P[Human].Hand, "hand", myHandRow, CardViewMode.Hand, BattleLayout.HandCardW, BattleLayout.HandCardH, keep);
            SyncZone(mirror.P[Cpu].Hand, "ohand", oppHandRow, CardViewMode.Back, BattleLayout.OppHandCardW, BattleLayout.OppHandCardH, keep);
            stackRep.Clear(); stackMembers.Clear();
            SyncBattleZone(mirror.P[Human].Battle, myBattleRow, keep);
            SyncBattleZone(mirror.P[Cpu].Battle, oppBattleRow, keep);

            // 消えたカードをフェードアウト
            var remove = new List<string>();
            foreach (var kv in views) if (!keep.Contains(kv.Key)) remove.Add(kv.Key);
            foreach (var k in remove)
            {
                var v = views[k];
                views.Remove(k);
                if (v == null) continue;
                if (hoveredId == v.InstanceId) ClearDetail();
                StartCoroutine(FadeOutView(v));
            }

            // 手札の間隔
            int n = mirror.P[Human].Hand.Count;
            myHandLayout.spacing = n <= 1 ? 8 : Mathf.Min(8f, (BoardW - n * BattleLayout.HandCardW) / (n - 1));

            SyncEnergy(oppEnergyRow, mirror.P[Cpu], mirror.Active == Cpu);
            SyncEnergy(myEnergyRow, mirror.P[Human], mirror.Active == Human);
            SyncLeaders();
            SyncResonance(myResPanel, Human, ref resSig0);
            SyncResonance(oppResPanel, Cpu, ref resSig1);
            SyncFusion();
            RefreshInteraction();
        }

        void SyncZone(List<MirrorCard> cards, string zone, RectTransform row, CardViewMode mode, float w, float h, HashSet<string> keep)
        {
            bool changed = false;
            for (int i = 0; i < cards.Count; i++)
            {
                var m = cards[i];
                string key = zone + m.Id;
                keep.Add(key);
                CardView v;
                if (!views.TryGetValue(key, out v) || v == null)
                {
                    v = CardView.Create(row, m.Def, m.Id, m.Owner, mode, w, h);
                    v.Clicked = OnCardClicked;
                    v.HoverEnter = OnCardHover;
                    v.HoverExit = OnCardHoverExit;
                    views[key] = v;
                    changed = true;
                }
                if (v.transform.GetSiblingIndex() != i) { v.transform.SetSiblingIndex(i); changed = true; }
                if (mode == CardViewMode.Battle) v.SetUnitState(m);
                if (mode == CardViewMode.Hand && mirror != null && m.Owner == Human)
                {
                    // 実効コスト（接触 −1 などの軽減を反映。元コストは取り消し線で併記）。MC-20261215-05: 写し（BoardMirror）から求める
                    v.SetCostState(mirror.EffectiveCost(m));
                }
                if (mode != CardViewMode.Back) v.SetMarker(GenMarker(m), true);
            }
            if (changed) LayoutRebuilder.ForceRebuildLayoutImmediate(row);
        }

        /// <summary>
        /// 盤面の同名スタック表示。カード ID が同じで個体状態（実効攻撃力・実効体力・蓄積ダメージ・付与状態・行動済み／召喚酔いの別・
        /// 生成済みマーカー）がすべて同じユニットが 5 体以上（UnitStacks.MinStack）いるとき、その組を 1 枚に圧縮し「×N」バッジで体数を示す。
        /// 4 体以下の組は個別表示のまま。状態が 1 つでも違えば別の組。
        /// スタックは構成個体のうち盤面で最も前の位置に置く。代表の個体は、既にビューを持つ個体を優先する（表示が入れ替わらないように）。
        /// </summary>
        void SyncBattleZone(List<MirrorCard> cards, RectTransform row, HashSet<string> keep)
        {
            var groups = UnitStacks.Group(cards, GenMarker);
            bool changed = false;
            for (int i = 0; i < groups.Count; i++)
            {
                var g = groups[i];
                MirrorCard m = g[0];
                foreach (var c in g) { CardView ex; if (views.TryGetValue("battle" + c.Id, out ex) && ex != null) { m = c; break; } }
                var ids = new List<int>();
                foreach (var c in g) { ids.Add(c.Id); stackRep[c.Id] = m.Id; }
                stackMembers[m.Id] = ids;
                string key = "battle" + m.Id;
                keep.Add(key);
                CardView v;
                if (!views.TryGetValue(key, out v) || v == null)
                {
                    v = CardView.Create(row, m.Def, m.Id, m.Owner, CardViewMode.Battle, BattleLayout.BattleCardW, BattleLayout.BattleCardH);
                    v.Clicked = OnCardClicked;
                    v.HoverEnter = OnCardHover;
                    v.HoverExit = OnCardHoverExit;
                    views[key] = v;
                    changed = true;
                }
                if (v.transform.GetSiblingIndex() != i) { v.transform.SetSiblingIndex(i); changed = true; }
                v.SetUnitState(m);
                v.SetMarker(GenMarker(m), true);
                v.SetStackCount(g.Count);
            }
            if (changed) LayoutRebuilder.ForceRebuildLayoutImmediate(row);
        }

        IEnumerator FadeOutView(CardView v)
        {
            if (v == null) yield break;
            // レイアウトから外してオーバーレイ上でフェード
            Vector3 pos = v.Root.position;
            v.transform.SetParent(overlay, true);
            v.Root.position = pos;
            v.Clicked = null; v.HoverEnter = null; v.HoverExit = null;
            var img = v.GetComponent<Image>(); if (img != null) img.raycastTarget = false;
            var g = v.gameObject.AddComponent<CanvasGroup>();
            g.blocksRaycasts = false;
            yield return Tweener.Run(0.35f, k => { if (v != null) { g.alpha = 1 - k; v.Body.localScale = Vector3.one * (1 + 0.2f * k); } });
            if (v != null) Destroy(v.gameObject);
        }

        void SyncEnergy(RectTransform row, MirrorPlayer p, bool active)
        {
            // 内容が変わったときだけ作り直す
            var sb = new System.Text.StringBuilder();
            foreach (var e in p.Energy) sb.Append(e.DefId[0]).Append((int)EnergyColor(e)).Append(e.Tapped ? 't' : 'u');
            sb.Append('|').Append(active).Append(p.ChargeAllowance).Append(p.ChargesUsed);
            string sig = sb.ToString();
            string old;
            if (energySig.TryGetValue(row, out old) && old == sig) return;
            energySig[row] = sig;
            UIFactory.Clear(row);
            var total = UIFactory.Panel(row, "Total", new Color(0, 0, 0, 0.45f), false);
            total.gameObject.AddComponent<LayoutElement>().preferredWidth = 190;
            total.rectTransform.sizeDelta = new Vector2(190, 44);
            var tt = UIFactory.Text(total.transform, "T", "エネルギー " + p.UntappedEnergy + "/" + p.Energy.Count, 20, Palette.Text, TextAnchor.MiddleCenter, FontStyle.Bold);
            UIFactory.Stretch(tt.rectTransform);
            if (active)
            {
                // チャージ残り回数（2 回チャージできるときは強調）
                int left = Mathf.Max(0, p.ChargesLeft);
                var cchip = UIFactory.Panel(row, "ChargeLeft", left == 0 ? new Color(0.2f, 0.2f, 0.25f, 0.9f) : (p.ChargeAllowance >= 2 ? Palette.Accent : new Color(0.25f, 0.45f, 0.35f)), false);
                cchip.rectTransform.sizeDelta = new Vector2(170, 44);
                cchip.gameObject.AddComponent<LayoutElement>().preferredWidth = 170;
                var ct = UIFactory.Text(cchip.transform, "T", "チャージ 残り" + left + (p.ChargeAllowance >= 2 ? "/" + p.ChargeAllowance : ""), 20, left == 0 ? Palette.TextDim : Color.white);
                UIFactory.Stretch(ct.rectTransform);
                UIFactory.AddOutline(ct, Color.black, 1.2f);
            }
            // 属性別のチップ（持っている色だけを ColorOrder の順に詰める。幅は盤面の幅 1200 に収まるよう可変: review_C B-1）
            var held = new List<CardColor>();
            var allN = new int[Rules.ColorCount];
            var unN = new int[Rules.ColorCount];
            foreach (var e in p.Energy)
            {
                int ci = (int)EnergyColor(e);
                if (ci < 0 || ci >= Rules.ColorCount) continue;
                allN[ci]++; if (!e.Tapped) unN[ci]++;
            }
            foreach (var col in Rules.ColorOrder) if (allN[(int)col] > 0) held.Add(col);
            const float totalW = 190, chargeW = 170, spacing = 8, maxChip = 122;
            float fixedW = totalW + (active ? chargeW + spacing : 0);
            float chipW = maxChip;
            if (held.Count > 0)
            {
                float avail = BoardW - fixedW - spacing * held.Count;
                chipW = Mathf.Floor(Mathf.Min(maxChip, avail / held.Count));
            }
            LastEnergyChipWidth = held.Count > 0 ? chipW : 0;
            LastEnergyRowWidth = fixedW + held.Count * (chipW + spacing);
            bool showName = chipW >= EnergyNameMinChipW; // 狭いときは「アイコン＋2/3」（アイコンで属性がわかる）
            foreach (var col in held)
            {
                int all = allN[(int)col], un = unN[(int)col];
                var chip = UIFactory.Panel(row, "Chip_" + col, un > 0 ? Palette.Of(col) : Palette.Dark(col), false);
                chip.rectTransform.sizeDelta = new Vector2(chipW, 44);
                chip.gameObject.AddComponent<LayoutElement>().preferredWidth = chipW;
                UIFactory.AddOutline(chip, Palette.Of(col), 1.5f);
                var icon = CardArtProvider.ColorIcon(col);
                if (icon != null)
                {
                    var r = UIFactory.Raw(chip.transform, "Icon", icon, un > 0 ? Color.white : new Color(1, 1, 1, 0.5f));
                    UIFactory.Place(r.rectTransform, 6, 6, 32, 32);
                }
                string num = un + "/" + all;
                // 名前を付けても文字がアイコンにかからないときだけ名前を出す（全角 1 文字 ≈ 20px、数字・斜線 ≈ 11px、空白 5px で見積もり、余白 10px）。
                // 例: 幅 122 で「闇 10/12」は収まらないので「10/12」だけにする（アイコンで属性がわかる）。
                bool nameFits = showName && Rules.ColorName(col).Length * 20 + 5 + num.Length * 11 + 10 <= chipW - 38 - 8;
                var t = UIFactory.Text(chip.transform, "T", (nameFits ? Rules.ColorName(col) + " " : "") + num, 20, Color.white, TextAnchor.MiddleRight, FontStyle.Bold);
                t.horizontalOverflow = HorizontalWrapMode.Overflow;
                UIFactory.Stretch(t.rectTransform, 38, 0, 8, 0);
                UIFactory.AddOutline(t, Color.black, 1.2f);
                // MC-20261215-02: チャージ済みカード 1 枚ごとの色帯（選んだ属性の色。タップ済みは暗く、複合属性カードは白い縁）
                var band = UIFactory.Rect(chip.transform, "Band");
                band.anchorMin = new Vector2(0, 0); band.anchorMax = new Vector2(1, 0); band.pivot = new Vector2(0.5f, 0);
                band.offsetMin = new Vector2(4, 2); band.offsetMax = new Vector2(-4, 7);
                int nCards = 0;
                foreach (var e in p.Energy) if (EnergyColor(e) == col) nCards++;
                float segW = nCards > 0 ? Mathf.Max(1f, (chipW - 8 - (nCards - 1)) / nCards) : 0;
                int si = 0;
                foreach (var e in p.Energy)
                {
                    if (EnergyColor(e) != col) continue;
                    var seg = UIFactory.Image(band, "Seg", e.Tapped ? Palette.Dark(col) : Palette.Light(col), null);
                    var srt = seg.rectTransform;
                    srt.anchorMin = new Vector2(0, 0); srt.anchorMax = new Vector2(0, 1); srt.pivot = new Vector2(0, 0.5f);
                    srt.sizeDelta = new Vector2(segW, 0); srt.anchoredPosition = new Vector2(si * (segW + 1), 0);
                    if (e.Def != null && e.Def.IsMultiColor) UIFactory.AddOutline(seg, Color.white, 1f);
                    si++;
                }
            }
        }

        /// <summary>エネルギーの属性（チャージで選んだ属性。未設定の写しは主属性）。</summary>
        static CardColor EnergyColor(MirrorCard e)
        {
            if (e.ChargeColor != CardColor.Neutral) return e.ChargeColor;
            var d = e.Def;
            return d != null ? d.Color : CardColor.Neutral;
        }

        /// <summary>このターン、残響の生成（頻度制限）を使ったカードのマーカー。MC-20261215-05: 写し（BoardMirror）から求める。</summary>
        string GenMarker(MirrorCard m)
        {
            return mirror != null ? mirror.GenMarker(m) : null;
        }

        /// <summary>残響の属性別表示（両者公開。属性表示順 火・水・風・土・光・闇）と効果生成の残り回数。</summary>
        void SyncResonance(RectTransform panel, int player, ref string sig)
        {
            if (panel == null || mirror == null) return;
            var mp = mirror.P[player];
            int genLeft = mp.EffectGenLeft; // MC-20261215-05: 写し（BoardMirror）から求める（演出の途中で先の値が見えない）
            var sb = new System.Text.StringBuilder();
            foreach (var v in mp.Resonance) sb.Append(v).Append(',');
            sb.Append(genLeft);
            string ns = sb.ToString();
            if (ns == sig) return;
            sig = ns;
            UIFactory.Clear(panel);
            var bg = UIFactory.Panel(panel, "Bg", new Color(0.05f, 0.06f, 0.09f, 0.85f), false);
            UIFactory.Stretch(bg.rectTransform);
            UIFactory.AddOutline(bg, new Color(1, 1, 1, 0.15f), 1.5f);
            var title = UIFactory.Text(panel, "Title", (player == Human ? "あなたの残響 " : "CPUの残響 ") + mp.ResonanceTotal + "/" + Rules.ResonanceCap, 18, Palette.Text, TextAnchor.MiddleLeft, FontStyle.Bold);
            UIFactory.Place(title.rectTransform, 10, 4, 232, 26);
            var gen = UIFactory.Text(panel, "GenLeft", "効果生成 残り" + genLeft + "/" + Rules.EffectGenCapPerTurn, 15, genLeft > 0 ? Palette.TextDim : new Color(1f, 0.6f, 0.5f), TextAnchor.MiddleLeft);
            UIFactory.Place(gen.rectTransform, 10, 28, 232, 22);
            int i = 0;
            foreach (var c in Rules.NonNeutralColors)
            {
                int n = mp.Resonance[(int)c];
                var cell = UIFactory.Image(panel, "Res_" + c, n > 0 ? Palette.Dark(c) : new Color(0.12f, 0.12f, 0.15f), SpriteFactory.Rounded);
                UIFactory.Place(cell.rectTransform, 8 + i * 39, 54, 36, 62);
                UIFactory.AddOutline(cell, n > 0 ? Palette.Of(c) : new Color(1, 1, 1, 0.15f), 1.5f);
                // MC-20261215-10: 残響アイコン（Resources/Graphics/icon_echo_<属性>）。無ければ属性アイコンで代用
                var echo = GraphicsProvider.Get(CardSkin.EchoIconKey(c));
                var tex = echo != null ? echo : CardArtProvider.ColorIcon(c);
                if (tex != null)
                {
                    var r = UIFactory.Raw(cell.transform, "Icon", tex, echo != null ? (n > 0 ? Color.white : new Color(1, 1, 1, 0.3f)) : (n > 0 ? Palette.Light(c) : new Color(1, 1, 1, 0.3f)));
                    UIFactory.Place(r.rectTransform, 2, 2, 32, 32);
                }
                var name = UIFactory.Text(cell.transform, "Name", Rules.ColorName(c), 13, n > 0 ? Color.white : Palette.TextDim, TextAnchor.UpperCenter);
                UIFactory.Place(name.rectTransform, 0, 30, 36, 16);
                var num = UIFactory.Text(cell.transform, "N", n.ToString(), 18, n > 0 ? Color.white : Palette.TextDim, TextAnchor.MiddleCenter, FontStyle.Bold);
                UIFactory.Place(num.rectTransform, 0, 42, 36, 20);
                UIFactory.AddOutline(num, Color.black, 1.2f);
                i++;
            }
        }

        /// <summary>中心地ゲージ（融合度）と段階効果の常時表示。</summary>
        void SyncFusion()
        {
            if (fusionPanel == null || mirror == null) return;
            int gauge = mirror.FusionGauge;
            int max = engine != null ? engine.State.Config.MaxFusionGauge : 12;
            string ns = gauge + "/" + max;
            if (ns == fusionSig) return;
            if (InTutorial) { fusionSig = ns; DrawCappedFusion(gauge, max); return; }
            fusionSig = ns;
            UIFactory.Clear(fusionPanel);
            var bg = UIFactory.Panel(fusionPanel, "Bg", new Color(0.05f, 0.06f, 0.09f, 0.85f), false);
            UIFactory.Stretch(bg.rectTransform);
            UIFactory.AddOutline(bg, Palette.Accent * new Color(1, 1, 1, 0.5f), 1.5f);
            var cur = FusionStage.None;
            foreach (var st in Rules.StageOrder) if (gauge >= (int)st) cur = st;
            var title = UIFactory.Text(fusionPanel, "Title", "境界融合 " + gauge + "/" + max, 20, Palette.Accent, TextAnchor.MiddleLeft, FontStyle.Bold);
            UIFactory.Place(title.rectTransform, 10, 4, 232, 28);
            var stageT = UIFactory.Text(fusionPanel, "Stage", "段階：" + Rules.StageName(cur), 17, cur == FusionStage.None ? Palette.TextDim : Color.white, TextAnchor.MiddleLeft, FontStyle.Bold);
            UIFactory.Place(stageT.rectTransform, 10, 32, 232, 24);
            // ゲージ（1 マス＝融合度 1。段階の境目に目盛り）
            float cellW = (230f - (max - 1) * 2f) / Mathf.Max(1, max);
            for (int i = 0; i < max; i++)
            {
                bool on = i < gauge;
                var seg = UIFactory.Image(fusionPanel, "G" + i, on ? Palette.Accent : new Color(0.2f, 0.2f, 0.25f), null);
                UIFactory.Place(seg.rectTransform, 10 + i * (cellW + 2), 60, cellW, 16);
                foreach (var st in Rules.StageOrder)
                    if ((int)st == i + 1)
                    {
                        var tick = UIFactory.Text(fusionPanel, "T" + i, ((int)st).ToString(), 12, gauge >= (int)st ? Palette.Accent : Palette.TextDim, TextAnchor.MiddleCenter);
                        UIFactory.Place(tick.rectTransform, 10 + i * (cellW + 2) - 6, 78, cellW + 12, 16);
                        tick.horizontalOverflow = HorizontalWrapMode.Overflow;
                    }
            }
            float y = 100;
            foreach (var st in Rules.StageOrder)
            {
                bool reached = gauge >= (int)st;
                var head = UIFactory.Text(fusionPanel, "H" + st, ((int)st) + " " + Rules.StageName(st) + (reached ? "（到達）" : ""), 16, reached ? Palette.Accent : Palette.TextDim, TextAnchor.MiddleLeft, FontStyle.Bold);
                UIFactory.Place(head.rectTransform, 10, y, 232, 22);
                var body = UIFactory.Text(fusionPanel, "B" + st, Rules.StageEffectText(st), 14, reached ? Color.white : new Color(0.55f, 0.56f, 0.62f), TextAnchor.UpperLeft);
                UIFactory.Place(body.rectTransform, 14, y + 22, 228, 50);
                y += 74;
            }
        }

        // ------------------------------------------------------------ AutoTest 用（エネルギー欄の実測と、演出だけの再生）

        /// <summary>エネルギー欄の実測結果（行のローカル座標。行の左端が Left=0 になるよう揃える）。</summary>
        public struct EnergyRowMeasure
        {
            public int Children, Chips, NamedChips;
            public float SumWidth, Left, Right, RowWidth;
            /// <summary>属性名つきのチップで、文字がアイコン（左 6〜38）にかかる数。</summary>
            public int TextOverIcon;
            public bool Fits { get { return Children > 0 && Left >= -0.5f && Right <= RowWidth + 0.5f && SumWidth <= RowWidth + 0.5f; } }
            public override string ToString()
            {
                return "children=" + Children + " chips=" + Chips + " named=" + NamedChips + " sum=" + SumWidth.ToString("0") + " left=" + Left.ToString("0") + " right=" + Right.ToString("0") + " row=" + RowWidth.ToString("0") + " textOverIcon=" + TextOverIcon;
            }
        }

        public RectTransform EnergyRow(int player) { return player == Human ? myEnergyRow : oppEnergyRow; }

        /// <summary>LayoutRebuilder で配置を確定させてから、行の子要素の RectTransform の実際の幅と左右端を測る（review_C T-a）。</summary>
        public EnergyRowMeasure MeasureEnergyRow(int player)
        {
            var row = EnergyRow(player);
            var m = new EnergyRowMeasure { Left = float.MaxValue, Right = float.MinValue };
            if (row == null) return m;
            Canvas.ForceUpdateCanvases();
            LayoutRebuilder.ForceRebuildLayoutImmediate(row);
            Rect rr = row.rect;
            m.RowWidth = rr.width;
            var corners = new Vector3[4];
            var hl = row.GetComponent<HorizontalLayoutGroup>();
            for (int i = 0; i < row.childCount; i++)
            {
                var c = row.GetChild(i) as RectTransform;
                if (c == null || !c.gameObject.activeSelf) continue;
                c.GetWorldCorners(corners);
                float l = row.InverseTransformPoint(corners[0]).x - rr.xMin;
                float r = row.InverseTransformPoint(corners[2]).x - rr.xMin;
                m.Children++;
                m.SumWidth += r - l;
                m.Left = Mathf.Min(m.Left, l);
                m.Right = Mathf.Max(m.Right, r);
                if (c.name.StartsWith("Chip_", StringComparison.Ordinal))
                {
                    m.Chips++;
                    var t = c.Find("T") != null ? c.Find("T").GetComponent<Text>() : null;
                    if (t != null && t.text.IndexOf(' ') >= 0)
                    {
                        m.NamedChips++;
                        // 右寄せの文字の左端が、アイコンの右端（6+32=38）より左に来ないこと。
                        // アイコンの絵は四辺に余白があるので 2px までは許す（36 未満で重なりとみなす）
                        float textLeft = c.rect.width - 8 - t.preferredWidth;
                        if (textLeft < 36) m.TextOverIcon++;
                    }
                }
            }
            if (hl != null && m.Children > 1) m.SumWidth += hl.spacing * (m.Children - 1);
            if (m.Children == 0) { m.Left = 0; m.Right = 0; }
            return m;
        }

        /// <summary>任意のエネルギーの組をその行に描く（AutoTest で 7 色の場合を必ず通すため）。次の SyncBoard で元に戻る。</summary>
        public void TestRenderEnergy(int player, MirrorPlayer fake, bool active)
        {
            var row = EnergyRow(player);
            if (row == null || fake == null) return;
            SyncEnergy(row, fake, active);
            energySig.Remove(row); // 次の同期で必ず本来の内容に描き直す
        }

        /// <summary>エネルギー欄を本来の内容に描き直す。</summary>
        public void TestRestoreEnergy()
        {
            energySig.Clear();
            if (mirror == null) return;
            SyncEnergy(oppEnergyRow, mirror.P[Cpu], mirror.Active == Cpu);
            SyncEnergy(myEnergyRow, mirror.P[Human], mirror.Active == Human);
        }

        /// <summary>1 つのイベントの演出だけを流す（盤面の写しは変えない。AutoTest の T-c 用）。</summary>
        public IEnumerator TestAnimateOnly(GameEvent e) { return Animate(e); }

        /// <summary>盤面の写しにあるバトルゾーンのユニットの ID（無ければ 0）。</summary>
        /// <summary>AutoTest 用（MC-20261217-06）: 盤面のユニットにマウスを乗せたことにして右上の詳細を出す。出せたら true。</summary>
        public bool TestHoverBattleUnit(int instanceId)
        {
            var v = Find(instanceId, "battle");
            if (v == null) return false;
            OnCardHover(v);
            return detailDef != null;
        }

        public int AnyBattleUnitId(out int owner)
        {
            owner = -1;
            if (mirror == null) return 0;
            for (int p = 0; p < 2; p++) if (mirror.P[p].Battle.Count > 0) { owner = p; return mirror.P[p].Battle[0].Id; }
            return 0;
        }

        /// <summary>オーバーレイにその名前の子があり、（指定があれば）その文字を含む Text を持つか。</summary>
        public bool OverlayHas(string childName, string textContains)
        {
            if (overlay == null) return false;
            for (int i = 0; i < overlay.childCount; i++)
            {
                var c = overlay.GetChild(i);
                if (c.name != childName || !c.gameObject.activeInHierarchy) continue;
                if (string.IsNullOrEmpty(textContains)) return true;
                foreach (var t in c.GetComponentsInChildren<Text>()) if (t.text.Contains(textContains)) return true;
            }
            return false;
        }

        /// <summary>
        /// AutoTest 用（MC-20261216-03 B5）: 融合度を直接置く。状態と表示（BoardMirror）の両方を同じ値にして描き直す。
        /// 段階到達の演出・効果は起こさない。TestPaused で止めている間だけ呼ぶ。
        /// </summary>
        public void TestSetFusionGauge(int gauge)
        {
            if (engine == null) return;
            engine.State.FusionGauge = gauge;
            if (mirror != null) mirror.FusionGauge = gauge;
            SyncBoard();
        }

        /// <summary>AutoTest 用: 選択パネルに並んでいるカード（交錯の提示）の枚数。パネルが無ければ 0。</summary>
        public int ChoicePanelCardCount { get { return choicePanel != null && choicePanel.gameObject.activeInHierarchy ? choicePanel.GetComponentsInChildren<CardView>().Length : 0; } }

        /// <summary>今見えているトーストの文（見えていなければ空）。</summary>
        public string VisibleToast { get { return toastGroup != null && toastGroup.alpha > 0.01f && toastText != null ? toastText.text : ""; } }

        void SyncLeaders()
        {
            var me = mirror.P[Human]; var op = mirror.P[Cpu];
            myLifeText.text = Mathf.Max(0, me.Life).ToString();
            oppLifeText.text = Mathf.Max(0, op.Life).ToString();
            if (InTutorial) SyncGoal(op.Life);
            if (InPuzzle && goalSub != null) goalSub.text = PuzzleSession.ProgressText(puzzle.Scenario.Goal, op.Life, op.Battle.Count);
            myLeaderText.text = "山札 " + me.DeckCount + "　墓地 " + me.GraveCount + "\n手札 " + me.Hand.Count;
            oppLeaderText.text = "山札 " + op.DeckCount + "　墓地 " + op.GraveCount + "\n手札 " + op.Hand.Count;
            if (myDeckText != null) myDeckText.text = me.DeckCount.ToString();
            if (oppDeckText != null) oppDeckText.text = op.DeckCount.ToString();
            if (myGraveText != null) myGraveText.text = me.GraveCount.ToString();
            if (oppGraveText != null) oppGraveText.text = op.GraveCount.ToString();
            if (engine != null && engine.State != null)
            {
                var s = engine.State;
                int a = mirror.Active < 0 ? s.Active : mirror.Active;
                turnText.text = (a == Human ? "あなたのターン" : InPuzzle ? "相手のターン" : "CPUのターン") + "（" + Mathf.Max(1, s.PlayerTurnOf(a)) + "ターン目）";
                turnText.color = a == Human ? Palette.Highlight : new Color(1f, 0.6f, 0.55f);
            }
        }

        // ================================================================== 操作表示

        /// <summary>通常の行動（チャージ・使用・攻撃・反応・ターン終了）の入力中か。</summary>
        static bool IsNormalUi(UiState st)
        {
            switch (st)
            {
                case UiState.Idle:
                case UiState.CardMenu:
                case UiState.Targeting:
                case UiState.AttackSelect:
                case UiState.ChargeColor:
                case UiState.ChargeErase:
                case UiState.ReactMenu:
                case UiState.ReactTarget:
                case UiState.LinkMenu:
                    return true;
                default:
                    return false;
            }
        }

        void RefreshInteraction()
        {
            if (ism == null || mirror == null) return;
            var st = ism.State;
            var es = engine.State;
            bool normalPhase = !es.IsOver && !es.InMulligan && es.Pending.Kind == PendingChoiceKind.None && es.Active == Human;
            bool myTurn = normalPhase && IsNormalUi(st) && !playing;
            endTurnButton.interactable = myTurn && st == UiState.Idle && !AutoPlay;
            if (reactButton != null) reactButton.interactable = myTurn && (st == UiState.Idle) && !AutoPlay && mirror.P[Human].ResonanceTotal >= 2;
            bool selecting = st == UiState.Targeting || st == UiState.AttackSelect || st == UiState.ReactTarget;

            // ハイライト（選択中・対象候補の強調）と、選べない対象の減光（エンジンが列挙した候補だけを強調する）
            foreach (var kv in views)
            {
                var v = kv.Value;
                if (v == null) continue;
                bool hl = false; Color c = Palette.Highlight; bool pulse = false; bool unselectable = false;
                if (kv.Key.StartsWith("hand"))
                {
                    if (st == UiState.Mulligan)
                    {
                        bool picked = ism.IsMulliganPicked(v.InstanceId);
                        hl = picked || ism.MulliganCandidates.Contains(v.InstanceId); c = picked ? Palette.Target : Palette.Highlight;
                        v.SetDim(picked);
                        v.SetMarker(picked ? "引き直す" : GenMarker(mirror.FindAny(v.InstanceId)), true);
                    }
                    else if (st == UiState.DiscardChoice)
                    {
                        bool sel = ism.SelectedOption >= 0 && ism.SelectedOption < ism.Options.Count && ism.Options[ism.SelectedOption].CardId == v.InstanceId;
                        hl = true; c = sel ? Palette.Target : Palette.Accent; pulse = sel;
                        v.SetDim(false);
                        v.SetMarker(sel ? "捨てる" : null, true);
                    }
                    else if (st == UiState.Synergy && ism.Options.Exists(o => o.CardId == v.InstanceId))
                    {
                        // MC-20261223-08: アビスのシナジーで山札の下に置く札
                        bool sel = ism.SelectedOption >= 0 && ism.SelectedOption < ism.Options.Count && ism.Options[ism.SelectedOption].CardId == v.InstanceId;
                        hl = true; c = sel ? Palette.Target : Palette.Accent; pulse = sel;
                        v.SetDim(false);
                        v.SetMarker(sel ? "山札の下へ" : null, true);
                    }
                    else if (st == UiState.OwnDiscard)
                    {
                        // MC-20261215-05: 自分が選ぶ捨てる札（候補はエンジンの合法手。候補でない札＝使用中のカードは減光）
                        bool cand = ism.Options.Exists(o => o.CardId == v.InstanceId);
                        bool sel = ism.SelectedOption >= 0 && ism.SelectedOption < ism.Options.Count && ism.Options[ism.SelectedOption].CardId == v.InstanceId;
                        // MC-20261215-07A: 2 回目の選択中は、1 回目に選んだ札に印を付ける（候補ではないので減光）
                        bool first = ism.OwnDiscardStep == 1 && ism.OwnDiscardFirstPick == v.InstanceId;
                        hl = cand; c = sel ? Palette.Target : Palette.Accent; pulse = sel;
                        v.SetDim(!cand);
                        v.SetMarker(sel ? (ism.OwnDiscardToBottom ? "山札の下へ" : "捨てる") : first ? (ism.OwnDiscardFirstToBottom ? "山札の下へ(1)" : "捨てる(1)") : null, true);
                    }
                    else
                    {
                        v.SetDim(false);
                        if (myTurn && st == UiState.Idle && engine.CheckPlay(Human, v.InstanceId) == FailReason.None) { hl = true; c = Palette.Highlight; }
                        bool selCard = (st == UiState.CardMenu || st == UiState.Targeting || st == UiState.ChargeColor || st == UiState.ChargeErase || st == UiState.LinkMenu || (st == UiState.ReactTarget && ism.ReactLinked)) && ism.SelectedCard == v.InstanceId;
                        if (selCard) { hl = true; c = Palette.Accent; }
                        v.Body.anchoredPosition = selCard ? new Vector2(0, 26) : Vector2.zero;
                    }
                }
                else if (kv.Key.StartsWith("battle"))
                {
                    // スタックは構成個体のどれかが候補なら候補として強調する（操作は 1 体分）
                    bool cand = false, picked = false, attacker = false, canAttack = false;
                    foreach (var id in StackOf(v.InstanceId))
                    {
                        var t = Target.ToUnit(id, v.Owner);
                        if (selecting && ism.IsHighlighted(t)) cand = true;
                        if (st == UiState.ReactTarget && ism.IsReactPicked(t)) picked = true;
                        if (st == UiState.Synergy) // MC-20261223-08: ゲートのシナジーの対象
                            for (int oi = 0; oi < ism.Options.Count; oi++)
                                if (ism.Options[oi].Target.SameAs(t)) { cand = true; if (ism.SelectedOption == oi) picked = true; }
                        if (st == UiState.AttackSelect && ism.SelectedAttacker == id) attacker = true;
                        if (myTurn && st == UiState.Idle && v.Owner == Human && engine.CheckAttacker(Human, id) == FailReason.None) canAttack = true;
                    }
                    if (cand)
                    {
                        hl = true; pulse = true;
                        c = picked ? Palette.Accent : Palette.Target;
                    }
                    else if (attacker) { hl = true; c = Palette.Accent; }
                    else if (selecting) unselectable = true; // 選べない対象は減光（攻撃誘引・隠匿の裁定はエンジンの列挙に従う）
                    else if (canAttack) { hl = true; c = Palette.Highlight; }
                }
                v.SetGlow(hl, c, pulse);
                v.SetUnselectable(unselectable);
            }
            bool oppTarget = selecting && ism.IsHighlighted(Target.ToPlayer(Cpu));
            bool myTarget = selecting && ism.IsHighlighted(Target.ToPlayer(Human));
            oppLeaderGlow.enabled = oppTarget;
            myLeaderGlow.enabled = myTarget;
            // 攻撃対象の選択中に本体を選べない（攻撃誘引がいる）なら相手本体を減光する
            oppLeaderDim.enabled = selecting && !oppTarget;
            myLeaderDim.enabled = (st == UiState.Targeting || st == UiState.ReactTarget) && !myTarget;

            // バナー
            string banner = "";
            if (st == UiState.Targeting || st == UiState.AttackSelect || st == UiState.ReactTarget) banner = ism.Prompt();
            else if (st == UiState.CpuTurn && !es.IsOver && InteractionStateMachine.NextActor(es) == Cpu && (es.InMulligan || es.Pending.Kind != PendingChoiceKind.None))
                banner = es.InMulligan ? "CPUがマリガン中…" : "CPUが選択中…";
            else if (session != null && !ScenarioEnded && es.Active == Cpu) banner = "練習：相手は動きません";
            else if (myTurn && st == UiState.Idle && !AutoPlay && !InTutorial && !InPuzzle) banner = HintText(); // チュートリアルは解説の吹き出しで案内する
            bannerText.text = banner;
            bool showSkip = st == UiState.Targeting && ism.TargetOptional;
            bool showCancel = st == UiState.Targeting || st == UiState.AttackSelect;
            skipTargetButton.gameObject.SetActive(showSkip);
            cancelButton.gameObject.SetActive(showCancel);
            // ボタンと重ならないようにバナーの幅を調整
            float rightPad = showSkip ? 490 : (showCancel ? 250 : 10);
            bannerText.rectTransform.offsetMax = new Vector2(-rightPad, 0);
            bannerText.alignment = showCancel ? TextAnchor.MiddleRight : TextAnchor.MiddleCenter;

            // ポップアップと選択パネル
            if (st == UiState.CardMenu) ShowPopup(); else ClearPopup();
            RefreshChoicePanel();
            ConsumeToast();
        }

        // ================================================================== 選択パネル（MC-20261215-02）

        static bool UsesChoicePanel(UiState st)
        {
            switch (st)
            {
                case UiState.Mulligan:
                case UiState.ChargeColor:
                case UiState.ChargeErase:
                case UiState.PendingErase:
                case UiState.Draft:
                case UiState.Contact:
                case UiState.Synergy:
                case UiState.TriggerOrder:
                case UiState.DiscardChoice:
                case UiState.ReactMenu:
                case UiState.ReactTarget:
                case UiState.LinkMenu:
                case UiState.OwnDiscard:
                    return true;
                default:
                    return false;
            }
        }

        string ChoiceSignature()
        {
            var sb = new System.Text.StringBuilder();
            sb.Append(ism.State).Append('|').Append(ism.SelectedOption).Append('|').Append(ism.Options.Count).Append('|').Append(ism.ReactSlot).Append('|').Append(playing).Append('|').Append(ism.OwnDiscardStep);
            foreach (var id in ism.MulliganPicks) sb.Append(id).Append(',');
            if (ism.ReactPicks != null) foreach (var l in ism.ReactPicks) { sb.Append('/'); if (l != null) foreach (var t in l) sb.Append(t).Append(','); }
            if (ism.ErasePicks != null) { sb.Append('#'); foreach (var n in ism.ErasePicks) sb.Append(n).Append(','); }
            return sb.ToString();
        }

        void RefreshChoicePanel()
        {
            var st = ism.State;
            if (!UsesChoicePanel(st) || AutoPlay)
            {
                if (choicePanel != null) { Destroy(choicePanel.gameObject); choicePanel = null; }
                choiceSig = null;
                return;
            }
            string sig = ChoiceSignature();
            if (choicePanel != null && sig == choiceSig) return;
            choiceSig = sig;
            if (choicePanel != null) Destroy(choicePanel.gameObject);

            choicePanel = UIFactory.Rect(overlay, "ChoicePanel");
            bool draft = st == UiState.Draft;
            bool mull = st == UiState.Mulligan;
            int rows = mull ? 0 : (draft ? 0 : ism.Options.Count);
            float rowH = rows > 5 ? 36 : 46, w = 760;
            // MC-20261216-07: 反応の候補一覧は各行に効果文を 2 行目として出す（行を高くし、多いときは画面に収まるよう詰める）
            bool reactRows = st == UiState.ReactMenu || st == UiState.LinkMenu;
            if (reactRows && rows > 0) rowH = Mathf.Clamp(820f / rows - 6f, 40f, 60f);
            // 反応の対象選択中は、選んでいる反応の効果文をタイトルの下に出す
            string reactText = st == UiState.ReactTarget && ism.ActiveReaction != null ? Rules.ReactionEffectText(ism.ActiveReaction) : "";
            float effectH = reactText.Length > 0 ? 44 : 0;
            float listH = draft ? 280 : rows * (rowH + 6);
            float h = 70 + effectH + listH + 70 + (mull ? 40 : 0);
            choicePanel.anchorMin = choicePanel.anchorMax = choicePanel.pivot = new Vector2(0.5f, 0.5f);
            choicePanel.sizeDelta = new Vector2(w, h);
            // 盤面の中央（手札にかからない高さ）。マリガン・手札選択は手札を見せるため上寄せ
            float cy = (mull || st == UiState.DiscardChoice || st == UiState.OwnDiscard || st == UiState.Synergy) ? 150 : 60;
            // 反応の対象選択中は盤面のユニットを見せるため、手札の上に置く（候補が多いときは中央）
            if (st == UiState.ReactTarget && rows <= 4) cy = 540 - 1080 + h / 2 + 20;
            choicePanel.anchoredPosition = new Vector2(BoardX + BoardW / 2 - 960, cy);
            var bg = UIFactory.Panel(choicePanel, "Bg", new Color(0.06f, 0.07f, 0.11f, 0.96f));
            UIFactory.Stretch(bg.rectTransform);
            UIFactory.AddOutline(bg, Palette.Accent, 2f);
            var title = UIFactory.Text(choicePanel, "Title", ism.Prompt(), 22, Palette.Accent, TextAnchor.MiddleLeft, FontStyle.Bold);
            UIFactory.Place(title.rectTransform, 18, 8, w - 36, 56);
            title.resizeTextForBestFit = true; title.resizeTextMinSize = 14; title.resizeTextMaxSize = 22;

            float y = 70;
            if (effectH > 0)
            {
                var eff = UIFactory.Text(choicePanel, "ReactionEffect", "効果：" + UIFactory.SafeText(reactText) + "（特に記載がなければそのターン中）", 17, Palette.Text, TextAnchor.UpperLeft);
                UIFactory.Place(eff.rectTransform, 18, y - 6, w - 36, effectH);
                eff.resizeTextForBestFit = true; eff.resizeTextMinSize = 11; eff.resizeTextMaxSize = 17;
                y += effectH;
            }
            if (mull)
            {
                var info = UIFactory.Text(choicePanel, "Info", "手札をクリックして引き直すカードを選びます（" + ism.MulliganPicks.Count + "枚選択中）", 20, Palette.Text, TextAnchor.MiddleLeft);
                UIFactory.Place(info.rectTransform, 18, y, w - 36, 36);
                y += 40;
            }
            else if (draft)
            {
                // 交錯：提示 2 枚をカードで見せる
                float cw = 180, ch = 252, gap = 40;
                float x0 = (w - (ism.Options.Count * cw + (ism.Options.Count - 1) * gap)) / 2;
                for (int i = 0; i < ism.Options.Count; i++)
                {
                    var o = ism.Options[i];
                    if (o.DefId == null || !CardDatabase.Exists(o.DefId)) continue;
                    var cv = CardView.Create(choicePanel, CardDatabase.Get(o.DefId), 0, Human, CardViewMode.Full, cw, ch);
                    UIFactory.Place(cv.Root, x0 + i * (cw + gap), y + 10, cw, ch);
                    cv.SetGlow(ism.SelectedOption == i, Palette.Accent, ism.SelectedOption == i);
                    int idx = i;
                    cv.Clicked = (v, e) => { if (e.button == PointerEventData.InputButton.Left) OnChoiceOption(idx); };
                }
                y += listH;
            }
            else
            {
                for (int i = 0; i < ism.Options.Count; i++)
                {
                    var o = ism.Options[i];
                    BuildOptionRow(o, i, 18, y, w - 36, rowH);
                    y += rowH + 6;
                }
            }

            // 確定・キャンセル
            float by = h - 62;
            bool confirmable = st == UiState.Mulligan || st == UiState.ChargeErase || st == UiState.PendingErase || st == UiState.Draft
                || st == UiState.Contact || st == UiState.Synergy || st == UiState.TriggerOrder || st == UiState.DiscardChoice || st == UiState.ReactTarget || st == UiState.OwnDiscard;
            if (confirmable)
            {
                string label = st == UiState.Mulligan ? (ism.MulliganPicks.Count == 0 ? "このまま始める" : ism.MulliganPicks.Count + "枚引き直す")
                    : st == UiState.ReactTarget ? (ReactPickCount() == 0 ? "対象なしで決定" : "この対象で決定") : "確定";
                var ok = UIFactory.Button(choicePanel, "Confirm", label, 22, new Color(0.20f, 0.55f, 0.30f), () => Submit(ism.Confirm()));
                UIFactory.Place((RectTransform)ok.transform, w / 2 - 250, by, 240, 50);
                UIFactory.SetInteractable(ok, ism.CanConfirm && !playing);
            }
            string cancelLabel = st == UiState.Mulligan ? "選択を解除" : (st == UiState.PendingErase || st == UiState.DiscardChoice || st == UiState.Synergy) ? "選択を取り消す"
                : (st == UiState.ChargeColor || st == UiState.ChargeErase || st == UiState.LinkMenu || st == UiState.OwnDiscard) ? "戻る" : "キャンセル";
            if (st != UiState.Draft && st != UiState.TriggerOrder)
            {
                var cancel = UIFactory.Button(choicePanel, "Cancel", cancelLabel, 20, Palette.PanelLight, () => { ism.Cancel(); RefreshInteraction(); });
                UIFactory.Place((RectTransform)cancel.transform, confirmable ? w / 2 + 10 : w / 2 - 120, by, 240, 50);
                UIFactory.SetInteractable(cancel, ism.CanCancel && !playing);
            }
        }

        int ReactPickCount()
        {
            if (ism.ReactPicks == null || ism.ReactSlot < 0 || ism.ReactSlot >= ism.ReactPicks.Length) return 0;
            return ism.ReactPicks[ism.ReactSlot].Count;
        }

        void BuildOptionRow(ChoiceOption o, int index, float x, float y, float w, float h)
        {
            bool sel = ism.SelectedOption == index || (ism.State == UiState.ReactTarget && ism.IsReactPicked(o.Target))
                || (ism.State == UiState.PendingErase && ism.ErasePickCount(o.Color) > 0); // MC-20261215-05: 消去の複数選択
            Color baseCol = !o.Enabled ? Palette.ButtonDisabled : sel ? new Color(0.55f, 0.42f, 0.10f) : Palette.Button;
            var b = UIFactory.Button(choicePanel, "Opt" + index, "", 18, baseCol, () => OnChoiceOption(index));
            var rt = (RectTransform)b.transform;
            UIFactory.Place(rt, x, y, w, h);
            float lx = 10;
            // 反応の分類アイコン
            if (!string.IsNullOrEmpty(o.Category))
            {
                var cat = UIFactory.Image(rt, "Category", new Color(0.08f, 0.08f, 0.12f), SpriteFactory.Rounded);
                UIFactory.Place(cat.rectTransform, lx, 7, 32, 32);
                UIFactory.AddOutline(cat, Palette.Accent, 1f);
                var ct = UIFactory.Text(cat.transform, "T", o.Category, 18, Palette.Accent, TextAnchor.MiddleCenter, FontStyle.Bold);
                UIFactory.Stretch(ct.rectTransform);
                lx += 38;
            }
            // 属性アイコン（反応・連動はペア。表示順に並べる）
            var cols = new List<CardColor>();
            if (o.Reaction != null) { cols.Add(o.Reaction.A); cols.Add(o.Reaction.B); }
            else if (o.Color != CardColor.Neutral || ism.State == UiState.ChargeColor) cols.Add(o.Color);
            cols.Sort((p, q) => Rules.DisplayIndex(p).CompareTo(Rules.DisplayIndex(q)));
            foreach (var c in cols)
            {
                var ic = UIFactory.Image(rt, "Icon_" + c, Palette.Dark(c), SpriteFactory.Circle);
                UIFactory.Place(ic.rectTransform, lx, 7, 32, 32);
                UIFactory.AddOutline(ic, Palette.Of(c), 1.2f);
                var tex = CardArtProvider.ColorIcon(c);
                if (tex != null) { var r = UIFactory.Raw(ic.transform, "I", tex, Palette.Light(c)); UIFactory.Center(r.rectTransform, 24, 24); }
                lx += 36;
            }
            var label = UIFactory.Text(rt, "Label", UIFactory.SafeText(o.Label), 19, o.Enabled ? Color.white : Palette.TextDim, TextAnchor.MiddleLeft, FontStyle.Bold);
            // MC-20261216-07: 反応の候補は効果文を 2 行目に出す（名前・属性は 1 行目）
            string effect = o.Reaction != null && (ism.State == UiState.ReactMenu || ism.State == UiState.LinkMenu) ? Rules.ReactionEffectText(o.Reaction) : "";
            if (effect.Length > 0)
            {
                UIFactory.Stretch(label.rectTransform, lx + 6, 0, 260, h * 0.48f);
                var eff = UIFactory.Text(rt, "Effect", UIFactory.SafeText(effect), 14, o.Enabled ? new Color(0.82f, 0.86f, 0.95f) : Palette.TextDim, TextAnchor.UpperLeft);
                UIFactory.Stretch(eff.rectTransform, lx + 6, h * 0.50f, 10, 2);
                eff.resizeTextForBestFit = true; eff.resizeTextMinSize = 9; eff.resizeTextMaxSize = 14;
                eff.raycastTarget = false;
            }
            else UIFactory.Stretch(label.rectTransform, lx + 6, 0, 260, 0);
            label.resizeTextForBestFit = true; label.resizeTextMinSize = 12; label.resizeTextMaxSize = 19;
            var detail = UIFactory.Text(rt, "Detail", UIFactory.SafeText(o.Detail), 15, o.Enabled ? new Color(0.85f, 0.88f, 0.95f) : new Color(1f, 0.65f, 0.55f), TextAnchor.MiddleRight);
            UIFactory.Stretch(detail.rectTransform, w - 260, 0, 10, effect.Length > 0 ? h * 0.48f : 0);
            detail.resizeTextForBestFit = true; detail.resizeTextMinSize = 10; detail.resizeTextMaxSize = 15;
            b.interactable = !playing;
        }

        void OnChoiceOption(int index)
        {
            if (ism == null || playing || AutoPlay) return;
            SfxPlayer.Play(Sfx.Click);
            Submit(ism.ChooseOption(index));
        }

        string HintText()
        {
            var s = engine.State;
            int turn = s.PlayerTurnOf(Human);
            if (turn <= 1 && !s.Players[Human].ChargedThisTurn) return "まず手札を1枚クリックして「チャージ」しましょう（通常1ターン1回）";
            if (turn <= 1) return "光っているカードは使えます。クリックして「使う」を選びましょう";
            if (turn == 2) return "光っているユニットをクリックすると攻撃できます。終わったら「ターン終了」";
            return "";
        }

        void ConsumeToast()
        {
            if (ism != null && ism.Toast != null)
            {
                ShowToast(ism.Toast);
                SfxPlayer.Play(Sfx.Error);
                ism.ClearToast();
            }
        }

        void ShowPopup()
        {
            ClearPopup();
            var v = Find(ism.SelectedCard, "hand");
            if (v == null) return;
            popup = UIFactory.Rect(overlay, "CardMenu");
            bool linkable = ism.HasLinkCandidates();
            float ph = linkable ? 262 : 200;
            popup.sizeDelta = new Vector2(300, ph);
            var bg = UIFactory.Panel(popup, "Bg", new Color(0.08f, 0.09f, 0.13f, 0.97f));
            UIFactory.Stretch(bg.rectTransform);
            UIFactory.AddOutline(bg, Palette.Accent, 2f);
            Vector3 world = v.Root.TransformPoint(new Vector3(v.Root.rect.center.x, v.Root.rect.yMax, 0));
            Vector2 local = overlay.InverseTransformPoint(world);
            popup.anchorMin = popup.anchorMax = new Vector2(0.5f, 0.5f);
            popup.pivot = new Vector2(0.5f, 0f);
            float x = Mathf.Clamp(local.x, -960 + 160, 960 - 440);
            popup.anchoredPosition = new Vector2(x, local.y + 34);

            string useWhy = ism.UseBlockReason();
            string chgWhy = ism.ChargeBlockReason();
            var use = UIFactory.Button(popup, "Use", useWhy == null ? "使う" : "使えない：" + useWhy, useWhy == null ? 24 : 17, useWhy == null ? new Color(0.20f, 0.55f, 0.30f) : Palette.ButtonDisabled, () => { if (TutorialAllows(TutorialCueKind.UseButton)) Submit(ism.ChooseUse()); });
            UIFactory.Place((RectTransform)use.transform, 12, 12, 276, 54);
            use.interactable = useWhy == null;
            var chg = UIFactory.Button(popup, "Charge", chgWhy == null ? "チャージ（エネルギーにする）" : chgWhy, chgWhy == null ? 20 : 17, chgWhy == null ? new Color(0.70f, 0.50f, 0.12f) : Palette.ButtonDisabled, () => { if (TutorialAllows(TutorialCueKind.ChargeButton)) Submit(ism.ChooseCharge()); });
            UIFactory.Place((RectTransform)chg.transform, 12, 74, 276, 54);
            chg.interactable = chgWhy == null;
            float cy = 136;
            if (linkable)
            {
                // カード連動の反応（カードの属性 1 つ＋残響 1 個。反応 → カードの効果 の順に解決）
                var link = UIFactory.Button(popup, "UseLinked", "反応と連動して使う", 20, new Color(0.45f, 0.30f, 0.70f), () => { if (!TutorialAllows(TutorialCueKind.LinkButton)) return; ism.ChooseUseLinked(); RefreshInteraction(); });
                UIFactory.Place((RectTransform)link.transform, 12, 136, 276, 54);
                link.interactable = useWhy == null;
                cy = 198;
            }
            var cancel = UIFactory.Button(popup, "Cancel", "キャンセル", 20, Palette.PanelLight, () => { ism.Cancel(); RefreshInteraction(); });
            UIFactory.Place((RectTransform)cancel.transform, 12, cy, 276, 52);
        }

        void ClearPopup()
        {
            if (popup != null) { Destroy(popup.gameObject); popup = null; }
        }

        // ================================================================== 入力

        void OnCardClicked(CardView v, PointerEventData e)
        {
            if (e.button != PointerEventData.InputButton.Left || ism == null || playing || AutoPlay) return; // 右クリックは Update で処理
            if (views.ContainsKey("hand" + v.InstanceId) && views["hand" + v.InstanceId] == v)
            {
                if (!TutorialAllows(TutorialCueKind.HandCard, v.InstanceId)) return;
                SfxPlayer.Play(Sfx.Click);
                ism.ClickHandCard(v.InstanceId);
                RefreshInteraction();
            }
            else if (views.ContainsKey("battle" + v.InstanceId))
            {
                int member = PickStackMember(v);
                if (!TutorialAllows(TutorialCueKind.Unit, member)) return;
                Submit(ism.ClickUnit(member, v.Owner)); // スタックは 1 体分として操作する
            }
            else if (views.ContainsKey("ohand" + v.InstanceId))
            {
                ism.Cancel(); RefreshInteraction();
            }
        }

        void OnLeaderClicked(int player, PointerEventData e)
        {
            if (e.button != PointerEventData.InputButton.Left || ism == null || playing || AutoPlay) return;
            if (!TutorialAllows(TutorialCueKind.Leader, player)) return;
            if (InTutorial && player == Cpu && ism.State == UiState.AttackSelect && !ism.IsHighlighted(Target.ToPlayer(Cpu))) QueueHints(coach.OnGuardBlocked());
            Submit(ism.ClickPlayer(player));
        }

        void BackgroundClicked(PointerEventData e)
        {
            if (e.button != PointerEventData.InputButton.Left || ism == null || playing) return;
            // 選択待ち（マリガン・消去・交錯・誘発順序・手札破壊）は空白のクリックで取り消さない
            if (ism.IsChoiceState || ism.State == UiState.ChargeErase || ism.State == UiState.ChargeColor
                || ism.State == UiState.ReactMenu || ism.State == UiState.LinkMenu || ism.State == UiState.OwnDiscard) return;
            CancelSelection();
        }

        void CancelSelection()
        {
            if (ism == null) return;
            ism.Cancel();
            RefreshInteraction();
        }

        void OnCardHover(CardView v)
        {
            if (v.Mode == CardViewMode.Back) return;
            hoveredId = v.InstanceId;
            detailDef = v.Def; detailInstance = v.InstanceId; detailOwner = v.Owner;
            UIFactory.Clear(detailHolder);
            var cv = CardView.Create(detailHolder, v.Def, v.InstanceId, v.Owner, CardViewMode.Detail, DetailBox.W, DetailBox.H);
            UIFactory.Stretch(cv.Root);
            cv.GetComponent<Image>().raycastTarget = false;
            // バトルゾーンのユニットは現在値を表示
            if (mirror != null)
            {
                var m = mirror.FindBattle(v.InstanceId);
                if (m != null) cv.SetUnitState(m);
            }
            // 手札は実効コスト（軽減時は元コストを取り消し線で併記）。MC-20261215-05: 写し（BoardMirror）から求める
            if (mirror != null && views.ContainsKey("hand" + v.InstanceId))
            {
                var hm = mirror.FindAny(v.InstanceId);
                if (hm != null && hm.Owner == Human) cv.SetCostState(mirror.EffectiveCost(hm));
            }
        }

        void OnCardHoverExit(CardView v) { }

        void ClearDetail()
        {
            hoveredId = 0;
            UIFactory.Clear(detailHolder);
            detailHint = UIFactory.Text(detailHolder, "Hint", DetailHintText, 20, Palette.TextDim);
            UIFactory.Stretch(detailHint.rectTransform);
            detailDef = null; detailInstance = 0; detailOwner = 0;
        }

        void ToggleSpeed()
        {
            Tweener.Speed = Tweener.Speed > 1.5f ? 1f : 2f;
            UIFactory.SetButtonLabel(speedButton, "演出速度 x" + (Tweener.Speed > 1.5f ? "2" : "1"));
        }

        // ================================================================== 拡大表示（MC-20261217-06）

        const string DetailHintText = "カードにマウスを乗せると\nここに詳細が表示されます\n（クリックで拡大）";
        public const float ZoomW = 600, ZoomH = 840;

        /// <summary>右上の詳細表示のカードを前面に大きく出す（詳細が出ていなければ何もしない）。開けたら true。</summary>
        public bool OpenDetailZoom()
        {
            if (detailDef == null) return false;
            OpenZoom(detailDef, detailInstance, detailOwner, true);
            return ZoomOpen;
        }

        void OpenZoom(CardDefinition def, int instanceId, int owner, bool withState)
        {
            if (def == null || modal == null) return;
            CloseZoom();
            SfxPlayer.Play(Sfx.Click);
            zoomRoot = UIFactory.Rect(modal, "CardZoom");
            UIFactory.Stretch(zoomRoot);
            // 画面全体の暗幕。どこをクリックしても閉じる（カードも含む）
            var shade = UIFactory.Image(zoomRoot, "Shade", new Color(0, 0, 0, 0.78f), null, true);
            UIFactory.Stretch(shade.rectTransform);
            shade.gameObject.AddComponent<LeaderClick>().Clicked = (p, e) => CloseZoom();
            var cv = CardView.Create(zoomRoot, def, instanceId, owner, CardViewMode.Detail, ZoomW, ZoomH);
            UIFactory.Center(cv.Root, ZoomW, ZoomH, 0, -30);
            cv.GetComponent<Image>().raycastTarget = false;
            if (withState && mirror != null && instanceId != 0)
            {
                var m = mirror.FindBattle(instanceId);
                if (m != null) cv.SetUnitState(m);
                else if (views.ContainsKey("hand" + instanceId))
                {
                    var hm = mirror.FindAny(instanceId);
                    if (hm != null && hm.Owner == Human) cv.SetCostState(mirror.EffectiveCost(hm));
                }
            }
            var close = UIFactory.Button(zoomRoot, "Close", "閉じる（Esc）", 24, Palette.Danger, CloseZoom);
            UIFactory.Center((RectTransform)close.transform, 260, 64, 0, ZoomH / 2 + 20);
            var hint = UIFactory.Text(zoomRoot, "Hint", "どこかをクリックすると閉じます", 20, Palette.TextDim);
            UIFactory.Center(hint.rectTransform, 600, 30, 0, -ZoomH / 2 - 62);
            ZoomDefId = def.Id;
        }

        /// <summary>指定したカードの拡大表示を開き、用語説明を出す（AutoTest 用）。開けなければ null。</summary>
        public CardView TestZoomWithTooltip(string defId)
        {
            OpenZoom(CardDatabase.Get(defId), 0, Human, false);
            var cv = zoomRoot != null ? zoomRoot.GetComponentInChildren<CardView>() : null;
            return cv != null && cv.TestShowTooltip() ? cv : null;
        }

        /// <summary>拡大表示を閉じる（開いていなければ何もしない）。</summary>
        public void CloseZoom()
        {
            if (zoomRoot != null) Destroy(zoomRoot.gameObject);
            zoomRoot = null;
            ZoomDefId = null;
        }

        void ToggleCpuPace()
        {
            bool fast = !SettingsStore.CpuFast;
            SettingsStore.SaveCpuPace(fast);
            ShowToast("相手の速さ：" + (SettingsStore.CpuFast ? "高速（開発者用・間なし）" : "通常（間あり）"));
        }

        void Update()
        {
            if (AutoPlay) return;
            if (InTutorial) TickTutorial();
            if (InPuzzle) TickPuzzle();
            // MC-20261217-06: 開発者用。F8 で相手（CPU）の速さを通常／高速に切り替える（設定画面と同じ値。保存される）
            if (Input.GetKeyDown(KeyCode.F8)) ToggleCpuPace();
            if (Input.GetKeyDown(KeyCode.Escape))
            {
                if (zoomRoot != null) CloseZoom();
                else if (escMenu != null && escMenu.IsOpen) escMenu.Toggle();
                else if (ism != null && ism.CanCancel && !ism.IsChoiceState && !HintBlocks) CancelSelection();
                else if (escMenu != null) escMenu.Toggle();
            }
            if (Input.GetMouseButtonDown(1) && !HintBlocks) CancelSelection();
        }
    }

    // ================================================================== MC-20261223-07: チュートリアル
    // 固定局面（S1〜S5）と初戦（S6）で足す表示。通常の対戦（tutorialStep == null）では何も作らず、何も止めない。
    // 判断（正解の手順・解説を出す場面・文・配置）は Core の MiraesChronicle.Core.Tutorial にあり、ここは表示と入力だけを受け持つ。
    public sealed partial class BattleScreen
    {
        /// <summary>止めない型の解説が消えるまでの秒数。</summary>
        const float NoteSeconds = 8f;
        /// <summary>この回数続けて届かなかったら、次の回から手順を光で示す。</summary>
        const int MissesBeforeGuide = 2;

        TutorialStep tutorialStep;
        TutorialSession session;
        TutorialCoach coach;
        bool guide;                     // 手順を光で示す（続けて届かなかったとき。案内を消すと false）
        Text goalText, goalSub;
        Button guideOffButton;
        GameObject policyPanel;
        RectTransform hintLayer, hintRoot, cueRoot;
        TutorialHintShown hint;
        bool hintBlocking;
        float hintUntil;
        int hintActions;
        UiState hintState;
        readonly List<TutorialHintShown> hintQueue = new List<TutorialHintShown>();
        int actionsApplied;
        string uiSig, cueSig;
        TutorialCue cue;

        public bool InTutorial { get { return tutorialStep != null; } }
        /// <summary>固定局面（S1〜S5）か。</summary>
        public bool IsTutorialScenario { get { return tutorialStep != null && !tutorialStep.IsMatch; } }
        public int TutorialStepNumber { get { return tutorialStep != null ? tutorialStep.Number : 0; } }
        bool ScenarioEnded { get { return session != null && session.Outcome != TutorialOutcome.Playing; } }
        LayoutBox DetailBox { get { return InTutorial || InPuzzle ? TutorialLayout.Detail : BattleLayout.Detail; } }
        /// <summary>止める型の解説が出ている（右クリック・ESC の取り消しを受け付けない）。</summary>
        bool HintBlocks { get { return hint != null && hintBlocking; } }

        /// <summary>チュートリアルの対戦画面を作る。number は 1〜6。</summary>
        public static BattleScreen CreateTutorial(RectTransform stage, int number, int seed)
        {
            var step = TutorialSteps.Get(number);
            if (step == null) return null;
            var player = DeckSpec.FromPreset(DeckDefinitions.Get(TutorialSteps.MatchPlayerDeck));
            var cpu = DeckSpec.FromPreset(DeckDefinitions.Get(TutorialSteps.MatchCpuDeck));
            return Create(stage, player, cpu, false, seed, null, TutorialSteps.MatchLevel, step);
        }

        // ------------------------------------------------------------ 表示の部品

        void BuildTutorialLayout()
        {
            // 目標の帯（ターン表示のすぐ下）
            var strip = UIFactory.Panel(stage, "Goal", new Color(0.32f, 0.24f, 0.06f, 0.96f), false);
            PlaceBox(strip.rectTransform, TutorialLayout.Goal);
            UIFactory.AddOutline(strip, Palette.Accent, 1.5f);
            goalText = UIFactory.Text(strip.transform, "Text", tutorialStep.Goal, 17, Palette.Accent, TextAnchor.MiddleCenter, FontStyle.Bold);
            UIFactory.Place(goalText.rectTransform, 6, 1, 388, 23);
            goalText.resizeTextForBestFit = true; goalText.resizeTextMinSize = 12; goalText.resizeTextMaxSize = 17;
            goalSub = UIFactory.Text(strip.transform, "Sub", "", 13, Palette.Text, TextAnchor.MiddleCenter);
            UIFactory.Place(goalSub.rectTransform, 6, 23, 388, 16);

            // 相手の名前と「目標」の札
            var name = oppLeaderRT.Find("Name").GetComponent<Text>();
            name.text = "CPU（練習）"; name.fontSize = 17;
            if (tutorialStep.Number != 4 && tutorialStep.Number != 5)
            {
                var tag = UIFactory.Panel(oppLeaderRT, "GoalTag", new Color(0.32f, 0.24f, 0.06f, 0.96f), false);
                UIFactory.Place(tag.rectTransform, 14, 40, 64, 28);
                UIFactory.AddOutline(tag, Palette.Accent, 1.5f);
                var tt = UIFactory.Text(tag.transform, "T", "目標", 17, Palette.Accent, TextAnchor.MiddleCenter, FontStyle.Bold);
                UIFactory.Stretch(tt.rectTransform);
            }

            if (tutorialStep.IsMatch)
            {
                // CPU（練習）の方針：相手のライフ表示にマウスを乗せると出る
                var sb = new System.Text.StringBuilder("<b>CPU（練習）の方針</b>（強さ：" + CpuLevels.Name(Level) + "）");
                foreach (var line in TutorialSteps.CpuPolicy) sb.Append("\n・").Append(line);
                var p = UIFactory.Panel(stage, "CpuPolicy", new Color(0.05f, 0.06f, 0.10f, 0.97f), false);
                UIFactory.Place(p.rectTransform, BattleLayout.OppLife.Right + 14, BattleLayout.OppLife.Y, 640, 176);
                UIFactory.AddOutline(p, Palette.Accent, 1.5f);
                var t = UIFactory.Text(p.transform, "T", sb.ToString(), 21, Palette.Text, TextAnchor.MiddleLeft);
                UIFactory.Stretch(t.rectTransform, 16, 8, 16, 8);
                p.gameObject.AddComponent<CanvasGroup>().blocksRaycasts = false;
                policyPanel = p.gameObject;
                policyPanel.SetActive(false);
                oppLeaderRT.Find("Bg").gameObject.AddComponent<HoverArea>().Changed = on => { if (policyPanel != null) policyPanel.SetActive(on); };
                var more = UIFactory.Text(oppLeaderRT, "PolicyHint", "乗せると方針", 13, Palette.TextDim, TextAnchor.MiddleLeft);
                UIFactory.Place(more.rectTransform, 14, 72, 120, 20);
            }
            else
            {
                var again = UIFactory.Button(stage, "RestartStep", "最初から\nやり直す", 18, Palette.PanelLight, () => ScreenRouter.StartTutorial(tutorialStep.Number));
                UIFactory.Place((RectTransform)again.transform, 1512, 910, 128, 64);
                guide = ScreenRouter.TutorialMisses[tutorialStep.Number] >= MissesBeforeGuide;
                guideOffButton = UIFactory.Button(stage, "GuideOff", "案内を消す", 18, Palette.PanelLight, () => { guide = false; guideOffButton.gameObject.SetActive(false); });
                UIFactory.Place((RectTransform)guideOffButton.transform, 1512, 984, 128, 50);
                guideOffButton.gameObject.SetActive(guide);
            }

            if (tutorialStep.Number <= 2)
            {
                // S1・S2 では使わない左の列と反応ボタン。場所は変えず、暗くして「あとで使います」と出す
                foreach (var box in new[] { BattleLayout.OppResonance, BattleLayout.Fusion, BattleLayout.MyResonance })
                {
                    var dim = UIFactory.Image(stage, "LaterDim", new Color(0.02f, 0.02f, 0.04f, 0.82f), SpriteFactory.Rounded);
                    PlaceBox(dim.rectTransform, box);
                    var t = UIFactory.Text(dim.transform, "T", "あとで使います", 20, Palette.TextDim);
                    UIFactory.Stretch(t.rectTransform);
                }
                reactButton.gameObject.SetActive(false);
            }

            // 重なりの順：上で足した部品 → 演出・選択パネル → 案内の層 → メニュー・拡大表示・結果
            hintLayer = UIFactory.Rect(stage, "HintLayer");
            UIFactory.Stretch(hintLayer);
            overlay.SetAsLastSibling();
            hintLayer.SetAsLastSibling();
            modal.SetAsLastSibling();
        }

        void SyncGoal(int oppLife)
        {
            if (goalSub == null) return;
            int n = tutorialStep.Number;
            goalSub.text = n == 4 ? "相手のユニット 残り" + mirror.P[Cpu].Battle.Count + "体"
                : n == 5 ? "ターン終了のあとで判定します"
                : "相手のライフ " + Mathf.Max(0, oppLife) + "　／　山札が引けなくなると負け";
        }

        /// <summary>境界融合の欄（接触まで）。4〜12 のマスは錠つきの暗いマスで「まだ先がある」ことを見せる。</summary>
        void DrawCappedFusion(int gauge, int cap)
        {
            UIFactory.Clear(fusionPanel);
            var bg = UIFactory.Panel(fusionPanel, "Bg", new Color(0.05f, 0.06f, 0.09f, 0.85f), false);
            UIFactory.Stretch(bg.rectTransform);
            UIFactory.AddOutline(bg, Palette.Accent * new Color(1, 1, 1, 0.5f), 1.5f);
            var title = UIFactory.Text(fusionPanel, "Title", "境界融合 " + gauge + "/" + cap, 20, Palette.Accent, TextAnchor.MiddleLeft, FontStyle.Bold);
            UIFactory.Place(title.rectTransform, 10, 4, 232, 26);
            var note = UIFactory.Text(fusionPanel, "Cap", (IsTutorialScenario ? "（この練習は接触まで）" : "（この対戦は接触まで）"), 15, Palette.Text, TextAnchor.MiddleLeft);
            UIFactory.Place(note.rectTransform, 4, 30, 238, 24);
            int full = (int)Rules.StageOrder[Rules.StageOrder.Count - 1];
            float cellW = (230f - (full - 1) * 2f) / full;
            for (int i = 0; i < full; i++)
            {
                bool open = i < cap;
                var seg = UIFactory.Image(fusionPanel, "G" + i, i < gauge ? Palette.Accent : open ? new Color(0.36f, 0.36f, 0.44f) : new Color(0.12f, 0.12f, 0.15f), null);
                UIFactory.Place(seg.rectTransform, 10 + i * (cellW + 2), 60, cellW, 18);
                if (open) continue;
                // 錠：つる（枠）と胴（四角）
                var bow = UIFactory.Image(seg.transform, "LockBow", new Color(0.45f, 0.45f, 0.52f), null);
                UIFactory.Center(bow.rectTransform, 6, 6, 0, 4);
                var gap = UIFactory.Image(bow.transform, "Gap", new Color(0.12f, 0.12f, 0.15f), null);
                UIFactory.Center(gap.rectTransform, 2, 4, 0, -1);
                var body = UIFactory.Image(seg.transform, "Lock", new Color(0.45f, 0.45f, 0.52f), null);
                UIFactory.Center(body.rectTransform, 9, 7, 0, -2);
            }
            bool reached = gauge >= cap;
            var st = (FusionStage)cap;
            var head = UIFactory.Text(fusionPanel, "H" + st, cap + " " + Rules.StageName(st) + (reached ? "（到達）" : ""), 17, reached ? Palette.Accent : Palette.TextDim, TextAnchor.MiddleLeft, FontStyle.Bold);
            UIFactory.Place(head.rectTransform, 10, 96, 232, 26);
            var effect = UIFactory.Text(fusionPanel, "B" + st, Rules.StageEffectText(st), 15, reached ? Color.white : new Color(0.60f, 0.61f, 0.68f), TextAnchor.UpperLeft);
            UIFactory.Place(effect.rectTransform, 14, 124, 226, 90);
            string later = "";
            foreach (var s in Rules.StageOrder) if ((int)s > cap) later += (later.Length > 0 ? "・" : "") + Rules.StageName(s);
            var rest = UIFactory.Text(fusionPanel, "Later", later + "\nチュートリアルのあとで開きます", 15, new Color(0.55f, 0.56f, 0.62f), TextAnchor.UpperLeft);
            UIFactory.Place(rest.rectTransform, 10, 226, 232, 60);
        }

        // ------------------------------------------------------------ 進行

        /// <summary>始まり：相手の直前の行動を見せ、最初の解説を出す。</summary>
        IEnumerator TutorialOpening(List<GameEvent> startEvents)
        {
            coach = new TutorialCoach(engine, SettingsStore.Tutorial, tutorialStep.Number);
            if (session != null && session.Scenario.PreviousText != null)
            {
                AddLog(session.Scenario.PreviousText, session.Scenario.PreviousCard);
                ShowToast(session.Scenario.PreviousText);
                if (session.Scenario.PreviousCard != null) SpawnPlayedCard(session.Scenario.PreviousCard, Cpu);
                yield return Tweener.Wait(PresentationTiming.PlayedCardShow);
            }
            QueueHints(coach.OnStart());
            QueueHints(coach.OnEvents(startEvents));
        }

        /// <summary>自分の行動が 1 つ終わった。</summary>
        void TutorialAfterAction(List<GameEvent> events)
        {
            actionsApplied++;
            QueueHints(coach.OnEvents(events));
        }

        void ShowTutorialResult()
        {
            // 見せる前に終わった解説（S4 の「順番」など）は、結果の「ポイント」に回す
            string points = "";
            int n = 0;
            foreach (var h in hintQueue) if (!h.Hint.Blocking && n++ < 2) points += h.Body;
            hintQueue.Clear();
            CloseHint();
            ClearCue();
            var p = SettingsStore.Tutorial;
            if (session != null)
            {
                bool cleared = session.Outcome == TutorialOutcome.Cleared;
                if (cleared)
                {
                    p.Finish(tutorialStep.Number);
                    if (!engine.State.IsOver) SfxPlayer.Result(Human, Human); // 勝敗のつかない目標（S4・S5）
                }
                ScreenRouter.TutorialMisses[tutorialStep.Number] = cleared ? 0 : ScreenRouter.TutorialMisses[tutorialStep.Number] + 1;
                SettingsStore.SaveTutorial();
                TutorialResultPanel.ShowScenario(modal, tutorialStep.Number, cleared, session.ResultText, points);
            }
            else
            {
                // 勝ち・負け・引き分けのどれでも完了。途中で降参したときは「続きから」に残す
                if (engine.State.OverReason != GameOverReason.Concede) p.Finish(tutorialStep.Number);
                SettingsStore.SaveTutorial();
                TutorialResultPanel.ShowMatch(modal, engine.State, coach.ReactionCount, coach.Review);
            }
        }

        // ------------------------------------------------------------ 案内（光・押せる所の制限）

        /// <summary>案内つきの操作（S1 の最初の 2 操作）の間は、光っている所だけを受け付ける。</summary>
        bool TutorialAllows(TutorialCueKind kind, int id = 0)
        {
            if (session == null || !session.Forced) return true;
            var c = TutorialCue.For(ism, session.NextStep());
            if (c.Kind == TutorialCueKind.None || c.Is(kind, id)) return true;
            ShowToast("今は、光っている所をクリックしましょう");
            return false;
        }

        /// <summary>毎フレーム：解説を順に出し、次に押す所を光らせる。</summary>
        void TickTutorial()
        {
            if (coach == null || ism == null || hintLayer == null) return;
            bool waiting = !playing && pending == null && !engine.State.IsOver && !ScenarioEnded && ism.State != UiState.CpuTurn && ism.State != UiState.Busy;
            if (waiting)
            {
                string sig = ism.State + "/" + ism.SelectedCard + "/" + actionsApplied;
                if (sig != uiSig) { uiSig = sig; QueueHints(coach.OnUi(ism)); }
            }
            if (hint != null && HintDone()) CloseHint();
            // 止める型を先に出す（出ている止めない型は後に回す）
            int stop = waiting ? hintQueue.FindIndex(h => h.Hint.Blocking) : -1;
            if (stop >= 0 && !HintBlocks)
            {
                if (hint != null) { hintQueue.Add(hint); CloseHint(); }
                var h = hintQueue[stop];
                hintQueue.RemoveAt(stop);
                OpenHint(h, true);
            }
            // 止める型は、自分の番なら操作を待つまで取っておき、相手の番なら止めずに出す
            bool cpuActs = InteractionStateMachine.NextActor(engine.State) == Cpu;
            while (hint == null)
            {
                int next = hintQueue.FindIndex(q => cpuActs || !q.Hint.Blocking);
                if (next < 0) break;
                var h = hintQueue[next];
                hintQueue.RemoveAt(next);
                // カードのメニュー・選択パネルを指す解説は、それが閉じていたら次の機会に回す
                if (AnchorTarget(h.Hint.Anchor) == null && (h.Hint.Anchor == TutorialAnchor.CardMenu || h.Hint.Anchor == TutorialAnchor.Choice)) { SettingsStore.Tutorial.Unmark(h.Hint.Id); continue; }
                OpenHint(h, false);
            }
            TickCue(waiting);
        }

        void TickCue(bool waiting)
        {
            bool on = waiting && (puzzle != null ? PuzzleCueOn : session != null && (session.Forced || guide));
            string sig = on ? uiSig + "/" + ism.ReactSlot + "/" + (ism.ReactPicks != null ? ReactPickCount() : 0) + "/" + ism.SelectedOption : null;
            if (sig != cueSig) { cueSig = sig; cue = on ? TutorialCue.For(ism, NextGuidedStep()) : default(TutorialCue); }
            var target = CueTarget(cue);
            if (target == null) { ClearCue(); return; }
            if (cueRoot == null)
            {
                cueRoot = UIFactory.Rect(hintLayer, "Cue");
                for (int i = 0; i < 4; i++) UIFactory.Image(cueRoot, "Bar" + i, Palette.Accent, null);
            }
            var b = BoxOf(target);
            float pulse = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 6f), m = 6 + 4 * pulse, t = 6;
            var c = new Color(Palette.Accent.r, Palette.Accent.g, Palette.Accent.b, 0.55f + 0.45f * pulse);
            UIFactory.Place(cueRoot, b.X - m, b.Y - m, b.W + 2 * m, b.H + 2 * m);
            float w = b.W + 2 * m, h2 = b.H + 2 * m;
            var bars = new[] { new LayoutBox(0, 0, w, t), new LayoutBox(0, h2 - t, w, t), new LayoutBox(0, 0, t, h2), new LayoutBox(w - t, 0, t, h2) };
            for (int i = 0; i < 4; i++)
            {
                PlaceBox((RectTransform)cueRoot.GetChild(i), bars[i]);
                cueRoot.GetChild(i).GetComponent<Image>().color = c;
            }
            cueRoot.SetAsLastSibling();
        }

        void ClearCue()
        {
            if (cueRoot != null) Destroy(cueRoot.gameObject);
            cueRoot = null;
        }

        /// <summary>次に押す所の部品（無ければ null）。</summary>
        RectTransform CueTarget(TutorialCue c)
        {
            CardView v = null;
            Transform t = null;
            switch (c.Kind)
            {
                case TutorialCueKind.HandCard: v = Find(c.Id, "hand"); break;
                case TutorialCueKind.Unit: v = Find(c.Id, "battle"); break;
                case TutorialCueKind.Leader: t = c.Id == Human ? myLeaderRT : oppLeaderRT; break;
                case TutorialCueKind.UseButton: t = popup != null ? popup.Find("Use") : null; break;
                case TutorialCueKind.ChargeButton: t = popup != null ? popup.Find("Charge") : null; break;
                case TutorialCueKind.LinkButton: t = popup != null ? popup.Find("UseLinked") : null; break;
                case TutorialCueKind.ReactButton: t = reactButton.transform; break;
                case TutorialCueKind.EndTurn: t = endTurnButton.transform; break;
                case TutorialCueKind.Option: t = choicePanel != null ? choicePanel.Find("Opt" + c.Id) : null; break;
                case TutorialCueKind.Confirm: t = choicePanel != null ? choicePanel.Find("Confirm") : null; break;
                case TutorialCueKind.Cancel:
                    t = popup != null ? popup.Find("Cancel") : choicePanel != null ? choicePanel.Find("Cancel") : cancelButton.gameObject.activeSelf ? cancelButton.transform : null;
                    break;
            }
            return v != null ? v.Root : (RectTransform)t;
        }

        // ------------------------------------------------------------ 解説の吹き出し

        void QueueHints(List<TutorialHintShown> list) { hintQueue.AddRange(list); }

        /// <summary>閉じる条件：止める型は光っている操作をしたとき、止めない型は次の行動・指す画面が閉じた・8 秒。</summary>
        bool HintDone()
        {
            if (actionsApplied != hintActions || engine.State.IsOver) return true;
            bool moved = ism.State != hintState;
            if (hintBlocking) return moved;
            if (moved && (hint.Hint.Anchor == TutorialAnchor.CardMenu || hint.Hint.Anchor == TutorialAnchor.Choice)) return true;
            return Time.unscaledTime > hintUntil;
        }

        void CloseHint()
        {
            hint = null;
            hintBlocking = false;
            if (hintRoot != null) Destroy(hintRoot.gameObject);
            hintRoot = null;
        }

        /// <summary>解説が指す部品（固定の区画を指すものは null）。</summary>
        RectTransform AnchorTarget(TutorialAnchor a)
        {
            if (a == TutorialAnchor.CardMenu) return popup;
            return a == TutorialAnchor.Choice ? choicePanel : null;
        }

        LayoutBox AnchorBox(TutorialAnchor a)
        {
            var rt = AnchorTarget(a);
            if (rt != null) return BoxOf(rt);
            switch (a)
            {
                case TutorialAnchor.Goal: return TutorialLayout.Goal;
                case TutorialAnchor.Hand:
                case TutorialAnchor.CardMenu: return BattleLayout.MyHand;
                case TutorialAnchor.Energy: return BattleLayout.MyEnergy;
                case TutorialAnchor.MyBattle: return BattleLayout.MyBattle;
                case TutorialAnchor.OppBattle: return BattleLayout.OppBattle;
                case TutorialAnchor.EndTurn: return BattleLayout.EndTurnButton;
                case TutorialAnchor.MyResonance: return BattleLayout.MyResonance;
                case TutorialAnchor.React: return BattleLayout.ReactButton;
                case TutorialAnchor.Fusion: return BattleLayout.Fusion;
                default: return BattleLayout.Banner;
            }
        }

        /// <summary>部品の今の位置（1920×1080・左上原点）。</summary>
        LayoutBox BoxOf(RectTransform rt)
        {
            var c = new Vector3[4];
            rt.GetWorldCorners(c); // 0 = 左下、2 = 右上
            Vector3 lo = stage.InverseTransformPoint(c[0]), hi = stage.InverseTransformPoint(c[2]);
            var r = stage.rect;
            return new LayoutBox(lo.x - r.xMin, r.yMax - hi.y, hi.x - lo.x, hi.y - lo.y);
        }

        void OpenHint(TutorialHintShown h, bool blocking)
        {
            CloseHint();
            hint = h; hintBlocking = blocking;
            hintUntil = Time.unscaledTime + NoteSeconds;
            hintActions = actionsApplied; hintState = ism.State;
            if (h.Hint.Id == "H53") AddLog(h.Body);
            var target = AnchorBox(h.Hint.Anchor);
            float w = TutorialLayout.HintW, ht = TutorialLayout.HintHeight(h.Body, blocking);
            var box = TutorialLayout.Place(target, w, ht);

            hintRoot = UIFactory.Rect(hintLayer, "Hint");
            UIFactory.Stretch(hintRoot);
            if (blocking)
            {
                // 対象の所だけ穴をあけて暗くする（穴の中は、そのまま押せる）
                const float pad = 8;
                float l = Mathf.Max(0, target.X - pad), t = Mathf.Max(0, target.Y - pad);
                float r = Mathf.Min(BattleLayout.ScreenW, target.Right + pad), b = Mathf.Min(BattleLayout.ScreenH, target.Bottom + pad);
                foreach (var s in new[] { new LayoutBox(0, 0, BattleLayout.ScreenW, t), new LayoutBox(0, b, BattleLayout.ScreenW, BattleLayout.ScreenH - b), new LayoutBox(0, t, l, b - t), new LayoutBox(r, t, BattleLayout.ScreenW - r, b - t) })
                    PlaceBox(UIFactory.Image(hintRoot, "Shade", new Color(0, 0, 0, 0.45f), null, true).rectTransform, s);
            }
            // 矢印（吹き出しの縁に置いた、対象を向くひし形）
            float ax = Mathf.Clamp(target.CenterX, box.X, box.Right), ay = Mathf.Clamp(target.CenterY, box.Y, box.Bottom);
            if (ax > box.X && ax < box.Right) ax = Mathf.Clamp(ax, box.X + 24, box.Right - 24);
            if (ay > box.Y && ay < box.Bottom) ay = Mathf.Clamp(ay, box.Y + 24, box.Bottom - 24);
            if (!box.Overlaps(target))
            {
                var arrow = UIFactory.Image(hintRoot, "Arrow", Palette.Accent, null);
                UIFactory.Center(arrow.rectTransform, 22, 22, ax - BattleLayout.ScreenW / 2f, BattleLayout.ScreenH / 2f - ay);
                arrow.rectTransform.localRotation = Quaternion.Euler(0, 0, 45);
            }
            var bg = UIFactory.Panel(hintRoot, "Bubble", new Color(0.09f, 0.11f, 0.19f, 0.98f));
            PlaceBox(bg.rectTransform, box);
            UIFactory.AddOutline(bg, Palette.Accent, 2.5f);
            var title = UIFactory.Text(bg.transform, "Title", h.Hint.Title, 26, Palette.Accent, TextAnchor.MiddleLeft, FontStyle.Bold);
            UIFactory.Place(title.rectTransform, 24, 10, w - 48, 40);
            var body = UIFactory.Text(bg.transform, "Body", h.Body, 24, Palette.Text, TextAnchor.UpperLeft);
            UIFactory.Place(body.rectTransform, 24, 54, w - 48, ht - 54 - (blocking ? 66 : 6));
            if (blocking)
            {
                var ok = UIFactory.Button(bg.transform, "OK", "OK", 24, Palette.Button, CloseHint);
                UIFactory.Place((RectTransform)ok.transform, w - 184, ht - 62, 160, 50);
            }
            else bg.gameObject.AddComponent<LeaderClick>().Clicked = (p, e) => CloseHint();
        }

        // ------------------------------------------------------------ AutoTest 用

        /// <summary>操作を待っている（解説の判断も済んだ）か。</summary>
        public bool TutorialWaiting { get { return coach != null && ism != null && !playing && pending == null && !ScenarioEnded && !engine.State.IsOver && ism.State != UiState.CpuTurn && ism.State != UiState.Busy && uiSig == ism.State + "/" + ism.SelectedCard + "/" + actionsApplied; } }
        public string HintId { get { return hint != null ? hint.Hint.Id : null; } }
        public bool HintIsBlocking { get { return HintBlocks; } }
        public string TutorialResultId { get { return session != null ? session.ResultId : null; } }
        /// <summary>案内つき・手順の光を今の盤面の正解から求め、押す物を返す（解説が無いときに使う）。</summary>
        public GameObject TestCueTarget()
        {
            if ((session == null && puzzle == null) || ism == null) return null;
            var c = TutorialCue.For(ism, NextGuidedStep());
            var rt = CueTarget(c);
            if (rt == null) return null;
            return c.Kind == TutorialCueKind.Leader ? rt.Find("Bg").gameObject : rt.gameObject;
        }
        /// <summary>出ている吹き出しが画面に収まり、指す所と重ならないか。</summary>
        public bool TestHintLayoutOk()
        {
            if (hint == null || hintRoot == null) return false;
            var b = BoxOf((RectTransform)hintRoot.Find("Bubble"));
            var screen = new LayoutBox(-1, -1, BattleLayout.ScreenW + 2, BattleLayout.ScreenH + 2);
            return screen.Contains(b) && !b.Overlaps(AnchorBox(hint.Hint.Anchor));
        }
        /// <summary>吹き出しを閉じる物（OK か、吹き出し自身）。</summary>
        public GameObject TestHintCloser()
        {
            if (hintRoot == null) return null;
            var bubble = hintRoot.Find("Bubble");
            var ok = bubble.Find("OK");
            return ok != null ? ok.gameObject : bubble.gameObject;
        }
        public int FusionCap { get { return engine != null && engine.State != null ? engine.State.Config.MaxFusionGauge : 0; } }
    }

    // ================================================================== MC-20261231-02: 固定局面（パズル）
    // 判定・ヒントの文・次の 1 手は Core の MiraesChronicle.Core.Puzzle にあり、ここは表示と入力だけを受け持つ。
    // 光の案内（TickCue）と目標の帯は、チュートリアルの部品を使い回す。
    public sealed partial class BattleScreen
    {
        /// <summary>ヒントの枠。相手の手札の右上（パズルの相手は手札 2 枚・エネルギー 0 なので空いている）。</summary>
        static readonly LayoutBox PuzzleHintBox = new LayoutBox(962, 8, 530, 214);
        static readonly string[] HintNames = { "①着眼点", "②使う反応", "③次の手" };

        PuzzleSession puzzle;
        bool puzzleRetry, puzzleShowHint;
        RectTransform hintPanel;
        int hintTab;            // 見ているヒント（1〜3。0 = まだ開いていない）
        bool puzzleResultShown;

        public bool InPuzzle { get { return puzzle != null; } }
        bool PuzzleEnded { get { return puzzle != null && puzzle.Outcome != PuzzleOutcome.Playing; } }
        /// <summary>手順の光は、ヒント③を開いて見ている間だけ出す（枠を閉じると消える）。</summary>
        bool PuzzleCueOn { get { return hintPanel != null && hintTab == PuzzleSession.HintLevels && puzzle.HintLevel >= PuzzleSession.HintLevels; } }
        GameAction? NextGuidedStep() { return puzzle != null ? puzzle.NextStep() : session.NextStep(); }

        /// <summary>パズルの画面を作る。背景とBGMは、チュートリアルの固定局面と同じ。</summary>
        public static BattleScreen CreatePuzzle(RectTransform stage, PuzzleScenario p, int hintLevel, bool retry, bool showHint)
        {
            if (p == null) return null;
            var mine = DeckSpec.FromPreset(DeckDefinitions.Get(TutorialSteps.MatchPlayerDeck));
            var foe = DeckSpec.FromPreset(DeckDefinitions.Get(TutorialSteps.MatchCpuDeck));
            return Create(stage, mine, foe, false, 1, null, TutorialSteps.MatchLevel, null, new PuzzleSession(p, hintLevel), retry, showHint);
        }

        void BuildPuzzleLayout()
        {
            var strip = UIFactory.Panel(stage, "Goal", new Color(0.32f, 0.24f, 0.06f, 0.96f), false);
            PlaceBox(strip.rectTransform, TutorialLayout.Goal);
            UIFactory.AddOutline(strip, Palette.Accent, 1.5f);
            goalText = UIFactory.Text(strip.transform, "Text", puzzle.Scenario.GoalText, 17, Palette.Accent, TextAnchor.MiddleCenter, FontStyle.Bold);
            UIFactory.Place(goalText.rectTransform, 6, 1, 388, 23);
            goalText.resizeTextForBestFit = true; goalText.resizeTextMinSize = 12; goalText.resizeTextMaxSize = 17;
            goalSub = UIFactory.Text(strip.transform, "Sub", "", 13, Palette.Text, TextAnchor.MiddleCenter);
            UIFactory.Place(goalSub.rectTransform, 6, 23, 388, 16);
            oppLeaderRT.Find("Name").GetComponent<Text>().text = "相手";

            var again = UIFactory.Button(stage, "RestartPuzzle", "最初から", 22, Palette.PanelLight, () => RestartPuzzle());
            UIFactory.Place((RectTransform)again.transform, 1512, 910, 128, 64);
            var hintButton = UIFactory.Button(stage, "PuzzleHint", "ヒント", 22, Palette.Button, () => { if (hintPanel != null) CloseHintPanel(); else OpenHintPanel(); });
            UIFactory.Place((RectTransform)hintButton.transform, 1512, 984, 128, 64);

            // 重なりの順：盤面 → 演出・選択パネル → 光の案内 → メニュー・拡大表示・結果
            hintLayer = UIFactory.Rect(stage, "HintLayer");
            UIFactory.Stretch(hintLayer);
            overlay.SetAsLastSibling();
            hintLayer.SetAsLastSibling();
            modal.SetAsLastSibling();
        }

        /// <summary>この問題を最初から。開いたヒントの段階は引き継ぐ（一覧から開き直すと、ヒントなしに戻る）。</summary>
        public void RestartPuzzle() { ScreenRouter.StartPuzzle(puzzle.Scenario, puzzle.HintLevel, true, hintPanel != null); }

        void PuzzleOpening()
        {
            hintTab = puzzle.HintLevel;
            if (puzzleShowHint) OpenHintPanel();
            if (puzzle.Scenario.Intro == null || puzzleRetry) return;
            var root = HowToPanel.Modal(modal, "PuzzleIntro", 900, 420);
            var head = UIFactory.Text(root, "Head", puzzle.Scenario.Label + "「" + puzzle.Scenario.Title + "」", 38, Palette.Accent, TextAnchor.MiddleCenter, FontStyle.Bold);
            UIFactory.Place(head.rectTransform, 0, 24, 900, 60);
            var body = UIFactory.Text(root, "Body", puzzle.Scenario.Intro, 26, Palette.Text, TextAnchor.UpperLeft);
            UIFactory.Place(body.rectTransform, 60, 104, 780, 200);
            var ok = UIFactory.Button(root, "OK", "はじめる", 28, new Color(0.20f, 0.55f, 0.32f), () => Destroy(root.parent.gameObject));
            UIFactory.Place((RectTransform)ok.transform, 300, 318, 300, 76);
        }

        void PuzzleAfterAction()
        {
            actionsApplied++;
            if (hintPanel != null && hintTab == PuzzleSession.HintLevels && !PuzzleEnded) OpenHintPanel(); // ③は 1 手ごとに文が変わる
        }

        void TickPuzzle()
        {
            if (ism == null || hintLayer == null) return;
            bool waiting = !playing && pending == null && !engine.State.IsOver && !PuzzleEnded && ism.State != UiState.CpuTurn && ism.State != UiState.Busy;
            if (waiting) uiSig = ism.State + "/" + ism.SelectedCard + "/" + actionsApplied;
            TickCue(waiting);
        }

        void ShowPuzzleResult()
        {
            CloseHintPanel();
            ClearCue();
            var p = SettingsStore.Puzzle;
            int opened = 0;
            bool saved = true;
            if (puzzle.Outcome == PuzzleOutcome.Cleared)
            {
                int next = puzzle.Scenario.Level + 1;
                bool was = next > Puzzles.LevelCount || p.IsOpen(next);
                p.Clear(puzzle.Scenario.Id, puzzle.HintLevel > 0);
                if (!was && p.IsOpen(next)) opened = next;
                saved = SettingsStore.SavePuzzle();
                if (!engine.State.IsOver) SfxPlayer.Result(Human, Human); // 勝敗のつかない目標（制圧）
            }
            PuzzleResultPanel.Show(modal, puzzle, opened, saved);
            puzzleResultShown = true;
        }

        // ------------------------------------------------------------ ヒントの枠

        void CloseHintPanel()
        {
            if (hintPanel != null) Destroy(hintPanel.gameObject);
            hintPanel = null;
        }

        /// <summary>
        /// ヒントの枠を開く（開いていれば作り直す）。開いただけではヒントを使ったことにならず、段階の札を押して初めて文が出る。
        /// 開いた段階の札は何度でも見られ、次の段階の札が「開く」になる。
        /// </summary>
        void OpenHintPanel()
        {
            CloseHintPanel();
            if (PuzzleEnded) return;
            var bg = UIFactory.Panel(stage, "PuzzleHintPanel", new Color(0.09f, 0.11f, 0.19f, 0.97f));
            hintPanel = bg.rectTransform;
            PlaceBox(hintPanel, PuzzleHintBox);
            hintPanel.SetSiblingIndex(overlay.GetSiblingIndex()); // 選択パネルとお知らせの下に置く
            UIFactory.AddOutline(bg, Palette.Accent, 2f);
            for (int i = 1; i <= PuzzleSession.HintLevels; i++)
            {
                int level = i;
                bool opened = level <= puzzle.HintLevel, canOpen = level == puzzle.HintLevel + 1;
                var b = UIFactory.Button(hintPanel, "Tab" + level, HintNames[level - 1] + (opened ? "" : canOpen ? "を開く" : ""), 18,
                    level == hintTab ? new Color(0.70f, 0.50f, 0.12f) : opened ? Palette.PanelLight : canOpen ? Palette.Button : Palette.ButtonDisabled, () =>
                    {
                        if (level > puzzle.HintLevel) puzzle.OpenHint();
                        hintTab = level;
                        OpenHintPanel();
                    });
                UIFactory.Place((RectTransform)b.transform, 10 + (level - 1) * 152, 10, 146, 44);
                UIFactory.SetInteractable(b, opened || canOpen);
            }
            var close = UIFactory.Button(hintPanel, "Close", "×", 24, Palette.Danger, () => CloseHintPanel());
            UIFactory.Place((RectTransform)close.transform, 474, 10, 46, 44);
            string text = hintTab == 0 ? "①から順に開けます。\nヒントを開いてもクリアになりますが、「ヒントなしでクリア」の記録は付きません。" : puzzle.HintText(hintTab);
            var body = UIFactory.Text(hintPanel, "Body", text, 22, Palette.Text, TextAnchor.UpperLeft);
            UIFactory.Place(body.rectTransform, 18, 64, 494, 142);
            body.resizeTextForBestFit = true; body.resizeTextMinSize = 16; body.resizeTextMaxSize = 22;
        }

        // ------------------------------------------------------------ AutoTest 用

        public bool PuzzleWaiting { get { return puzzle != null && ism != null && !playing && pending == null && !PuzzleEnded && !engine.State.IsOver && ism.State != UiState.CpuTurn && ism.State != UiState.Busy; } }
        public bool PuzzleResultShown { get { return puzzleResultShown; } }
        public PuzzleOutcome PuzzleOutcomeNow { get { return puzzle != null ? puzzle.Outcome : PuzzleOutcome.Playing; } }
        public string PuzzleId { get { return puzzle != null ? puzzle.Scenario.Id : null; } }
        public int PuzzleHintLevel { get { return puzzle != null ? puzzle.HintLevel : 0; } }
        /// <summary>ヒントの枠に出ている文（閉じていれば null）。</summary>
        public string PuzzleHintText { get { return hintPanel != null ? hintPanel.Find("Body").GetComponent<Text>().text : null; } }
    }

    // MC-20261215-05: 盤面の同名スタックの組分け（UnitStacks）は dotnet テストのため Core（MiraesChronicle.Core.Presentation、BoardMirror.cs）へ移した。
}
