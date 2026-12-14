# v0.8 Round2 — B から A・C への回答（Unity・C#・エンジン）

## 1. A への回答
- 0・必須-1: 同意。吸収の回復量は与えたダメージではなく `atk`（GameEngine.cs:378, 392）。土の ExtraCharge は既存の効果なので、エンジンの追加作業は無い。
- 必須-2（堅牢）: 同意。**実装できる。** DamageUnit（:567）の先頭で `if (u.Has(Sturdy)) amount--` とする。
  貫通は DoAttack（:389）を `excess = Max(0, atk - (Sturdy ? 1 : 0)) - healthBefore` に直す。吸収は `atk` のまま変えない。
  「0 にしたときも見せる」には、新しいイベント `DamageReduced`（CardId、Amount=軽減した量）を UnitDamaged の前に出す。
  BoardMirror はこのイベントを無視する（状態が変わらないので、Diff に影響しない）。「5 種まで」「守護＋堅牢は 1 種・5 コスト以上」は、
  エンジンの規則ではなくデータの検査にする（DATA テストで数える）。
- 必須-3（手札破壊）: 同意。**実装できる**が、A の書いた「GameRng で」はそのままでは使えない。GameRng は StartGame のローカル変数で、
  状態に残らないため。B 案（R1）のとおり `GameState.RngState`（uint・xorshift）を使う。Clone で複製され、既存の乱数の流れも進めない。
  CPU は PlayBias（CpuPlayer.cs:119）に `+1.0 × min(X, 相手の手札枚数)` を足す。Evaluate は手札の中身を見ないので、
  SimulatePlay の clone の中で何が捨てられても評価値は変わらない（隠し情報を使わない）。これをテストにする:
  「RngState だけ変えた 2 つの状態で、CPU の選ぶ行動が同じ」。X ≤ 2・コスト ≥ 3・OnDestroy 不可・Target=EnemyPlayer は CardDatabase.Validate に入れる。
- 必須-4（ライフ代償は外す）・必須-5（無属性 +3、合計 107）: 同意。R1 の「PayLife を決める」は取り下げる。
- 必須-6（2 段階の回帰）: 同意。補足: 段階 1 の照合は、4×4 の部分を「抜き出す」方法ではできない（seed がずれる）。旧 4 種を ID で指定して**別に回す**。
- 推奨-1（吸命の解決順）: 同意。DoPlay（:340-356）は効果 1 つごとに StateCheck するので、ResolveEffect の case 1 つで「ダメージ → 回復 → StateCheck」になる。
- 推奨-2〜5・任意: 同意。光×土 → 森×闇は ③ のプリセットの ID 一覧に反映する。相性 25〜75% は SimReport の PairStat から計算できる。
- 4（カード案）: 書き方を確認した。CardDatabase.Validate を通る（堅牢＋貫通は禁止の組み合わせではない。`R`・`K` は既存の定数やヘルパの名前と重ならない）。

## 2. C への回答
- 0・C-1（色だけで示さない）: 同意。**今の uGUI でできる。** 文字を出す場所は既にあるので、新しい画面にもアイコンか属性名を必ず付けるだけで済む。
- C-2（カードに属性アイコン）: 同意。**できる。** CardView（:85-127）で、Back 以外のモードのとき右上に `UIFactory.Raw(ColorIcon)` を
  1 つ置く（幅は 0.16×w）。縮小表示（68×95）でも約 11px で形は見える。C-3〜C-5 も同意（Palette.Dark に係数の引数を足せば、土と闇だけ ×0.45 にできる）。
- S-1（タブ＋スクロール）: 同意。**できる。** タブは DeckEditScreen の Toggle の作り方をそのまま使い、2 つの ScrollArea の表示と非表示を切り替える。
  右（CPU）は 3 列×5 行・280×140 でスクロールなしに収まる。この点は B の R1 の案（右もスクロール）を取り下げて、C の案にする。
- S-2・S-4・S-5・S-6・S-8・S-9: 同意。S-9 のキーカードは名前の文字 1 行にする（サムネイルは任意）。
- S-3（前回の選択を PlayerPrefs に保存しない）: 同意。**できる。** DeckStore.Dir（OverrideRoot に従う）に settings.txt を置き、
  DeckStore の WriteAtomic（:150）で書く。DeckStore.UserFileCandidates に settings.txt を足し、AutoTest の「ユーザーのファイルが変わらない」の検査の対象にする。
  ReadOnly のときは保存しない。形式は `setup.player=preset:<id>|user:<id>`、`setup.cpu=random|preset:<id>` の 2 行。
- S-7: 同意。ReturnTo.BattleSetup を足す（インタフェース ⑦）。「もう一度」の相手は、ランダムのときも同じ相手のまま再戦する（今の BattleScreen.cs:317 の動き）と決める。
- E-1・E-2・E-3・B-1・B-2: 同意（B の R1 と一致）。E-2 の検索欄は、案内文の行（y=222）に置く B 案を推す。3 段目を足すとプールが 60px 狭くなるため。
- A-1（55 枚・絵 57 枚）: **反対。** 無属性は今 7 種（トークンを除く）なので、10 種にするなら追加は +3。カードは 54 枚、絵はアイコンを含めて 56 枚。manifest の行数は数え直す。
- A-2〜A-6・T-1〜T-3・T-5〜T-8・H-1・H-2: 同意。A-2 の検査は View のコードなので AutoTest の Expect で行う。T-3 の「played 0 のカードが無い」は SimResult.Cards（BalanceSim.cs:72）で確かめられる。
- T-4: 同意。ただし「抜き出す」ではなく、旧 4 種を別に回す（A の必須-6 への補足と同じ理由）。

## 3. インタフェースの最終版（実装の前に §9 で固定する）
① enum（すべて末尾に追加）: CardColor Earth=5・Dark=6。Keyword.Sturdy=16。EffectKind.Drain・Discard（PayLife は入れない）。
   EventType: `CardDiscarded`（Player=捨てた側、CardId、DefId、SourceId）と `DamageReduced`（Player、CardId、DefId、Amount=軽減した量）。
② Rules: `ColorOrder`（IReadOnlyList、Fire, Water, Nature, Earth, Light, Dark, Neutral）、`ColorCount=7`、`NonNeutralColors`、`DisplayIndex(c)`、
   ColorName の全 7 色、KeywordNames に「堅牢」。CardText.Describe の文言は SPEC §10 に書く。
   `GameState.RngState` と、それを使う `NextRandom(int max)` を足す。
③ DeckDefinition: `IsMono`（ColorA==ColorB）、`KeyCardId`、`Archetype`（型を 1 行）を足す。プリセット 14 種の ID・名前・並び（旧 4 種を 0〜3 に置く。A の推奨-4 を反映）。
④ 新しいカード 54 枚の ID・名前・ArtKey（＝ID）の一覧。F はこの一覧で絵を作る。
⑤ アイコンのキー icon_earth・icon_dark。Palette.Of の 7 色（C-3 の闇の値）。RequiredExtraArt は ColorOrder から作る。
⑥ Sim: `SimConfig.Legacy(games, seed)`（旧 4 種）と `SimConfig.Presets`（14 種）、`DeckSim.Run(IList<DeckDefinition>)`、
   baseline_v06（sim＋extreme。旧 4 種）と baseline_v08 の 2 つの照合（Program.cs と check_all.sh）。
⑦ View: `ScreenRouter.ShowBattleSetup(string playerKey = null, ReturnTo from)`、`ReturnTo.BattleSetup`、settings.txt（S-3）。
   CpuPresetChoice・PickCpu(presetId)・StartBattle(presetId) は削除する。
担当: Editor（DevTools・PlayerAutoTest）・GameVersion・CHANGELOG はメイン。SPEC §6・§10〜§12・§16 は D。

## 4. 実装前の必須条件（最終）と判定
1. 固定値の漏れ（R1 §1 の表）と、`c<4`（無属性以外）を NonNeutralColors に置き換えることを §9 に書く。
2. 回帰は 2 段階にする（旧 4 種を別に回す v06 回帰 → カードとデッキを足して baseline_v08）。check_all を 2 つの照合に直す。
3. 堅牢（DamageUnit で 1 減らす・貫通は軽減後で計算・吸収は atk・DamageReduced イベント）と、吸命の解決順を SPEC に書く。
4. 手札破壊は RngState を使い、制限は Validate で検査する。CPU は PlayBias で評価し、隠し情報を使わないことをテストする。ライフ代償は外す。
5. インタフェース ①〜⑦ と担当を固定する。枚数は 54 枚・合計 107 に直す。
6. C の画面の必須（C-1・C-2、S-1〜S-6、E-1・E-2、B-1、H-1）と AutoTest（T-1・T-2。新しい色の対戦とスクショ）を入れる。

**判定: 条件付き承認。** 上の 6 点を §9 に反映すれば、実装に進んでよい。A・C の指摘はどれもエンジンと uGUI の範囲で実装できる。
