using System;
using System.Collections.Generic;
using System.Globalization;
using MiraesChronicle.Core;
using UnityEngine;
using UnityEngine.UI;

namespace MiraesChronicle.View
{
    /// <summary>属性内訳とコストカーブ（文字と数字つき。色だけに頼らない）。一覧と編集画面で共用。</summary>
    public sealed class DeckStatsPanel
    {
        public static string CountLabel(int count) => $"{count} / {Rules.DeckSizeMin}〜{Rules.DeckSizeMax} 枚";

        // 属性チップは Rules.ColorOrder の順に Rules.ColorCount 個（v0.8 で 7 個）
        readonly Text[] chips = new Text[Rules.ColorCount];
        readonly Image[] chipBg = new Image[Rules.ColorCount];
        readonly CardColor[] chipColors = new CardColor[Rules.ColorCount];
        readonly Image[] bars = new Image[7];
        readonly Text[] barNums = new Text[7];
        Text summary;
        float barMaxH;

        public static readonly string[] CostLabels = { "1", "2", "3", "4", "5", "6", "7+" };

        /// <summary>属性チップの属性（表示の順。AutoTest 用）。</summary>
        public IList<CardColor> ChipColors { get { return chipColors; } }
        /// <summary>属性チップの文字（表示の順。AutoTest 用）。</summary>
        public string ChipText(int i) { return chips[i].text; }
        public int ChipCount { get { return chips.Length; } }

        public static DeckStatsPanel Build(RectTransform parent, float x, float y, float w)
        {
            var p = new DeckStatsPanel();
            // 属性チップ（ColorOrder の順。「炎 12」のように文字で。狭いとき（編集画面）は 20pt: review_C E-3）
            int n = Rules.ColorOrder.Count;
            float cw = (w - (n - 1) * 8) / n;
            int fs = cw < 90 ? 20 : 22;
            for (int i = 0; i < n; i++)
            {
                var col = Rules.ColorOrder[i];
                p.chipColors[i] = col;
                var bg = UIFactory.Image(parent, "Chip_" + col, Palette.Dark(col), SpriteFactory.Rounded);
                UIFactory.Place(bg.rectTransform, x + i * (cw + 8), y, cw, 40);
                UIFactory.AddOutline(bg, Palette.Of(col), 1.5f);
                p.chipBg[i] = bg;
                p.chips[i] = UIFactory.Text(bg.transform, "T", "", fs, Palette.Text);
                p.chips[i].horizontalOverflow = HorizontalWrapMode.Overflow;
                UIFactory.Stretch(p.chips[i].rectTransform);
            }
            // コストカーブ
            float top = y + 56, bh = 120;
            p.barMaxH = bh - 4;
            var lbl = UIFactory.Text(parent, "CurveLabel", "コスト", 18, Palette.TextDim, TextAnchor.MiddleLeft);
            UIFactory.Place(lbl.rectTransform, x, top + bh + 6, 70, 26);
            float bx = x + 70, bw = (w - 70) / 7f;
            var axis = UIFactory.Image(parent, "Axis", new Color(1, 1, 1, 0.25f));
            UIFactory.Place(axis.rectTransform, bx, top + bh, w - 70, 2);
            for (int i = 0; i < 7; i++)
            {
                var bar = UIFactory.Image(parent, "Bar" + i, Palette.CostColor);
                var rt = bar.rectTransform;
                rt.anchorMin = rt.anchorMax = new Vector2(0, 1); rt.pivot = new Vector2(0, 0);
                rt.anchoredPosition = new Vector2(bx + i * bw + bw * 0.2f, -(top + bh));
                rt.sizeDelta = new Vector2(bw * 0.6f, 0);
                p.bars[i] = bar;
                p.barNums[i] = UIFactory.Text(parent, "Num" + i, "0", 20, Palette.Text);
                UIFactory.Place(p.barNums[i].rectTransform, bx + i * bw, top - 4, bw, 26);
                var cl = UIFactory.Text(parent, "Cost" + i, CostLabels[i], 20, Palette.TextDim);
                UIFactory.Place(cl.rectTransform, bx + i * bw, top + bh + 6, bw, 26);
            }
            p.summary = UIFactory.Text(parent, "Summary", "", 22, Palette.Text, TextAnchor.MiddleLeft);
            UIFactory.Place(p.summary.rectTransform, x, top + bh + 38, w, 32);
            return p;
        }

        public void Refresh(DeckCheck c)
        {
            for (int i = 0; i < chips.Length; i++)
            {
                var col = chipColors[i];
                int n = c.ColorCount(col);
                chips[i].text = Rules.ColorName(col) + (chips[i].fontSize <= 20 ? "" : " ") + n;
                var k = chipBg[i].color; chipBg[i].color = new Color(k.r, k.g, k.b, n > 0 ? 1f : 0.35f);
                chips[i].color = n > 0 ? Palette.Text : Palette.TextDim;
            }
            int max = 1;
            foreach (var v in c.CostCurve) max = Mathf.Max(max, v);
            max = Mathf.Max(max, 8);
            for (int i = 0; i < 7; i++)
            {
                int v = c.CostCurve[i];
                var rt = bars[i].rectTransform;
                rt.sizeDelta = new Vector2(rt.sizeDelta.x, barMaxH * 0.78f * v / max); // 一番上の数字が属性チップに重ならないよう余白を残す
                barNums[i].text = v.ToString(CultureInfo.InvariantCulture);
                rt.anchoredPosition = new Vector2(rt.anchoredPosition.x, rt.anchoredPosition.y);
            }
            summary.text = "ユニット " + c.Units + "　スペル " + c.Spells + "　平均コスト " + c.AvgCost.ToString("0.0", CultureInfo.InvariantCulture);
            // 棒の上の数字を棒の高さに合わせて移動
            for (int i = 0; i < 7; i++)
            {
                var nrt = barNums[i].rectTransform;
                var brt = bars[i].rectTransform;
                nrt.anchoredPosition = new Vector2(nrt.anchoredPosition.x, brt.anchoredPosition.y + brt.sizeDelta.y + 28);
            }
        }

        /// <summary>「炎 × 森」「炎（単色）」「炎 × 森 ＋1」「属性なし」（単色の表記は DeckDefinition.ColorLabel とそろえる）。</summary>
        public static string ColorLabel(IList<string> cards)
        {
            var top = DeckRules.TopColors(cards);
            if (top.Count == 0) return "属性なし";
            if (top.Count == 1) return Rules.ColorName(top[0]) + "（単色）";
            string s = Rules.ColorName(top[0]);
            if (top.Count >= 2) s += " × " + Rules.ColorName(top[1]);
            if (top.Count >= 3) s += " ＋" + (top.Count - 2);
            return s;
        }

        public static string IssueText(DeckCheck c, int maxWarnings = 3)
        {
            var sb = new System.Text.StringBuilder();
            int w = 0;
            foreach (var i in c.Issues)
            {
                if (!i.IsError) { if (w >= maxWarnings) continue; w++; }
                if (sb.Length > 0) sb.Append('\n');
                sb.Append(i.Text);
            }
            return sb.ToString();
        }
    }

    /// <summary>マイデッキ一覧（v0.6 §9.3）。</summary>
    public sealed class DeckListScreen : MonoBehaviour
    {
        RectTransform root;
        ModalStack modals;
        RectTransform listContent;
        ScrollRect listScroll;
        Text emptyText, pathText, headName, headStatus, issueText, noticeText, countText, createReason;
        DeckStatsPanel stats;
        Button battleBtn, editBtn, copyBtn, deleteBtn, newBtn, presetBtn;
        Text battleReason;
        readonly List<Image> rowImages = new List<Image>();
        readonly List<string> rowIds = new List<string>();
        RectTransform summaryPanel;
        string selectedId;

        // AutoTest 用の公開プロパティ
        public int DeckCount { get { return DeckStore.Decks != null ? DeckStore.Decks.Count : 0; } }
        public string SelectedId { get { return selectedId; } }
        public bool BattleEnabled { get { return battleBtn != null && battleBtn.interactable; } }
        public bool EmptyShown { get { return emptyText != null && emptyText.gameObject.activeSelf; } }
        public int ModalCount { get { return modals != null ? modals.Count : 0; } }
        public ModalStack Modals { get { return modals; } }
        public DeckStatsPanel Stats { get { return stats; } }
        /// <summary>「プリセットから作成」のダイアログのボタン数（最後に開いたもの。AutoTest 用）。</summary>
        public int PresetPickButtons { get; private set; }
        /// <summary>「プリセットから作成」のボタンの右下の y（ダイアログの内側の座標。高さに収まること）。</summary>
        public float PresetPickBottom { get; private set; }
        public const float PresetPickHeight = 800;

        public static DeckListScreen Create(RectTransform stage, string selectId)
        {
            var root = UIFactory.Rect(stage, "DeckListScreen");
            UIFactory.Stretch(root);
            var s = root.gameObject.AddComponent<DeckListScreen>();
            s.root = root;
            s.selectedId = selectId;
            DeckStore.EnsureInit();
            s.Build();
            s.modals = ModalStack.Attach(root, () => ScreenRouter.ShowTitle());
            s.Rebuild();
            s.ShowLoadMessages();
            return s;
        }

        void Build()
        {
            var bg = UIFactory.Image(root, "Bg", new Color(0.09f, 0.09f, 0.14f), SpriteFactory.Gradient, true);
            UIFactory.Stretch(bg.rectTransform);
            var title = UIFactory.Text(root, "Title", "マイデッキ", 52, Palette.Accent, TextAnchor.MiddleLeft, FontStyle.Bold);
            UIFactory.Place(title.rectTransform, 40, 20, 500, 80);
            UIFactory.AddOutline(title, new Color(0.3f, 0.1f, 0f), 2f);
            countText = UIFactory.Text(root, "Count", "", 22, Palette.TextDim, TextAnchor.MiddleLeft);
            UIFactory.Place(countText.rectTransform, 330, 40, 300, 50);

            newBtn = UIFactory.Button(root, "New", "新規作成（空から）", 26, Palette.Button, NewDeck);
            UIFactory.Place((RectTransform)newBtn.transform, 760, 24, 340, 72);
            presetBtn = UIFactory.Button(root, "FromPreset", "プリセットから作成", 26, Palette.Button, PickPreset);
            UIFactory.Place((RectTransform)presetBtn.transform, 1120, 24, 340, 72);
            createReason = UIFactory.Text(root, "CreateReason", "", 18, new Color(1f, 0.6f, 0.45f), TextAnchor.MiddleCenter);
            UIFactory.Place(createReason.rectTransform, 760, 96, 700, 24);
            var back = UIFactory.Button(root, "Back", "タイトルへ戻る", 24, Palette.PanelLight, () => ScreenRouter.ShowTitle());
            UIFactory.Place((RectTransform)back.transform, 1620, 24, 260, 72);

            // 左: 一覧
            listContent = UIFactory.ScrollArea(root, "List", 40, 120, 900, 840, out listScroll);
            emptyText = UIFactory.Text(root, "Empty", "まだマイデッキがありません。\n\n上の「新規作成（空から）」か\n「プリセットから作成」でデッキを作りましょう。", 28, Palette.TextDim);
            UIFactory.Place(emptyText.rectTransform, 40, 300, 900, 300);

            // 右: 概要
            var panel = UIFactory.Panel(root, "Summary", Palette.Panel);
            UIFactory.Place(panel.rectTransform, 980, 120, 900, 840);
            summaryPanel = panel.rectTransform;
            headName = UIFactory.Text(summaryPanel, "Name", "", 38, Palette.Text, TextAnchor.MiddleLeft, FontStyle.Bold);
            headName.supportRichText = false;
            UIFactory.Place(headName.rectTransform, 30, 18, 840, 56);
            headStatus = UIFactory.Text(summaryPanel, "Status", "", 26, Palette.Accent, TextAnchor.MiddleLeft);
            UIFactory.Place(headStatus.rectTransform, 30, 74, 840, 40);
            stats = DeckStatsPanel.Build(summaryPanel, 30, 126, 840);
            issueText = UIFactory.Text(summaryPanel, "Issues", "", 22, Palette.Text, TextAnchor.UpperLeft);
            issueText.supportRichText = false;
            issueText.resizeTextForBestFit = true; issueText.resizeTextMinSize = 18; issueText.resizeTextMaxSize = 22;
            issueText.verticalOverflow = VerticalWrapMode.Truncate;
            UIFactory.Place(issueText.rectTransform, 30, 382, 840, 200);

            battleBtn = UIFactory.Button(summaryPanel, "Battle", "このデッキで対戦（相手を選ぶ）", 32, new Color(0.20f, 0.55f, 0.32f), BattleSelected);
            UIFactory.Place((RectTransform)battleBtn.transform, 30, 600, 840, 84);
            UIFactory.ApplyButtonArt(battleBtn); // MC-20261215-10: ボタン素材（無ければ現行の色）
            battleReason = UIFactory.Text(summaryPanel, "BattleReason", "", 20, Palette.TextDim);
            UIFactory.Place(battleReason.rectTransform, 30, 690, 840, 30);
            editBtn = UIFactory.Button(summaryPanel, "Edit", "編集", 26, Palette.Button, EditSelected);
            UIFactory.Place((RectTransform)editBtn.transform, 30, 744, 270, 72);
            copyBtn = UIFactory.Button(summaryPanel, "Copy", "複製", 26, Palette.PanelLight, CopySelected);
            UIFactory.Place((RectTransform)copyBtn.transform, 315, 744, 270, 72);
            deleteBtn = UIFactory.Button(summaryPanel, "Delete", "削除", 26, Palette.Danger, DeleteSelected);
            UIFactory.Place((RectTransform)deleteBtn.transform, 600, 744, 270, 72);

            noticeText = UIFactory.Text(root, "Notice", "", 20, Palette.Accent, TextAnchor.MiddleLeft);
            noticeText.supportRichText = false;
            UIFactory.Place(noticeText.rectTransform, 40, 966, 1840, 56);
            pathText = UIFactory.Text(root, "Path", "", 18, Palette.TextDim, TextAnchor.MiddleLeft);
            pathText.supportRichText = false;
            UIFactory.Place(pathText.rectTransform, 40, 1030, 1840, 36);
        }

        public void Rebuild()
        {
            UIFactory.Clear(listContent);
            rowImages.Clear(); rowIds.Clear();
            var decks = DeckStore.Decks;
            if (selectedId != null && DeckStore.Find(selectedId) == null) selectedId = null;
            if (selectedId == null && decks.Count > 0) selectedId = decks[0].Id;
            float y = 8;
            foreach (var d in decks)
            {
                BuildRow(d, y);
                y += 104;
            }
            listContent.sizeDelta = new Vector2(0, y + 8);
            emptyText.gameObject.SetActive(decks.Count == 0);
            countText.text = decks.Count + " / " + Rules.MaxUserDecks + " 個";
            pathText.text = "保存先：" + DeckStore.FilePath + (DeckStore.UsingFallback ? "（元の場所に書き込めないため代わりの場所）" : "");
            bool canCreate = DeckStore.CanCreate;
            UIFactory.SetInteractable(newBtn, canCreate);
            UIFactory.SetInteractable(presetBtn, canCreate);
            createReason.text = canCreate ? "" : DeckStore.ReadOnly ? "このファイルは閲覧のみのため、作成・編集・複製・削除はできません"
                : "マイデッキは " + Rules.MaxUserDecks + " 個までです。不要なデッキを削除すると作成できます";
            RefreshSummary();
        }

        void BuildRow(UserDeck d, float y)
        {
            var chk = DeckRules.Check(d.Cards);
            var img = UIFactory.Image(listContent, "Row", new Color(0.14f, 0.15f, 0.22f), SpriteFactory.Rounded, true);
            UIFactory.Place(img.rectTransform, 8, y, 868, 96);
            UIFactory.AddOutline(img, Palette.Accent, 0f);
            var btn = img.gameObject.AddComponent<Button>();
            btn.targetGraphic = img;
            btn.navigation = new Navigation { mode = Navigation.Mode.None };
            string id = d.Id;
            btn.onClick.AddListener(() => { SfxPlayer.Play(Sfx.Click); Select(id); });
            var top = DeckRules.TopColors(d.Cards);
            var band = UIFactory.Image(img.transform, "Band", top.Count > 0 ? Palette.Of(top[0]) : Palette.Of(CardColor.Neutral), SpriteFactory.Rounded);
            UIFactory.Place(band.rectTransform, 8, 8, 10, 80);
            // 帯の色だけに頼らないよう、主な属性のアイコンも付ける（C-1。文字は下の行の ColorLabel）
            var bandIcon = CardArtProvider.ColorIcon(top.Count > 0 ? top[0] : CardColor.Neutral);
            if (bandIcon != null)
            {
                var bi = UIFactory.Raw(img.transform, "BandIcon", bandIcon, Palette.Light(top.Count > 0 ? top[0] : CardColor.Neutral));
                UIFactory.Place(bi.rectTransform, 600, 14, 34, 34);
            }
            var name = UIFactory.Text(img.transform, "Name", d.Name, 30, Palette.Text, TextAnchor.MiddleLeft, FontStyle.Bold);
            name.supportRichText = false;
            UIFactory.Place(name.rectTransform, 30, 6, 560, 46);
            var badge = UIFactory.Text(img.transform, "Badge", chk.IsValid ? "対戦可" : "未完成", 22, chk.IsValid ? Palette.Highlight : new Color(1f, 0.6f, 0.45f), TextAnchor.MiddleRight, FontStyle.Bold);
            UIFactory.Place(badge.rectTransform, 640, 6, 210, 46);
            int warns = 0; foreach (var i in chk.Issues) if (!i.IsError) warns++;
            string info = DeckStatsPanel.CountLabel(chk.Count) + "　・　" + DeckStatsPanel.ColorLabel(d.Cards) + (warns > 0 ? "　・　注意 " + warns : "") +
                "　・　更新 " + FormatTime(d.UpdatedMs);
            var sub = UIFactory.Text(img.transform, "Info", info, 20, Palette.TextDim, TextAnchor.MiddleLeft);
            sub.supportRichText = false;
            UIFactory.Place(sub.rectTransform, 30, 52, 830, 36);
            rowImages.Add(img); rowIds.Add(d.Id);
        }

        static string FormatTime(long ms)
        {
            if (ms <= 0) return "-";
            try { return DateTimeOffset.FromUnixTimeMilliseconds(ms).ToLocalTime().ToString("yyyy/MM/dd HH:mm", CultureInfo.InvariantCulture); }
            catch (Exception) { return "-"; }
        }

        public void Select(string id)
        {
            selectedId = id;
            ScreenRouter.SelectedUserDeckId = id;
            RefreshSummary();
        }

        void RefreshSummary()
        {
            for (int i = 0; i < rowImages.Count; i++)
            {
                bool on = rowIds[i] == selectedId;
                rowImages[i].color = on ? new Color(0.22f, 0.25f, 0.38f) : new Color(0.14f, 0.15f, 0.22f);
                var o = rowImages[i].GetComponent<Outline>();
                if (o != null) o.effectDistance = on ? new Vector2(3, -3) : Vector2.zero;
            }
            var d = DeckStore.Find(selectedId);
            summaryPanel.gameObject.SetActive(d != null);
            if (d == null) return;
            ScreenRouter.SelectedUserDeckId = d.Id;
            var chk = DeckRules.Check(d.Cards);
            headName.text = d.Name;
            headStatus.text = DeckStatsPanel.CountLabel(chk.Count) + "　" + (chk.IsValid ? "対戦可" : "未完成") + "　・　" + DeckStatsPanel.ColorLabel(d.Cards);
            headStatus.color = chk.IsValid ? Palette.Highlight : new Color(1f, 0.6f, 0.45f);
            stats.Refresh(chk);
            string issues = DeckStatsPanel.IssueText(chk);
            if (chk.IsValid && issues.Length > 0) issues += "\n（注意があっても対戦できます）";
            issueText.text = issues.Length > 0 ? issues : "問題はありません。";
            bool ro = DeckStore.ReadOnly;
            UIFactory.SetInteractable(battleBtn, chk.IsValid);
            battleReason.text = chk.IsValid ? "" : "対戦できません：" + BattleSetupScreen.ShortReason(chk);
            UIFactory.SetInteractable(editBtn, !ro);
            UIFactory.SetInteractable(copyBtn, !ro && DeckStore.CanCreate);
            UIFactory.SetInteractable(deleteBtn, !ro);
        }

        void ShowLoadMessages()
        {
            var notes = new List<string>(DeckStore.Notices);
            noticeText.text = notes.Count > 0 ? "お知らせ：" + string.Join("　", notes.ToArray()) : "";
            DeckStore.ClearNotices(); // 1 回表示したら消す
            if (DeckStore.BakRestoreAvailable && !DeckStore.ReadOnly)
            {
                modals.Confirm("バックアップから復元しますか？", "デッキファイルが見つからないか読み込めませんでした。\n1つ前の保存（decks.bak）から復元できます。",
                    new ModalStack.Choice("復元する", Palette.Button, () =>
                    {
                        try { DeckStore.RestoreFromBak(); Rebuild(); noticeText.text = "お知らせ：バックアップから復元しました。"; }
                        catch (Exception e) { ShowNotice("復元できませんでした", DeckStore.Describe(e)); }
                    }),
                    new ModalStack.Choice("あとで", Palette.PanelLight, null, true));
            }
        }

        public void ShowNotice(string title, string body) { modals.Notice(title, body); }

        // ------------------------------------------------------------ 操作

        void NewDeck()
        {
            if (!DeckStore.CanCreate) return;
            var d = new UserDeck { Id = DeckStore.NewId(), Name = UserDeckCodec.DefaultName(DeckStore.Names()), Cards = new List<string>(), UpdatedMs = 0 };
            ScreenRouter.ShowDeckEdit(d, true);
        }

        void PickPreset() { OpenPresetPicker(); }

        /// <summary>「プリセットから作成」（2 列。プリセットの数は DeckDefinitions.All から: review_C S-6）。</summary>
        public void OpenPresetPicker()
        {
            if (!DeckStore.CanCreate) return;
            RectTransform p;
            const float dw = 1100, dh = PresetPickHeight;
            ModalStack.Dialog dlg = modals.Push("PresetPick", dw, dh, out p);
            var t = UIFactory.Text(p, "Title", "どのプリセットから作りますか？", 34, Palette.Accent, TextAnchor.MiddleCenter, FontStyle.Bold);
            UIFactory.Place(t.rectTransform, 0, 20, dw, 60);
            var all = DeckDefinitions.All;
            int rows = Mathf.Max(1, (all.Count + 1) / 2);
            float top = 96, areaH = 600, pitch = Mathf.Min(86f, areaH / rows), bh = pitch - 10, bw = 500, x0 = 40, gapX = 20;
            PresetPickButtons = 0; PresetPickBottom = 0;
            for (int i = 0; i < all.Count; i++)
            {
                var def = all[i];
                int col = i / rows, row = i % rows;   // 列ごとに上から（並びの順を縦に読む）
                var b = UIFactory.Button(p, "P" + i, def.Name + "　" + def.ColorLabel, 24, Palette.Dark(def.ColorA), () =>
                {
                    dlg.Close();
                    var d = new UserDeck { Id = DeckStore.NewId(), Name = UserDeckCodec.CopyName(def.Name, DeckStore.Names()), Cards = new List<string>(def.Cards), UpdatedMs = 0 };
                    ScreenRouter.ShowDeckEdit(d, true);
                });
                float bx = x0 + col * (bw + gapX), by = top + row * pitch;
                UIFactory.Place((RectTransform)b.transform, bx, by, bw, bh);
                UIFactory.AddOutline(b.targetGraphic, Palette.Of(def.ColorA), 2f);
                // 属性アイコン（色だけに頼らない）
                var lbl = b.GetComponentInChildren<Text>();
                UIFactory.Stretch(lbl.rectTransform, 64, 2, 8, 2);
                var tex = CardArtProvider.ColorIcon(def.ColorA);
                if (tex != null) { var r = UIFactory.Raw(b.transform, "Icon", tex, Palette.Light(def.ColorA)); UIFactory.Place(r.rectTransform, 12, (bh - 44) / 2, 44, 44); }
                PresetPickButtons++;
                PresetPickBottom = Mathf.Max(PresetPickBottom, by + bh);
            }
            var c = UIFactory.Button(p, "Cancel", "キャンセル", 24, Palette.PanelLight, () => dlg.Close());
            UIFactory.Place((RectTransform)c.transform, (dw - 240) / 2, dh - 88, 240, 64);
        }

        void BattleSelected()
        {
            var d = DeckStore.Find(selectedId);
            if (d == null) return;
            ScreenRouter.SelectedUserDeckId = d.Id;
            ScreenRouter.ShowBattleSetup(ScreenRouter.UserKey(d.Id), ReturnTo.DeckList);
        }

        void EditSelected()
        {
            var d = DeckStore.Find(selectedId);
            if (d == null || DeckStore.ReadOnly) return;
            ScreenRouter.ShowDeckEdit(d.Clone(), false);
        }

        void CopySelected()
        {
            var d = DeckStore.Find(selectedId);
            if (d == null || !DeckStore.CanCreate) return;
            var c = d.Clone();
            c.Id = DeckStore.NewId();
            c.Name = UserDeckCodec.CopyName(d.Name, DeckStore.Names());
            try { DeckStore.Upsert(c); selectedId = c.Id; Rebuild(); }
            catch (Exception e) { ShowNotice("複製できませんでした", DeckStore.Describe(e) + "\n保存先：" + DeckStore.FilePath); }
        }

        void DeleteSelected()
        {
            var d = DeckStore.Find(selectedId);
            if (d == null) return;
            string id = d.Id;
            modals.Confirm("デッキを削除しますか？", "「" + d.Name + "」を削除します。\nこの操作は元に戻せません（1つ前の保存は decks.bak に残ります）。",
                new ModalStack.Choice("キャンセル", Palette.PanelLight, null, true),
                new ModalStack.Choice("削除する", Palette.Danger, () =>
                {
                    try { DeckStore.Delete(id); selectedId = null; Rebuild(); }
                    catch (Exception e) { ShowNotice("削除できませんでした", DeckStore.Describe(e) + "\n保存先：" + DeckStore.FilePath); }
                }));
        }
    }
}
