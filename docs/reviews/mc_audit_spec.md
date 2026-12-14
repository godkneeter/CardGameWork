# 仕様監査: 仕様書と実装の差異（ミラエス・クロニクル／旧称 エナジーチャージ・デュエル）

- 監査日: 2026-12-07
- 対象: `docs/SPEC.md`（§0〜§26）・`README.md`・`docs/DEVELOPMENT.md`・`docs/HANDOFF.md`・`docs/CHANGELOG.md` と、`EnergyChargeDuel/Assets/Scripts`（Core/AI/Sim/View）・`EnergyChargeDuel/Assets/Editor`
- 作業コピー: `/home/claude/work`（ソース・資料は変更していない。このファイルだけを書いた）
- 確認の方法: ソースを読んで突き合わせた。あわせて、dotnet のテストを作業コピーの外（`/tmp`）でビルドして実行した（結果は末尾の「実装済み機能の一覧」）
- 重大度: **高**＝仕様どおりに作ると挙動が変わる／判定が意味をなさない、**中**＝仕様と実装が食い違うが影響は限られる、または資料の誤りで作業を誤らせる、**低**＝表記ゆれ・書き漏れ・軽い古さ
- 推測で書いたところには「推測」と書いた。それ以外はソースか実行結果で確かめた事実

---

## 1. 仕様と実装が食い違う点

| # | 重大度 | 仕様の記述 | 実装 | 根拠 |
|---|---|---|---|---|
| 1-1 | 中 | §3 の自動支払い (e) は「属性の表示順（炎・水・森・土・光・闇。Rules.ColorOrder）」と書いてある | `CardColor` の **enum の値の順**（Fire=0, Water=1, Nature=2, Light=3, Neutral=4, Earth=5, Dark=6）で比べている。コメントにも「表示の順ではない。既存の結果を変えないため」とある。このため、土と光が同点になると、表示順とは逆に光が先に選ばれる | SPEC.md:44 / EnergyPayment.cs:106-107、Enums.cs:6 |
| 1-2 | 中 | §20 の UntapEnergy の選ぶ順の「属性順」 | 同じく enum の値の順（`ca < cb`）。§3 を ColorOrder と読むと、こちらも食い違う | SPEC.md:255 / EnergyPayment.cs:88 |
| 1-3 | 中 | §6「1 ターンのアクションは 30 回まで（超えたら強制的にターン終了）」 | エンジンはターンを強制的に終わらせない。30 回に達すると、Charge・Play・Attack が `FailReason.ActionLimit`（「このターンの行動回数の上限です」）で拒否されるだけで、ターン終了は可能なまま。人間は自分で「ターン終了」を押す必要がある。CPU は 29 回に達した時点で自分からターンを終える | SPEC.md:69 / GameEngine.cs:81,97,165、Rules.cs:136、CpuPlayer.cs:29 |
| 1-4 | **高** | §16・§17・§24 の合否条件「上限到達 0」（アクション上限への到達を失敗として数える） | CPU は `ActionsThisTurn >= 29` で必ず EndTurn を返す（EndTurn は回数に数えない）。一方、Sim は `ActionsThisTurn >= 30` のときだけ到達を数える。CPU 同士の Sim ではこの値に達しないので、**アクション上限の到達数は構造上いつも 0 になり、判定として働いていない**（AI が行動を空回りさせても検出できない） | CpuPlayer.cs:29 / SimGame.cs:50、SimTypes.cs:150、DeckSim.cs:29 |
| 1-5 | 中 | §10「登場時効果の対象選択は任意（キャンセル＝不発でユニットは出る）」 | 右クリック・ESC・「キャンセル」は**カードの使用そのものを取り消す**（Idle に戻り、ユニットは出ない）。対象を選ばずにユニットを出すには、別のボタン「対象を選ばずに出す」（`SkipTarget`）を押す | SPEC.md:112 / InteractionStateMachine.cs:115-119,180-183、BattleScreen.cs:154,156 |
| 1-6 | 中 | §23「CPU の相手はランダムかプリセット 4 種から選ぶ」（マイデッキ一覧） | v0.8 から、一覧の「このデッキで対戦（相手を選ぶ）」は対戦の準備画面に進み、相手はランダムかプリセット 14 種から選ぶ。§24 で置き換わったのに、§23 が直っていない | SPEC.md:304 / DeckListScreen.cs:217、BattleSetupScreen.cs:12 |
| 1-7 | 中 | §14「CanvasScaler は 1920x1080 基準、match 0.5」 | `ScreenMatchMode.Expand`（match は使っていない）。§19 には「CanvasScaler は Expand」とあり、SPEC の中で記述が食い違っている | SPEC.md:148,246 / UIFactory.cs:242-245 |
| 1-8 | 中 | §13「AI の乱数は、ゲーム用とは別の系列にする」 | CpuPlayer は乱数をまったく使わない（同点のときは InstanceId などで決める）。結果として「ゲーム用の乱数には触れない」という目的は満たしているが、記述と実装は違う | SPEC.md:144 / CpuPlayer.cs 全体（Random の使用なし） |
| 1-9 | 中 | §13「破壊・バウンスは相手のユニットだけを狙う」 | 対象を相手に限る処理は無い。`AnyUnit` の裁きの光・渦潮は、自軍ユニットを対象にする手も合法手として評価される。評価関数（自軍ユニットの価値を失う）によって、事実上は避けているだけ（推測: 傷ついた小型ユニットを手札に戻す手が、まれに選ばれる可能性がある） | SPEC.md:141 / CpuPlayer.cs:41-47、GameEngine.cs:136-139、CardDatabase.cs:85,109 |
| 1-10 | 低 | §13「攻撃（リーサル → 有利なトレード → 顔）」 | 攻撃の候補ごとに評価値の上がり幅を計算し、最大のものを選ぶ（上がり幅が 0 以下なら攻撃しない）。リーサルは評価値 100000 で自然に最優先になるが、「トレード → 顔」という明示的な順序は無い | SPEC.md:142 / CpuPlayer.cs:56-64,142-149 |
| 1-11 | 低 | §13 の関数の形 `Decide(state, engine) -> GameAction` | `Decide(GameEngine engine)`（状態はエンジンから取る） | SPEC.md:138 / CpuPlayer.cs:25 |
| 1-12 | 低 | §14 の操作できない理由「このターンはチャージ済み」（FailReason と 1 対 1） | 文言は「このターンのチャージ回数を使い切った」。FailReason は 16 値（None を含む）あり、仕様に載っていない GameOver・NotInHand・InvalidTarget・NotOnBattle・CannotAttack・ActionLimit にも、それぞれ文言がある | SPEC.md:166-175 / Rules.cs:117-139、Enums.cs:45-63 |
| 1-13 | 低 | §14 の入力の状態「… → Resolving → Idle」 | 状態は `Idle, CardMenu, Targeting, AttackSelect, Busy, CpuTurn, GameOver`。Resolving は無く、Busy が相当する | SPEC.md:160-162 / InteractionStateMachine.cs:5 |
| 1-14 | 低 | §13「演出のため 0.6 秒のウェイト（倍率は設定値）」 | 0.6 秒は `BattleScreen.CpuDelay`。倍率は対戦画面のボタン「演出速度 x1／x2」（`Tweener.Speed`）で、起動している間だけ有効。settings.txt には保存しない | SPEC.md:145 / BattleScreen.cs:47,174,1103-1106、Tweener.cs:11 |
| 1-15 | 低 | §14 のフォントの読み込み順「OS フォント（Yu Gothic UI / Meiryo）」 | 実際の順は Yu Gothic UI → Meiryo UI → Meiryo → MS Gothic | SPEC.md:150 / UIFactory.cs:388 |
| 1-16 | 低 | §14 のタイトルの項目（対戦する、マイデッキ、遊び方、クレジット） | 右下に「終了」ボタンもある。版の表記は `GameVersion.Label`（v1.3）＋「Unity 6.3」 | SPEC.md:152 / Screens.cs:227-240 |
| 1-17 | 低 | §18「ESC メニュー（降参/タイトルへ）」 | 「続ける／降参する／（戻り先）」の 3 つ。3 つ目の文言は、戻り先によって「タイトルへ戻る／デッキ一覧へ戻る／対戦の準備へ戻る」に変わる | SPEC.md:235 / Screens.cs:183-191,407-412 |
| 1-18 | 低 | §18「イラストは …（Postprocessor 不要）」 | v0.5 から `CardArtPostprocessor`（BC7・ミップマップ・最大 256）がある。SPEC の §22 とも食い違う | SPEC.md:235,285 / CardArtPostprocessor.cs |
| 1-19 | 低 | §17 の裁定「勝率基準: 合否条件ではなく警告・目標扱い」 | v0.8 から勝率は合否に含まれる（§16・§24、`Criteria94`、check_all の段 4b）。§17 の表の行が古いまま | SPEC.md:230 / SPEC.md:217、tools/dev/check_all.sh:80 |
| 1-20 | 低 | §19「Personal ライセンスでは Unity のスプラッシュ画面は消せない」 | Setup で `PlayerSettings.SplashScreen.show = false` を設定している（推測: Personal では無視されるので、結果は記述どおりになる） | SPEC.md:249 / BuildTools.cs:40 |

## 2. 仕様に書かれていない、実装上の重要な決まり

| # | 重大度 | 決まり | 根拠 |
|---|---|---|---|
| 2-1 | 中 | **対戦画面と Sim とで、デッキの並び順が違う**。View は `DeckSpec` で `CanonicalOrder`（CardDatabase の定義順）に並べ替えてからシャッフルする。Sim はプリセットのリストを書かれた順のまま使う。このため、リザルトに出る seed を Sim で使っても、同じ対局は再現できない。また、`DeckDefinitions` のカードの**書き順を変えただけで baseline_v08 が変わる** | DeckSpec.cs:46 / SimTypes.cs:6,17,41、BattleScreen.cs:269-271 |
| 2-2 | 中 | CPU の追加チャージの評価（+1.5）は、複製した状態でドローした後の手札の最大コストを見る（`MaxHandCost(after, -1)`）。潮の巡り・深海の賢者のように「ドロー＋追加チャージ」を持つカードでは、**自分の山札の一番上のカードのコストを先読みしている**ことになる。§13 が禁じているのは相手の手札・山札だけで、自分の山札については書かれていない | CpuPlayer.cs:106-111 |
| 2-3 | 中 | `EnergyCharge.Sim.dll`（BalanceSim・ReleaseRules・CardCatalog など、開発用のコード）も配布ビルドに入る（asmdef に Editor 限定の指定が無いため） | EnergyCharge.Sim.asmdef / dotnet/fixtures/build_unity6_files.txt:48 |
| 2-4 | 低 | 破壊時効果はキュー（FIFO）で解決する。ある破壊時効果で新しく破壊されたユニットの効果は、すでに並んでいる効果の後ろに付く（幅優先）。連鎖の数（100）は 1 アクションごとに 0 に戻る | GameEngine.cs:332,375,711-737 |
| 2-5 | 低 | 吸収は、攻撃された側のユニットが反撃したときにも働く（守る側の持ち主が回復する） | GameEngine.cs:396 |
| 2-6 | 低 | 支払いの手順 1 で、同じ属性のエネルギーのうち、どの 1 枚を選ぶかは InstanceId の最小 | EnergyPayment.cs:29-31 |
| 2-7 | 低 | CPU のチャージには、仕様に無い条件がほかにもある。エネルギーが 9 以上ならチャージしない。手札が 1 枚でそれが使えるならチャージしない。カードごとに「足りない属性 +4/+1.5」「同名 2 枚 +1.5」「無属性 −2.5」などで点を付けて選ぶ | CpuPlayer.cs:246-278 |
| 2-8 | 低 | 判定の順序: CheckPlay は エネルギー不足 → 属性 → 盤面が満杯 → 対象なし（スペルのみ）の順。CheckCharge では NotInHand が AlreadyCharged より先 | GameEngine.cs:76-110 |
| 2-9 | 低 | 「ランダム」の相手は、自分がプリセットならそれと同じデッキを除いて選ぶ（UnityEngine.Random を使う）。「もう一度」では、前回ランダムで決まった相手をそのまま使い、seed だけを新しくする（`Environment.TickCount`） | Screens.cs:104-110,122-126、BattleScreen.cs:335-338 |
| 2-10 | 低 | プリセットには、構築ルールに加えて次の条件がある: **警告 0**、色は 1〜2 色まで（無属性は除く）、KeyCardId がデッキに入っている、Archetype が空でない | DeckDefinitions.cs:130-155 |
| 2-11 | 低 | 構築ルールでは「存在しないカード ID」もエラーになる（§23 は「40 枚・3 枚まで・トークン不可」の 3 つだけを書いている）。マイデッキのファイル形式は 1 行目が `ECD-DECKS<TAB>1`。版が新しいファイルは閲覧のみで、41 枚以上は 40 枚に切り詰めて読む | DeckRules.cs:7,126-134、UserDeck.cs:46-59,78-79,143-145 |
| 2-12 | 低 | カードデータの検証には、§9・§24 に無い規則もある: コスト 0〜10、スペルにはキーワードを付けない、スペルの効果は OnPlay だけ、ユニットの効果に OnPlay を使わない、破壊時効果は対象を取らない、吸命・手札破壊の対象は EnemyPlayer だけ、手札破壊を破壊時効果にしない、X は 2 まで | CardDatabase.cs:215-243 |
| 2-13 | 低 | リザルトには「あなたが与えたダメージ」（`PlayerState.DamageDealt`）も出る。ターン数は人間側の自分のターン数（`PlayerTurnOf(Human)`） | Screens.cs:364-368 |
| 2-14 | 低 | デッキ編集画面には「デッキを空にする」（確認あり）がある。未保存の印は「● 未保存の変更あり」で、§0 の「特殊記号を使わない」にかかる可能性がある（推測: M PLUS 1p には ● があるので、□ にはならない） | DeckEditScreen.cs:325,587 |
| 2-15 | 低 | check_all の段 6（資料の古さ）は NG ではなく「警告」扱いで、終了コードに影響しない | tools/dev/check_all.sh:98,103 |

## 3. 古くなった記述（版・件数・画面・パス・名前）

| # | 重大度 | 古い記述 | 今の状態 | 根拠 |
|---|---|---|---|---|
| 3-1 | 中 | HANDOFF §2 の「最新のテスト結果」が v0.8b（2026-12-02 01:23、単体テスト 133 件、AutoTest 134 項目）のまま。ビルドも「01:21 に T3 でビルド」と書いてある | v0.7b（08:05）の後は単体テスト 160 件。AutoTest のスクショは 27 枚で、ビルドもやり直した（CHANGELOG による）。今回、作業コピーで実行しても 160 件がすべて合格した。DEVELOPMENT §0 は「数値は CHANGELOG と HANDOFF の最新の行にだけ書く」と決めているので、HANDOFF の数値が正本として古い | HANDOFF.md:20,22 / CHANGELOG.md:19、DEVELOPMENT.md:16 |
| 3-2 | 中 | HANDOFF の節の見出し: §3「直近の作業: v0.7a」、§3b・§3c「進行中の作業」（中身は完了）。§3 の末尾に「次回（v0.7b）…」が残っている。§5 の手順 4 は「3. 進行中の作業の未完了の項目から続ける」 | どれも完了済みで、進行中の作業は無い。再開する人が誤読しやすい | HANDOFF.md:24,32,34,43,68 |
| 3-3 | 中 | ゲームの名前: SPEC・README・HANDOFF・DEVELOPMENT・CHANGELOG の見出し、タイトル画面、PlayerSettings、settings.txt のヘッダ、配布 zip の名前が、すべて旧称「エナジーチャージ・デュエル／EnergyChargeDuel」 | 正式名称は「ミラエス・クロニクル」に変わった。資料のうち新しい名前があるのは、2026-12-07 作成の `docs/AI_WORKFLOW.md` だけ。どこまで変えるか（ファイル名・productName・保存先のフォルダ名など）は未決定のはず（推測） | SPEC.md:1、README.md:1、Screens.cs:216、BuildTools.cs:29-30、SettingsCodec.cs:79、ReleaseRules（zip 名 `EnergyChargeDuel_v<版>`） |
| 3-4 | 中 | 作業コピーの `EnergyChargeDuel/ProjectSettings/ProjectVersion.txt` が `m_EditorVersion: 2022.3.22f1` | SPEC §0 と PC の正本は 6000.3.29f1。dotnet の検証は、まず `/mnt/user-data/uploads/...` の ProjectVersion.txt を読むので、今回は通った。しかし uploads が無い会話では作業コピーの古い値を使い、ENGINE_VERSION エラーになる（推測: 検証のコードからの推論） | 作業コピーの ProjectVersion.txt:1 / dotnet/Tests/V07Tests.cs:319-322 |
| 3-5 | 低 | SPEC の 1 行目「仕様書 v0.2（確定版）」 | 2 行目に「現在の版: v1.3.1」とあり、見出しと合っていない | SPEC.md:1-3 |
| 3-6 | 低 | SPEC §15 のアセンブリ構成に、BattleSetupScreen・SettingsStore（View）、SettingsCodec（Core）、DeckSim・SimGame・LegacyDecks・Sim/Tools（ReleaseRules・CardCatalog）、Editor の ReleasePackager・CardCatalogWindow・DevTools が無い。Bootstrap と AutoTestRunner は Screens.cs ではなく Bootstrap.cs にある | DEVELOPMENT §1.2 の表には載っている | SPEC.md:185-208 / 各ソース |
| 3-7 | 低 | SPEC §0「Core/AI のソースは C# 9 と netstandard2.1 の範囲」 | Sim も同じ制約で、check_all の段 1 で確かめている（DEVELOPMENT §1.1 は Core・AI・Sim と書いている） | SPEC.md:19 / DEVELOPMENT.md:48、check_all.sh:35 |
| 3-8 | 低 | SPEC §0 の作業フォルダの一覧 | `releases\`・`UserDecks\`・`backup\`・旧 `Build\`・`dev_tests\` が載っていない（README と DEVELOPMENT には載っている） | SPEC.md:10-15 |
| 3-9 | 低 | DEVELOPMENT §4「check_all.sh: 6 段（…）」 | 段 4b（§9.4 の合否）があるので 7 項目になる。段 3 では gen_credits・cards.csv・test_sync も確かめる | DEVELOPMENT.md:121 / check_all.sh:69,80 |
| 3-10 | 低 | DEVELOPMENT §2 の logs の内容「build.log・player.log・autotest_editor・autotest_player・balance」 | `last_build.txt`（T3・T4 の照合）、`cards.csv`（T1）、`balance_v08/`、`build_exitcode.txt`・`build_errors.txt`・`build_status.txt` が無い | DEVELOPMENT.md:96 / BuildTools.cs（LastBuildPath）、CardCatalogWindow.cs:45、tools/build.bat |
| 3-11 | 低 | README の「エディタから」に載っているのは Build Windows・Run AutoTest・Setup Project の 3 つだけ | メニューは 8 つ（ほかに Validate Project、Tools/Balance Simulation、Tools/Card Catalog、Package Release、Build + Player AutoTest） | README.md:28-32 / BuildTools.cs:17,52,68、DevTools.cs:58,98、CardCatalogWindow.cs:41、ReleasePackager.cs:41、PlayerAutoTest.cs:66 |
| 3-12 | 低 | README の構成に `Assets/Scripts/Sim` が無い。`Assets/Editor` は「シーン生成とビルド用スクリプト」だけと書いてある | Sim アセンブリと、T1〜T5 の開発ツールがある | README.md:34-38 |
| 3-13 | 低 | README の「docs\reviews\ … 3 エージェントによる…」 | v0.7b からはレビュアーが D まで 4 人いる（v07b_review_[B-D]） | README.md:25 / CHANGELOG.md:12 |
| 3-14 | 低 | CHANGELOG v1.3.0 の「手札破壊（相手の手札をランダムに 1 枚捨てさせる）」 | X=2 のカード（心喰らい）もある | CHANGELOG.md:34 / CardDatabase.cs:190 |
| 3-15 | 低 | `docs/AI_WORKFLOW.md`（2026-12-07 作成）が参照する `AGENTS.md`・`docs/ROADMAP.md`・`docs/codex/`・`docs/planning/`・HANDOFF §6 が、作業コピーにまだ無い。ほかの資料（DEVELOPMENT §0 の資料の一覧など）からも参照されていない（推測: 同じ日の作業の途中） | — | docs/AI_WORKFLOW.md:5-6,14 |

### 確かめて問題が無かった主な点（参考）
- カード 107 種（炎・水・森・土・光・闇が各 16、無 10、トークン 1）。堅牢 5 種、吸命 4 種、手札破壊 3 種（X=2 は 1 種、コスト 7）。守護＋堅牢は 1 種（岩甲獣、コスト 5）。§11・§24 のとおり
- プリセット 14 種はすべて 40 枚で、同じカードは 3 枚まで。並びと名前は §12 のとおり。型は 速攻 3・制御 6・加速 3・中速 2（HANDOFF §4 の「中速 2 デッキだけ」と合う）
- 勝敗（ライフ・山札切れ・同時 0 で引き分け・100 手番・降参）、初期手札 6、後攻の 1 ターン目 2 ドロー、手札上限 10（あふれたら墓地）、盤面 5、守護、貫通と堅牢、状態チェックの順序、DestroyAtkLE、Summon、ExtraCharge（最大 2）、Drain・Discard（`GameState.RngState`）は §2〜§10 のとおり
- settings.txt（キー・BOM と CRLF の扱い・64KB・version≥2 なら読むだけ・書くのは「対戦開始」のときだけ・.bak を作らない）は §25 のとおり
- 準備画面（CPU のデッキは 3 列。ランダム＋14 種）、遊び方 7 ページ、デッキ編集（5 列、属性フィルタは「全て」＋7 色）は §24 のとおり
- cards.csv の列は §26 のとおり

---

## 4. 実装済み機能の一覧（事実のみ）

- **ルール**: 属性 7（炎・水・森・土・光・闇・無）。山札 40 枚、初期手札 6、ライフ 20（上限 20）、手札上限 10、盤面 5 体。チャージは 1 ターン 1 回（効果で最大 2 回）。合計 100 手番で引き分け、1 ターンの行動は 30 回まで。キーワード 5（速攻・守護・吸収・貫通・堅牢）、効果 12 種、対象の種類 10、トリガー 3。終了の理由 5（LifeZero・DeckOut・Draw・TurnLimit・Concede）
- **カード**: 107 種（6 色×16＋無属性 10＋トークン 1）。`Assets/Resources/CardArt` の絵は 115 ファイル（カード 107＋裏面 1＋属性アイコン 7）
- **デッキ**: プリセット 14 種（旧 2 色 4・単色 6・新しい 2 色 4。各 40 枚）。マイデッキは最大 30 個、名前は 16 文字まで。構築ルールは 40 枚ちょうど・同じカード 3 枚まで・トークン不可・未知の ID 不可、ほかに警告 3 種
- **画面**: タイトル、対戦の準備画面、マイデッキ一覧、デッキ編集、対戦、リザルト（モーダル）、遊び方（7 ページ）、クレジット、ESC メニュー。すべて uGUI をコードで構築している
- **保存**: `UserDecks/decks.txt`（形式は `ECD-DECKS 1`。一時ファイル → 置換、`.bak`、読めないファイルは `decks.broken-日時.txt` に退避、書けなければ AppData に切り替え）と `settings.txt`（準備画面の選択）。エディタでは `D:\CardGameWork\UserDecks\`、ビルド版では exe と同じフォルダの `UserDecks\`
- **AI**: `CpuPlayer`。エンジンの複製で合法手を試して評価する貪欲法で、乱数は使わない。チャージ → カード使用 → 攻撃 → ターン終了の順に決める。手札破壊は +1.0×min(X, 相手の手札枚数)、堅牢は +0.8 で評価する。演出のウェイトは 0.6 秒（x1／x2 の切り替え）
- **開発ツール**: エディタのメニュー 8 つ（Setup Project、Run AutoTest (Play Mode)、Build Windows、Validate Project〔T5〕、Tools/Balance Simulation〔T2〕、Tools/Card Catalog〔T1〕、Package Release〔T4〕、Build + Player AutoTest〔T3〕）。ほかに、ビルド前の自動検証（IPreprocessBuildWithReport）、CardArtPostprocessor、`-autotest` モード、`tools/build.bat`・`run_autotest.bat`・`play.bat`、`tools/dev/`（check_all.sh、sync_plan.py、verify_sync.py、gen_credits.py、check_docs.py、make_card_art.py）
- **テスト**（2026-12-07、作業コピーのソースを `/tmp` でビルドして実行）: 単体テスト **160 件、すべて合格**。v06 回帰（旧 4 種、6400 戦＋極端デッキとランダムデッキ 3800 戦）は SIM PASS・DECK SIM PASS・BASELINE V06 PASS（9200 試合が全行一致）。v08（14 種×1 組 100 戦＝19600 戦、極端デッキとランダムデッキ 15000 戦）は SIM PASS・CRITERIA94 PASS（総合勝率 41.8〜58.3%、全体の先攻勝率 45.3%、最大の相性 72.5%）・BASELINE V08 PASS（34600 試合）。例外は 0、終了コードは 0。プロジェクト検証（実ファイル）はエラー 0
