# v0.8 コードレビュー B・C への対応（G: View／AutoTest）

対象のレビュー: docs/reviews/v08_code_B.md、v08_code_C.md。編集したのは View/・tools/dev/make_card_art.py だけ（Core・AI・Sim・dotnet・Editor/ は触っていない）。
コンパイル確認: `tools/dev/check_all.sh` の段 1〜2 だけを回し、両方 OK（1. netstandard2.1、2. Unity 6 の Core・AI・Sim・View×2・Editor。エラー 0・警告 0）。
段 3 以降は D が Core を並行で触っているので回していない。Unity 上での AutoTest はまだ実行していないので、PC で確認すること（最後の節）。

## 変更したファイル
| ファイル | 内容 |
|---|---|
| EnergyChargeDuel/Assets/Scripts/View/BattleScreen.cs | エネルギー欄の実測 `MeasureEnergyRow`・7 色の行を描く `TestRenderEnergy`／`TestRestoreEnergy`・`TestPaused`／`PausedAtCheckpoint`・演出だけを流す `TestAnimateOnly`・`OverlayHas`・`VisibleToast`・`AnyBattleUnitId`。名前を出す境目は `EnergyNameMinChipW = 116`。`SyncEnergy` は引数を `bool active` に変更 |
| EnergyChargeDuel/Assets/Scripts/View/Bootstrap.cs | AutoTest: T-a〜T-f と E-b の確認。FixtureV120 を dotnet 側と同じ内容に差し替え |
| EnergyChargeDuel/Assets/Scripts/View/DeckEditScreen.cs | キーワード欄の吸収の文、検索欄 22pt、検索の別名 `SearchAliases`、AutoTest 用の `SetSearchText` |
| EnergyChargeDuel/Assets/Scripts/View/BattleSetupScreen.cs | CPU タイル名の `resizeTextMinSize` 20→22 |
| tools/dev/make_card_art.py | `--sheet [OUT]` を新設（属性色で着色し、色ごとに並べた一覧） |
| logs/art_v08_contact_all.png | `--sheet` で作った一覧（新規。1600×2880） |

## 各項目の対応
### [必須]
- **T-a エネルギー欄の判定**: 新しいコルーチン `SevenColorBattleTests`（SetupTests の後、CPU 同士の対戦の前）で行う。
  1. 七色テストのデッキ（`DeckStore.Find(sevenId)`。見つからなければ `SevenColorCards()`）が 7 色すべてを含むことを Expect。
  2. 七色テストどうしで自動対戦を始める（seed 9090）。TurnNumber ≥ 6 かつ盤面にユニットがいるところまで進め、`TestPaused` で次の行動の前に止める。
  3. 実際の対戦のままの 2 行を `MeasureEnergyRow` で測る。これは `Canvas.ForceUpdateCanvases`＋`LayoutRebuilder.ForceRebuildLayoutImmediate(row)` で配置を確定させた後、
     有効な子要素の `GetWorldCorners` を行のローカル座標に直して、実際の幅の合計（＋spacing）と左右の端を出す。左端 ≥ 0・右端 ≤ 行の幅（1200）・合計 ≤ 1200 を Expect。
  4. **7 色の場合を必ず通す**: 7 色×12 枚（そのうち 10 枚はアンタップで「10/12」の 2 桁）の `MirrorPlayer` を作り、本物の自分のエネルギー行に、自分の手番（チャージのチップあり＝いちばん狭い）と相手の手番の 2 通りで描いて同じように測る。
     チップが 7 個あること、盤面に収まることを Expect。あわせて、名前つきのチップでは右寄せの文字の左端がアイコンの右端（38）にかからないことも Expect（2px まで許す。アイコンの絵には余白があるため）。
     手番の場合のスクショは 21_energy_seven.png。測った後は `TestRestoreEnergy` で元の表示に戻す。
  - CPU 同士の対戦（game0・game1）の判定も、計算上の `LastEnergyRowWidth` ではなく、2.5 秒おきに 2 行とも実測する形に変えた（計算上の値は report に記録だけ残す）。
- **T-b Palette**: 組ごとに数え、`Expect(paletteFails == 0 && pairs == 21, …)` にした。近すぎる組は report に 1 行ずつ出す（FAIL は 1 行だけ）。

### [推奨]
- **T-c 新しい仕組みの表示**: 同じ seed で AutoTest の 2 戦を Core・AI だけで再現した（/tmp でビルドしたプログラム。View の MainLoop と同じ手順）。
  結果は game0（mono_earth 対 mono_dark、4242）で sturdy=3・drain=2・discard=0、game1（earth_dark 対 fire_nature、4243）で drain=1・discard=0。手札破壊は 2 戦では出ない。
  - そこで (a) `-games` ≥ 2 のとき「堅牢と吸命が対戦で出た」（totalReduced > 0 && totalDrain > 0）を Expect にした。
  - (b) `SevenColorBattleTests` の止めた画面に、CardDiscarded・DamageReduced（盤面にいるユニットの ID）・EffectFizzled を `TestAnimateOnly` で 1 回ずつ流す（盤面の写しは変えないので、ずれの警告は出ない）。
    それぞれ回数が 1 増えたことと、実際に表示されたもの（オーバーレイの「Discarded」に「捨てられた」の文字、「Popup」に「堅牢」の文字、トーストに流した文）を Expect。捨てたカードのスクショは 22_injected_discard.png。
  - 注意: D が Core・プリセット・CPU を変えると (a) の回数も変わりうる。(a) が落ちたら、まず同じ 2 戦を dotnet で回して回数を確かめること（Bootstrap のコメントにも書いた）。
- **T-d fixtures**: dotnet/fixtures/decks_v120.txt を正本とし、Bootstrap の FixtureV120 をそれと同じ内容（4 デッキ、1066 文字）に差し替えた。中身が同じことは Python で C# の文字列を評価して確かめた。
  AutoTest でも `UserDeckCodec.Encode(Decode(FixtureV120)) == FixtureV120`（dotnet V8-53 と同じ確認）を Expect にした。
  出どころは**手書き**と判断し、Bootstrap のコメントに書いた（ID が 0123…・fedc… のように手で決めた値で、保存時刻も 1764560000000 からの切りのよい値。実際の v1.2.0 のビルドで保存したものではない）。
  ID は FixtureId1〜4 になった。準備画面のテストで使う「無効なデッキ」は FixtureId3（作りかけ、9 枚）。期待値も「deck 1・2 は 40 枚で有効、3 は 9 枚で「9 / 40 枚」、4 は 0 枚」に合わせた。
  （dotnet 側は読んだだけで、編集していない）
- **T-e**: 準備画面を開く前に `DeckStore.Dir` の一覧（名前・大きさ・更新時刻、サブフォルダ名）を取り、前回の選択が戻ることを確かめた後と、準備画面から対戦して戻った後に、同じであることを Expect にした。違うときは前と後の一覧を report に出す。
- **T-f**: `ClearTestDeckDir` を足した。`DeckStore.Dir` が `OverrideRoot` と同じか、その下にある（区切りの位置まで見る `IsUnder`）ときだけ消す。そうでなければ消さずに FAIL を記録する。DeckUiTests と FixtureTests の 2 か所をこれに置き換えた。
- **B 推奨**（DeckEditScreen.cs:281）: 「吸収：与えたダメージぶん回復」を「吸収：攻撃力ぶん回復」にした。
- **S-a**: CPU タイル名の `resizeTextMinSize` を 22 にした（BattleSetupScreen.cs:385）。
- **E-a**: 検索欄を 22pt にした（入力文字と案内文の両方。案内文は約 352px で、幅 420 に収まる）。
- **E-b**: `DeckEditScreen.SearchAliases` を足した。効果に Drain があれば「吸命」、Discard があれば「手札破壊」を、検索の対象にだけ加える（カードの文は変えていない）。堅牢はもとから KeywordNames で一致する。
  AutoTest（V08EditTests）で「吸命」「手札破壊」「堅牢」を検索し、出たカードがすべてその仕組みを持ち、枚数が CardDatabase から数えた数と同じことを Expect にした。
- **E-c**: 名前を出す境目を `EnergyNameMinChipW = 116` にした。今の式では、チップの幅は 122（上限）か 110 以下のどちらかになる（7 色で自分の手番のときが 110）。そのため実際には「7 色で自分の手番のときは名前を出さない」という変化になる。
  122 で「闇 10/12」のような 2 桁を出すと、計算では文字の左端がアイコンの右端とほぼ同じ位置になる。上の T-a の文字の重なりの Expect（2px まで許す）が落ちたら、境目を 124 以上（＝上限を超えるので、2 桁のときは名前を出さない）にする必要がある。
- **A-b**: `make_card_art.py --sheet [OUT]` を足した（既定の出力先は logs/art_v08_contact_all.png）。Assets/Resources/CardArt の全 115 枚を、ゲームと同じ色（絵は Palette.Light、背景は Of と黒を 45% 混ぜた色）で着色する。
  並びは ColorOrder の色ごとで、各色の先頭に icon_<色>、続いてカードをコスト順に並べ、最後に属性の無い card_back を置く。属性は CardDatabase.cs から読み、v0.8 のカード（v08_cards.tsv）には「新」を付ける。
  作った結果は 炎 17・水 17・森 17・土 17・光 17・闇 17・無属性 12・属性なし 1＝115 枚（各色はアイコン 1＋カード 16、無属性はアイコン 1＋カード 11（兵士を含む））。SVG の取得も rsvg-convert も使わない（Pillow だけ）。

## PC で確かめること
- Unity 6000.3 で Validate のエラーが 0、Build＋Player AutoTest が合格すること。report で次の行が ok になっていること:
  `Palette.Of is distinct …`、`fixture: save after load is identical …`、`search "吸命"/"手札破壊"/"堅牢" …`、`selection is not written to a file (DeckStore.Dir listing …)`、
  `[seven-color battle]` の各行（energy row … fits、two-digit text does not overlap、CardDiscarded/DamageReduced/EffectFizzled）、`games show 堅牢 and 吸命`。
- スクショ 21_energy_seven.png（7 色のエネルギー欄）と 22_injected_discard.png を目で見ること。
- logs/art_v08_contact_all.png を確認すること（A-a のどくろ・死神の重なりは、この画像の闇の段で確かめられる）。
