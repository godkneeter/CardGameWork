using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MiraesChronicle.Core;
using MiraesChronicle.Core.Presentation;

namespace MiraesChronicle.Tests
{
    /// <summary>
    /// MC-20261223-01 用語説明の吹き出しの位置、準備画面で選んだ行を見せるスクロール、CREDITS の 1 件ずつの形式。
    /// 画面での見た目は Player AutoTest（12b・15c・28 の写真）で確かめる。
    /// </summary>
    static partial class Program
    {
        static void RunMc1223Tests()
        {
            var screen = new LayoutBox(0, 0, 1920, 1080);

            T("MC1223 吹き出しはカードに重ならず画面内", () =>
            {
                // 拡大表示（600x840、中央から 30 下）・デッキ編集の詳細・対戦の右上の詳細
                var cards = new Dictionary<string, LayoutBox>
                {
                    { "拡大", new LayoutBox(660, 150, 600, 840) }, { "デッキ編集", new LayoutBox(1013, 146, 270, 378) }, { "対戦の詳細", BattleLayout.Detail },
                };
                foreach (var kv in cards)
                    foreach (float h in new[] { 60f, 160f, 300f })
                        for (float y = kv.Value.Y; y <= kv.Value.Bottom; y += 20)
                        {
                            var b = TooltipLayout.BesideCard(kv.Value, y, 480, h, 1920, 1080, 16, 8);
                            Check(!b.Overlaps(kv.Value) && screen.Contains(b), kv.Key + " " + b);
                            Eq(480f, b.W, kv.Key + " 幅は縮まない");
                        }
                Check(TooltipLayout.BesideCard(cards["拡大"], 600, 480, 100, 1920, 1080, 16, 8).X > 1260, "拡大は右側");
                Check(TooltipLayout.BesideCard(cards["対戦の詳細"], 300, 480, 100, 1920, 1080, 16, 8).Right < 1560, "右端のカードは左側へ回す");
            });

            T("MC1223 左右とも狭いときは広い側に縮める", () =>
            {
                var card = new LayoutBox(200, 100, 300, 400);
                var b = TooltipLayout.BesideCard(card, 300, 480, 100, 800, 600, 16, 8);
                Check(!b.Overlaps(card) && new LayoutBox(0, 0, 800, 600).Contains(b) && b.X > card.Right, b.ToString());
            });

            T("MC1223 どの行を選んでも全部見える・行の区切りに止まる", () =>
            {
                // BattleSetupScreen の値：高さ 118、間隔 128、余白 10、窓 690。中身の高さは ListContentHeight と同じ規則
                const float H = 118, P = 128, Pad = 10, View = 690;
                int rows = (DeckDefinitions.All.Count + 1 + 1) / 2;
                float full = Pad + rows * P, content = View + (float)Math.Ceiling((full - View) / P) * P;
                Check(full > View, "CPU の一覧はスクロールする");
                for (float start = 0; start <= content - View; start += 32)
                    for (int r = 0; r < rows; r++)
                    {
                        float o = ListReveal.OffsetFor(start, r, H, P, Pad, View, content);
                        Check(ListReveal.IsVisible(o, r, H, P, Pad, View), "行 " + r + " が見切れる（" + start + " → " + o + "）");
                        Check(o >= 0 && o <= content - View, "範囲内 " + o);
                        if (ListReveal.IsVisible(start, r, H, P, Pad, View)) Eq(start, o, "見えていれば動かさない");
                        else Eq(0f, o % P, "行の区切り");
                    }
                Check(!ListReveal.IsVisible(0, 5, H, P, Pad, View), "直す前：先頭のままだと 6 行目は下端で見切れる");
                Eq(P, ListReveal.OffsetFor(0, 5, H, P, Pad, View, content), "6 行目は 1 行だけ送る");
                Eq(0f, ListReveal.OffsetFor(0, 2, H, P, Pad, View, 400), "スクロールしない一覧は 0");
            });

            T("MC1223 CREDITS は 1 件ずつ出典・作者・ライセンス", () =>
            {
                string head = "key\tauthor\ticon\tsource\tlicense\tnote\n";
                string icon = "a\tlorc\tsun\thttps://game-icons.net/sun\tCC BY 3.0\n";
                string se = "se_x\tSomeone\tAudio/SE/se_x.wav\tFreesound「X」 https://freesound.org/s/1/\tCC BY 4.0\t改変: 音量調整\n";
                Eq("   - Lorc / sun  https://game-icons.net/sun  CC BY 3.0\n--\n   - Audio/SE/se_x.wav\n       出典: Freesound「X」 https://freesound.org/s/1/\n       作者: Someone\n       ライセンス: CC BY 4.0\n       備考: 改変: 音量調整",
                    CreditsGenerator.Generate("{{ICONS}}\n--\n{{OTHER}}", head + icon + se), "生成");
                var errors = new List<string>();
                CreditsGenerator.ParseManifest(head + icon + se, errors); Eq(0, errors.Count, "正しい台帳");
                CreditsGenerator.ParseManifest(head + "se_y\tSomeone\tAudio/SE/se_y.wav\t出典\n", errors); Eq(1, errors.Count, "ライセンスの列が無い素材はエラー");
            });

            T("MC1223 同梱の音源・画像・フォントは全部 CREDITS にある", () =>
            {
                string root = ProjectRoot;
                string res = Path.Combine(root, "MiraesChronicle", "Assets", "Resources");
                var rows = CreditsGenerator.ParseManifest(File.ReadAllText(Path.Combine(root, "docs", "art_manifest.tsv")));
                rows.RemoveAll(r => r.IsPending); // MC-20261224-02: 未入稿の予約行は同梱物ではない
                var listed = new HashSet<string>(rows.Where(r => !r.IsGameIcon).Select(r => r.FileName).Concat(rows.Where(r => r.IsGameIcon).Select(r => "CardArt/" + r.Key + ".png")));
                string credits = File.ReadAllText(Path.Combine(root, "docs", "CREDITS.txt"));
                var shipped = Directory.GetFiles(res, "*", SearchOption.AllDirectories).Where(f => !f.EndsWith(".meta") && !f.EndsWith("Credits.txt"))
                    .Select(f => Path.GetRelativePath(res, f).Replace('\\', '/')).ToList();
                var missing = shipped.Where(f => !listed.Contains(f) && !credits.Contains("   - " + f + "\n")).ToList();
                Eq("", string.Join(", ", missing), "台帳に無い同梱ファイル");
                var gone = listed.Where(f => !shipped.Contains(f)).ToList();
                Eq("", string.Join(", ", gone), "同梱していないのに台帳にある");
                foreach (var r in rows) Check(credits.Contains(CreditsGenerator.IconLine(r)), "CREDITS に無い: " + r.Key);
            });
        }
    }
}
