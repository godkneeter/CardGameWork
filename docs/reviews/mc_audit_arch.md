# ミラエス・クロニクル移行調査: アーキテクチャ（mc_audit_arch）

- 対象: 作業コピー `/home/claude/work`（GameVersion 1.3.1、`EnergyChargeDuel/Assets/Scripts/Core/GameVersion.cs:9`）。ソースと資料は変更していない。
- 目的: (1) 7 属性（火・水・風・土・光・闇・無）への改名、(2) 勢力・文明・種族の導入、(3) 正式名称「ミラエス・クロニクル」への変更について、影響範囲と設計案をまとめる。
- 行番号は 2026-12-07 時点の作業コピーのもの。パスは `Assets/` 始まりなら `EnergyChargeDuel/Assets/` の下。

---

## 0. 結論（先に要点）

1. **保存ファイルには属性の数値も名前も入っていない。** decks.txt はカード ID、settings.txt はプリセット ID とユーザーデッキ ID、baseline CSV はプリセット ID だけを持つ。このため **表示名だけの改名（炎→火、森→風）なら保存データと対戦結果は壊れない。**
2. **`CardColor` の数値（Fire=0, Water=1, Nature=2 …）は変えてはいけない。** 配列の添字と、エネルギー支払いの同点処理に使われている。値を変えると CPU の支払い選択が変わり、baseline_v06/v08 の照合が 1 行単位で崩れる。
3. **ID（カード ID・プリセット ID）は変えない。** `fire_nature`・`mono_nature`・`earth_pulse` などは「森」「炎」を含むが、保存データと baseline のキーになっている。読み込み時に未知 ID は捨てられる（`UserDeck.cs:236,254`）。
4. **「森→風」は名前の変更では済まない。** 森の 16 枚はカード名・絵（three-leaves など）・役割（加速・強化・大型）がどれも「森」の世界観でできている。改名か作り直しかを、先に設計レビューで決める必要がある（§2.6）。
5. 勢力・種族は **CardDefinition に文字列 ID の項目を足し、レジストリ（データ表）で管理する** のがよい。enum は使わない。効果の対象条件は `EffectSpec` に任意の `TargetFilter` を足して表す。カード定義の外部データ化は段階的に進める（§3）。
6. 正式名称は **見える所（タイトル・README_PLAYER・CREDITS・ウィンドウ名・exe 名）は変える**。**内部の名前（名前空間 `EnergyCharge.*`・asmdef・Unity プロジェクトのフォルダ・ファイル形式のマジック `ECD-DECKS`・`Build_Unity6`）は変えない**。productName を変えると AppData の保存先が変わるので、旧パスからの移行処理とセットで行う（§4）。

---

## 1. アセンブリ構成と主要クラス

### 1.1 依存図

```
                 ┌──────────────────────────┐
                 │ EnergyCharge.Core        │  noEngineReferences=true, references=[]
                 │  ルール・データ・保存形式 │  （Core/EnergyCharge.Core.asmdef）
                 └──────────▲───────────────┘
                            │
                 ┌──────────┴───────────────┐
                 │ EnergyCharge.AI          │  noEngine, refs=[Core]
                 └───▲──────────────▲───────┘
                     │              │
   ┌─────────────────┴──┐   ┌───────┴────────────────────────┐
   │ EnergyCharge.Sim   │   │ EnergyCharge.View              │  Engine あり, refs=[Core, AI, UnityEngine.UI]
   │ noEngine,          │   │ uGUI をコードで構築・保存先の IO │  ※ Sim は参照しない
   │ refs=[Core, AI]    │   └───────▲────────────────────────┘
   └────────▲───────────┘           │
            └──────────┬────────────┘
                 ┌─────┴───────────────────────┐
                 │ EnergyCharge.EditorTools    │  Editor のみ, refs=[Core, AI, Sim, View, UnityEngine.UI]
                 └─────────────────────────────┘

dotnet テスト（dotnet/build_tests.sh:8）: Core + AI + Sim のソースと Tests/*.cs を csc で 1 つの exe にまとめてコンパイルする。
View は dotnet ではテストできない。代わりに AutoTestRunner（Bootstrap.cs:111-1344）が再生中に自己テストを行う。
```

- asmdef 間の参照は **名前で** 書かれている（`"references": ["EnergyCharge.Core"]`。GUID 参照ではない）。
- 層の分け方はきれいで、Core/AI/Sim が UnityEngine に依存していないことはこの移行でも大きな利点になる。データ駆動化しても、パーサーを Core に置けば dotnet テストでそのまま確かめられる。

### 1.2 主要クラスの責務

| アセンブリ | ファイル（行数） | クラス | 責務 |
|---|---|---|---|
| Core | `Core/Enums.cs` (70) | CardColor, Keyword, EffectKind, TargetRule など | 列挙。`CardColor` は値を固定する前提（:5-6 のコメント） |
| Core | `Core/CardDefinition.cs` (53) | EffectSpec, CardDefinition | 不変のカード定義（Id, Name, Cost, Color, Type, Atk, Hp, Keywords, Effects, ArtKey, IsToken） |
| Core | `Core/CardDatabase.cs` (274) | CardDatabase | **全 107 種をコード内に直書き**（静的コンストラクタ :67-226）と、データ検証（:229-272） |
| Core | `Core/DeckDefinitions.cs` (157) | DeckDefinition(s) | プリセット 14 種（ColorA/ColorB の 2 色モデル） |
| Core | `Core/Rules.cs` (208) | Rules, CardText | ルール定数、属性の表示順・表示名・アイコンキー、失敗理由の文言、効果文の生成 |
| Core | `Core/GameEngine.cs` (788) | GameEngine | ルールエンジン。`Apply(GameAction)` が唯一の操作口。効果の解決は EffectKind の switch（:460-570） |
| Core | `Core/GameState.cs` (225) | GameState, PlayerState, CardInstance, GameRng | 状態と乱数 |
| Core | `Core/EnergyPayment.cs` (112) | EnergyPayment | 支払いとアンタップの自動選択（決定的な同点処理） |
| Core | `Core/DeckRules.cs` (237) | DeckRules, DeckCheck | 構築規則、警告（W1〜W3）、CanonicalOrder、TopColors |
| Core | `Core/DeckSpec.cs` (61) | DeckSpec | 対戦に使うデッキのスナップショット |
| Core | `Core/UserDeck.cs` (390) | UserDeck, UserDeckCodec, DeckBuilder | decks.txt（`ECD-DECKS` 形式）の読み書き |
| Core | `Core/SettingsCodec.cs` (175) | SettingsDoc, SettingsCodec | settings.txt（key=value）の読み書き |
| Core | `Core/Validation.cs` (402) | ProjectValidator, CreditsGenerator | 絵・manifest・CREDITS・版・カード文の検証 |
| Core | `Core/BoardMirror.cs` / `InteractionStateMachine.cs` | Presentation / Interaction | 表示用の盤面ミラーと UI の状態遷移（エンジン非依存） |
| AI | `AI/CpuPlayer.cs` (283) | CpuPlayer | 合法手をエンジンの複製で試して評価する貪欲法と、チャージの選び方 |
| Sim | `Sim/BalanceSim.cs`, `DeckSim.cs`, `SimReport.cs`, `SimGame.cs`, `LegacyDecks.cs` | — | バランスシミュ、条件ハッシュ、v06 回帰、レポート |
| Sim | `Sim/Tools/ReleaseRules.cs` (492), `CardCatalog.cs` (198) | — | 配布 zip の選別規則（純粋関数）、カードカタログ CSV |
| View | `View/Bootstrap.cs` (1344) | Bootstrap (:14-110), **AutoTestRunner (:111-1344)** | 起動と、ビルド版でも動く自己テスト一式 |
| View | `View/BattleScreen.cs` (1121) | BattleScreen | 対戦画面（レイアウト、メインループ、演出、同期、入力、ポップアップ、テスト用の口） |
| View | `View/DeckEditScreen.cs` (651), `DeckListScreen.cs` (447), `BattleSetupScreen.cs` (484), `Screens.cs` (426) | — | 各画面。Screens.cs には ScreenRouter・TitleScreen・HowToPanel・CreditsPanel・ResultPanel・EscMenu が同居 |
| View | `View/UIFactory.cs` (418) | Palette, SpriteFactory, UIFactory, FontProvider, CardArtProvider | 部品生成、**属性色（Palette.Of）**、属性アイコン |
| View | `View/DeckStore.cs` (414), `SettingsStore.cs` (139) | static class | 保存先の決定と原子的な書き込み |
| Editor | `Editor/BuildTools.cs` 他 | ProjectSetup, BuildScript, ReleasePackager, PlayerAutoTest, CardCatalogWindow, ProjectValidation | シーン生成、PlayerSettings、ビルド、T3/T4 |

---

## 2. 属性の追加・改名（炎→火、森→風）の影響

### 2.1 保存形式に何が入っているか（結論: enum は入っていない）

| 保存物 | 中身 | 根拠 | 属性改名の影響 |
|---|---|---|---|
| decks.txt | `ECD-DECKS\t1` ＋ `deck\t<guid>\t<名前>\t<ms>` ＋ `card\t<カードID>\t<枚数>` | `Core/UserDeck.cs:78,87`、`dotnet/fixtures/decks_v120.txt` | **なし**。ただしカード ID を変えると、そのカードは「存在しないカード」として捨てられる（`UserDeck.cs:236,254`） |
| settings.txt | `version=1` / `setup.player=preset:<id>` か `user:<id>` / `setup.cpu=<presetId>` | `Core/SettingsCodec.cs:78`、`View/SettingsStore.cs:94-111` | **なし**。プリセット ID（`fire_nature`・`mono_nature`・`nature_dark` など）を変えると、前回の選択が既定に戻る |
| baseline_v06.csv / baseline_v08.csv | `kind,seed,first,deck0,deck1,winner,turns,reason`（deck はプリセット ID） | `dotnet/baseline_v08.csv:1-2`、照合は `dotnet/Tests/Program.cs:158-175` | 値をそのままにした改名なら一致を保つ。**数値を変えると不一致**（§2.2） |
| シミュの条件ハッシュ | カードの Id・Name・Color（**enum の名前**）などの SHA-256 | `Sim/BalanceSim.cs:203-231`（:212 で `c.Color` を文字列化） | enum の識別子を変える、またはカード名を変えるとハッシュが変わり、前回結果と「比較不可」になる（`SimReport.cs:50`）。壊れはしない |
| docs/cards.csv | color 列は表示名（炎・森…） | `Sim/Tools/CardCatalog.cs:119,153`、正本は `dotnet out/Tests.dll --catalog` で作る（`Program.cs:66`） | 作り直しが要る |
| CardCatalogWindow の状態 | `[SerializeField] int colorFilter`（enum の値） | `Editor/CardCatalogWindow.cs:26` | 値を固定するなら影響なし（エディタの状態だけ） |

### 2.2 【数値を変えると壊れる】`CardColor` の値（Fire=0 … Dark=6）

`Enums.cs:6` `enum CardColor { Fire = 0, Water = 1, Nature = 2, Light = 3, Neutral = 4, Earth = 5, Dark = 6 }`

| 依存箇所 | 内容 | 壊れ方 |
|---|---|---|
| `Core/Rules.cs:48,59-71` | `ColorCount = 7` と `displayIndex[(int)c]` | 値が 0..6 の連番でなくなると範囲外になる |
| `Core/DeckRules.cs:29,42,138,227-233` | `ColorCounts[(int)c]`（長さ ColorCount） | 同上 |
| `Core/EnergyPayment.cs:36-64` | demand/untapped/counts 配列を `(int)Color` で引く | 同上 |
| `Core/EnergyPayment.cs:79-90`（BetterUntap の `ca < cb`）、`:104-107`（Better の (e)「CardColor の値の順」） | **同点のときに値の小さい属性を選ぶ** | 値を入れ替えると支払いとアンタップの選択が変わる → 対局結果が変わる → baseline_v06/v08 の照合が失敗する |
| `AI/CpuPlayer.cs:252-253` | `need[(int)h.Def.Color]` | 連番が前提 |
| `View/BattleScreen.cs:763-768` | `allN/unN[(int)col]`（範囲を確かめている） | 連番が前提 |
| `Core/CardDatabase.cs:243` | `(int)d.Color` が 0..ColorCount-1 でなければ `bad color` | 同上 |
| テストの固定値 `dotnet/Tests/Program.cs:767-771`（DR-00）、`dotnet/Tests/V08Tests.cs:73` | 0..6 を固定で確かめている | 値を変えたら失敗する（それが正しい振る舞い） |

→ **方針: 値は固定のままにする。新しい属性を足すなら末尾（7 以降）に追加する**（v0.8 で Earth・Dark を足したのと同じやり方。`SPEC.md:324`）。今回の 7 属性は数が同じなので、値を足す必要はない。

### 2.3 【識別子名を変える】Nature→Wind、Fire はそのまま（値は 2 のまま）

コンパイラが全部見つけるので、手作業は少ない。ただし外側への波及がある。

- C# の参照: `CardColor.Nature` は Core・View・Sim・テストにある（`grep CardColor\.` の結果: Rules.cs 17 か所、DeckDefinitions.cs 16、Bootstrap.cs 10、UIFactory.cs 7、EnergyPayment.cs 7、V08Tests.cs 43 ほか）。IDE の rename で一括変更できる。
- 名前の文字列化:
  - `Sim/BalanceSim.cs:212` 条件ハッシュ → 変わる（前回結果と比べられなくなる。比べる必要があるならハッシュを 1 回更新した版として CHANGELOG に記録する）。
  - `Core/CardDatabase.cs:260` エラー文 `"only in " + DarkOnlyColor`（Dark は変えないので影響なし。テスト `V08Tests.cs:266` は "only in Dark" を見ている）。
  - `Core/Validation.cs:208-218` 効果文に英字の enum 名が出ていないかを見る検査は、`Enum.GetNames` を使うので自動で追従する。
- ツールと資料: `tools/dev/make_card_art.py:90-95`（"Nature" をキーにした色表・表示名・別名 `G`）、`docs/v08_cards.tsv` の color 列、`docs/SPEC.md:324`。
- **CardDatabase.cs の定数別名** `const CardColor ... G = CardColor.Nature`（:69）は make_card_art.py が正規表現で読んでいる（`make_card_art.py:95-96`）。別名を変えるならツールも直す。
- 推奨: 識別子の変更は **任意**。行うなら「値は変えない・1 コミットにまとめる・baseline_v06/v08 が全行一致することで無害を確かめる」。表示名と識別子が違っていても動作に支障はないので、勢力導入の大改修とまとめて行えばよい。

### 2.4 【表示名だけを変える】炎→火、森→風（保存も対局結果も安全）

表示名の正本は 1 か所（`Core/Rules.cs:73-86` の `ColorName`）なので、ほとんどはそこから自動で変わる。**同じ文字を直接書いている重複箇所** を一緒に直す必要がある。

自動で追従する（ColorName を呼んでいる）:
- `Rules.FailText`（`Rules.cs:126`「火属性のエネルギーが必要」）、`DeckDefinition.ColorLabel`（`DeckDefinitions.cs:23-26`）、構築の警告（`DeckRules.cs:172,184`）、`CardView.cs:140`（「ユニット／火」）、`DeckEditScreen.cs:215,510`、`DeckListScreen.cs:81,111-113`、`BattleScreen.cs:799-800`、`BattleSetupScreen.cs:281`、`UIFactory.cs:310`、ログ `GameEngine.cs:311`、カタログ `CardCatalog.cs:119`。
- 1 文字の名前を 1 文字に変えるので、レイアウトへの影響はない（`BattleScreen.cs:799` は名前の長さで幅を計算している）。

手で直す必要がある（直書きの重複）:
| 場所 | 内容 |
|---|---|
| `View/Screens.cs:251` | 遊び方の「炎：速攻とダメージで攻める／森：成長とエネルギーの加速」。**`Bootstrap.cs:702` の自己テストが ColorName と遊び方の文の一致を確かめる** ので、直し忘れると AutoTest で検出される |
| `Core/DeckDefinitions.cs:60-111` | プリセットの説明文「炎×森。…」「森（単色）。…」など 9 行（**表示名だけを直す。ID は変えない**） |
| `View/Bootstrap.cs:734` | fixture の表示が「炎」「森」を含むことを確かめている |
| `dotnet/Tests/V08Tests.cs:98,281,289,354` | `{"炎","水","森",…}`、「炎（単色）」、「炎 × 森」、「炎・土・闇」 |
| `dotnet/Tests/V07bTests.cs:405,425` | カタログ CSV の行に「炎」 |
| `tools/dev/make_card_art.py:94` | `COLOR_NAME`（シート画像の見出し） |
| 資料 | `docs/README_PLAYER.txt:25`、`docs/SPEC.md`（35,44,124,130-132,157 など 12 行）、`docs/HANDOFF.md`（2 行）、`docs/cards.csv`（作り直し） |

カード名に入っている「炎」「森」（炎上・炎の傭兵隊長・森の子リス・森の息吹・森林の大熊・森の鹿王 など）は属性名ではなく世界観の名前。直す場合でも ID は変えない。変わるのは条件ハッシュだけ。

### 2.5 色・アイコン

- 属性色: `View/UIFactory.cs:28-50`（`Palette.Of`。Nature は緑 (0.27,0.70,0.30)。`Palette.Dark` は Earth/Dark を特別扱い :47）。風の色（青緑・薄緑など）にする場合、水（青）・土（茶）・光（黄）と区別できるかを `Bootstrap.cs:688-697` の色差検査（距離 < 0.08 で失敗）が確かめる。
- アイコン: キーは `Rules.ColorIconKey`（`Rules.cs:89-102`）で、`icon_nature` → `Assets/Resources/CardArt/icon_nature.png`（game-icons の lorc/three-leaves。`docs/art_manifest.tsv:45`）。
  - 案 A（推奨）: キーを `icon_wind` に変え、新しい PNG・manifest の行・`gen_credits.py` による CREDITS 3 か所の作り直しを一緒に行う。`Validation.cs:61-66`（RequiredExtraArt が ColorOrder の全アイコンを要求する）が抜けを検出する。
  - 案 B: キーは `icon_nature` のまま、絵だけを差し替える（作業は少ないが、名前と中身がずれる）。
- **カードの絵はあらかじめ属性色で塗った PNG**（`docs/checklists/add_card.md` §2、`make_card_art.py:90`）。属性色を変えると、その属性のカード絵（森なら 16 枚）を作り直す必要がある。

### 2.6 意味の問題: 「森→風」は改名で済むか

- 森の 16 枚: 名前（森の子リス、芽吹きの精、大樹の番人、古代樹エルダーオーク、密林の大蛇、森の鹿王 …、`CardDatabase.cs:91-100,123-126,153-157`）、役割（「加速・強化・大型」、`CardDatabase.cs:90` のコメントと `Screens.cs:251`）、絵（葉・木・獣）がどれも森のイメージ。
- 一般的な「風」は速さ・飛行・バウンスを連想させ、今の水（バウンス）や炎（速攻）と役割が重なりやすい。
- 選択肢:
  1. 表示名だけを「風」にし、カード名・絵・役割は段階的に作り直す（最初は見た目がちぐはぐになる）。
  2. **森の 16 枚を「風属性の一勢力（例: 森の民・獣人）」として残す**。勢力の導入（§3）と自然につながり、カード名を変えずに済む。属性の役割は「風＝加速と展開」などと定義し直す。
  3. 森を残し、風を 8 番目の属性として末尾に追加する（世界設定の 7 属性と食い違うので、方針に合わない）。
- → 世界設定の担当とのレビューで決めること。技術的にはどれも §2.2 の制約（値を固定する）の範囲で実装できる。

### 2.7 AI・検証・自己テスト

- **AI**: `CpuPlayer` が属性で区別しているのは無属性かどうかだけ（`AI/CpuPlayer.cs:260,272`）。属性に依存しないので、改名の影響はない。支払いは `EnergyPayment`（§2.2）。
- **検証**: 属性に固有の規則が 1 つある。`CardDatabase.cs:53-65,260` の `DarkOnlyEffects`／`DarkOnlyColor`（吸命・手札破壊は闇だけ）と、その前提で数える上限（`:51`）。闇の名前は変わらないので今回は影響しないが、「属性ごとの設計規則」をコードに直書きしている例（§5 の 7）。
- **自己テストが属性を決め打ちしている箇所**: `Bootstrap.cs:659-676`（FindEarthDark）、`:731`（fixture に土・闇が無い）、`:844-851`（土・光・闇のフィルタ）、`:895-914`（カード一覧の配置が属性ごとに固定。炎と水を同じ行に置く :901）、`:1296`（Fire）。改名には影響しないが、属性ごとのカード構成を変えると直す必要が出る。

---

## 3. 勢力・文明・種族（Faction/Tribe）の導入

### 3.1 今のカード定義（コード直書き）の評価

構造: `CardDatabase` の静的コンストラクタで `Unit("id", "名前", cost, F, atk, hp, kw, effects...)` を 107 回呼んでいる（`CardDatabase.cs:23-37,67-226`）。属性は 1 文字の定数別名（`:69,140`）で書く。

| 良い点 | 問題点 |
|---|---|
| 型の検査がコンパイル時に効く。効果の組み合わせミスを Validate（`:229-272`）とテストで捕まえられる | **位置引数** なので、項目（勢力・種族・レアリティ・フレーバー・収録弾）を足すたびに全行の書き方が崩れる |
| IO が無く、Core は UnityEngine に依存しない。dotnet テストがそのまま動く | **`tools/dev/make_card_art.py:95-108` が C# のソースを正規表現で読んでいる**。書き方を変えるとツールが壊れる |
| 登録の順 = `DeckRules.CanonicalOrder`（`DeckRules.cs:51-76`）なので、同じ seed なら同じ対局になる | 設計の正本が二重になっている（`docs/v08_cards.tsv` と CardDatabase.cs。CardDatabase.cs:138 のコメント「v08_cards.tsv から」） |
| 107 種なら一覧として読める | 7 属性 × 複数勢力にすると数百種になり、1 ファイルのコードとしては扱いにくい。プログラマ以外は編集できない |

→ **今の規模では妥当だったが、勢力・種族を入れる前に「名前付きの組み立て」へ移し、その後データファイルへ移すのがよい。**

### 3.2 データモデル案

```text
// 属性（7 つで固定。enum のまま、メタ情報だけを表に移す）
AttributeInfo { CardColor Id; string Name; string IconKey; Rgb Color; int DisplayOrder; bool IsColorless; }
  → Rules.ColorName / ColorIconKey / ColorOrder（Rules.cs:46-102）、Palette.Of（UIFactory.cs:28-50）、
    make_card_art.py:90-95、遊び方の文（Screens.cs:251）の正本を 1 つにする

// 勢力・文明（例: 「紅蓮帝国」「森の民」）。数が増えるので enum にせず、文字列 ID のレジストリにする
FactionDef { string Id; string Name; CardColor[] Attributes; string IconKey; Rgb Accent; string Description; }

// 種族（例: 竜・人間・精霊・獣・不死）。1 枚に 0..n 個
TribeDef   { string Id; string Name; }

CardDefinition に追加:
  string FactionId;                 // null = 勢力なし（無属性カード・トークンなど）
  IReadOnlyList<string> Tribes;     // 空 = 種族なし（スペルなど）
  （将来）string SetId, Rarity, Flavor
```

- **文字列 ID にする理由**: enum のような「数値を変えたら壊れる」問題（§2.2）が起きない。勢力を足すときにコードの再コンパイルが要らない。保存形式（カード ID だけ）にも影響しない。
- **属性は enum のまま**: 7 つで固定する世界設定であり、支払いロジック（`EnergyPayment`）と配列の添字に使っているため。
- 検証（`CardDatabase.Validate` / `ProjectValidator`）に足すもの: FactionId と Tribes がレジストリにあること、勢力と属性が合っていること（警告）、名前に英字の ID が出ていないこと（`Validation.cs:208-218` の仕組みを広げる）、勢力ごとの枚数の目安。
- 表示: `CardView.cs:140` の種類の行を「ユニット／火／竜」にする（幅に注意）。`CardText.Describe`（`Rules.cs:145-165`）、カタログ CSV（`CardCatalog.cs`）にも列を足す。
- 条件ハッシュ（`BalanceSim.cs:210-215`）: 新しい項目は **空でないときだけ追記する**（`:207` の SeedMode と同じやり方）。勢力を入れる前の結果とハッシュが変わらないようにするため。

### 3.3 効果の対象条件

今は `TargetRule` の固定の組み合わせ（`Enums.cs:26-41`）で表していて、条件は `DestroyAtkLE` の攻撃力だけが特別扱いになっている（`GameEngine.cs:147-151` の AddUnitTarget）。

案: `EffectSpec` に任意の項目 `TargetFilter Filter`（null = 制限なし）を足す。

```text
TargetFilter { string Tribe; string Faction; CardColor? Attribute; int? MaxAtk; int? MaxCost; bool ExcludeSelf; }
```

| 足す場所 | 内容 |
|---|---|
| `GameEngine.cs:147-151` AddUnitTarget | 対象を取る効果の候補を Filter で絞る（DestroyAtkLE の攻撃力条件もここに一般化できる） |
| `GameEngine.cs:580-593` UnitsFor | 全体効果（AllEnemyUnits など）も Filter で絞る（「相手の不死族すべてに 2 ダメージ」） |
| `GameEngine.cs:160-166` TargetStillValid | CollectTargets を通るので自動で追従する |
| `Rules.cs:167-182` TargetPhrase | 「相手の竜族ユニット1体」のような文を生成する |
| 数を参照する効果 | 「自軍の◯族の数だけドロー」は新しい EffectKind か `AmountSource` で表す（`docs/checklists/add_effect.md` の手順に従う） |
| AI | 合法手をエンジンの複製で試すので、対象の絞り込みは自動で反映される。種族のシナジーを評価に入れるなら `CpuPlayer.cs:120-140` のバイアスに足す |
| 検証 | Filter の Tribe/Faction がレジストリにあること。対象を取る効果は 1 つまで、という既存の規則は変えない |

既存カードは Filter = null のままなので、対局結果も baseline も変わらない。

### 3.4 データ駆動化の段階案

| 段階 | 内容 | リスク |
|---|---|---|
| 0 | 位置引数をやめ、名前付きの組み立てにする（`Unit("id","名前",3,Fire).Stats(2,2).Kw(Haste).Tribe("dragon").Faction("...")`）。登録の順は変えない | 低。baseline が全行一致することで確かめられる |
| 1 | AttributeInfo / FactionDef / TribeDef のレジストリを Core に作る（最初はコードで書く） | 低 |
| 2 | カード表を TSV/JSON（`Assets/Resources/Data/cards.tsv` など）へ移す。**パーサーは Core（純粋な C#）に置き、View が TextAsset を渡す。dotnet テストは同じファイルを直接読む**。効果の列は `docs/v08_cards.tsv` の `P(EffectKind.Damage, 4, TargetRule.EnemyUnit)` という書き方を流用できる。行の順 = 登録の順（`order` 列を明示してもよい） | 中: 静的コンストラクタで作る前提（`CardDatabase.cs:67`、`DeckRules.cs:51` の dbIndex、`CardText.Effect` の Summon が `CardDatabase.Get` を呼ぶ :197）を「明示的に初期化する」形に変える必要がある |
| 3 | プリセット（`DeckDefinitions.cs`）もデータにする。ColorA/ColorB の 2 色モデル（`DeckDefinitions.cs:10-12,20-32`）を「属性の一覧＋勢力（任意）」に一般化する | 中 |
| 4 | `make_card_art.py`・cards.csv・カタログを同じデータから作り、正規表現による読み取りと `v08_cards.tsv` の二重管理をやめる | 低 |

UI: デッキ編集の属性フィルタは 1 段に 8 個のボタンを並べ、幅の上限は x≤990（`DeckEditScreen.cs:200-236`。`Bootstrap.cs:837` が確かめる）。勢力・種族はボタンを並べるとはみ出すので、**ドロップダウンか検索語（「竜」で絞る）** にする。検索の対象（ApplyFilter）にも種族名を含める。

---

## 4. 正式名称（ミラエス・クロニクル）への変更

### 4.1 変えるべきもの

| 項目 | 場所 | 理由・注意 |
|---|---|---|
| タイトル画面の表示 | `View/Screens.cs:216`「エナジーチャージ・デュエル」 | プレイヤーに見える。10 文字なので 84pt・幅 1920 に収まる。M PLUS 1p はカタカナを含む |
| プレイヤー向け README | `docs/README_PLAYER.txt:1`（タイトル）、`:10`（exe 名）、`:42,:53`（AppData のパス） | :10・:42・:53 は §4.3 の判断に合わせて直す |
| CREDITS | `docs/credits_header.txt:5` を直し、`tools/dev/gen_credits.py` で `docs/CREDITS.txt`・`docs/CREDITS.md`・`Assets/Resources/Credits.txt` を作り直す | 手で直すと `Validation.cs:307-310` が「生成物と違う」として止める |
| 開発資料の見出し | `README.md:1`、`docs/DEVELOPMENT.md:1`、`docs/SPEC.md:1`、`docs/HANDOFF.md` | 旧称を併記する（「旧称: エナジーチャージ・デュエル」）と、過去のレビュー記録を検索しやすい |
| ウィンドウのタイトル（= productName） | `Editor/BuildTools.cs:30` | §4.3 |
| exe 名・zip 名 | `Editor/BuildTools.cs:100`、`Sim/Tools/ReleaseRules.cs:111-114` | §4.4 |

### 4.2 変えない方が安全なもの

| 項目 | 場所 | 理由 |
|---|---|---|
| 名前空間 `EnergyCharge.*` と asmdef 名 | 全 .cs、`*.asmdef` 5 個 | プレイヤーには見えない。差分が全ファイルに及ぶ（Codex との並行編集で衝突しやすい。`docs/AI_WORKFLOW.md:53`）。`tools/build.bat:18` の `-executeMethod EnergyCharge.EditorTools.BuildScript.BuildWindows`、EditorPrefs のキー（`Bootstrap.cs:113`、`PlayerAutoTest.cs:20-23`）、Managed の dll 名を固定した fixture（`dotnet/fixtures/build_unity6_files.txt:44-51`）、`tools/dev/sync_ledger.json` のキーがすべて変わる。「エネルギーをチャージする」は今もゲームの中核ルールなので、エンジンのコードネームとして名前が合わなくなることもない |
| メニュー `EnergyCharge/...`、ログの接頭辞 `[EnergyCharge]` | Editor 各所、View 各所 | 開発者にしか見えない。`Bootstrap.cs:1147-1148` の自己テストが接頭辞を確かめている |
| decks.txt のマジック `ECD-DECKS` | `Core/UserDeck.cs:78` | 変えると既存のマイデッキが読めなくなる（`:136` で見出しを照合している） |
| settings.txt の見出しコメント `# EnergyChargeDuel settings` | `Core/SettingsCodec.cs:79` | 動作には関係ない（コメント）。変えると `V08bTests.cs:21-113` の固定文字列と `Bootstrap.cs:1002` を直す必要があり、新旧のファイルが混ざる。変える利点が小さい |
| Unity プロジェクトのフォルダ `EnergyChargeDuel/` | — | tools/*.bat、check_all.sh、check_docs.py:16-17、テスト（`V07Tests.cs:307-321`）、sync_ledger、Unity Hub の登録がこのパスを前提にしている |
| ビルドの出力先 `Build_Unity6` | `Editor/BuildTools.cs:50`、`View/DeckStore.cs:71`、`ReleaseRules.cs:296` | 名称とは無関係。ユーザーのマイデッキが `Build_Unity6\UserDecks` にある（README.md） |
| カード ID・プリセット ID | §2.1 | 保存データと baseline のキー |
| companyName `CardGameWork` | `Editor/BuildTools.cs:29` | プレイヤーに見えるのは AppData のパスだけ。スタジオ名が決まるまでは変えない |

### 4.3 productName（AppData の保存先が変わる）

- `Application.persistentDataPath` = `%USERPROFILE%\AppData\LocalLow\<companyName>\<productName>`。今は `…\LocalLow\CardGameWork\EnergyChargeDuel`。
- これを使っている所:
  - `View/DeckStore.cs:55` FallbackRoot（exe のフォルダに書けないときのマイデッキの保存先。`:118-133`）
  - Player.log の場所（`README_PLAYER.txt:53`）
  - AutoTest の既定の出力先（`Bootstrap.cs:119,145`）
  - 「ユーザーのファイルが変わっていないか」の確認対象（`DeckStore.cs:61-85`）
- **主な保存先（exe の横の `UserDecks`。`DeckStore.cs:46-52`）は productName にも exe 名にも依存しない**（`GetDirectoryName(Application.dataPath)` を使っている）。
- productName は Windows のウィンドウのタイトルにも使われる。正式名称を見せたいなら変える必要がある。
- 推奨: productName を **ASCII の `MiraesChronicle`** にする（日本語はパスに入るので避ける）。同時に次の 2 つを行う。
  1. 移行処理: FallbackRoot に decks.txt が無く、旧パス `LocalLow\CardGameWork\EnergyChargeDuel\UserDecks\decks.txt` がある場合は、旧パスからコピーして読む（または読み込み候補に旧パスを足す）。
  2. README_PLAYER の :42・:53 を新しいパスに直す。
- 注意: 作業コピーには `ProjectSettings/ProjectSettings.asset` が無い（`ProjectVersion.txt` だけ）。実際の値は PC 側のファイルにあり、`EnergyCharge/Setup Project`（`BuildTools.cs:17-43`）を実行すると上書きされる。BuildTools.cs と PC の ProjectSettings を両方そろえること。

### 4.4 exe 名（EnergyChargeDuel.exe → MiraesChronicle.exe）

- Unity は exe 名から `<exe名>_Data` を作るので、`DataDir` も変わる。
- 連動して直す箇所: `Editor/BuildTools.cs:100`、`Sim/Tools/ReleaseRules.cs:111-114`（ProductName・ExeName・DataDir。zip 名とルートフォルダ :327-340、manifest の見出し :376 もここから作られる）、`Editor/PlayerAutoTest.cs:56`（プロセス名）・`:91`、`tools/play.bat:2`、`tools/run_autotest.bat:9`、`tools/dev/check_docs.py:23-24`、`dotnet/Tests/V07bTests.cs:100-261`（固定文字列が多い）、`dotnet/fixtures/build_unity6_files.txt`（140 行）、`docs/checklists/release.md:19,32`、`docs/DEVELOPMENT.md:128,166`、`README.md`。
- 落とし穴: 同じ `Build_Unity6` にビルドすると、旧 `EnergyChargeDuel.exe` と `EnergyChargeDuel_Data` が残る。ReleaseRules は規則に無いファイルを Unknown として配布を止める（`ReleaseRules.cs:105-108,192`）ので、事故にはならないが、パッケージの作成が止まる。改名する版では、ビルドフォルダから旧 exe と `_Data` を片付ける手順を release.md に書く（`UserDecks` は残す）。
- 推奨: 正式名称を公開する版で、productName・exe 名・README_PLAYER・CREDITS を **1 回にまとめて** 変える。その前に `"EnergyChargeDuel"` を 1 つの定数（例: `ProductInfo.ExeBase`）に集めておくと、変更が 1 か所で済む。

---

## 5. 拡張性・保守性の課題 上位 10 件

| # | 優先度 | 課題 | 根拠（ファイル:行） | 対策 |
|---|---|---|---|---|
| 1 | **高**（改名の前） | 属性のメタ情報（名前・色・アイコン・順・説明）が switch 文と重複した文字列に散らばっている | `Rules.cs:46-102`、`UIFactory.cs:28-50`、`Screens.cs:251`、`make_card_art.py:90-95`、テストの固定値 | `AttributeInfo` 表を 1 つ作り、View・ツール・遊び方の文をそこから作る（§3.2） |
| 2 | **高**（勢力の前） | カード定義がコードに直書きされ、位置引数で書かれている。外部ツールが正規表現で C# を読んでいる | `CardDatabase.cs:23-37,67-226`、`make_card_art.py:95-108`、`docs/v08_cards.tsv` | 段階 0〜4 で名前付きの組み立て → データファイルへ移す（§3.4） |
| 3 | **高**（勢力の前） | 効果の対象条件が固定の TargetRule と DestroyAtkLE の特別扱いしかない | `Enums.cs:26-41`、`GameEngine.cs:124-151,580-593`、`Rules.cs:167-182` | `TargetFilter` を足す（§3.3） |
| 4 | **高** | `Bootstrap.cs` が 1344 行。起動処理（約 100 行）と自己テスト（約 1230 行）が実行時の View アセンブリに同居している。自己テストが土・闇などの属性構成を決め打ちしている | `Bootstrap.cs:14-110`（起動）、`:111-1344`（AutoTestRunner。CreditsTests :268、StorageTests :406、DeckUiTests :499、V08EditTests :823、SettingsFileTests :1019、SevenColorBattleTests :1235 など）、`:659-676,844-851,895-914` | テストの組ごとに別ファイル・別クラス（例: `View/AutoTest/*.cs`）に分ける。ビルド版の `-autotest` で使うので、ビルドから外さず別の asmdef にする方法もある。属性はレジストリから選ぶ形にする |
| 5 | **中高** | `BattleScreen.cs` が 1121 行。レイアウト・メインループ・演出（EventType の case が 21 個）・盤面の同期・エネルギー列・入力・ポップアップ・テスト用の口が 1 クラスにある | `BattleScreen.cs:116-262`（レイアウト）、`:263-361`（ループ）、`:362-638`（演出）、`:664-866`（同期・エネルギー列）、`:868-886`（テスト用）、`:932-1103`（入力・詳細） | `BattleAnimator`（EventType → コルーチンの表）、`EnergyRowView`、`BattleInput` に分ける。勢力の演出（種族シナジーなど）を足す前に行う |
| 6 | **中** | 決定性（同じ seed なら同じ対局）が暗黙の順序に依存している: カードの登録順、enum の値による同点処理、条件ハッシュに enum 名とカード名が入ること | `DeckRules.cs:51-76`、`EnergyPayment.cs:79-107`、`BalanceSim.cs:203-215` | 「互換性の契約」として DEVELOPMENT.md に明記する。データ化するときは order 列を持たせ、baseline の全行一致を受け入れ条件にする |
| 7 | **中** | 属性に固有の設計規則（吸命・手札破壊は闇だけ）と全体の上限がコードの定数になっている | `CardDatabase.cs:49-65,247-270` | 「属性・勢力ごとに許す効果」の表を設計規則のデータにし、Validation が読む形にする。勢力が増えると規則も増えるため |
| 8 | **中** | 表示の文言が Core にある（失敗理由、キーワード名、効果文、エンジンのログ「プレイヤー1」） | `Rules.cs:104-206`、`GameEngine.cs:20,311,427,458` | 当面は Core に置いたままでよいが、名前や世界観の変更が Core とテストに波及することを前提にする。文言表（ID → 文）に集めると、名称変更や多言語化が楽になる |
| 9 | **中** | View の画面が大きく、座標が直書きされている。保存先の処理が静的クラスで、テスト用の口が製品コードに混ざっている | `DeckEditScreen.cs`（651 行。フィルタの座標 :200-203）、`BattleSetupScreen.cs`（484 行）、`Screens.cs`（426 行に 8 クラス）、`DeckStore.cs:15-24`（OverrideRoot・TestFaultAfterDelete） | 勢力・種族のフィルタを足す前に、フィルタの行を部品にする。Screens.cs を 1 クラス 1 ファイルに分ける |
| 10 | **中低** | 製品名・exe 名・フォルダ名の定数が散らばっている | `BuildTools.cs:29-30,50,100`、`ReleaseRules.cs:111-114`、`PlayerAutoTest.cs:56,91`、`tools/*.bat`、`check_docs.py:23-24`、`SettingsCodec.cs:79` | `ProductInfo` の定数（Core か Sim）に集め、Editor とテストから参照する。正式名称へ変える前に行う（§4.4） |

補足（11 位以下）:
- dotnet テストは独自の仕組みで、`Program.cs` が 1072 行ある。テストの分割（属性・勢力のテストを独立したファイルにする）は V07/V08 のファイルの分け方を続ければよい。
- プリセットのデッキが 2 色モデル（ColorA/ColorB）になっている。勢力テーマのデッキを作るなら一般化が必要（§3.4 段階 3）。
- 属性色で塗ったカード絵の PNG は色を変えるたびに作り直す必要がある。白い絵を実行時に着色する方式（CardView で tint）にすると、色の変更が安くなる（絵の見え方の確認が要る）。

### 推奨する作業の順

1. **改名の前の準備（コードの意味は変えない）**: #1（AttributeInfo）、#10（ProductInfo）、#6 を文書にする → baseline の全行一致で確かめる。
2. **属性の表示名を変える**: §2.4 の表の通り（ColorName・遊び方の文・プリセットの説明・テストの固定値・README_PLAYER・SPEC・cards.csv）。色とアイコンは §2.5。森→風の意味の扱い（§2.6）は先に設計レビューで決める。
3. **勢力・種族の基盤**: #2 の段階 0〜1、#3 の TargetFilter、Validation の規則（#7）。
4. **データ化**: #2 の段階 2〜4。
5. **正式名称**: 公開する版で §4.1 と §4.3〜4.4 をまとめて行う（productName を変えるなら AppData の移行処理を入れる）。
6. 並行して: #4・#5・#9 の分割（機能追加の前に少しずつ行う）。
