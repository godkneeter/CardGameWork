# コードレビュー — Reviewer C（QA / UX / ライセンス）

対象: `Core/InteractionStateMachine.cs`、`Core/BoardMirror.cs`、`View/BattleScreen.cs`、`View/Screens.cs`、`View/CardView.cs`、`dotnet/Tests/Program.cs`、`docs/CREDITS.txt`、`docs/licenses/`、`Resources/Credits.txt`
基準: `docs/SPEC.md` v0.2 の §14・§18、`docs/reviews/round1_C_qa.md` の (4)
実行結果: `./build_tests.sh && dotnet out/Tests.dll 50` → Unit 45/45 合格、Sim 800 戦で例外 0・上限到達 0、SIM PASS

凡例: **重大** = リリース前に必ず直す / **中** = 直すべき（バグ・仕様違反・品質リスク） / **軽微** = 余裕があれば直す
（パスは `Assets/Scripts/` 以下。行番号はレビュー時点のもの）

総評: 重大な指摘はありません。状態遷移は仕様 §14 をほぼ満たしています。プレイヤーが完全に操作不能になる経路は見つからず、ESC メニューの「タイトルへ戻る」が常に逃げ道として残っています。UI 文言の全文字は M PLUS 1p に含まれ、JIS X 0208 の範囲内です（機械チェック済み）。クレジットは CC BY 3.0 と OFL の要件を満たしています。主な課題は次の 4 つです。(a) 降参・決着の周りの細かいずれ、(b) 例外が出たときに進行が止まる構造、(c) 任意対象の選択中に案内文がボタンで隠れること、(d) テストの抜け（ISM の分岐、拒否時の状態不変、クレジット整合）。

---

## (1) 入力の状態遷移（仕様 §14 との対照）

| 仕様 §14 | 実装 | 判定 |
|---|---|---|
| Idle → 手札 → CardMenu →「使う」→ Targeting → Resolving → Idle | ISM `ClickHandCard` / `ChooseUse` / `ChooseTarget` → `Submit`(Busy) → `Sync` | OK |
| CardMenu →「チャージ（エネルギーにする）」 | `ChooseCharge`。ラベルも仕様どおり | OK |
| Idle → 攻撃可能ユニット → AttackSelect → 対象 | `ClickUnit` / `SelectAttacker` / `TryAttack`。同じユニットを再クリックするとキャンセル | OK |
| キャンセル（右クリック / ESC / ボタン） | `Update` の右クリック・ESC、キャンセルボタン、背景クリック | OK |
| CPU 手番・演出中は入力ロック（ホバーは可） | `ism.Lock()` と `playing` フラグ。ホバーは CardView 側で常に有効 | OK |
| GameOver で CPU コルーチンを止め、0.6 秒待たずにリザルトへ | CPU 分岐は待ってから Decide する順序なので、決着後に余計な待ちは入らない | ほぼ OK（下記 C-01, C-02） |
| 最初の 2 ターンはヒント | `HintText()` | OK（文面は C-10） |
| 対象選択中は「対象を選んでください（右クリックでキャンセル）」 | `RefreshInteraction` | OK（ただし C-03 で一部が隠れる） |

### 中

- **C-01 [中] CPU のウェイト中に降参すると、ゲーム終了後に CPU が行動を試みてエラーログが出る**
  `View/BattleScreen.cs:249-257`。`Tweener.Wait(CpuDelay)` の間に ESC メニューから降参すると、`Concede()`（300-309 行）はエンジンへ直接適用します。ところがループは待ちから戻ったあと、IsOver を確認せずに `ai.Decide` → `engine.Apply` を実行します。Decide は EndTurn を返しますが Apply は `GameOver` で拒否されるので、`Debug.LogError("CPU の不正な行動 …")` が出て、さらに EndTurn の再送も拒否されます。結果画面には正しく進みますが、Development ビルドではエラーのオーバーレイが出ますし、AutoTest のエラー集計も汚れます。
  修正: 249 行の直後に `if (engine.State.IsOver) break;` を入れる。

- **C-02 [中] 演出中に降参しても、その演出列は最後まで再生される（仕様「GameOver で止めてリザルトへ」とずれる）**
  `View/BattleScreen.cs:315-323`。`PlayEvents` は IsOver を見ていません。CPU の攻撃演出の途中で降参すると、ログでは「ゲーム終了：CPUの勝利（降参）」の後にダメージの行が続き、数秒後にようやくリザルトが出ます。
  修正: foreach の先頭に `if (engine.State.IsOver && mirror.IsOver) break;` を入れる（降参で mirror に GameOver を適用済みのとき）。もしくは降参用のフラグ `concedeRequested` を立てて途中で抜ける。なお、エンジン側の決着（GameOver が最後のイベント）ではこの問題は起きません。

- **C-03 [中] 任意対象（ユニットの登場時効果）の選択中、案内バナーの右側が「対象を選ばずに出す」ボタンに隠れる**
  `View/BattleScreen.cs:115-124, 684, 688`。バナーは x=290〜1490 の中央寄せで 24pt、「対象を選んでください（右クリックでキャンセル）」は 23 字・約 552px なので x≈614〜1166 に描かれます。skipTargetButton（x=1010〜1240、y=412〜464）が後から生成されて手前に描画されるため、「キャンセル）」付近が隠れます。AttackSelect では 25 字・約 600px で x≈590〜1190 となり、cancelButton（1255〜）とは重なりません。
  修正: (a) バナーの幅を `BoardW - 450` 程度にして左寄せにする、または (b) 2 つのボタンをバナーの下（y≈470、自軍バトルゾーンとの間）に移す。あわせて、任意対象のときだけ文言を「効果の対象を選んでください（対象なしで出すなら右のボタン／右クリックでキャンセル）」にすると、§10 の「キャンセル＝不発で出る」との混同が減る（C-11 参照）。

- **C-04 [中] 演出中に例外が出るとメインループが止まり、盤面が反応しなくなる**
  `View/BattleScreen.cs:228-286, 315-333`。`MainLoop` → `PlayEvents` → `Animate` は入れ子のコルーチンなので、`mirror.Apply`（例: `BoardMirror.cs:80` で `e.Player` が範囲外なら `p` が null になり NRE）や `Animate` で例外が 1 回出ると、ループ全体が止まります。`playing=true` のまま残るので盤面のクリックはすべて無視されます。ESC メニューで抜けられるので完全な行き止まりではありませんが、プレイヤーから見ると「固まった」状態です。
  修正: `PlayEvents` で 1 イベントずつ `try { mirror.Apply(e); } catch (Exception ex) { Debug.LogException(ex); mirror = BoardMirror.FromState(engine.State); }` とする。`Animate` は yield をまたぐので try で囲めないため、`MoveNext` を自前で回すラッパー（`SafeRun(IEnumerator)`）を通す。`finally` 相当で `playing=false` を必ず戻す。

### 軽微

- **C-05 [軽微] 「相手のターン」のトーストが実際には一度も出ない**
  `Core/InteractionStateMachine.cs:58, 125` はトーストを `State == CpuTurn` のときだけ出します。しかし BattleScreen は CPU 手番中に `ism.Lock()`（Busy）しか呼ばず（247 行）、そもそも `OnCardClicked`（755 行）が `playing` の間は早期 return します。仕様の文言リストにある 9 件のうち、この 1 件だけが死んでいます。
  修正: `OnCardClicked` / `OnLeaderClicked` の先頭で `if (engine.State.Active == Cpu && !engine.State.IsOver) { ShowToast(Rules.FailText(FailReason.NotYourTurn)); return; }` とする。もしくは ISM 側で `!MyTurn` なら State に関係なくトーストを出す。

- **C-06 [軽微] メニューを開いたまま CardMenu 状態で ESC を押すと、メニューではなく選択のほうが閉じる**
  `View/BattleScreen.cs:827-831`。CardMenu の間に「メニュー(ESC)」ボタン（143 行）でメニューを開いた場合、最初の ESC は選択のキャンセルに使われ、メニューは開いたままになります。
  修正: 先に `escMenu.IsOpen` を判定し、開いていれば閉じる処理を優先する。メニューを開くときに `CancelSelection()` も呼ぶ。

- **C-07 [軽微] ESC メニューの間も CPU が行動を続ける。「タイトルへ戻る」に確認が無い**
  `View/Screens.cs:250-255`。メニューは一時停止にならないので、読んでいる間に負けることがあります。「タイトルへ戻る」は 1 クリックで対戦を破棄します。
  修正: メニューを開いている間は MainLoop の CPU 分岐を `while (escMenu.IsOpen) yield return null;` で待たせる。「タイトルへ戻る」と「降参する」は 2 段階の確認（ボタンのラベルを「本当に戻る？」に変える程度）にする。

- **C-08 [軽微] 決着後のウェイト**
  `View/BattleScreen.cs:283` の `Wait(0.4f)` は仕様の「0.6 秒のウェイトは入れない」には反しません（決着演出の余韻）。ただ、意図をコメントで残しておくとよいです。

- **C-09 [軽微] `UseBlockReason` / `ChargeBlockReason` が CardMenu 以外で `""` を返す**
  `Core/InteractionStateMachine.cs:68, 78`。null（使える）と ""（状態外）の区別が呼び出し側に任されていて、取り違えると「使えない：」と表示されます。
  修正: 状態外では `"―"` などの明示値か例外にする。または `bool TryGetUseBlock(out string)` にする。

- **C-10 [軽微] ヒントが盤面の状況と合わないことがある**
  `View/BattleScreen.cs:696-704`。1 ターン目のチャージ後は、使えるカードが無くても「光っているカードは使えます」と出ます。2 ターン目は、ユニットがいなくても「光っているユニットを…」と出て、チャージを促す文がありません。
  修正: 未チャージなら毎ターン（2 ターン目まで）チャージのヒントを出す。使えるカードが無ければ「使えるカードが無いときは『ターン終了』」、攻撃できるユニットがいるときだけ攻撃のヒントを出す。未使用の `HintTurnsShown`（46 行）は削除する。

- **C-11 [軽微] 任意対象のキャンセルの意味が仕様 §10 と §14 で食い違っている**
  §10 は「キャンセル＝不発でユニットは出る」、§14 は「キャンセルで Idle」です。実装は §14 を採用し、§10 の動作は「対象を選ばずに出す」ボタン（`SkipTarget`）に分けています。これは妥当な解決なので、仕様書 §10 の文言を「対象を選ばずに出すボタン＝不発で出る」に直しておくことを推奨します。

- **C-12 [軽微] 相手がチャージしたカードを盤面で確認できない（仕様 §4「表向きで見える」）**
  `View/BattleScreen.cs:603-631`。エネルギーゾーンは属性別のチップだけで、カード名はログ（`GameEngine.cs:309`）にしか出ません。
  修正: チップにホバーしたら、その属性のエネルギーにあるカード名一覧を詳細パネルに出す。もしくは仕様を「ログで公開」に改める。

- **C-13 [軽微] 演出の終わりで RefreshInteraction が `playing=true` のまま計算される**
  `View/BattleScreen.cs:331-332`。`SyncBoard()`（中で RefreshInteraction を呼ぶ）の後に `playing=false` にしています。いまは次のループ周回で再計算されるので実害はありませんが、順序を入れ替えるか、`playing=false` の後でもう一度 `RefreshInteraction()` を呼ぶほうが安全です。

---

## (2) UI 文言

### 文字種チェック（機械チェック済み）
`Assets/Scripts/**/*.cs` の全文字列リテラル（コメントを除く）と `Resources/Credits.txt` について、ASCII 以外の全文字を `MPLUS1p-Bold.ttf` の cmap（fontTools）と ISO-2022-JP（＝JIS X 0208）エンコードで検査しました。**フォントに無い文字は 0、JIS X 0208 外の文字も 0** です。問題として挙げられていた「／ … × ― → ・ 「」 ■ ※」はすべてフォントに収録されています。絵文字・サロゲートもありません。
→ この検査を dotnet テストにすることを推奨します（(3) の T-NEW-08）。

### 操作できない理由の文言（仕様 §14 のリストと `Core/Rules.cs:59-81` の対照）
仕様の 9 件はすべて 1 対 1 で存在します。仕様にない理由（GameOver / NotInHand / InvalidTarget / NotOnBattle / CannotAttack / ActionLimit）にも、すべて日本語の文言があります。

- **C-14 [軽微] `Rules.cs:66`「エネルギー不足（あと2）」と仕様「（あと N）」で空白の有無が違う**: 日本語としては空白なしで問題ありません。仕様書のほうを「（あとN）」に合わせてください。
- **C-15 [軽微] `Rules.cs:79` の `default: return r.ToString();`**: 今後 enum を追加したとき、英語の識別子がそのまま画面に出ます。全 enum 値をテストで網羅してください（T-NEW-07）。

### 読みやすさ・表記の揺れ
- **C-16 [軽微] 「使う」と「チャージ」で、使えないときのボタン表記が揃っていない**: `BattleScreen.cs:735` は「使えない：◯◯」、738 行は理由だけ（「このターンはチャージ済み」）です。「チャージできない：…」に揃えるか、両方とも理由だけにしてください。
- **C-17 [軽微] 使えない理由のラベルが 2 行に折り返し、切れるおそれがある**: `BattleScreen.cs:735`。「使えない：炎属性のエネルギーが必要」（17 字×17pt≈289px）は、ボタン内の幅 264px を超えて 2 行になります。高さ 50px に対して 2 行で約 49px なので、Truncate で 2 行目が落ちる可能性があります。
  修正: ラベルの Text に `resizeTextForBestFit=true; resizeTextMinSize=12` を設定する。もしくは「使えない」をボタンに、理由をボタン下の小さな文字に分ける。
- **C-18 [軽微] 「CPU」の後の空白の揺れ**: `Screens.cs:79`「CPU のデッキ」と、`BattleScreen.cs:342, 464, 644`「CPUのターン」「CPUが使用」が混在しています。どちらかに統一してください（仕様は「CPU のターン」）。
- **C-19 [軽微] コロンの全角・半角の揺れ**: `GameEngine.cs:54`「先攻: 」と 322 行「（対象: 」が半角で、ほかのログは全角「：」です。全角に統一してください。`CardText` の「トークン(1/1)」も、日本語文中なので「トークン（1/1）」が自然です（`Rules.cs:134`）。
- **C-20 [軽微] `GameEngine.cs:584`「◯◯は手札に戻り消滅した」**: トークンは手札に戻らないので、「◯◯は消滅した（トークン）」のほうが正確です。
- **C-21 [軽微] 遊び方の文面（`Screens.cs:140-144`）**
  - 守護の「相手は守護を持つユニットから攻撃しなければならない」は、「から」が「先に」とも「〜を起点に」とも読めます → 「守護を持つユニットがいる間、相手はそのユニットしか攻撃できない（タップ中も有効）」。
  - 「ダメージは回復しません」 → 「ユニットが受けたダメージは、ターンが変わっても回復しません」（ライフの回復と混同しやすいため）。
  - 1 ページ目に「手札は最大 10 枚（あふれたカードは墓地へ）」「効果によるドローで山札が尽きても負けない」を追記する。
  - 仕様の「遊び方 4 ページ」に対して 5 ページ（操作方法を追加）です。改善なので、仕様のほうを 5 ページに直してください。
- **C-22 [軽微] リザルトの敗因が主語なしで分かりにくい**: `GameEngine.cs:691` の「ライフが0になった」は、勝利の画面でも敗北の画面でも同じ文です → 勝敗に応じて「相手のライフを0にした」／「ライフが0になった」に変える。

---

## (3) テストの抜け（Round1 の (4) との対照）

現状 45 件のうち、カバー済みの主なもの: SET-01/02、CHG-01/02、COST-01/02/05 相当（COST-09）/07 相当（ISM-02）/10、ATK-01〜04（タップ中の守護・反撃を含む）、KW-01〜03、EFF の主要分（バウンス・トークン消滅・あふれ・ブースト・生成上限・強化・DestroyAtkLE）、END（同時決着、ライフ判定 → 破壊時の順序、降参、ターン上限、GameOver が最後のイベント）、ISM-01〜06、AI-01〜03。シミュレーションでは毎手、不変条件と BoardMirror の差分を検証しています（とても良い）。

重要度の高い順に、足りないテストを挙げます。

| 優先 | ID | 内容 | 理由 |
|---|---|---|---|
| 中 | T-NEW-01（T-TRN-03 / T-INV-05） | 相手ターン中の Charge/Play/Attack、手札外のカード ID、不正な対象を Apply → すべて `!Ok`、かつ **状態のスナップショット（Clone を直列化して比較）が不変** | 拒否された命令の副作用（エネルギーの部分タップなど）を検出できる唯一の手段。いまは理由コードしか見ていない |
| 中 | T-NEW-02（T-INV-06 ファジング） | ランダムな seed で、各手番に `GetLegalActions` の全手が Clone 上で成功すること。ランダムに作った不正手がすべて拒否されること。さらに **人間専用の経路**（登場時の任意対象を `Target.None` でスキップ、EnemyUnitOrPlayer で自分のプレイヤーを指定）も含めて BoardMirror の差分が空であること | Sim は AI が選ぶ手しか通らないので、人間だけが通る経路の表示ずれを検出できない |
| 中 | T-NEW-03（ISM 分岐） | (a) CardMenu / Targeting / AttackSelect からの `EndTurnPressed` が EndTurn を返し、選択が破棄される。(b) CardMenu 中に別の手札をクリックすると切り替わり、同じカードならキャンセルになる。(c) 決着後の `Sync` で GameOver になり、全操作が null・`Concede` も null。(d) CpuTurn 中の `Concede` が Concede アクションを返す。(e) Targeting 中に無効な対象をクリックすると Toast が出て Targeting のまま。(f) チャージ後に `ChargeBlockReason` が「このターンはチャージ済み」になる | 仕様 §14 の遷移のうち、キャンセル経路・決着・降参が未検証 |
| 中 | T-NEW-04（T-END-08） | 吸収ユニットが攻撃し、反撃で自分のライフが 0 以下になるが吸収で 1 以上に戻る（「ダメージ全適用 → 吸収 → 状態チェック」）。同じ盤面で、回復しても 0 以下のままなら敗北 | 仕様 §8 の解決順を固定するテストが無い |
| 中 | T-NEW-05（T-DATA-03/04 クレジット整合） | `docs/art_manifest.tsv` を読み、(a) 全 CardDefinition の ArtKey と card_back・icon_* に行がある、(b) 各行の作者と URL が `Resources/Credits.txt` に含まれる、(c) `Resources/Credits.txt` と `docs/CREDITS.txt` がバイト単位で一致、(d) CC BY 3.0 の URI・「改変」・OFL の著作権表示を含む | クレジットを自動生成するスクリプトがリポジトリに無いので、カードや絵を追加したときに表記漏れが起きやすい（L 系のリスク） |
| 中 | T-NEW-06（T-END-05） | 手札 10 枚でドローフェイズ → HandOverflow イベントが出て手札は 10 のまま、墓地 +1、山札 −1 | ドローのあふれは未テスト（バウンスのあふれだけテスト済み） |
| 軽微 | T-NEW-07 | 全 `FailReason`（None 以外）の `FailText` が空でなく `r.ToString()` と異なる。仕様の 9 件の文言と完全一致する。全 `GameOverReason` の `ReasonText` が空でない | C-15 |
| 軽微 | T-NEW-08 | カード名・効果テキスト・デッキ名・説明・FailText・ReasonText・ログの Message（Sim 中に集めたもの）の全文字が「ASCII または JIS X 0208」に入る（.NET では許可文字のテーブルを埋め込むか `CodePagesEncodingProvider` で iso-2022-jp を使う） | 今は DATA-03 がサロゲートしか見ていない |
| 軽微 | T-NEW-09（T-TRN-01/02, T-ATK-09） | 開始フェイズに自分側だけアンタップされ、召喚酔いが解除される（相手側は不変）。EndTurn でチャージ済みフラグがリセットされる。蓄積ダメージがターンをまたいで残る | |
| 軽微 | T-NEW-10（T-EFF-07, T-KW-07/08） | バウンスしたユニットのダメージ・強化がリセットされ、再び出すと召喚酔いになる。破壊時効果が戦闘・単体スペル・全体ダメージのどれでも発動する。双方の破壊時効果の順序（ターンプレイヤー側から、場に出た順） | END-01 で一部だけ |
| 軽微 | T-NEW-11（T-EFF-13） | EnemyUnitOrPlayer で自分のプレイヤー、EnemyUnit で自分のユニットを指定すると拒否される | |
| 軽微 | T-NEW-12（T-AI-05〜07, 09） | 守護がいる盤面で AI が不正な攻撃を選ばない。有利なトレードを選ぶ。全カードが使えない手札で EndTurn する。同じ seed の CPU 同士の対戦でアクション列が完全一致する | Sim で間接的にしか担保されていない |
| 軽微 | 命名 | `END-01 simultaneous zero life is draw` は実際には「先に解決した側の勝ち」を検証している → 名前を直す。`END-03` は異常な状態（ライフ 0 を直接設定）から作っている。現在のカードでは自然な同時決着は起こりえない（破壊時効果が 1 つずつ解決されるため。Sim でも draws=0）ので、その旨をコメントに書く | 読み手の誤解を防ぐ |

---

## (4) ライセンス

### CC BY 3.0（game-icons.net）— 要件を満たしている
`docs/CREDITS.txt`、`Resources/Credits.txt`（両者は一致）、`docs/CREDITS.md`、`docs/licenses/CC-BY-3.0.txt` を確認しました。
- 作者名: 全体行「Icons made by Delapouite, Lorc.」と、アイコンごとの作者が載っています → OK
- 作品タイトル（アイコン名）と出典 URL がアイコンごとにある → OK（4(b) の title と URI）
- ライセンス名と URI（`https://creativecommons.org/licenses/by/3.0/`）。legalcode の URI は licenses 側にある → OK（4(a) は URI の記載で可）
- 改変の明記（SVG→PNG、背景削除、着色、リサイズ）→ OK
- 推奨・承認していない旨の注記 → OK
- art_manifest.tsv の 47 行と CardArt の PNG 47 枚は完全に一致し、card_back と属性アイコン 5 種もクレジットに入っています → OK

### OFL 1.1（M PLUS 1p）— 要件を満たしている
- 著作権表示「Copyright 2016 The M+ Project Authors.」、ライセンス名、`licenses/OFL.txt`（全文 94 行。PREAMBLE から DISCLAIMER まで）→ OK
- Reserved Font Name は無く、フォント名も変えていないので問題なし。

### 指摘
- **C-23 [中] ビルド時にクレジットとライセンスのコピーが失敗しても、黙って成功扱いになる**
  `Editor/BuildTools.cs:93-100` は `File.Exists` が偽ならコピーを飛ばし、例外も Warning で済ませます。OFL.txt が欠けた配布物ができても、ビルドの終了コードは 0 になります。
  修正: 3 ファイル（CREDITS.txt、licenses/OFL.txt、licenses/CC-BY-3.0.txt）のどれかが無い、またはコピーに失敗したら `Debug.LogError` を出し、`code = 1` で返す。
- **C-24 [軽微] `CREDITS.txt:60, 62` で robot-golem が 2 回並んでいる**（old_golem と steel_colossus で同じアイコンを使っているため）。誤りではありませんが、重複を除くか、「（2 枚のカードで使用）」と書くほうがきれいです。
- **C-25 [軽微] クレジットの自動生成スクリプトがリポジトリに無い**（仕様 §18「art_manifest からクレジットを自動生成」）。生成スクリプト（`tools/gen_credits.py` など）を置くか、T-NEW-05 で整合を担保してください。
- **C-26 [軽微] `CREDITS.txt:75` で他社のゲーム名を挙げている**: 参考として挙げること自体は問題ありませんが、「各ゲーム名は各権利者の商標です。本作は公式とは無関係です。」を 1 行添えると安全です。
- **C-27 [軽微] `licenses/CC-BY-3.0.txt` は全文ではなく通知文**: 4(a) は URI で足りるので適合しています。ただ、ファイル名から全文と誤解されないよう、`CC-BY-3.0-NOTICE.txt` に改名するか、先頭に「全文は上記 URI」と明記してください。
- `docs/CREDITS.md` は txt と同じ内容のプレーンテキストです（Markdown として崩れはしません）。問題ありません。

---

## 対応の優先順（提案）
1. C-01 / C-02（降参と決着の処理。数行の修正）
2. C-03（任意対象のバナーとボタンの重なり）
3. C-04（例外が出ても進行が止まらないようにする）
4. C-23（ライセンスファイルが欠けたらビルドを失敗にする）
5. テストの T-NEW-01〜06
6. 軽微な文言の修正（C-16〜C-22）
