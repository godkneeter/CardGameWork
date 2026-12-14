# v0.7 Round2 — B（Unity・C#・ビルド）から A・C への相互レビュー

対象: v07_review_A.md、v07_review_C.md。自分の指摘は v07_review_B.md（以下 B）。

## 1. A への回答
- **必須-1 W8 と add_effect.md、enum 名の検出: 同意。** Rules.Describe の `default: return e.Kind.ToString()` を検出する検証は、Core だけで書ける。dotnet の単体テストにも入れれば、費用はほぼかからない。
- **必須-2 D4 make_card_art.py: 条件付きで同意。費用は中、リスクは「見た目の一致」にある。**
  - コンテナには rsvg-convert・ImageMagick・PIL があり、cairosvg は無い。手順は「SVG → rsvg-convert で 256px の白い PNG → PIL で着色」が現実的。
  - 優先して作るのは「manifest から CREDITS の 3 ファイルを生成する」部分（安くて、T5 の検証を単純にする）。描画の部分は次の段でよい。
  - 推奨-7 の「今の PNG と見た目が同じ」は、バイト一致や画素の完全一致では通らない（レンダラーが違うため）。合格の条件は「寸法が一致し、アルファの差の平均が 2% 以下、色相が属性色」程度にする。
  - SVG の取得はネットワークに依存する。取得した SVG は tools/dev/art_src/ に保存し、2 回目からはオフラインで動くようにする。
- 推奨-1 CpuWeights: 同意（B の Sim の切り出しと同じ時期にやるのが安い）。既定値を double の今の値のまま移せば、seed を固定した結果は変わらない。
- 推奨-3 と §5 の T4 の後回し: **同意。** T4 を v0.7b に回せば、zip（System.IO.Compression）の問題は次の段に回せる。
  ただし GameVersion と bundleVersion を反映する部分（B §5）は今回やる。
- §5 の D1 の後回し: **反対。** D2 は D1 が作る manifest（C X-1）を期待値とするので、D1 の「manifest と台帳」は v0.7a に必要。
  後回しにできるのは、outputs へのコピーを自動化する部分だけ。
- **必須-3 T2 の誤差幅と目標帯: 同意（費用は小）。** 判定は 3 段にする（OK: 95% 区間がすべて帯の中／注意: 境界をまたぐ／NG: すべて帯の外）。点の推定値だけで NG にすると、1 組 400 戦（約 ±4.9%）では誤判定が多い。区間の計算は Wilson 区間を勧める（0% や 100% に近いときも破綻しない）。
  再現情報のうち「カード定義のハッシュ」は、CardDatabase.All を ID 順に連結した文字列の SHA-256 にする（Mono と .NET で同じ値になる）。
- 推奨-5 カード単位の統計: 同意（費用は小〜中）。GameEvent.CardDrawn と CardPlayed を数えるだけ。Sim の本体に入れるなら、SimResult にフィールドを足すだけで済む。
- 必須-4・必須-5 資料: 同意（B の範囲外）。

## 2. C への回答
- V-1・V-2・V-4: 同意。V-1(b) は B §5 と同じ。V-3: 同意（A の D4 で CREDITS を生成するなら、生成器の単体テストに寄せられる）。
- V-6: 同意（B §5 と同じ）。判定の部分を Core.Validation にまとめ、IO は Editor と dotnet が渡す形にする。
- **P-1 T3 の合格条件 7 項目: 大筋で同意。ただし 2 点を直す。**
  - ⑦ player.log の `Exception` は、Unity が出す無害な行に当たって誤検出しうる。`Exception:` で始まる行と、AutoTestRunner が記録した `[Exception]` の行に絞る。
    除外する語のリストは release.md で管理する。
  - ⑥ スクショの一覧を AutoTest のコードから別に出すと、二重管理になる。AutoTest が report に `shot <name> <bytes>` を書き、T3 はその行と実ファイルを照合する。
  ①〜⑤ は、ExitCode とファイルの判定（B §3）に含まれるので、追加の費用はほぼない。
- P-2: 同意。ただし「report の開始時刻 > 起動時刻」は、DateTime.Now の文字列がカルチャによって書式が変わる。比べるのは、事前に消したうえでのファイルの mtime で十分。
- P-3: 同意（B §3 と同じ）。P-4: **同意。** summary をファイルに出すのは必須（Claude がダイアログを読めないため）。
- S-1: 同意。基準のファイルからは、所要時間（`... in N ms`）の行を除く。
  S-2: 実際のリスクは低い。確認したところ、Core と AI の HashSet は int だけで、string.GetHashCode を順序に使う箇所はない。Random(seed) は両方で同じアルゴリズム。
  それでも一致しなかったら、直す方針でよい。
- **R-1 入れるものリスト: 同意（B の除外方式より安全）。** R-2: 同意。
- **R-3 T4 で展開してから自動テスト: 必須からは外し、推奨とする。**
  1 回に数分かかって T3 とほぼ同じことを繰り返すうえ、展開には ExtractToDirectory（ZipFile。B §4 の参照の問題）が要る。代わりに「zip のエントリ一覧が入れるものリストと一致すること」と「manifest の sha256 の照合」を必須にする。展開と起動は release.md の手作業（または T4 のオプション）にする。T4 自体を v0.7b にするなら、論点ごと次の段に回る。
- **X-1〜X-4（D1・D2 の厳密化）: 同意。費用は小さく（Python で各 100 行程度）、事故を防ぐ効果は大きい。**
  X-3 の「uploads の該当フォルダを消してから読み戻す」と「バイト比較」は、B §7 の「1 回だけ待って読み直す」と組み合わせる。X-5・X-6 も同意。X-7 の「わざと古い内容を commit する」テストは、実ファイルではなく `tools/dev/_synctest/` の捨てファイルで行う。プロジェクトのファイルを壊すリスクを避けるため。
- M-1〜M-4: 同意。M-3 の「MenuItem の名前の照合」は、D3 で Editor/*.cs を grep するだけで実装できる。

## 3. 実装前の必須条件（B の最終リスト）
1. EnergyCharge.Sim: Console に依存しない API（SimConfig/SimResult、進捗・中断コールバック）とし、不変条件・ミラーの照合・PlayOne も移す。
   seed の振り方は今のままにする。v0.6 の基準の CSV と 1 行も違わないこと（S-1）。build_tests.sh に Sim を加える。
2. T2: 進捗バーは間引き、finally で消す。結果には再現情報・Wilson 区間・3 段の判定・終了理由の内訳・先攻と後攻の勝率を含める（A 必須-3）。
3. T3: 非ブロッキングで待つ（update でのポーリング、LockReloadAssemblies、SessionState の pid、Progress API）。
   タイムアウトはウォッチドッグより長く、パスは絶対パス、引数は bat と同じにする。BuildWindows を bool を返す本体と入口に分ける。合格条件は P-1（⑥⑦ は上の修正を入れる）。summary はファイルに出す。
4. T5: BuildFailedException で止める。判定は Core.Validation に置き、dotnet でも検証する（V-1〜V-4、enum 名の検出）。
   bundleVersion は ProjectSetup.Setup で反映し、ビルド前のチェックでは照合だけにする。
5. T4（今回やるなら）: ZipArchive と入れるものリストを使う。zip のエントリと sha256 を照合する。Unity でコンパイルできることを先に確かめる。
6. D1・D2: manifest を期待値にする（X-1）。台帳は一致した後にだけ更新する（X-2）。誤って合格しないようにする（X-3）。commit 前に照合して待つ（X-4）。テストは捨てファイルで行う（X-7）。
7. D3: Core・AI・Sim を netstandard2.1 だけでコンパイルする（R-1 の解消）。各段の OK/NG を出す。終了コードを集約する。古さの検出（M-3）を警告として出す。
8. D4: まず CREDITS を生成する部分を作る。描画は rsvg-convert と PIL で行い、合格は許容誤差で判定する。

## 判定
**条件付き承認。** 上の 8 項目を変更案に反映すれば、実装に進んでよい。
範囲は A の 2 段案に賛成する（T1 のウィンドウと T4 は v0.7b）。ただし D1 の manifest と台帳は v0.7a に残す。
