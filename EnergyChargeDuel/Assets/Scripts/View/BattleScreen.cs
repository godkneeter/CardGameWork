using System;
using System.Collections;
using System.Collections.Generic;
using EnergyCharge.AI;
using EnergyCharge.Core;
using EnergyCharge.Core.Interaction;
using EnergyCharge.Core.Presentation;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using EventType = EnergyCharge.Core.EventType;

namespace EnergyCharge.View
{
    /// <summary>プレイヤー（リーダー）表示のクリック受け付け。</summary>
    public sealed class LeaderClick : MonoBehaviour, IPointerClickHandler
    {
        public int Player;
        public Action<int, PointerEventData> Clicked;
        public void OnPointerClick(PointerEventData e) { if (Clicked != null) Clicked(Player, e); }
    }

    /// <summary>
    /// 対戦画面。GameController（進行・入力）と BoardView（描画）を兼ねる。
    /// 描画は BoardMirror（イベントから組み立てた盤面）だけを見る。
    /// </summary>
    public sealed class BattleScreen : MonoBehaviour
    {
        public const int Human = 0, Cpu = 1;
        const float BoardX = 290, BoardW = 1200;

        // 進行
        GameEngine engine;
        InteractionStateMachine ism;
        CpuPlayer cpu;
        CpuPlayer autoHuman;
        BoardMirror mirror;
        GameAction? pending;
        bool playing;
        DeckSpec playerDeck, cpuDeck;
        public DeckSpec PlayerDeck { get { return playerDeck; } }
        public DeckSpec CpuDeck { get { return cpuDeck; } }
        int seed;
        public bool AutoPlay;
        public Action<BattleScreen> OnGameFinished;
        public GameState FinalState { get { return engine != null ? engine.State : null; } }
        public float CpuDelay = 0.6f;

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
        Text oppLeaderText, myLeaderText, oppLifeText, myLifeText, turnText, bannerText, logText, toastText;
        RectTransform oppLeaderRT, myLeaderRT;
        Button endTurnButton, skipTargetButton, cancelButton, speedButton;
        RectTransform detailHolder;
        Text detailHint;
        ScrollRect logScroll;
        RectTransform popup;
        CanvasGroup toastGroup;
        Coroutine toastRoutine;
        readonly List<string> logLines = new List<string>();
        readonly Dictionary<string, CardView> views = new Dictionary<string, CardView>();
        // 盤面の同名スタック表示（View だけの圧縮。エンジンの個体は別々のまま）：個体 ID → 代表 ID、代表 ID → 構成個体（並び順）
        readonly Dictionary<int, int> stackRep = new Dictionary<int, int>();
        readonly Dictionary<int, List<int>> stackMembers = new Dictionary<int, List<int>>();
        EscMenu escMenu;
        int hoveredId;

        public static BattleScreen Create(RectTransform stage, string playerDeckId, string cpuDeckId, bool autoPlay, int seed)
        {
            return Create(stage, DeckSpec.FromPreset(DeckDefinitions.Get(playerDeckId)), DeckSpec.FromPreset(DeckDefinitions.Get(cpuDeckId)), autoPlay, seed);
        }

        /// <summary>対戦画面を作る。デッキが無効なら作らずに null を返す（CardDatabase.Get の例外で画面が固まるのを防ぐ）。</summary>
        public static BattleScreen Create(RectTransform stage, DeckSpec player, DeckSpec cpu, bool autoPlay, int seed)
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
            bs.seed = seed;
            bs.BuildLayout();
            bs.StartCoroutine(bs.MainLoop());
            return bs;
        }

        // ================================================================== レイアウト

        void BuildLayout()
        {
            var bgTop = UIFactory.Image(stage, "BgTop", Palette.BoardTop, SpriteFactory.Gradient);
            UIFactory.Place(bgTop.rectTransform, 0, 0, 1500, 475);
            bgTop.raycastTarget = true; // 盤面の空白クリックでキャンセル
            bgTop.gameObject.AddComponent<LeaderClick>().Clicked = (p, e) => BackgroundClicked(e);
            var bgBot = UIFactory.Image(stage, "BgBottom", Palette.BoardBottom, SpriteFactory.Gradient);
            UIFactory.Place(bgBot.rectTransform, 0, 475, 1500, 605);
            bgBot.raycastTarget = true;
            bgBot.gameObject.AddComponent<LeaderClick>().Clicked = (p, e) => BackgroundClicked(e);
            var line = UIFactory.Image(stage, "MidLine", new Color(1, 1, 1, 0.08f));
            UIFactory.Place(line.rectTransform, 280, 474, 1220, 2);

            var right = UIFactory.Image(stage, "RightPanel", new Color(0.06f, 0.07f, 0.10f), null, true);
            UIFactory.Place(right.rectTransform, 1500, 0, 420, 1080);

            // リーダー
            oppLeaderRT = BuildLeader(Cpu, 20, 20, out oppLeaderGlow, out oppLeaderText, out oppLifeText);
            myLeaderRT = BuildLeader(Human, 20, 885, out myLeaderGlow, out myLeaderText, out myLifeText);
            oppLeaderPos = oppLeaderRT.anchoredPosition; myLeaderPos = myLeaderRT.anchoredPosition;
            oppLeaderDim = LeaderDim(oppLeaderRT); myLeaderDim = LeaderDim(myLeaderRT);

            // 残響（両者公開。属性表示順 火・水・風・土・光・闇）と境界融合（中心地ゲージと段階効果の常時表示）
            oppResPanel = UIFactory.Rect(stage, "OppResonance");
            UIFactory.Place(oppResPanel, 20, 205, 250, 118);
            fusionPanel = UIFactory.Rect(stage, "Fusion");
            UIFactory.Place(fusionPanel, 20, 333, 250, 404);
            myResPanel = UIFactory.Rect(stage, "MyResonance");
            UIFactory.Place(myResPanel, 20, 747, 250, 128);

            // 行
            oppHandRow = Row("OppHand", 10, 105, -22);
            oppEnergyRow = Row("OppEnergy", 125, 50, 8);
            oppBattleRow = Row("OppBattle", 190, 200, 16);
            myBattleRow = Row("MyBattle", 485, 200, 16);
            myEnergyRow = Row("MyEnergy", 700, 50, 8);
            myHandRow = Row("MyHand", 790, 225, 8);
            myHandLayout = myHandRow.GetComponent<HorizontalLayoutGroup>();
            myHandLayout.childAlignment = TextAnchor.LowerCenter;

            // 中央バナー
            var bannerBg = UIFactory.Panel(stage, "BannerBg", new Color(0, 0, 0, 0.0f), false);
            UIFactory.Place(bannerBg.rectTransform, BoardX, 405, BoardW, 70);
            bannerText = UIFactory.Text(bannerBg.transform, "Banner", "", 24, Palette.Accent, TextAnchor.MiddleCenter, FontStyle.Bold);
            UIFactory.Stretch(bannerText.rectTransform, 10, 0, 10, 0);
            UIFactory.AddOutline(bannerText, Color.black, 1.5f);

            skipTargetButton = UIFactory.Button(stage, "SkipTarget", "対象を選ばずに出す", 20, Palette.Button, () => Submit(ism.SkipTarget()));
            UIFactory.Place((RectTransform)skipTargetButton.transform, 1010, 412, 230, 52);
            cancelButton = UIFactory.Button(stage, "CancelTarget", "キャンセル", 20, Palette.Danger, () => { ism.Cancel(); RefreshInteraction(); });
            UIFactory.Place((RectTransform)cancelButton.transform, 1255, 412, 160, 52);

            // 右パネル
            turnText = UIFactory.Text(stage, "Turn", "", 24, Palette.Text, TextAnchor.MiddleCenter, FontStyle.Bold);
            UIFactory.Place(turnText.rectTransform, 1510, 12, 400, 44);

            detailHolder = UIFactory.Rect(stage, "Detail");
            UIFactory.Place(detailHolder, 1560, 62, 300, 420);
            detailHint = UIFactory.Text(detailHolder, "Hint", "カードにマウスを乗せると\nここに詳細が表示されます", 20, Palette.TextDim);
            UIFactory.Stretch(detailHint.rectTransform);

            var logBg = UIFactory.Panel(stage, "LogBg", Palette.Panel);
            UIFactory.Place(logBg.rectTransform, 1515, 495, 390, 326);
            BuildLog(logBg.rectTransform);

            reactButton = UIFactory.Button(stage, "React", "反応を宣言（残響2個）", 22, new Color(0.45f, 0.30f, 0.70f), () => { ism.OpenReactMenu(); RefreshInteraction(); });
            UIFactory.Place((RectTransform)reactButton.transform, 1545, 830, 330, 50);
            endTurnButton = UIFactory.Button(stage, "EndTurn", "ターン終了", 30, new Color(0.85f, 0.55f, 0.15f), () => Submit(ism.EndTurnPressed()));
            UIFactory.Place((RectTransform)endTurnButton.transform, 1545, 890, 330, 80);
            speedButton = UIFactory.Button(stage, "Speed", "演出速度 x1", 18, Palette.PanelLight, ToggleSpeed);
            UIFactory.Place((RectTransform)speedButton.transform, 1545, 985, 160, 48);
            var menuBtn = UIFactory.Button(stage, "Menu", "メニュー(ESC)", 18, Palette.PanelLight, () => escMenu.Toggle());
            UIFactory.Place((RectTransform)menuBtn.transform, 1715, 985, 160, 48);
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
        }

        RectTransform Row(string name, float y, float h, float spacing)
        {
            var rt = UIFactory.Rect(stage, name);
            UIFactory.Place(rt, BoardX, y, BoardW, h);
            var hl = rt.gameObject.AddComponent<HorizontalLayoutGroup>();
            hl.childAlignment = TextAnchor.MiddleCenter;
            hl.spacing = spacing;
            hl.childControlWidth = false; hl.childControlHeight = false;
            hl.childForceExpandWidth = false; hl.childForceExpandHeight = false;
            return rt;
        }

        RectTransform BuildLeader(int player, float x, float y, out Image glow, out Text info, out Text life)
        {
            var rt = UIFactory.Rect(stage, player == Human ? "MyLeader" : "OppLeader");
            UIFactory.Place(rt, x, y, 250, 175);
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
            var heart = UIFactory.Image(rt, "LifeBg", Palette.HpColor, SpriteFactory.Circle);
            UIFactory.Place(heart.rectTransform, 150, 10, 88, 88);
            UIFactory.AddOutline(heart, Color.white, 2f);
            life = UIFactory.Text(heart.transform, "Life", "20", 44, Color.white, TextAnchor.MiddleCenter, FontStyle.Bold);
            UIFactory.Stretch(life.rectTransform);
            life.horizontalOverflow = HorizontalWrapMode.Overflow;
            UIFactory.AddOutline(life, Color.black, 1.5f);
            var lifeLabel = UIFactory.Text(rt, "LifeLabel", "ライフ", 16, Palette.TextDim, TextAnchor.MiddleLeft);
            UIFactory.Place(lifeLabel.rectTransform, 92, 40, 60, 30);
            info = UIFactory.Text(rt, "Info", "", 18, Palette.TextDim, TextAnchor.LowerLeft);
            UIFactory.Place(info.rectTransform, 14, 100, 230, 70);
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
            var title = UIFactory.Text(parent, "Title", "ログ", 18, Palette.TextDim, TextAnchor.UpperLeft);
            UIFactory.Place(title.rectTransform, 12, 6, 200, 26);
            var viewport = UIFactory.Rect(parent, "Viewport");
            UIFactory.Stretch(viewport, 10, 32, 10, 8);
            viewport.gameObject.AddComponent<RectMask2D>();
            var vimg = viewport.gameObject.AddComponent<Image>(); vimg.color = new Color(0, 0, 0, 0.01f);
            var content = UIFactory.Rect(viewport, "Content");
            content.anchorMin = new Vector2(0, 1); content.anchorMax = new Vector2(1, 1); content.pivot = new Vector2(0.5f, 1);
            content.offsetMin = Vector2.zero; content.offsetMax = Vector2.zero;
            logText = UIFactory.Text(content, "LogText", "", 16, Palette.Text, TextAnchor.UpperLeft);
            UIFactory.Stretch(logText.rectTransform);
            logText.verticalOverflow = VerticalWrapMode.Overflow;
            var fitter = content.gameObject.AddComponent<ContentSizeFitter>();
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            var vl = content.gameObject.AddComponent<VerticalLayoutGroup>();
            vl.childControlHeight = true; vl.childControlWidth = true; vl.childForceExpandHeight = false;
            logScroll = parent.gameObject.AddComponent<ScrollRect>();
            logScroll.viewport = viewport; logScroll.content = content;
            logScroll.horizontal = false; logScroll.vertical = true;
            logScroll.movementType = ScrollRect.MovementType.Clamped;
            logScroll.scrollSensitivity = 30;
        }

        // ================================================================== 進行

        IEnumerator MainLoop()
        {
            engine = new GameEngine();
            engine.PlayerNames = new[] { "あなた", "CPU" };
            cpu = new CpuPlayer(Cpu);
            if (AutoPlay) autoHuman = new CpuPlayer(Human);
            var pc = new List<string>(playerDeck.Cards); var cc = new List<string>(cpuDeck.Cards);
            mirror = new BoardMirror(pc.Count, cc.Count);
            var startEvents = engine.StartGame(seed, pc, cc, -1);
            ism = new InteractionStateMachine(engine, Human);
            ism.Lock();
            AddLog("あなた：「" + UIFactory.SafeText(playerDeck.Name) + "」 / CPU：「" + UIFactory.SafeText(cpuDeck.Name) + "」");
            yield return PlayEvents(startEvents);

            while (!engine.State.IsOver)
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
                    yield return Tweener.Wait(CpuDelay);
                    while (escMenu != null && escMenu.IsOpen && !engine.State.IsOver) yield return null;
                    if (engine.State.IsOver) break;
                    var ai = actor == Cpu ? cpu : autoHuman;
                    var action = ai.Decide(engine);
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
                    var res = engine.Apply(action);
                    if (!res.Ok)
                    {
                        ShowToast(Rules.FailText(res.Reason));
                        SfxPlayer.Play(Sfx.Error);
                        ism.Sync();
                        continue;
                    }
                    ClearPopup();
                    yield return PlayEvents(res.Events);
                }
            }
            ism.Sync();
            SyncBoard();
            if (OnGameFinished != null) OnGameFinished(this);
            else
            {
                string info = "あなた：" + playerDeck.Name + "　／　CPU：" + cpuDeck.Name;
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
                if (res.Ok) foreach (var e in res.Events) { mirror.Apply(e); AddLog(e.Message); }
                return;
            }
            Submit(ism.Concede());
        }

        // ================================================================== 演出

        IEnumerator PlayEvents(List<GameEvent> events)
        {
            playing = true;
            foreach (var e in events)
            {
                // 演出途中の降参: 残りの演出は打ち切る（状態は下の自己修復で揃える）
                if (engine.State.IsOver && engine.State.OverReason == GameOverReason.Concede && e.Type != EventType.GameOver) continue;
                try
                {
                    mirror.Apply(e);
                    if (!string.IsNullOrEmpty(e.Message)) AddLog(e.Message);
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
                    SfxPlayer.Play(Sfx.Turn);
                    yield return ShowBanner(e.Player == Human ? "あなたのターン" : "CPUのターン", e.Player == Human ? Palette.Highlight : Palette.Target, 0.9f);
                    break;
                case EventType.CardDrawn:
                    SyncBoard();
                    if (e.Player == Human) { SfxPlayer.Play(Sfx.Draw); var v = Find(e.CardId, "hand"); if (v != null) yield return Tweener.Scale(v.Body, 0.6f, 1f, 0.18f); }
                    else yield return Tweener.Wait(0.06f);
                    break;
                case EventType.Charged:
                case EventType.Boosted:
                    SyncBoard();
                    SfxPlayer.Play(Sfx.Charge);
                    yield return PopupAt(e.Player == Human ? myEnergyRow : oppEnergyRow, "+エネルギー", Palette.Accent, 0.45f);
                    break;
                case EventType.CardPlayed:
                    SyncBoard();
                    SfxPlayer.Play(Sfx.Play);
                    if (HasEffect(e.DefId, EffectKind.Drain)) CountDrainPlayed++;
                    yield return ShowPlayedCard(e.DefId, e.Player);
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
                            float dist = Mathf.Min(140f, dir.magnitude * 0.5f / Mathf.Max(0.0001f, stage.lossyScale.x));
                            yield return Tweener.Lunge(a.Body, dir, dist, 0.35f);
                        }
                    }
                    break;
                case EventType.UnitDamaged:
                    {
                        SfxPlayer.Play(Sfx.Damage);
                        var v = Find(e.CardId, "battle");
                        SyncBoard();
                        if (v != null) { CoroutineHost.Start(Tweener.Shake(v.Body, 8, 0.25f, Vector2.zero)); yield return PopupAt(v.Root, "-" + e.Amount, new Color(1f, 0.35f, 0.3f), 0.35f); }
                    }
                    break;
                case EventType.PlayerDamaged:
                    SfxPlayer.Play(Sfx.Damage);
                    SyncBoard();
                    CoroutineHost.Start(Tweener.Shake(e.Player == Human ? myLeaderRT : oppLeaderRT, 10, 0.3f, e.Player == Human ? myLeaderPos : oppLeaderPos));
                    yield return PopupAt(e.Player == Human ? myLeaderRT : oppLeaderRT, "-" + e.Amount, new Color(1f, 0.35f, 0.3f), 0.45f);
                    break;
                case EventType.PlayerHealed:
                    SfxPlayer.Play(Sfx.Heal);
                    SyncBoard();
                    yield return PopupAt(e.Player == Human ? myLeaderRT : oppLeaderRT, "+" + e.Amount, Palette.Highlight, 0.4f);
                    break;
                case EventType.UnitBuffed:
                    {
                        SfxPlayer.Play(Sfx.Buff);
                        SyncBoard();
                        var v = Find(e.CardId, "battle");
                        if (v != null) yield return PopupAt(v.Root, "強化", Palette.Highlight, 0.3f);
                    }
                    break;
                case EventType.UnitDestroyed:
                    SfxPlayer.Play(Sfx.Destroy);
                    SyncBoard(); // 消えるビューはフェードアウト
                    yield return Tweener.Wait(0.3f);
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
                    SfxPlayer.Play(Sfx.Destroy);
                    yield return ShowDiscardedCard(e.DefId, e.Player);
                    break;
                case EventType.DamageReduced:
                    {
                        // v0.8 堅牢: 「−1 堅牢」を出す（続く UnitDamaged の数字と重ならないよう上にずらす）
                        CountReduced++;
                        var v = Find(e.CardId, "battle");
                        if (v != null) yield return PopupAt(v.Root, "−" + e.Amount + " 堅牢", new Color(0.70f, 0.85f, 1f), 0.35f, new Vector2(0, 60), 30);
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
                    if (!AutoPlay) SfxPlayer.Play(e.Player == Human ? Sfx.Win : Sfx.Lose);
                    break;
                // MC-20261215-02
                case EventType.ResonanceGenerated:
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
                        SfxPlayer.Play(Sfx.Buff);
                        var r = FindReaction(e.DefId);
                        string name = r != null ? r.Name : e.DefId;
                        yield return ShowBanner("反応「" + name + "」" + (r != null ? "　" + Rules.ColorName(r.A) + "＋" + Rules.ColorName(r.B) : ""), e.Player == Human ? Palette.Highlight : Palette.Target, 0.7f);
                    }
                    break;
                case EventType.FusionStageChanged:
                    {
                        // 段階到達の即時告知
                        SyncBoard();
                        var st = (FusionStage)e.Value;
                        SfxPlayer.Play(Sfx.Turn);
                        yield return ShowBanner("境界融合「" + Rules.StageName(st) + "」到達：" + Rules.StageEffectText(st), Palette.Accent, 1.4f);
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

        IEnumerator ShowBanner(string text, Color color, float duration)
        {
            var bg = UIFactory.Panel(overlay, "TurnBanner", new Color(0, 0, 0, 0.75f), false);
            UIFactory.Center(bg.rectTransform, 1920, 120, 0, 0);
            var t = UIFactory.Text(bg.transform, "Text", text, 54, color, TextAnchor.MiddleCenter, FontStyle.Bold);
            UIFactory.Stretch(t.rectTransform);
            UIFactory.AddOutline(t, Color.black, 2f);
            var g = bg.gameObject.AddComponent<CanvasGroup>();
            g.blocksRaycasts = false;
            yield return Tweener.Fade(g, 0, 1, 0.15f);
            yield return Tweener.Wait(duration * 0.6f);
            yield return Tweener.Fade(g, 1, 0, 0.2f);
            Destroy(bg.gameObject);
        }

        IEnumerator ShowPlayedCard(string defId, int player)
        {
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
            yield return Tweener.Scale(holder, 0.5f, 1f, 0.18f);
            yield return Tweener.Wait(player == Human ? 0.35f : 0.8f);
            yield return Tweener.Fade(g, 1, 0, 0.2f);
            Destroy(holder.gameObject);
        }

        static bool HasEffect(string defId, EffectKind kind)
        {
            var def = defId != null && CardDatabase.Exists(defId) ? CardDatabase.Get(defId) : null;
            if (def == null) return false;
            foreach (var ef in def.Effects) if (ef.Kind == kind) return true;
            return false;
        }

        /// <summary>手札破壊で捨てたカードを表向きで見せる（約 1 秒）。</summary>
        IEnumerator ShowDiscardedCard(string defId, int player)
        {
            var def = defId != null && CardDatabase.Exists(defId) ? CardDatabase.Get(defId) : null;
            if (def == null) yield break;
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
            yield return Tweener.Scale(holder, 0.6f, 1f, 0.15f);
            yield return Tweener.Wait(0.75f);
            yield return Tweener.Fade(g, 1, 0, 0.2f);
            Destroy(holder.gameObject);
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

        void AddLog(string line)
        {
            if (string.IsNullOrEmpty(line)) return;
            logLines.Add(line);
            if (logLines.Count > 120) logLines.RemoveAt(0);
            logDirty = true;
        }

        void LateUpdate()
        {
            if (!logDirty || logText == null) return;
            logDirty = false;
            logText.text = string.Join("\n", logLines);
            Canvas.ForceUpdateCanvases();
            if (logScroll != null) logScroll.verticalNormalizedPosition = 0f;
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
            if (st == UiState.ReactTarget)
            {
                for (int i = members.Count - 1; i >= 0; i--) { var t = Target.ToUnit(members[i], v.Owner); if (ism.IsHighlighted(t) && !ism.IsReactPicked(t)) return members[i]; }
                for (int i = members.Count - 1; i >= 0; i--) if (ism.IsReactPicked(Target.ToUnit(members[i], v.Owner))) return members[i];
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
                for (int i = members.Count - 1; i >= 0; i--) if (ism.IsHighlighted(Target.ToUnit(members[i], v.Owner))) return members[i];
            }
            else if (v.Owner == Human)
            {
                for (int i = members.Count - 1; i >= 0; i--) if (engine.CheckAttacker(Human, members[i]) == FailReason.None) return members[i];
            }
            return members[members.Count - 1];
        }

        void SyncBoard()
        {
            if (mirror == null) return;
            var keep = new HashSet<string>();
            SyncZone(mirror.P[Human].Hand, "hand", myHandRow, CardViewMode.Hand, 150, 210, keep);
            SyncZone(mirror.P[Cpu].Hand, "ohand", oppHandRow, CardViewMode.Back, 68, 95, keep);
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
            myHandLayout.spacing = n <= 1 ? 8 : Mathf.Min(8f, (BoardW - n * 150f) / (n - 1));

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
                if (mode == CardViewMode.Hand && engine != null)
                {
                    // 実効コスト（接触 −1 などの軽減を反映。元コストは取り消し線で併記）
                    var ci = engine.State.Find(m.Id);
                    if (ci != null && ci.Zone == Zone.Hand && ci.Owner == Human) v.SetCostState(engine.EffectiveCostFor(Human, ci));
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
                    v = CardView.Create(row, m.Def, m.Id, m.Owner, CardViewMode.Battle, 140, 185);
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

        /// <summary>このターン、残響の生成（頻度制限）を使ったカードのマーカー。</summary>
        string GenMarker(MirrorCard m)
        {
            if (engine == null || m == null || m.Owner < 0 || m.Owner > 1) return null;
            var def = m.Def;
            if (def == null) return null;
            var keys = engine.State.Players[m.Owner].UsedGenKeys;
            foreach (var e in def.Effects)
                if (e.Kind == EffectKind.GenerateResonance && keys.Contains(e.EffectGroupId ?? def.Id)) return "生成済み";
            return null;
        }

        /// <summary>残響の属性別表示（両者公開。属性表示順 火・水・風・土・光・闇）と効果生成の残り回数。</summary>
        void SyncResonance(RectTransform panel, int player, ref string sig)
        {
            if (panel == null || mirror == null) return;
            var mp = mirror.P[player];
            int genUsed = engine != null ? engine.State.Players[player].EffectGenUsedThisTurn : 0;
            int genLeft = Mathf.Max(0, Rules.EffectGenCapPerTurn - genUsed);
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
                var tex = CardArtProvider.ColorIcon(c);
                if (tex != null)
                {
                    var r = UIFactory.Raw(cell.transform, "Icon", tex, n > 0 ? Palette.Light(c) : new Color(1, 1, 1, 0.3f));
                    UIFactory.Place(r.rectTransform, 4, 4, 28, 28);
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

        /// <summary>今見えているトーストの文（見えていなければ空）。</summary>
        public string VisibleToast { get { return toastGroup != null && toastGroup.alpha > 0.01f && toastText != null ? toastText.text : ""; } }

        void SyncLeaders()
        {
            var me = mirror.P[Human]; var op = mirror.P[Cpu];
            myLifeText.text = Mathf.Max(0, me.Life).ToString();
            oppLifeText.text = Mathf.Max(0, op.Life).ToString();
            myLeaderText.text = "山札 " + me.DeckCount + "　墓地 " + me.GraveCount + "\n手札 " + me.Hand.Count;
            oppLeaderText.text = "山札 " + op.DeckCount + "　墓地 " + op.GraveCount + "\n手札 " + op.Hand.Count;
            if (engine != null && engine.State != null)
            {
                var s = engine.State;
                int a = mirror.Active < 0 ? s.Active : mirror.Active;
                turnText.text = (a == Human ? "あなたのターン" : "CPUのターン") + "（" + Mathf.Max(1, s.PlayerTurnOf(a)) + "ターン目）";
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
            else if (myTurn && st == UiState.Idle && !AutoPlay) banner = HintText();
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
                case UiState.TriggerOrder:
                case UiState.DiscardChoice:
                case UiState.ReactMenu:
                case UiState.ReactTarget:
                case UiState.LinkMenu:
                    return true;
                default:
                    return false;
            }
        }

        string ChoiceSignature()
        {
            var sb = new System.Text.StringBuilder();
            sb.Append(ism.State).Append('|').Append(ism.SelectedOption).Append('|').Append(ism.Options.Count).Append('|').Append(ism.ReactSlot).Append('|').Append(playing);
            foreach (var id in ism.MulliganPicks) sb.Append(id).Append(',');
            if (ism.ReactPicks != null) foreach (var l in ism.ReactPicks) { sb.Append('/'); if (l != null) foreach (var t in l) sb.Append(t).Append(','); }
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
            float listH = draft ? 280 : rows * (rowH + 6);
            float h = 70 + listH + 70 + (mull ? 40 : 0);
            choicePanel.anchorMin = choicePanel.anchorMax = choicePanel.pivot = new Vector2(0.5f, 0.5f);
            choicePanel.sizeDelta = new Vector2(w, h);
            // 盤面の中央（手札にかからない高さ）。マリガン・手札選択は手札を見せるため上寄せ
            float cy = (mull || st == UiState.DiscardChoice) ? 150 : 60;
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
                || st == UiState.TriggerOrder || st == UiState.DiscardChoice || st == UiState.ReactTarget;
            if (confirmable)
            {
                string label = st == UiState.Mulligan ? (ism.MulliganPicks.Count == 0 ? "このまま始める" : ism.MulliganPicks.Count + "枚引き直す")
                    : st == UiState.ReactTarget ? "この対象で決定" : "確定";
                var ok = UIFactory.Button(choicePanel, "Confirm", label, 22, new Color(0.20f, 0.55f, 0.30f), () => Submit(ism.Confirm()));
                UIFactory.Place((RectTransform)ok.transform, w / 2 - 250, by, 240, 50);
                UIFactory.SetInteractable(ok, ism.CanConfirm && !playing);
            }
            string cancelLabel = st == UiState.Mulligan ? "選択を解除" : (st == UiState.PendingErase || st == UiState.DiscardChoice) ? "選択を取り消す"
                : (st == UiState.ChargeColor || st == UiState.ChargeErase || st == UiState.LinkMenu) ? "戻る" : "キャンセル";
            if (st != UiState.Draft && st != UiState.TriggerOrder)
            {
                var cancel = UIFactory.Button(choicePanel, "Cancel", cancelLabel, 20, Palette.PanelLight, () => { ism.Cancel(); RefreshInteraction(); });
                UIFactory.Place((RectTransform)cancel.transform, confirmable ? w / 2 + 10 : w / 2 - 120, by, 240, 50);
                UIFactory.SetInteractable(cancel, ism.CanCancel && !playing);
            }
        }

        void BuildOptionRow(ChoiceOption o, int index, float x, float y, float w, float h)
        {
            bool sel = ism.SelectedOption == index || (ism.State == UiState.ReactTarget && ism.IsReactPicked(o.Target));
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
            UIFactory.Stretch(label.rectTransform, lx + 6, 0, 260, 0);
            label.resizeTextForBestFit = true; label.resizeTextMinSize = 12; label.resizeTextMaxSize = 19;
            var detail = UIFactory.Text(rt, "Detail", UIFactory.SafeText(o.Detail), 15, o.Enabled ? new Color(0.85f, 0.88f, 0.95f) : new Color(1f, 0.65f, 0.55f), TextAnchor.MiddleRight);
            UIFactory.Stretch(detail.rectTransform, w - 260, 0, 10, 0);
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
            var use = UIFactory.Button(popup, "Use", useWhy == null ? "使う" : "使えない：" + useWhy, useWhy == null ? 24 : 17, useWhy == null ? new Color(0.20f, 0.55f, 0.30f) : Palette.ButtonDisabled, () => Submit(ism.ChooseUse()));
            UIFactory.Place((RectTransform)use.transform, 12, 12, 276, 54);
            use.interactable = useWhy == null;
            var chg = UIFactory.Button(popup, "Charge", chgWhy == null ? "チャージ（エネルギーにする）" : chgWhy, chgWhy == null ? 20 : 17, chgWhy == null ? new Color(0.70f, 0.50f, 0.12f) : Palette.ButtonDisabled, () => Submit(ism.ChooseCharge()));
            UIFactory.Place((RectTransform)chg.transform, 12, 74, 276, 54);
            chg.interactable = chgWhy == null;
            float cy = 136;
            if (linkable)
            {
                // カード連動の反応（カードの属性 1 つ＋残響 1 個。反応 → カードの効果 の順に解決）
                var link = UIFactory.Button(popup, "UseLinked", "反応と連動して使う", 20, new Color(0.45f, 0.30f, 0.70f), () => { ism.ChooseUseLinked(); RefreshInteraction(); });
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
                SfxPlayer.Play(Sfx.Click);
                ism.ClickHandCard(v.InstanceId);
                RefreshInteraction();
            }
            else if (views.ContainsKey("battle" + v.InstanceId))
            {
                Submit(ism.ClickUnit(PickStackMember(v), v.Owner)); // スタックは 1 体分として操作する
            }
            else if (views.ContainsKey("ohand" + v.InstanceId))
            {
                ism.Cancel(); RefreshInteraction();
            }
        }

        void OnLeaderClicked(int player, PointerEventData e)
        {
            if (e.button != PointerEventData.InputButton.Left || ism == null || playing || AutoPlay) return;
            Submit(ism.ClickPlayer(player));
        }

        void BackgroundClicked(PointerEventData e)
        {
            if (e.button != PointerEventData.InputButton.Left || ism == null || playing) return;
            // 選択待ち（マリガン・消去・交錯・誘発順序・手札破壊）は空白のクリックで取り消さない
            if (ism.IsChoiceState || ism.State == UiState.ChargeErase || ism.State == UiState.ChargeColor
                || ism.State == UiState.ReactMenu || ism.State == UiState.LinkMenu) return;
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
            UIFactory.Clear(detailHolder);
            var cv = CardView.Create(detailHolder, v.Def, v.InstanceId, v.Owner, CardViewMode.Detail, 300, 420);
            UIFactory.Stretch(cv.Root);
            cv.GetComponent<Image>().raycastTarget = false;
            // バトルゾーンのユニットは現在値を表示
            if (mirror != null)
            {
                var m = mirror.FindBattle(v.InstanceId);
                if (m != null) cv.SetUnitState(m);
            }
            // 手札は実効コスト（軽減時は元コストを取り消し線で併記）
            if (engine != null && views.ContainsKey("hand" + v.InstanceId))
            {
                var ci = engine.State.Find(v.InstanceId);
                if (ci != null && ci.Zone == Zone.Hand && ci.Owner == Human) cv.SetCostState(engine.EffectiveCostFor(Human, ci));
            }
        }

        void OnCardHoverExit(CardView v) { }

        void ClearDetail()
        {
            hoveredId = 0;
            UIFactory.Clear(detailHolder);
            detailHint = UIFactory.Text(detailHolder, "Hint", "カードにマウスを乗せると\nここに詳細が表示されます", 20, Palette.TextDim);
            UIFactory.Stretch(detailHint.rectTransform);
        }

        void ToggleSpeed()
        {
            Tweener.Speed = Tweener.Speed > 1.5f ? 1f : 2f;
            UIFactory.SetButtonLabel(speedButton, "演出速度 x" + (Tweener.Speed > 1.5f ? "2" : "1"));
        }

        void Update()
        {
            if (AutoPlay) return;
            if (Input.GetKeyDown(KeyCode.Escape))
            {
                if (escMenu != null && escMenu.IsOpen) escMenu.Toggle();
                else if (ism != null && ism.CanCancel && !ism.IsChoiceState) CancelSelection();
                else if (escMenu != null) escMenu.Toggle();
            }
            if (Input.GetMouseButtonDown(1)) CancelSelection();
        }
    }

    /// <summary>
    /// 盤面の同名スタック表示の組分け（View 専用。エンジンの個体管理には関与しない）。
    /// カード ID と個体状態がすべて同じユニットを、盤面の並び順を保って 1 組にまとめる。
    /// </summary>
    public static class UnitStacks
    {
        /// <summary>同じスタックにまとめてよいかを決める鍵。ここに無い状態の違いがあると見た目が同じでも別スタックになる。</summary>
        public static string Key(MirrorCard m, string marker)
        {
            return string.Join("|", new string[] {
                m.DefId, m.Owner.ToString(),
                m.Atk.ToString(), m.Health.ToString(), m.MaxHp.ToString(),        // 実効攻撃力・実効体力・蓄積ダメージ（MaxHp − Health）
                m.Tapped ? "T" : "-", m.Sick ? "S" : "-", m.ActionsUsed.ToString(), m.ExtraAction ? "X" : "-", // 行動済み・召喚酔いの別
                m.Protection ? "P" : "-", m.Stealth ? "H" : "-", m.Evasion.ToString(), m.GrantedReduction.ToString(),
                m.Delayed ? "D" + m.DelayedUntilTurn : "-",                        // 付与状態
                marker ?? "" });                                                   // 生成済みマーカー（見た目が違うため）
        }

        /// <summary>この体数以上の同名・同状態の組だけを 1 枚に圧縮する（4 体以下は個別表示のまま）。</summary>
        public const int MinStack = 5;

        public static List<List<MirrorCard>> Group(List<MirrorCard> units, Func<MirrorCard, string> marker)
        {
            var keys = new List<string>();
            var count = new Dictionary<string, int>();
            foreach (var m in units)
            {
                string k = Key(m, marker != null ? marker(m) : null);
                keys.Add(k);
                int n; count.TryGetValue(k, out n); count[k] = n + 1;
            }
            // 盤面の並び順を保つ：圧縮する組は最初の個体の位置に置き、圧縮しない個体はそれぞれの位置に 1 枚ずつ置く
            var result = new List<List<MirrorCard>>();
            var index = new Dictionary<string, int>();
            for (int j = 0; j < units.Count; j++)
            {
                string k = keys[j];
                if (count[k] < MinStack) { result.Add(new List<MirrorCard> { units[j] }); continue; }
                int i;
                if (index.TryGetValue(k, out i)) result[i].Add(units[j]);
                else { index[k] = result.Count; result.Add(new List<MirrorCard> { units[j] }); }
            }
            return result;
        }
    }
}
