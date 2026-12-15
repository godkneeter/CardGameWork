# 戦闘BGM選定候補一覧（MC-20261215-22・追加調査）

2026-12-15。44曲を調査。作者の配布条件を確認できた13曲を7枠に掲載（優先試聴1曲、参考12曲）。残る7枠は欠員。末尾の31曲は権利確認待ちで採用対象外。14枠の採用決定は保留。指定サイトへの接続制限と権利確認は[ライセンス調査](15_BGMライセンス調査.md)参照。

## 通常戦から切札への切替案

表の数字は目標BPM。実曲の組合せは水と無のみ比較可能。ほかは次の試聴で確認する点を示す。空欄相当の「不足」は今回の確認範囲で該当曲なし。

|属性|通常戦の第一試聴先|切札の第一試聴先|相性と不足点|
|---|---|---|---|
|火|138 不足|184 不足|パワーメタルのリフを維持しツーバスで加速できる組を探す。|
|水|108 ep6（参考）|160 ep3（参考）|相性は弱い。ベルの下降から上昇リードに転じるが、実テンポは下がる。通常を半拍速で感じられるかが鍵。両曲ともアートコアのピアノが不足。|
|風|126 Hop-Hop Slip Jig|174 不足|笛を引き継ぐフォークロックが必要。9/8から拍子が変わる場合はフレーズ末で切る。|
|土|104 So, Here’s the Story（参考）|156 不足|民族打楽器主体の組が不足。2対3の速度比を低音の共通アクセントで試す。|
|光|116 Victory Lap（参考）|168 不足|シンフォニックロックから金管・合唱主体の管弦楽に移れる組が不足。|
|闇|128 不足|180 不足|オルガンや弦を共有するクラシックとメタルの組が不足。|
|無|122 Entangled States（参考）|176 ep1（参考）|相性は中。130→180で加速し、細かい反復から応答するリードに替わる。双方が電子音中心のため低音が重ならないよう区切る。歪んだ低音とブレイクビーツは要再探索。|

水と無に同系統の合成音が集中するため同時採用は避けたい。水は生ピアノと弦、無はグリッチと低音を優先する。火と闇はギター以外の旋律楽器、光と土は金管と打楽器で区別する。

## DURU-AIの試聴順と根拠

この表は全曲 DURU-AI（GitHub配布、曲名は配布名）、無料、商用・加工可、表記不要。[公式許諾](https://github.com/uncle-sheepsky/duru-ai-cc0-bgm)。ジャンルは編成からの分類。点数は属性25・ジャンル20・用途20・BPM15・編集10・許諾10の順。絶対差5以内15点、10以内10点、15以内5点、以外0点。聴感未検証のため暫定評価。

|枠・順位|曲名／試聴|配布|ジャンル・主な音色|BPM（差）|長さ|サビ開始／推奨編集区間（秒）|内訳＝合計|理由|
|---|---|---|---|---|---|---|---|---|
|風 通常1|[duru-zoneout-12-hophop-slip-jig](https://raw.githubusercontent.com/uncle-sheepsky/duru-ai-cc0-bgm/main/mp3/duru-zoneout-12-hophop-slip-jig.mp3)|[DL](https://github.com/uncle-sheepsky/duru-ai-cc0-bgm/blob/main/mp3/duru-zoneout-12-hophop-slip-jig.mp3)|ケルト系ジグ・笛、フィドル、ハープ|[116（−10）](https://raw.githubusercontent.com/uncle-sheepsky/duru-ai-cc0-bgm/main/src/duru-zoneout-1h/tracks/t12_slipjig.py)|4:20|未確認／6.21–55.86|23+19+14+10+7+10＝83|付点四分音符基準。主役の交代で反復に変化。尺は20秒超過、戦闘の緊張感は要確認。|
|水 通常1|[hyak-ep6-galaxy](https://raw.githubusercontent.com/uncle-sheepsky/duru-ai-cc0-bgm/main/mp3/hyak-ep6-galaxy.mp3)|[DL](https://github.com/uncle-sheepsky/duru-ai-cc0-bgm/blob/main/mp3/hyak-ep6-galaxy.mp3)|電子音楽・ベル、パッド|[210（+102）](https://raw.githubusercontent.com/uncle-sheepsky/duru-ai-cc0-bgm/main/src/build_track_ep6_fullver.py)|2:40|32／13.71–32|17+7+9+0+6+10＝49|半分で105相当。ベルの透明感を残し四つ打ちが強まる前を試す。|
|水 切札1|[hyak-ep3-suika](https://raw.githubusercontent.com/uncle-sheepsky/duru-ai-cc0-bgm/main/mp3/hyak-ep3-suika.mp3)|[DL](https://github.com/uncle-sheepsky/duru-ai-cc0-bgm/blob/main/mp3/hyak-ep3-suika.mp3)|電子音楽・鋸波リード、サブベース|[180（+20）](https://raw.githubusercontent.com/uncle-sheepsky/duru-ai-cc0-bgm/main/src/build_track_ep3_fullver.py)|2:40|32／32–53.33|14+7+13+0+6+10＝50|上昇フレーズで攻勢を示せる。冒頭からではサビが遅い。|
|水 切札2|[hyak-ep4-blackhole](https://raw.githubusercontent.com/uncle-sheepsky/duru-ai-cc0-bgm/main/mp3/hyak-ep4-blackhole.mp3)|[DL](https://github.com/uncle-sheepsky/duru-ai-cc0-bgm/blob/main/mp3/hyak-ep4-blackhole.mp3)|電子音楽・シンセリード、サブベース|[200（+40）](https://raw.githubusercontent.com/uncle-sheepsky/duru-ai-cc0-bgm/main/src/build_track_ep4_fullver.py)|2:38|28.8／28.8–48|16+6+11+0+6+10＝49|冷たい音色と厚い和音。速度超過が大きい。|
|無 切札1|[hyak-ep1-rhythm](https://raw.githubusercontent.com/uncle-sheepsky/duru-ai-cc0-bgm/main/mp3/hyak-ep1-rhythm.mp3)|[DL](https://github.com/uncle-sheepsky/duru-ai-cc0-bgm/blob/main/mp3/hyak-ep1-rhythm.mp3)|電子音楽・鋸波リード、サブベース|[180（+4）](https://raw.githubusercontent.com/uncle-sheepsky/duru-ai-cc0-bgm/main/src/build_track_ep1_fullver.py)|2:40|32／32–53.33|17+7+14+15+6+10＝69|応答するリードが短い演出向き。ニューロファンクとの一致は弱い。|
|無 切札2|[hyak-ep5-2048](https://raw.githubusercontent.com/uncle-sheepsky/duru-ai-cc0-bgm/main/mp3/hyak-ep5-2048.mp3)|[DL](https://github.com/uncle-sheepsky/duru-ai-cc0-bgm/blob/main/mp3/hyak-ep5-2048.mp3)|電子音楽・ベル、ハイハット|[210（+34）](https://raw.githubusercontent.com/uncle-sheepsky/duru-ai-cc0-bgm/main/src/build_track_ep5_fullver.py)|2:40|32／32–50.29|15+6+12+0+6+10＝49|細切れの和音で機械的な動きを出せる。ベルが水と競合。|
|無 切札3|[hyak-ep7-danmaku](https://raw.githubusercontent.com/uncle-sheepsky/duru-ai-cc0-bgm/main/mp3/hyak-ep7-danmaku.mp3)|[DL](https://github.com/uncle-sheepsky/duru-ai-cc0-bgm/blob/main/mp3/hyak-ep7-danmaku.mp3)|カワイイフューチャーベース・スーパーソー、ベル|[210（+34）](https://raw.githubusercontent.com/uncle-sheepsky/duru-ai-cc0-bgm/main/src/build_track_ep7_fullver.py)|2:40|未確認／32–50.29|11+4+13+0+6+10＝44|Aドロップで強調可能。明るい曲調で異質さは弱い。|

BPMリンクは制作者の公開コード。尺は配布表、サビと編集区間はコード上の小節番号×拍数×60÷BPMで算出した理論値。音源解析による推定や実測は行っていない。風はイントロ4小節後のAABB、電子曲は原則最初のサビまたはドロップを選んだ。切札は区間頭の8小節前から入ると約9〜11秒で見せ場に達する。

ep7は非ループ。他6曲のシームレス対応は未確認。全曲で継ぎ目、残響、MP3の遅延、歌声の有無、長時間の疲労は未確認。区間は試聴用の提案であり、無加工での接続を保証しない。

## 追加の参考曲（GitHub・各枠の順位は上表を含む）

全曲無料、商用利用・加工可、表記必須。QはSteven（QuantenBeatz）、PはPonkiland。作者名の記号から公式許諾、BPMから公式曲目表に移動できる。全曲サビ開始・シームレス対応は未確認。Pの主題はサビとは区別した。試す区間はQの公式キューまたはPの構成表から選んだ秒数。尺はMP3の解析値。採点順は上表と同じで、表記と変更明示の負担を許諾点に反映した。

|枠・順位|作者|曲名／試聴|配布|ジャンル・主な音色|公式BPM（差）|尺|主題／試す区間（秒）|内訳＝合計|選定理由・弱点|
|---|---|---|---|---|---|---|---|---|---|
|無通常1|[Q](https://raw.githubusercontent.com/MacStenk/quantenbeatz/HEAD/README.md)|[Entangled States](https://github.com/MacStenk/quantenbeatz/releases/download/track-entangled-states/entangled-states.mp3)|[DL](https://github.com/MacStenk/quantenbeatz/releases/tag/track-entangled-states)|実験的ミニマルテクノ・キック、モジュラーシンセ|[130（+8）](https://raw.githubusercontent.com/MacStenk/quantenbeatz/HEAD/tracks.json)|3:13|未確認／29.54–88.62|22+15+16+10+7+8＝78|3/16と5/16のディレイが異質さを出す。IDMより拍が規則的。|
|無通常2|[Q](https://raw.githubusercontent.com/MacStenk/quantenbeatz/HEAD/README.md)|[Modularer Filterzug](https://github.com/MacStenk/quantenbeatz/releases/download/track-modularer-filterzug/modularer-filterzug.mp3)|[DL](https://github.com/MacStenk/quantenbeatz/releases/tag/track-modularer-filterzug)|モジュラーテクノ・アナログシーケンス|[124（+2）](https://raw.githubusercontent.com/MacStenk/quantenbeatz/HEAD/tracks.json)|2:51|未確認／15.49–77.42|18+11+16+15+7+8＝75|目標に近く反復が思考時間に向く。意外性が弱い。|
|無通常3|[Q](https://raw.githubusercontent.com/MacStenk/quantenbeatz/HEAD/README.md)|[Asymmetrischer Impuls](https://github.com/MacStenk/quantenbeatz/releases/download/track-asymmetrischer-impuls/asymmetrischer-impuls.mp3)|[DL](https://github.com/MacStenk/quantenbeatz/releases/tag/track-asymmetrischer-impuls)|実験的テクノ・モジュラーのクリック|[136（+14）](https://raw.githubusercontent.com/MacStenk/quantenbeatz/HEAD/tracks.json)|2:55|未確認／19.30–61.66|23+16+13+5+7+8＝72|拍から外すポリリズムが特徴。通常戦では速め。|
|風通常2|[P](https://raw.githubusercontent.com/khlee-lab/ponkiland-music/HEAD/LICENSE.txt)|[Everybody Wanted One](https://raw.githubusercontent.com/khlee-lab/ponkiland-music/HEAD/audio/mp3/09_Everybody_Wanted_One.mp3)|[DL](https://github.com/khlee-lab/ponkiland-music/blob/HEAD/audio/mp3/09_Everybody_Wanted_One.mp3)|祭り風インスト・笛、大太鼓、手拍子|[122（−4）](https://raw.githubusercontent.com/khlee-lab/ponkiland-music/HEAD/catalog.json)|2:03|7.87／7.87–39.34|18+9+14+15+7+8＝71|笛の軽快さと尺は合う。ケルト特有の拍感は未確認。|
|土通常1|[P](https://raw.githubusercontent.com/khlee-lab/ponkiland-music/HEAD/LICENSE.txt)|[So, Here's the Story](https://raw.githubusercontent.com/khlee-lab/ponkiland-music/HEAD/audio/mp3/01_So_Heres_the_Story.mp3)|[DL](https://github.com/khlee-lab/ponkiland-music/blob/HEAD/audio/mp3/01_So_Heres_the_Story.mp3)|五音音階・撥弦、ウッドブロック、竹笛|[104（±0）](https://raw.githubusercontent.com/khlee-lab/ponkiland-music/HEAD/catalog.json)|2:06|9.23／9.23–46.15|9+5+12+15+7+8＝56|拍の比較用。木質の打音はあるが大型打楽器の重みが足りない。|
|光通常1|[P](https://raw.githubusercontent.com/khlee-lab/ponkiland-music/HEAD/LICENSE.txt)|[Victory Lap](https://raw.githubusercontent.com/khlee-lab/ponkiland-music/HEAD/audio/mp3/08_Victory_Lap.mp3)|[DL](https://github.com/khlee-lab/ponkiland-music/blob/HEAD/audio/mp3/08_Victory_Lap.mp3)|8ビットファンファーレ・電子リード、手太鼓|[112（−4）](https://raw.githubusercontent.com/khlee-lab/ponkiland-music/HEAD/catalog.json)|1:51|4.29／4.29–38.57|14+3+10+15+7+8＝57|英雄的な主題の比較用。ロックや管弦楽の厚みがなく無属性とも競合。|

## 採用対象外の調査記録（31曲）

[FreePDの第三者保管版のLICENSE](https://raw.githubusercontent.com/0lhi/FreePD/HEAD/LICENSE)はCC0。原配布元で個別許諾を確認できず、以下は採点・推薦・費用計算から除外した。調査枠は検索時の分類。曲名はファイル名、作者はMP3のartistタグで、作曲者本人の確認は未了。Heroic AdventureはタイトルタグがCubaseで同一性にも疑義がある。

MP3を8 kHzモノラルに復号し、512サンプルの窓を10 ms刻みで移動。対数振幅スペクトルの正の変化量の自己相関が0.30〜0.90秒で最大になる周期をBPM換算した。公式値ではなく、倍・半分の拍や短いリフの誤検出があり得る。初動は冒頭15秒以内で平均二乗振幅が最大の1秒間の開始時刻。サビや盛り上がりの開始は未確認。

|調査枠|保管音源|ファイルページ|作者タグ|尺（秒）|推定BPM（目標差）|初動（秒）|
|---|---|---|---|---:|---:|---:|
|火通常|[Dark Rock](https://raw.githubusercontent.com/0lhi/FreePD/HEAD/Zoned/Dark%20Rock.mp3)|[保管先](https://github.com/0lhi/FreePD/blob/HEAD/Zoned/Dark%20Rock.mp3)|Kevin MacLeod|193.7|80.0（-58.0）|4|
|火通常|[Metaltania](https://raw.githubusercontent.com/0lhi/FreePD/HEAD/Zoned/Metaltania.mp3)|[保管先](https://github.com/0lhi/FreePD/blob/HEAD/Zoned/Metaltania.mp3)|Kevin MacLeod|190.5|150.0（+12.0）|11|
|火通常|[Battle Theme](https://raw.githubusercontent.com/0lhi/FreePD/HEAD/Zoned/Battle%20Theme.mp3)|[保管先](https://github.com/0lhi/FreePD/blob/HEAD/Zoned/Battle%20Theme.mp3)|Komiku|165.3|82.2（-55.8）|14|
|火切札|[Trance A Metal Rush](https://raw.githubusercontent.com/0lhi/FreePD/HEAD/Zoned/Trance%20A%20Metal%20Rush.mp3)|[保管先](https://github.com/0lhi/FreePD/blob/HEAD/Zoned/Trance%20A%20Metal%20Rush.mp3)|Frank Nora|295.1|72.3（-111.7）|1|
|火切札|[Quick Metal Riff 1](https://raw.githubusercontent.com/0lhi/FreePD/HEAD/Miscellaneous/Quick%20Metal%20Riff%201.mp3)|[保管先](https://github.com/0lhi/FreePD/blob/HEAD/Miscellaneous/Quick%20Metal%20Riff%201.mp3)|Brett VanDonsel|6.7|200.0（+16.0）|2|
|火切札|[Quick Metal Riff 2](https://raw.githubusercontent.com/0lhi/FreePD/HEAD/Zoned/Quick%20Metal%20Riff%202.mp3)|[保管先](https://github.com/0lhi/FreePD/blob/HEAD/Zoned/Quick%20Metal%20Riff%202.mp3)|Brett VanDonsel|13.2|200.0（+16.0）|5|
|水通常|[Dreamy Piano Fantasy](https://raw.githubusercontent.com/0lhi/FreePD/HEAD/Zoned/Dreamy%20Piano%20Fantasy.mp3)|[保管先](https://github.com/0lhi/FreePD/blob/HEAD/Zoned/Dreamy%20Piano%20Fantasy.mp3)|Rafael Krux, CinematicWaves.com|161.6|89.6（-18.4）|12|
|水通常|[Impromptu for Pianoforte and Beatbox](https://raw.githubusercontent.com/0lhi/FreePD/HEAD/Zoned/Impromptu%20for%20Pianoforte%20and%20Beatbox.mp3)|[保管先](https://github.com/0lhi/FreePD/blob/HEAD/Zoned/Impromptu%20for%20Pianoforte%20and%20Beatbox.mp3)|Kevin MacLeod|67.0|73.2（-34.8）|10|
|水切札|[Drum n Bass E Energy](https://raw.githubusercontent.com/0lhi/FreePD/HEAD/Zoned/Drum%20n%20Bass%20E%20Energy.mp3)|[保管先](https://github.com/0lhi/FreePD/blob/HEAD/Zoned/Drum%20n%20Bass%20E%20Energy.mp3)|Frank Nora|355.1|111.1（-48.9）|12|
|風通常|[Forest Frolic Loop](https://raw.githubusercontent.com/0lhi/FreePD/HEAD/World/Forest%20Frolic%20Loop.mp3)|[保管先](https://github.com/0lhi/FreePD/blob/HEAD/World/Forest%20Frolic%20Loop.mp3)|Kevin MacLeod|37.4|103.4（-22.6）|1|
|風切札|[Village Tarantella](https://raw.githubusercontent.com/0lhi/FreePD/HEAD/World/Village%20Tarantella.mp3)|[保管先](https://github.com/0lhi/FreePD/blob/HEAD/World/Village%20Tarantella.mp3)|Kevin MacLeod|53.0|146.3（-27.7）|6|
|風切札|[Folk Song](https://raw.githubusercontent.com/0lhi/FreePD/HEAD/Zoned/Folk%20Song.mp3)|[保管先](https://github.com/0lhi/FreePD/blob/HEAD/Zoned/Folk%20Song.mp3)|Brian Boyko|184.1|120.0（-54.0）|14|
|風切札|[Windy Old Weather](https://raw.githubusercontent.com/0lhi/FreePD/HEAD/World/Windy%20Old%20Weather.mp3)|[保管先](https://github.com/0lhi/FreePD/blob/HEAD/World/Windy%20Old%20Weather.mp3)|Kevin MacLeod|91.1|193.5（+19.5）|4|
|土通常|[Ambient Bongos](https://raw.githubusercontent.com/0lhi/FreePD/HEAD/World/Ambient%20Bongos.mp3)|[保管先](https://github.com/0lhi/FreePD/blob/HEAD/World/Ambient%20Bongos.mp3)|Alexander Nakarada|87.6|67.4（-36.6）|3|
|土通常|[Bongo Flute](https://raw.githubusercontent.com/0lhi/FreePD/HEAD/Zoned/Bongo%20Flute.mp3)|[保管先](https://github.com/0lhi/FreePD/blob/HEAD/Zoned/Bongo%20Flute.mp3)|Kevin MacLeod|17.2|139.5（+35.5）|2|
|土通常|[The Modal Drummer](https://raw.githubusercontent.com/0lhi/FreePD/HEAD/Zoned/The%20Modal%20Drummer.mp3)|[保管先](https://github.com/0lhi/FreePD/blob/HEAD/Zoned/The%20Modal%20Drummer.mp3)|Kevin MacLeod|194.1|120.0（+16.0）|11|
|土切札|[Ancient Rite](https://raw.githubusercontent.com/0lhi/FreePD/HEAD/Epic/Ancient%20Rite.mp3)|[保管先](https://github.com/0lhi/FreePD/blob/HEAD/Epic/Ancient%20Rite.mp3)|Kevin MacLeod|113.2|69.8（-86.2）|10|
|土切札|[Desert Conflict](https://raw.githubusercontent.com/0lhi/FreePD/HEAD/World/Desert%20Conflict.mp3)|[保管先](https://github.com/0lhi/FreePD/blob/HEAD/World/Desert%20Conflict.mp3)|未確認|159.7|120.0（-36.0）|9|
|土切札|[Blood Eagle](https://raw.githubusercontent.com/0lhi/FreePD/HEAD/World/Blood%20Eagle.mp3)|[保管先](https://github.com/0lhi/FreePD/blob/HEAD/World/Blood%20Eagle.mp3)|Alexander Nakarada|228.4|109.1（-46.9）|14|
|光通常|[Orchestral Mix](https://raw.githubusercontent.com/0lhi/FreePD/HEAD/Zoned/Orchestral%20Mix.mp3)|[保管先](https://github.com/0lhi/FreePD/blob/HEAD/Zoned/Orchestral%20Mix.mp3)|Brian Boyko|242.1|120.0（+4.0）|8|
|光通常|[Hexxit DRAVE Symphonie](https://raw.githubusercontent.com/0lhi/FreePD/HEAD/Zoned/Hexxit%20DRAVE%20Symphonie.mp3)|[保管先](https://github.com/0lhi/FreePD/blob/HEAD/Zoned/Hexxit%20DRAVE%20Symphonie.mp3)|Johannes Schroll|183.3|109.1（-6.9）|11|
|光通常|[Oboe Rock Thing](https://raw.githubusercontent.com/0lhi/FreePD/HEAD/Zoned/Oboe%20Rock%20Thing.mp3)|[保管先](https://github.com/0lhi/FreePD/blob/HEAD/Zoned/Oboe%20Rock%20Thing.mp3)|Kevin MacLeod|40.0|120.0（+4.0）|7|
|光切札|[Heroic Adventure](https://raw.githubusercontent.com/0lhi/FreePD/HEAD/Epic/Heroic%20Adventure.mp3)|[保管先](https://github.com/0lhi/FreePD/blob/HEAD/Epic/Heroic%20Adventure.mp3)|未確認|142.9|120.0（-48.0）|13|
|光切札|[Epic Boss Battle](https://raw.githubusercontent.com/0lhi/FreePD/HEAD/Epic/Epic%20Boss%20Battle.mp3)|[保管先](https://github.com/0lhi/FreePD/blob/HEAD/Epic/Epic%20Boss%20Battle.mp3)|未確認|170.4|80.0（-88.0）|12|
|光切札|[Strength of the Titans](https://raw.githubusercontent.com/0lhi/FreePD/HEAD/Epic/Strength%20of%20the%20Titans.mp3)|[保管先](https://github.com/0lhi/FreePD/blob/HEAD/Epic/Strength%20of%20the%20Titans.mp3)|Kevin MacLeod|61.9|85.7（-82.3）|12|
|闇通常|[Radial Organ](https://raw.githubusercontent.com/0lhi/FreePD/HEAD/Zoned/Radial%20Organ.mp3)|[保管先](https://github.com/0lhi/FreePD/blob/HEAD/Zoned/Radial%20Organ.mp3)|Kevin MacLeod|320.1|77.9（-50.1）|8|
|闇通常|[Consecrated Ground](https://raw.githubusercontent.com/0lhi/FreePD/HEAD/Horror/Consecrated%20Ground.mp3)|[保管先](https://github.com/0lhi/FreePD/blob/HEAD/Horror/Consecrated%20Ground.mp3)|Alexander Nakarada|111.5|181.8（+53.8）|4|
|闇通常|[Creepy Hallow](https://raw.githubusercontent.com/0lhi/FreePD/HEAD/Horror/Creepy%20Hallow.mp3)|[保管先](https://github.com/0lhi/FreePD/blob/HEAD/Horror/Creepy%20Hallow.mp3)|Alexander Nakarada|120.1|80.0（-48.0）|6|
|闇切札|[Black Knight](https://raw.githubusercontent.com/0lhi/FreePD/HEAD/Epic/Black%20Knight.mp3)|[保管先](https://github.com/0lhi/FreePD/blob/HEAD/Epic/Black%20Knight.mp3)|Rafael Krux, CinematicWaves.com|142.2|181.8（+1.8）|14|
|闇切札|[Evil Incoming](https://raw.githubusercontent.com/0lhi/FreePD/HEAD/Epic/Evil%20Incoming.mp3)|[保管先](https://github.com/0lhi/FreePD/blob/HEAD/Epic/Evil%20Incoming.mp3)|Kevin MacLeod|174.6|88.2（-91.8）|0|
|闇切札|[Rap with Metals](https://raw.githubusercontent.com/0lhi/FreePD/HEAD/Zoned/Rap%20with%20Metals.mp3)|[保管先](https://github.com/0lhi/FreePD/blob/HEAD/Zoned/Rap%20with%20Metals.mp3)|Frank Nora|206.9|93.8（-86.2）|11|

再確認の優先順は、闇切札のBlack Knight（推定181.8）、光切札のStrength of the Titans（倍拍で171.4相当）、火通常のMetaltania（タグ150、推定150）。ジャンルの確証はなく、まず原配布元の許諾が必要。Quick Metal Riff 1・2は各7秒・13秒程度のため、切札後に戦闘が長引く用途には短すぎる。
