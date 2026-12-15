# 戦闘BGMライセンス調査（MC-20261215-22）

2026-12-15確認。[一覧](14_BGM選定候補一覧.md)のうちDURU-AIの7曲について、[DURU-AIの現行配布表](https://github.com/uncle-sheepsky/duru-ai-cc0-bgm)と[同梱のCC0 1.0 Universal](https://raw.githubusercontent.com/uncle-sheepsky/duru-ai-cc0-bgm/main/LICENSE)を照合した。

|確認事項|判断|
|---|---|
|明示された用途|ゲーム、動画、配信、商用プロジェクト可。クレジット任意。|
|Unity・販売|CC0の権利放棄と補完的ライセンスから、Unityへの組込み、製品の販売・配布可と判断。Unity個別の認証は未確認。|
|加工|切出し、ループ化、フェード、形式変換可。|
|音源|全件MP3 320 kbps。WAV・OGG配布は未確認。hyakの6曲は作者表記上外部サンプルなし。風のジグはCC0サンプル使用。|
|実況・Content ID|YouTube実況は配信許可の範囲と判断。登録状況・第三者の誤検出は未確認。公開前に限定公開で検出を確認し、取得日、配布表、LICENSE、原音ハッシュを保存する。|
|費用|確認した7曲すべてで0円。未選定枠を含む14曲の総額は未確定。買い切り商品の価格・許諾は未確認。|

CC0は第三者の権利や無保証の問題まで解消しない。任意表記案は「Music by DURU-AI (CC0 1.0)」。採用時には対象ファイルと許諾の変更有無を再確認する。

## 調査範囲

DOVA-SYNDROME、魔王魂、甘茶の音楽工房、PeriTune、H/MIX GALLERY、MusMus、Audiostock、BOOTH、itch.io、OpenGameArt、Pixabay、Free Music Archive、Incompetech、Unity Asset Store はクラウドのプロキシで接続不可。サイト自身の配布停止や商用禁止を意味しない。

GitHubのSoundSafari集成は原配布元の確認が取れず除外。Beatscribeの短いジングル集は戦闘曲の用途から外した。DURU-AIの既存旋律のアレンジも候補に含めていない。

## 追加確認した作者配布の6曲

2026-12-15時点で以下の作者公開資料を確認。DURU-AIを含めた13曲の素材費は0円。うち6曲は表示義務がある。全14枠を満たす組合せと総費用は未確定。

|配布元|確認した条件|注意点|
|---|---|---|
|Steven（QuantenBeatz）3曲|[配布規約](https://raw.githubusercontent.com/MacStenk/quantenbeatz/HEAD/README.md)で音源はCC BY 4.0、商用可、表示必須。配布者はContent ID登録なしと説明。[曲目表](https://raw.githubusercontent.com/MacStenk/quantenbeatz/HEAD/tracks.json)にMP3とWAVの配布情報あり。|ウェブサイト用のMIT許諾を音源に適用しない。|
|Ponkiland 3曲|[作者の利用条件](https://raw.githubusercontent.com/khlee-lab/ponkiland-music/HEAD/LICENSE.txt)でCC BY 4.0、商用、切出し、ループ、リミックス可。[曲目表](https://raw.githubusercontent.com/khlee-lab/ponkiland-music/HEAD/catalog.json)ではContent ID未登録、MP3とWAVを掲載。|作者は利用者によるContent ID等への登録をしないよう求めている。|

両者ともCC BY 4.0の範囲でUnity製ゲームへの組込み、販売、編集、実況配信が可能と判断。Unity専用の保証や第三者からの申し立て防止保証は未確認。今回取得・解析したのはMP3のみ。採用時は作者、曲名、配布元、ライセンス名とリンク、変更内容をゲーム内と同梱文書に記載し、実況者にも概要欄用の表記を提供する。音源にライセンス上の権利行使を妨げる追加制限を課さない。記載例は「Entangled States — Steven (QuantenBeatz) / CC BY 4.0 / ループ編集あり」に対象の配布元・ライセンスリンクを添える形式。

## 指定14サイトの再確認

承認済みとの連絡後も、実行環境の追加許可先は空だった。通常接続・権限を上げた接続とも下記の全ホストでプロキシがCONNECTをHTTP 403で拒否。再反映手続きも確認未完了で終了した。公式ページ本文・最新規約・個別価格はすべて未確認。次の表は接続試行先であり、確認済みの候補URLではない。

|サイト|接続先|採用前に確認すること|
|---|---|---|
|DOVA-SYNDROME|dova-s.jp|共通条件と作者別条件|
|魔王魂|maou.audio|ゲーム素材の編集と表記|
|甘茶の音楽工房|amachamusic.chagasi.com|商用配布と加工|
|PeriTune|peritune.com|ループ版・表示条件|
|H/MIX GALLERY|www.hmix.net|商用版の費用|
|MusMus|musmus.main.jp|表記と配信|
|Audiostock|audiostock.jp|買い切りとゲーム収録範囲|
|BOOTH|booth.pm|各商品の同梱許諾|
|itch.io|itch.io|各パックの再配布制限|
|OpenGameArt|opengameart.org|曲ごとのライセンス|
|Pixabay Music|pixabay.com|Content IDと利用証明|
|Free Music Archive|freemusicarchive.org|商用・改変制限|
|Incompetech|incompetech.com|曲別の表示条件|
|Unity Asset Store|assetstore.unity.com|標準規約と商品固有の例外|
