
## Round3 サインオフ (C)
**条件付き承認**（どれも実装中に追記すれば済む軽微な点で、ブロッカーではない）
- §10: 登場時に対象を取る効果（F04 など）の対象は「カードを使うとき（支払いの前）に選び、対象がいなければ選択をスキップして不発」と明記する。§3 の「対象が決まってから支払う」・§14 の Targeting とつなげるため。
- §10: DestroyAtkLE（L05）の「有効な対象」は、X 以下の条件を満たすユニットだけと明記する（使用可否判定と CPU の対象方針に影響する）。
- §2 / §17: 手番の上限は本文が 100、§17 は「A 案」としているが、A の提案は 60 だった。100 で問題ないが、根拠の書き方を揃える。手番上限・アクション上限（30）に達したら、Sim では失敗として集計する（§16 の「上限到達 0」に両方を含める）。
- §5 / §16: seed に加えてアクション列のログを出力し、Core で再生できるようにすると、不具合の再現テストが書ける（推奨）。
- §18: 自動生成するクレジットには、作者・URL・改変の記載に加えて、ライセンス名と URI（https://creativecommons.org/licenses/by/3.0/）を必ず含める。T-DATA-04 で確認する。

## Round3 サインオフ (A)
**条件付き承認**（ゲームデザイン観点。Round2 で合意した点とは矛盾なし）
- 【条件】登場時の対象選択が強制か任意かが書かれていない。W06 激流の剣士（AnyOtherUnit）は、相手の場にユニットがいないと自分のユニットを戻すしかなくなる。§9「登場時」に「対象を取る登場時効果は、対象を選ばずに不発にしてもよい（対象選択でキャンセルすると不発になり、ユニットは場に残る）」を追記すること。CPU は §13 のとおり相手のユニットだけを狙い、いなければ不発にする。
- 確認: §8 と §10 の処理順（ダメージ → 吸収 → 破壊 → ライフ判定 → 破壊時）では、ライフ 0 と同時に守護天使が破壊されたとき、破壊時の回復より先に敗北が決まる。仕様どおりと理解して承認する（遊び方の文章でも矛盾しないようにする）。
- 軽微: 相手が何をチャージしたかは属性別チップでは分からないので、ログに「CPU: ◯◯をチャージ」を必ず出すことを §14 に一言書いておくとよい。
- 軽微: 回復の GameEvent には「実際に回復した量」（上限 20 で切り捨てた後の値）を入れる、を §14 のイベント再生に追記するとよい。
- その他（初期手札 6 枚、後攻 2 ドロー、支払いアルゴリズム、山札切れ、ライフ上限、タップ中の守護・反撃、カード 41 種、デッキ 4 種）は合意どおり反映されている。

## Round3 サインオフ (B)

**条件付き承認**（下記 1〜2 を実装時に満たすこと。3〜5 は軽微な補足）

1. **build.bat の書き方**: `start "" /wait` で Unity の終了を待ち、`%ERRORLEVEL%` を書き出す（バッチの中で exe を直接呼んでも通常は待つが、`start /wait` の方が確実で、終了コードも取れる）。注意点は 2 つ。(a) Unity のパスに日本語（インストール場所）があるため、**.bat は CP932（Shift_JIS）＋ CRLF で保存**する（コンテナで `iconv -f UTF-8 -t CP932` と改行変換をしてから転送する。UTF-8 のままだと cmd がパスを読めない）。(b) `echo 0> file` は「ハンドル 0 のリダイレクト」と解釈されてしまうので、`>file echo %EC%` の形で書く。推奨内容:
   ```bat
   @echo off
   setlocal
   set "UNITY=D:\Unity\インストール場所\2022.3.22f1\Editor\Unity.exe"
   set "ROOT=D:\CardGameWork"
   set "PROJ=%ROOT%\EnergyChargeDuel"
   set "LOG=%ROOT%\logs"
   if not exist "%LOG%" mkdir "%LOG%"
   del /q "%LOG%\build_exitcode.txt" "%LOG%\build_errors.txt" 2>nul
   if not exist "%UNITY%" (
     >"%LOG%\build_exitcode.txt" echo 9009
     echo Unity.exe が見つかりません: %UNITY%
     pause
     exit /b 9009
   )
   if exist "%PROJ%\Temp\UnityLockfile" echo 警告: プロジェクトがエディタで開かれている可能性があります
   >"%LOG%\build_status.txt" echo START %date% %time%
   start "" /wait "%UNITY%" -batchmode -nographics -quit -projectPath "%PROJ%" -executeMethod EnergyCharge.EditorTools.BuildScript.BuildWindows -logFile "%LOG%\build.log"
   set "EC=%ERRORLEVEL%"
   >"%LOG%\build_exitcode.txt" echo %EC%
   >>"%LOG%\build_status.txt" echo END %date% %time% EXIT=%EC%
   findstr /C:"error CS" /C:"Build Finished, Result" /C:"executeMethod" "%LOG%\build.log" >"%LOG%\build_errors.txt"
   echo 終了コード: %EC%（0 = 成功）。詳細は %LOG%\build.log
   pause
   exit /b %EC%
   ```
   最後の `pause` は、画面操作で結果をスクリーンショットするためのもの。autotest 用の `tools\run_autotest.bat` も同じ形で作る（`start "" /wait "%ROOT%\Build\EnergyChargeDuel.exe" -autotest -logFile "%LOG%\player.log"`。スクリーンショットを撮るので `-nographics` は付けない）。
2. **抜けている点（イラストの読み込み方式）**: §15 の EditorTools から CardArtPostprocessor が消えたが、代わりの方式が書かれていない。→「PNG は 2 の累乗サイズ（256 または 512）、`Resources.Load<Texture2D>` で読み込み、RawImage に表示する（Sprite にしない、TextureImporter の設定は不要）」と §14 か §18 に明記すること。
3. **ゲーム内クレジットの読み込み元**が書かれていない。→ コンテナ側で生成した `Assets/Resources/Credits.txt` を TextAsset として表示する（View で JSON を読まない）。OFL.txt と CREDITS.txt のコピー元は Assets の外（例: `D:\CardGameWork\docs\`）。
4. **軽微な点**: §2 の降参（ESC メニュー）と §14 の演出倍率に対応するクラス（EscMenu など）が §15 の一覧に無いので追加する。InteractionStateMachine を Core に置くのは、UnityEngine に依存しないので dotnet でテストでき、問題ない（UI 専用であることを名前空間 `EnergyCharge.Core.Interaction` などで分けると分かりやすい）。
5. 矛盾点: §17 の裁定（手番上限 100、1 ターンのアクション上限 30）と本文（§2・§6）は一致している。B の Round2 案（60 手番・50 アクション）から変わったが、どちらも安全装置なので異論はない。それ以外に矛盾は見当たらない。
