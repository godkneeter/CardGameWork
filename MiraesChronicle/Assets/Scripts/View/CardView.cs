using System;
using MiraesChronicle.Core;
using MiraesChronicle.Core.Presentation;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace MiraesChronicle.View
{
    /// <summary>
    /// カードの表示サイズ。既存の値は変えない（MC-20261215-02 で Detail・Hand・Small を末尾に追加）。
    /// Full＝全層（演出の拡大表示など）／Battle＝盤面（効果テキストは出さない）／Back＝裏面／
    /// Detail＝詳細（全層＋効果テキスト全文＋修正内訳＋用語説明のツールチップ）／Hand＝手札（効果テキスト 3 行まで）／
    /// Small＝一覧・デッキ編集（枠色・コスト・名前・属性アイコン・ステータスのみ。レアリティは枠装飾とジェム）。
    /// </summary>
    public enum CardViewMode { Full, Battle, Back, Detail, Hand, Small }

    /// <summary>キーワードチップ（詳細表示ではマウスを乗せると用語説明を出す）。</summary>
    public sealed class KeywordChip : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        public Keyword Keyword;
        public Action<KeywordChip, bool> Hover;
        public void OnPointerEnter(PointerEventData e) { if (Hover != null) Hover(this, true); }
        public void OnPointerExit(PointerEventData e) { if (Hover != null) Hover(this, false); }
    }

    /// <summary>カード 1 枚の見た目。レイアウト要素（ルート）とは別に Body を持ち、Body は自由に動かせる。
    /// MC-20261214-01: カード表示は一枚絵に焼き込まず、レイヤーを独立に組み立てる。
    /// L0 影／L1 枠（複合属性は対角 2 色分割）／L2 イラスト（純粋な絵だけ）／L3 名前・コスト（実効値＋元コスト取り消し線・色要求ピップ）／
    /// L4 属性・勢力・種族／L5 キーワードチップ＋効果テキスト／L6 ステータス（実効値。修正は緑・赤、ダメージは −N バッジ）／
    /// L7 状態オーバーレイ（選択グロー・減光・状態アイコン・マーカー）／L8 レアリティ。
    /// 各レイヤーは CardDefinition と個体状態（MirrorCard・実効コスト）からデータ駆動で更新でき、
    /// 個別に差し替え・表示切替・強調表示ができる。属性の並びは常に「火・水・風・土・光・闇・無」。</summary>
    public sealed class CardView : MonoBehaviour, IPointerClickHandler, IPointerEnterHandler, IPointerExitHandler
    {
        public int InstanceId;
        public int Owner;
        public CardDefinition Def;
        public CardViewMode Mode;
        public RectTransform Root;
        public RectTransform Body;

        public Action<CardView, PointerEventData> Clicked;
        public Action<CardView> HoverEnter;
        public Action<CardView> HoverExit;

        Image glow, frame, dim, shadow;
        Text nameText, costText, atkText, hpText, rulesText, typeText, statusText;
        RawImage art;
        Image atkCircle, hpCircle;
        bool glowPulse;
        Color glowColor;

        // MC-20261214-01: 追加レイヤー（属性別フレーム絵・複合属性アイコン・状態アイコン・マーカー）
        RawImage frameArt;
        RectTransform subIconRow;
        Text stateText;      // キーワード・状態アイコン（文字バッジ）
        Image markerBg;      // マーカー（残響生成済み等）の重ね表示
        Text markerText;
        Image costCircle;
        float scaleK = 1f;

        // MC-20261215-02: 追加レイヤー
        Image frameSplit;          // L1 複合属性の右下（後の属性）の色
        Text origCostText;         // L3 元コスト（軽減時のみ。取り消し線つき）
        Image origCostStrike;
        RectTransform origCostBadge;
        RectTransform pipRow;      // L3 色要求ピップ
        RectTransform chipRow;     // L5 キーワードチップ
        Image damageBadge;         // L6 ダメージ量バッジ（−N）
        Text damageText;
        RectTransform tooltip;     // 詳細表示の用語説明
        Text tooltipText;
        Canvas tooltipCanvas;
        string baseRulesText = "";
        Image dimOverlay;          // L7 選べない対象の減光（SetDim とは別。タップ表示と独立に重ねる）

        // L8 レアリティ表示（枠装飾・ジェム・レアリティ文字・名前文字色・ホログラム光沢）
        Image rarityTrim;          // 枠の縁取り（R=銀、SR=金、SSR=虹、UR=オーロラ）
        Image[] rarityMotifs;      // UR の角装飾モチーフ
        RectTransform gemRoot;     // レアリティジェム（色と形で段階を示す）
        Text rarityText;           // レアリティ文字（N/R/SR/SSR/UR）
        Image artSheen;            // イラストのホログラム光沢（SR以上）
        Image frameSheen;          // 枠全体の光沢（SSR以上）

        // MC-20261215-10: 素材の接続（選択ロジックは Core の CardSkin。素材が無ければ現行の色描画）
        bool artFrame;             // L1 を枠素材で描いているか
        RawImage frameArtSplit;    // L1 複合属性の右下（後の属性）の枠素材
        RarityStyle rarityStyle;   // L8 の縁取り・ジェム・文字・光沢の選択結果
        /// <summary>L1 を枠素材（Resources/Graphics/frame_&lt;属性&gt;）で描いているか（AutoTest・確認用）。</summary>
        public bool UsesFrameArt { get { return artFrame; } }

        /// <summary>銀色ピップ（無属性の色要求）。</summary>
        static readonly Color SilverPip = new Color(0.80f, 0.82f, 0.86f);
        static readonly Color UpColor = new Color(0.55f, 1f, 0.55f);
        static readonly Color DownColor = new Color(1f, 0.45f, 0.45f);

        public static CardView Create(Transform parent, CardDefinition def, int instanceId, int owner, CardViewMode mode, float w, float h)
        {
            var root = UIFactory.Rect(parent, "Card_" + instanceId);
            root.sizeDelta = new Vector2(w, h);
            var hit = root.gameObject.AddComponent<Image>();
            hit.color = new Color(0, 0, 0, 0);
            hit.raycastTarget = true;
            var le = root.gameObject.AddComponent<LayoutElement>();
            le.preferredWidth = w; le.preferredHeight = h; le.minWidth = w; le.minHeight = h;
            var cv = root.gameObject.AddComponent<CardView>();
            cv.Root = root; cv.InstanceId = instanceId; cv.Owner = owner; cv.Def = def; cv.Mode = mode;
            cv.Build(w, h);
            return cv;
        }

        static RectTransform Frac(RectTransform rt, float x0, float y0, float x1, float y1)
        {
            // y はカード上端を 0 とする割合
            rt.anchorMin = new Vector2(x0, 1 - y1); rt.anchorMax = new Vector2(x1, 1 - y0);
            rt.offsetMin = Vector2.zero; rt.offsetMax = Vector2.zero;
            return rt;
        }

        /// <summary>カードの属性（無を含む）を表示順（火・水・風・土・光・闇・無）に並べたもの。</summary>
        public static System.Collections.Generic.List<CardColor> ColorsInDisplayOrder(CardDefinition def)
        {
            var list = new System.Collections.Generic.List<CardColor>();
            foreach (var c in Rules.ColorOrder) if (def.HasColor(c)) list.Add(c);
            return list;
        }

        /// <summary>色要求ピップ（支払いに必要な属性）。複合は各色 1 個、単属性は 1 個、無は銀色 1 個、3 属性以上は任意 2 属性（灰 2 個）。
        /// 融合カードは属性要求なし（MC-20261216-07）なので無と同じ銀色 1 個。</summary>
        public static System.Collections.Generic.List<CardColor> RequirementPips(CardDefinition def, out bool anyTwo)
        {
            anyTwo = false;
            var list = new System.Collections.Generic.List<CardColor>();
            if (def.IsFusionCard) { list.Add(CardColor.Neutral); return list; }
            foreach (var c in Rules.NonNeutralColors) if (def.HasColor(c)) list.Add(c);
            if (list.Count > 2) { anyTwo = true; return new System.Collections.Generic.List<CardColor> { CardColor.Neutral, CardColor.Neutral }; }
            if (list.Count == 0) list.Add(CardColor.Neutral);
            return list;
        }

        bool IsSmall { get { return Mode == CardViewMode.Small; } }
        bool ShowsText { get { return Mode == CardViewMode.Full || Mode == CardViewMode.Detail || Mode == CardViewMode.Hand; } }

        void Build(float w, float h)
        {
            Body = UIFactory.Rect(Root, "Body");
            UIFactory.Stretch(Body);
            float k = h / 210f;

            // L0: 影
            shadow = UIFactory.Image(Body, "Shadow", new Color(0, 0, 0, 0.35f), SpriteFactory.Rounded);
            UIFactory.Stretch(shadow.rectTransform, -2 * k, 3 * k, 2 * k, -4 * k);
            shadow.raycastTarget = false;

            glow = UIFactory.Image(Body, "Glow", Palette.Highlight, SpriteFactory.Rounded);
            UIFactory.Stretch(glow.rectTransform, -7, -7, -7, -7);
            glow.enabled = false;

            if (Mode == CardViewMode.Back)
            {
                frame = UIFactory.Image(Body, "Back", new Color(0.18f, 0.16f, 0.32f), SpriteFactory.Rounded);
                UIFactory.Stretch(frame.rectTransform);
                UIFactory.AddOutline(frame, new Color(0.65f, 0.55f, 1f, 0.9f), 2f);
                var inner = UIFactory.Image(Body, "Inner", new Color(0.30f, 0.26f, 0.55f), SpriteFactory.Rounded);
                UIFactory.Stretch(inner.rectTransform, w * 0.1f, h * 0.08f, w * 0.1f, h * 0.08f);
                var tex = CardArtProvider.Get("card_back");
                if (tex != null)
                {
                    var r = UIFactory.Raw(Body, "Emblem", tex, new Color(1f, 0.85f, 0.45f, 0.9f));
                    UIFactory.Center(r.rectTransform, w * 0.62f, w * 0.62f);
                }
                dim = UIFactory.Image(Body, "Dim", new Color(0, 0, 0, 0.5f), SpriteFactory.Rounded);
                UIFactory.Stretch(dim.rectTransform); dim.enabled = false;
                return;
            }

            var colors = ColorsInDisplayOrder(Def);
            // 枠・アイコンの先頭は表示順で先の属性（主属性が表示順で後ろでも、左上は先の属性）
            var col = colors.Count > 0 ? colors[0] : Def.Color;
            var col2 = colors.Count > 1 ? colors[1] : col;
            bool split = Def.IsMultiColor && col2 != col;
            scaleK = k;
            // MC-20261215-10: 枠素材とレアリティ装飾の選択（Core の CardSkin。描画から分離してテストする）
            var frameChoice = CardSkin.SelectFrame(Def, GraphicsProvider.HasAsset);
            artFrame = frameChoice.UseArt;
            rarityStyle = CardSkin.SelectRarity(Def.Rarity, GraphicsProvider.HasAsset, GraphicsProvider.UseRarityGemArt);
            // L8: レアリティの縁取り（属性色の枠の外側に重ねる。属性色とは競合しない）
            BuildRarityTrim(k);
            // L1 枠：属性別フレーム素材（Resources/Graphics/frame_<属性>）があれば使い、複合属性は対角 2 色で合成する。
            // 素材が無ければ属性色の枠で代用する。
            BuildFrame(col, col2, split, k, frameChoice);

            bool full = Mode == CardViewMode.Full || Mode == CardViewMode.Detail || Mode == CardViewMode.Hand;
            float artTop = full ? 0.15f : 0.17f;
            float artBottom = full ? 0.52f : 0.78f;
            float artLeft = 0.06f, artRight = 0.94f;
            if (artFrame)
            {
                // 枠素材の窓（透明の区画）にイラストを合わせる
                artLeft = CardSkin.FrameWindowLeft; artRight = CardSkin.FrameWindowRight;
                artTop = CardSkin.FrameWindowTop; artBottom = CardSkin.FrameWindowBottom;
            }

            // L2 イラスト（枠・名前・数値を含まない純粋な絵だけ。絵が無いときは属性色の背景）
            var artBg = UIFactory.Image(Body, "ArtBg", Palette.Of(col), SpriteFactory.Gradient);
            Frac(artBg.rectTransform, artLeft, artTop, artRight, artBottom);
            artBg.color = Color.Lerp(Palette.Of(col), Color.black, 0.45f);

            var tex2 = CardArtProvider.Get(Def.ArtKey);
            if (tex2 != null)
            {
                var window = UIFactory.Rect(Body, "ArtWindow");
                Frac(window, artLeft, artTop, artRight, artBottom);
                art = UIFactory.Raw(window, "Art", tex2, Palette.Light(col));
                var fit = art.gameObject.AddComponent<AspectRatioFitter>();
                fit.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
                fit.aspectRatio = 1f;
            }

            // L8: ホログラム光沢（SR以上はイラスト、SSR以上は枠全体にも）
            if (rarityStyle.Hologram)
            {
                artSheen = UIFactory.Image(Body, "ArtSheen", new Color(1f, 1f, 1f, 0.16f), SpriteFactory.Gradient);
                Frac(artSheen.rectTransform, artLeft, artTop, artRight, artBottom);
                artSheen.raycastTarget = false;
            }
            if (rarityStyle.FrameSheen)
            {
                frameSheen = UIFactory.Image(Body, "FrameSheen", new Color(1f, 1f, 1f, 0.08f), SpriteFactory.Gradient);
                UIFactory.Stretch(frameSheen.rectTransform);
                frameSheen.raycastTarget = false;
            }

            // L3 名前
            var plate = UIFactory.Image(Body, "NamePlate", new Color(0, 0, 0, 0.55f), SpriteFactory.Rounded);
            Frac(plate.rectTransform, 0.04f, 0.025f, 0.96f, full ? 0.14f : 0.16f);
            nameText = UIFactory.Text(plate.transform, "Name", Def.Name, Mathf.RoundToInt((full ? 15 : 14) * k), Palette.Text);
            UIFactory.Stretch(nameText.rectTransform, 22 * k, 0, 46 * k, 0);
            if (artFrame)
            {
                // 枠素材の名前帯（クリーム色）に載せる。右端は属性アイコン（右上の角）のぶん空ける
                plate.color = new Color(0, 0, 0, 0);
                Frac(plate.rectTransform, CardSkin.FrameNameLeft, CardSkin.FrameNameTop, CardSkin.FrameNameRight, CardSkin.FrameNameBottom);
                UIFactory.Stretch(nameText.rectTransform, 2 * k, 0, Mathf.Max(0, CardSkin.FrameNameRight * w - (w - 32 * k)), 0);
                nameText.color = NameOnArtColor;
            }
            nameText.resizeTextForBestFit = true; nameText.resizeTextMinSize = 8; nameText.resizeTextMaxSize = Mathf.RoundToInt((full ? 15 : 14) * k);
            nameText.horizontalOverflow = HorizontalWrapMode.Overflow;
            ApplyNameRarityColor();

            // L8: レアリティジェム＋文字（名前バー右端。属性アイコンの左隣）
            BuildRarityGem(k);

            // L3 コスト（実効値を大きく。軽減時は元コストを小さく取り消し線で併記: SetCostState）
            var cost = UIFactory.Image(Body, "Cost", Palette.CostColor, SpriteFactory.Circle);
            costCircle = cost;
            var crt = cost.rectTransform;
            crt.anchorMin = crt.anchorMax = new Vector2(0, 1); crt.pivot = new Vector2(0.5f, 0.5f);
            crt.sizeDelta = new Vector2(34 * k, 34 * k); crt.anchoredPosition = new Vector2(10 * k, -10 * k);
            if (artFrame)
            {
                // 枠素材のコスト円の上に重ねる（読みやすさのため少し大きめ）
                float d = Mathf.Max(CardSkin.FrameCostDiameter * w * 1.3f, 24 * k);
                crt.sizeDelta = new Vector2(d, d);
                crt.anchoredPosition = new Vector2(CardSkin.FrameCostCenterX * w, -CardSkin.FrameCostCenterY * h);
            }
            UIFactory.AddOutline(cost, Color.white, 1.5f);
            costText = UIFactory.Text(cost.transform, "CostText", Def.Cost.ToString(), Mathf.RoundToInt(20 * k), Color.white, TextAnchor.MiddleCenter, FontStyle.Bold);
            UIFactory.Stretch(costText.rectTransform);
            costText.horizontalOverflow = HorizontalWrapMode.Overflow;
            BuildOrigCost(k);
            if (!IsSmall) BuildRequirementPips(k);

            // L4 属性アイコン（右上。色だけで属性を示さない: v0.8 review_C C-2）。表示順で先の属性を主アイコンに置く
            var iconBg = UIFactory.Image(Body, "ColorIcon", Palette.Dark(col), SpriteFactory.Circle);
            var irt = iconBg.rectTransform;
            irt.anchorMin = irt.anchorMax = new Vector2(1, 1); irt.pivot = new Vector2(0.5f, 0.5f);
            irt.sizeDelta = new Vector2(32 * k, 32 * k); irt.anchoredPosition = new Vector2(-10 * k, -10 * k);
            UIFactory.AddOutline(iconBg, Palette.Of(col), 1.5f);
            var itex = CardArtProvider.ColorIcon(col);
            if (itex != null)
            {
                var ir = UIFactory.Raw(iconBg.transform, "Icon", itex, Palette.Light(col));
                UIFactory.Center(ir.rectTransform, 24 * k, 24 * k);
            }

            // 複合属性の残りのアイコン（主アイコンの下に、表示順 火・水・風・土・光・闇・無 で左から並べる）
            if (Def.IsMultiColor)
            {
                subIconRow = UIFactory.Rect(Body, "SubColorIcons");
                var srt = subIconRow;
                srt.anchorMin = srt.anchorMax = new Vector2(1, 1); srt.pivot = new Vector2(1, 1);
                srt.anchoredPosition = new Vector2(-2 * k, -30 * k);
                int total = colors.Count - 1;
                for (int i = 1; i < colors.Count; i++)
                {
                    var c = colors[i];
                    var bg = UIFactory.Image(subIconRow, "SubIcon_" + c, Palette.Dark(c), SpriteFactory.Circle);
                    var brt = bg.rectTransform;
                    brt.anchorMin = brt.anchorMax = new Vector2(1, 1); brt.pivot = new Vector2(0.5f, 0.5f);
                    brt.sizeDelta = new Vector2(20 * k, 20 * k);
                    // 右端が最後の属性になるよう、左から表示順に並べる
                    brt.anchoredPosition = new Vector2(-8 * k - (total - i) * 21 * k, -10 * k);
                    UIFactory.AddOutline(bg, Palette.Of(c), 1f);
                    var st = CardArtProvider.ColorIcon(c);
                    if (st != null)
                    {
                        var sr = UIFactory.Raw(bg.transform, "Icon", st, Palette.Light(c));
                        UIFactory.Center(sr.rectTransform, 15 * k, 15 * k);
                    }
                }
            }

            // L4 種別・属性・勢力・種族の行と、L5 キーワードチップ＋効果テキスト
            var keywords = Rules.KeywordList(Def.Keywords);
            if (full)
            {
                // 長い勢力名・種族名でも、折り返した行が絵にかからないようにする。
                string typeLine = TypeLine();
                float typeWidth = w * (artFrame ? 0.86f : 0.88f);
                int typeSize = Mathf.Min(Mathf.RoundToInt(11 * k), Mathf.FloorToInt(typeWidth / typeLine.Length));
                typeText = UIFactory.Text(Body, "Type", typeLine, Mathf.Max(1, typeSize), Palette.Light(col));
                typeText.horizontalOverflow = HorizontalWrapMode.Overflow;
                Frac(typeText.rectTransform, 0.06f, 0.535f, 0.94f, 0.60f);
                float textTop = 0.60f;
                if (artFrame)
                {
                    // 枠素材：種別の行は下部の文字欄（クリーム色）の上端、キーワードチップは窓の下端に重ねる
                    Frac(typeText.rectTransform, 0.07f, CardSkin.FrameTextTop + 0.01f, 0.93f, CardSkin.FrameTextTop + 0.06f);
                    typeText.color = TypeOnArtColor;
                    textTop = CardSkin.FrameTextTop + 0.06f;
                    if (keywords.Count > 0) chipRow = BuildChips(keywords, k, CardSkin.FrameWindowBottom - 0.06f, CardSkin.FrameWindowBottom - 0.008f);
                }
                else if (keywords.Count > 0)
                {
                    chipRow = BuildChips(keywords, k, 0.60f, 0.665f);
                    textTop = 0.67f;
                }
                var box = UIFactory.Image(Body, "TextBox", new Color(0.95f, 0.93f, 0.88f, artFrame ? 0f : 0.93f), SpriteFactory.Rounded);
                Frac(box.rectTransform, artFrame ? 0.07f : 0.06f, textTop, artFrame ? 0.93f : 0.94f, Def.Type == CardType.Unit ? 0.86f : (artFrame ? 0.92f : 0.95f));
                baseRulesText = CardText.DescribeBody(Def);
                int fs = Mathf.RoundToInt(11 * k);
                rulesText = UIFactory.Text(box.transform, "Rules", baseRulesText, fs, new Color(0.12f, 0.12f, 0.14f), TextAnchor.UpperLeft);
                UIFactory.Stretch(rulesText.rectTransform, 5 * k, 4 * k, 5 * k, 3 * k);
                if (Mode == CardViewMode.Hand)
                {
                    // 手札表示：効果テキストは 3 行まで。省略したら「…」を付け、詳細表示（マウスを乗せる）へ誘導する
                    float boxW = w * 0.88f - 10 * k;
                    rulesText.text = TruncateLines(baseRulesText, Mathf.Max(1, Mathf.FloorToInt(boxW / Mathf.Max(1, fs))), 3);
                    rulesText.verticalOverflow = VerticalWrapMode.Truncate;
                }
                else
                {
                    rulesText.resizeTextForBestFit = true; rulesText.resizeTextMinSize = 7; rulesText.resizeTextMaxSize = fs;
                }
            }
            else if (Mode == CardViewMode.Battle && keywords.Count > 0)
            {
                // 盤面表示：効果テキストは出さず、キーワードチップを出す
                chipRow = BuildChips(keywords, k, 0.68f, 0.78f);
            }

            // L6 ステータス
            if (Def.Type == CardType.Unit)
            {
                atkCircle = UIFactory.Image(Body, "Atk", Palette.AtkColor, SpriteFactory.Circle);
                var art_ = atkCircle.rectTransform;
                art_.anchorMin = art_.anchorMax = new Vector2(0, 0); art_.pivot = new Vector2(0.5f, 0.5f);
                art_.sizeDelta = new Vector2(38 * k, 38 * k); art_.anchoredPosition = new Vector2(16 * k, 16 * k);
                UIFactory.AddOutline(atkCircle, Color.black, 1.5f);
                atkText = UIFactory.Text(atkCircle.transform, "AtkText", Def.Atk.ToString(), Mathf.RoundToInt(22 * k), Color.white, TextAnchor.MiddleCenter, FontStyle.Bold);
                UIFactory.Stretch(atkText.rectTransform); atkText.horizontalOverflow = HorizontalWrapMode.Overflow;
                UIFactory.AddOutline(atkText, Color.black, 1.2f);

                hpCircle = UIFactory.Image(Body, "Hp", Palette.HpColor, SpriteFactory.Circle);
                var hrt = hpCircle.rectTransform;
                hrt.anchorMin = hrt.anchorMax = new Vector2(1, 0); hrt.pivot = new Vector2(0.5f, 0.5f);
                hrt.sizeDelta = new Vector2(38 * k, 38 * k); hrt.anchoredPosition = new Vector2(-16 * k, 16 * k);
                UIFactory.AddOutline(hpCircle, Color.black, 1.5f);
                hpText = UIFactory.Text(hpCircle.transform, "HpText", Def.Hp.ToString(), Mathf.RoundToInt(22 * k), Color.white, TextAnchor.MiddleCenter, FontStyle.Bold);
                UIFactory.Stretch(hpText.rectTransform); hpText.horizontalOverflow = HorizontalWrapMode.Overflow;
                UIFactory.AddOutline(hpText, Color.black, 1.2f);

                // ダメージ量バッジ（−N）：体力の左脇に重ねる
                damageBadge = UIFactory.Image(Body, "DamageBadge", new Color(0.75f, 0.08f, 0.10f, 0.96f), SpriteFactory.Rounded);
                var drt = damageBadge.rectTransform;
                drt.anchorMin = drt.anchorMax = new Vector2(1, 0); drt.pivot = new Vector2(0.5f, 0.5f);
                drt.sizeDelta = new Vector2(30 * k, 17 * k); drt.anchoredPosition = new Vector2(-40 * k, 30 * k);
                UIFactory.AddOutline(damageBadge, Color.white, 1f);
                damageText = UIFactory.Text(damageBadge.transform, "DamageText", "", Mathf.RoundToInt(13 * k), Color.white, TextAnchor.MiddleCenter, FontStyle.Bold);
                UIFactory.Stretch(damageText.rectTransform);
                damageText.horizontalOverflow = HorizontalWrapMode.Overflow;
                damageBadge.gameObject.SetActive(false);
            }

            // L7 状態オーバーレイ
            dim = UIFactory.Image(Body, "Dim", new Color(0, 0, 0, 0.45f), SpriteFactory.Rounded);
            UIFactory.Stretch(dim.rectTransform); dim.enabled = false;
            dimOverlay = UIFactory.Image(Body, "Unselectable", new Color(0, 0, 0, 0.55f), SpriteFactory.Rounded);
            UIFactory.Stretch(dimOverlay.rectTransform); dimOverlay.enabled = false;

            statusText = UIFactory.Text(Body, "Status", "", Mathf.RoundToInt(15 * k), Color.white, TextAnchor.MiddleCenter, FontStyle.Bold);
            Frac(statusText.rectTransform, 0f, 0.40f, 1f, 0.58f);
            UIFactory.AddOutline(statusText, Color.black, 1.5f);

            // キーワード・状態アイコン層（付与状態のバッジ。SetStateIcons で更新）。全層表示ではイラストの下端、盤面ではチップの上
            stateText = UIFactory.Text(Body, "StateIcons", "", Mathf.RoundToInt(11 * k), Palette.Accent, TextAnchor.MiddleCenter, FontStyle.Bold);
            if (full) Frac(stateText.rectTransform, 0.06f, 0.44f, 0.94f, 0.52f);
            else Frac(stateText.rectTransform, 0.04f, 0.58f, 0.96f, 0.68f);
            UIFactory.AddOutline(stateText, Color.black, 1.2f);
            stateText.resizeTextForBestFit = true; stateText.resizeTextMinSize = Mathf.Max(7, Mathf.RoundToInt(8 * k)); stateText.resizeTextMaxSize = Mathf.RoundToInt(11 * k);
            stateText.gameObject.SetActive(false);

            // マーカー層（残響生成済み等を重ねて表示。SetMarker で更新）
            markerBg = UIFactory.Image(Body, "Marker", new Color(0.15f, 0.55f, 0.85f, 0.92f), SpriteFactory.Rounded);
            var mrt = markerBg.rectTransform;
            mrt.anchorMin = mrt.anchorMax = new Vector2(0.5f, 1f); mrt.pivot = new Vector2(0.5f, 0.5f);
            mrt.sizeDelta = new Vector2(64 * k, 18 * k); mrt.anchoredPosition = new Vector2(0, -34 * k);
            UIFactory.AddOutline(markerBg, Color.white, 1f);
            markerText = UIFactory.Text(markerBg.transform, "MarkerText", "", Mathf.RoundToInt(10 * k), Color.white, TextAnchor.MiddleCenter, FontStyle.Bold);
            UIFactory.Stretch(markerText.rectTransform);
            markerBg.gameObject.SetActive(false);

            // 詳細表示：用語説明のツールチップ（キーワードチップにマウスを乗せると出る）
            if (Mode == CardViewMode.Detail && chipRow != null)
            {
                var tipBg = UIFactory.Image(Body, "Tooltip", new Color(0.05f, 0.06f, 0.09f, 0.96f), SpriteFactory.Rounded);
                tooltip = tipBg.rectTransform;
                // MC-20261223-01: 絵を隠さないようカードの外側に出す（位置と高さは表示のたびに PlaceTooltip で決める）
                tooltip.anchorMin = tooltip.anchorMax = new Vector2(0, 1); tooltip.pivot = new Vector2(0, 1);
                tooltipCanvas = tooltip.gameObject.AddComponent<Canvas>(); // カードの外の部品より手前に描く
                UIFactory.AddOutline(tipBg, Palette.Accent, 1.5f);
                int tipFs = Mathf.Clamp(Mathf.RoundToInt(12 * k), 18, 28);
                tooltipText = UIFactory.Text(tooltip, "TooltipText", "", tipFs, Palette.Text, TextAnchor.MiddleLeft);
                UIFactory.Stretch(tooltipText.rectTransform, TipPad, TipPad, TipPad, TipPad);
                tooltipText.resizeTextForBestFit = true; tooltipText.resizeTextMinSize = 8; tooltipText.resizeTextMaxSize = tipFs;
                tooltip.gameObject.SetActive(false);
            }
        }

        /// <summary>L1 枠。単属性は属性色の枠、複合属性は対角（左上＝表示順で先、右下＝後）で 2 色に分割する。</summary>
        void BuildFrame(CardColor col, CardColor col2, bool split, float k, FrameChoice fc)
        {
            if (fc.UseArt)
            {
                // MC-20261215-10: 枠素材。下地（地の色）は枠の外形の内側だけに敷き、素材の透明な角から色がはみ出さないようにする
                frame = UIFactory.Image(Body, "Frame", Palette.Dark(fc.TopLeft), SpriteFactory.Rounded);
                Frac(frame.rectTransform, 0.035f, 0.045f, 0.965f, 0.96f);
                frameArt = UIFactory.Raw(Body, "FrameArt", CardArtProvider.FrameTexture(fc.TopLeft), Color.white);
                UIFactory.Stretch(frameArt.rectTransform);
                if (fc.Split)
                {
                    // 複合属性：右下（左下→右上の対角線より下）に後の属性の枠素材を重ねる（左上＝表示順で先の属性）
                    var mask = UIFactory.Image(Body, "FrameArtSplitMask", Color.white, SpriteFactory.DiagonalLowerRight);
                    UIFactory.Stretch(mask.rectTransform);
                    mask.gameObject.AddComponent<Mask>().showMaskGraphic = false;
                    frameArtSplit = UIFactory.Raw(mask.transform, "FrameArtSplit", CardArtProvider.FrameTexture(fc.BottomRight), Color.white);
                    UIFactory.Stretch(frameArtSplit.rectTransform);
                }
                return;
            }
            if (!split)
            {
                frame = UIFactory.Image(Body, "Frame", Palette.Dark(col), SpriteFactory.Rounded);
                UIFactory.Stretch(frame.rectTransform);
                UIFactory.AddOutline(frame, Palette.Of(col), 2f);
            }
            else
            {
                // 外周（縁の色）：Mask で角を丸め、右下半分に後の属性の色を重ねる
                var border = UIFactory.Image(Body, "FrameBorder", Palette.Of(col), SpriteFactory.Rounded);
                UIFactory.Stretch(border.rectTransform, -2, -2, -2, -2);
                border.gameObject.AddComponent<Mask>().showMaskGraphic = true;
                var borderB = UIFactory.Image(border.transform, "FrameBorderSplit", Palette.Of(col2), SpriteFactory.DiagonalLowerRight);
                UIFactory.Stretch(borderB.rectTransform);
                // 内側（地の色）
                frame = UIFactory.Image(Body, "Frame", Palette.Dark(col), SpriteFactory.Rounded);
                UIFactory.Stretch(frame.rectTransform);
                frame.gameObject.AddComponent<Mask>().showMaskGraphic = true;
                frameSplit = UIFactory.Image(frame.transform, "FrameSplit", Palette.Dark(col2), SpriteFactory.DiagonalLowerRight);
                UIFactory.Stretch(frameSplit.rectTransform);
            }
        }

        /// <summary>L3 元コスト（軽減時に、実効コストの右下に小さく取り消し線つきで出す）。</summary>
        void BuildOrigCost(float k)
        {
            var bg = UIFactory.Image(Body, "OrigCost", new Color(0.05f, 0.05f, 0.08f, 0.92f), SpriteFactory.Rounded);
            origCostBadge = bg.rectTransform;
            origCostBadge.anchorMin = origCostBadge.anchorMax = new Vector2(0, 1); origCostBadge.pivot = new Vector2(0.5f, 0.5f);
            origCostBadge.sizeDelta = new Vector2(16 * k, 14 * k); origCostBadge.anchoredPosition = new Vector2(23 * k, -25 * k);
            origCostText = UIFactory.Text(bg.transform, "OrigCostText", Def.Cost.ToString(), Mathf.RoundToInt(11 * k), new Color(0.85f, 0.85f, 0.88f), TextAnchor.MiddleCenter, FontStyle.Bold);
            UIFactory.Stretch(origCostText.rectTransform);
            origCostText.horizontalOverflow = HorizontalWrapMode.Overflow;
            origCostStrike = UIFactory.Image(bg.transform, "Strike", new Color(1f, 0.35f, 0.35f), null);
            UIFactory.Center(origCostStrike.rectTransform, 13 * k, Mathf.Max(1.5f, 1.6f * k));
            origCostStrike.rectTransform.localRotation = Quaternion.Euler(0, 0, 18f);
            origCostBadge.gameObject.SetActive(false);
        }

        /// <summary>L3 色要求ピップ（コスト円の下）。</summary>
        void BuildRequirementPips(float k)
        {
            if (Def.Cost <= 0) return;
            bool anyTwo;
            var pips = RequirementPips(Def, out anyTwo);
            pipRow = UIFactory.Rect(Body, "ColorPips");
            pipRow.anchorMin = pipRow.anchorMax = new Vector2(0, 1); pipRow.pivot = new Vector2(0, 0.5f);
            pipRow.anchoredPosition = new Vector2(3 * k, -37 * k);
            pipRow.sizeDelta = new Vector2(pips.Count * 13 * k, 12 * k);
            for (int i = 0; i < pips.Count; i++)
            {
                var c = pips[i];
                Color fill = c == CardColor.Neutral ? (anyTwo ? new Color(0.55f, 0.56f, 0.60f) : SilverPip) : Palette.Of(c);
                var pip = UIFactory.Image(pipRow, "Pip_" + i + "_" + c, fill, SpriteFactory.Circle);
                var prt = pip.rectTransform;
                prt.anchorMin = prt.anchorMax = new Vector2(0, 0.5f); prt.pivot = new Vector2(0, 0.5f);
                prt.sizeDelta = new Vector2(11 * k, 11 * k); prt.anchoredPosition = new Vector2(i * 13 * k, 0);
                UIFactory.AddOutline(pip, anyTwo ? Color.white : Color.black, 1f);
                if (anyTwo)
                {
                    var t = UIFactory.Text(pip.transform, "Any", "任", Mathf.Max(7, Mathf.RoundToInt(8 * k)), Color.white, TextAnchor.MiddleCenter, FontStyle.Bold);
                    UIFactory.Stretch(t.rectTransform); t.horizontalOverflow = HorizontalWrapMode.Overflow;
                }
                else if (c != CardColor.Neutral)
                {
                    var tex = CardArtProvider.ColorIcon(c);
                    if (tex != null)
                    {
                        var r = UIFactory.Raw(pip.transform, "Icon", tex, Color.white);
                        UIFactory.Center(r.rectTransform, 8 * k, 8 * k);
                    }
                }
            }
        }

        /// <summary>L5 キーワードチップの行（y はカード上端を 0 とする割合）。</summary>
        RectTransform BuildChips(System.Collections.Generic.List<Keyword> keywords, float k, float y0, float y1)
        {
            var row = UIFactory.Rect(Body, "KeywordChips");
            Frac(row, 0.05f, y0, 0.95f, y1);
            var hl = row.gameObject.AddComponent<HorizontalLayoutGroup>();
            hl.childAlignment = TextAnchor.MiddleCenter;
            hl.spacing = 3 * k;
            hl.childControlWidth = false; hl.childControlHeight = false;
            hl.childForceExpandWidth = false; hl.childForceExpandHeight = false;
            int fs = Mathf.Max(8, Mathf.RoundToInt(10 * k));
            float chipH = Mathf.Max(12, 15 * k);
            foreach (var kw in keywords)
            {
                string label = Rules.KeywordNames(kw);
                var chip = UIFactory.Image(row, "Chip_" + kw, new Color(0.10f, 0.11f, 0.16f, 0.92f), SpriteFactory.Rounded, Mode == CardViewMode.Detail);
                float cw = UIFactory.EstimateWidth(label, fs) + 10 * k;
                chip.rectTransform.sizeDelta = new Vector2(cw, chipH);
                var le = chip.gameObject.AddComponent<LayoutElement>(); le.preferredWidth = cw; le.preferredHeight = chipH;
                UIFactory.AddOutline(chip, Palette.Accent, 1f);
                var t = UIFactory.Text(chip.transform, "T", label, fs, Palette.Accent, TextAnchor.MiddleCenter, FontStyle.Bold);
                UIFactory.Stretch(t.rectTransform);
                t.horizontalOverflow = HorizontalWrapMode.Overflow;
                if (Mode == CardViewMode.Detail)
                {
                    var kc = chip.gameObject.AddComponent<KeywordChip>();
                    kc.Keyword = kw;
                    kc.Hover = OnChipHover;
                }
            }
            return row;
        }

        void OnChipHover(KeywordChip chip, bool on)
        {
            if (tooltip == null) return;
            tooltip.gameObject.SetActive(on);
            if (!on) return;
            tooltipText.text = Rules.KeywordGlossary(chip.Keyword);
            PlaceTooltip((RectTransform)chip.transform);
        }

        const float TipPad = 14f, TipGap = 16f, TipMargin = 8f;
        const int TipSortingOrder = 100;

        /// <summary>用語説明をカードの右隣（入らなければ左隣）に置く。</summary>
        void PlaceTooltip(RectTransform chip)
        {
            // overrideSorting は表示中でないと効かないので、出すたびに設定する
            tooltipCanvas.overrideSorting = true;
            tooltipCanvas.sortingOrder = TipSortingOrder;
            var screen = (RectTransform)Root.GetComponentInParent<Canvas>().rootCanvas.transform;
            LayoutBox card = BoxIn(screen, Body), chipBox = BoxIn(screen, chip);
            float w = Mathf.Clamp(card.W * 0.9f, 300f, 480f);
            int fs = tooltipText.resizeTextMaxSize;
            int perLine = Mathf.Max(1, Mathf.FloorToInt((w - 2 * TipPad) / fs));
            int lines = Mathf.CeilToInt(UIFactory.EstimateWidth(tooltipText.text, fs) / (perLine * fs));
            float h = lines * fs * 1.5f + 2 * TipPad;
            TooltipBox = TooltipLayout.BesideCard(card, chipBox.CenterY, w, h, screen.rect.width, screen.rect.height, TipGap, TipMargin);
            TooltipClear = !TooltipBox.Overlaps(card) && new LayoutBox(0, 0, screen.rect.width, screen.rect.height).Contains(TooltipBox);
            tooltip.sizeDelta = new Vector2(TooltipBox.W, TooltipBox.H);
            tooltip.anchoredPosition = new Vector2(TooltipBox.X - card.X, card.Y - TooltipBox.Y);
        }

        /// <summary>rt の矩形を screen の左上原点の座標で返す。</summary>
        static LayoutBox BoxIn(RectTransform screen, RectTransform rt)
        {
            var c = new Vector3[4];
            rt.GetWorldCorners(c); // 左下・左上・右上・右下
            Vector3 tl = screen.InverseTransformPoint(c[1]), br = screen.InverseTransformPoint(c[3]);
            var r = screen.rect;
            return new LayoutBox(tl.x - r.xMin, r.yMax - tl.y, br.x - tl.x, tl.y - br.y);
        }

        /// <summary>最後に出した用語説明の位置（画面の左上原点。AutoTest 用）。</summary>
        public LayoutBox TooltipBox { get; private set; }
        /// <summary>最後に出した用語説明が、カードに重ならず画面内に収まっているか（AutoTest 用）。</summary>
        public bool TooltipClear { get; private set; }

        /// <summary>用語説明を消す（AutoTest 用）。</summary>
        public void TestHideTooltip() { OnChipHover(null, false); }

        /// <summary>先頭のキーワードの札にマウスを乗せたのと同じ表示にする（AutoTest 用。札が無ければ false）。</summary>
        public bool TestShowTooltip()
        {
            var chip = GetComponentInChildren<KeywordChip>();
            if (chip == null || tooltip == null) return false;
            Canvas.ForceUpdateCanvases(); // 札の並びを確定させてから位置を測る
            OnChipHover(chip, true);
            return tooltip.gameObject.activeInHierarchy;
        }

        /// <summary>手札表示用：1 行の文字数 perLine で maxLines 行に収まるよう切り詰め、省略したら「…」を付ける。</summary>
        public static string TruncateLines(string text, int perLine, int maxLines)
        {
            if (string.IsNullOrEmpty(text) || perLine <= 0) return text ?? "";
            var sb = new System.Text.StringBuilder();
            int lines = 0;
            var paras = text.Split('\n');
            for (int i = 0; i < paras.Length; i++)
            {
                string p = paras[i];
                int need = Mathf.Max(1, Mathf.CeilToInt(p.Length / (float)perLine));
                if (lines + need <= maxLines)
                {
                    if (i > 0) sb.Append('\n');
                    sb.Append(p);
                    lines += need;
                    continue;
                }
                int room = (maxLines - lines) * perLine - 1;
                if (room > 0) { if (i > 0) sb.Append('\n'); sb.Append(p.Substring(0, Mathf.Min(room, p.Length))); }
                sb.Append('…');
                return sb.ToString();
            }
            return sb.ToString();
        }

        /// <summary>タイプ行：種別／属性（表示順 火・水・風・土・光・闇・無）／勢力／種族。</summary>
        string TypeLine()
        {
            var sb = new System.Text.StringBuilder();
            sb.Append(Def.Type == CardType.Unit ? "ユニット" : "スペル");
            sb.Append("／");
            bool first = true;
            foreach (var c in Rules.ColorOrder)
            {
                if (!Def.HasColor(c)) continue;
                if (!first) sb.Append("・");
                sb.Append(Rules.ColorName(c));
                first = false;
            }
            if (Def.Factions.Count > 0)
            {
                sb.Append("／");
                for (int i = 0; i < Def.Factions.Count; i++)
                {
                    if (i > 0) sb.Append("・");
                    sb.Append(Rules.FactionName(Def.Factions[i]));
                }
            }
            var race = Rules.RaceName(Def.Race);
            if (race.Length > 0) sb.Append("／").Append(race);
            return sb.ToString();
        }

        // ------------------------------------------------------------------ L8 レアリティ表示

        /// <summary>枠素材の名前帯・文字欄（クリーム色）の上の文字色。</summary>
        static readonly Color NameOnArtColor = new Color(0.20f, 0.12f, 0.08f);
        static readonly Color TypeOnArtColor = new Color(0.36f, 0.24f, 0.14f);

        /// <summary>ジェムの色（選択ロジックの GemTint → 表示色）。</summary>
        static Color GemColor(GemTint t)
        {
            switch (t)
            {
                case GemTint.Green: return new Color(0.30f, 0.80f, 0.40f);
                case GemTint.Blue: return new Color(0.30f, 0.55f, 0.95f);
                case GemTint.Purple: return new Color(0.70f, 0.40f, 0.95f);
                case GemTint.Rainbow: return RarityBaseColor(Rarity.UR);
                default: return RarityBaseColor(Rarity.N);
            }
        }

        static Color RarityBaseColor(Rarity r)
        {
            switch (r)
            {
                case Rarity.R: return new Color(0.78f, 0.80f, 0.85f);        // 銀
                case Rarity.SR: return new Color(0.95f, 0.76f, 0.25f);       // 金
                case Rarity.SSR: return new Color(0.85f, 0.45f, 0.95f);      // 虹（アニメーションで変化）
                case Rarity.UR: return new Color(0.45f, 0.95f, 0.85f);       // オーロラ（アニメーションで変化）
                default: return new Color(0.55f, 0.55f, 0.58f);              // N: 灰
            }
        }

        /// <summary>枠装飾の段階。N は属性色の通常枠のまま（縁取りなし）。</summary>
        void BuildRarityTrim(float k)
        {
            if (rarityStyle.Trim == RarityTrim.None) return;
            rarityTrim = UIFactory.Image(Body, "RarityTrim", RarityBaseColor(Def.Rarity), SpriteFactory.Rounded);
            float inset = (rarityStyle.Trim >= RarityTrim.Rainbow ? 4.5f : 3f) * k;
            UIFactory.Stretch(rarityTrim.rectTransform, -inset, -inset, -inset, -inset);
            rarityTrim.raycastTarget = false;
            if (rarityStyle.Motif)
            {
                // 装飾モチーフ：四隅の菱形
                rarityMotifs = new Image[4];
                var corners = new[] { new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, 0), new Vector2(1, 0) };
                for (int i = 0; i < 4; i++)
                {
                    var m = UIFactory.Image(Body, "RarityMotif" + i, RarityBaseColor(Rarity.UR), SpriteFactory.Rounded);
                    var mrt = m.rectTransform;
                    mrt.anchorMin = mrt.anchorMax = corners[i]; mrt.pivot = new Vector2(0.5f, 0.5f);
                    mrt.sizeDelta = new Vector2(11 * k, 11 * k);
                    mrt.localRotation = Quaternion.Euler(0, 0, 45f);
                    m.raycastTarget = false;
                    rarityMotifs[i] = m;
                }
            }
        }

        /// <summary>レアリティジェム（色と形で段階を示す）とレアリティ文字。</summary>
        void BuildRarityGem(float k)
        {
            gemRoot = UIFactory.Rect(Body, "RarityGem");
            var grt = gemRoot;
            grt.anchorMin = grt.anchorMax = new Vector2(1, 1); grt.pivot = new Vector2(0.5f, 0.5f);
            grt.anchoredPosition = new Vector2(-36 * k, -13 * k);
            if (artFrame)
            {
                // 枠素材では名前帯が右端まであるので、ジェムとレアリティ文字は下辺の中央（攻撃力と体力の間）に置く
                grt.anchorMin = grt.anchorMax = new Vector2(0.5f, 0);
                grt.anchoredPosition = new Vector2(-9 * k, 9 * k);
            }
            grt.sizeDelta = new Vector2(16 * k, 16 * k);
            var col = GemColor(rarityStyle.Tint);
            if (rarityStyle.UseGemArt)
            {
                // 素材のジェム（Resources/Graphics/rarity_*.png）。裁定待ちのため既定では使わない（GraphicsProvider.UseRarityGemArt）
                var gt = GraphicsProvider.Get(rarityStyle.GemKey);
                var g = UIFactory.Raw(gemRoot, "GemArt", gt, Color.white);
                UIFactory.Center(g.rectTransform, 18 * k, 18 * k);
            }
            else switch (rarityStyle.Shape)
            {
                case GemShape.Circle:
                    {
                        var g = UIFactory.Image(gemRoot, "Gem", col, SpriteFactory.Circle);
                        UIFactory.Center(g.rectTransform, 9 * k, 9 * k);
                        g.raycastTarget = false;
                    }
                    break;
                case GemShape.Diamond:
                    {
                        var g = UIFactory.Image(gemRoot, "Gem", col, SpriteFactory.Rounded);
                        UIFactory.Center(g.rectTransform, 11 * k, 11 * k);
                        g.rectTransform.localRotation = Quaternion.Euler(0, 0, 45f); // 菱形
                        g.raycastTarget = false;
                    }
                    break;
                case GemShape.Hexagon:
                    {
                        var g = UIFactory.Image(gemRoot, "Gem", col, SpriteFactory.Circle);
                        UIFactory.Center(g.rectTransform, 13 * k, 13 * k);
                        UIFactory.AddOutline(g, Color.white, 1.2f); // 六角の近似（円＋縁取り）
                        g.raycastTarget = false;
                    }
                    break;
                case GemShape.Star:
                    {
                        // 星型の近似：45度ずらした2枚の四角
                        for (int i = 0; i < 2; i++)
                        {
                            var g = UIFactory.Image(gemRoot, "Gem" + i, col, SpriteFactory.Rounded);
                            UIFactory.Center(g.rectTransform, 12 * k, 12 * k);
                            g.rectTransform.localRotation = Quaternion.Euler(0, 0, i * 45f);
                            g.raycastTarget = false;
                        }
                    }
                    break;
                case GemShape.Crown:
                    {
                        // 王冠型の近似：中央の菱形＋左右の小菱形
                        var center = UIFactory.Image(gemRoot, "GemC", col, SpriteFactory.Rounded);
                        UIFactory.Center(center.rectTransform, 12 * k, 12 * k, 0, 2 * k);
                        center.rectTransform.localRotation = Quaternion.Euler(0, 0, 45f);
                        center.raycastTarget = false;
                        foreach (var dx in new[] { -8f, 8f })
                        {
                            var side = UIFactory.Image(gemRoot, "GemS", col, SpriteFactory.Rounded);
                            UIFactory.Center(side.rectTransform, 7 * k, 7 * k, dx * k, -2 * k);
                            side.rectTransform.localRotation = Quaternion.Euler(0, 0, 45f);
                            side.raycastTarget = false;
                        }
                    }
                    break;
            }
            rarityText = UIFactory.Text(Body, "RarityText", rarityStyle.Label, Mathf.RoundToInt(10 * k), RarityBaseColor(Def.Rarity), TextAnchor.MiddleRight, FontStyle.Bold);
            var rrt = rarityText.rectTransform;
            rrt.anchorMin = rrt.anchorMax = new Vector2(1, 1); rrt.pivot = new Vector2(1f, 0.5f);
            rrt.anchoredPosition = new Vector2(-46 * k, -13 * k);
            if (artFrame)
            {
                rrt.anchorMin = rrt.anchorMax = new Vector2(0.5f, 0); rrt.pivot = new Vector2(0f, 0.5f);
                rrt.anchoredPosition = new Vector2(1 * k, 9 * k);
                rarityText.alignment = TextAnchor.MiddleLeft;
            }
            rrt.sizeDelta = new Vector2(30 * k, 14 * k);
            rarityText.horizontalOverflow = HorizontalWrapMode.Overflow;
            UIFactory.AddOutline(rarityText, Color.black, 1f);
        }

        /// <summary>SR以上で名前文字にグラデーションを付ける（SR=金、SSR/UR=虹）。</summary>
        void ApplyNameRarityColor()
        {
            if (!rarityStyle.NameGradient || nameText == null) return;
            nameText.supportRichText = true;
            var sb = new System.Text.StringBuilder();
            string name = Def.Name;
            for (int i = 0; i < name.Length; i++)
            {
                float t = name.Length <= 1 ? 0f : (float)i / (name.Length - 1);
                Color c = Def.Rarity == Rarity.SR
                    ? Color.Lerp(new Color(1f, 0.85f, 0.35f), new Color(1f, 0.65f, 0.15f), t)
                    : Color.HSVToRGB(t * 0.85f, 0.55f, 1f);
                sb.Append("<color=#").Append(ColorUtility.ToHtmlStringRGB(c)).Append('>').Append(name[i]).Append("</color>");
            }
            nameText.text = sb.ToString();
        }

        /// <summary>
        /// バトルゾーンのユニット状態を反映する。数値は常に実効値を大きく見せ、元値との差は色とバッジで示す
        /// （修正後の値は上昇＝緑・低下＝赤。ダメージを受けていれば体力を赤で表示し、体力の脇に −N バッジを重ねる）。
        /// 詳細表示では効果テキストの下に修正内訳を出す。
        /// </summary>
        public void SetUnitState(MirrorCard m)
        {
            if (Def == null || Def.Type != CardType.Unit || atkText == null || m == null) return;
            atkText.text = m.Atk.ToString();
            hpText.text = m.Health.ToString();
            atkText.color = m.Atk > Def.Atk ? UpColor : (m.Atk < Def.Atk ? DownColor : Color.white);
            int damage = Mathf.Max(0, m.MaxHp - m.Health);
            if (damage > 0)
            {
                hpText.color = DownColor;
                hpCircle.color = new Color(0.32f, 0.05f, 0.07f);
            }
            else
            {
                hpText.color = m.MaxHp > Def.Hp ? UpColor : (m.MaxHp < Def.Hp ? DownColor : Color.white);
                hpCircle.color = Palette.HpColor;
            }
            if (damageBadge != null)
            {
                damageBadge.gameObject.SetActive(damage > 0);
                damageText.text = "−" + damage;
            }
            if (Mode == CardViewMode.Battle)
            {
                if (m.Tapped)
                {
                    dim.enabled = true;
                    Body.localRotation = Quaternion.Euler(0, 0, -8f);
                    statusText.text = "タップ";
                }
                else
                {
                    dim.enabled = false;
                    Body.localRotation = Quaternion.identity;
                    statusText.text = m.Sick ? "召喚酔い" : "";
                }
            }
            SetStateIcons(m);
            if (rulesText != null && Mode != CardViewMode.Hand) rulesText.text = baseRulesText + ModifierBreakdown(m);
        }

        /// <summary>修正内訳（詳細表示用）。修正もダメージもなければ空。</summary>
        string ModifierBreakdown(MirrorCard m)
        {
            int da = m.Atk - Def.Atk, dh = m.MaxHp - Def.Hp, damage = Mathf.Max(0, m.MaxHp - m.Health);
            string dur = Rules.DurationBreakdown(m.TurnEndAtk, m.TurnEndHp, m.NextTurnAtk, m.NextTurnHp, m.Protection, m.Stealth, m.Evasion, m.GrantedReduction);
            if (da == 0 && dh == 0 && damage == 0 && dur.Length == 0) return "";
            var sb = new System.Text.StringBuilder();
            if (da != 0 || dh != 0 || damage != 0)
            {
                sb.Append(baseRulesText.Length > 0 ? "\n" : "").Append("【修正】元 ").Append(Def.Atk).Append('/').Append(Def.Hp);
                if (da != 0 || dh != 0) sb.Append("　修正 ").Append(da >= 0 ? "+" : "").Append(da).Append('/').Append(dh >= 0 ? "+" : "").Append(dh);
                if (damage > 0) sb.Append("　ダメージ ").Append(damage);
                sb.Append("　→ 現在 ").Append(m.Atk).Append('/').Append(m.Health);
            }
            // MC-20261216-07: 持続区分（ターン終了まで／次の自ターン開始まで）
            if (dur.Length > 0) sb.Append(sb.Length > 0 || baseRulesText.Length > 0 ? "\n" : "").Append("【持続】").Append(dur);
            return sb.ToString();
        }

        /// <summary>
        /// 実効コストを表示する。軽減時は実効値を大きく（緑）、元コストを小さく取り消し線で併記する（接触 −1 など）。
        /// 増加時は赤。手札表示で使う。
        /// </summary>
        public void SetCostState(int effectiveCost)
        {
            if (costText == null || Def == null) return;
            costText.text = effectiveCost.ToString();
            costText.color = effectiveCost < Def.Cost ? new Color(0.55f, 1f, 0.55f)
                : effectiveCost > Def.Cost ? new Color(1f, 0.6f, 0.6f) : Color.white;
            if (costCircle != null)
                costCircle.color = effectiveCost < Def.Cost ? new Color(0.15f, 0.6f, 0.3f) : Palette.CostColor;
            if (origCostBadge != null) origCostBadge.gameObject.SetActive(effectiveCost != Def.Cost);
        }

        /// <summary>選べない対象の減光（攻撃誘引で選べない相手など）。タップの減光とは独立に重ねる。</summary>
        public void SetUnselectable(bool on)
        {
            if (dimOverlay != null) dimOverlay.enabled = on;
        }

        /// <summary>キーワード・状態アイコン層を更新する（付与中の保護・隠匿・回避・軽減・遅延・追加行動）。</summary>
        public void SetStateIcons(MirrorCard m)
        {
            if (stateText == null || m == null) return;
            var parts = new System.Collections.Generic.List<string>();
            if (m.Protection) parts.Add("保護");
            if (m.Stealth) parts.Add("隠匿");
            if (m.Evasion > 0) parts.Add("回避" + (m.Evasion > 1 ? "×" + m.Evasion : ""));
            if (m.GrantedReduction > 0) parts.Add("軽減" + m.GrantedReduction);
            if (m.Delayed) parts.Add("遅延");
            if (m.ExtraAction) parts.Add("追加行動");
            // MC-20261216-07: 一時修正の持続区分（ターン終了までに消える／次の自ターン開始まで残る）
            if (m.HasTurnEndMod) parts.Add(Rules.StatDelta(m.TurnEndAtk, m.TurnEndHp) + "ターン中");
            if (m.HasNextTurnMod) parts.Add(Rules.StatDelta(m.NextTurnAtk, m.NextTurnHp) + "次の自ターンまで");
            stateText.text = string.Join("・", parts.ToArray());
            stateText.gameObject.SetActive(parts.Count > 0);
        }

        /// <summary>エネルギーゾーンでの表示（チャージ属性の枠色とタップ状態）。</summary>
        public void SetEnergyState(MirrorCard m)
        {
            if (m == null) return;
            if (frame != null) frame.color = Palette.Dark(m.ChargeColor);
            if (dim != null) dim.enabled = m.Tapped;
            SetMarker(m.Tapped ? "タップ" : Rules.ColorName(m.ChargeColor) + "エネルギー", true);
        }

        Image stackBadge;          // 盤面の同名スタックの体数バッジ（×N）
        Text stackText;

        /// <summary>
        /// 盤面の同名スタック表示：このビューがまとめて表している体数。2 以上で左上に「×N」バッジを出す（1 以下は消す）。
        /// 個体はエンジン側で別々のまま。View が同一状態の個体を 1 枚に圧縮して見せるだけ。
        /// </summary>
        public int StackCount { get; private set; } = 1;

        public void SetStackCount(int n)
        {
            StackCount = Mathf.Max(1, n);
            if (stackBadge == null)
            {
                if (n <= 1) return;
                float k = Root.rect.height > 0 ? Root.rect.height / 210f : 185f / 210f;
                stackBadge = UIFactory.Image(Body, "StackBadge", new Color(0.10f, 0.10f, 0.14f, 0.95f), SpriteFactory.Rounded);
                var rt = stackBadge.rectTransform;
                rt.anchorMin = rt.anchorMax = new Vector2(0, 1); rt.pivot = new Vector2(0, 1);
                rt.sizeDelta = new Vector2(44 * k, 26 * k); rt.anchoredPosition = new Vector2(-6 * k, -40 * k);
                UIFactory.AddOutline(stackBadge, Palette.Accent, 1.5f);
                stackText = UIFactory.Text(stackBadge.transform, "StackText", "", Mathf.RoundToInt(18 * k), Color.white, TextAnchor.MiddleCenter, FontStyle.Bold);
                UIFactory.Stretch(stackText.rectTransform);
                stackText.horizontalOverflow = HorizontalWrapMode.Overflow;
                stackBadge.raycastTarget = false; stackText.raycastTarget = false;
            }
            stackBadge.gameObject.SetActive(n > 1);
            stackText.text = "×" + n;
            stackBadge.transform.SetAsLastSibling();
        }

        /// <summary>マーカー層の重ね表示（残響生成済み等）。label が null なら消す。</summary>
        public void SetMarker(string label, bool on = true)
        {
            if (markerBg == null) return;
            markerBg.gameObject.SetActive(on && !string.IsNullOrEmpty(label));
            if (markerText != null) markerText.text = label ?? "";
        }

        public void SetDim(bool on, string label = null)
        {
            if (dim != null) dim.enabled = on;
            if (statusText != null && label != null) statusText.text = label;
        }

        public void SetGlow(bool on, Color c, bool pulse = false)
        {
            if (glow == null) return;
            glow.enabled = on;
            glowColor = c;
            glow.color = c;
            glowPulse = pulse;
        }

        void Update()
        {
            if (glow != null && glow.enabled && glowPulse)
            {
                float a = 0.55f + 0.45f * Mathf.Sin(Time.unscaledTime * 6f);
                glow.color = new Color(glowColor.r, glowColor.g, glowColor.b, a);
            }
            // L8: SSR の虹色箔押しと UR のオーロラ箔、ホログラム光沢のアニメーション
            if (Def != null && Def.Rarity >= Rarity.SSR)
            {
                float hue = Mathf.Repeat(Time.unscaledTime * 0.12f, 1f);
                var c = Color.HSVToRGB(hue, 0.45f, 1f);
                if (rarityTrim != null) rarityTrim.color = c;
                if (rarityMotifs != null) foreach (var m in rarityMotifs) if (m != null) m.color = c;
                if (rarityText != null) rarityText.color = c;
            }
            if (artSheen != null)
            {
                float a = 0.10f + 0.08f * (0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 2.2f));
                artSheen.color = new Color(1f, 1f, 1f, a);
            }
            if (frameSheen != null)
            {
                float a = 0.05f + 0.04f * (0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 1.7f + 1f));
                frameSheen.color = new Color(1f, 1f, 1f, a);
            }
        }

        public void OnPointerClick(PointerEventData e) { if (Clicked != null) Clicked(this, e); }
        public void OnPointerEnter(PointerEventData e) { if (HoverEnter != null) HoverEnter(this); }
        public void OnPointerExit(PointerEventData e) { if (HoverExit != null) HoverExit(this); }
    }
}
