using System;
using EnergyCharge.Core;
using EnergyCharge.Core.Presentation;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace EnergyCharge.View
{
    public enum CardViewMode { Full, Battle, Back }

    /// <summary>カード 1 枚の見た目。レイアウト要素（ルート）とは別に Body を持ち、Body は自由に動かせる。
    /// MC-20261214-01: カード表示は一枚絵に焼き込まず、レイヤー（枠／イラスト／コスト／ステータス／名前／
    /// 効果テキスト／属性・勢力・種族／キーワード・状態アイコン／マーカー）を独立に組み立てる。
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

        Image glow, frame, dim;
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

        // L8 レアリティ表示（枠装飾・ジェム・レアリティ文字・名前文字色・ホログラム光沢）
        Image rarityTrim;          // 枠の縁取り（R=銀、SR=金、SSR=虹、UR=オーロラ）
        Image[] rarityMotifs;      // UR の角装飾モチーフ
        RectTransform gemRoot;     // レアリティジェム（色と形で段階を示す）
        Text rarityText;           // レアリティ文字（N/R/SR/SSR/UR）
        Image artSheen;            // イラストのホログラム光沢（SR以上）
        Image frameSheen;          // 枠全体の光沢（SSR以上）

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

        void Build(float w, float h)
        {
            Body = UIFactory.Rect(Root, "Body");
            UIFactory.Stretch(Body);
            float k = h / 210f;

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

            var col = Def.Color;
            scaleK = k;
            // L8: レアリティの縁取り（属性色の枠の外側に重ねる。属性色とは競合しない）
            BuildRarityTrim(k);
            // 枠レイヤー：属性別フレーム絵（Resources/CardArt/frame_<属性>）があれば差し替える。なければ属性色の枠で代用する。
            frame = UIFactory.Image(Body, "Frame", Palette.Dark(col), SpriteFactory.Rounded);
            UIFactory.Stretch(frame.rectTransform);
            UIFactory.AddOutline(frame, Palette.Of(col), 2f);
            var frameTex = CardArtProvider.FrameTexture(col);
            if (frameTex != null)
            {
                frameArt = UIFactory.Raw(Body, "FrameArt", frameTex, Color.white);
                UIFactory.Stretch(frameArt.rectTransform);
            }

            bool full = Mode == CardViewMode.Full;
            float artBottom = full ? 0.52f : 0.78f;

            var artBg = UIFactory.Image(Body, "ArtBg", Palette.Of(col), SpriteFactory.Gradient);
            Frac(artBg.rectTransform, 0.06f, full ? 0.15f : 0.17f, 0.94f, artBottom);
            artBg.color = Color.Lerp(Palette.Of(col), Color.black, 0.45f);

            var tex2 = CardArtProvider.Get(Def.ArtKey);
            if (tex2 != null)
            {
                var window = UIFactory.Rect(Body, "ArtWindow");
                Frac(window, 0.06f, full ? 0.15f : 0.17f, 0.94f, artBottom);
                art = UIFactory.Raw(window, "Art", tex2, Palette.Light(col));
                var fit = art.gameObject.AddComponent<AspectRatioFitter>();
                fit.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
                fit.aspectRatio = 1f;
            }

            // L8: ホログラム光沢（SR以上はイラスト、SSR以上は枠全体にも）
            if (Def.Rarity >= Rarity.SR)
            {
                artSheen = UIFactory.Image(Body, "ArtSheen", new Color(1f, 1f, 1f, 0.16f), SpriteFactory.Gradient);
                Frac(artSheen.rectTransform, 0.06f, full ? 0.15f : 0.17f, 0.94f, artBottom);
                artSheen.raycastTarget = false;
            }
            if (Def.Rarity >= Rarity.SSR)
            {
                frameSheen = UIFactory.Image(Body, "FrameSheen", new Color(1f, 1f, 1f, 0.08f), SpriteFactory.Gradient);
                UIFactory.Stretch(frameSheen.rectTransform);
                frameSheen.raycastTarget = false;
            }

            // 名前
            var plate = UIFactory.Image(Body, "NamePlate", new Color(0, 0, 0, 0.55f), SpriteFactory.Rounded);
            Frac(plate.rectTransform, 0.04f, 0.025f, 0.96f, full ? 0.14f : 0.16f);
            nameText = UIFactory.Text(plate.transform, "Name", Def.Name, Mathf.RoundToInt((full ? 15 : 14) * k), Palette.Text);
            UIFactory.Stretch(nameText.rectTransform, 22 * k, 0, 46 * k, 0);
            nameText.resizeTextForBestFit = true; nameText.resizeTextMinSize = 8; nameText.resizeTextMaxSize = Mathf.RoundToInt((full ? 15 : 14) * k);
            nameText.horizontalOverflow = HorizontalWrapMode.Overflow;
            ApplyNameRarityColor();

            // L8: レアリティジェム＋文字（名前バー右端。属性アイコンの左隣）
            BuildRarityGem(k);

            // コスト
            var cost = UIFactory.Image(Body, "Cost", Palette.CostColor, SpriteFactory.Circle);
            costCircle = cost;
            var crt = cost.rectTransform;
            crt.anchorMin = crt.anchorMax = new Vector2(0, 1); crt.pivot = new Vector2(0.5f, 0.5f);
            crt.sizeDelta = new Vector2(34 * k, 34 * k); crt.anchoredPosition = new Vector2(10 * k, -10 * k);
            UIFactory.AddOutline(cost, Color.white, 1.5f);
            costText = UIFactory.Text(cost.transform, "CostText", Def.Cost.ToString(), Mathf.RoundToInt(20 * k), Color.white, TextAnchor.MiddleCenter, FontStyle.Bold);
            UIFactory.Stretch(costText.rectTransform);
            costText.horizontalOverflow = HorizontalWrapMode.Overflow;

            // 属性アイコン（右上。色だけで属性を示さない: v0.8 review_C C-2）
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

            // 複合属性の副属性アイコン（主アイコンの下に、表示順 火・水・風・土・光・闇・無 で並べる）
            if (Def.IsMultiColor)
            {
                subIconRow = UIFactory.Rect(Body, "SubColorIcons");
                var srt = subIconRow;
                srt.anchorMin = srt.anchorMax = new Vector2(1, 1); srt.pivot = new Vector2(1, 1);
                srt.anchoredPosition = new Vector2(-2 * k, -30 * k);
                int n = 0;
                foreach (var c in Rules.ColorOrder)
                {
                    if (c == col || !Def.HasColor(c)) continue;
                    var bg = UIFactory.Image(subIconRow, "SubIcon_" + c, Palette.Dark(c), SpriteFactory.Circle);
                    var brt = bg.rectTransform;
                    brt.anchorMin = brt.anchorMax = new Vector2(1, 1); brt.pivot = new Vector2(0.5f, 0.5f);
                    brt.sizeDelta = new Vector2(20 * k, 20 * k);
                    brt.anchoredPosition = new Vector2(-8 * k - n * 21 * k, -10 * k);
                    UIFactory.AddOutline(bg, Palette.Of(c), 1f);
                    var st = CardArtProvider.ColorIcon(c);
                    if (st != null)
                    {
                        var sr = UIFactory.Raw(bg.transform, "Icon", st, Palette.Light(c));
                        UIFactory.Center(sr.rectTransform, 15 * k, 15 * k);
                    }
                    n++;
                }
            }

            if (full)
            {
                typeText = UIFactory.Text(Body, "Type", TypeLine(), Mathf.RoundToInt(11 * k), Palette.Light(col));
                Frac(typeText.rectTransform, 0.06f, 0.52f, 0.94f, 0.60f);
                var box = UIFactory.Image(Body, "TextBox", new Color(0.95f, 0.93f, 0.88f, 0.93f), SpriteFactory.Rounded);
                Frac(box.rectTransform, 0.06f, 0.60f, 0.94f, Def.Type == CardType.Unit ? 0.86f : 0.95f);
                rulesText = UIFactory.Text(box.transform, "Rules", Def.RulesText, Mathf.RoundToInt(11 * k), new Color(0.12f, 0.12f, 0.14f), TextAnchor.UpperLeft);
                UIFactory.Stretch(rulesText.rectTransform, 5 * k, 4 * k, 5 * k, 3 * k);
                rulesText.resizeTextForBestFit = true; rulesText.resizeTextMinSize = 7; rulesText.resizeTextMaxSize = Mathf.RoundToInt(11 * k);
            }
            else
            {
                string kw = Rules.KeywordNames(Def.Keywords);
                bool hasEffect = Def.Effects.Count > 0;
                string sub = kw + (hasEffect ? (kw.Length > 0 ? "・" : "") + "効果" : "");
                if (sub.Length > 0)
                {
                    var kt = UIFactory.Text(Body, "Keywords", sub, Mathf.RoundToInt(12 * k), Palette.Accent, TextAnchor.MiddleCenter, FontStyle.Bold);
                    Frac(kt.rectTransform, 0.04f, 0.66f, 0.96f, 0.78f);
                    UIFactory.AddOutline(kt, Color.black, 1.2f);
                }
            }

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
            }

            dim = UIFactory.Image(Body, "Dim", new Color(0, 0, 0, 0.45f), SpriteFactory.Rounded);
            UIFactory.Stretch(dim.rectTransform); dim.enabled = false;

            statusText = UIFactory.Text(Body, "Status", "", Mathf.RoundToInt(15 * k), Color.white, TextAnchor.MiddleCenter, FontStyle.Bold);
            Frac(statusText.rectTransform, 0f, 0.40f, 1f, 0.58f);
            UIFactory.AddOutline(statusText, Color.black, 1.5f);

            // キーワード・状態アイコン層（付与状態のバッジ。SetStateIcons で更新）
            stateText = UIFactory.Text(Body, "StateIcons", "", Mathf.RoundToInt(11 * k), Palette.Accent, TextAnchor.MiddleCenter, FontStyle.Bold);
            Frac(stateText.rectTransform, 0.04f, 0.60f, 0.96f, 0.70f);
            UIFactory.AddOutline(stateText, Color.black, 1.2f);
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
            if (Def.Rarity == Rarity.N) return;
            rarityTrim = UIFactory.Image(Body, "RarityTrim", RarityBaseColor(Def.Rarity), SpriteFactory.Rounded);
            float inset = (Def.Rarity >= Rarity.SSR ? 4.5f : 3f) * k;
            UIFactory.Stretch(rarityTrim.rectTransform, -inset, -inset, -inset, -inset);
            rarityTrim.raycastTarget = false;
            if (Def.Rarity == Rarity.UR)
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
            grt.sizeDelta = new Vector2(16 * k, 16 * k);
            var col = RarityBaseColor(Def.Rarity);
            switch (Def.Rarity)
            {
                case Rarity.N:
                    {
                        var g = UIFactory.Image(gemRoot, "Gem", col, SpriteFactory.Circle);
                        UIFactory.Center(g.rectTransform, 9 * k, 9 * k);
                        g.raycastTarget = false;
                    }
                    break;
                case Rarity.R:
                    {
                        var g = UIFactory.Image(gemRoot, "Gem", new Color(0.30f, 0.80f, 0.40f), SpriteFactory.Rounded);
                        UIFactory.Center(g.rectTransform, 11 * k, 11 * k);
                        g.rectTransform.localRotation = Quaternion.Euler(0, 0, 45f); // 菱形
                        g.raycastTarget = false;
                    }
                    break;
                case Rarity.SR:
                    {
                        var g = UIFactory.Image(gemRoot, "Gem", new Color(0.30f, 0.55f, 0.95f), SpriteFactory.Circle);
                        UIFactory.Center(g.rectTransform, 13 * k, 13 * k);
                        UIFactory.AddOutline(g, Color.white, 1.2f); // 六角の近似（円＋縁取り）
                        g.raycastTarget = false;
                    }
                    break;
                case Rarity.SSR:
                    {
                        // 星型の近似：45度ずらした2枚の四角
                        for (int i = 0; i < 2; i++)
                        {
                            var g = UIFactory.Image(gemRoot, "Gem" + i, new Color(0.70f, 0.40f, 0.95f), SpriteFactory.Rounded);
                            UIFactory.Center(g.rectTransform, 12 * k, 12 * k);
                            g.rectTransform.localRotation = Quaternion.Euler(0, 0, i * 45f);
                            g.raycastTarget = false;
                        }
                    }
                    break;
                case Rarity.UR:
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
            rarityText = UIFactory.Text(Body, "RarityText", Rules.RarityLabel(Def.Rarity), Mathf.RoundToInt(10 * k), col, TextAnchor.MiddleRight, FontStyle.Bold);
            var rrt = rarityText.rectTransform;
            rrt.anchorMin = rrt.anchorMax = new Vector2(1, 1); rrt.pivot = new Vector2(1f, 0.5f);
            rrt.anchoredPosition = new Vector2(-46 * k, -13 * k);
            rrt.sizeDelta = new Vector2(30 * k, 14 * k);
            rarityText.horizontalOverflow = HorizontalWrapMode.Overflow;
            UIFactory.AddOutline(rarityText, Color.black, 1f);
        }

        /// <summary>SR以上で名前文字にグラデーションを付ける（SR=金、SSR/UR=虹）。</summary>
        void ApplyNameRarityColor()
        {
            if (Def.Rarity < Rarity.SR || nameText == null) return;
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

        /// <summary>バトルゾーンのユニット状態を反映する。</summary>
        public void SetUnitState(MirrorCard m)
        {
            if (Def == null || Def.Type != CardType.Unit || atkText == null) return;
            atkText.text = m.Atk.ToString();
            hpText.text = m.Health.ToString();
            atkText.color = m.Atk > Def.Atk ? new Color(0.6f, 1f, 0.6f) : Color.white;
            hpText.color = m.Health < m.MaxHp ? new Color(1f, 0.75f, 0.75f) : (m.MaxHp > Def.Hp ? new Color(0.6f, 1f, 0.6f) : Color.white);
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
            SetStateIcons(m);
        }

        /// <summary>実効コストを表示する（軽減時は緑、増加時は赤）。手札表示で使う。</summary>
        public void SetCostState(int effectiveCost)
        {
            if (costText == null || Def == null) return;
            costText.text = effectiveCost.ToString();
            costText.color = effectiveCost < Def.Cost ? new Color(0.55f, 1f, 0.55f)
                : effectiveCost > Def.Cost ? new Color(1f, 0.6f, 0.6f) : Color.white;
            if (costCircle != null)
                costCircle.color = effectiveCost < Def.Cost ? new Color(0.15f, 0.6f, 0.3f) : Palette.CostColor;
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
