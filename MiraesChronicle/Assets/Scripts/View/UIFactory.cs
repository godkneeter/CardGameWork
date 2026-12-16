using System;
using MiraesChronicle.Core;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace MiraesChronicle.View
{
    public static class Palette
    {
        public static readonly Color Bg = new Color(0.07f, 0.08f, 0.12f);
        public static readonly Color BoardTop = new Color(0.13f, 0.10f, 0.14f);
        public static readonly Color BoardBottom = new Color(0.09f, 0.13f, 0.16f);
        public static readonly Color Panel = new Color(0.12f, 0.14f, 0.20f, 0.95f);
        public static readonly Color PanelLight = new Color(0.20f, 0.23f, 0.31f, 0.95f);
        public static readonly Color Text = new Color(0.93f, 0.93f, 0.96f);
        public static readonly Color TextDim = new Color(0.65f, 0.67f, 0.74f);
        public static readonly Color Accent = new Color(1.0f, 0.78f, 0.25f);
        public static readonly Color Highlight = new Color(0.35f, 1.0f, 0.55f);
        public static readonly Color Target = new Color(1.0f, 0.35f, 0.30f);
        public static readonly Color Button = new Color(0.22f, 0.40f, 0.70f);
        public static readonly Color ButtonDisabled = new Color(0.25f, 0.26f, 0.30f);
        public static readonly Color Danger = new Color(0.75f, 0.22f, 0.22f);
        public static readonly Color AtkColor = new Color(0.95f, 0.62f, 0.15f);
        public static readonly Color HpColor = new Color(0.85f, 0.20f, 0.25f);
        public static readonly Color CostColor = new Color(0.20f, 0.45f, 0.95f);

        public static Color Of(CardColor c)
        {
            switch (c)
            {
                case CardColor.Fire: return new Color(0.88f, 0.30f, 0.20f);
                case CardColor.Water: return new Color(0.22f, 0.52f, 0.92f);
                case CardColor.Nature: return new Color(0.27f, 0.70f, 0.30f);
                case CardColor.Earth: return new Color(0.65f, 0.45f, 0.25f);   // 茶（v0.8）
                case CardColor.Light: return new Color(0.95f, 0.80f, 0.30f);
                case CardColor.Dark: return new Color(0.62f, 0.36f, 0.82f);    // 紫（v0.8。背景と同化しないよう少し明るく。review_C C-3）
                case CardColor.Neutral: return new Color(0.62f, 0.62f, 0.66f);
                default: return new Color(0.62f, 0.62f, 0.66f);
            }
        }

        /// <summary>カード枠・統計チップに使う暗い版。土・闇は背景と同化しないよう ×0.45、ほかは ×0.35（C-3）。</summary>
        public static Color Dark(CardColor c)
        {
            var k = Of(c);
            float m = (c == CardColor.Earth || c == CardColor.Dark) ? 0.45f : 0.35f;
            return new Color(k.r * m, k.g * m, k.b * m, 1f);
        }
        public static Color Light(CardColor c) { var k = Of(c); return Color.Lerp(k, Color.white, 0.45f); }
    }

    /// <summary>実行時に丸角・円のスプライトを生成する（ビルトインの UI スプライトに依存しない）。</summary>
    public static class SpriteFactory
    {
        static Sprite rounded, circle, gradient;

        public static Sprite Rounded
        {
            get
            {
                if (rounded == null) rounded = MakeRounded(64, 14);
                return rounded;
            }
        }

        public static Sprite Circle
        {
            get
            {
                if (circle == null) circle = MakeRounded(64, 32);
                return circle;
            }
        }

        /// <summary>上が明るく下が暗い縦グラデーション（白系、色は Image.color で乗算）。</summary>
        public static Sprite Gradient
        {
            get
            {
                if (gradient == null)
                {
                    var t = new Texture2D(4, 64, TextureFormat.RGBA32, false);
                    t.wrapMode = TextureWrapMode.Clamp;
                    for (int y = 0; y < 64; y++)
                    {
                        float v = Mathf.Lerp(0.55f, 1f, y / 63f);
                        for (int x = 0; x < 4; x++) t.SetPixel(x, y, new Color(v, v, v, 1));
                    }
                    t.Apply();
                    gradient = Sprite.Create(t, new Rect(0, 0, 4, 64), new Vector2(0.5f, 0.5f), 100);
                }
                return gradient;
            }
        }

        static Sprite diagonal;

        /// <summary>
        /// MC-20261215-02: 右下半分（左下→右上の対角線より下）だけ不透明な三角形（白。色は Image.color で乗算）。
        /// 複合属性の 2 色分割枠に使う（Image.Type は Simple で引き伸ばし、角の丸みは親の Mask で切る）。
        /// </summary>
        public static Sprite DiagonalLowerRight
        {
            get
            {
                if (diagonal == null)
                {
                    const int size = 64;
                    var t = new Texture2D(size, size, TextureFormat.RGBA32, false);
                    t.wrapMode = TextureWrapMode.Clamp;
                    t.filterMode = FilterMode.Bilinear;
                    for (int y = 0; y < size; y++)
                        for (int x = 0; x < size; x++)
                        {
                            // テクスチャの y は下が 0。x > y の側が右下（MC-20261215-10: 判定は Core の CardSkin に置き、dotnet でテストする）
                            float a = MiraesChronicle.Core.Presentation.CardSkin.SplitMaskAlpha(x, y, size);
                            t.SetPixel(x, y, new Color(1, 1, 1, a));
                        }
                    t.Apply();
                    diagonal = Sprite.Create(t, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100);
                }
                return diagonal;
            }
        }

        static Sprite MakeRounded(int size, int radius)
        {
            var t = new Texture2D(size, size, TextureFormat.RGBA32, false);
            t.wrapMode = TextureWrapMode.Clamp;
            t.filterMode = FilterMode.Bilinear;
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float dx = Mathf.Max(0, Mathf.Max(radius - x - 0.5f, x + 0.5f - (size - radius)));
                    float dy = Mathf.Max(0, Mathf.Max(radius - y - 0.5f, y + 0.5f - (size - radius)));
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = Mathf.Clamp01(radius - d + 0.5f);
                    if (radius * 2 >= size) // circle
                    {
                        float cx = x + 0.5f - size / 2f, cy = y + 0.5f - size / 2f;
                        a = Mathf.Clamp01(size / 2f - Mathf.Sqrt(cx * cx + cy * cy) + 0.5f);
                    }
                    t.SetPixel(x, y, new Color(1, 1, 1, a));
                }
            t.Apply();
            var border = radius * 2 >= size ? Vector4.zero : new Vector4(radius, radius, radius, radius);
            return Sprite.Create(t, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100, 0, SpriteMeshType.FullRect, border);
        }
    }

    /// <summary>uGUI 要素の生成ヘルパ。座標は 1920x1080 ステージの左上原点 (x, y) で指定する。</summary>
    public static class UIFactory
    {
        public static RectTransform Rect(Transform parent, string name)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            go.layer = 5;
            return (RectTransform)go.transform;
        }

        /// <summary>左上原点で配置する。</summary>
        public static RectTransform Place(RectTransform rt, float x, float y, float w, float h)
        {
            rt.anchorMin = new Vector2(0, 1); rt.anchorMax = new Vector2(0, 1); rt.pivot = new Vector2(0, 1);
            rt.anchoredPosition = new Vector2(x, -y);
            rt.sizeDelta = new Vector2(w, h);
            return rt;
        }

        public static RectTransform Stretch(RectTransform rt, float l = 0, float t = 0, float r = 0, float b = 0)
        {
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.pivot = new Vector2(0.5f, 0.5f);
            rt.offsetMin = new Vector2(l, b); rt.offsetMax = new Vector2(-r, -t);
            return rt;
        }

        public static RectTransform Center(RectTransform rt, float w, float h, float x = 0, float y = 0)
        {
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(w, h);
            rt.anchoredPosition = new Vector2(x, y);
            return rt;
        }

        public static Image Image(Transform parent, string name, Color color, Sprite sprite = null, bool raycast = false)
        {
            var rt = Rect(parent, name);
            var img = rt.gameObject.AddComponent<Image>();
            img.color = color;
            img.sprite = sprite;
            if (sprite != null && sprite.border != Vector4.zero) img.type = UnityEngine.UI.Image.Type.Sliced;
            img.raycastTarget = raycast;
            return img;
        }

        public static Image Panel(Transform parent, string name, Color color, bool raycast = true)
        {
            return Image(parent, name, color, SpriteFactory.Rounded, raycast);
        }

        public static Text Text(Transform parent, string name, string text, int size, Color color, TextAnchor anchor = TextAnchor.MiddleCenter, FontStyle style = FontStyle.Normal)
        {
            var rt = Rect(parent, name);
            var t = rt.gameObject.AddComponent<Text>();
            t.font = FontProvider.Font;
            t.text = text;
            t.fontSize = size;
            t.color = color;
            t.alignment = anchor;
            t.fontStyle = FontStyle.Normal; // フォント自体が Bold のため疑似ボールドはかけない
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            // M PLUS 1p は行の高さが大きいので、枠より行が高くても消えないよう Overflow にする
            t.verticalOverflow = VerticalWrapMode.Overflow;
            t.raycastTarget = false;
            t.supportRichText = true;
            return t;
        }

        public static Outline AddOutline(Graphic g, Color c, float dist = 1.5f)
        {
            var o = g.gameObject.AddComponent<Outline>();
            o.effectColor = c;
            o.effectDistance = new Vector2(dist, -dist);
            return o;
        }

        public static Button Button(Transform parent, string name, string label, int fontSize, Color color, UnityAction onClick)
        {
            var img = Image(parent, name, color, SpriteFactory.Rounded, true);
            var btn = img.gameObject.AddComponent<Button>();
            var colors = btn.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(1.15f, 1.15f, 1.15f, 1f);
            colors.pressedColor = new Color(0.8f, 0.8f, 0.8f, 1f);
            colors.disabledColor = new Color(0.55f, 0.55f, 0.55f, 0.8f);
            colors.colorMultiplier = 1.2f;
            btn.colors = colors;
            btn.targetGraphic = img;
            btn.navigation = new Navigation { mode = Navigation.Mode.None }; // Enter/Space で直前のボタンが再度押されるのを防ぐ
            if (onClick != null) btn.onClick.AddListener(() => { SfxPlayer.Play(Sfx.Click); onClick(); });
            var t = Text(img.transform, "Label", label, fontSize, Palette.Text);
            Stretch(t.rectTransform, 6, 2, 6, 2);
            AddOutline(t, new Color(0, 0, 0, 0.5f), 1f);
            return btn;
        }

        /// <summary>ボタン素材（Graphics/button_*.png、480×128）の 9 スライスの縁（左・下・右・上の画素）。</summary>
        static readonly Vector4 ButtonArtBorder = new Vector4(72, 36, 72, 36);

        /// <summary>
        /// MC-20261215-10: 既存のボタンへボタン素材の 3 状態（通常・ホバー・押下）を付ける。配置（Place）の後に呼ぶ。
        /// 素材が 1 つでも無ければ何もしないで false（現行の色のボタンのまま）。押したときの処理・名前・ラベルは変えない。
        /// </summary>
        public static bool ApplyButtonArt(Button b)
        {
            if (b == null) return false;
            var img = b.targetGraphic as Image;
            if (img == null) return false;
            var n = GraphicsProvider.Sprite(MiraesChronicle.Core.Presentation.CardSkin.ButtonNormalKey, ButtonArtBorder);
            var hv = GraphicsProvider.Sprite(MiraesChronicle.Core.Presentation.CardSkin.ButtonHoverKey, ButtonArtBorder);
            var pr = GraphicsProvider.Sprite(MiraesChronicle.Core.Presentation.CardSkin.ButtonPressedKey, ButtonArtBorder);
            if (n == null || hv == null || pr == null) return false;
            img.sprite = n;
            img.type = UnityEngine.UI.Image.Type.Sliced;
            img.color = Color.white;
            float h = ((RectTransform)b.transform).rect.height;
            if (h <= 0) h = ((RectTransform)b.transform).sizeDelta.y;
            img.pixelsPerUnitMultiplier = 128f / Mathf.Max(24f, h); // 縁の装飾をボタンの高さに合わせて縮める
            foreach (var o in img.GetComponents<Outline>()) UnityEngine.Object.Destroy(o);
            b.transition = Selectable.Transition.SpriteSwap;
            b.spriteState = new SpriteState { highlightedSprite = hv, pressedSprite = pr, selectedSprite = n, disabledSprite = n };
            var tint = b.gameObject.GetComponent<ArtButtonTint>();
            if (tint == null) tint = b.gameObject.AddComponent<ArtButtonTint>();
            tint.Target = b; tint.Graphic = img;
            return true;
        }

        public static void SetButtonLabel(Button b, string label)
        {
            var t = b.GetComponentInChildren<Text>();
            if (t != null) t.text = label;
        }

        public static RawImage Raw(Transform parent, string name, Texture tex, Color color)
        {
            var rt = Rect(parent, name);
            var r = rt.gameObject.AddComponent<RawImage>();
            r.texture = tex;
            r.color = color;
            r.raycastTarget = false;
            return r;
        }

        public static Canvas Canvas(string name, int sortOrder)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.layer = 5;
            var c = go.AddComponent<Canvas>();
            c.renderMode = RenderMode.ScreenSpaceOverlay;
            c.sortingOrder = sortOrder;
            var scaler = go.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            go.AddComponent<GraphicRaycaster>();
            return c;
        }

        /// <summary>キャンバス中央に 1920x1080 固定のステージを作る（Expand なので必ず全体が収まる）。</summary>
        public static RectTransform Stage(Transform canvas, string name)
        {
            var rt = Rect(canvas, name);
            Center(rt, 1920, 1080);
            return rt;
        }

        public static void Clear(Transform t)
        {
            for (int i = t.childCount - 1; i >= 0; i--)
            {
                var c = t.GetChild(i);
                c.gameObject.SetActive(false);   // レイアウトが同フレームで古い子を数えないようにする
                c.SetParent(null, false);
                UnityEngine.Object.Destroy(c.gameObject);
            }
        }

        /// <summary>ユーザー入力の文字列を表示用に無害化する（リッチテキストのタグを無効化）。</summary>
        public static string SafeText(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return s.Replace("<", "＜").Replace(">", "＞");
        }

        /// <summary>有効/無効を切り替え、無効時はラベルの文字も暗くする。</summary>
        public static void SetInteractable(Button b, bool on)
        {
            if (b == null) return;
            b.interactable = on;
            var t = b.GetComponentInChildren<Text>();
            if (t != null) t.color = on ? Palette.Text : new Color(0.55f, 0.56f, 0.60f);
        }

        /// <summary>1 行の入力欄（Legacy InputField）。リッチテキスト無効・制御文字拒否。</summary>
        public static InputField InputBox(Transform parent, string name, string placeholder, int size, int limit)
        {
            var bg = Image(parent, name, new Color(0.05f, 0.06f, 0.09f, 1f), SpriteFactory.Rounded, true);
            AddOutline(bg, new Color(1f, 1f, 1f, 0.25f), 1.5f);
            var text = Text(bg.transform, "Text", "", size, Palette.Text, TextAnchor.MiddleLeft);
            text.supportRichText = false; text.horizontalOverflow = HorizontalWrapMode.Overflow; text.verticalOverflow = VerticalWrapMode.Truncate;
            Stretch(text.rectTransform, 12, 4, 12, 4);
            var ph = Text(bg.transform, "Placeholder", placeholder, size, Palette.TextDim, TextAnchor.MiddleLeft, FontStyle.Italic);
            ph.supportRichText = false; ph.horizontalOverflow = HorizontalWrapMode.Overflow;
            Stretch(ph.rectTransform, 12, 4, 12, 4);
            var f = bg.gameObject.AddComponent<InputField>();
            f.textComponent = text; f.placeholder = ph; f.targetGraphic = bg;
            f.characterLimit = limit; f.lineType = InputField.LineType.SingleLine;
            f.navigation = new Navigation { mode = Navigation.Mode.None };
            f.onValidateInput = (str, i, c) => (c < 0x20 || c == 0x7f) ? '\0' : c;
            return f;
        }

        /// <summary>
        /// 属性チップ（アイコン＋属性名の文字。色だけで属性を示さない: review_C C-1）。左上 (x, y)・高さ h に置き、幅を返す。
        /// suffix は名前の後ろに付ける文字（例「 12」「（単色）」）。
        /// </summary>
        public static float ColorChip(Transform parent, CardColor c, float x, float y, float h, int fontSize, string suffix = "", bool dim = false)
        {
            string label = Rules.ColorName(c) + (suffix ?? "");
            float textW = EstimateWidth(label, fontSize);
            float w = 6 + (h - 8) + 4 + textW + 10;
            var bg = Image(parent, "ColorChip_" + c, dim ? new Color(0.18f, 0.18f, 0.22f) : Palette.Dark(c), SpriteFactory.Rounded);
            Place(bg.rectTransform, x, y, w, h);
            AddOutline(bg, Palette.Of(c), 1.5f);
            var tex = CardArtProvider.ColorIcon(c);
            if (tex != null)
            {
                var r = Raw(bg.transform, "Icon", tex, dim ? new Color(1, 1, 1, 0.4f) : Palette.Light(c));
                Place(r.rectTransform, 6, 4, h - 8, h - 8);
            }
            var t = Text(bg.transform, "T", label, fontSize, dim ? Palette.TextDim : Palette.Text, TextAnchor.MiddleLeft);
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            Place(t.rectTransform, 6 + (h - 8) + 4, 0, textW + 10, h);
            return w;
        }

        /// <summary>文字列の幅の目安（全角 = 1.0em、半角 = 0.55em）。配置の計算に使う。</summary>
        public static float EstimateWidth(string s, int fontSize)
        {
            if (string.IsNullOrEmpty(s)) return 0;
            float em = 0;
            foreach (char ch in s) em += ch < 0x80 ? 0.55f : 1f;
            return em * fontSize;
        }

        /// <summary>縦スクロール領域。戻り値は Content（上端基準・高さは呼び出し側か ContentSizeFitter で決める）。</summary>
        public static RectTransform ScrollArea(RectTransform parent, string name, float x, float y, float w, float h, out ScrollRect scroll, bool nestedCanvas = false)
        {
            var holder = Rect(parent, name);
            Place(holder, x, y, w, h);
            var hit = holder.gameObject.AddComponent<Image>(); hit.color = new Color(0, 0, 0, 0.22f); hit.raycastTarget = true;
            var viewport = Rect(holder, "Viewport");
            Stretch(viewport, 0, 0, 14, 0);
            viewport.gameObject.AddComponent<RectMask2D>();
            var content = Rect(viewport, "Content");
            content.anchorMin = new Vector2(0, 1); content.anchorMax = new Vector2(1, 1); content.pivot = new Vector2(0.5f, 1);
            content.offsetMin = Vector2.zero; content.offsetMax = Vector2.zero;
            if (nestedCanvas)
            {
                // 入れ子 Canvas（overrideSorting なし）で再バッチを局所化する。RectMask2D のクリップは有効のまま
                content.gameObject.AddComponent<Canvas>();
                content.gameObject.AddComponent<GraphicRaycaster>();
            }
            // スクロールバー
            var barBg = Image(holder, "Bar", new Color(1, 1, 1, 0.06f), SpriteFactory.Rounded, true);
            barBg.rectTransform.anchorMin = new Vector2(1, 0); barBg.rectTransform.anchorMax = new Vector2(1, 1); barBg.rectTransform.pivot = new Vector2(1, 0.5f);
            barBg.rectTransform.sizeDelta = new Vector2(12, 0); barBg.rectTransform.anchoredPosition = Vector2.zero;
            var handle = Image(barBg.transform, "Handle", new Color(1, 1, 1, 0.35f), SpriteFactory.Rounded, true);
            Stretch(handle.rectTransform);
            var sb = barBg.gameObject.AddComponent<Scrollbar>();
            sb.handleRect = handle.rectTransform; sb.targetGraphic = handle; sb.direction = Scrollbar.Direction.BottomToTop;
            sb.navigation = new Navigation { mode = Navigation.Mode.None };
            scroll = holder.gameObject.AddComponent<ScrollRect>();
            scroll.viewport = viewport; scroll.content = content; scroll.horizontal = false; scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Clamped; scroll.scrollSensitivity = 50;
            scroll.verticalScrollbar = sb; scroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;
            return content;
        }
    }

    /// <summary>日本語フォントの解決（仕様 §14）。</summary>
    public static class FontProvider
    {
        static Font font;
        public static bool UsedFallback { get; private set; }

        public static Font Font
        {
            get
            {
                if (font != null) return font;
                font = Resources.Load<Font>("Fonts/MPLUS1p-Bold");
                if (font == null)
                {
                    UsedFallback = true;
                    Debug.LogWarning("[EnergyCharge] M PLUS 1p が読み込めません。OS フォントにフォールバックします。");
                    try { font = Font.CreateDynamicFontFromOSFont(new[] { "Yu Gothic UI", "Meiryo UI", "Meiryo", "MS Gothic" }, 32); }
                    catch (Exception) { font = null; }
                }
                if (font == null) font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                return font;
            }
        }
    }

    /// <summary>カードイラスト（白シルエット PNG）の読み込み。</summary>
    public static class CardArtProvider
    {
        static readonly System.Collections.Generic.Dictionary<string, Texture2D> cache = new System.Collections.Generic.Dictionary<string, Texture2D>();

        public static Texture2D Get(string key)
        {
            if (string.IsNullOrEmpty(key)) return null;
            Texture2D t;
            if (cache.TryGetValue(key, out t)) return t;
            t = Resources.Load<Texture2D>("CardArt/" + key);
            cache[key] = t;
            return t;
        }

        /// <summary>属性アイコン（キーは Rules.ColorIconKey。v0.8 で 7 色）。</summary>
        public static Texture2D ColorIcon(CardColor c)
        {
            return Get(Rules.ColorIconKey(c) ?? Rules.ColorIconKey(CardColor.Neutral));
        }

        /// <summary>属性別カード枠の絵（MC-20261214-01）。MC-20261215-10 から Resources/Graphics/frame_&lt;属性&gt;（CardSkin.FrameKey）を読む。
        /// 枠素材が無い属性は null を返し、CardView は属性色の枠で代用する。素材を置けばそのまま差し替わる。</summary>
        public static Texture2D FrameTexture(CardColor c)
        {
            return GraphicsProvider.Get(MiraesChronicle.Core.Presentation.CardSkin.FrameKey(c));
        }
    }

    /// <summary>
    /// MC-20261215-10: 画面素材（Resources/Graphics）の読み込み。キーは CardSkin のもの（例 Graphics/frame_fire）。
    /// 無い素材は null を返し、呼び出し側は現行の色描画・仮表示で代用する（裁定3）。
    /// </summary>
    public static class GraphicsProvider
    {
        static readonly System.Collections.Generic.Dictionary<string, Texture2D> cache = new System.Collections.Generic.Dictionary<string, Texture2D>();
        static readonly System.Collections.Generic.Dictionary<string, Sprite> sprites = new System.Collections.Generic.Dictionary<string, Sprite>();

        /// <summary>
        /// ジェムを素材の絵で描くか。納品された rarity_*.png の色と形がパケットの指定（N＝灰の丸、R＝緑の菱形、SR＝青の六角、
        /// SSR＝紫の星型、UR＝虹の王冠型）と異なるため、裁定が出るまで false（手続き描画）。true にすれば素材へ差し替わる。
        /// </summary>
        public static readonly bool UseRarityGemArt = false;

        public static Texture2D Get(string key)
        {
            if (string.IsNullOrEmpty(key)) return null;
            Texture2D t;
            if (cache.TryGetValue(key, out t)) return t;
            t = Resources.Load<Texture2D>(key);
            cache[key] = t;
            return t;
        }

        public static bool Has(string key) { return Get(key) != null; }

        /// <summary>CardSkin の選択ロジックに渡す素材の有無。</summary>
        public static readonly Func<string, bool> HasAsset = Has;

        /// <summary>素材からスプライトを作る（border は左・下・右・上の画素。0 なら Simple）。</summary>
        public static Sprite Sprite(string key, Vector4 border)
        {
            if (string.IsNullOrEmpty(key)) return null;
            string sk = key + "|" + border;
            Sprite sp;
            if (sprites.TryGetValue(sk, out sp)) return sp;
            var t = Get(key);
            sp = t == null ? null : UnityEngine.Sprite.Create(t, new Rect(0, 0, t.width, t.height), new Vector2(0.5f, 0.5f), 100, 0, SpriteMeshType.FullRect, border);
            sprites[sk] = sp;
            return sp;
        }
    }

    /// <summary>素材ボタンの無効表示（SpriteSwap では色が変わらないので、操作できないときに暗くする）。</summary>
    public sealed class ArtButtonTint : MonoBehaviour
    {
        public Selectable Target;
        public Image Graphic;
        bool last = true;
        void LateUpdate()
        {
            if (Target == null || Graphic == null) return;
            bool on = Target.IsInteractable();
            if (on == last) return;
            last = on;
            Graphic.color = on ? Color.white : new Color(0.55f, 0.55f, 0.58f, 0.85f);
        }
    }
}
