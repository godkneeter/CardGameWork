using System;
using EnergyCharge.Core;
using EnergyCharge.Core.Presentation;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace EnergyCharge.View
{
    public enum CardViewMode { Full, Battle, Back }

    /// <summary>カード 1 枚の見た目。レイアウト要素（ルート）とは別に Body を持ち、Body は自由に動かせる。</summary>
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
            frame = UIFactory.Image(Body, "Frame", Palette.Dark(col), SpriteFactory.Rounded);
            UIFactory.Stretch(frame.rectTransform);
            UIFactory.AddOutline(frame, Palette.Of(col), 2f);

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

            // 名前
            var plate = UIFactory.Image(Body, "NamePlate", new Color(0, 0, 0, 0.55f), SpriteFactory.Rounded);
            Frac(plate.rectTransform, 0.04f, 0.025f, 0.96f, full ? 0.14f : 0.16f);
            nameText = UIFactory.Text(plate.transform, "Name", Def.Name, Mathf.RoundToInt((full ? 15 : 14) * k), Palette.Text);
            UIFactory.Stretch(nameText.rectTransform, 22 * k, 0, 22 * k, 0);
            nameText.resizeTextForBestFit = true; nameText.resizeTextMinSize = 8; nameText.resizeTextMaxSize = Mathf.RoundToInt((full ? 15 : 14) * k);
            nameText.horizontalOverflow = HorizontalWrapMode.Overflow;

            // コスト
            var cost = UIFactory.Image(Body, "Cost", Palette.CostColor, SpriteFactory.Circle);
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

            if (full)
            {
                typeText = UIFactory.Text(Body, "Type", (Def.Type == CardType.Unit ? "ユニット" : "スペル") + "／" + Rules.ColorName(col), Mathf.RoundToInt(11 * k), Palette.Light(col));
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
        }

        public void OnPointerClick(PointerEventData e) { if (Clicked != null) Clicked(this, e); }
        public void OnPointerEnter(PointerEventData e) { if (HoverEnter != null) HoverEnter(this); }
        public void OnPointerExit(PointerEventData e) { if (HoverExit != null) HoverExit(this); }
    }
}
