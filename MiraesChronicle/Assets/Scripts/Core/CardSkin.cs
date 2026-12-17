using System;
using System.Collections.Generic;

namespace MiraesChronicle.Core.Presentation
{
    // MC-20261215-10: グラフィック素材の「選択ロジック」（裁定3）。
    // 描画（View）から分離し、dotnet テストで検証できるよう UnityEngine を参照しない。
    // 素材の有無は呼び出し側が hasAsset（Resources のキー → 有無）で渡す。素材が無ければ現行の色描画へフォールバックする。

    /// <summary>L8 の縁取りの段階（N は属性色の通常枠のまま）。</summary>
    public enum RarityTrim { None, Silver, Gold, Rainbow, Aurora }

    /// <summary>L8 のジェムの形（N＝丸、R＝菱形、SR＝六角、SSR＝星型、UR＝王冠型）。</summary>
    public enum GemShape { Circle, Diamond, Hexagon, Star, Crown }

    /// <summary>L8 のジェムの色（N＝灰、R＝緑、SR＝青、SSR＝紫、UR＝虹）。</summary>
    public enum GemTint { Gray, Green, Blue, Purple, Rainbow }

    /// <summary>L1 枠の選択結果。</summary>
    public struct FrameChoice
    {
        /// <summary>左上（表示順で先の属性）。単属性ではその属性。</summary>
        public CardColor TopLeft;
        /// <summary>右下（表示順で後の属性）。単属性では TopLeft と同じ。</summary>
        public CardColor BottomRight;
        /// <summary>対角 2 色分割で描くか（複合属性で 2 色が異なるとき）。</summary>
        public bool Split;
        /// <summary>素材のキー（Resources からの相対。例 Graphics/frame_fire）。</summary>
        public string TopLeftKey;
        public string BottomRightKey;
        /// <summary>枠の絵を使うか。false なら属性色の枠で描く（必要な素材が 1 つでも欠けたら false）。</summary>
        public bool UseArt;
    }

    /// <summary>L8 レアリティ装飾の選択結果。</summary>
    public struct RarityStyle
    {
        public Rarity Rarity;
        public RarityTrim Trim;
        public GemShape Shape;
        public GemTint Tint;
        /// <summary>レアリティ文字（N／R／SR／SSR／UR）。</summary>
        public string Label;
        /// <summary>ジェム素材のキー（Graphics/rarity_N など）。</summary>
        public string GemKey;
        /// <summary>ジェムを素材の絵で描くか。false なら形と色の手続き描画。</summary>
        public bool UseGemArt;
        /// <summary>UR の装飾モチーフ（四隅）。</summary>
        public bool Motif;
        /// <summary>SR 以上：名前文字のグラデーション。</summary>
        public bool NameGradient;
        /// <summary>SR 以上：イラストのホログラム光沢。</summary>
        public bool Hologram;
        /// <summary>SSR 以上：枠全体の光沢。</summary>
        public bool FrameSheen;
    }

    /// <summary>カードの見た目（枠・レアリティ）と画面素材の選択ロジック。</summary>
    public static class CardSkin
    {
        /// <summary>素材フォルダ（Resources からの相対）。</summary>
        public const string Folder = "Graphics/";

        /// <summary>素材ファイル名の属性部分（fire・water・wind・earth・light・dark・none）。</summary>
        public static string ColorSuffix(CardColor c)
        {
            switch (c)
            {
                case CardColor.Fire: return "fire";
                case CardColor.Water: return "water";
                case CardColor.Nature: return "wind";
                case CardColor.Earth: return "earth";
                case CardColor.Light: return "light";
                case CardColor.Dark: return "dark";
                case CardColor.Neutral: return "none";
                default: return null;
            }
        }

        static string Key(string prefix, CardColor c)
        {
            var s = ColorSuffix(c);
            return s == null ? null : Folder + prefix + s;
        }

        public static string FrameKey(CardColor c) { return Key("frame_", c); }
        public static string EchoIconKey(CardColor c) { return Key("icon_echo_", c); }
        public static string BattleBackgroundKey(CardColor c) { return Key("bg_battle_", c); }
        public static string GemKey(Rarity r) { return Folder + "rarity_" + Rules.RarityLabel(r); }

        // 枠素材（512×716）の区画。MC-20261215-18 の検証値（窓は左上 (36,120) から 440×316、アルファ 0）を割合にしたもの。
        public const float FrameArtWidth = 512f, FrameArtHeight = 716f;
        /// <summary>イラストの窓（左・上・右・下。カード上端を 0 とする割合）。</summary>
        public const float FrameWindowLeft = 36f / FrameArtWidth, FrameWindowTop = 120f / FrameArtHeight,
            FrameWindowRight = 476f / FrameArtWidth, FrameWindowBottom = 436f / FrameArtHeight;
        /// <summary>名前帯（コスト円の右から右端の装飾の手前まで）。</summary>
        public const float FrameNameLeft = 104f / FrameArtWidth, FrameNameTop = 52f / FrameArtHeight,
            FrameNameRight = 470f / FrameArtWidth, FrameNameBottom = 106f / FrameArtHeight;
        /// <summary>コスト円の中心と直径（割合。直径は幅に対する割合）。</summary>
        public const float FrameCostCenterX = 65f / FrameArtWidth, FrameCostCenterY = 78f / FrameArtHeight, FrameCostDiameter = 66f / FrameArtWidth;
        /// <summary>下部の文字欄（クリーム色の区画）の上端と下端。</summary>
        public const float FrameTextTop = 444f / FrameArtHeight, FrameTextBottom = 686f / FrameArtHeight;

        /// <summary>タイトル画面の素材（ロゴ・背景）。未納品のときは現行の仮表示（裁定2）。</summary>
        public const string TitleLogoKey = Folder + "logo";
        public const string TitleBackgroundKey = Folder + "bg_title";
        /// <summary>パネル枠の素材。未納品のときは現行の角丸パネル。</summary>
        public const string PanelFrameKey = Folder + "panel_frame";
        /// <summary>ボタン 3 状態（通常・ホバー・押下）。</summary>
        public const string ButtonNormalKey = Folder + "button_normal";
        public const string ButtonHoverKey = Folder + "button_hover";
        public const string ButtonPressedKey = Folder + "button_pressed";
        /// <summary>ライフの記号。</summary>
        public const string HeartKey = Folder + "heart";

        /// <summary>残響アイコンのキー（属性表示順 火・水・風・土・光・闇・無）。</summary>
        public static List<string> EchoIconKeysInDisplayOrder()
        {
            var l = new List<string>();
            foreach (var c in Rules.ColorOrder) l.Add(EchoIconKey(c));
            return l;
        }

        /// <summary>属性の並びを表示順（火・水・風・土・光・闇・無）にそろえ、重複を除く。</summary>
        public static List<CardColor> InDisplayOrder(IEnumerable<CardColor> colors)
        {
            var set = new HashSet<CardColor>(colors ?? new CardColor[0]);
            var l = new List<CardColor>();
            foreach (var c in Rules.ColorOrder) if (set.Contains(c)) l.Add(c);
            return l;
        }

        /// <summary>
        /// L1 枠の選択。colors はカードの属性（順不同）。左上＝表示順で先の属性、右下＝表示順で次の属性。
        /// 素材が 1 つでも欠けると UseArt=false（半分だけ絵になるのを避け、両方とも属性色の枠で描く）。
        /// </summary>
        public static FrameChoice SelectFrame(IEnumerable<CardColor> colors, Func<string, bool> hasAsset)
        {
            var list = InDisplayOrder(colors);
            var a = list.Count > 0 ? list[0] : CardColor.Neutral;
            var b = list.Count > 1 ? list[1] : a;
            var f = new FrameChoice { TopLeft = a, BottomRight = b, Split = b != a };
            f.TopLeftKey = FrameKey(a);
            f.BottomRightKey = FrameKey(b);
            bool has = hasAsset != null && f.TopLeftKey != null && hasAsset(f.TopLeftKey);
            if (f.Split) has = has && f.BottomRightKey != null && hasAsset(f.BottomRightKey);
            f.UseArt = has;
            return f;
        }

        public static FrameChoice SelectFrame(CardDefinition def, Func<string, bool> hasAsset)
        {
            return SelectFrame(def != null ? def.AllColors : null, hasAsset);
        }

        /// <summary>
        /// 対角 2 色分割の左右判定。u は左端 0〜右端 1、v は上端 0〜下端 1 の位置。
        /// 左下と右上を結ぶ対角線より右下なら true（後の属性）、左上なら false（先の属性）。線上は左上側。
        /// </summary>
        public static bool IsBottomRight(double u, double v) { return u + v > 1.0; }

        /// <summary>
        /// 分割マスクのアルファ（size×size のテクスチャ、x は左から、yFromBottom は下から数えた画素）。
        /// 右下（後の属性）側が 1、左上側が 0。境目は約 2 画素でぼかす。View の対角スプライトはこの値で作る。
        /// </summary>
        public static float SplitMaskAlpha(int x, int yFromBottom, int size)
        {
            float a = (x - yFromBottom) * 0.75f + 0.5f;
            return a < 0 ? 0 : a > 1 ? 1 : a;
        }

        /// <summary>L8 レアリティ装飾の選択。allowGemArt=false ならジェムは常に手続き描画（素材の色・形が仕様と違うときの保留用）。</summary>
        public static RarityStyle SelectRarity(Rarity r, Func<string, bool> hasAsset, bool allowGemArt)
        {
            var s = new RarityStyle { Rarity = r, Label = Rules.RarityLabel(r), GemKey = GemKey(r) };
            switch (r)
            {
                case Rarity.R: s.Trim = RarityTrim.Silver; s.Shape = GemShape.Diamond; s.Tint = GemTint.Green; break;
                case Rarity.SR: s.Trim = RarityTrim.Gold; s.Shape = GemShape.Hexagon; s.Tint = GemTint.Blue; break;
                case Rarity.SSR: s.Trim = RarityTrim.Rainbow; s.Shape = GemShape.Star; s.Tint = GemTint.Purple; break;
                case Rarity.UR: s.Trim = RarityTrim.Aurora; s.Shape = GemShape.Crown; s.Tint = GemTint.Rainbow; s.Motif = true; break;
                default: s.Trim = RarityTrim.None; s.Shape = GemShape.Circle; s.Tint = GemTint.Gray; break;
            }
            s.NameGradient = r >= Rarity.SR;
            s.Hologram = r >= Rarity.SR;
            s.FrameSheen = r >= Rarity.SSR;
            s.UseGemArt = allowGemArt && hasAsset != null && hasAsset(s.GemKey);
            return s;
        }

        /// <summary>
        /// 対戦背景の属性：戦闘BGMと同じ舞台属性（BattleField.MainColor。無も集計し、同数は表示順で先）をそのまま使う。
        /// 未設定（null。空のデッキ）は無の背景。
        /// </summary>
        public static CardColor BattleBackgroundColor(CardColor? field) => field ?? CardColor.Neutral;
    }

    /// <summary>
    /// 演出の長さ・強さ（裁定1。後から調整できるよう定数に分離）。単位は秒（Tweener.Speed で短縮される）。
    /// 名前が *Block の値は、その間プレイヤーの入力を止める（イベント再生の待ち）。すべて MaxInputBlock 以下にする（テストで検証）。
    /// それ以外は入力を止めずに並行して再生する。
    /// </summary>
    /// <summary>
    /// MC-20261217-06: 相手（CPU）の所作の間（秒）。人が前の所作の結果を読み取れてから次が始まるように、
    /// CPU の行動の演出が終わった後に所作の種類ごとの間を入れる。演出速度（Tweener.Speed）で割られる。
    /// 高速（開発者用。settings.txt の battle.cpu_pace=fast）は間を入れない。AutoTest でも間を入れない。
    /// </summary>
    public static class CpuPacing
    {
        /// <summary>CPU が行動を決める前の間（通常）。従来の BattleScreen.CpuDelay の既定値と同じ。</summary>
        public const float ThinkNormal = 0.6f;
        /// <summary>CPU が行動を決める前の間（高速）。</summary>
        public const float ThinkFast = 0.15f;

        /// <summary>行動の演出が終わった後の間（秒）。fast なら 0。</summary>
        public static float After(ActionType type, bool fast)
        {
            if (fast) return 0f;
            switch (type)
            {
                case ActionType.Charge: return 0.7f;        // 「+エネルギー」と残響の表示を見てから
                case ActionType.Play: return 0.9f;          // 出したカードの大写し（1.1 秒）が消えるころまで
                case ActionType.Attack: return 0.8f;        // ダメージの数字・破壊を見てから
                case ActionType.React: return 0.9f;         // 反応の帯（1.0 秒）が消えるころまで
                case ActionType.EndTurn: return 0.3f;       // 直後にターン開始の帯が出るので短く
                case ActionType.Mulligan: return 0.4f;
                case ActionType.Concede: return 0f;
                default: return 0.6f;                       // 選択（消去・交錯・誘発順・手札破壊・接触）
            }
        }

        /// <summary>CPU が行動を決める前の間（秒）。</summary>
        public static float Think(bool fast) { return fast ? ThinkFast : ThinkNormal; }
    }

    public static class PresentationTiming
    {
        /// <summary>入力を止める演出の上限（1 回あたり）。</summary>
        public const float MaxInputBlock = 0.5f;

        // 画面遷移
        /// <summary>画面切り替えの暗転からの明け（遷移中はクリックを受け付けない）。</summary>
        public const float ScreenFadeIn = 0.3f;
        /// <summary>暗転の開始時の濃さ（0〜1）。</summary>
        public const float ScreenFadeStartAlpha = 1f;

        // カード使用
        public const float CardFly = 0.32f;
        public const float CardFlyEndScale = 0.55f;
        public const float PlayedCardShow = 1.1f;
        public const float PlayedCardBlockHuman = 0.35f;
        public const float PlayedCardBlockCpu = 0.5f;

        // 攻撃
        public const float AttackLungeBlock = 0.35f;
        public const float AttackLungeMaxDistance = 140f;
        public const float DamagePopupBlock = 0.35f;
        public const float PlayerDamagePopupBlock = 0.45f;
        public const float DamagePopupRise = 0.65f;
        public const int DamagePopupFontSize = 48;
        public const int DamagePopupBigFontSize = 60;
        /// <summary>このダメージ量以上は大きな数字で出す。</summary>
        public const int DamagePopupBigThreshold = 5;
        public const float GuardPopupBlock = 0.3f;

        // 反応
        public const float ReactionBlock = 0.45f;
        public const float ReactionShow = 1.0f;
        public const float ReactionGlow = 0.6f;
        public const float ReactionGlowAlpha = 0.45f;

        // 破壊
        public const float DestroyBlock = 0.3f;
        public const float DestroyShatter = 0.45f;
        public const int DestroyShards = 8;

        // ターン・融合・手札破壊
        public const float TurnBannerShow = 0.9f;
        public const float TurnBannerBlock = 0.45f;
        public const float FusionBannerShow = 1.4f;
        public const float FusionBannerBlock = 0.5f;
        public const float DiscardShow = 1.1f;
        public const float DiscardBlock = 0.4f;

        // 残響マーカー
        public const float EchoMarkerShow = 0.9f;
        public const float EchoMarkerBlock = 0.0f;

        // 勝敗
        public const float ResultReveal = 0.45f;
        public const float ResultFlash = 0.6f;

        // 対戦背景
        /// <summary>対戦背景に重ねる暗幕の濃さ（盤面の視認性を落とさない）。</summary>
        public const float BattleBackgroundShade = 0.55f;

        /// <summary>入力を止める値の一覧（名前と秒。報告とテスト用）。</summary>
        public static IEnumerable<KeyValuePair<string, float>> InputBlocking()
        {
            yield return new KeyValuePair<string, float>("ScreenFadeIn", ScreenFadeIn);
            yield return new KeyValuePair<string, float>("PlayedCardBlockHuman", PlayedCardBlockHuman);
            yield return new KeyValuePair<string, float>("PlayedCardBlockCpu", PlayedCardBlockCpu);
            yield return new KeyValuePair<string, float>("AttackLungeBlock", AttackLungeBlock);
            yield return new KeyValuePair<string, float>("DamagePopupBlock", DamagePopupBlock);
            yield return new KeyValuePair<string, float>("PlayerDamagePopupBlock", PlayerDamagePopupBlock);
            yield return new KeyValuePair<string, float>("GuardPopupBlock", GuardPopupBlock);
            yield return new KeyValuePair<string, float>("ReactionBlock", ReactionBlock);
            yield return new KeyValuePair<string, float>("DestroyBlock", DestroyBlock);
            yield return new KeyValuePair<string, float>("TurnBannerBlock", TurnBannerBlock);
            yield return new KeyValuePair<string, float>("FusionBannerBlock", FusionBannerBlock);
            yield return new KeyValuePair<string, float>("DiscardBlock", DiscardBlock);
            yield return new KeyValuePair<string, float>("EchoMarkerBlock", EchoMarkerBlock);
        }
    }

    /// <summary>イベント列から演出の手がかりを読む（エンジンには触れない）。</summary>
    public static class PresentationCues
    {
        /// <summary>
        /// events[index] の ReactionDeclared がカード連動か（単独発動なら false）。
        /// エンジンは連動反応をカードの使用（CardPlayed → EnergyTapped…）の直後、通常効果より先に解決する。
        /// そこで、同じ行動のイベント列で直前（エネルギー・残響・接触の付随イベントを飛ばして）が同じプレイヤーの CardPlayed なら連動とみなす。
        /// </summary>
        public static bool IsLinkedReaction(IList<GameEvent> events, int index)
        {
            return LinkedCardIndex(events, index) >= 0;
        }

        /// <summary>連動反応のときは連動したカードの CardPlayed の位置、単独なら -1。</summary>
        public static int LinkedCardIndex(IList<GameEvent> events, int index)
        {
            if (events == null || index < 0 || index >= events.Count) return -1;
            var r = events[index];
            if (r == null || r.Type != EventType.ReactionDeclared) return -1;
            for (int i = index - 1; i >= 0; i--)
            {
                var e = events[i];
                if (e == null) continue;
                switch (e.Type)
                {
                    case EventType.EnergyTapped:
                    case EventType.ResonanceConsumed:
                    case EventType.ContactDiscountUsed:
                        continue;
                    case EventType.CardPlayed:
                        return e.Player == r.Player ? i : -1;
                    default:
                        return -1;
                }
            }
            return -1;
        }
    }
}
