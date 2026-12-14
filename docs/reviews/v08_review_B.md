# v0.8 レビュー B（Unity・C#・ルールエンジン設計）

対象: docs/PROPOSAL_v0.8.md。参照: Scripts/Core・AI・Sim・View、Assets/Editor、dotnet/Tests、tools/dev/check_all.sh、docs/DEVELOPMENT.md。
実測: 現行ソースを /tmp でビルドし、`Tests.dll 400` を実行した。単体テスト 102 件 PASS、`Simulation: 6400 games in 12311 ms`、
`Deck simulation: 3800 games in 6099 ms`、BASELINE PASS（10200 試合）。合計 19.6 秒。

## 1. 属性の固定値（grep で確認した。提案 §1 の一覧には漏れがある）
前提として、Neutral=4 が列挙の途中に残る。このため、今の `for (c = 0; c < 4; c++)`（「無属性以外」の意味）は ColorCount では置き換えられない。
`c < 5`（「全色」の意味）は ColorCount に置き換えられるが、表示の順番は ColorOrder を使う。この 2 種類を区別して直す必要がある。

| ファイル:行 | 今のコード | 直し方 |
|---|---|---|
| Core/EnergyPayment.cs:36,44,62,64 | `new int[5]`（需要・枚数） | `new int[Rules.ColorCount]`。(e) の「属性列挙順」(:107)と BetterUntap (:88) は**enum の値の順のまま**にする（既存の結果を変えないため） |
| AI/CpuPlayer.cs:242 | `need = new int[5]` | ColorCount |
| Core/DeckRules.cs:28-29 | コメント「長さ 5」と `ColorCounts = new int[5]` | ColorCount。コメントも直す |
| Core/DeckRules.cs:168, 180 | W1・W2 の `c < 4` | **漏れ（提案に記載なし）**。Earth・Dark が警告の対象から外れる。`Rules.NonNeutralColors` で回す |
| Core/DeckRules.cs:227, 232 | TopColors の `new int[5]` と `c < 4` | **漏れ**。土・闇のデッキが「属性なし」と表示され、MainColorA/B も null になる |
| Core/Rules.cs:44-53 | ColorName の `default: return "無"` | **漏れ**。土・闇が「無」と表示される。Neutral を明示し、default は例外にするかテストで検出する |
| Sim/DeckSim.cs:72-73 | `colors = {0,1,2,3}`、`1 + rng.Next(4)` | **漏れ**。ランダムデッキに土・闇が入らない |
| Core/Validation.cs:57 | RequiredExtraArt の icon 5 枚 | **漏れ**。提案 §6 は「自動的に対象になる」と書いているが、実際はリストを手で書いているので自動では対象にならない。icon_earth・icon_dark を足す |
| View/UIFactory.cs:28-37, 370-379 | Palette.Of・ColorIcon の switch | 提案どおり。Palette.Dark/Light は Of から計算されるので、Of だけ直せば済む（「暗い版・明るい版を足す」作業は要らない） |
| View/Screens.cs:141-146 | タイトルの装飾 `i < 4`、`80 + i*470` | 6 色にして間隔を直す |
| View/Screens.cs:195-203、DeckListScreen.cs:385 | 「A × B」の表示と帯 2 本 | **漏れ**。単色だと「炎 × 炎」になる。`DeckDefinition.IsMono` で表示を分ける |
| View/DeckListScreen.cs:13-14, 25-27, 65-68 | 統計パネルのチップ 5 個（`(CardColor)i`） | ColorOrder で回す。チップの幅は `(w-6*8)/7`。編集画面（w=550）だと 1 個約 72px になり、22pt の「炎 12」は収まらない |
| View/DeckEditScreen.cs:188-189, 320, 349 | `cl[]` の 6 個、`v = i - 1`、`filterColor + 1` | **漏れ**。インデックス i-1 を CardColor の値として使っているので、ColorOrder の順に並べると対応がずれる。`ColorOrder[i-1]` を引く |
| View/BattleScreen.cs:686-691 | `c < 5`、`(CardColor)c` | ColorOrder で回す（持っていない色は今も出していない） |
| dotnet/Tests/Program.cs:118, 119, 669-670, 757 | 53 種、4 デッキ、DR-00 の値、`ColorCounts.Length == 5` | テストを更新する（D の作業） |
| dotnet/Tests/V07Tests.cs:133 | icon 5 枚のリスト | icon を 2 枚足す |

- [必須] 上の表の「漏れ」7 か所を、提案 §2 の置換対象に明記する。
- [必須] `Rules` には次を置く。ColorOrder（`IReadOnlyList<CardColor>`。配列を public にすると書き換えられてしまう）、ColorCount = 7、
  NonNeutralColors（ColorOrder から Neutral を除いたもの）、`DisplayIndex(CardColor)`。
- [必須] テストを足す。ColorOrder がすべての enum 値を 1 回ずつ含むこと、`max(enum) == ColorCount-1`、
  ColorName が全色で異なり「無」は Neutral だけであること、ColorIcon が Neutral 以外で icon_neutral を返さないこと。
- [任意] `Rules.ColorCount` と `DeckCheck.ColorCount(CardColor)`（DeckRules.cs:42）は名前が同じなので紛らわしい。`Rules.ColorSlots` などにしてもよい。

## 2. 新キーワード・新効果のエンジンへの入れ方
**堅牢（Sturdy）**
- [必須] 軽減は `GameEngine.DamageUnit`（:567）の 1 か所で行う。戦闘・スペル・全体ダメージのすべてがここを通る。`Keyword.Sturdy = 16` を末尾に足す。
- [必須] 次のやり取りを §9 で決める。(a) 貫通: 今は `excess = atk - healthBefore`（:389）。これを軽減後の値で計算するか。
  B 案: 軽減後で計算する。(b) 吸収: 今は与えた量ではなく `atk` だけ回復する（:392）。堅牢の相手にも atk のままにするか。
  B 案: 互換を保つため atk のまま。SPEC に書く。(c) 1 ダメージが 0 になったとき: 今は `amount <= 0` だとイベントを出さない。
  演出として「堅牢で防いだ」を見せるなら、`UnitDamaged(Amount=0)` を出すか、新しいイベントを足す。
- [必須] `Rules.KeywordNames`（Rules.cs:56-64）に「堅牢」を足す。書き忘れても、ほかの効果文があれば Validation の TextEmpty にかからず、
  気づけない。「全フラグに名前があること」のテストを足す。
- 効果文はすべて `CardText.Describe`（Rules.cs:96。提案の「Rules.Describe」はこれを指す）で作る。

**吸命（Drain）・手札破壊（Discard）**
- [必須] EffectKind の末尾に足す。Target は EnemyPlayer に限り、Amount ≥ 1 とする。これを CardDatabase.Validate の規則に加える。
- [必須] 吸命の解決順を決める。DamagePlayer の後に HealPlayer。回復量は X 固定（上限 20）。StateCheck は効果の後で 1 回。
  決めておかないと、ライフ代償で 0 以下になった自分が同じ効果の回復で生き残るかどうかが、実装によって変わる。
- [必須] **手札破壊には試合中の乱数が要るが、今のエンジンには無い。** GameRng は StartGame の中のローカル変数（GameEngine.cs:47）で、
  GameState に残らない。System.Random を State に持たせると、MemberwiseClone（GameState.cs:141）で参照を共有してしまう。
  そうなると、CPU の先読み（CpuPlayer.cs:80, 95, 112, 181, 205 の CloneEngine）で乱数が進み、本番の結果が CPU の読みの回数で変わる。
  B 案: GameState に `uint RngState` を足し、StartGame の最後に `seed` から作る。既存の GameRng は進めないので、既存の結果は変わらない。
  引くときは xorshift で値を進める。int なので Clone で正しく複製される。CPU は捨てられるカードを先読みで知ることになるが、
  v0.8 では許容して SPEC に書く。
- [必須] **ライフを代償にする効果を表せない。** 提案 §2 に「自分のライフを代償にした強い効果」とあるが、そのための効果が定義されていない。
  今 `Damage + TargetRule.Self` と書くと、UnitsFor（:550）が空を返して何も起きず、効果文は「に3ダメージ」になる。
  `EffectKind.PayLife` を足すか、Damage+Self を「自分のプレイヤー」と定義する（Describe と Validate も直す）かを決める。
- [必須] `EventType.CardDiscarded` を末尾に足す（Player=捨てた側、CardId、DefId、SourceId）。BoardMirror（:76-143）では、
  手札から Take して GraveCount を 1 増やし、LastGraveDefId を更新する。HandOverflow は「山札から墓地へ」の意味（DeckCount--）なので流用しない。
  SimGame（:41-62）は毎手 Mirror.Diff を照合するので、プリセットに入れれば漏れは Sim で例外として見つかる。
- [推奨] 演出: CardDiscarded では、相手の手札の裏面から表にして墓地へ飛ばす（0.4 秒）。吸命は既存の PlayerDamaged→PlayerHealed がそのまま使える。
  BattleScreen の `default: SyncBoard()`（:480）は表示が抜けても黙って通ってしまうので、新しいイベントには必ず case を書く。

**CPU の評価**
- [必須] `Evaluate`（CpuPlayer.cs:133）に**相手の手札の枚数の項を足さない**。相手のユニットをバウンスすると相手の手札が増えるので、
  既存のプリセットでも CPU の判断が変わり、baseline が崩れる。手札破壊は SimulatePlay（:77）で `HasKind(Discard)` のときだけ
  `+k × 実際に捨てた枚数` を足す。堅牢は UnitValue（:159）に `if (Has(Sturdy)) v += 0.8` を足す（既存のユニットには効かない）。
  吸命とライフ代償は LifeValue で自動的に評価される。

## 3. baseline「プリセット部分は変わらない」の主張 — **今の作りのままでは成り立たない**
- BalanceSim（:39-44）は `seed++` を i→j→k の順に振る。デッキが n=14 になると、4×4 の部分の seed がずれ、行 (0,0..3) 以外の 4800 行が変わる。
- DeckSim の極端デッキ（:118）は DeckDefinitions.All を回すので、seed がずれる。ランダムデッキ（:156）の `presets[rng.Next(presets.Count)]` も乱数の流れが変わる。
- check_all.sh:65 は CSV 全体を baseline_v06.csv と `cmp` で比べる。Program.cs:54, 73, 109 も 4×4×400 が前提。
- [必須] 回帰の確認を分ける。(1) **v06 回帰**: `SimConfig` に旧 4 種を ID で明示して渡し（seed 1000、400 戦）、
  `DeckSim.Run(presets)` も旧 4 種で回す。この sim 6400 行と extreme 2800 行が baseline_v06 と一致することを確かめる。
  (2) **v08 全体**: 14×14 と極端・ランダムの結果を baseline_v08.csv として新しく固定する。Program.cs・check_all.sh の 5 段目も 2 つの照合に直す。
- [必須] 既存の 53 枚とプリセット 4 種の数値の調整（提案 §3「必要なら」）は、v06 回帰と両立しない。調整するなら、
  「エンジン・enum・CPU を変えた段階で v06 回帰 PASS」→「カードを調整」→「v08 を固定」の 2 段階に分け、§9 に書く。
- [推奨] CardDatabase に新しいカードを足しても、CanonicalOrder（DeckRules.cs:66）は既存カードどうしの順番を変えない。
  なので、既存カードだけのマイデッキはシャッフル結果が変わらない。足す位置は自由でよい（トークンの後ろでも可）。
- [推奨] 実行時間: 14×14×400 = 78,400 戦。実測から見積もると dotnet で約 150 秒、極端デッキは 9,800 戦。check_all は 20 秒から約 3 分に延びる。
  Unity の Balance Simulation（DevTools.cs:102）はさらに遅い。check_all では 1 組 100 戦にし、400 戦は Balance Simulation で回す、などを検討する。
- [推奨] ExtremeDecks に「堅牢の壁」「手札破壊の連打」「吸命とライフ代償」を足す。ランダムデッキの色の数は 1〜4 のままでよい。

## 4. 画面
- [必須] **マイデッキ一覧の「プリセットから作る」（DeckListScreen.cs:378-395）が 14 個に対応していない。** 高さ 560 のダイアログに
  `100 + i*88` で並べているので、14 個だと約 1330px になり、はみ出す。2 列×7 行にする（ダイアログは 1100×800）。提案に記載がない。
- [必須] BattleSetupScreen の状態と遷移を決める。`ReturnTo.BattleSetup` を足す。結果画面の「戻る」は準備画面に戻り、選択を保つ。
  準備画面の「戻る」は、開いた元（タイトル／マイデッキ一覧）に戻る。選択は `ScreenRouter.SetupPlayer`・`SetupCpu` に
  `"preset:<id>" / "user:<id>"` の形で持ち、null をランダムとする。StartBattle が失敗したとき（Screens.cs:79-83）の戻り先も準備画面にする。
  CpuPresetChoice・PickCpu(presetId)・StartBattle(presetId) は削除する。ランダムで自分と同じプリセットを除く規則は残すかどうかも決める。
- [推奨] 準備画面の配置（1920×1080）: 左右それぞれ幅 900 の ScrollArea（UIFactory.ScrollArea）に、タイル 440×112 を 2 列で並べる。
  左はプリセット 14 とマイデッキ（最大 30。見出しで分ける）で、最大 44 枚になるので必ずスクロールにする。右は 15 枚（8 行 = 約 950px）で、こちらもスクロールにする。
  キーカードは CardView を使わず、絵のサムネイル（RawImage）にする（44 枚分の CardView は重い）。下に「あなた: ○○ vs CPU: ○○」と対戦開始・戻る。
- [必須] タイルにキーカードを出すには、`DeckDefinition.KeyCardId` が要る（今は無い）。D が追加する。
- [推奨] タイトル: デッキのカードを消して、ボタン 4 個を縦に並べる（中央 x=760、幅 400）。装飾のアイコンは 6 色（:141）。
- [推奨] デッキ編集のフィルタ（プールの幅は 970。:154）。1 段目は属性の 8 個（x = 84 + i*112、w=104、右端 972）。
  2 段目は種類 3 個（84 + i*100、w=92）とコスト 7 個（460 + i*58、w=52、右端 860）。検索欄（今は w=450）は 2 段目に収まらないので、
  案内文の行（y=222）に移す（検索 24〜444、案内文 460〜990）。統計パネルのチップ 7 個は 20pt にし、「炎12」と空白を詰める。
  キーワードの説明（:245）に「堅牢」を足す。高さ 310 には約 12 行入るので収まる。
- [推奨] 対戦画面のエネルギー欄（BoardW=1200）は、7 色すべてを持つと 190+170+7×122+間隔 ≒ 1250 になり、はみ出す。
  チップの幅を `min(122, 残り幅/色数)` にする。遊び方（Pages）は 1 ページ足して、土・闇と 3 つの用語を書く。

## 5. AutoTest
- [必須] `-games 2` の対戦は `decks[g % n]` を使うので、炎×森 対 水×光、水×光 対 炎×光 になる。これでは土・闇と新しいイベントが
  **ビルド版で一度も表示されない**。プリセット ID を指定して、例えば game0 = 土×闇 対 闇、game1 = 土 対 炎×森 にする。
- [必須] スクショを足す。20_setup_default、21_setup_scrolled（マイデッキあり）、15_edit_filter_dark（闇で絞ったデッキ編集）、
  22_preset_pick（14 個のダイアログ）。準備画面から対戦を開始する経路（タイトル→準備→開始）を 1 回通す。
  human_start は ReturnTo.BattleSetup にする。
- [推奨] `表示と状態のずれを修正`（BattleScreen.cs:373）の警告を report で数え、errors に加える。BoardMirror の漏れをビルド版でも検出できる。

## 6. 作業の分け方とインタフェース
衝突しそうな点: Validation.cs:57 と V07Tests:133（D）は F の icon 名に依存する。DeckDefinition の項目（D）は準備画面（メイン）に依存する。
EventType（D）は BattleScreen（メイン）に依存する。Editor の DevTools・PlayerAutoTest は担当が書かれていない。GameVersion・SPEC の担当も書かれていない。
- [必須] 実装を始める前に §9 で次を固定する: ① enum の追加値（CardColor 5/6、Keyword.Sturdy=16、EffectKind.Drain/Discard（とライフ代償）、
  EventType.CardDiscarded とその項目の意味）。② Rules の API（§1）。③ DeckDefinition に IsMono・KeyCardId を足すことと、プリセット 14 種の ID・名前・並び
  （旧 4 種を先頭 0〜3 に置く）。④ 新しいカードの ID と ArtKey の一覧（F はこれで絵を作る）。⑤ icon のキー（icon_earth・icon_dark）と Palette の値。
  ⑥ Sim の API（`BalanceSim.Run(SimConfig)` に旧 4 種を渡せること、`DeckSim.Run(IList<DeckDefinition>)`）。⑦ ScreenRouter の API（§4）。
- [必須] Editor（DevTools の Balance Simulation で 14 種と旧 4 種の回帰を選べるようにする、PlayerAutoTest）はメインの担当にする。GameVersion と CHANGELOG はメイン、SPEC §6・10・11・12 は D にする。
- [推奨] 統合の順番: D の Core（enum・Rules・エンジン・テスト）を先に入れ、v06 回帰が PASS することを確認する。次に F の絵と D のカード・デッキを入れる
  （RunProjectValidationOnFiles は絵が揃うまで NG になるので、F を先に入れるか、同時に入れる）。最後にメインの View を入れる。

## 7. その他
- [必須] 提案 §1・§3 の枚数が実際と合わない。無属性はトークンを除いて 7 種（watchdog・old_golem・merchant・steel_colossus・mana_crystal・
  archive_keeper・energy_golem）。合計 53 は「52 種＋トークン」。無属性を 10 種にするなら追加は +3 で、合計は 106 種＋トークン = 107、
  追加は全部で 54 枚になる。§3 の表を直し、DATA-01 の期待値も 107 にする。
- [推奨] DeckDefinitions.Validate の単色の判定は `ColorA == ColorB` でよい。あわせて、14 種そろっていること、ID が重複しないこと、
  6 色それぞれに単色のデッキがあることも検査する。W1 の文言「2色にしぼるのがおすすめ」は単色にも当てはまるので、そのままでよい。
- [任意] `Palette.Dark(CardColor)` と `CardColor.Dark` は、`Palette.Dark(CardColor.Dark)` と書けてしまい読みにくい。Palette 側を DarkOf/LightOf に改名してもよい。

## 判定
**条件付き承認（[必須] を反映すること）。** 方向（enum を末尾に足す、ColorOrder で表示の順を一元管理する、準備画面を作る）は妥当。
ただし次の 5 点を直さないと、実装が食い違うか、回帰の確認ができなくなる。
1. 固定値の漏れ 7 か所と、`c < 4`（無属性以外）の扱い。
2. baseline の主張の訂正（旧 4 種を明示して回す v06 回帰と、baseline_v08 の 2 本立て）。
3. 手札破壊の乱数（State に int で持つ）と、ライフ代償の効果の定義。
4. 堅牢と貫通・吸収の関係、CardDiscarded と BoardMirror。
5. インタフェース ①〜⑦ を先に固定すること、Editor の担当、プリセット選択ダイアログ、AutoTest で新しい色を必ず表示すること。
