using System;
using System.Collections.Generic;
using System.Globalization;
using MiraesChronicle.Core;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace MiraesChronicle.View
{
    /// <summary>
    /// デッキ編集（v0.6 §9.3）。
    /// 左: カードプール 5 列（1 回だけ生成し、フィルタは SetActive）／中: 固定の詳細パネル／右: デッキ内容。
    /// 編集は作業用コピーに対して行い、保存したときだけ一覧へ反映する。
    /// </summary>
    public sealed class DeckEditScreen : MonoBehaviour
    {
        const float CardW = 176, CardH = 246, Gap = 14, Pad = 10;
        const int Cols = 5;

        RectTransform root;
        ModalStack modals;
        Toast toast;
        UserDeck deck;           // 作業用コピー
        bool isNew;
        readonly List<string> cards = new List<string>();
        string savedName;
        string savedKey;

        // プール
        RectTransform poolContent;
        ScrollRect poolScroll;
        readonly List<CardDefinition> pool = new List<CardDefinition>();
        readonly Dictionary<string, CardView> poolViews = new Dictionary<string, CardView>();
        readonly Dictionary<string, GameObject> poolBadges = new Dictionary<string, GameObject>();
        readonly Dictionary<string, Text> poolBadgeTexts = new Dictionary<string, Text>();
        Text emptyFilter;
        Button clearFilterBtn;

        // フィルタ
        CardColor? filterColor;         // null = 全（ボタンの番号は ColorOrder の位置＋1。enum の値には直結しない: review_C E-1）
        int filterType = -1;            // -1 = 全, 0 = ユニット, 1 = スペル
        int filterCost = -1;            // -1 = 全, 1..6（6 = 6 以上）
        string filterText = "";
        readonly List<Button> colorBtns = new List<Button>(), typeBtns = new List<Button>(), costBtns = new List<Button>();
        InputField searchBox, nameBox;

        // 詳細
        RectTransform detailHolder;
        Text detailHint, detailCount;
        Button detailAdd, detailRemove;
        string detailId;

        // 右側
        Text countText, countSub, issueText, dirtyText;
        DeckStatsPanel stats;
        RectTransform listContent;
        ScrollRect listScroll;
        Button saveBtn;

        bool quitConfirmed, quitDialogOpen;
        Vector2 countBasePos;

        // ---- AutoTest 用の公開プロパティ
        public int Count { get { return cards.Count; } }
        public bool IsDirty
        {
            get
            {
                if (isNew && cards.Count == 0) return false; // 何も入れていない新規デッキは確認しない
                return CurrentKey() != savedKey || UserDeckCodec.SanitizeName(nameBox != null ? nameBox.text : deck.Name) != savedName;
            }
        }
        public string ToastText { get { return toast != null ? toast.Current : ""; } }
        public float BuildMs { get; private set; }
        public int VisiblePoolCount { get; private set; }
        public UserDeck WorkingDeck { get { return deck; } }
        public ModalStack Modals { get { return modals; } }
        public CardView PoolView(string id) { CardView v; return poolViews.TryGetValue(id, out v) ? v : null; }
        public List<string> Cards { get { return cards; } }
        public DeckStatsPanel Stats { get { return stats; } }
        /// <summary>属性フィルタのボタン数（全て＋ColorOrder の 7 色）。</summary>
        public int ColorFilterButtonCount { get { return colorBtns.Count; } }
        /// <summary>属性フィルタのボタンの文字（AutoTest 用）。</summary>
        public string ColorFilterLabel(int i) { var t = colorBtns[i].GetComponentInChildren<Text>(); return t != null ? t.text : ""; }
        public CardColor? ColorFilter { get { return filterColor; } }
        /// <summary>属性で絞り込む（null = 全て）。ボタンを押したときと同じ経路。</summary>
        public void SetColorFilter(CardColor? c) { filterColor = c; ApplyFilter(); }
        /// <summary>表示中のプールのカード（表示の順）。</summary>
        public List<CardDefinition> VisiblePool()
        {
            var l = new List<CardDefinition>();
            foreach (var def in pool) if (poolViews[def.Id].gameObject.activeSelf) l.Add(def);
            return l;
        }

        public static DeckEditScreen Create(RectTransform stage, UserDeck deck, bool isNew)
        {
            float t0 = Time.realtimeSinceStartup;
            var root = UIFactory.Rect(stage, "DeckEditScreen");
            UIFactory.Stretch(root);
            var s = root.gameObject.AddComponent<DeckEditScreen>();
            s.root = root;
            s.deck = deck.Clone();
            s.isNew = isNew;
            s.cards.AddRange(s.deck.Cards);
            s.cards.Sort(DeckRules.CanonicalOrder);
            s.savedName = isNew ? "\u0000new" : UserDeckCodec.SanitizeName(s.deck.Name); // 新規は保存するまで未保存扱い
            s.savedKey = isNew ? "\u0000new" : s.CurrentKey();
            s.Build();
            s.modals = ModalStack.Attach(root, () => s.RequestLeave(s.GoList));
            s.RefreshAll();
            s.BuildMs = (Time.realtimeSinceStartup - t0) * 1000f;
            return s;
        }

        void OnEnable() { Application.wantsToQuit += OnWantsToQuit; }
        void OnDisable() { Application.wantsToQuit -= OnWantsToQuit; }

        bool OnWantsToQuit()
        {
            if (quitConfirmed || AutoTestRunner.Active || !IsDirty) return true;
            if (quitDialogOpen) return false; // ×を連打しても確認は 1 つだけ
            quitDialogOpen = true;
            var dlg = modals.Confirm("保存していない変更があります", "このまま終了すると、編集中のデッキの変更は失われます。",
                new ModalStack.Choice("保存して終了", Palette.Button, () => { if (TrySave()) { quitConfirmed = true; Application.Quit(); } }),
                new ModalStack.Choice("破棄して終了", Palette.Danger, () => { quitConfirmed = true; Application.Quit(); }),
                new ModalStack.Choice("キャンセル", Palette.PanelLight, () => quitDialogOpen = false, true));
            return false;
        }

        string CurrentKey()
        {
            var l = new List<string>(cards);
            l.Sort(StringComparer.Ordinal);
            return string.Join(",", l.ToArray());
        }

        // ================================================================== 構築

        void Build()
        {
            var bg = UIFactory.Image(root, "Bg", new Color(0.08f, 0.09f, 0.13f), SpriteFactory.Gradient, true);
            UIFactory.Stretch(bg.rectTransform);

            // 上部バー
            var title = UIFactory.Text(root, "Title", "デッキ編集", 40, Palette.Accent, TextAnchor.MiddleLeft, FontStyle.Bold);
            UIFactory.Place(title.rectTransform, 24, 18, 240, 64);
            var nl = UIFactory.Text(root, "NameLabel", "デッキ名", 22, Palette.TextDim, TextAnchor.MiddleRight);
            UIFactory.Place(nl.rectTransform, 260, 22, 110, 56);
            nameBox = UIFactory.InputBox(root, "NameBox", "デッキ名（16文字まで）", 26, Rules.DeckNameMax);
            UIFactory.Place(nameBox.GetComponent<RectTransform>(), 380, 22, 480, 56);
            nameBox.text = deck.Name;
            nameBox.onValueChanged.AddListener(_ => RefreshDirty());
            nameBox.onEndEdit.AddListener(_ => { nameBox.text = UserDeckCodec.SanitizeName(nameBox.text); RefreshDirty(); });
            dirtyText = UIFactory.Text(root, "Dirty", "", 22, new Color(1f, 0.75f, 0.35f), TextAnchor.MiddleLeft, FontStyle.Bold);
            UIFactory.Place(dirtyText.rectTransform, 876, 22, 300, 56);
            saveBtn = UIFactory.Button(root, "Save", "保存", 28, new Color(0.20f, 0.55f, 0.32f), () => { if (TrySave()) { toast.Show("保存しました"); } });
            UIFactory.Place((RectTransform)saveBtn.transform, 1440, 18, 210, 68);
            UIFactory.ApplyButtonArt(saveBtn); // MC-20261215-10: ボタン素材（無ければ現行の色）
            var back = UIFactory.Button(root, "Back", "一覧へ戻る", 26, Palette.PanelLight, () => RequestLeave(GoList));
            UIFactory.Place((RectTransform)back.transform, 1670, 18, 230, 68);

            BuildFilters();

            // 案内文は検索欄の右（B の寸法案: 検索 24〜444、案内文 460〜990、y=222 の行）
            var guide = UIFactory.Text(root, "Guide", "左クリック：追加／右クリック：1枚減らす", 18, Palette.Text, TextAnchor.MiddleLeft);
            UIFactory.Place(guide.rectTransform, 460, 220, 530, 38);

            // プール
            poolContent = UIFactory.ScrollArea(root, "Pool", 20, 260, 970, 800, out poolScroll, true);
            foreach (var def in CardDatabase.All) if (def.IsDeckCard) pool.Add(def);
            pool.Sort((a, b) =>
            {
                int c = a.Cost.CompareTo(b.Cost); if (c != 0) return c;
                c = Rules.DisplayIndex(a.Color).CompareTo(Rules.DisplayIndex(b.Color)); if (c != 0) return c;
                return DeckRules.CanonicalOrder(a.Id, b.Id);
            });
            for (int i = 0; i < pool.Count; i++) BuildPoolCard(pool[i], i + 1);
            emptyFilter = UIFactory.Text(poolContent, "EmptyFilter", "条件に合うカードがありません", 26, Palette.TextDim);
            UIFactory.Place(emptyFilter.rectTransform, 0, 120, 956, 60);
            clearFilterBtn = UIFactory.Button(poolContent, "ClearFilter", "フィルタを解除", 24, Palette.Button, ClearFilters);
            UIFactory.Place((RectTransform)clearFilterBtn.transform, 358, 200, 240, 64);

            BuildDetail();
            BuildRight();

            toast = Toast.Create(root, 160, 980, 700, 60);
        }

        Button Toggle(List<Button> group, string label, float x, float y, float w, Action onClick, int fontSize = 22)
        {
            var b = UIFactory.Button(root, "F_" + label, label, fontSize, Palette.PanelLight, () => onClick());
            UIFactory.Place((RectTransform)b.transform, x, y, w, 50);
            UIFactory.AddOutline(b.targetGraphic, Palette.Accent, 0f);
            var lbl = b.GetComponentInChildren<Text>();
            if (lbl != null) lbl.horizontalOverflow = HorizontalWrapMode.Overflow; // 「ユニット」(20pt×4=80px) をボタン幅 92 で折り返さない
            group.Add(b);
            return b;
        }

        // フィルタの寸法（v08_review_B §4。左の領域は x=24〜990）
        public const float ColorBtnX = 84, ColorBtnPitch = 112, ColorBtnW = 104;
        public const float TypeBtnX = 84, TypeBtnPitch = 100, TypeBtnW = 92;
        public const float CostBtnX = 460, CostBtnPitch = 58, CostBtnW = 52;

        void BuildFilters()
        {
            // 1 段目: 属性（全て＋ColorOrder の順の 7 色。アイコン＋属性名）
            var l1 = UIFactory.Text(root, "LColor", "属性", 20, Palette.TextDim, TextAnchor.MiddleLeft);
            UIFactory.Place(l1.rectTransform, 24, 100, 56, 50);
            Toggle(colorBtns, "全て", ColorBtnX, 100, ColorBtnW, () => { filterColor = null; ApplyFilter(); });
            for (int i = 0; i < Rules.ColorOrder.Count; i++)
            {
                CardColor c = Rules.ColorOrder[i];
                var b = Toggle(colorBtns, Rules.ColorName(c), ColorBtnX + (i + 1) * ColorBtnPitch, 100, ColorBtnW, () => { filterColor = c; ApplyFilter(); });
                var tex = CardArtProvider.ColorIcon(c);
                if (tex != null)
                {
                    var r = UIFactory.Raw(b.transform, "Icon", tex, Palette.Light(c));
                    UIFactory.Place(r.rectTransform, 14, 11, 28, 28);
                    var lbl = b.GetComponentInChildren<Text>();
                    UIFactory.Stretch(lbl.rectTransform, 44, 2, 8, 2);
                }
            }
            // 2 段目: 種類＋コスト
            var l2 = UIFactory.Text(root, "LType", "種類", 20, Palette.TextDim, TextAnchor.MiddleLeft);
            UIFactory.Place(l2.rectTransform, 24, 160, 56, 50);
            string[] tl = { "全て", "ユニット", "スペル" };
            for (int i = 0; i < tl.Length; i++) { int v = i - 1; Toggle(typeBtns, tl[i], TypeBtnX + i * TypeBtnPitch, 160, TypeBtnW, () => { filterType = v; ApplyFilter(); }, 20); }
            var l3 = UIFactory.Text(root, "LCost", "コスト", 20, Palette.TextDim, TextAnchor.MiddleLeft);
            UIFactory.Place(l3.rectTransform, 386, 160, 70, 50);
            string[] cc = { "全て", "1", "2", "3", "4", "5", "6+" };
            for (int i = 0; i < cc.Length; i++) { int v = i == 0 ? -1 : i; Toggle(costBtns, cc[i], CostBtnX + i * CostBtnPitch, 160, CostBtnW, () => { filterCost = v; ApplyFilter(); }, 20); }
            // 3 段目（案内文の行）: 検索
            searchBox = UIFactory.InputBox(root, "Search", "カード名・効果で検索（例：攻撃誘引）", 22, 20);
            UIFactory.Place(searchBox.GetComponent<RectTransform>(), 24, 218, 420, 40);
            searchBox.onValueChanged.AddListener(v => { filterText = v ?? ""; ApplyFilter(); });
        }

        void BuildPoolCard(CardDefinition def, int serial)
        {
            var cv = CardView.Create(poolContent, def, serial, 0, CardViewMode.Small, CardW, CardH); // MC-20261215-02: 一覧は小表示
            cv.Clicked = (v, e) =>
            {
                ShowDetail(v.Def.Id);
                if (e.button == PointerEventData.InputButton.Left) TryAdd(v.Def.Id);
                else if (e.button == PointerEventData.InputButton.Right) TryRemove(v.Def.Id);
            };
            cv.HoverEnter = v => ShowDetail(v.Def.Id);
            poolViews[def.Id] = cv;
            // 枚数バッジ（カード下端の中央。1 枚以上のときだけ）
            var badge = UIFactory.Image(cv.Root, "Badge", new Color(0.05f, 0.05f, 0.08f, 0.95f), SpriteFactory.Rounded);
            var brt = badge.rectTransform;
            brt.anchorMin = brt.anchorMax = new Vector2(0.5f, 0); brt.pivot = new Vector2(0.5f, 0);
            brt.sizeDelta = new Vector2(140, 30); brt.anchoredPosition = new Vector2(0, 46);
            UIFactory.AddOutline(badge, Palette.Accent, 1.5f);
            var bt = UIFactory.Text(badge.transform, "T", "", 18, Palette.Accent, TextAnchor.MiddleCenter, FontStyle.Bold);
            UIFactory.Stretch(bt.rectTransform);
            badge.gameObject.SetActive(false);
            poolBadges[def.Id] = badge.gameObject;
            poolBadgeTexts[def.Id] = bt;
        }

        void BuildDetail()
        {
            var panel = UIFactory.Panel(root, "Detail", Palette.Panel);
            UIFactory.Place(panel.rectTransform, 1000, 100, 296, 960);
            var t = UIFactory.Text(panel.transform, "Title", "カードの詳細", 22, Palette.TextDim);
            UIFactory.Place(t.rectTransform, 0, 8, 296, 34);
            detailHolder = UIFactory.Rect(panel.transform, "Holder");
            UIFactory.Place(detailHolder, 13, 46, 270, 378);
            detailHint = UIFactory.Text(panel.transform, "Hint", "カードにマウスを乗せると\nここに詳細を表示します", 22, Palette.TextDim);
            UIFactory.Place(detailHint.rectTransform, 13, 180, 270, 100);
            detailCount = UIFactory.Text(panel.transform, "Count", "", 22, Palette.Text);
            UIFactory.Place(detailCount.rectTransform, 0, 436, 296, 34);
            detailAdd = UIFactory.Button(panel.transform, "Add", "追加", 24, Palette.Button, () => { if (detailId != null) TryAdd(detailId); });
            UIFactory.Place((RectTransform)detailAdd.transform, 13, 478, 270, 64);
            detailRemove = UIFactory.Button(panel.transform, "Remove", "1枚減らす", 24, Palette.PanelLight, () => { if (detailId != null) TryRemove(detailId); });
            UIFactory.Place((RectTransform)detailRemove.transform, 13, 552, 270, 64);
            var kw = UIFactory.Text(panel.transform, "Keywords",
                "疾風：出たターンから攻撃\n攻撃誘引：先にこのユニットを攻撃させる\n吸収：戦闘で与えたダメージぶん回復\n貫通：余ったダメージを相手へ\n軽減1：受けるダメージ−1\n登場時／破壊時：出た時／破壊時の効果\nデッキは40〜60枚、\n同じカードは4枚まで。",
                18, Palette.TextDim, TextAnchor.UpperLeft);
            UIFactory.Place(kw.rectTransform, 16, 636, 270, 310);
            detailAdd.gameObject.SetActive(false); detailRemove.gameObject.SetActive(false);
        }

        void BuildRight()
        {
            var panel = UIFactory.Panel(root, "Right", Palette.Panel);
            UIFactory.Place(panel.rectTransform, 1310, 100, 590, 960);
            var rp = panel.rectTransform;
            countText = UIFactory.Text(rp, "Count", "", 34, Palette.Text, TextAnchor.MiddleLeft, FontStyle.Bold);
            countText.horizontalOverflow = HorizontalWrapMode.Overflow;
            UIFactory.Place(countText.rectTransform, 20, 8, 550, 54);
            countBasePos = countText.rectTransform.anchoredPosition;
            countSub = UIFactory.Text(rp, "CountSub", "", 20, Palette.TextDim, TextAnchor.MiddleLeft);
            UIFactory.Place(countSub.rectTransform, 20, 60, 550, 28);
            stats = DeckStatsPanel.Build(rp, 20, 96, 550);
            issueText = UIFactory.Text(rp, "Issues", "", 20, Palette.Text, TextAnchor.UpperLeft);
            issueText.supportRichText = false;
            issueText.resizeTextForBestFit = true; issueText.resizeTextMinSize = 17; issueText.resizeTextMaxSize = 20;
            issueText.verticalOverflow = VerticalWrapMode.Truncate;
            UIFactory.Place(issueText.rectTransform, 20, 352, 550, 90);
            listContent = UIFactory.ScrollArea(rp, "List", 12, 446, 566, 432, out listScroll);
            var clear = UIFactory.Button(rp, "Clear", "デッキを空にする", 22, Palette.Danger, ConfirmClear);
            UIFactory.Place((RectTransform)clear.transform, 330, 888, 240, 60);
            var hint = UIFactory.Text(rp, "ListHint", "行をクリックすると詳細を表示", 18, Palette.TextDim, TextAnchor.MiddleLeft);
            UIFactory.Place(hint.rectTransform, 20, 888, 300, 60);
        }

        // ================================================================== 状態更新

        void RefreshAll()
        {
            ApplyFilter();
            RefreshToggles();
            RefreshPoolStates(null);
            RefreshRight();
            RefreshDirty();
        }

        void RefreshDirty()
        {
            if (dirtyText == null || nameBox == null) return;
            dirtyText.text = IsDirty ? "● 未保存の変更あり" : "保存済み";
            dirtyText.color = IsDirty ? new Color(1f, 0.75f, 0.35f) : Palette.TextDim;
        }

        int CountOf(string id)
        {
            int n = 0;
            foreach (var c in cards) if (c == id) n++;
            return n;
        }

        /// <summary>プールのバッジと暗転を更新。changed = null なら全体。枚数上限を跨いだら全体。</summary>
        void RefreshPoolStates(string changed)
        {
            bool full = cards.Count >= Rules.DeckSizeMax;
            foreach (var def in pool)
            {
                if (changed != null && def.Id != changed) continue;
                int n = CountOf(def.Id);
                var badge = poolBadges[def.Id];
                badge.SetActive(n > 0);
                poolBadgeTexts[def.Id].text = "デッキ " + n + " / " + Rules.MaxCopies;
                var cv = poolViews[def.Id];
                if (n >= Rules.MaxCopies) cv.SetDim(true, Rules.MaxCopies + "枚まで");
                else if (full) cv.SetDim(true, Rules.DeckSizeMax + "枚");
                else cv.SetDim(false, "");
            }
        }

        void RefreshToggles()
        {
            SetToggleGroup(colorBtns, filterColor.HasValue ? Rules.DisplayIndex(filterColor.Value) + 1 : 0);
            SetToggleGroup(typeBtns, filterType + 1);
            SetToggleGroup(costBtns, filterCost < 0 ? 0 : filterCost);
        }

        static void SetToggleGroup(List<Button> g, int on)
        {
            for (int i = 0; i < g.Count; i++)
            {
                bool sel = i == on;
                ((Image)g[i].targetGraphic).color = sel ? new Color(0.30f, 0.45f, 0.75f) : Palette.PanelLight;
                var o = g[i].GetComponent<Outline>();
                if (o != null) o.effectDistance = sel ? new Vector2(3, -3) : Vector2.zero;
                var t = g[i].GetComponentInChildren<Text>();
                t.color = sel ? Color.white : Palette.TextDim;
                t.fontStyle = sel ? FontStyle.Bold : FontStyle.Normal;
            }
        }

        static string Normalize(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            var cs = s.ToLowerInvariant().ToCharArray();
            for (int i = 0; i < cs.Length; i++) if (cs[i] >= 'ァ' && cs[i] <= 'ヶ') cs[i] = (char)(cs[i] - 0x60); // カタカナ→ひらがな
            return new string(cs);
        }

        /// <summary>
        /// 検索だけで使う別名（カードの文には出ない語。遊び方・詳細パネルの語で探せるように: review_C E-b）。
        /// 吸命（Drain）・手札破壊（Discard）。キーワードは KeywordNames（新用語）で一致し、
        /// 旧キーワード名（守護→攻撃誘引・速攻→疾風・堅牢→軽減1）もここで別名として一致させる（MC-20261216-03 B2）。
        /// </summary>
        public static string SearchAliases(CardDefinition d)
        {
            if (d == null) return "";
            string old = (d.Has(Keyword.Guard) ? "守護 " : "") + (d.Has(Keyword.Haste) ? "速攻 " : "") + (d.Has(Keyword.Sturdy) ? "堅牢 " : "");
            if (d.Effects == null) return old;
            bool drain = false, discard = false;
            foreach (var ef in d.Effects)
            {
                if (ef.Kind == EffectKind.Drain) drain = true;
                else if (ef.Kind == EffectKind.Discard) discard = true;
            }
            return old + (drain ? "吸命 " : "") + (discard ? "手札破壊 " : "");
        }

        /// <summary>検索欄に文字を入れる（AutoTest 用。入力と同じ経路でフィルタを掛け直す）。</summary>
        public void SetSearchText(string s)
        {
            if (searchBox != null) searchBox.text = s ?? "";
            filterText = s ?? "";
            ApplyFilter();
        }

        bool Matches(CardDefinition d)
        {
            // MC-20261215-05: 複合属性カードは副属性のフィルタにも出す（表示のみ。デッキ規則の判定は変えない）
            if (filterColor.HasValue && !Rules.MatchesColorFilter(d, filterColor.Value)) return false;
            if (filterType == 0 && d.Type != CardType.Unit) return false;
            if (filterType == 1 && d.Type == CardType.Unit) return false;
            if (filterCost > 0)
            {
                int c = Mathf.Max(1, d.Cost);
                if (filterCost >= 6 ? c < 6 : c != filterCost) return false;
            }
            string q = Normalize(filterText.Trim());
            if (q.Length > 0)
            {
                string hay = Normalize(d.Name + " " + d.RulesText + " " + Rules.KeywordNames(d.Keywords) + " " + SearchAliases(d));
                if (hay.IndexOf(q, StringComparison.Ordinal) < 0) return false;
            }
            return true;
        }

        void ApplyFilter()
        {
            RefreshToggles();
            int k = 0;
            foreach (var def in pool)
            {
                var cv = poolViews[def.Id];
                bool on = Matches(def);
                cv.gameObject.SetActive(on);
                if (!on) continue;
                int col = k % Cols, row = k / Cols;
                UIFactory.Place(cv.Root, Pad + col * (CardW + Gap), Pad + row * (CardH + Gap), CardW, CardH);
                k++;
            }
            VisiblePoolCount = k;
            int rows = (k + Cols - 1) / Cols;
            poolContent.sizeDelta = new Vector2(0, Pad * 2 + rows * (CardH + Gap));
            emptyFilter.gameObject.SetActive(k == 0);
            clearFilterBtn.gameObject.SetActive(k == 0);
            if (k == 0) poolContent.sizeDelta = new Vector2(0, 300);
            poolScroll.verticalNormalizedPosition = 1f;
        }

        void ClearFilters()
        {
            filterColor = null; filterType = -1; filterCost = -1; filterText = "";
            searchBox.text = "";
            ApplyFilter();
        }

        void RefreshRight()
        {
            var chk = DeckRules.Check(cards);
            int n = chk.Count;
            string state = n < Rules.DeckSizeMin ? $"あと {Rules.DeckSizeMin - n} 枚"
                : n > Rules.DeckSizeMax ? $"{n - Rules.DeckSizeMax} 枚多い"
                : chk.IsValid ? "完成・対戦可" : "対戦不可";
            countText.text = DeckStatsPanel.CountLabel(n) + "　" + state;
            countText.color = chk.IsValid ? Palette.Highlight : Palette.Text;
            countSub.text = "ユニット " + chk.Units + "　スペル " + chk.Spells + "　・　" + DeckStatsPanel.ColorLabel(cards);
            stats.Refresh(chk);
            string issues = DeckStatsPanel.IssueText(chk);
            issueText.text = issues.Length > 0 ? issues : "エラー・注意はありません。";
            RebuildList();
            if (detailId != null) RefreshDetailCount();
        }

        void RebuildList()
        {
            float keep = listScroll.verticalNormalizedPosition;
            UIFactory.Clear(listContent);
            var counts = new Dictionary<string, int>();
            var order = new List<string>();
            foreach (var c in cards) { int v; if (!counts.TryGetValue(c, out v)) order.Add(c); counts[c] = v + 1; }
            order.Sort((a, b) =>
            {
                var da = CardDatabase.Get(a); var db = CardDatabase.Get(b);
                int c = da.Cost.CompareTo(db.Cost); if (c != 0) return c;
                return DeckRules.CanonicalOrder(a, b);
            });
            float y = 4;
            foreach (var id in order) { BuildListRow(id, counts[id], y); y += 52; }
            if (order.Count == 0)
            {
                var t = UIFactory.Text(listContent, "Empty", "デッキは空です。\n左のカードをクリックして追加します。", 22, Palette.TextDim);
                UIFactory.Place(t.rectTransform, 0, 20, 552, 100);
                y = 140;
            }
            listContent.sizeDelta = new Vector2(0, y + 4);
            listScroll.verticalNormalizedPosition = keep;
        }

        void BuildListRow(string id, int n, float y)
        {
            var def = CardDatabase.Get(id);
            var row = UIFactory.Image(listContent, "Row_" + id, new Color(0.15f, 0.16f, 0.23f), SpriteFactory.Rounded, true);
            UIFactory.Place(row.rectTransform, 4, y, 544, 48);
            var rb = row.gameObject.AddComponent<Button>();
            rb.targetGraphic = row; rb.navigation = new Navigation { mode = Navigation.Mode.None };
            rb.onClick.AddListener(() => ShowDetail(id));
            var cost = UIFactory.Image(row.transform, "Cost", Palette.CostColor, SpriteFactory.Circle);
            UIFactory.Place(cost.rectTransform, 6, 6, 36, 36);
            var ct = UIFactory.Text(cost.transform, "T", def.Cost.ToString(CultureInfo.InvariantCulture), 22, Color.white, TextAnchor.MiddleCenter, FontStyle.Bold);
            UIFactory.Stretch(ct.rectTransform);
            var band = UIFactory.Image(row.transform, "Band", Palette.Of(def.Color));
            UIFactory.Place(band.rectTransform, 48, 6, 8, 36);
            var cn = UIFactory.Text(row.transform, "Color", Rules.ColorName(def.Color), 20, Palette.Light(def.Color));
            UIFactory.Place(cn.rectTransform, 58, 0, 34, 48);
            var nm = UIFactory.Text(row.transform, "Name", def.Name, 22, Palette.Text, TextAnchor.MiddleLeft);
            UIFactory.Place(nm.rectTransform, 96, 0, 290, 48);
            nm.resizeTextForBestFit = true; nm.resizeTextMinSize = 16; nm.resizeTextMaxSize = 22;
            var cnt = UIFactory.Text(row.transform, "N", "×" + n, 24, n >= Rules.MaxCopies ? Palette.Accent : Palette.Text, TextAnchor.MiddleCenter, FontStyle.Bold);
            UIFactory.Place(cnt.rectTransform, 384, 0, 56, 48);
            var minus = UIFactory.Button(row.transform, "Minus", "−", 28, Palette.PanelLight, () => TryRemove(id));
            UIFactory.Place((RectTransform)minus.transform, 444, 2, 44, 44);
            var plus = UIFactory.Button(row.transform, "Plus", "＋", 28, Palette.Button, () => TryAdd(id));
            UIFactory.Place((RectTransform)plus.transform, 494, 2, 44, 44);
            if (id == detailId) { row.color = new Color(0.22f, 0.25f, 0.38f); }
        }

        void ShowDetail(string id)
        {
            if (id == null) return;
            if (detailId == id && detailHolder.childCount > 0) { RefreshDetailCount(); return; }
            detailId = id;
            UIFactory.Clear(detailHolder);
            var def = CardDatabase.Get(id);
            var cv = CardView.Create(detailHolder, def, 9000, 0, CardViewMode.Detail, 270, 378);
            UIFactory.Stretch(cv.Root);
            cv.GetComponent<Image>().raycastTarget = false;
            detailHint.gameObject.SetActive(false);
            detailAdd.gameObject.SetActive(true); detailRemove.gameObject.SetActive(true);
            RefreshDetailCount();
        }

        /// <summary>指定したカードの詳細を出し、用語説明を表示する（AutoTest 用）。出せなければ null。</summary>
        public CardView TestDetailWithTooltip(string id)
        {
            ShowDetail(id);
            var cv = detailHolder.GetComponentInChildren<CardView>();
            return cv != null && cv.TestShowTooltip() ? cv : null;
        }

        void RefreshDetailCount()
        {
            int n = CountOf(detailId);
            detailCount.text = "デッキ内 " + n + " / " + Rules.MaxCopies + " 枚";
            UIFactory.SetInteractable(detailAdd, DeckRules.CanAdd(cards, detailId) == AddBlock.None);
            UIFactory.SetInteractable(detailRemove, n > 0);
        }

        // ================================================================== 操作

        public bool TryAdd(string id)
        {
            var block = DeckRules.CanAdd(cards, id);
            if (block != AddBlock.None)
            {
                toast.Show(DeckRules.AddBlockText(block));
                SfxPlayer.Play(Sfx.Error);
                CoroutineHost.Start(Tweener.Shake(countText.rectTransform, 6, 0.25f, countBasePos));
                return false;
            }
            bool wasFull = cards.Count >= Rules.DeckSizeMax;
            cards.Add(id);
            cards.Sort(DeckRules.CanonicalOrder);
            SfxPlayer.Play(Sfx.Charge);
            bool nowFull = cards.Count >= Rules.DeckSizeMax;
            RefreshPoolStates(wasFull != nowFull ? null : id);
            RefreshRight();
            RefreshDirty();
            return true;
        }

        public bool TryRemove(string id)
        {
            int idx = cards.IndexOf(id);
            if (idx < 0) return false;
            bool wasFull = cards.Count >= Rules.DeckSizeMax;
            cards.RemoveAt(idx);
            SfxPlayer.Play(Sfx.Click);
            bool nowFull = cards.Count >= Rules.DeckSizeMax;
            RefreshPoolStates(wasFull != nowFull ? null : id);
            RefreshRight();
            RefreshDirty();
            return true;
        }

        void ConfirmClear()
        {
            if (cards.Count == 0) return;
            modals.Confirm("デッキを空にしますか？", "デッキのカード " + cards.Count + " 枚をすべて外します。\n（保存するまでは一覧のデッキは変わりません）",
                new ModalStack.Choice("キャンセル", Palette.PanelLight, null, true),
                new ModalStack.Choice("空にする", Palette.Danger, () => { cards.Clear(); RefreshPoolStates(null); RefreshRight(); RefreshDirty(); }));
        }

        /// <summary>保存。失敗したらダイアログを出して false（編集内容と未保存の印は残る）。</summary>
        public bool TrySave()
        {
            string name = UserDeckCodec.SanitizeName(nameBox.text);
            if (name.Length == 0)
            {
                var others = new List<string>();
                foreach (var d in DeckStore.Decks) if (d.Id != deck.Id) others.Add(d.Name);
                name = UserDeckCodec.DefaultName(others);
            }
            nameBox.text = name;
            if (DeckStore.ReadOnly)
            {
                modals.Notice("保存できません", "このデッキファイルは閲覧のみです（新しいバージョンのファイル、または読み込めなかったファイル）。");
                return false;
            }
            if (DeckStore.Find(deck.Id) == null && !DeckStore.CanCreate)
            {
                modals.Notice("保存できません", "マイデッキは " + Rules.MaxUserDecks + " 個までです。不要なデッキを削除してから保存してください。");
                return false;
            }
            var toSave = deck.Clone();
            toSave.Name = name;
            toSave.Cards = new List<string>(cards);
            try
            {
                DeckStore.Upsert(toSave);
            }
            catch (Exception e)
            {
                Debug.LogWarning("[EnergyCharge] デッキの保存に失敗: " + e.Message);
                modals.Notice("保存できませんでした", DeckStore.Describe(e) + "\n保存先：" + DeckStore.FilePath + "\n編集内容はこの画面に残っています。");
                SfxPlayer.Play(Sfx.Error);
                return false;
            }
            deck = toSave;
            isNew = false;
            savedName = name;
            savedKey = CurrentKey();
            ScreenRouter.SelectedUserDeckId = deck.Id;
            RefreshDirty();
            return true;
        }

        /// <summary>画面から出る唯一の関門。未保存なら確認を出す。</summary>
        public void RequestLeave(Action proceed)
        {
            if (!IsDirty) { proceed(); return; }
            modals.Confirm("保存していない変更があります", "戻る前に保存しますか？",
                new ModalStack.Choice("保存して戻る", Palette.Button, () => { if (TrySave()) proceed(); }),
                new ModalStack.Choice("破棄して戻る", Palette.Danger, proceed),
                new ModalStack.Choice("キャンセル", Palette.PanelLight, null, true));
        }

        void GoList()
        {
            ScreenRouter.ShowDeckList(isNew ? ScreenRouter.SelectedUserDeckId : deck.Id);
        }
    }
}
