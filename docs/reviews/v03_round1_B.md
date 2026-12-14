# v0.3 レビュー Round1 — レビュアー B（Unity/C# アーキテクチャ）

対象: PROPOSAL_v0.3.md ／ Core・AI・View の実装。結論: 方向性は妥当。ただし **BoardMirror へのイベント追加** と **CPU 評価の修正** を入れないと、表示がずれ、CPU も新カードを使わない。

## 必須修正

**M-1 ChargesUsed / ChargeAllowance の置き換え箇所（全部で 7 か所）**
- `GameState.cs` PlayerState: `ChargedThisTurn` を消して `int ChargesUsed; int ChargeAllowance = 1;` を足す。int なので MemberwiseClone の Clone はそのままでよい。読み取り専用の `bool CanChargeMore { get { return ChargesUsed < ChargeAllowance; } }` も足す（式形式メンバーは使わず、既存のスタイルに合わせる）。
- `GameEngine.CheckCharge`: `if (!p.CanChargeMore) return AlreadyCharged;`。`DoCharge`: `p.ChargesUsed++`。`BeginTurn`: `ChargesUsed = 0; ChargeAllowance = 1;`（TurnStarted を出す前に）。
- `CpuPlayer.DecideCharge` L176、`BattleScreen.HintText` L748、テストの `Program.cs` L426（状態を直接いじっている所）と L539（Fingerprint）。Fingerprint の文字列が変わるので、決定性テストで固定値と比べている箇所があれば作り直すこと。
- `Rules.FailText(AlreadyCharged)` を「このターンのチャージ回数を使い切りました」に変える。HowToPanel の 2 ページ目と HintText にある「1ターン1回」も、「通常 1 ターン 1 回（カード効果で増える）」に直す。

**M-2 新しい EventType を 2 つ（EventType の末尾に追加する。並び替えはしない）**
- `ChargeAllowanceChanged`（Player, Value=Allowance, Value2=ChargesUsed）: ExtraCharge が解決したときに出す。これが無いと、ミラーは許容回数が増えたことを知る手段がない。
- `EnergyUntapped`（Player, CardId）: アンタップした 1 枚ごとに出す。既存の `Untapped` イベントは**使わない**。あれは、そのプレイヤーのエネルギーとユニットを全部アンタップして、召喚酔いまで解除してしまう。
- `EffectKind` にも `ExtraCharge` と `UntapEnergy` を末尾に追加する。`CardText.Effect` に文言の case を足す（無いと default の `Kind.ToString()` がそのまま英語で表示される）。

**M-3 BoardMirror**
- MirrorPlayer に `ChargesUsed` と `ChargeAllowance = 1` を足す。`TurnStarted` のとき、そのプレイヤーの分を 0 と 1 に戻す。`Charged` で `ChargesUsed++`。`ChargeAllowanceChanged` のときは、イベントの値をそのまま代入する（加算はしない。値で上書きするほうがずれに強い）。
- `EnergyUntapped`: `foreach (var c in p.Energy) if (c.Id == e.CardId) c.Tapped = false;`
- `Diff` で、手番プレイヤーの ChargesUsed と ChargeAllowance を比べる。`FromState` にもコピーを足す。
- UI のチップ「チャージ残り N」は**ミラーから**描く（engine.State から描くと、演出の途中で先の値が見えてしまう）。置き場所は `SyncEnergy` の Total パネルの横。`energySig` に `ChargeAllowance-ChargesUsed` を含めないと、作り直されず表示が古いまま残る。表示するのは手番プレイヤー側だけにし、残りが 0 なら隠す。
- `BattleScreen.Animate`: `ChargeAllowanceChanged` は「+チャージ」ポップアップ、`EnergyUntapped` は自分のエネルギー行のポップアップにする（使う SFX は Charge）。default の case でも SyncBoard は呼ばれるので壊れはしないが、何も見えないとプレイヤーが気づかない。

**M-4 UntapEnergy の選び方は、提案の「カードの属性に合うもの」では曖昧**
例: furnace（炎）は解決時に、いま支払った炎エネルギーを戻すことになる。仕様は次のどちらかに決めること。
(a) 支払い後の手札で需要が多い属性（`EnergyPayment.Choose` の demand と同じ考え方）→ InstanceId の小さい順。
(b) カードの属性 → 無属性以外 → 無属性 → Id 順。
決定性さえあればどちらでもよい。B としては、CPU と人間の両方に効く (a) を推す。

**M-5 デッキ枚数モードの受け渡し**
- Core: `public enum DeckMode { Standard30, Long40 }` を作り、`Rules.DeckSizeOf(DeckMode)` を足す（定数 `DeckSize` は 30 のまま残す）。
- `DeckDefinition`: `Cards` は 30 枚版のまま残す（既存のテスト、Title、Bootstrap がそのまま動く）。`List<string> Extra40` を足し、`CardsFor(mode)` で 30 枚版＋Extra40 を返す。`Make` の後に `AddLong(id, pairs...)` を呼んで足す。これで 40 枚版が 30 枚版を必ず含む。
- `Validate()`: 両方のモードについて、枚数・同名 3 枚まで・属性を検査する。**30 枚版ですでに 3 枚入れているカードを Extra40 に足すと違反になる**ので、データを作るときに注意する。
- `GameEngine.StartGame`: 枚数の検査はしない（リストをそのまま使う）。`GameState` に `int StartingDeckSize` を足し、`deck0.Count` を入れる（情報用）。GameStarted のメッセージにモードを含める。
- `BattleScreen`: フィールド `DeckMode deckMode` と、`Create(..., DeckMode mode)` の引数を足す。L241 は `p.CardsFor(mode).Count` にする（いま `p.Cards.Count` を見ているので、そのままだと 40 枚モードで山札の表示が 10 枚ずれる）。`StartGame` にも `CardsFor` を渡す。
- `Restart()` は `ScreenRouter.StartBattle(playerDeckId, cpuDeckId, deckMode)` にして、モードを引き継ぐ。
- `ScreenRouter`: `public static DeckMode Mode` を持たせる（タイトルに戻っても保持される）。`StartBattle(playerDeck, cpuDeck = null, DeckMode? mode = null)`、`StartAuto(..., DeckMode mode = Standard30)`。
- `TitleScreen`: L285 の案内文を縮め、その右に 2 択の切り替え（30 枚／40 枚）を置く。デッキカードの下端 y=765 とボタン列 y=830 の間には入らない。切り替えたら `ShowTitle()` で作り直す。「切り札」の欄も `CardsFor(Mode)` から作る。
- `ResultPanel.Show`: `s.StartingDeckSize` から「山札 40 枚（ロング）」の行を足す。MainLoop の最初の AddLog にもモードを入れる。
- テスト `Program.cs` L466 の `new BoardMirror(30, 30)` は 30 固定。デッキの Count を使うようにする。

**M-6 CPU が新カードを使わない（現状のまま実装すると、ほぼ確実にこうなる）**
- `Evaluate` が見ているのは `Energy.Count` だけで、アンタップ状態のエネルギーもチャージ残りも評価していない。そのため:
  - furnace: 手札が 1 枚減るので −1.3 となり、絶対に使わない。
  - tidal_cycle と mana_crystal: 1 枚出して 1 枚引くので差は 0。PlayBias +0.1 が閾値 0.25 に届かず、使わない。
- 対策（推奨順）:
  ① 先読みを 1 段だけ足す。Play の効果に ExtraCharge か UntapEnergy を含むときだけ、複製の上でもう 1 手（Play／Charge／Attack）の最善を探し、その評価を gain とする。合法手は 20 前後なのでコストは小さい。
  ② 簡易版として PlayBias で補う。UntapEnergy は、使った後に新しく CheckPlay が通るカードがあれば +0.5×X。ExtraCharge は、手札が 2 枚以上でエネルギーが 9 未満なら +1.2。
- Evaluate に「アンタップのエネルギー×係数」を足すのは**やめること**。そうすると、カードを使ってエネルギーを払うたびに評価が下がり、全部の Play が抑えられる。
- `DecideCharge`: L176 を `!p.CanChargeMore` にする。追加チャージが残っているときは、`energy >= maxCost && energy >= 6` で打ち切らず、「手札が 3 枚以上」なら 2 回目のチャージを許す。Decide は毎回 DecideCharge から始まるので、tidal_cycle を使った後に自然にもう 1 回チャージする流れは、すでにできている。
- energy_golem は UnitValue だけでも十分出すので、対応は不要。

## 推奨
- R-1 ExtraCharge は OnPlay か OnEnter のときだけにし、OnDestroy では使えないよう Validate で弾く。相手のターンに破壊されると、次の BeginTurn で消えて意味がなくなるため。
- R-2 ExtraCharge が解決したとき、その対象を「効果の持ち主（owner）」の PlayerState に限定し、さらに `owner == State.Active` であることを assert する。
- R-3 チャージ許容回数に上限を設けるか（例: 1 ターン 3 回まで）、少なくともシミュレーションで最大値を記録する。mana_crystal を連打すると、ActionLimit 30 まで延びる可能性がある。
- R-4 Bootstrap の自動対戦（スクリーンショット用）に、40 枚モードを 1 戦加える。
- R-5 40 枚モードでは山札の表示が 2 桁になる。`myLeaderText` の幅（230）で収まるかを確認する。

## 不要（提案のままでよい／やらなくてよい）
- TurnLimit=100 の変更。40 枚でも上限には届かない。
- InteractionStateMachine の変更。`ChargeBlockReason` は CheckCharge に任せているので、手を入れなくても追従する。
- GameOver の後にイベントが出る心配。新しい 2 つの効果は勝敗を動かさず、`ResolveEffect` と `ProcessTriggers` の IsOver ガードの内側で動く。新しい効果の中で `StateCheck` を呼ばないことだけ守ればよい。
- C# 9 と netstandard2.1 で問題になるもの: `record` と `init`（IsExternalInit が無い）は使わないこと。enum、nullable の値型引数、既定引数はそのまま使える。asmdef の参照（AI→Core、View→AI/Core）にも変更は要らない。
