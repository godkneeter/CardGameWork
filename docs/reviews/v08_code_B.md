# v0.8 コードレビュー B（Unity・C#・ルールエンジン）

対象: Core（Enums・GameEvent・Rules・GameState・GameEngine・BoardMirror・EnergyPayment・DeckRules・CardDatabase・DeckDefinitions・Validation・GameVersion）、
AI/CpuPlayer.cs、Sim（SimTypes・DeckSim・LegacyDecks）、View（UIFactory・CardView・Screens・BattleScreen・DeckListScreen・DeckEditScreen・Bootstrap・BattleSetupScreen）、
dotnet/Tests/V08Tests.cs、tools/dev/check_all.sh。
実測: /tmp で Core・AI・Sim とテストをビルドし、`Tests.dll 400` を実行した（80 秒）。単体テストは 120 件 PASS・1 件 FAIL。
FAIL の V8-53 は、私が別の場所でビルドしたため fixtures が見つからなかっただけ（下の [任意]）。V06 SIM・DECK SIM PASS、BASELINE V06 PASS（9200 行）、
v08 SIM（19,600 戦）・DECK SIM（15,000 戦）PASS、BASELINE V08 PASS（34,600 行）。補助として、プリセットに入っていないカードを数える小さなプログラムを書いて実行した。

## 1. 必須条件（Round1・Round2）とインタフェース ①〜⑦ の確認
| 項目 | 結果 | 根拠 |
|---|---|---|
| 固定値の漏れ（R1 §1 の表） | OK | grep で `new int[5]`・`c < 4`・`(CardColor)i`・`{0,1,2,3}`・`Next(4)` が 0 件。EnergyPayment.cs:36,44,62,64、CpuPlayer.cs:252、DeckRules.cs:29,168,180,227,232、DeckSim.cs:101-108、DeckListScreen.cs:14-16,34-80、DeckEditScreen.cs:211-215,356,385、BattleScreen.cs:755-765、Screens.cs:200-210、Validation.cs:59-63 |
| 「無属性以外」のループ | OK | `Rules.NonNeutralColors` を使っている（DeckRules.cs:168,180,232、Screens.cs:201） |
| ① enum | OK | Enums.cs:6（Earth=5・Dark=6）、:18（Sturdy=16）、:23（Drain・Discard は末尾）。GameEvent.cs:30-31（CardDiscarded・DamageReduced は末尾） |
| ② Rules | OK | Rules.cs:48-71。ColorOrder・NonNeutralColors は ReadOnly。静的初期化の順番も正しい（:50-52 の配列 → :55-57）。ColorName は 7 色、default は「？」。KeywordNames（:111）に堅牢がある |
| ② RngState | OK | GameState.cs:113-130。値型で Clone に乗り、GameRng は進めない（GameEngine.cs:59）。V8-32 で再現性と Clone を確かめている |
| ③ DeckDefinition | OK | DeckDefinitions.cs:14-33（IsMono・KeyCardId・Archetype・ColorLabel・Colors）。Validate は重複・KeyCardId・Archetype・1〜2 色を検査（:118-140） |
| ④ カード 54 枚・合計 107 | OK | V8-50 |
| ⑤ アイコンのキーと Palette | OK | Rules.ColorIconKey（Rules.cs:88-101）、UIFactory.cs:28-49（闇は C-3 の値で、土と闇の暗い版は ×0.45） |
| ⑥ Sim | OK | SimTypes.cs:37 `SimConfig.Legacy`、DeckSim.cs:135 `Run(presets, legacy)`、LegacyDecks.cs（凍結し、REG-01 で SHA を照合）。check_all.sh:67-75 は 2 本立ての照合 |
| ⑦ View | OK | Screens.cs:72 `ShowBattleSetup`、`ReturnTo.BattleSetup`（:10）。CpuPresetChoice・PickCpu・StartBattle(presetId) は削除済み（grep で 0 件）。settings.txt は §9.5 で v0.8b に送ると決めたので、今回は起動中だけ覚える実装で妥当 |

## 2. エンジンの正しさ
- 堅牢（GameEngine.cs:594-606）: 1 か所で軽減し、軽減するたびに DamageReduced を出す（0 になっても出す）。§9.2 どおり。
  貫通（:388-394）は `Max(0, atk-1) - healthBefore` で計算し、吸収（:395）は atk のまま。V8-10〜12 で確かめている。正しい。
- 吸命（:530-534）: ダメージ → 回復の順。StateCheck は DoPlay の「効果 1 つごと」（:345, 355）と ProcessTriggers で行われる。致死の吸命で勝つことも V8-20 で確かめている。正しい。
- 手札破壊（:535-553）: `State.NextRandom(opp.Hand.Count)` で選び、手札 → 墓地へ移して CardDiscarded を出す。手札が 0 なら不発で、乱数は進まない。正しい。
  CPU の先読み（CloneEngine）は複製の中で乱数を進めるが、元の状態には影響しない（V8-33 で「Decide の前後で Fingerprint と RngState が同じ」と確かめている）。
- BoardMirror（BoardMirror.cs:135-140）: CardDiscarded では手札から墓地へ移し、DamageReduced では何もしない。SimGame が毎手 Diff を照合し、v08 の 34,600 戦で例外は 0。
  View の自己修復の警告（BattleScreen.cs:386）は、AutoTest でエラーとして数えている（Bootstrap.cs:143）。
- CPU（CpuPlayer.cs:119-138, 175）: Evaluate に相手の手札の項は無い。PlayBias の手札破壊の補正は `min(X, 相手の手札枚数)`、堅牢は +0.8。§9.2 どおり。
- [任意] 手札破壊 X=2 で 1 枚目を捨てた後に手札が尽きると、「手札がないため不発」と出る（GameEngine.cs:540-544）。1 枚は捨てているので、
  2 枚目以降は「これ以上捨てる手札がない」のような文にする。

## 3. 「吸命と手札破壊は闇だけ」の規則（CardDatabase.cs:247）の判断
**v0.8 では残してよい（賛成）。** 理由:
- §9.2 の上限「闇に 4 種まで」「闇に 3 種まで」は、闇以外に置かないことを前提にした数え方になっている。この規則があれば、:254-256 の全体の数と「闇の数」が一致する。
- 土と闇、森と闇の役割を分ける（A の必須-1）ことを、データの検査で保証できる。
- ただし、これはエンジンの不変条件ではなく「v0.8 のデザインの規則」。
  - [推奨] SPEC §10 に「吸命・手札破壊は闇のみ（v0.8 の方針）」と書く。理由（上限の数え方）も添える。
  - [任意] v0.9 で PayLife や無属性の吸命を検討するときに外しやすいように、`DarkOnlyEffects = { Drain, Discard }` のような定数にしておく。
- 堅牢には属性の制限が無く、全体で 5 種までの上限だけがある（§9.2「全体で 5 種」と一致）。こちらは今のままでよい。

## 4. View
- [必須] **v0.8 で足した無属性 3 種（wandering_bard・iron_gate・masked_colossus）が、どのプリセットにも入っていない**（補助プログラムで確認した）。
  総当たり（BalanceSim）はプリセット同士だけなので、この 3 種の使用数は必ず 0 になり、§9.4 の合否「使用数 0 のカードが無い」を満たせない。
  単色か混色のプリセットに入れるか、合否の数え方を「ランダムデッキの試合を含む」に変えるかを決める。あわせて、この判定を
  dotnet（PrintSimulation の後）で自動化する。今は使用数を一部のカードについて出力するだけで、合否の判定が無い（Program.cs:665-667）。
  「1 組で 80% を超える相性」「土どうしの平均手番」の注意の数え方も、SimReport か Tests で自動にする（§9.4）。
- 準備画面（BattleSetupScreen.cs）: 座標を確かめた。左のスクロールは 50〜930 × 180〜870。
  右の 15 枚は pitch 138・高さ 128 で、下端は 860 になり、パネル（〜876）に収まる（:356-365）。下の帯（890〜1050）と対戦開始（1440〜1880）も重ならない。
  ESC は ModalStack.Attach（:71）で戻る。無効なマイデッキは押せず、理由を出す（:302-310）。前回の選択が削除されたり無効になったりしたときは、プリセットの先頭に戻す（:79-86）。問題なし。
- 戻り先: 結果 →「デッキを変えて対戦」→ 準備画面（BattleScreen.cs:321）、準備画面の「戻る」→ 開いた元（SetupFrom。Screens.cs:75）、
  開始に失敗したとき → 準備画面か一覧（Screens.cs:134-145）。「もう一度」は、ランダムで決まった相手のまま再戦する（:330）。いずれも正しい。
- エネルギー欄（BattleScreen.cs:766-777）: 7 色で 368 + 7×(110+8) = 1194 で、1200 に収まる。幅が 100 未満のときは名前を省き、アイコンを残す。AutoTest でも幅を検査している。
- [推奨] デッキ編集のキーワード欄（DeckEditScreen.cs:281）の「吸収：与えたダメージぶん回復」は、仕様（攻撃力ぶん回復）と違う。
  堅牢が入って「与えたダメージ」と「攻撃力」が食い違うようになったので、「攻撃力ぶん回復」に直す（遊び方の Screens.cs:250 は正しい）。
- [任意] カードの右上の属性アイコン（CardView.cs:126-136。中心 -10k、32k 四方）は、名前の板（右の余白 22k）と約 4k 重なる。
  名前が長いカード（例「古代獣ガイアロス」）のスクショで、文字が欠けていないか確かめる。
- [任意] タイトルの装飾アイコン（Screens.cs:202-209。y=30〜270）は、題字の後ろに重なる。透明度 0.18 なので許容範囲だが、スクショで確かめる。

## 5. テスト・Sim・check_all
- [推奨] `DeckSim.Run(…, legacy: true)` は、ランダムデッキの 1000 戦も回している（DeckSim.cs:182）。しかしカードの候補に v0.8 の新カードが入るので、
  v0.6 と同じ条件ではない。照合からは外されている（check_all.sh:67）が、出力の「V06 DECK SIM」に混ざって紛らわしい。
  legacy のときはランダムデッキを回さないか、出力に「（ランダムは参考）」と書く。
- [任意] V8-53（V08Tests.cs:355）は fixtures のパスを `AppContext.BaseDirectory/..` で作っている。`--root` を使えば、どこでビルドしても動く。
- [任意] 型（Archetype）の内訳は 制御 6・速攻 3・加速 3・中速 2 になっている。A の推奨-4「各型 3 種以上」に中速が届かない。デザインとして良いかを A に確認する。

## 判定
**条件付き承認。** エンジン（堅牢・吸命・手札破壊・RngState・BoardMirror）は §9.2 どおりで、テストも十分にある。インタフェース ①〜⑦ と固定値の置き換えも満たしている。
[必須] は 1 件。新しい無属性 3 種がどのプリセットにも入っておらず、§9.4 の合否「使用数 0 のカードが無い」を満たせない。
直し方（プリセットに入れるか、数え方を変えるか）を決め、判定を自動にすること。[推奨] は、キーワード欄の吸収の文、SPEC への「闇だけ」の規則の記載、legacy のランダムデッキの扱い。
