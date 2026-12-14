# v0.8 修正の再レビュー B（エンジン・Core・dotnet と BattleScreen のテスト用 API）

対象: docs/reviews/v08_fix_D.md・v08_fix_G.md の変更。Core/DeckDefinitions.cs・CardDatabase.cs（DarkOnlyEffects）・GameEngine.cs（手札破壊のログ）、
dotnet/Tests/Criteria94.cs・Program.cs・V08Tests.cs、tools/dev/check_all.sh、View/BattleScreen.cs（追加 API）。ソースは変更していない。
実測（/tmp でビルドし、`--root` を指定して実行）: 単体テスト 121 件 PASS・0 件 FAIL、BASELINE V06 PASS（9200 行）、
CRITERIA94 PASS（FAIL 0 件・注意 0 件）、BASELINE V08 PASS（34,600 行）、終了コード 0。

## 結論: [必須] なし（承認）

## 確認したこと
- **プリセットの変更**（DeckDefinitions）: 新しい無属性 3 種が、不動の岩盤・冥府の城塞・大森林の目覚めに入った。
  V8-51 に「トークン以外の全カードが、どれかのプリセットに入っている」の検査が加わった。
  既存の 52 枚と LegacyDecks は変わっていない（REG-01 PASS、v06 回帰は全行一致）。前回の [必須] は解消した。
- **Criteria94.cs**:
  - (a) カードの使用数、(b) 総合勝率 35〜65%（BalanceSim.BandLo/BandHi を参照）、(c) 全体の先攻勝率 45〜55%、(d) SimResult.Passed を判定している。§9.4 どおり。
  - 相性の計算 `ab.AWins + (ba.Games - ba.AWins - ba.Draws)` は、先後を合わせた勝ち数として正しい（引き分けは勝ちに数えない）。
  - `--decks` で一部だけ回したときは (a) を判定しないので、誤って FAIL にならない。
  - Program.cs:119 と :199 で判定し、FAIL なら終了コード 1 になる。check_all.sh:70-74 の段 4b は、最後の行 `CRITERIA94 PASS` を見て判定する。どれも妥当。
- **手札破壊のログ**（GameEngine.cs の Discard）: 1 枚目から捨てられなかったときだけ「不発」と出し、途中で手札が尽きたときは「これ以上捨てる手札がない（n枚捨てた）」と出す。
  イベントの種類（EffectFizzled）・回数・乱数の進み方は変わらないので、baseline・BoardMirror・AutoTest の CountFizzled への影響は無い。
- **DarkOnlyEffects**（CardDatabase.cs:52-65, 260）: 読み取り専用の一覧で、理由と v0.9 で見直すことがコメントに書いてある。前回の [推奨]・[任意] どおり。
- **BattleScreen のテスト用 API**: どれも既定の状態では何もしないので、ゲーム本体の挙動は変わらない。
  - `TestPaused` は既定 false で、ループの先頭（:279）の待ちに入らない。
  - `MeasureEnergyRow`・`OverlayHas`・`VisibleToast`・`AnyBattleUnitId` は読むだけ。
  - `TestRenderEnergy`・`TestRestoreEnergy` は表示だけを書き換え、energySig を消すので、次の同期で本来の内容に戻る。engine・mirror には触れない。
  - SyncEnergy の手番の判定は `mirror.Active` になった。表示だけに使い、イベントの順に追従する。
  - `EnergyNameMinChipW = 116`: 今の式ではチップの幅が 122 か 110 以下にしかならないので、名前を出すかどうかは意図どおりに切り替わる。
- **G の「堅牢と吸命が対戦で出た」の Expect**: D がプリセットを変えた後でも成り立つかを、Core と AI だけで同じ 2 戦を再現して確かめた。
  game0（mono_earth 対 mono_dark、seed 4242）は 堅牢 4・吸命のプレイ 2・手札破壊 1、game1（earth_dark 対 fire_nature、4243）は 堅牢 2・吸命 2。
  どちらも 0 より大きいので、Expect は成り立つ見込み（PC の AutoTest で最終確認する）。

## [推奨]・[任意]
- [推奨] check_all の段 4b は 1 組 100 戦の速い確認。§9.4 の正式な判定（1 組 400 戦）は `--balance`（logs/balance_v08/r2_final、PASS）なので、
  リリースの判定は r2_final を正とすることを HANDOFF に書く。合否帯を 35〜65% にしたことも、SPEC §16 と CHANGELOG に書く。
- [任意] `TestAnimateOnly`（:882）は、MainLoop が動いている間に呼ぶと演出が混ざる。先頭に `if (!PausedAtCheckpoint) Debug.LogWarning(...)` を入れ、
  止めたときにだけ呼ぶものであることを明示する（今の AutoTest は止めてから呼んでいるので実害はない）。
- [任意] Validate の文「Drain only in Dark (DarkOnlyEffects)」には英字の enum 名が出る。開発者向けのメッセージなので、このままでよい。
