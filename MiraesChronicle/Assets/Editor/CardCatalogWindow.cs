using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using MiraesChronicle.Core;
using MiraesChronicle.Sim;
using UnityEditor;
using UnityEditor.IMGUI.Controls;
using UnityEngine;

namespace EnergyCharge.EditorTools
{
    /// <summary>
    /// T1: カードカタログ（PROPOSAL_v0.7b §9.3）。全カードを表で表示し、属性・種類で絞り込み、名前・効果文で検索、列で並べ替える。
    /// 行の中身は Sim の CardCatalog.Build（dotnet の --catalog と同じ関数）。集計は開いたときと「再読み込み」のときだけ（OnGUI では計算しない: B-T1-6）。
    /// 「検証」は ProjectValidation.RunAndLog を delayCall で回し、CardId の付いた問題の行を赤くする。
    /// 「CSV に書き出し」は logs/cards.csv に書き、docs/cards.csv（コンテナで作る正本）と同じかを表示する（B-T1-5）。
    /// 表は TreeView&lt;int&gt;（非ジェネリックの TreeView は Unity 6.3 で Obsolete: B-T1-1）。
    /// </summary>
    public sealed class CardCatalogWindow : EditorWindow
    {
        [SerializeField] TreeViewState<int> treeState;
        [SerializeField] MultiColumnHeaderState headerState;
        [SerializeField] string search = "";
        [SerializeField] int colorFilter = -1; // -1 = すべて、それ以外は CardColor の値
        [SerializeField] int typeFilter;       // 0 = すべて、1 = ユニット、2 = スペル、3 = トークン

        CatalogTree tree;
        SearchField searchField;
        List<CardCatalogRow> rows = new List<CardCatalogRow>();
        /// <summary>検証の問題（CardId ごと）。null なら未実行。</summary>
        Dictionary<string, List<string>> validationByCard;
        string validationSummary = "";
        string exportSummary = "";
        string selectedId;
        Vector2 detailScroll;

        static readonly string[] TypeLabels = { "種類: すべて", CardCatalog.TypeUnit, CardCatalog.TypeSpell, CardCatalog.TypeToken };

        [MenuItem("EnergyCharge/Tools/Card Catalog")]
        public static void Open() { GetWindow<CardCatalogWindow>("Card Catalog").minSize = new Vector2(1100, 520); }

        static string Root { get { return BuildScript.Root; } }
        static string LogsCsv { get { return Path.Combine(Root, "logs", "cards.csv"); } }
        static string DocsCsv { get { return Path.Combine(Root, "docs", "cards.csv"); } }

        void OnEnable()
        {
            if (treeState == null) treeState = new TreeViewState<int>();
            var fresh = CatalogTree.CreateHeaderState();
            if (MultiColumnHeaderState.CanOverwriteSerializedFields(headerState, fresh)) MultiColumnHeaderState.OverwriteSerializedFields(headerState, fresh);
            headerState = fresh;
            var header = new MultiColumnHeader(headerState);
            header.ResizeToFit();
            tree = new CatalogTree(treeState, header, this);
            searchField = new SearchField();
            searchField.downOrUpArrowKeyPressed += tree.SetFocusAndEnsureSelectedItem;
            Reload();
        }

        /// <summary>カード・プリセット・絵・manifest を読み直して行を作る（OnEnable と「再読み込み」のときだけ）。</summary>
        void Reload()
        {
            try
            {
                var input = ProjectValidation.CollectInput(); // 絵のファイル名と manifest は ProjectValidator と同じ材料（B-T1-4）
                rows = CardCatalog.Build(null, null, input.ArtManifest, input.CardArtFiles);
            }
            catch (Exception e)
            {
                rows = new List<CardCatalogRow>();
                Debug.LogError("[EnergyCharge][Catalog] 読み込みに失敗: " + e);
            }
            ApplyValidation();
            if (tree != null) tree.Reload();
        }

        /// <summary>検証の問題を行の Problems に足す（再読み込みの後も残す）。</summary>
        void ApplyValidation()
        {
            if (validationByCard == null) return;
            foreach (var r in rows)
            {
                List<string> l;
                if (validationByCard.TryGetValue(r.Id, out l))
                    foreach (var m in l) if (!r.Problems.Contains(m)) r.Problems.Add(m);
            }
        }

        void RunValidation()
        {
            var issues = ProjectValidation.RunAndLog();
            validationByCard = new Dictionary<string, List<string>>(StringComparer.Ordinal);
            int e = 0, w = 0, linked = 0;
            foreach (var i in issues)
            {
                if (i.IsError) e++; else w++;
                if (string.IsNullOrEmpty(i.CardId)) continue;
                linked++;
                List<string> l;
                if (!validationByCard.TryGetValue(i.CardId, out l)) validationByCard[i.CardId] = l = new List<string>();
                l.Add((i.IsError ? "エラー " : "警告 ") + i.Code + ": " + i.Message);
            }
            validationSummary = "検証: エラー " + e + " 件、警告 " + w + " 件（うちカードに結び付くもの " + linked + " 件。全文は Console）";
            Reload();
            Repaint();
        }

        void ExportCsv()
        {
            try
            {
                var input = ProjectValidation.CollectInput();
                string csv = CardCatalog.ToCsv(input.ArtManifest, input.CardArtFiles);
                var bytes = new UTF8Encoding(false).GetBytes(csv); // BOM は ToCsv が付ける（Encoding.UTF8 だと 2 つになる）
                Directory.CreateDirectory(Path.GetDirectoryName(LogsCsv));
                File.WriteAllBytes(LogsCsv, bytes);
                string cmp;
                if (!File.Exists(DocsCsv)) cmp = "docs/cards.csv がありません";
                else cmp = File.ReadAllBytes(DocsCsv).SequenceEqual(bytes) ? "docs/cards.csv と一致" : "docs/cards.csv と違います（コンテナで作り直す: dotnet dotnet/out/Tests.dll --root . --catalog docs/cards.csv）";
                exportSummary = "書き出し: logs/cards.csv（" + bytes.Length + " バイト）— " + cmp;
                Debug.Log("[EnergyCharge][Catalog] " + exportSummary);
            }
            catch (Exception e)
            {
                exportSummary = "書き出しに失敗: " + e.Message;
                Debug.LogError("[EnergyCharge][Catalog] " + exportSummary);
            }
        }

        internal bool Visible(CardCatalogRow r)
        {
            if (colorFilter >= 0 && (int)r.Color != colorFilter) return false;
            if (typeFilter == 1 && (r.Type != CardType.Unit || r.IsToken)) return false;
            if (typeFilter == 2 && r.Type != CardType.Spell) return false;
            if (typeFilter == 3 && !r.IsToken) return false;
            if (!string.IsNullOrEmpty(search))
            {
                string s = search.Trim();
                if (s.Length > 0 && r.Name.IndexOf(s, StringComparison.OrdinalIgnoreCase) < 0 && r.Text.IndexOf(s, StringComparison.OrdinalIgnoreCase) < 0
                    && r.Id.IndexOf(s, StringComparison.OrdinalIgnoreCase) < 0) return false;
            }
            return true;
        }

        internal List<CardCatalogRow> Rows { get { return rows; } }
        internal void Select(string id) { selectedId = id; Repaint(); }

        void OnGUI()
        {
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                // 属性の絞り込み（名前で表示。色だけで示さない）
                var colors = Rules.ColorOrder;
                var labels = new string[colors.Count + 1];
                labels[0] = "属性: すべて";
                int sel = 0;
                for (int i = 0; i < colors.Count; i++) { labels[i + 1] = Rules.ColorName(colors[i]); if ((int)colors[i] == colorFilter) sel = i + 1; }
                int ns = EditorGUILayout.Popup(sel, labels, EditorStyles.toolbarPopup, GUILayout.Width(110));
                int nf = ns == 0 ? -1 : (int)colors[ns - 1];
                int nt = EditorGUILayout.Popup(typeFilter, TypeLabels, EditorStyles.toolbarPopup, GUILayout.Width(110));
                string nsearch = searchField.OnToolbarGUI(search, GUILayout.MinWidth(200));
                if (nf != colorFilter || nt != typeFilter || nsearch != search) { colorFilter = nf; typeFilter = nt; search = nsearch; tree.Reload(); }
                GUILayout.FlexibleSpace();
                if (GUILayout.Button("再読み込み", EditorStyles.toolbarButton)) Reload();
                if (GUILayout.Button("検証", EditorStyles.toolbarButton)) EditorApplication.delayCall += RunValidation; // OnGUI の外で実行
                if (GUILayout.Button("CSV に書き出し", EditorStyles.toolbarButton)) EditorApplication.delayCall += () => { ExportCsv(); Repaint(); };
            }
            int problems = rows.Count(r => r.HasProblem);
            EditorGUILayout.LabelField("カード " + rows.Count + " 枚（表示 " + tree.ShownCount + "）　問題のある行 " + problems
                + (validationSummary.Length > 0 ? "　｜　" + validationSummary : "　｜　検証は未実行"), EditorStyles.miniLabel);
            if (exportSummary.Length > 0) EditorGUILayout.LabelField(exportSummary, EditorStyles.miniLabel);

            // 表（左、伸びる）と詳細（右、幅 300）を横に並べる。GUILayout の横並びにして、窓の幅に必ず収める。
            EditorGUILayout.BeginHorizontal();
            var tableRect = GUILayoutUtility.GetRect(200, 100000, 200, 100000, GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true));
            tree.OnGUI(tableRect);
            EditorGUILayout.BeginVertical(GUILayout.Width(300), GUILayout.ExpandHeight(true));
            DrawDetail();
            EditorGUILayout.EndVertical();
            EditorGUILayout.EndHorizontal();
        }

        /// <summary>選んだカードの絵（256px まで。CardArtPostprocessor が 256 に縮めているので、それ以上は拡大しない）と詳細。</summary>
        void DrawDetail()
        {
            detailScroll = EditorGUILayout.BeginScrollView(detailScroll);
            var r = rows.FirstOrDefault(x => x.Id == selectedId);
            if (r == null) EditorGUILayout.HelpBox("行をクリックすると、ここにカードの絵と詳細を表示します。", MessageType.None);
            else
            {
                Texture2D tex = string.IsNullOrEmpty(r.ArtKey) ? null : AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Resources/CardArt/" + r.ArtKey + ".png");
                float size = 256;
                if (tex != null) size = Mathf.Min(256, Mathf.Max(tex.width, tex.height));
                var tr = GUILayoutUtility.GetRect(size, size, GUILayout.Width(size), GUILayout.Height(size));
                if (tex != null) GUI.DrawTexture(tr, tex, ScaleMode.ScaleToFit);
                else EditorGUI.HelpBox(tr, "絵がありません", MessageType.Warning);
                EditorGUILayout.LabelField(r.Name + "（" + r.Id + "）", EditorStyles.boldLabel);
                EditorGUILayout.LabelField(r.ColorName + " / コスト " + r.Cost + " / " + r.TypeName + (r.IsUnit ? " / " + r.Atk + "/" + r.Hp : ""));
                if (r.Keywords.Length > 0) EditorGUILayout.LabelField("キーワード: " + r.Keywords);
                EditorGUILayout.LabelField(r.Text, EditorStyles.wordWrappedLabel);
                EditorGUILayout.LabelField("絵: " + (r.HasArt ? r.ArtKey + ".png" : "なし") + (r.Author.Length > 0 ? "　作者: " + r.Author + " / " + r.Icon : ""), EditorStyles.wordWrappedMiniLabel);
                EditorGUILayout.LabelField("プリセットでの採用: " + r.Copies + " 枚（" + r.Decks + " デッキ）", EditorStyles.miniLabel);
                foreach (var p in r.Problems) EditorGUILayout.HelpBox(p, MessageType.Error);
            }
            EditorGUILayout.EndScrollView();
        }

        // ================================================================== 表
        sealed class CatalogTree : TreeView<int>
        {
            readonly CardCatalogWindow owner;
            readonly List<CardCatalogRow> shown = new List<CardCatalogRow>();
            public int ShownCount { get { return shown.Count; } }

            enum Col { Id, Name, Color, Cost, Type, Stats, Keywords, Text, Art, Author, Icon, Copies, Decks }

            public CatalogTree(TreeViewState<int> state, MultiColumnHeader header, CardCatalogWindow owner) : base(state, header)
            {
                this.owner = owner;
                showAlternatingRowBackgrounds = true;
                rowHeight = 20;
                header.sortingChanged += _ => Reload();
            }

            public static MultiColumnHeaderState CreateHeaderState()
            {
                Func<string, float, bool, MultiColumnHeaderState.Column> c = (name, w, sortable) => new MultiColumnHeaderState.Column
                {
                    headerContent = new GUIContent(name), width = w, minWidth = 30, canSort = sortable, autoResize = false, allowToggleVisibility = true,
                    headerTextAlignment = TextAlignment.Left, sortedAscending = true,
                };
                var cols = new[]
                {
                    c("ID", 130, true), c("名前", 140, true), c("属性", 44, true), c("コスト", 50, true), c("種類", 70, true), c("攻/体", 50, true),
                    c("キーワード", 90, true), c("効果文", 320, true), c("絵", 36, true), c("作者", 100, true), c("アイコン", 110, true),
                    c("採用枚数", 64, true), c("採用デッキ数", 80, true),
                };
                cols[(int)Col.Text].autoResize = true;
                return new MultiColumnHeaderState(cols);
            }

            protected override TreeViewItem<int> BuildRoot()
            {
                var root = new TreeViewItem<int> { id = 0, depth = -1, displayName = "root" };
                shown.Clear();
                var all = owner.Rows;
                for (int i = 0; i < all.Count; i++) if (owner.Visible(all[i])) shown.Add(all[i]);
                Sort(shown);
                var children = new List<TreeViewItem<int>>();
                foreach (var r in shown) children.Add(new TreeViewItem<int> { id = all.IndexOf(r) + 1, depth = 0, displayName = r.Name });
                SetupParentsAndChildrenFromDepths(root, children);
                return root;
            }

            void Sort(List<CardCatalogRow> l)
            {
                int ci = multiColumnHeader.sortedColumnIndex;
                if (ci < 0) return; // 並べ替えなし（CardDatabase.All の順）
                bool asc = multiColumnHeader.IsSortedAscending(ci);
                Comparison<CardCatalogRow> cmp;
                switch ((Col)ci)
                {
                    case Col.Cost: cmp = (a, b) => a.Cost.CompareTo(b.Cost); break;
                    case Col.Color: cmp = (a, b) => ((int)a.Color).CompareTo((int)b.Color); break;
                    case Col.Stats: cmp = (a, b) => (a.IsUnit ? a.Atk * 100 + a.Hp : -1).CompareTo(b.IsUnit ? b.Atk * 100 + b.Hp : -1); break;
                    case Col.Art: cmp = (a, b) => a.HasArt.CompareTo(b.HasArt); break;
                    case Col.Copies: cmp = (a, b) => a.Copies.CompareTo(b.Copies); break;
                    case Col.Decks: cmp = (a, b) => a.Decks.CompareTo(b.Decks); break;
                    default: cmp = (a, b) => string.CompareOrdinal(Cell(a, (Col)ci), Cell(b, (Col)ci)); break;
                }
                // 安定な並べ替え（同じ値は元の順）。表示だけで CSV には影響しない
                var keyed = l.Select((r, i) => new KeyValuePair<int, CardCatalogRow>(i, r)).ToList();
                keyed.Sort((x, y) => { int v = cmp(x.Value, y.Value); if (!asc) v = -v; return v != 0 ? v : x.Key.CompareTo(y.Key); });
                l.Clear();
                foreach (var kv in keyed) l.Add(kv.Value);
            }

            static string Cell(CardCatalogRow r, Col c)
            {
                switch (c)
                {
                    case Col.Id: return r.Id;
                    case Col.Name: return r.Name;
                    case Col.Color: return r.ColorName;
                    case Col.Cost: return r.Cost.ToString();
                    case Col.Type: return r.TypeName;
                    case Col.Stats: return r.IsUnit ? r.Atk + "/" + r.Hp : "";
                    case Col.Keywords: return r.Keywords;
                    case Col.Text: return r.Text;
                    case Col.Art: return r.HasArt ? "あり" : "なし";
                    case Col.Author: return r.Author;
                    case Col.Icon: return r.Icon;
                    case Col.Copies: return r.Copies.ToString();
                    case Col.Decks: return r.Decks.ToString();
                }
                return "";
            }

            protected override void RowGUI(RowGUIArgs args)
            {
                var all = owner.Rows;
                int idx = args.item.id - 1;
                if (idx < 0 || idx >= all.Count) return;
                var r = all[idx];
                if (r.HasProblem) EditorGUI.DrawRect(args.rowRect, new Color(0.85f, 0.15f, 0.15f, 0.35f)); // 問題のある行を赤く
                for (int i = 0; i < args.GetNumVisibleColumns(); i++)
                {
                    var rect = args.GetCellRect(i);
                    CenterRectUsingSingleLineHeight(ref rect);
                    EditorGUI.LabelField(rect, Cell(r, (Col)args.GetColumn(i)));
                }
            }

            protected override void SelectionChanged(IList<int> selectedIds)
            {
                var all = owner.Rows;
                if (selectedIds.Count == 0) { owner.Select(null); return; }
                int idx = selectedIds[0] - 1;
                owner.Select(idx >= 0 && idx < all.Count ? all[idx].Id : null);
            }
        }
    }
}
