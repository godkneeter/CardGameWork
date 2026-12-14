# v0.8b 実装レビュー — B（Unity・C#・ファイル保存）

対象: `docs/reviews/v08b_impl.md` の変更（Core/SettingsCodec.cs、View/SettingsStore.cs、DeckStore.cs の WriteAtomic オーバーロードと UserFileCandidates、Screens.cs、BattleSetupScreen.cs、Bootstrap.cs の AutoTest、GameVersion.cs）。ソースは読んだだけで、変更していない。

## 判定: 承認（[必須] なし）
M-1〜M-6・R-1〜R-10 はすべて満たされている。Player AutoTest の条件 7（player.log の例外行）を壊す箇所も見つからなかった。

## 指摘への対応の確認
| 指摘 | 確認した箇所 | 結果 |
|---|---|---|
| M-1 読み込み済みフラグ・:76 より前で読む | SettingsStore.cs:22, 46-81（`loaded`）、Screens.cs `ShowBattleSetup` で `LoadSetupOnce()` を `SetupPlayer = playerKey` より前に呼ぶ。`FilePath` が `DeckStore.EnsureInit()` を呼ぶ（:36-43）。検証は `InitSelection` のまま | OK |
| M-2 bak なし・テスト用フラグを使わない | DeckStore `WriteAtomic(path, text, bakPath, useTestHooks)`。旧シグネチャは `(…, ChangeExtension(".bak"), true)` を呼ぶだけ。bak が null なら予備手順は Delete → Move。SettingsStore.cs:112 は `(path, …, null, false)` | OK（decks の S-1〜S-6 の挙動は同じ） |
| M-3 BOM・CRLF は読める | SettingsCodec.cs:96-105（厳密な UTF-8）、:118（`CreditsGenerator.Normalize`）。AutoTest「hand-written file with BOM and CRLF is restored」 | OK |
| M-4 例外を投げず 1 行の警告 | SettingsStore.cs:76-80, 117-121, 133-137（`型名 / メッセージ`、改行は空白に、起動 1 回につき 1 度）。`LogException`・`ToString` は使っていない。読めないファイルは `Debug.Log`（:63, 74） | OK。行頭が `[EnergyCharge]` なので `ExceptionLine`（PlayerAutoTest.cs:24）には当たらない |
| M-5 AutoTest の順序・後始末 | Bootstrap.cs:806-807（先頭で確認して消す）、:878-886（差は `+settings.txt` だけ、中身は文字列で完全一致）、:893（最後に消す）、:1013-1037（読み取り専用。`try … yield … finally` で属性を戻す。中身の不変は Windows だけ）、`ResetSettingsFile` は IsUnder を確かめ、属性を戻してから消す | OK |
| M-6・R-7 UserFileCandidates | DeckStore.cs：4 フォルダ（FallbackRoot を含む）× (decks.txt, settings.txt)、OrdinalIgnoreCase で重複を除く | OK |
| R-1〜R-3 | Codec は Core の純粋関数（dotnet V8b-01〜11）。書き戻しの規則と version≥2 で書かない（`CanSave`、SettingsStore.cs:103） | OK |
| R-4 書く位置・同じ値なら書かない | BattleSetupScreen.StartBattle で `ScreenRouter.StartBattle` が true の後だけ `SaveSetup`。`haveLast`（SettingsStore.cs:73, 105）。StartAuto・もう一度では書かない（AutoTest :84/:233/:448/:1203） | OK |
| R-5 tmp の後始末 | SettingsStore.cs:55-56 | OK |
| R-6 setup.cpu の表記 | 空 = ランダム、プリセット ID。`user:` や存在しない ID は InitSelection でランダムに落ちる（AutoTest のケース「CPU user deck」など） | OK |
| R-8 コメント | Screens.cs:22-23、BattleSetupScreen.cs:14 は直っている。SPEC §25・README はメインの担当で未着手 | 資料は残作業 |
| R-9 tsv の icon 列 | dotnet V8b-20 | OK |
| GameVersion | Number 1.3.1、Label v1.3 | OK |

想定する経路も追って確かめた: 一覧から最初に開く（`TakeRestoredPlayer` が消費されて誤った注記を出さない）、開始失敗時の `ShowStartFailure` → `LoadSetupOnce` は何もしない、壊れたファイルは `doc = new SettingsDoc()` で上書きされる、読み取り専用（Windows）では `File.Replace` が `UnauthorizedAccessException` を投げ、IOException の予備手順に入っても `File.Delete` で同じ例外になる。どちらでも外側の catch で tmp が消え、中身は変わらず、警告は 1 行。

## [推奨]
なし。

## [任意]
- O-1: 読み取り専用の項目の途中で AutoTest が止まる（watchdog・強制終了）と finally が走らず、読み取り専用の settings.txt が残ることがある。次回の起動時の `Directory.Delete(deckDir, true)`（Bootstrap.cs:75 付近）は Windows ではこれを消せずに黙って失敗し、:806「no settings.txt before the setup tests」が FAIL になる（誤検知だが原因が分かりにくい）。:75 の前に、配下のファイルの属性を Normal に戻す 1 行を足すとよい。
- O-2: `LoadSetupOnce` で例外になったとき（他のアプリが一時的にロックしていたなど。Broken とは別）は `doc = null` のまま進み、次の保存で新しい文書として上書きされるので、正しいファイルにあった知らないキーが消える。設定は失ってもよいという方針の範囲だが、気になるなら、その起動では保存しない（`CanSave` が false のときと同じ扱い）にできる。
- O-3: PC で確かめること（実装メモのとおり）: Unity の Mono で `File.Replace(tmp, path, null, true)` が通ること、Windows で読み取り専用の項目の警告がちょうど 1 行であること、report の「user files unchanged」の N（エディタで 6）。
