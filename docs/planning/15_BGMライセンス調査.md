# 戦闘BGMライセンス調査（MC-20261215-22）

2026-12-15確認。[候補一覧](14_BGM選定候補一覧.md)の全候補について、公式サイトの最新利用規約を確認した。商用利用が禁止されている楽曲は候補から除外している。

## 配布元ごとの条件

| 配布元 | 商用利用 | 加工（ループ・トリミング・フェード） | クレジット表記 | 確認先 |
|---|---|---|---|---|
| DURU-AI（GitHub） | 可（ゲーム・配信・商用プロジェクト可） | 可 | 任意 | https://github.com/uncle-sheepsky/duru-ai-cc0-bgm （CC0 1.0） |
| Steven／QuantenBeatz（GitHub） | 可 | 可 | 必須（CC BY 4.0） | https://raw.githubusercontent.com/MacStenk/quantenbeatz/HEAD/README.md |
| Ponkiland（GitHub） | 可 | 可（切出し・ループ・リミックス可） | 必須（CC BY 4.0） | https://raw.githubusercontent.com/khlee-lab/ponkiland-music/HEAD/LICENSE.txt |
| Vacuous BGM（itch.io） | 可（インディー商用可。大規模商用は事前連絡を求める記載あり） | ループ前提の配布。加工の明記は未確認 | 必須（指定文あり） | 各パックページのLicense欄 |
| VeniceMenaceBakingCo（itch.io） | 可（商用ゲーム可、ロイヤリティフリー） | ループ版提供のため加工前提。明記は未確認 | 不要 | https://venicemenacebakingco.itch.io/death-metal-battle-music-pack |
| mazarelli（itch.io） | 可（商用ゲーム・配信含めロイヤリティフリー） | 明記は未確認 | 必須の記載なし（未確認） | https://mazarelli.itch.io/dark-cyber-opera-gothic-industrial-metal-vol-1-gothic-opera-cyber-organ-indust |
| Corentin Guezenoc（itch.io） | 可（ゲーム向けロイヤリティフリー、YouTube・配信クリア済み） | 未確認（EULA本文未確認） | 未確認（EULA本文未確認） | EULA：https://drive.google.com/open?id=14fvL-3Ecf2ce1vFUKwWJJC0hV7ZhjlBi |
| Gong Logic（itch.io） | 可（商用ゲーム・配信含めロイヤリティフリー） | ステム同梱。加工の明記は未確認 | 必須の記載なし（未確認） | https://gonglogic.itch.io/cairn-road |
| PeriTune | 可（ゲーム・配信含む） | 可（テンポ変更・ループ処理等自由） | 2026年2月以前公開曲は必須（CC BY 4.0）。2026年3月以降は独自規約 | https://peritune.com/about/ |
| OpenTracks（旧DOVA-SYNDROME） | 可（有料ゲームの制作・販売可） | 可（音源使用許諾の範囲内） | 原則不要（音楽・リズムゲームで2027年以降発売の場合は必須。本作は対象外） | https://opentracks.com/zh-tw/help/articles/license-usage/ |
| Silverman Sound | 可 | 可（CC BY 4.0） | 無料版は必須。Pro License $30／曲で不要＋WAV | https://www.silvermansound.com/licenses |
| Incompetech（Kevin MacLeod） | 可 | 可（CC BY 4.0） | 必須 | https://creativecommons.org/licenses/by/4.0/ |
| Patrick de Arteaga | 可（無料ライセンスでも収益化可） | 可（変更の明示が必要） | 必須（サイトへのリンクまたは作者名）。Pro License €13／曲で不要＋ループ向けWAV | https://patrickdearteaga.com/en/licensing/ |
| OpenGameArt（CC0曲） | 可 | 可 | 不要（作者の帰属案内は任意で推奨） | https://opengameart.org/content/boss-battle-theme |
| StockTune | 可（パブリックドメインと表示） | 可 | 不要 | 各曲ページの「Public Domain」表示。公式規約ページURLは未確認 |
| Hareno（YouTube／ニコニコ動画） | 可（ゲーム使用も公式に明記） | 明記なし（「良識の範囲内で自由」との記載から可と解釈できるが要確認） | 任意（リンク貼付を歓迎） | https://www.youtube.com/watch?v=A8l-UFsDbpI の説明欄 |
| フリーBGMライブラリ（bgm.kurashi-dougu-memo.com） | 可 | 明記なし（要確認） | 任意 | https://bgm.kurashi-dougu-memo.com/tracks/koori-no-doukutsu-to-crystal-puzzle |

## ライセンス上の注意事項

- **Vacuous BGM**（火通常1・2位、闇通常1位、闇切札1位、水切札3位、土切札3位）：無料・商用可だがクレジット必須で、「大規模な商用利用の場合は事前に連絡を」と明記されている。一般公開・商用販売を想定する本作では、採用前に規模の扱いを作曲者に確認するのが安全。
- **PeriTune**（火通常3位、闇通常2位、闇切札3位、土切札2位）：2026年2月以前の曲はCC BY 4.0でクレジット必須。2026年3月以降の曲は独自規約に変わっているため、採用曲の公開時期ごとに規約確認が必要。また公式に「一部の楽曲でYouTube Content IDの申し立てが発生している」と告知されているため、配信での申し立て対応（異議申し立て）の可能性を見込むこと。有償作品への同梱は、ファイルが直接抽出できない処置（暗号化等）が必要。禁止事項：Content ID登録、楽曲単体の転売・二次配布、「楽曲紹介」目的の動画利用、自作発言。
- **StockTune**（土通常1・3位）：AI生成曲で、規約は商用利用を認める一方、所有権の保証やContent ID免除の約束はなく「as is」の免責と指摘されている。商用ゲーム採用前に規約の最終確認を推奨。公式規約ページのURLは未確認。
- **AI生成曲全般**（StockTune、DURU-AI、フリーBGMライブラリ）：CC0やパブリックドメイン表示でも、第三者の権利や無保証の問題まで解消しない。採用時は取得日・配布表・ライセンス文・原音ハッシュを保存し、公開前に限定公開でContent ID検出を確認すること。
- **有料パック**（VeniceMenaceBakingCo $7.99、Celtic Fantasy Folk $14.99、Cairn Road $5.99、mazarelli $5.00）：いずれも買い切りで商用ゲーム利用可と明記。Celtic Fantasy FolkはEULA本文（Google Drive）が未確認のため、クレジット要否と加工可否は購入前にEULA確認が必要。
- **Incompetech**：Wikimedia Commons転載ではCC BY 3.0表記だが、現行のIncompetechはCC BY 4.0で配布されている。採用時は曲ページの表記を最終確認すること。
- **Hareno**（水切札1・2位）：加工可否の明記がないため、ループ編集を行う場合は作者への確認を推奨。
- **OpenTracks**（火切札3位）：無料アカウント登録が必要。作曲者コメントで、公式・商業コンテンツには有償ライセンス音源の採用が推奨されている（規約上の禁止ではない）。
- **CC BY系の表記**：採用時は作者、曲名、配布元、ライセンス名とリンク、変更内容をゲーム内と同梱文書に記載し、実況者にも概要欄用の表記を提供すること。音源にライセンス上の権利行使を妨げる追加制限を課さないこと。

## 費用

- 最有力構成：火切札 $7.99 ＋ 風切札 $14.99 ＝ **$22.98**（他の12曲は無料）。
- 無料のみの構成：**0円**（火切札＝Raw Strength、風切札＝Fiddle De Dee。風切札はBPMが指定から大きく外れる）。
- 任意の追加費用：Silverman Sound Pro License $30／曲、Patrick de Arteaga Pro License €13／曲（いずれもクレジット不要＋WAV入手）。

## 調査方法と限界

- 各候補の配布ページと公式利用規約を実際に開いて確認した（2026-12-15時点）。
- 初回調査では実行環境の接続制限により指定14サイトへ接続できず、GitHub上の作者配布分に限定されていた。追加調査でitch.io、PeriTune、OpenTracks、Incompetech、OpenGameArt、Silverman Sound、Patrick de Arteaga、StockTune等の公式ページを確認した。
- 魔王魂・甘茶の音楽工房・H/MIX GALLERY・MusMus・Free Music Archive・BOOTHでは、条件（指定ジャンル・BPM帯・商用可・ループ）に合致し公式情報で裏付けられる候補を確認できなかった。Pixabay Musicは検索で個別曲の公式情報を確認できなかったため候補に含めていない。
- Unity個別の認証（Unity Asset Store標準規約との適合等）は未確認。CC0・CC BY系は権利放棄と補完的ライセンスから、Unityへの組込み・販売・配布が可能と判断した。
- 音源形式：DURU-AIはMP3 320 kbps（WAV・OGG配布は未確認）。Vacuous BGMとVeniceMenaceBakingCoはWAV配布あり。PeriTuneはループ版MP3/OGG/M4Aあり。Patrick de ArteagaはOGG配布（ProでWAV）。QuantenBeatzとPonkilandはMP3とWAVの配布情報あり。
