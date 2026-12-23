using System;
using System.Collections.Generic;

namespace MiraesChronicle.Core.Presentation
{
    /// <summary>画面上の矩形（1920×1080 基準・左上原点。UnityEngine を参照しないための最小の型）。</summary>
    public struct LayoutBox
    {
        public float X, Y, W, H;
        public LayoutBox(float x, float y, float w, float h) { X = x; Y = y; W = w; H = h; }
        public float Right { get { return X + W; } }
        public float Bottom { get { return Y + H; } }
        public float CenterX { get { return X + W / 2f; } }
        public float CenterY { get { return Y + H / 2f; } }
        public bool Overlaps(LayoutBox o) { return X < o.Right && o.X < Right && Y < o.Bottom && o.Y < Bottom; }
        public bool Contains(LayoutBox o) { return o.X >= X && o.Right <= Right && o.Y >= Y && o.Bottom <= Bottom; }
        public override string ToString() { return "(" + X + "," + Y + " " + W + "x" + H + ")"; }
    }

    /// <summary>
    /// MC-20261215-10（ユーザー補足 2026-12-15）：対戦画面の配置。全属性共通の固定座標（1920×1080 基準・左上原点）。
    /// 盤面画像（Resources/Graphics/bg_battle_*）の区画はこの座標に合わせる。画像を差し替えても配置は動かない。
    /// ・相手の行 y230–463、自分の行 y546–847、仕切り y≈497、手札 y880 以降
    /// ・山札は行の右、墓地は行の左
    /// ・ライフ表示は相手を左上、自分を右下
    /// </summary>
    public static class BattleLayout
    {
        public const float ScreenW = 1920f, ScreenH = 1080f;

        // ---- 盤面の帯（仕様値）
        public const float OppRowTop = 230f, OppRowBottom = 463f;
        public const float MyRowTop = 546f, MyRowBottom = 847f;
        public const float DividerY = 497f;
        public const float HandTop = 880f;

        // ---- 横の区画
        /// <summary>盤面（右パネルより左）の右端。</summary>
        public const float BoardRight = 1500f;
        /// <summary>手札・エネルギーの行の左端と幅（中央寄せの行）。</summary>
        public const float LaneX = 290f, LaneW = 1200f;
        /// <summary>バトルゾーン（ユニットの列）の左端と幅。左右に墓地と山札の置き場を空ける。</summary>
        public const float BattleX = 420f, BattleW = 940f;
        /// <summary>墓地（左）と山札（右）の置き場の大きさ。</summary>
        public const float PileW = 104f, PileH = 146f;

        // ---- カードの大きさ
        public const float BattleCardW = 140f, BattleCardH = 185f;
        public const float HandCardW = 140f, HandCardH = 196f;
        public const float OppHandCardW = 68f, OppHandCardH = 95f;

        // ---- 相手側（上）
        public static readonly LayoutBox OppHand = new LayoutBox(LaneX, 12, LaneW, 100);
        public static readonly LayoutBox OppEnergy = new LayoutBox(LaneX, 170, LaneW, 50);
        public static readonly LayoutBox OppBattle = new LayoutBox(BattleX, OppRowTop + (OppRowBottom - OppRowTop - 200f) / 2f, BattleW, 200);
        public static readonly LayoutBox OppGrave = new LayoutBox(BattleX - PileW - 12, OppRowTop + (OppRowBottom - OppRowTop - PileH) / 2f, PileW, PileH);
        public static readonly LayoutBox OppDeck = new LayoutBox(BattleX + BattleW + 12, OppRowTop + (OppRowBottom - OppRowTop - PileH) / 2f, PileW, PileH);

        // ---- 自分側（下）。行の上部にユニット、下部にエネルギー
        public static readonly LayoutBox MyBattle = new LayoutBox(BattleX, MyRowTop + 10, BattleW, 200);
        public static readonly LayoutBox MyEnergy = new LayoutBox(LaneX, MyRowBottom - 60, LaneW, 50);
        public static readonly LayoutBox MyGrave = new LayoutBox(BattleX - PileW - 12, MyRowTop + 37, PileW, PileH);
        public static readonly LayoutBox MyDeck = new LayoutBox(BattleX + BattleW + 12, MyRowTop + 37, PileW, PileH);
        public static readonly LayoutBox MyHand = new LayoutBox(LaneX, HandTop, LaneW, HandCardH);

        // ---- 仕切りの帯（バナー・対象選択のボタン）
        public static readonly LayoutBox Divider = new LayoutBox(LaneX - 10, DividerY - 1, LaneW + 20, 2);
        public static readonly LayoutBox Banner = new LayoutBox(LaneX, DividerY - 33, LaneW, 66);
        public static readonly LayoutBox SkipTargetButton = new LayoutBox(1010, DividerY - 26, 230, 52);
        public static readonly LayoutBox CancelButton = new LayoutBox(1255, DividerY - 26, 160, 52);

        // ---- 左の列（相手のライフ＝左上、残響、境界融合）
        public static readonly LayoutBox OppLife = new LayoutBox(20, 20, 250, 175);
        public static readonly LayoutBox OppResonance = new LayoutBox(20, 205, 250, 118);
        public static readonly LayoutBox Fusion = new LayoutBox(20, 333, 250, 404);
        public static readonly LayoutBox MyResonance = new LayoutBox(20, 747, 250, 128);

        // ---- 右パネル（詳細・ログ・操作。自分のライフ＝右下）
        public static readonly LayoutBox RightPanel = new LayoutBox(BoardRight, 0, ScreenW - BoardRight, ScreenH);
        public static readonly LayoutBox Turn = new LayoutBox(1510, 12, 400, 44);
        public static readonly LayoutBox Detail = new LayoutBox(1560, 62, 300, 420);
        public static readonly LayoutBox Log = new LayoutBox(1515, 492, 390, 214);
        public static readonly LayoutBox ReactButton = new LayoutBox(1545, 716, 330, 48);
        public static readonly LayoutBox EndTurnButton = new LayoutBox(1545, 772, 330, 76);
        public static readonly LayoutBox SpeedButton = new LayoutBox(1545, 856, 160, 44);
        public static readonly LayoutBox MenuButton = new LayoutBox(1715, 856, 160, 44);
        public static readonly LayoutBox MyLife = new LayoutBox(1650, 910, 250, 160);

        /// <summary>配置の一覧（名前つき。テストと確認用）。</summary>
        public static IEnumerable<KeyValuePair<string, LayoutBox>> All()
        {
            yield return Pair("OppHand", OppHand); yield return Pair("OppEnergy", OppEnergy); yield return Pair("OppBattle", OppBattle);
            yield return Pair("OppGrave", OppGrave); yield return Pair("OppDeck", OppDeck);
            yield return Pair("MyBattle", MyBattle); yield return Pair("MyEnergy", MyEnergy); yield return Pair("MyGrave", MyGrave);
            yield return Pair("MyDeck", MyDeck); yield return Pair("MyHand", MyHand);
            yield return Pair("Banner", Banner); yield return Pair("OppLife", OppLife); yield return Pair("OppResonance", OppResonance);
            yield return Pair("Fusion", Fusion); yield return Pair("MyResonance", MyResonance);
            yield return Pair("Turn", Turn); yield return Pair("Detail", Detail); yield return Pair("Log", Log);
            yield return Pair("ReactButton", ReactButton); yield return Pair("EndTurnButton", EndTurnButton);
            yield return Pair("SpeedButton", SpeedButton); yield return Pair("MenuButton", MenuButton); yield return Pair("MyLife", MyLife);
        }

        static KeyValuePair<string, LayoutBox> Pair(string n, LayoutBox b) { return new KeyValuePair<string, LayoutBox>(n, b); }
    }

    /// <summary>MC-20261223-01: 用語説明の吹き出しの位置（左上原点）。カードの外側に置き、絵を隠さない。</summary>
    public static class TooltipLayout
    {
        /// <summary>カードの右隣、入らなければ左隣に置く。高さは anchorY（キーワードの札の中央）に合わせ、画面内に収める。
        /// 左右とも入らないときは広い側に寄せ、カードに重ならない幅まで縮める。</summary>
        public static LayoutBox BesideCard(LayoutBox card, float anchorY, float w, float h, float screenW, float screenH, float gap, float margin)
        {
            float roomR = screenW - margin - (card.Right + gap), roomL = card.X - gap - margin;
            bool right = roomR >= w || (roomL < w && roomR >= roomL);
            float width = Math.Max(0f, Math.Min(w, right ? roomR : roomL));
            float x = right ? card.Right + gap : card.X - gap - width;
            float y = Math.Max(margin, Math.Min(anchorY - h / 2f, screenH - margin - h));
            return new LayoutBox(x, y, width, h);
        }
    }

    /// <summary>MC-20261223-01: 縦の一覧で、選んだ行が全部見えるスクロール量（行の間隔の倍数）。</summary>
    public static class ListReveal
    {
        /// <summary>行 row が（上下の余白 pad も含めて）見えているか。</summary>
        public static bool IsVisible(float offset, int row, float rowH, float pitch, float pad, float viewH)
        {
            float top = row * pitch, bottom = pad + row * pitch + rowH + pad;
            return top >= offset - 0.5f && bottom <= offset + viewH + 0.5f;
        }

        /// <summary>見えていれば今の位置のまま。見切れていれば、行の区切りにそろえて全部見える所まで最小限動かす。</summary>
        public static float OffsetFor(float offset, int row, float rowH, float pitch, float pad, float viewH, float contentH)
        {
            float max = Math.Max(0f, contentH - viewH);
            if (max <= 0f) return 0f;
            if (IsVisible(offset, row, rowH, pitch, pad, viewH)) return offset;
            float top = row * pitch, bottom = pad + row * pitch + rowH + pad;
            float target = top < offset ? top : (float)Math.Ceiling((bottom - viewH) / pitch) * pitch;
            return Math.Max(0f, Math.Min(target, max));
        }
    }
}
