# v0.8 修正の再レビュー C（v08_fix_D.md・v08_fix_G.md・SPEC・クレジット）

確認したもの: View/BattleScreen.cs（MeasureEnergyRow・TestRenderEnergy・TestAnimateOnly）、View/Bootstrap.cs（SevenColorBattleTests・ColorChecks・ClearTestDeckDir・「games show」の判定）、
SPEC.md §9〜12・§14・§16・§24、CREDITS（gen_credits.py --check）、Validation.cs の AuthorName、logs/balance_v08/r2_final、logs/art_v08_contact_all.png（概観のみ）。CHANGELOG は対象外。

## 1. 必須 5 件の状況
| 項目 | 状況 | 根拠 |
|---|---|---|
| M-1 SPEC | **ほぼ解消（1 点残る）** | §24 を新設し、§14 に「属性を色だけで示さない」、§9〜12 に堅牢・吸命・手札破壊・107 種・14 デッキが入った。上限（堅牢 5 種、吸命 4 種、手札破壊 3 種、X=2 は 7 コストの 1 種）は v08_cards.tsv と一致。DiscardBias と Esc で戻る動作もコードと一致。**§16 が古いまま**（下の R-1） |
| M-2 バランスの記録の版 | 解消 | r2_final は GameVersion 1.3.0、条件のハッシュ 969153bf3e33644a、合否は合格、CRITERIA94 PASS |
| M-3 使用数 | 解消 | 新しい無属性 3 種をプリセットに入れた。csv の card 行は 106 種で全部ある。さらに Criteria94 で「プリセットに無い／使用数 0」が FAIL（check_all の段 4b）になったので、同じ漏れは機械で見つかる |
| T-a エネルギー欄 | 解消 | 7 色の行を本物の行に描き、ForceRebuildLayoutImmediate の後に子の実際の角の座標で、左端・右端・合計を測っている。UIFactory.Clear は親から外してから Destroy するので、古い子を数える誤りは無い。CPU どうしの対戦も実測に変わった。**ただし PC で落ちる見込みの判定が 1 つある**（下の R-2） |
| T-b Palette | 解消 | `Expect(paletteFails == 0 && pairs == 21)`。近すぎる組は report に出る |

推奨の T-c〜T-f・S-a・E-a〜E-c・A-b・M-4（DarkZaitzev）も対応済みであることを確認した。DarkZaitzev は gen_credits.py と CreditsGenerator の両方に入っていて、3 か所の CREDITS は一致している。

## 2. 残る指摘
- **[必須] R-1 SPEC §16 が v0.8 と食い違っている。** §16 は今も次のように書いている:
  - 「4×4 の組み合わせで各 400 戦」
  - 「勝率は目標として報告するだけ。調整は最大 2 回」
  一方、§24 と Criteria94 は「各デッキの総合勝率 35〜65% は合否（FAIL）」になっている。§16 を §24 に合わせるか、「v0.8 からは §24 の合否による」と 1 行足す。
  あわせて、D が判断を求めている「35〜65%（§9.4）か 40〜60%（依頼文）か」の決定を §24 に書く（今の結果はどちらでも合格）。
- [推奨] R-2 `two-digit text does not overlap the icon`（相手の手番の場合）は、PC で FAIL になる見込みが高い。
  相手の手番ではチップが 122px になり、名前つきで表示される。「闇 10/12」を 20pt の太字で書くと、目安で 80〜86px になる。
  文字の左端は 122−8−80〜86＝28〜34 で、判定の線 36 を下回る。G 自身も境目 124 への変更を予告している。
  誤判定ではない（本当に重なる）ので、PC で回す前に直しておくと手戻りが 1 回減る。
  案: 境目をチップ幅で決めるのをやめ、`EstimateWidth(名前＋数) ≤ chipW − 46` のときだけ名前を出す。現実的な 1 桁の数では名前が出たままになる。
- [推奨] R-3 「games show 堅牢 and 吸命」の期待値（sturdy=3・drain=2）は、G が D のプリセット変更（mono_earth・earth_dark の入れ替え）の**前**に再現したもの。
  game0（mono_earth 対 mono_dark）と game1（earth_dark 対 fire_nature）は、どちらも変更されたデッキを使う。
  最終のプリセットで、同じ 2 戦を dotnet で回し直し、堅牢と吸命がどちらも 1 回以上出ることを確かめてから PC で回す。
  0 になっても誤って合格になることは無い（FAIL になる）。それでも、確かめれば PC の確認を 1 回で済ませられる。
- [任意] R-4 SPEC §24 の「1 組ごとの値はばらつきが大きいので判定に使わない」は、CHANGELOG の理由（デッキごとの先攻勝率はデッキの強さに左右される）と言い方が違う。どちらかにそろえる。
- [任意] R-5 dotnet に `Eq("DarkZaitzev", CreditsGenerator.AuthorName("darkzaitzev"))` を足す。表示名の対応表を Python と C# の両方に持っているので、片方だけ直したときに気づけるようにする。

## 3. AutoTest の誤判定の余地（新しい判定）
- SevenColorBattleTests の各段階は、うまく進まなかったときに「合格」ではなく「FAIL」側に倒れる。
  - 対戦が 6 ターン前に終わった → ユニットの ID が 0 で FAIL。
  - 止まらなかった → 測った値はそのまま判定されるので、別の FAIL になる。
- 演出の確認（CardDiscarded・DamageReduced・EffectFizzled）は、回数と表示の両方（オーバーレイの子の名前と文字、トーストの文）を見ている。回数だけ増えて画面に何も出ない、という実装は通らない。
- ClearTestDeckDir は、OverrideRoot の外なら消さずに FAIL にする。以降の手順は yield break で止まるので、続きが誤って合格になることも無い。
- 誤って合格になる余地は見つからなかった。落ちる見込みがあるのは R-2、期待値の確認が古いのは R-3。

## 判定
**解消（条件付き）。** 必須 5 件のうち 4 件は解消、M-1 は §16 の 1 か所だけ残る（R-1）。R-1 を直せば v0.8 の C の観点では完了とする。
R-2・R-3 は PC での AutoTest の前に片付けることを勧める。A-a（闇のどくろの絵）を v0.8b に回すことに同意する。
