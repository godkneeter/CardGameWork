# チェックリスト: 画面の追加

- **いつ使うか**: 新しい画面（全画面）やダイアログを足すとき。実例は `View/BattleSetupScreen.cs`（v0.8）・`DeckEditScreen.cs`／`DeckListScreen.cs`（v0.6）。
- **完了条件**: 手順 1〜6 がすべて OK。check_all の段 2（Unity 6 の参照でコンパイル）と T3（ビルド版の自動テスト）が合格し、新しいスクショを目で見た。

## 1. 設計（変更案に書く）
- [ ] どこから入り、どこへ戻るか（入口・「戻る」・ESC・結果画面からの戻り先）を図か表にする。戻り先が増えるなら `ReturnTo` に値を足す（`Screens.cs`）。
- [ ] 1920×1080 基準の座標で配置を決め、要素の右端・下端を計算して重ならないことを確かめる（レビュー C が数字で検算する）。
- [ ] 文字の大きさ: 本文 22pt 以上、補助 18pt 以上。`resizeTextMinSize` もこの値を下回らない。既存の DeckEditScreen には 16・17 の例外が残っている（真似しない）。
- [ ] 縦横比: AutoTest は 1600×900（16:9）だけで確かめている。ウィンドウはサイズを変えられるので、端に寄せる要素はアンカーで置き、16:10 などは未確認と明記する。
- [ ] **属性を色だけで示さない**（SPEC §14）。属性はアイコン＋名前（`UIFactory.ColorChip`）で出す。
- [ ] 新しい文言に絵文字や特殊記号を使わない（フォントに無いと □ になる）。

## 2. 実装（View）
- [ ] 画面は `UIFactory` でコードから作る（uGUI・Legacy Text）。`static Create(RectTransform stage)` を持つ MonoBehaviour にする（BattleSetupScreen.Create を参照）。
- [ ] 遷移は `ScreenRouter`（`Screens.cs`）に `ShowXxx()` を足して行う。前の画面の破棄・`Return` の設定もここで。
- [ ] ESC とダイアログ: `ModalStack.Attach(root, onBack)` を使う（ダイアログが開いていれば閉じ、無ければ onBack）。入力欄にフォーカスがあるときは ESC を効かせない。IME の変換を ESC で取り消した直後の 1 フレームは無視する（DEVELOPMENT §7）。既存の「遊び方」「クレジット」のパネルは ModalStack に入っておらず ESC で閉じない（反例。直すのは別の版の課題）。
- [ ] 保存していない変更がある画面は、戻る・終了のときに確認する（DeckEditScreen の `IsDirty` と `Application.wantsToQuit` を参照）。
- [ ] Core の状態はエンジン経由で読む（View で値を作り直さない）。属性の並びは `Rules.ColorOrder`、色は `Palette.Of`。
- [ ] ファイルに保存するなら `DeckStore.Dir`（OverrideRoot に従う）に置き、一時ファイル → 置換で書く。PlayerPrefs は使わない（v0.8b の SettingsStore を参照）。

## 3. AutoTest（`View/Bootstrap.cs`）
- [ ] 入口から画面を開き、主要な操作を 1 回ずつ行う（ボタンを押す・選ぶ・戻る・ESC）。
- [ ] スクショを撮る（`Shot("NN_name")`。番号は既存の続き。`grep -n 'Shot("' View/Bootstrap.cs` で番号が重なっていないか確かめる）。PlayerAutoTest の「スクショの枚数」が自動で増えることを確かめる。
- [ ] 値を `Expect` で確かめる: 要素の下端・右端が領域の内側、無効なボタンが押せない、戻り先が正しい、ユーザーのファイルが変わらない。**必ず合格する形の Expect にしない**（計算値どうしを比べない。実際の RectTransform を測る）。
- [ ] 例外のログを出さない（`Debug.LogException` は使わず、`[EnergyCharge]` で始まる 1 行の警告にする。PlayerAutoTest の合格条件 7）。

## 4. 確認
- [ ] `bash tools/dev/check_all.sh` が全段 OK。
- [ ] PC に転送して照合（DEVELOPMENT §5）→ エディタで再コンパイル → `Build + Player AutoTest` が合格。
- [ ] 新しいスクショを目で見る（豆腐・文字の欠け・重なり）。グレースケールでも属性が見分けられるか。

## 5. 資料
- [ ] SPEC §14 の画面一覧と、その版の節に画面の説明を足す。
- [ ] 遊び方（`Screens.cs` の HowTo）に操作の説明が要るなら足す。プレイヤーの操作が変わるなら `docs/README_PLAYER.txt` の操作の欄も直す。
- [ ] CHANGELOG・HANDOFF を更新する。

## 6. レビュー
- [ ] 実装後に B（Unity・C#）と C（QA・UX）のコードレビューを受け、[必須] をすべて直す。
