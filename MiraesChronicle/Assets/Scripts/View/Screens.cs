using System;
using System.Collections;
using System.Collections.Generic;
using MiraesChronicle.Core;
using MiraesChronicle.Core.Presentation;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace MiraesChronicle.View
{
    public enum ReturnTo { Title, DeckList, BattleSetup }

    /// <summary>画面遷移（タイトル / 対戦の準備 / マイデッキ一覧 / デッキ編集 / 対戦）。</summary>
    public static class ScreenRouter
    {
        static RectTransform stage;
        static GameObject current;
        /// <summary>対戦後の戻り先（ResultPanel と EscMenu が参照）。</summary>
        public static ReturnTo Return = ReturnTo.Title;
        /// <summary>マイデッキ一覧で選択中のデッキ ID（戻ったときに復元）。</summary>
        public static string SelectedUserDeckId;

        // v0.8 対戦の準備画面の前回の選択。v0.8b から settings.txt にも保存する（読むのは起動して最初の ShowBattleSetup、
        // 書くのは準備画面の「対戦開始」の後だけ: SettingsStore、PROPOSAL_v0.8b §5 §2）
        /// <summary>自分のデッキ（"preset:&lt;id&gt;" か "user:&lt;id&gt;"。null は未選択）。</summary>
        public static string SetupPlayer;
        /// <summary>CPU のデッキ（プリセット ID。null = ランダム）。</summary>
        public static string SetupCpu;
        /// <summary>MC-20261223-02: CPU の強さ（準備画面で選ぶ。settings.txt の setup.cpu_level）。</summary>
        public static CpuLevel SetupLevel = CpuLevels.Default;
        /// <summary>準備画面の「戻る」の行き先（タイトルかマイデッキ一覧）。</summary>
        public static ReturnTo SetupFrom = ReturnTo.Title;

        public const string PresetPrefix = "preset:", UserPrefix = "user:";
        public static string PresetKey(string id) { return PresetPrefix + id; }
        public static string UserKey(string id) { return UserPrefix + id; }

        public static void Init(RectTransform s) { stage = s; }
        public static RectTransform Stage { get { return stage; } }
        public static GameObject Current { get { return current; } }

        static void ClearCurrent()
        {
            if (current != null) UnityEngine.Object.Destroy(current);
            current = null;
            SfxPlayer.Menu();
            // MC-20261215-10: 画面切り替えの暗転（明けるまでクリックを受け付けない。新しい画面はすぐに作るので API は同期のまま）
            ScreenFader.FadeIn();
        }

        public static void ShowTitle()
        {
            ClearCurrent();
            Return = ReturnTo.Title;
            current = TitleScreen.Create(stage).gameObject;
        }

        public static DeckListScreen ShowDeckList(string selectId = null)
        {
            ClearCurrent();
            if (selectId != null) SelectedUserDeckId = selectId;
            var s = DeckListScreen.Create(stage, SelectedUserDeckId);
            current = s.gameObject;
            return s;
        }

        public static DeckEditScreen ShowDeckEdit(UserDeck deck, bool isNew)
        {
            ClearCurrent();
            var s = DeckEditScreen.Create(stage, deck, isNew);
            current = s.gameObject;
            return s;
        }

        /// <summary>
        /// 対戦の準備画面（インタフェース ⑦）。playerKey を渡すとそのデッキを選んだ状態で開く（null なら前回の選択）。
        /// from は準備画面の「戻る」の行き先。ReturnTo.BattleSetup（対戦後に戻ったとき）は前の行き先を保つ。
        /// </summary>
        public static BattleSetupScreen ShowBattleSetup(string playerKey = null, ReturnTo from = ReturnTo.Title)
        {
            ClearCurrent();
            if (from != ReturnTo.BattleSetup) SetupFrom = from;
            // 保存していた選択はこの起動で 1 回だけ読む。マイデッキ一覧の「このデッキで対戦」でも CPU を戻せるよう、playerKey の上書きより前（B M-1）
            SettingsStore.LoadSetupOnce();
            if (playerKey != null) SetupPlayer = playerKey;
            var s = BattleSetupScreen.Create(stage);
            current = s.gameObject;
            return s;
        }

        /// <summary>選択のキーから対戦用のデッキを作る（見つからなければ null）。</summary>
        public static DeckSpec ResolveKey(string key)
        {
            if (string.IsNullOrEmpty(key)) return null;
            if (key.StartsWith(PresetPrefix, StringComparison.Ordinal))
            {
                var d = DeckDefinitions.Get(key.Substring(PresetPrefix.Length));
                return d != null ? DeckSpec.FromPreset(d) : null;
            }
            if (key.StartsWith(UserPrefix, StringComparison.Ordinal))
            {
                DeckStore.EnsureInit();
                var u = DeckStore.Find(key.Substring(UserPrefix.Length));
                return u != null ? DeckSpec.FromUser(u) : null;
            }
            return null;
        }

        /// <summary>「ランダム」の相手。自分がプリセットなら同じデッキは除く（明示的に選んだときは同じでもよい: review_C S-8）。</summary>
        public static DeckSpec PickRandomCpu(DeckSpec player)
        {
            var others = new List<DeckDefinition>();
            foreach (var d in DeckDefinitions.All) if (!(player != null && player.IsPreset && d.Id == player.PresetId)) others.Add(d);
            if (others.Count == 0) others.AddRange(DeckDefinitions.All);
            return DeckSpec.FromPreset(others[UnityEngine.Random.Range(0, others.Count)]);
        }

        /// <summary>対戦開始。デッキは入口で再検証し、無効なら理由を出して戻る。cpu が null ならランダム。</summary>
        public static bool StartBattle(DeckSpec player, DeckSpec cpu, ReturnTo ret)
        {
            string why = BattleBlockReason(player);
            if (why != null)
            {
                Debug.LogWarning("[EnergyCharge] 対戦を開始できません: " + why);
                ShowStartFailure(player, ret, "このデッキは対戦に使えません", why);
                return false;
            }
            if (cpu == null) cpu = PickRandomCpu(player);
            ClearCurrent();
            Return = ret;
            int seed = Environment.TickCount & 0x7fffffff;
            var fieldColor = BattleField.MainColor(player.Cards);
            var bs = BattleScreen.Create(stage, player, cpu, false, seed, fieldColor, SetupLevel);
            if (bs == null)
            {
                ShowStartFailure(player, ret, "対戦を開始できませんでした", "対戦相手のデッキが無効です。");
                return false;
            }
            current = bs.gameObject;
            return true;
        }

        static void ShowStartFailure(DeckSpec player, ReturnTo ret, string title, string body)
        {
            if (ret == ReturnTo.DeckList)
            {
                var list = ShowDeckList(player != null ? player.UserDeckId : null);
                list.ShowNotice(title, body);
            }
            else
            {
                var setup = ShowBattleSetup(null, ReturnTo.BattleSetup);
                setup.ShowNotice(title, body);
            }
        }

        /// <summary>対戦に使えない理由（使えるなら null）。</summary>
        public static string BattleBlockReason(DeckSpec d)
        {
            if (d == null || d.Cards == null) return "デッキがありません";
            var chk = DeckRules.Check(d.Cards);
            if (chk.IsValid) return null;
            var sb = new System.Text.StringBuilder();
            foreach (var i in chk.Issues) if (i.IsError) { if (sb.Length > 0) sb.Append("\n"); sb.Append(i.Text); }
            return sb.ToString();
        }

        public static BattleScreen StartAuto(string deckA, string deckB, int seed)
        {
            return StartAuto(DeckSpec.FromPreset(DeckDefinitions.Get(deckA)), DeckSpec.FromPreset(DeckDefinitions.Get(deckB)), seed);
        }

        public static BattleScreen StartAuto(DeckSpec a, DeckSpec b, int seed)
        {
            ClearCurrent();
            var bs = BattleScreen.Create(stage, a, b, true, seed);
            current = bs != null ? bs.gameObject : null;
            return bs;
        }

        /// <summary>対戦後の戻り先へ。準備画面は前回の選択のまま開く。</summary>
        public static void GoBack()
        {
            if (Return == ReturnTo.DeckList) ShowDeckList();
            else if (Return == ReturnTo.BattleSetup) ShowBattleSetup(null, ReturnTo.BattleSetup);
            else ShowTitle();
        }

        /// <summary>戻り先のボタンの文言。</summary>
        public static string BackLabel(ReturnTo r)
        {
            switch (r)
            {
                case ReturnTo.DeckList: return "デッキ一覧へ戻る";
                case ReturnTo.BattleSetup: return "対戦の準備へ戻る";
                default: return "タイトルへ戻る";
            }
        }
    }

    /// <summary>
    /// タイトル画面（MC-20261215-10 裁定2：起動時の最初の画面。メニューは「対戦開始」「デッキ編集」「設定」の 3 つ）。
    /// 遊び方・クレジット・音量は「設定」の中に入れた。ロゴと背景は Resources/Graphics/logo・bg_title があれば使い、
    /// 無ければ現行の仮表示（文字のタイトルとグラデーション＋属性アイコン）のまま。
    /// </summary>
    public static class TitleScreen
    {
        /// <summary>設定パネルの名前（AutoTest が「設定 → クレジット」の導線をたどる）。</summary>
        public const string SettingsPanelPath = "SettingsShade/Settings";
        /// <summary>設定パネルの「相手の速さ」ボタンの名前（MC-20261217-06。AutoTest 用）。</summary>
        public const string CpuPaceButtonName = "CpuPace";

        public static RectTransform Create(RectTransform stage)
        {
            var root = UIFactory.Rect(stage, "TitleScreen");
            UIFactory.Stretch(root);
            var bgTex = GraphicsProvider.Get(CardSkin.TitleBackgroundKey);
            if (bgTex != null)
            {
                var bgArt = UIFactory.Raw(root, "BgArt", bgTex, Color.white);
                UIFactory.Stretch(bgArt.rectTransform);
                bgArt.raycastTarget = true;
            }
            else
            {
                // 素材の差し替え箇所：Resources/Graphics/bg_title.png（未納品のため仮表示）
                var bg = UIFactory.Image(root, "Bg", new Color(0.10f, 0.09f, 0.16f), SpriteFactory.Gradient, true);
                UIFactory.Stretch(bg.rectTransform);

                // 装飾: 属性のアイコン（無属性以外。ColorOrder の順。v0.8 で 6 色）
                var deco = Rules.NonNeutralColors;
                float size = 240, pitch = deco.Count > 1 ? (1920f - 120 - size) / (deco.Count - 1) : 0;
                for (int i = 0; i < deco.Count; i++)
                {
                    var col = deco[i];
                    var tex = CardArtProvider.ColorIcon(col);
                    if (tex == null) continue;
                    var k = Palette.Of(col);
                    var r = UIFactory.Raw(root, "Deco" + i, tex, new Color(k.r, k.g, k.b, 0.18f));
                    UIFactory.Place(r.rectTransform, 60 + i * pitch, 30, size, size);
                }
            }

            var logoTex = GraphicsProvider.Get(CardSkin.TitleLogoKey);
            if (logoTex != null)
            {
                var logo = UIFactory.Raw(root, "Logo", logoTex, Color.white);
                float lh = 230, lw = Mathf.Min(1400f, lh * logoTex.width / Mathf.Max(1f, logoTex.height));
                UIFactory.Place(logo.rectTransform, (1920 - lw) / 2, 40, lw, lh);
            }
            else
            {
                // 素材の差し替え箇所：Resources/Graphics/logo.png（未納品のため文字のタイトル）
                var title = UIFactory.Text(root, "Title", "ミラエス・クロニクル", 84, Palette.Accent, TextAnchor.MiddleCenter, FontStyle.Bold);
                UIFactory.Place(title.rectTransform, 0, 70, 1920, 120);
                UIFactory.AddOutline(title, new Color(0.3f, 0.1f, 0f), 3f);
                var sub = UIFactory.Text(root, "Sub", "手札をエネルギーにチャージして戦う、1対1のカードバトル", 30, Palette.Text);
                UIFactory.Place(sub.rectTransform, 0, 190, 1920, 50);
            }

            var pick = UIFactory.Text(root, "Pick", "「対戦開始」で自分のデッキと CPU のデッキを選んで対戦／「デッキ編集」で自作デッキの作成と編集", 26, Palette.TextDim);
            UIFactory.Place(pick.rectTransform, 0, 282, 1920, 50);
            UIFactory.AddOutline(pick, new Color(0, 0, 0, 0.6f), 1.5f);

            // メニュー（縦に 3 個。中央 x=730、幅 460）。ボタン素材があれば 3 状態の絵にする
            float bx = 730, bw = 460, bh = 104, by = 400, gap = 34;
            var battle = UIFactory.Button(root, "Battle", "対戦開始", 40, new Color(0.20f, 0.55f, 0.32f), () => ScreenRouter.ShowBattleSetup(null, ReturnTo.Title));
            UIFactory.Place((RectTransform)battle.transform, bx, by, bw, bh);
            UIFactory.AddOutline(battle.targetGraphic, Palette.Accent, 2f);
            var mine = UIFactory.Button(root, "MyDecks", "デッキ編集", 36, Palette.Button, () => ScreenRouter.ShowDeckList());
            UIFactory.Place((RectTransform)mine.transform, bx, by + (bh + gap), bw, bh);
            var settings = UIFactory.Button(root, "Settings", "設定", 36, Palette.PanelLight, () => ShowSettings(root));
            UIFactory.Place((RectTransform)settings.transform, bx, by + 2 * (bh + gap), bw, bh);
            UIFactory.ApplyButtonArt(battle);
            UIFactory.ApplyButtonArt(mine);
            UIFactory.ApplyButtonArt(settings);

            var quit = UIFactory.Button(root, "Quit", "終了", 24, Palette.Danger, () => Application.Quit());
            UIFactory.Place((RectTransform)quit.transform, 1660, 980, 200, 64);

            var ver = UIFactory.Text(root, "Ver", GameVersion.Label + "  ／  Unity 6.3", 18, Palette.TextDim, TextAnchor.LowerLeft);
            UIFactory.Place(ver.rectTransform, 24, 1020, 600, 40);
            return root;
        }

        /// <summary>設定（音量・遊び方・クレジット）。タイトルの上に重ね、「閉じる」でタイトルへ戻る。</summary>
        public static RectTransform ShowSettings(RectTransform root)
        {
            var existing = root.Find(SettingsPanelPath);
            if (existing != null) return (RectTransform)existing;
            var panel = HowToPanel.Modal(root, "Settings", 900, 660);
            var head = UIFactory.Text(panel, "Head", "設定", 44, Palette.Accent, TextAnchor.MiddleCenter, FontStyle.Bold);
            UIFactory.Place(head.rectTransform, 0, 20, 900, 70);
            void Row(string key, string label, float y)
            {
                int Read() => key == SettingsCodec.KeyBgm ? SettingsStore.Bgm : SettingsStore.Se;
                var text = UIFactory.Text(panel, key, label + " " + Read() + "%", 30, Palette.Text);
                UIFactory.Place(text.rectTransform, 280, y, 340, 76);
                void Change(int delta)
                {
                    bool saved = SettingsStore.SaveVolume(key, Read() + delta);
                    text.text = label + " " + Read() + (saved ? "%" : "%（保存不可）");
                }
                var minus = UIFactory.Button(panel, "Minus", "−", 36, Palette.Button, () => Change(-10));
                var plus = UIFactory.Button(panel, "Plus", "＋", 36, Palette.Button, () => Change(10));
                UIFactory.Place((RectTransform)minus.transform, 160, y, 100, 76);
                UIFactory.Place((RectTransform)plus.transform, 640, y, 100, 76);
            }
            Row(SettingsCodec.KeyBgm, "BGM", 110);
            Row(SettingsCodec.KeySe, "効果音", 210);
            var how = UIFactory.Button(panel, "HowTo", "遊び方", 30, Palette.PanelLight, () => HowToPanel.Show(root));
            UIFactory.Place((RectTransform)how.transform, 160, 330, 280, 80);
            var credits = UIFactory.Button(panel, "Credits", "クレジット", 30, Palette.PanelLight, () => CreditsPanel.Show(root));
            UIFactory.Place((RectTransform)credits.transform, 460, 330, 280, 80);
            // MC-20261217-06: 開発者用の加速。相手（CPU）の所作の間を入れない「高速」と、既定の「通常」を切り替える（対戦中は F8 でも切り替え）
            Button pace = null;
            string PaceLabel() => "相手の速さ：" + (SettingsStore.CpuFast ? "高速（開発者用）" : "通常");
            pace = UIFactory.Button(panel, CpuPaceButtonName, PaceLabel(), 26, Palette.PanelLight, () =>
            {
                bool saved = SettingsStore.SaveCpuPace(!SettingsStore.CpuFast);
                UIFactory.SetButtonLabel(pace, PaceLabel() + (saved ? "" : "（保存不可）"));
            });
            UIFactory.Place((RectTransform)pace.transform, 160, 426, 580, 70);
            var close = UIFactory.Button(panel, "Close", "閉じる", 28, Palette.Danger, () => UnityEngine.Object.Destroy(panel.parent.gameObject));
            UIFactory.Place((RectTransform)close.transform, 300, 530, 300, 80);
            return panel;
        }
    }

    public static class HowToPanel
    {
        static readonly string[] Pages =
        {
            "<b>勝利条件</b>\n\n相手のライフ（初期20）を0にすれば勝ち。山札が空のときにカードを引こうとすると負けになります。\n\nタイトルの「対戦開始」で、自分とCPUのデッキを選びます。「デッキ編集」では、40〜60枚で自分のデッキを作れます。同じカードは4枚までです。\n\n最初の手札は5枚。マリガンで引き直すカードを選べます。先攻は最初のターンだけカードを引きません。後攻は、自分の最初のターンのはじめに、カードを追加でもう1枚引きます。",
            "<b>チャージとエネルギー</b>\n\n通常は自分のターンに1回、手札を1枚「チャージ」すると、そのターンから使えるエネルギーになります。複合属性のカードは、どの属性でチャージするか選びます。\n\nカードを使うには、コストぶんのエネルギーをタップします。火のカードなら火を1枚以上、火と風のカードなら火と風をそれぞれ1枚以上使います。無属性のカードには属性の条件がありません。\n\n使ったエネルギーは次の自分のターンの開始時に回復します。",
            "<b>属性（7つ）</b>\n\nカードの属性は、カード詳細の種別の行で確認できます。\n\n火：疾風やダメージで攻める\n水：カードを引く、ユニットを手札に戻す\n風：ユニットを育てる、エネルギーを増やす\n土：高い体力や軽減1で攻撃に耐える\n光：ライフを回復する、仲間を守る\n闇：ユニットを破壊する、相手の手札を減らす\n無：どの属性のエネルギーでも使える",
            "<b>残響と反応</b>\n\n無以外の属性でチャージすると、その属性の「残響」が1個生まれます。残響は合計6個まで。あふれるときは、消す残響を選びます。\n\n残響が2個たまったら「反応を宣言」を選んでみましょう。同じ属性でも違う属性でも、2個の組み合わせで効果が変わります。\n\n「反応と連動して使う」なら、使うカードの属性と残響1個を組み合わせて反応を起こせます。",
            "<b>境界融合</b>\n\n反応を起こすと融合度が上がり、境界融合が進みます。段階は「接触」「交錯」「融合」「特異点」の順です。\n\n「交錯」に達すると、ターン開始時に融合カードが2枚提示されます。使いたいカードを1枚選んで手札に加えましょう。融合カードはデッキ編集では入れられません。",
            "<b>ユニットと攻撃</b>\n\nユニットは場に出たターンは攻撃できません。次の自分のターンから、相手プレイヤーか相手ユニットを攻撃できます。攻撃するとタップします。\n\nユニット同士は互いの攻撃力ぶんダメージを与え合い、体力が0以下になると破壊されます。\n\n<b>疾風</b>：出たターンから攻撃できる\n<b>攻撃誘引</b>：相手はこの能力を持つユニットを先に攻撃する（隠匿中は無効）",
            "<b>ダメージと効果</b>\n\n<b>貫通</b>：ユニットを攻撃して余ったダメージを相手プレイヤーに与える\n<b>吸収</b>：戦闘で実際に与えたダメージぶん自分のライフを回復する。ライフは20を超えてもよい\n<b>軽減1（恒常）</b>：受けるダメージを毎回1減らす\n<b>吸命</b>：相手にダメージを与え、自分のライフを回復する\n<b>手札破壊</b>：相手の手札を捨てさせる\n<b>登場時／破壊時</b>：場に出た時／破壊された時に効果を発揮する",
            "<b>操作方法</b>\n\n・手札をクリック →「使う」か「チャージ」を選ぶ\n・対象が必要なカードは、赤く光る対象をクリック\n・光っている自分のユニットをクリック → 攻撃対象をクリック\n・右クリック / ESC でキャンセル、ESC でメニュー（降参など）\n・カードにマウスを乗せると右側に詳細を表示\n・やることが終わったら「ターン終了」",
        };

        /// <summary>ページ数（AutoTest 用）。</summary>
        public static int PageCount { get { return Pages.Length; } }
        /// <summary>ページの本文（AutoTest と配置の確認用）。</summary>
        public static string PageText(int i) { return Pages[i]; }

        public static void Show(RectTransform parent)
        {
            var root = Modal(parent, "HowTo", 1200, 760);
            int page = 0;
            var body = UIFactory.Text(root, "Body", "", 30, Palette.Text, TextAnchor.UpperLeft);
            UIFactory.Place(body.rectTransform, 60, 50, 1080, 560);
            var pageText = UIFactory.Text(root, "Page", "", 24, Palette.TextDim);
            UIFactory.Place(pageText.rectTransform, 500, 640, 200, 60);
            UnityAction refresh = () => { body.text = Pages[page]; pageText.text = (page + 1) + " / " + Pages.Length; };
            var prev = UIFactory.Button(root, "Prev", "前へ", 26, Palette.PanelLight, () => { page = Mathf.Max(0, page - 1); refresh(); });
            UIFactory.Place((RectTransform)prev.transform, 280, 640, 200, 64);
            var next = UIFactory.Button(root, "Next", "次へ", 26, Palette.Button, () => { page = Mathf.Min(Pages.Length - 1, page + 1); refresh(); });
            UIFactory.Place((RectTransform)next.transform, 720, 640, 200, 64);
            var close = UIFactory.Button(root, "Close", "閉じる", 24, Palette.Danger, () => UnityEngine.Object.Destroy(root.parent.gameObject));
            UIFactory.Place((RectTransform)close.transform, 1000, 640, 160, 64);
            refresh();
        }

        public static RectTransform Modal(RectTransform parent, string name, float w, float h)
        {
            var shade = UIFactory.Image(parent, name + "Shade", new Color(0, 0, 0, 0.7f), null, true);
            UIFactory.Stretch(shade.rectTransform);
            var panel = UIFactory.Panel(shade.transform, name, new Color(0.10f, 0.11f, 0.17f, 0.98f));
            UIFactory.Center(panel.rectTransform, w, h);
            UIFactory.AddOutline(panel, Palette.Accent, 2f);
            var rt = panel.rectTransform;
            return rt;
        }
    }

    public static class CreditsPanel
    {
        /// <summary>開いたクレジットの部品（AutoTest が本文・スクロール・閉じる処理に届くように。PROPOSAL_v0.7b §9 B-AT-1）。</summary>
        public sealed class Handle
        {
            /// <summary>モーダル全体（影。Destroy すると閉じる）。</summary>
            public GameObject Root;
            public List<Text> Parts;
            public Text Body => Parts[0];
            public ScrollRect Scroll;
            public RectTransform Viewport;
            public RectTransform Content;
            public Button Close;
            /// <summary>表示している本文（Resources/Credits.txt。無ければ代わりの文）。</summary>
            public string Source;
            public bool IsOpen { get { return Root != null; } }
        }

        /// <summary>最後に開いたクレジット（タイトルのボタンから開いたときに AutoTest が参照する）。</summary>
        public static Handle Last { get; private set; }

        public static Handle Show(RectTransform parent)
        {
            var root = HowToPanel.Modal(parent, "Credits", 1300, 860);
            var title = UIFactory.Text(root, "Title", "クレジット", 40, Palette.Accent, TextAnchor.MiddleCenter, FontStyle.Bold);
            UIFactory.Place(title.rectTransform, 0, 20, 1300, 60);
            var asset = Resources.Load<TextAsset>("Credits");
            string text = asset != null && !string.IsNullOrEmpty(asset.text) ? asset.text : "Credits.txt が見つかりません";

            var viewport = UIFactory.Rect(root, "Viewport");
            UIFactory.Place(viewport, 40, 90, 1220, 660);
            viewport.gameObject.AddComponent<RectMask2D>();
            var vimg = viewport.gameObject.AddComponent<Image>(); vimg.color = new Color(0, 0, 0, 0.25f);
            var content = UIFactory.Rect(viewport, "Content");
            content.anchorMin = new Vector2(0, 1); content.anchorMax = new Vector2(1, 1); content.pivot = new Vector2(0.5f, 1);
            content.offsetMin = new Vector2(16, 0); content.offsetMax = new Vector2(-16, 0);
            // uGUI の 1 メッシュあたりの頂点数制限を超えないよう、行の境目で分ける。
            const int maxChars = 8000;
            var parts = new List<Text>();
            for (int start = 0; start < text.Length;)
            {
                int end = Math.Min(start + maxChars, text.Length);
                if (end < text.Length)
                {
                    int newline = text.LastIndexOf('\n', end - 1, end - start);
                    if (newline >= start) end = newline + 1;
                }
                var part = UIFactory.Text(content, "Text", text.Substring(start, end - start), 22, Palette.Text, TextAnchor.UpperLeft);
                part.supportRichText = false;
                parts.Add(part);
                start = end;
            }
            var vl = content.gameObject.AddComponent<VerticalLayoutGroup>();
            vl.childControlHeight = true; vl.childControlWidth = true; vl.childForceExpandHeight = false;
            vl.padding = new RectOffset(0, 0, 12, 12);
            content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            var sr = viewport.parent.gameObject.AddComponent<ScrollRect>();
            sr.viewport = viewport; sr.content = content; sr.horizontal = false; sr.scrollSensitivity = 40; sr.movementType = ScrollRect.MovementType.Clamped;

            var close = UIFactory.Button(root, "Close", "閉じる", 26, Palette.Danger, () => UnityEngine.Object.Destroy(root.parent.gameObject));
            UIFactory.Place((RectTransform)close.transform, 550, 770, 200, 64);

            var h = new Handle { Root = root.parent.gameObject, Parts = parts, Scroll = sr, Viewport = viewport, Content = content, Close = close, Source = text };
            Last = h;
            return h;
        }
    }

    public static class ResultPanel
    {
        /// <summary>
        /// 結果画面。back は戻り先（タイトル以外のとき）のボタン、backLabel はその文言。
        /// 準備画面から来たときは「デッキを変えて対戦」（前回の選択のまま準備画面へ: review_C S-7）。
        /// </summary>
        public static void Show(RectTransform overlay, GameState s, UnityAction rematch, UnityAction title, UnityAction back = null, string matchInfo = null, string backLabel = null)
        {
            float h = back != null ? 640 : 560;
            var root = HowToPanel.Modal(overlay, "Result", 900, h);
            string head; Color c;
            if (s.Winner == BattleScreen.Human) { head = "勝利！"; c = Palette.Accent; }
            else if (s.Winner == BattleScreen.Cpu) { head = "敗北…"; c = new Color(0.6f, 0.65f, 0.9f); }
            else { head = "引き分け"; c = Palette.Text; }
            // MC-20261215-10: 勝敗が一目で分かる演出（見出しの後ろの光、パネルの拡大表示、見出しの脈動）。入力は止めない
            var glow = UIFactory.Image(root, "HeadGlow", new Color(c.r, c.g, c.b, 0.30f), SpriteFactory.Circle);
            UIFactory.Place(glow.rectTransform, 150, 10, 600, 170);
            var t = UIFactory.Text(root, "Head", head, 96, c, TextAnchor.MiddleCenter, FontStyle.Bold);
            UIFactory.Place(t.rectTransform, 0, 20, 900, 150);
            UIFactory.AddOutline(t, Color.black, 3f);
            if (CoroutineHost.Instance != null) CoroutineHost.Start(Reveal(root, t.rectTransform, glow, s.Winner == BattleScreen.Human));
            var me = s.Players[BattleScreen.Human];
            string info = GameEngine.ReasonText(s.OverReason) + "\n\n" +
                "ターン数：" + s.PlayerTurnOf(BattleScreen.Human) + "　／　あなたが与えたダメージ：" + me.DamageDealt + "\n" +
                (matchInfo != null ? matchInfo + "\n" : "") +
                "seed：" + s.Seed;
            var body = UIFactory.Text(root, "Info", info, 26, Palette.Text);
            body.supportRichText = false;
            UIFactory.Place(body.rectTransform, 40, 170, 820, 230);
            var b1 = UIFactory.Button(root, "Rematch", "もう一度（同じデッキ・同じ相手）", 24, Palette.Button, rematch);
            if (back == null)
            {
                UIFactory.Place((RectTransform)b1.transform, 60, 430, 400, 80);
                UIFactory.ApplyButtonArt(b1);
                var b2 = UIFactory.Button(root, "Title", "タイトルへ", 26, Palette.PanelLight, title);
                UIFactory.Place((RectTransform)b2.transform, 480, 430, 360, 80);
            }
            else
            {
                // 2 段: 上段 = もう一度（幅広）、下段 = 戻り先 / タイトルへ
                UIFactory.Place((RectTransform)b1.transform, 150, 420, 600, 76);
                UIFactory.ApplyButtonArt(b1);
                var b3 = UIFactory.Button(root, "Back", backLabel ?? "デッキ一覧へ", 26, Palette.Button, back);
                UIFactory.Place((RectTransform)b3.transform, 150, 520, 290, 76);
                var b2 = UIFactory.Button(root, "Title", "タイトルへ", 26, Palette.PanelLight, title);
                UIFactory.Place((RectTransform)b2.transform, 460, 520, 290, 76);
            }
        }

        /// <summary>結果パネルの登場（拡大）と見出しの演出（勝ちは大きく弾み、負けは沈む）。光は 3 秒脈動する。</summary>
        static IEnumerator Reveal(RectTransform panel, RectTransform head, Image glow, bool win)
        {
            var shade = panel != null ? panel.parent : null;
            var g = shade != null ? shade.gameObject.AddComponent<CanvasGroup>() : null;
            float d = PresentationTiming.ResultReveal;
            yield return Tweener.Run(d, k =>
            {
                float e = Tweener.EaseOut(k);
                if (g != null) g.alpha = k;
                if (panel != null) panel.localScale = Vector3.one * Mathf.LerpUnclamped(0.75f, 1f, e);
                if (head != null && win) head.localScale = Vector3.one * Mathf.LerpUnclamped(1.6f, 1f, e);
                if (head != null && !win) head.anchoredPosition = new Vector2(0, -20 - 30f * (1 - e));
            });
            float t = 0;
            while (glow != null && t < 3f)
            {
                t += Time.unscaledDeltaTime;
                var col = glow.color;
                glow.color = new Color(col.r, col.g, col.b, 0.22f + 0.12f * Mathf.Sin(t * 4f));
                yield return null;
            }
        }
    }

    /// <summary>
    /// MC-20261215-10: 画面遷移の基本演出（暗転から明ける）。最前面の専用キャンバスに幕を置き、明けるまで（PresentationTiming.ScreenFadeIn）
    /// クリックを幕で受け止めて、遷移中にボタンが二重に押されないようにする。画面の生成は同期のまま（ScreenRouter の戻り値・AutoTest に影響しない）。
    /// </summary>
    public static class ScreenFader
    {
        static CanvasGroup group;
        static Coroutine running;
        /// <summary>幕が出ている（遷移中）。</summary>
        public static bool Busy { get; private set; }

        static void Ensure()
        {
            if (group != null) return;
            var canvas = UIFactory.Canvas("FadeCanvas", 1000);
            var curtain = UIFactory.Image(canvas.transform, "Curtain", Color.black, null, true);
            UIFactory.Stretch(curtain.rectTransform);
            group = curtain.gameObject.AddComponent<CanvasGroup>();
            group.alpha = 0;
            curtain.gameObject.SetActive(false);
        }

        public static void FadeIn()
        {
            if (CoroutineHost.Instance == null) return;
            Ensure();
            if (running != null) CoroutineHost.Instance.StopCoroutine(running);
            running = CoroutineHost.Start(Run());
        }

        static IEnumerator Run()
        {
            Busy = true;
            group.gameObject.SetActive(true);
            group.blocksRaycasts = true;
            group.alpha = PresentationTiming.ScreenFadeStartAlpha;
            yield return Tweener.Fade(group, PresentationTiming.ScreenFadeStartAlpha, 0f, PresentationTiming.ScreenFadeIn);
            group.blocksRaycasts = false;
            group.gameObject.SetActive(false);
            Busy = false;
            running = null;
        }
    }

    /// <summary>ESC メニュー（続ける / 降参 / タイトルへ）。</summary>
    public sealed class EscMenu : MonoBehaviour
    {
        GameObject panel;
        BattleScreen owner;

        public static EscMenu Create(RectTransform overlay, BattleScreen owner)
        {
            var host = UIFactory.Rect(overlay, "EscMenuHost");
            UIFactory.Stretch(host);
            var m = host.gameObject.AddComponent<EscMenu>();
            m.owner = owner;
            var root = HowToPanel.Modal(host, "EscMenu", 520, 420);
            m.panel = root.parent.gameObject;
            var t = UIFactory.Text(root, "Title", "メニュー", 38, Palette.Accent, TextAnchor.MiddleCenter, FontStyle.Bold);
            UIFactory.Place(t.rectTransform, 0, 20, 520, 60);
            var b1 = UIFactory.Button(root, "Resume", "続ける", 28, Palette.Button, () => m.Toggle());
            UIFactory.Place((RectTransform)b1.transform, 90, 100, 340, 72);
            var b2 = UIFactory.Button(root, "Concede", "降参する", 28, Palette.Danger, () => { m.Toggle(); owner.Concede(); });
            UIFactory.Place((RectTransform)b2.transform, 90, 190, 340, 72);
            var b3 = UIFactory.Button(root, "Title", ScreenRouter.BackLabel(ScreenRouter.Return), 28, Palette.PanelLight, () => ScreenRouter.GoBack());
            UIFactory.Place((RectTransform)b3.transform, 90, 280, 340, 72);
            m.panel.SetActive(false);
            return m;
        }

        public bool IsOpen { get { return panel != null && panel.activeSelf; } }

        public void Toggle()
        {
            if (panel == null) return;
            panel.SetActive(!panel.activeSelf);
            panel.transform.parent.SetAsLastSibling();
        }
    }
}
