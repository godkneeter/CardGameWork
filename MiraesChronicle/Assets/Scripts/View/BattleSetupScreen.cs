using System;
using System.Collections.Generic;
using MiraesChronicle.Core;
using MiraesChronicle.Core.Presentation;
using UnityEngine;
using UnityEngine.UI;

namespace MiraesChronicle.View
{
    /// <summary>
    /// 対戦の準備画面（PROPOSAL_v0.8 §9.5、review_C S-1〜S-6）。
    /// 左: 自分のデッキ（「プリセット／マイデッキ」のタブ、縦スクロール。無効なマイデッキは灰色で理由つき）。
    /// 右: CPU のデッキ（ランダム＋プリセット。MC-20261217-06 から自分の側と同じ 2 列の縦スクロール。枠を大きくして「型」を枠の中に収めた）。
    /// 下: 選んでいる組み合わせと「対戦開始」。前回の選択は ScreenRouter.SetupPlayer / SetupCpu。
    /// 「対戦開始」で対戦が始まったら settings.txt に保存し、次の起動でも戻す（SettingsStore、PROPOSAL_v0.8b §5 §2）。
    /// </summary>
    public sealed class BattleSetupScreen : MonoBehaviour
    {
        // 配置（1920x1080 の左上原点）
        public const float LeftX = 40, LeftW = 900, RightX = 980, RightW = 900, AreaTop = 110, AreaBottom = 876;
        public const float ListY = 180, ListH = 690;            // 左のスクロール（180〜870）
        public const float PTileH = 118, PTilePitch = 128, PTileGap = 10;
        // MC-20261217-06: CPU の一覧も左と同じ大きさのタイル（PTileH・PTilePitch）を 2 列で並べ、縦スクロールで選ぶ
        public const float CpuListX = 990, CpuListW = 880;
        public const float BottomY = 890;

        public const int TabPreset = 0, TabMyDeck = 1;

        sealed class Tile
        {
            public string Key;
            public Image Bg;
            public Button Btn;
            public Outline Line;
            public Text Name;
            public string ColorText;
            public bool Valid;
            public Color BaseColor;
        }

        RectTransform root;
        ModalStack modals;
        RectTransform listContent, cpuContent;
        ScrollRect listScroll, cpuScroll;
        Text emptyText, summaryPlayer, summaryCpu, startReason, note;
        /// <summary>保存していた自分のデッキが使えず既定に戻した（注記で知らせる）。</summary>
        string restoreFallbackFrom;
        Button tabPreset, tabMyDeck, startBtn;
        readonly Button[] levelButtons = new Button[CpuLevels.All.Count]; // MC-20261223-02: CPU の強さ（CpuLevels.All の順）
        readonly List<Tile> playerTiles = new List<Tile>();
        readonly List<Tile> cpuTiles = new List<Tile>();
        string playerKey, cpuKey;
        int tab;

        // ---- AutoTest 用の公開プロパティ
        public string PlayerKey { get { return playerKey; } }
        /// <summary>CPU のプリセット ID（null = ランダム）。</summary>
        public string CpuKey { get { return cpuKey; } }
        /// <summary>選んでいる CPU の強さ（MC-20261223-02）。</summary>
        public CpuLevel SelectedLevel { get { return ScreenRouter.SetupLevel; } }
        public int CurrentTab { get { return tab; } }
        public int PlayerTileCount { get { return playerTiles.Count; } }
        public int CpuTileCount { get { return cpuTiles.Count; } }
        public bool StartEnabled { get { return startBtn != null && startBtn.interactable; } }
        public string SummaryText { get { return (summaryPlayer != null ? summaryPlayer.text : "") + "\n" + (summaryCpu != null ? summaryCpu.text : ""); } }
        public ModalStack Modals { get { return modals; } }
        /// <summary>CPU のタイルの一番下（一覧の中の座標。AutoTest 用）。</summary>
        public float CpuTileBottom { get; private set; }
        /// <summary>CPU の一覧の中身の高さ（ListH を超えるとスクロールする。AutoTest 用）。</summary>
        public float CpuListContentHeight { get { return cpuContent != null ? cpuContent.sizeDelta.y : 0f; } }
        /// <summary>CPU の一覧の今のスクロール位置（AutoTest 用。0 = 先頭）。</summary>
        public float CpuListOffset { get { return cpuContent != null ? cpuContent.anchoredPosition.y : 0f; } }
        /// <summary>CPU のタイルの「型」の行が、どのタイルでも属性の行の下・枠の中に収まっているか（AutoTest 用）。</summary>
        public bool CpuInfoInsideTiles { get; private set; }
        /// <summary>下の注記の文（AutoTest 用）。</summary>
        public string NoteText { get { return note != null ? note.text : ""; } }
        /// <summary>保存していたデッキが見つからず既定に戻したことを注記で知らせているか。</summary>
        public bool RestoreFallbackShown { get { return restoreFallbackFrom != null; } }

        public const string NoteDefault = "選んだデッキは次回も覚えています（「対戦開始」で保存。Esc で戻る）";

        public static BattleSetupScreen Create(RectTransform stage)
        {
            var root = UIFactory.Rect(stage, "BattleSetupScreen");
            UIFactory.Stretch(root);
            var s = root.gameObject.AddComponent<BattleSetupScreen>();
            s.root = root;
            DeckStore.EnsureInit();
            s.InitSelection();
            s.Build();
            s.modals = ModalStack.Attach(root, s.GoBackFromSetup);
            s.ShowTab(s.tab);
            s.BuildCpuTiles();
            s.Refresh();
            return s;
        }

        // ================================================================== 選択

        void InitSelection()
        {
            playerKey = ScreenRouter.SetupPlayer;
            // settings.txt から戻したデッキが削除・無効になっていたら、既定に戻したことを下の注記で 1 回だけ知らせる（A U-1）
            string restored = SettingsStore.TakeRestoredPlayer();
            if (restored != null && restored == playerKey && !IsUsable(playerKey)) restoreFallbackFrom = restored;
            if (!IsUsable(playerKey)) playerKey = DeckDefinitions.All.Count > 0 ? ScreenRouter.PresetKey(DeckDefinitions.All[0].Id) : null;
            ScreenRouter.SetupPlayer = playerKey;
            cpuKey = ScreenRouter.SetupCpu;
            if (cpuKey != null && DeckDefinitions.Get(cpuKey) == null) cpuKey = null;
            ScreenRouter.SetupCpu = cpuKey;
            tab = playerKey != null && playerKey.StartsWith(ScreenRouter.UserPrefix, StringComparison.Ordinal) ? TabMyDeck : TabPreset;
        }

        static bool IsUsable(string key)
        {
            var spec = ScreenRouter.ResolveKey(key);
            return spec != null && ScreenRouter.BattleBlockReason(spec) == null;
        }

        /// <summary>自分のデッキを選ぶ（無効なデッキは選べない）。成功したら true。</summary>
        public bool SelectPlayer(string key)
        {
            if (!IsUsable(key)) return false;
            playerKey = key;
            ScreenRouter.SetupPlayer = key;
            Refresh();
            RevealTile(listScroll, listContent, SelectedPlayerIndex());
            return true;
        }

        /// <summary>CPU のデッキを選ぶ（null = ランダム）。</summary>
        public bool SelectCpu(string presetId)
        {
            if (presetId != null && DeckDefinitions.Get(presetId) == null) return false;
            cpuKey = presetId;
            ScreenRouter.SetupCpu = presetId;
            Refresh();
            RevealTile(cpuScroll, cpuContent, SelectedCpuIndex());
            return true;
        }

        /// <summary>MC-20261223-02: CPU の強さを選ぶ（保存は「対戦開始」の後）。</summary>
        public void SelectLevel(CpuLevel level)
        {
            ScreenRouter.SetupLevel = level;
            Refresh();
        }

        /// <summary>タイルが押せるか（見つからなければ false）。</summary>
        public bool TileInteractable(string key)
        {
            foreach (var t in playerTiles) if (t.Key == key) return t.Btn.interactable;
            return false;
        }

        /// <summary>タイルの属性の表記（見つからなければ null）。CPU のタイルはプリセット ID か "random"。</summary>
        public string TileColorText(string key)
        {
            foreach (var t in playerTiles) if (t.Key == key) return t.ColorText;
            foreach (var t in cpuTiles) if (t.Key == key) return t.ColorText;
            return null;
        }

        // ================================================================== 構築

        void Build()
        {
            var bg = UIFactory.Image(root, "Bg", new Color(0.09f, 0.09f, 0.14f), SpriteFactory.Gradient, true);
            UIFactory.Stretch(bg.rectTransform);
            var title = UIFactory.Text(root, "Title", "対戦の準備", 52, Palette.Accent, TextAnchor.MiddleLeft, FontStyle.Bold);
            UIFactory.Place(title.rectTransform, 40, 20, 420, 80);
            UIFactory.AddOutline(title, new Color(0.3f, 0.1f, 0f), 2f);
            var guide = UIFactory.Text(root, "Guide", "自分のデッキと CPU のデッキを選んで「対戦開始」", 24, Palette.TextDim, TextAnchor.MiddleLeft);
            UIFactory.Place(guide.rectTransform, 480, 34, 1100, 50);
            var back = UIFactory.Button(root, "Back", ScreenRouter.SetupFrom == ReturnTo.DeckList ? "デッキ一覧へ戻る" : "タイトルへ戻る", 24, Palette.PanelLight, GoBackFromSetup);
            UIFactory.Place((RectTransform)back.transform, 1620, 24, 260, 72);

            // 左: 自分のデッキ
            var lp = UIFactory.Panel(root, "LeftPanel", Palette.Panel, false);
            UIFactory.Place(lp.rectTransform, LeftX, AreaTop, LeftW, AreaBottom - AreaTop);
            var lh = UIFactory.Text(root, "LeftHead", "あなたのデッキ", 30, Palette.Text, TextAnchor.MiddleLeft, FontStyle.Bold);
            UIFactory.Place(lh.rectTransform, 60, 118, 380, 52);
            tabPreset = UIFactory.Button(root, "TabPreset", "プリセット（" + DeckDefinitions.All.Count + "）", 22, Palette.PanelLight, () => ShowTab(TabPreset));
            UIFactory.Place((RectTransform)tabPreset.transform, 450, 118, 230, 52);
            UIFactory.AddOutline(tabPreset.targetGraphic, Palette.Accent, 0f);
            tabMyDeck = UIFactory.Button(root, "TabMyDeck", "マイデッキ（" + DeckStore.Decks.Count + "）", 22, Palette.PanelLight, () => ShowTab(TabMyDeck));
            UIFactory.Place((RectTransform)tabMyDeck.transform, 690, 118, 230, 52);
            UIFactory.AddOutline(tabMyDeck.targetGraphic, Palette.Accent, 0f);
            listContent = UIFactory.ScrollArea(root, "PlayerList", 50, ListY, 880, ListH, out listScroll);
            emptyText = UIFactory.Text(root, "Empty", "マイデッキはまだありません。\nタイトルの「マイデッキ」で作れます。", 26, Palette.TextDim);
            UIFactory.Place(emptyText.rectTransform, 50, 400, 880, 120);

            // 右: CPU のデッキ
            var rp = UIFactory.Panel(root, "RightPanel", Palette.Panel, false);
            UIFactory.Place(rp.rectTransform, RightX, AreaTop, RightW, AreaBottom - AreaTop);
            var rh = UIFactory.Text(root, "RightHead", "CPU のデッキ", 30, Palette.Text, TextAnchor.MiddleLeft, FontStyle.Bold);
            UIFactory.Place(rh.rectTransform, 1000, 118, 260, 52);
            // MC-20261223-02: 強さは左のタブと同じ見た目の 3 つのボタンで選ぶ
            var lvh = UIFactory.Text(root, "LevelHead", "強さ", 22, Palette.TextDim, TextAnchor.MiddleRight);
            UIFactory.Place(lvh.rectTransform, 1270, 118, 150, 52);
            for (int i = 0; i < levelButtons.Length; i++)
            {
                var level = CpuLevels.All[i];
                var b = UIFactory.Button(root, "Level_" + level, CpuLevels.Name(level), 22, Palette.PanelLight, () => SelectLevel(level));
                UIFactory.Place((RectTransform)b.transform, 1435 + i * 143, 118, 135, 52);
                UIFactory.AddOutline(b.targetGraphic, Palette.Accent, 0f);
                levelButtons[i] = b;
            }
            cpuContent = UIFactory.ScrollArea(root, "CpuList", CpuListX, ListY, CpuListW, ListH, out cpuScroll);

            // 下: 選んでいる組み合わせ（スクロールで選択中のタイルが見えなくても、何を選んだかわかるように: S-4）
            var sp = UIFactory.Panel(root, "Summary", new Color(0.05f, 0.06f, 0.10f, 0.95f), false);
            UIFactory.Place(sp.rectTransform, 40, BottomY, 1370, 160);
            UIFactory.AddOutline(sp, new Color(1, 1, 1, 0.2f), 1.5f);
            summaryPlayer = UIFactory.Text(root, "SummaryPlayer", "", 28, Palette.Text, TextAnchor.MiddleLeft, FontStyle.Bold);
            summaryPlayer.supportRichText = false;
            UIFactory.Place(summaryPlayer.rectTransform, 64, BottomY + 14, 1330, 46);
            summaryCpu = UIFactory.Text(root, "SummaryCpu", "", 28, Palette.Text, TextAnchor.MiddleLeft, FontStyle.Bold);
            summaryCpu.supportRichText = false;
            UIFactory.Place(summaryCpu.rectTransform, 64, BottomY + 62, 1330, 46);
            note = UIFactory.Text(root, "Note", NoteDefault, 18, Palette.TextDim, TextAnchor.MiddleLeft);
            note.supportRichText = false;
            if (restoreFallbackFrom != null)
            {
                var fb = ScreenRouter.ResolveKey(playerKey);
                note.text = "前回のデッキが使えないため「" + (fb != null ? fb.Name : "既定") + "」を選びました（「対戦開始」で保存。Esc で戻る）";
                note.color = new Color(1f, 0.8f, 0.45f);
            }
            UIFactory.Place(note.rectTransform, 64, BottomY + 112, 1330, 34);

            startBtn = UIFactory.Button(root, "Start", "対戦開始", 40, new Color(0.20f, 0.55f, 0.32f), () => StartBattle());
            UIFactory.Place((RectTransform)startBtn.transform, 1440, BottomY, 440, 110);
            UIFactory.AddOutline(startBtn.targetGraphic, Palette.Accent, 2f);
            UIFactory.ApplyButtonArt(startBtn); // MC-20261215-10: ボタン素材（無ければ現行の色）
            startReason = UIFactory.Text(root, "StartReason", "", 20, new Color(1f, 0.6f, 0.45f), TextAnchor.MiddleCenter);
            UIFactory.Place(startReason.rectTransform, 1440, BottomY + 116, 440, 36);
        }

        /// <summary>左のタブを切り替える（0 = プリセット、1 = マイデッキ）。</summary>
        public void ShowTab(int t)
        {
            tab = t == TabMyDeck ? TabMyDeck : TabPreset;
            UIFactory.Clear(listContent);
            playerTiles.Clear();
            float cw = 880 - 14 - 3 * PTileGap; // Viewport はスクロールバー分の 14 を引いた幅
            float w = Mathf.Floor(cw / 2);
            int i = 0;
            if (tab == TabPreset)
            {
                foreach (var d in DeckDefinitions.All) { BuildPresetTile(d, i, w); i++; }
            }
            else
            {
                foreach (var u in DeckStore.Decks) { BuildUserTile(u, i, w); i++; }
            }
            int rows = (i + 1) / 2;
            listContent.sizeDelta = new Vector2(0, ListContentHeight(rows));
            emptyText.gameObject.SetActive(tab == TabMyDeck && i == 0);
            SetTabLook(tabPreset, tab == TabPreset);
            SetTabLook(tabMyDeck, tab == TabMyDeck);
            listScroll.verticalNormalizedPosition = 1f;
            Refresh();
            EnsureSelectedVisible();
        }

        static void SetTabLook(Button b, bool on)
        {
            ((Image)b.targetGraphic).color = on ? new Color(0.30f, 0.45f, 0.75f) : Palette.PanelLight;
            var o = b.GetComponent<Outline>();
            if (o != null) o.effectDistance = on ? new Vector2(3, -3) : Vector2.zero;
            var t = b.GetComponentInChildren<Text>();
            if (t != null) t.color = on ? Color.white : Palette.TextDim;
        }

        Tile MakeTile(Transform parent, string key, float x, float y, float w, float h, bool valid, Action onClick)
        {
            var img = UIFactory.Image(parent, "Tile_" + key, Color.white, SpriteFactory.Rounded, true);
            UIFactory.Place(img.rectTransform, x, y, w, h);
            var tile = new Tile { Key = key, Bg = img, Valid = valid, BaseColor = valid ? new Color(0.14f, 0.15f, 0.22f) : new Color(0.13f, 0.13f, 0.15f) };
            img.color = tile.BaseColor;
            tile.Line = UIFactory.AddOutline(img, Palette.Accent, 0f);
            var btn = img.gameObject.AddComponent<Button>();
            btn.targetGraphic = img;
            btn.navigation = new Navigation { mode = Navigation.Mode.None };
            var cb = btn.colors; cb.highlightedColor = new Color(1.3f, 1.3f, 1.3f); cb.colorMultiplier = 1.3f; cb.disabledColor = new Color(0.8f, 0.8f, 0.8f, 1f); btn.colors = cb;
            btn.interactable = valid;
            if (valid) btn.onClick.AddListener(() => { SfxPlayer.Play(Sfx.Click); onClick(); });
            tile.Btn = btn;
            return tile;
        }

        /// <summary>属性チップを並べ、表記（「炎 × 森」「炎（単色）」）を返す。</summary>
        static string BuildColorRow(Transform parent, IList<CardColor> colors, int extra, float x, float y, float h, int fontSize, bool dim)
        {
            if (colors.Count == 0)
            {
                var t = UIFactory.Text(parent, "NoColor", "属性なし", fontSize, Palette.TextDim, TextAnchor.MiddleLeft);
                UIFactory.Place(t.rectTransform, x, y, 200, h);
                return "属性なし";
            }
            string label = "";
            float cx = x;
            for (int i = 0; i < colors.Count; i++)
            {
                if (i > 0)
                {
                    var times = UIFactory.Text(parent, "Times", "×", fontSize, Palette.TextDim);
                    UIFactory.Place(times.rectTransform, cx, y, 24, h);
                    cx += 24;
                    label += " × ";
                }
                bool mono = colors.Count == 1 && extra == 0;
                cx += UIFactory.ColorChip(parent, colors[i], cx, y, h, fontSize, mono ? "（単色）" : "", dim) + 4;
                label += Rules.ColorName(colors[i]) + (mono ? "（単色）" : "");
            }
            if (extra > 0)
            {
                var more = UIFactory.Text(parent, "More", "＋" + extra, fontSize, Palette.TextDim, TextAnchor.MiddleLeft);
                UIFactory.Place(more.rectTransform, cx + 4, y, 60, h);
                label += " ＋" + extra;
            }
            return label;
        }

        void BuildPresetTile(DeckDefinition d, int index, float w)
        {
            string key = ScreenRouter.PresetKey(d.Id);
            float x = PTileGap + (index % 2) * (w + PTileGap), y = PTileGap + (index / 2) * PTilePitch;
            var tile = MakeTile(listContent, key, x, y, w, PTileH, true, () => SelectPlayer(key));
            var band = UIFactory.Image(tile.Bg.transform, "Band", Palette.Of(d.ColorA), SpriteFactory.Rounded);
            UIFactory.Place(band.rectTransform, 8, 8, 10, PTileH - 16);
            tile.Name = UIFactory.Text(tile.Bg.transform, "Name", d.Name, 26, Palette.Text, TextAnchor.MiddleLeft, FontStyle.Bold);
            UIFactory.Place(tile.Name.rectTransform, 28, 6, w - 28 - 96, 40);
            tile.ColorText = BuildColorRow(tile.Bg.transform, d.Colors, 0, 28, 48, 30, 18, false);
            string line = KeyCardLine(d);
            var info = UIFactory.Text(tile.Bg.transform, "Info", line, 18, Palette.TextDim, TextAnchor.MiddleLeft);
            info.verticalOverflow = VerticalWrapMode.Truncate; // 長い文は隣に重ねず切る
            UIFactory.Place(info.rectTransform, 28, 82, w - 28 - 96, 30);
            AddKeyArt(tile.Bg.transform, d, w - 88, 18, 76);
            playerTiles.Add(tile);
        }

        void BuildUserTile(UserDeck u, int index, float w)
        {
            string key = ScreenRouter.UserKey(u.Id);
            var chk = DeckRules.Check(u.Cards);
            string reason = ShortReason(chk);
            float x = PTileGap + (index % 2) * (w + PTileGap), y = PTileGap + (index / 2) * PTilePitch;
            var tile = MakeTile(listContent, key, x, y, w, PTileH, chk.IsValid, () => SelectPlayer(key));
            var top = DeckRules.TopColors(u.Cards);
            var shown = new List<CardColor>();
            for (int i = 0; i < top.Count && i < 2; i++) shown.Add(top[i]);
            var band = UIFactory.Image(tile.Bg.transform, "Band", chk.IsValid ? Palette.Of(shown.Count > 0 ? shown[0] : CardColor.Neutral) : new Color(0.35f, 0.35f, 0.38f), SpriteFactory.Rounded);
            UIFactory.Place(band.rectTransform, 8, 8, 10, PTileH - 16);
            tile.Name = UIFactory.Text(tile.Bg.transform, "Name", u.Name, 26, chk.IsValid ? Palette.Text : Palette.TextDim, TextAnchor.MiddleLeft, FontStyle.Bold);
            tile.Name.supportRichText = false;
            UIFactory.Place(tile.Name.rectTransform, 28, 6, w - 40, 40);
            tile.ColorText = BuildColorRow(tile.Bg.transform, shown, Mathf.Max(0, top.Count - 2), 28, 48, 30, 18, !chk.IsValid);
            var info = UIFactory.Text(tile.Bg.transform, "Info", chk.IsValid ? DeckStatsPanel.CountLabel(chk.Count) + "　対戦可" : "対戦できません：" + reason, 18,
                chk.IsValid ? Palette.TextDim : new Color(1f, 0.6f, 0.45f), TextAnchor.MiddleLeft);
            info.verticalOverflow = VerticalWrapMode.Truncate; // 長い文は隣に重ねず切る
            UIFactory.Place(info.rectTransform, 28, 82, w - 40, 30);
            playerTiles.Add(tile);
        }

        /// <summary>無効なデッキの理由を 1 行で（例「38 / 40〜60 枚」）。全文は ScreenRouter.BattleBlockReason。</summary>
        public static string ShortReason(DeckCheck chk)
        {
            if (chk.IsValid) return "";
            foreach (var i in chk.Issues)
            {
                if (!i.IsError) continue;
                switch (i.Code)
                {
                    case DeckIssueCode.WrongSize: return DeckStatsPanel.CountLabel(chk.Count);
                    case DeckIssueCode.TooManyCopies: return "同じカードが" + (Rules.MaxCopies + 1) + "枚以上";
                    case DeckIssueCode.Token: return "トークンが入っている";
                    case DeckIssueCode.UnknownCard: return "存在しないカード";
                }
            }
            return "エラーあり";
        }

        static string KeyCardLine(DeckDefinition d)
        {
            if (!string.IsNullOrEmpty(d.KeyCardId) && CardDatabase.Exists(d.KeyCardId)) return "切り札：" + CardDatabase.Get(d.KeyCardId).Name;
            if (!string.IsNullOrEmpty(d.Archetype)) return d.Archetype;
            return "";
        }

        static void AddKeyArt(Transform parent, DeckDefinition d, float x, float y, float size)
        {
            if (string.IsNullOrEmpty(d.KeyCardId) || !CardDatabase.Exists(d.KeyCardId)) return;
            var def = CardDatabase.Get(d.KeyCardId);
            var tex = CardArtProvider.Get(def.ArtKey);
            if (tex == null) return;
            var bg = UIFactory.Image(parent, "KeyArtBg", Palette.Dark(def.Color), SpriteFactory.Rounded);
            UIFactory.Place(bg.rectTransform, x, y, size, size);
            UIFactory.AddOutline(bg, Palette.Of(def.Color), 1.5f);
            var r = UIFactory.Raw(bg.transform, "Art", tex, Palette.Light(def.Color));
            UIFactory.Stretch(r.rectTransform, 6, 6, 6, 6);
        }

        void BuildCpuTiles()
        {
            cpuTiles.Clear();
            UIFactory.Clear(cpuContent);
            var all = DeckDefinitions.All;
            int count = all.Count + 1;
            float cw = CpuListW - 14 - 3 * PTileGap; // Viewport はスクロールバー分の 14 を引いた幅
            float w = Mathf.Floor(cw / 2), h = PTileH;
            const float infoY = 82, infoH = 30, colorY = 48, colorH = 30;
            CpuTileBottom = 0;
            CpuInfoInsideTiles = infoY >= colorY + colorH && infoY + infoH <= h;
            for (int i = 0; i < count; i++)
            {
                float x = PTileGap + (i % 2) * (w + PTileGap), y = PTileGap + (i / 2) * PTilePitch;
                CpuTileBottom = Mathf.Max(CpuTileBottom, y + h);
                if (i == 0)
                {
                    var t = MakeTile(cpuContent, "random", x, y, w, h, true, () => SelectCpu(null));
                    t.Name = UIFactory.Text(t.Bg.transform, "Name", "ランダム", 26, Palette.Text, TextAnchor.MiddleLeft, FontStyle.Bold);
                    UIFactory.Place(t.Name.rectTransform, 28, 6, w - 40, 40);
                    var sub = UIFactory.Text(t.Bg.transform, "Info", "毎回プリセットから選ぶ\n（自分と同じデッキは除く）", 18, Palette.TextDim, TextAnchor.UpperLeft);
                    UIFactory.Place(sub.rectTransform, 28, 50, w - 40, h - 56);
                    t.ColorText = "ランダム";
                    cpuTiles.Add(t);
                    continue;
                }
                var d = all[i - 1];
                string id = d.Id;
                var tile = MakeTile(cpuContent, id, x, y, w, h, true, () => SelectCpu(id));
                var band = UIFactory.Image(tile.Bg.transform, "Band", Palette.Of(d.ColorA), SpriteFactory.Rounded);
                UIFactory.Place(band.rectTransform, 8, 8, 10, h - 16);
                tile.Name = UIFactory.Text(tile.Bg.transform, "Name", d.Name, 26, Palette.Text, TextAnchor.MiddleLeft, FontStyle.Bold);
                tile.Name.resizeTextForBestFit = true; tile.Name.resizeTextMinSize = 20; tile.Name.resizeTextMaxSize = 26;
                UIFactory.Place(tile.Name.rectTransform, 28, 6, w - 28 - 96, 40);
                tile.ColorText = BuildColorRow(tile.Bg.transform, d.Colors, 0, 28, colorY, colorH, 18, false);
                // 「型」（速攻・制御など）は属性の行の下の段（枠の中）に置く。長い文は切る
                var info = UIFactory.Text(tile.Bg.transform, "Info", d.Archetype ?? "", 18, Palette.TextDim, TextAnchor.MiddleLeft);
                info.verticalOverflow = VerticalWrapMode.Truncate;
                UIFactory.Place(info.rectTransform, 28, infoY, w - 28 - 96, infoH);
                AddKeyArt(tile.Bg.transform, d, w - 88, 18, 76);
                cpuTiles.Add(tile);
            }
            cpuContent.sizeDelta = new Vector2(0, ListContentHeight((count + 1) / 2));
            cpuScroll.verticalNormalizedPosition = 1f;
            EnsureCpuSelectedVisible();
        }

        /// <summary>選んでいる CPU のタイルの番号（0 = ランダム）。</summary>
        int SelectedCpuIndex()
        {
            for (int i = 0; i < cpuTiles.Count; i++) if (cpuKey != null && cpuTiles[i].Key == cpuKey) return i;
            return 0;
        }

        /// <summary>選んでいる自分のタイルの番号（今のタブに無ければ -1）。</summary>
        int SelectedPlayerIndex()
        {
            for (int i = 0; i < playerTiles.Count; i++) if (playerTiles[i].Key == playerKey) return i;
            return -1;
        }

        /// <summary>MC-20261223-01: 選んだタイルが一覧の端で見切れていたら、行の区切りにそろえて全部見える所まで動かす。</summary>
        static void RevealTile(ScrollRect scroll, RectTransform content, int index)
        {
            if (index < 0) return;
            float now = content.anchoredPosition.y;
            float y = ListReveal.OffsetFor(now, index / 2, PTileH, PTilePitch, PTileGap, ListH, content.sizeDelta.y);
            if (Mathf.Approximately(y, now)) return;
            scroll.StopMovement();
            content.anchoredPosition = new Vector2(content.anchoredPosition.x, y);
        }

        /// <summary>選んでいる CPU のタイルが、一覧の中で上下とも見切れずに見えているか（AutoTest 用）。</summary>
        public bool CpuSelectedFullyVisible
        {
            get { return ListReveal.IsVisible(CpuListOffset, SelectedCpuIndex() / 2, PTileH, PTilePitch, PTileGap, ListH); }
        }

        void EnsureCpuSelectedVisible()
        {
            int idx = SelectedCpuIndex();
            float contentH = cpuContent.sizeDelta.y;
            if (contentH <= ListH) return;
            cpuContent.anchoredPosition = new Vector2(cpuContent.anchoredPosition.x, ListScrollFor(idx / 2, contentH));
        }

        /// <summary>CPU の一覧をスクロールする（0 = 下端、1 = 上端。AutoTest 用）。</summary>
        public void ScrollCpuList(float normalized) { cpuScroll.verticalNormalizedPosition = Mathf.Clamp01(normalized); }

        // ================================================================== 表示の更新

        void Refresh()
        {
            foreach (var t in playerTiles) SetTileLook(t, t.Key == playerKey);
            foreach (var t in cpuTiles) SetTileLook(t, cpuKey == null ? t.Key == "random" : t.Key == cpuKey);
            for (int i = 0; i < levelButtons.Length; i++) if (levelButtons[i] != null) SetTabLook(levelButtons[i], CpuLevels.All[i] == ScreenRouter.SetupLevel);
            var spec = ScreenRouter.ResolveKey(playerKey);
            if (summaryPlayer != null)
            {
                summaryPlayer.text = "あなた：" + (spec != null ? "「" + spec.Name + "」（" + PlayerColorLabel(playerKey, spec) + "）" : "（未選択）");
                var cd = cpuKey != null ? DeckDefinitions.Get(cpuKey) : null;
                summaryCpu.text = "　 vs　CPU：" + (cd != null ? "「" + cd.Name + "」（" + cd.ColorLabel + "）" : "ランダム") + "　強さ：" + CpuLevels.Name(ScreenRouter.SetupLevel);
            }
            bool ok = spec != null && ScreenRouter.BattleBlockReason(spec) == null;
            if (startBtn != null)
            {
                UIFactory.SetInteractable(startBtn, ok);
                startReason.text = ok ? "" : "自分のデッキを選んでください";
            }
        }

        static string PlayerColorLabel(string key, DeckSpec spec)
        {
            if (spec.IsPreset) { var d = DeckDefinitions.Get(spec.PresetId); if (d != null) return d.ColorLabel; }
            return DeckStatsPanel.ColorLabel(spec.Cards);
        }

        static void SetTileLook(Tile t, bool on)
        {
            t.Bg.color = on ? new Color(0.24f, 0.28f, 0.44f) : t.BaseColor;
            if (t.Line != null) t.Line.effectDistance = on ? new Vector2(4, -4) : Vector2.zero;
        }

        void EnsureSelectedVisible()
        {
            int idx = SelectedPlayerIndex();
            if (idx < 0) return;
            float contentH = listContent.sizeDelta.y;
            if (contentH <= ListH) return;
            listContent.anchoredPosition = new Vector2(listContent.anchoredPosition.x, ListScrollFor(idx / 2, contentH));
        }

        /// <summary>
        /// 左の一覧の高さ（MC-20261216-07：一番下までスクロールしたときも行の途中で止まらないよう、
        /// スクロール量が行の間隔の倍数になるまで下に余白を足す）。
        /// </summary>
        public static float ListContentHeight(int rows)
        {
            float h = PTileGap + rows * PTilePitch;
            if (h <= ListH) return h;
            float over = Mathf.Ceil((h - ListH) / PTilePitch) * PTilePitch;
            return ListH + over;
        }

        /// <summary>
        /// 選んでいる行を見せるスクロール位置（MC-20261216-07：選んだ行の 1 行上を先頭にし、行の区切りに揃える。
        /// 以前は下端で切り詰めた位置が行の途中になり、先頭の行が半分隠れていた）。
        /// </summary>
        public static float ListScrollFor(int row, float contentH)
        {
            float max = Mathf.Max(0, contentH - ListH);
            float target = Mathf.Clamp((row - 1) * PTilePitch, 0, max);
            return Mathf.Floor(target / PTilePitch) * PTilePitch;
        }

        /// <summary>左の一覧の今のスクロール位置（AutoTest 用。0 = 先頭）。</summary>
        public float PlayerListOffset { get { return listContent != null ? listContent.anchoredPosition.y : 0f; } }

        /// <summary>左の一覧をスクロールする（0 = 下端、1 = 上端。AutoTest 用）。</summary>
        public void ScrollPlayerList(float normalized) { listScroll.verticalNormalizedPosition = Mathf.Clamp01(normalized); }

        public void ShowNotice(string title, string body) { modals.Notice(title, body); }

        // ================================================================== 操作

        /// <summary>対戦開始（戻り先は準備画面）。開始できたら true。始まった後だけ選択を settings.txt に保存する（失敗しても対戦は続ける）。</summary>
        public bool StartBattle()
        {
            var player = ScreenRouter.ResolveKey(playerKey);
            if (player == null) return false;
            var cd = cpuKey != null ? DeckDefinitions.Get(cpuKey) : null;
            string pk = playerKey, ck = cd != null ? cpuKey : null;
            bool ok = ScreenRouter.StartBattle(player, cd != null ? DeckSpec.FromPreset(cd) : null, ReturnTo.BattleSetup);
            if (ok) SettingsStore.SaveSetup(pk, ck, ScreenRouter.SetupLevel);
            return ok;
        }

        void GoBackFromSetup()
        {
            if (ScreenRouter.SetupFrom == ReturnTo.DeckList) ScreenRouter.ShowDeckList(); else ScreenRouter.ShowTitle();
        }
    }
}
