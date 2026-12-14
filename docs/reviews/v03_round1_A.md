# v0.3 Round1 レビュー A（ゲームデザイン）

対象: docs/PROPOSAL_v0.3.md。基準は round1_A_design.md R-2（能力なしユニットは 攻撃力+体力 ≈ 2×コスト+1、キーワード 1 つで −1〜−2、登場時ドロー/ブーストで −2、無属性で −1。スペルは 2 コスト = 単体 3 ダメージ、3 コスト = 2 ドロー）。
ExtraCharge は「手札 1 枚 → アンタップのエネルギー 1 枚」の権利なので、そのターンから +1 使える代わりに手札を 1 枚使う。価値はおよそ −1（手札に余りがあるときだけ得をする）。

## 1. 新カード 12 種の評価
| ID | 基準値 | 実際 | 判定 |
|---|---|---|---|
| ember_scout 炎2 2/1 速攻・破壊時1ドロー | 5−1.5−2≈1.5〜2 | 3 | やや強い。火薬小僧（2/1 破壊時2点）に速攻を足しただけの上位互換。→ 推奨 R-1 |
| furnace 炎1 アンタップ2 | — | 差し引き +1 エネルギー、手札 −1 | 一時的な加速なので、壊れてはいない。ただし CPU が無駄打ちしやすい → 必須 M-4 |
| tidal_cycle 水2 1ドロー+追加チャージ | — | 実質コスト 1、手札 −1、恒久エネルギー +1 | 単体では適正。ただし mana_crystal の完全な下位互換 → 必須 M-1 |
| deep_sage 水5 3/5 ドロー+追加チャージ | 11−2−1=8 | 8 | 適正 |
| earth_pulse 森3 ブースト2 | — | 手札 −1 で恒久 +2（タップ状態） | 森らしい強さ。許容（監視する） |
| root_keeper 森3 2/4 守護・追加チャージ | 7−1.5−1=4.5 | 6 | やや強いが、氷壁の守り手（2/5 守護）があるので許容 |
| harvest_spirit 森4 3/3 ブースト1+1ドロー | 9−2−2=5 | 6 | 森林の大熊と同じく +1。許容 |
| guiding_light 光2 1ドロー+2回復 | — | — | 癒しの祈り（光2、4 回復+1 ドロー）の完全な下位互換 → 必須 M-2 |
| pilgrim_priest 光3 2/3 守護・破壊時1ドロー | 7−1.5−1.5=4 | 5 | 許容。紅の軍勢の立て直しに有効 |
| mana_crystal 無1 1ドロー+追加チャージ | — | 実質 0 コストの手札交換+恒久ランプ | **壊れ**。無属性なので全デッキに入り、3 枚を連打できる → 必須 M-1 |
| archive_keeper 無4 2/5 1ドロー | 9−1−2=6 | 7 | +1 だが、手札不足のゲームなので許容 |
| energy_golem 無6 5/6 アンタップ2 | 13−1−2=10 | 11 | 実質 4 コストの 5/6 になる。6 ターン目にゴーレム+2 コストを出せてしまう → 推奨 R-2 |

## 2. ExtraCharge / UntapEnergy は健全か
- mana_crystal を連打すると（2 ターン目に 3 枚）、2 ターン目だけで恒久エネルギーが +3 になる。3 ターン目に 6 エネルギーで、水森の大型が 4 ターン目から出てくる。これが最大の壊れ。
- 炉と安いカード: 増えるのは 1 枚につき +1 だけで、手札を失う。アンタップされたエネルギーで次の炉を打っても、増えるのは 1 回につき +1 のまま。ループにはならない。
- カードアドバンテージのループ: 破壊時ドローはバウンス（渦潮・激流の剣士）では発動しないので、自分のユニットを使い回すループはない。問題なし。
- 新たなリスク: ブーストとドローが重なると、30 枚デッキで山札切れが起こりやすい。豊穣の祈りの強化版はブースト+ドローで 1 枚につき山札が 2 枚減り、そこに大地の脈動・実りの精霊が加わる。水森が水光との長期戦で自分の山札切れで負ける形を監視する。
- UntapEnergy の自動選択（「カードの属性に合うもの」）は曖昧。カード自身の属性を戻しても、手札の他の色が使えない場合がある。→ 推奨 R-3

## 必須修正
- **M-1 mana_crystal と tidal_cycle を差別化し、連打の上限を設ける**
  - mana_crystal → 無1「このターン追加で 1 回チャージできる」（ドローなし）。tidal_cycle（水2、ドロー付き）は水の上位版として残す。
  - あわせて `ChargeAllowance` に上限 2 を設ける（1 ターンのチャージは最大 2 回。ExtraCharge が重なっても 2 を超えない）。カードを追加した後のループの保険になる。
- **M-2 guiding_light → コスト 1（1 ドロー+2 回復）**。祝福（光1 +1/+1+1 ドロー）と並ぶ軽いドロー枠にし、紅の軍勢の手札切れを補う。
- **M-3 CPU のチャージ判断（R-3）を ExtraCharge に対応させる**。追加チャージの権利が残っていれば、R-3 の条件（手札 2 枚以上、またはエネルギー < 手札の最大コスト）を満たす間はもう一度チャージを検討する。順番は「チャージ → 追加チャージを与えるカード → 再チャージ → その他」。
- **M-4 炉（UntapEnergy スペル）は「使った後にだけ使えるようになるカードがある」場合にだけ使う**。CPU の評価値は「使えるようになるカードの評価値」とする。単独では評価値 0 にする。
- **M-5 Sim に山札切れ敗北（DeckOut）の割合を追加し**、30/40 枚ごとに報告する。目安は 5% 以下。

## 推奨
- R-1 ember_scout は速攻を外す（2/1 破壊時 1 ドロー）。速攻を残すなら 1/1 にする。紅の軍勢の勝率を上げたい間は、速攻付き 2/1 のまま試してもよい（Sim 1 回目の結果で決める）。
- R-2 energy_golem → 5/5（無属性 −1 とアンタップ分）。
- R-3 UntapEnergy の選択順: (a) アンタップのエネルギーに無い属性で、手札が必要とするもの →(b) 手札の需要が多い属性 →(c) 属性の列挙順 →(d) InstanceId。EnergyPayment の需要計算を使い回す。
- R-4 豊穣の祈り（ブースト1+1ドロー）は採用してよい。ただし水森が 60% を超えたら最初に元へ戻す（強化前に戻すことを第一候補にする）。
- R-5 旅の行商人 2/3 は採用。紅の軍勢の 40 枚版で使う。
- R-6 UI の「チャージ 残り N 回」は、上限 2 に合わせて N が 0〜1 のときだけ表示し、通常時（残り 1）は今の表示のままにすると見た目がうるさくならない。

## 不要
- 知識の泉・芽吹きの精の変更: 不要（案どおり据え置き）。
- 40 枚モードで手番上限を変えること: 不要（ブーストが増えても 100 手番には届かない）。
- 40 枚版を新しいリストにすること: 不要。「30 枚版+10 枚」（上位集合）のほうがデータ検証と説明が楽。

## 3. プリセットデッキ案（上の修正を反映: guiding_light は 1 コスト、mana_crystal は追加チャージのみ）
各デッキとも、2 色+無属性だけで同名は 3 枚まで。「40 追加」を足すと 40 枚になる（足した後の枚数を括弧内に書いた）。

### fire_nature「灼熱の猛進」（変更: 子リス −2 → 燃え尽きの斥候 +2、芽吹き −1 → 実りの精霊 +1）
- 30: fire_imp 3, ember_scout 2, powder_boy 2, flame_bolt 3, sprout_sprite 2, giant_growth 2, berserker 2, horned_boar 3, harvest_spirit 1, mercenary 2, treant_guard 2, forest_bear 2, lava_giant 2, volcanos 1, elder_oak 1 = 30
- 40 追加: squirrel 2, root_keeper 2, ember_scout +1(3), harvest_spirit +1(2), earth_pulse 1, furnace 1, inferno 1, volcanos +1(2) = 10

### water_light「聖海の守り」（変更: 番犬 −2 → 巡礼の司祭 +2、癒しの祈り −1 → 深海の賢者 +1）
- 30: tide_scholar 3, squire 3, healing_prayer 1, whirlpool 2, knowledge_spring 2, ice_guard 3, light_caller 2, pilgrim_priest 2, judgment_light 3, white_knight 2, maelstrom 2, deep_sage 1, sea_dragon 1, abyss_beast 1, seraphina 2 = 30
- 40 追加: tidal_cycle 2, guiding_light 2, healing_prayer +1(2), pilgrim_priest +1(3), deep_sage +1(2), sea_dragon +1(2), archive_keeper 1, energy_golem 1 = 10

### fire_light「紅の軍勢」（現在約 37% で最弱。原因はドロー源ゼロと終盤の息切れと見る。軽く低く寄せ、手札を補う）
- 変更: 斥候 +3、導きの光 +2、見習い 2 → 巡礼の司祭 2。抜くもの: 火炎放射兵・傭兵隊長・白翼の騎士・守護天使・溶岩の巨人を各 −1。
- 30: fire_imp 2, ember_scout 3, powder_boy 2, guiding_light 2, flame_bolt 3, pilgrim_priest 2, flamethrower 1, berserker 3, light_caller 2, rally_call 2, inferno 1, mercenary 1, white_knight 1, judgment_light 2, guardian_angel 1, lava_giant 1, seraphina 1 = 30
  - コスト分布: 1=4 / 2=8 / 3=10 / 4=5 / 5=1 / 6=1 / 7=1
- 40 追加: squire 2, merchant 2, archive_keeper 1, guiding_light +1(3), flamethrower +1(2), white_knight +1(2), guardian_angel +1(2), lava_giant +1(2) = 10
- それでも 40% 未満なら、次の順で試す: ember_scout は速攻付き 2/1 のまま → 援軍の号令を 3 枚に → 光の呼び手を 3 枚に。

### water_nature「深緑の大潮」（すでに加速が強化されるので、変更は控えめにする: 子リス −2 → 根の守り手 +2、鋼鉄の巨兵 −1 → 深海の賢者 +1）
- 30: sprout_sprite 3, harvest_prayer 2, tide_scholar 3, whirlpool 2, horned_boar 2, root_keeper 2, knowledge_spring 2, ice_guard 2, torrent_swordsman 2, treant_guard 2, forest_bear 2, deep_sage 1, maelstrom 1, sea_dragon 2, abyss_beast 1, elder_oak 1 = 30
- 40 追加: earth_pulse 2, tidal_cycle 2, harvest_spirit 2, deep_sage +1(2), abyss_beast +1(2), elder_oak +1(2), energy_golem 1 = 10

### 備考
- mana_crystal（修正後）は、30 枚版にはどのデッキにも入れない。40 枚版での選択肢として残す。Sim で採用率を見たければ、水森 40 の energy_golem と差し替えて比較する。
- 想定する勝率の動き: 紅の軍勢 +5〜8pt（ドロー源と低いコスト分布）、深緑の大潮は横ばいからやや上。聖海の守りは司祭で微増、灼熱の猛進は横ばい。
