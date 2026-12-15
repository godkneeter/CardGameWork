# 戦闘BGM選定候補一覧（MC-20261215-22・中間調査）

2026-12-15。42曲目標に対して優先試聴1曲、参考6曲。14枠の採用決定は保留。指定サイトへの接続制限と権利確認は[ライセンス調査](15_BGMライセンス調査.md)参照。

## 通常戦から切札への切替案

表の数字は目標BPM。実曲の組合せは水のみ比較可能。ほかは次の試聴で確認する点を示す。空欄相当の「不足」は今回の確認範囲で該当曲なし。

|属性|通常戦の第一試聴先|切札の第一試聴先|相性と不足点|
|---|---|---|---|
|火|138 不足|184 不足|パワーメタルのリフを維持しツーバスで加速できる組を探す。|
|水|108 ep6（参考）|160 ep3（参考）|相性は弱い。ベルの下降から上昇リードに転じるが、実テンポは下がる。通常を半拍速で感じられるかが鍵。両曲ともアートコアのピアノが不足。|
|風|126 Hop-Hop Slip Jig|174 不足|笛を引き継ぐフォークロックが必要。9/8から拍子が変わる場合はフレーズ末で切る。|
|土|104 不足|156 不足|民族打楽器主体の組が不足。2対3の速度比を低音の共通アクセントで試す。|
|光|116 不足|168 不足|シンフォニックロックから金管・合唱主体の管弦楽に移れる組が不足。|
|闇|128 不足|180 不足|オルガンや弦を共有するクラシックとメタルの組が不足。|
|無|122 不足|176 ep1（参考）|IDMの変則拍から明瞭な高速ビートへの転換を狙う。歪んだ低音とブレイクビーツは要再探索。|

水と無に同系統の合成音が集中するため同時採用は避けたい。水は生ピアノと弦、無はグリッチと低音を優先する。火と闇はギター以外の旋律楽器、光と土は金管と打楽器で区別する。

## 試聴順と根拠

全曲 DURU-AI（GitHub配布、曲名は配布名）、無料、商用・加工可、表記不要。[公式許諾](https://github.com/uncle-sheepsky/duru-ai-cc0-bgm)。ジャンルは編成からの分類。点数は属性25・ジャンル20・用途20・BPM15・編集10・許諾10の順。絶対差5以内15点、10以内10点、15以内5点、以外0点。聴感未検証のため暫定評価。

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
