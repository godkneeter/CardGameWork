using System;
using System.Collections.Generic;
using System.Linq;
using MiraesChronicle.Core;
using MiraesChronicle.Core.Presentation;

namespace MiraesChronicle.Tests
{
    // MC-20261215-10: グラフィック素材の選択ロジック（裁定3）と演出の定数（裁定1）・反応の単独／連動の判別
    static partial class Program
    {
        static readonly string[] Mc10AllGraphics =
        {
            "frame_fire", "frame_water", "frame_wind", "frame_earth", "frame_light", "frame_dark", "frame_none",
            "rarity_N", "rarity_R", "rarity_SR", "rarity_SSR", "rarity_UR",
            "icon_echo_fire", "icon_echo_water", "icon_echo_wind", "icon_echo_earth", "icon_echo_light", "icon_echo_dark", "icon_echo_none",
            "bg_battle_fire", "bg_battle_water", "bg_battle_wind", "bg_battle_earth", "bg_battle_light", "bg_battle_dark", "bg_battle_none",
            "button_normal", "button_hover", "button_pressed", "heart",
        };

        static Func<string, bool> Mc10Has(params string[] missing)
        {
            var set = new HashSet<string>(Mc10AllGraphics.Select(n => CardSkin.Folder + n));
            foreach (var m in missing) set.Remove(CardSkin.Folder + m);
            return k => set.Contains(k);
        }

        static void RunMc10Tests()
        {
            T("MC10-01 属性→フレーム素材（7属性、属性名 fire/water/wind/earth/light/dark/none）", () =>
            {
                var expect = new Dictionary<CardColor, string>
                {
                    { CardColor.Fire, "frame_fire" }, { CardColor.Water, "frame_water" }, { CardColor.Nature, "frame_wind" },
                    { CardColor.Earth, "frame_earth" }, { CardColor.Light, "frame_light" }, { CardColor.Dark, "frame_dark" },
                    { CardColor.Neutral, "frame_none" },
                };
                Eq(Rules.ColorCount, expect.Count, "全属性");
                foreach (var c in Rules.ColorOrder)
                {
                    var f = CardSkin.SelectFrame(new[] { c }, Mc10Has());
                    Eq(CardSkin.Folder + expect[c], f.TopLeftKey, "key " + c);
                    Check(!f.Split && f.UseArt && f.TopLeft == c && f.BottomRight == c, "single " + c);
                }
            });

            T("MC10-02 複合属性：左上＝表示順で先、右下＝後（主属性・並びの順に依らない）", () =>
            {
                // 全組を確かめる（主属性が表示順で後ろの場合も、左上は表示順で先）
                var order = Rules.ColorOrder.ToList();
                for (int i = 0; i < order.Count; i++)
                    for (int j = 0; j < order.Count; j++)
                    {
                        if (i == j) continue;
                        var f = CardSkin.SelectFrame(new[] { order[j], order[i] }, Mc10Has());
                        var first = i < j ? order[i] : order[j];
                        var second = i < j ? order[j] : order[i];
                        Check(f.Split && f.UseArt, "split " + order[i] + "/" + order[j]);
                        Eq(first, f.TopLeft, "左上 " + order[i] + "/" + order[j]);
                        Eq(second, f.BottomRight, "右下 " + order[i] + "/" + order[j]);
                        Eq(CardSkin.FrameKey(second), f.BottomRightKey, "右下のキー");
                    }
                // 実カード：複合属性のカードはすべて左上＝表示順で先
                int n = 0;
                foreach (var d in CardDatabase.All.Where(x => x.IsMultiColor))
                {
                    var f = CardSkin.SelectFrame(d, Mc10Has());
                    var list = CardSkin.InDisplayOrder(d.AllColors);
                    Eq(list[0], f.TopLeft, d.Id); Eq(list[1], f.BottomRight, d.Id);
                    Check(Rules.DisplayIndex(f.TopLeft) < Rules.DisplayIndex(f.BottomRight), "表示順 " + d.Id);
                    n++;
                }
                Check(n > 0, "複合属性のカードがある");
            });

            T("MC10-03 対角分割の左右判定（左下→右上の対角線より右下が後の属性）", () =>
            {
                Check(!CardSkin.IsBottomRight(0.1, 0.1), "左上の角は先");
                Check(CardSkin.IsBottomRight(0.9, 0.9), "右下の角は後");
                Check(!CardSkin.IsBottomRight(0.1, 0.8), "左下寄り（線の上側）は先");
                Check(CardSkin.IsBottomRight(0.8, 0.3), "右上寄り（線の下側）は後");
                Check(!CardSkin.IsBottomRight(0.5, 0.5), "線上は先");
                Check(!CardSkin.IsBottomRight(0.0, 1.0) && !CardSkin.IsBottomRight(1.0, 0.0), "対角の端点は線上");
                // 分割マスク（テクスチャは y が下から）：左上の画素は 0、右下の画素は 1、判定と一致
                const int size = 64;
                Eq(0f, CardSkin.SplitMaskAlpha(0, size - 1, size), "左上=0");
                Eq(1f, CardSkin.SplitMaskAlpha(size - 1, 0, size), "右下=1");
                for (int y = 0; y < size; y += 3)
                    for (int x = 0; x < size; x += 3)
                    {
                        double u = (x + 0.5) / size, v = 1 - (y + 0.5) / size;
                        float a = CardSkin.SplitMaskAlpha(x, y, size);
                        if (Math.Abs(x - y) <= 1) continue; // 境目のぼかし
                        Eq(CardSkin.IsBottomRight(u, v), a > 0.5f, "mask " + x + "," + y);
                    }
            });

            T("MC10-04 素材不足は色描画へフォールバック（単属性・複合の片方欠け・素材なし）", () =>
            {
                Check(!CardSkin.SelectFrame(new[] { CardColor.Dark }, Mc10Has("frame_dark")).UseArt, "単属性の欠け");
                Check(CardSkin.SelectFrame(new[] { CardColor.Fire }, Mc10Has("frame_dark")).UseArt, "他属性の欠けは影響しない");
                var half = CardSkin.SelectFrame(new[] { CardColor.Fire, CardColor.Dark }, Mc10Has("frame_dark"));
                Check(half.Split && !half.UseArt, "複合の右下が欠けたら両方とも色描画");
                var half2 = CardSkin.SelectFrame(new[] { CardColor.Fire, CardColor.Dark }, Mc10Has("frame_fire"));
                Check(half2.Split && !half2.UseArt, "複合の左上が欠けたら両方とも色描画");
                Check(!CardSkin.SelectFrame(new[] { CardColor.Water }, null).UseArt, "hasAsset なし");
                Check(!CardSkin.SelectFrame(new[] { CardColor.Water }, k => false).UseArt, "素材なし");
                var none = CardSkin.SelectFrame(new CardColor[0], Mc10Has());
                Eq(CardColor.Neutral, none.TopLeft, "属性なしは無");
                // 全カードで例外が出ず、素材があれば必ず絵を使う
                foreach (var d in CardDatabase.All)
                {
                    Check(CardSkin.SelectFrame(d, Mc10Has()).UseArt, "art " + d.Id);
                    Check(!CardSkin.SelectFrame(d, k => false).UseArt, "fallback " + d.Id);
                }
            });

            T("MC10-05 レアリティ→縁取り・ジェム・文字・光沢（N 銀 金 虹 オーロラ／灰丸 緑菱 青六角 紫星 虹王冠）", () =>
            {
                var exp = new[]
                {
                    new { R = Rarity.N, Trim = RarityTrim.None, Shape = GemShape.Circle, Tint = GemTint.Gray, Label = "N" },
                    new { R = Rarity.R, Trim = RarityTrim.Silver, Shape = GemShape.Diamond, Tint = GemTint.Green, Label = "R" },
                    new { R = Rarity.SR, Trim = RarityTrim.Gold, Shape = GemShape.Hexagon, Tint = GemTint.Blue, Label = "SR" },
                    new { R = Rarity.SSR, Trim = RarityTrim.Rainbow, Shape = GemShape.Star, Tint = GemTint.Purple, Label = "SSR" },
                    new { R = Rarity.UR, Trim = RarityTrim.Aurora, Shape = GemShape.Crown, Tint = GemTint.Rainbow, Label = "UR" },
                };
                foreach (var e in exp)
                {
                    var s = CardSkin.SelectRarity(e.R, Mc10Has(), false);
                    Eq(e.Trim, s.Trim, "trim " + e.R); Eq(e.Shape, s.Shape, "shape " + e.R); Eq(e.Tint, s.Tint, "tint " + e.R);
                    Eq(e.Label, s.Label, "label " + e.R);
                    Eq(CardSkin.Folder + "rarity_" + e.Label, s.GemKey, "gem key " + e.R);
                    Eq(e.R >= Rarity.SR, s.NameGradient, "name gradient " + e.R);
                    Eq(e.R >= Rarity.SR, s.Hologram, "hologram " + e.R);
                    Eq(e.R >= Rarity.SSR, s.FrameSheen, "frame sheen " + e.R);
                    Eq(e.R == Rarity.UR, s.Motif, "motif " + e.R);
                    Check(!s.UseGemArt, "allowGemArt=false なら手続き描画 " + e.R);
                    Check(CardSkin.SelectRarity(e.R, Mc10Has(), true).UseGemArt, "素材ありで許可なら絵 " + e.R);
                    Check(!CardSkin.SelectRarity(e.R, Mc10Has("rarity_" + e.Label), true).UseGemArt, "素材欠けは手続き描画 " + e.R);
                }
                Eq(5, Enum.GetValues(typeof(Rarity)).Length, "5 段階");
            });

            T("MC10-06 レアリティの初期値は全カード N のまま（N で破綻しない）", () =>
            {
                foreach (var d in CardDatabase.All)
                {
                    Eq(Rarity.N, d.Rarity, d.Id);
                    var s = CardSkin.SelectRarity(d.Rarity, Mc10Has(), false);
                    Check(s.Trim == RarityTrim.None && s.Label == "N" && !s.NameGradient && !s.Hologram, "N style " + d.Id);
                }
            });

            T("MC10-07 残響アイコン・対戦背景のキーと並び（表示順 火・水・風・土・光・闇・無）", () =>
            {
                var keys = CardSkin.EchoIconKeysInDisplayOrder();
                var exp = new[] { "fire", "water", "wind", "earth", "light", "dark", "none" }.Select(s => CardSkin.Folder + "icon_echo_" + s).ToList();
                Check(keys.SequenceEqual(exp), string.Join(",", keys));
                foreach (var c in Rules.ColorOrder)
                {
                    Check(Mc10Has()(CardSkin.BattleBackgroundKey(c)), "bg " + c);
                    Check(Mc10Has()(CardSkin.EchoIconKey(c)), "echo " + c);
                }
                // 対戦背景の属性：デッキの最多属性（同数は表示順で先。無属性だけなら無）
                foreach (var d in DeckDefinitions.All)
                {
                    var defs = d.Cards.Select(CardDatabase.Get).ToList();
                    var theme = CardSkin.BattleTheme(defs);
                    Eq(BattleField.MainColor(d.Cards) ?? CardColor.Neutral, theme, "舞台と背景 " + d.Id);
                    if (d.IsMono && d.ColorA != CardColor.Neutral) Eq(d.ColorA, theme, "mono theme " + d.Id);
                }
                var mixed = new[] { "watchdog", "fire_imp", "watchdog" }.Select(CardDatabase.Get);
                Eq("Graphics/bg_battle_none", CardSkin.BattleBackgroundKey(CardSkin.BattleTheme(mixed)), "無が最多なら無の盤面");
                var fireWater = new List<CardDefinition> { CardDatabase.All.First(x => x.Color == CardColor.Water && !x.IsMultiColor), CardDatabase.All.First(x => x.Color == CardColor.Fire && !x.IsMultiColor) };
                Eq(CardColor.Fire, CardSkin.BattleTheme(fireWater), "同数は表示順で先");
                Eq(CardColor.Neutral, CardSkin.BattleTheme(new List<CardDefinition>()), "空は無");
                Eq(CardColor.Neutral, CardSkin.BattleTheme(null), "null は無");
            });

            T("MC10-08 入力を止める演出は 1 回あたり 0.5 秒以内（定数で分離）", () =>
            {
                int n = 0;
                foreach (var kv in PresentationTiming.InputBlocking())
                {
                    Check(kv.Value >= 0 && kv.Value <= PresentationTiming.MaxInputBlock, kv.Key + "=" + kv.Value);
                    n++;
                }
                Check(n >= 10, "一覧 " + n);
                Eq(0.5f, PresentationTiming.MaxInputBlock, "上限");
                Check(PresentationTiming.BattleBackgroundShade >= 0.4f && PresentationTiming.BattleBackgroundShade < 1f, "背景の暗幕");
            });

            T("MC10-10 対戦画面の配置は全属性共通の固定座標（相手行 y230–463、自分行 y546–847、仕切り y≈497、手札 y880 以降）", () =>
            {
                Eq(230f, BattleLayout.OppRowTop, "相手行の上"); Eq(463f, BattleLayout.OppRowBottom, "相手行の下");
                Eq(546f, BattleLayout.MyRowTop, "自分行の上"); Eq(847f, BattleLayout.MyRowBottom, "自分行の下");
                Check(BattleLayout.DividerY > BattleLayout.OppRowBottom && BattleLayout.DividerY < BattleLayout.MyRowTop && Math.Abs(BattleLayout.DividerY - 497f) <= 2f, "仕切り");
                var oppRow = new LayoutBox(0, BattleLayout.OppRowTop, BattleLayout.ScreenW, BattleLayout.OppRowBottom - BattleLayout.OppRowTop);
                var myRow = new LayoutBox(0, BattleLayout.MyRowTop, BattleLayout.ScreenW, BattleLayout.MyRowBottom - BattleLayout.MyRowTop);
                foreach (var b in new[] { BattleLayout.OppBattle, BattleLayout.OppGrave, BattleLayout.OppDeck }) Check(oppRow.Contains(b), "相手行の中 " + b);
                foreach (var b in new[] { BattleLayout.MyBattle, BattleLayout.MyEnergy, BattleLayout.MyGrave, BattleLayout.MyDeck }) Check(myRow.Contains(b), "自分行の中 " + b);
                Check(BattleLayout.OppBattle.Bottom - BattleLayout.OppBattle.Y >= BattleLayout.BattleCardH && BattleLayout.MyBattle.H >= BattleLayout.BattleCardH, "ユニットが行に収まる");
                Check(BattleLayout.MyHand.Y >= BattleLayout.HandTop && BattleLayout.MyHand.Bottom <= BattleLayout.ScreenH && BattleLayout.MyHand.H >= BattleLayout.HandCardH, "手札 y880 以降で画面内");
                // 山札は右、墓地は左（ユニットの列と重ならない）
                Check(BattleLayout.OppDeck.X >= BattleLayout.OppBattle.Right && BattleLayout.MyDeck.X >= BattleLayout.MyBattle.Right, "山札は右");
                Check(BattleLayout.OppGrave.Right <= BattleLayout.OppBattle.X && BattleLayout.MyGrave.Right <= BattleLayout.MyBattle.X, "墓地は左");
                Check(BattleLayout.OppDeck.Right <= BattleLayout.BoardRight && BattleLayout.MyDeck.Right <= BattleLayout.BoardRight, "山札は盤面の中");
                // ライフ：相手は左上、自分は右下
                Check(BattleLayout.OppLife.X < BattleLayout.ScreenW / 4 && BattleLayout.OppLife.Y < BattleLayout.ScreenH / 4, "相手のライフは左上 " + BattleLayout.OppLife);
                Check(BattleLayout.MyLife.Right > BattleLayout.ScreenW * 3 / 4 && BattleLayout.MyLife.Bottom > BattleLayout.ScreenH * 3 / 4 && BattleLayout.MyLife.Bottom <= BattleLayout.ScreenH && BattleLayout.MyLife.Right <= BattleLayout.ScreenW, "自分のライフは右下 " + BattleLayout.MyLife);
                // バナーと対象選択のボタンは行の間（仕切りの帯）
                foreach (var b in new[] { BattleLayout.Banner, BattleLayout.SkipTargetButton, BattleLayout.CancelButton })
                    Check(b.Y >= BattleLayout.OppRowBottom && b.Bottom <= BattleLayout.MyRowTop, "仕切りの帯 " + b);
                // 画面内・互いに重ならない
                var all = BattleLayout.All().ToList();
                foreach (var kv in all) Check(kv.Value.X >= 0 && kv.Value.Y >= 0 && kv.Value.Right <= BattleLayout.ScreenW && kv.Value.Bottom <= BattleLayout.ScreenH, "画面内 " + kv.Key);
                for (int i = 0; i < all.Count; i++)
                    for (int j = i + 1; j < all.Count; j++)
                        Check(!all[i].Value.Overlaps(all[j].Value), "重なり " + all[i].Key + " / " + all[j].Key);
            });

            T("MC10-09 反応の単独発動とカード連動を、イベント列だけで見分ける（エンジンの順序は変えない）", () =>
            {
                // 単独発動（土＋闇）
                var b = new B(); var dead = b.Unit(0, "old_golem"); b.S.Players[0].Battle.Remove(dead); dead.Zone = Zone.Graveyard; b.S.Players[0].Graveyard.Add(dead);
                b.S.Players[0].Resonance[(int)CardColor.Earth] = 1; b.S.Players[0].Resonance[(int)CardColor.Dark] = 1;
                b.Hand(1, "squire");
                var g = b.E();
                var r = g.Apply(GameAction.React(0, CardColor.Earth, CardColor.Dark));
                Check(r.Ok, "react " + r.Reason);
                int idx = r.Events.FindIndex(e => e.Type == EventType.ReactionDeclared);
                Check(idx >= 0, "declared");
                Check(!PresentationCues.IsLinkedReaction(r.Events, idx), "単独");

                // カード連動（水＋水、知恵の潮）
                var b2 = new B(); b2.Energies(0, "coral_keeper", 4);
                b2.Hand(0, "wisdom_tide"); b2.Hand(0, "squirrel"); b2.Hand(0, "old_golem"); b2.Hand(0, "squire");
                b2.S.Players[0].Resonance[(int)CardColor.Water] = 1;
                var g2 = b2.E();
                var wid = b2.S.Players[0].Hand[0].Id;
                var la = g2.GetLegalActions(0).First(x => x.Type == ActionType.Play && x.CardId == wid && x.LinkedA >= 0 && !x.DiscardChosen);
                var r2 = g2.Apply(la);
                Check(r2.Ok, "linked " + r2.Reason);
                int idx2 = r2.Events.FindIndex(e => e.Type == EventType.ReactionDeclared);
                Check(idx2 >= 0, "declared linked");
                Check(PresentationCues.IsLinkedReaction(r2.Events, idx2), "連動");
                int ci = PresentationCues.LinkedCardIndex(r2.Events, idx2);
                Eq(wid, r2.Events[ci].CardId, "連動したカード");

                // 範囲外・別イベントは単独扱い
                Check(!PresentationCues.IsLinkedReaction(r2.Events, -1) && !PresentationCues.IsLinkedReaction(r2.Events, 0) && !PresentationCues.IsLinkedReaction(null, 0), "範囲外");
                // 相手の CardPlayed の直後は連動ではない
                var fake = new List<GameEvent>
                {
                    new GameEvent { Type = EventType.CardPlayed, Player = 1, CardId = 5 },
                    new GameEvent { Type = EventType.ReactionDeclared, Player = 0 },
                };
                Check(!PresentationCues.IsLinkedReaction(fake, 1), "相手のカードとは連動しない");
            });
        }
    }
}
