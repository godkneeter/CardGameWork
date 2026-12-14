# チェックリスト: 新しい効果・キーワードの追加（W8）

- **いつ使うか**: 今ある EffectKind / Keyword / Trigger / TargetRule の組み合わせでは書けないカードを作るとき。
- **完了条件**: 下の 1〜7 がすべて済み、`bash tools/dev/check_all.sh` がすべて OK、`EnergyCharge/Validate Project` でエラー 0、エディタの AutoTest が `errors=0`。
- 順番は Enums → GameEngine → Rules.Describe → CpuPlayer → イベントと演出 → テスト。カード自体の追加は、この後に `add_card.md` で行う。
- 前提: 効果の定義（解決の順、対象、上限、不発の条件）を変更案に書き、3 者レビューと相互レビューを済ませている。

## 1. Enums（`Assets/Scripts/Core/Enums.cs`）
- [ ] `EffectKind` または `Keyword`（ビットフラグ。値は 2 の累乗）に足した。保存形式（UserDeck）に影響しないことを確かめた。
  - 完了条件: 既存の値を並べ替えていない（末尾に足す）。
  - 確認: `bash tools/dev/check_all.sh`（コンパイルの段）
- [ ] 制約があれば `CardDatabase.Validate()` に検査を足した（例: ExtraCharge は OnDestroy で使わない）。

## 2. GameEngine（`Assets/Scripts/Core/GameEngine.cs`）
- [ ] 効果の解決（`case EffectKind.…`）を書いた。キーワードなら戦闘・攻撃可否・対象選択の該当箇所。
  - 完了条件: 状態チェック（破壊 → ライフ判定 → 破壊時効果）を崩さない。不発の条件（対象なし・上限）が仕様どおり。決定的（GameRng 以外の乱数を使わない）。
- [ ] 使用可否（`CheckPlay` / `GetValidTargets`）と `FailReason` を必要なら足した。`Rules.FailText` に文言を足した。
- [ ] 定数は `Rules` に置いた（例: `Rules.MaxChargesPerTurn`）。
- [ ] 新しい状態を `GameState.Clone` と、テストの `Fingerprint` / `CheckInvariants` に入れた。

## 3. Rules.Describe（`Assets/Scripts/Core/Rules.cs` の `CardText`）
- [ ] `CardText.Effect` に case を足した（無いと `default` で英字の enum 名が出る）。キーワードは `Rules.KeywordNames`。
  - 確認: `EnergyCharge/Validate Project`（英字の enum 名の検出）、dotnet の DATA-03
- [ ] 遊び方の画面（`View/Screens.cs` の `HowToPanel`）に説明が要るか判断し、要るなら足した。

## 4. CpuPlayer（`Assets/Scripts/AI/CpuPlayer.cs`）
- [ ] 評価（PlayBias など）と対象方針を足した。相手の手札・山札を見ていない。AI 用の乱数を先読みで消費しない。
  - 完了条件: シミュレーションの `usage played/charged` で、その効果のカードが使われている。
  - 確認: dotnet のシミュレーション、または `EnergyCharge/Tools/Balance Simulation`

## 5. イベントと演出
- [ ] 状態が変わるなら `GameEvent.cs` の `EventType` に足し、事後の値（絶対値）を持たせた。
- [ ] `Core/BoardMirror.cs` の `Apply` に case を足した（表示とエンジンの状態がずれないように）。
- [ ] `View/BattleScreen.cs` のイベント再生にログの文言・演出・SE（`SfxPlayer`）を足した。ログは「CPU: …」の形で行動がわかる。
  - 確認: エディタの `EnergyCharge/Run AutoTest (Play Mode)` → `logs/autotest_editor/autotest_report.txt` に `errors=0`、スクショで表示を目視。

## 6. テスト（`dotnet/Tests/Program.cs`）
- [ ] 単体テストを足した: 通常の解決、不発（対象なし・上限）、状態チェックとの組み合わせ、拒否された行動で状態が変わらない、イベント列、ミラーと State の一致。
  - 確認: `cd dotnet && bash build_tests.sh && dotnet out/Tests.dll` → `failed 0`、`SIM PASS`、`DECK SIM PASS`
- [ ] baseline と結果が変わる場合は、理由を変更案に書いて baseline を作り直した。
  - 確認: `bash tools/dev/check_all.sh`（baseline 照合の段）

## 7. 資料
- [ ] `docs/SPEC.md` の §9（キーワード）・§10（効果と対象）を直した。
- [ ] `docs/CHANGELOG.md` に書いた（テスト件数はここと HANDOFF の最新の行だけ）。
- [ ] 効果文（`CardText.Describe`）が変わるので `docs/cards.csv` を作り直した: `dotnet dotnet/out/Tests.dll --root . --catalog docs/cards.csv`（v0.7b）。
- [ ] 続けて `add_card.md` でカードを足す。
