# v0.7b 変更案レビュー B（Unity・C#・エディタ API・zip）

対象: docs/PROPOSAL_v0.7b.md（§1 T4、§2 T1、§5 AutoTest を重点に、§4・§6 は API の観点だけ）
レビュアー: B　日付: 2026-12-02
見たもの: Assets/Editor/（BuildTools.cs・DevTools.cs・PlayerAutoTest.cs・EnergyCharge.EditorTools.asmdef）、Scripts/*/*.asmdef、Core/Validation.cs、Sim/SimReport.cs、View/Bootstrap.cs・Screens.cs・DeckStore.cs、docs/checklists/release.md、tools/dev/sync_common.py・check_all.sh・check_docs.py、dotnet/build_tests.sh、PROPOSAL_v0.7.md。
**PC の実物**も読むだけで確認した: `D:\CardGameWork\Build_Unity6\`（直下・`D3D12\`・`EnergyChargeDuel_Data\`・`Managed\`）と `D:\CardGameWork\logs\autotest_player\`。
コンテナでのコンパイル確認: refs6（Unity 6000.3）で TreeView・SearchField・MultiColumnHeader・BuildSummary.guid、netstandard2.1 だけで ZipArchive／ZipFile／SHA256 を試した（結果は本文）。

## 判定: **条件付き承認**
方針（選別規則を純粋関数にして dotnet でテスト、zip を読み直して manifest と照合、CSV を共通関数で生成して check_all で古さを検出）は妥当。ただし、Build_Unity6 の実物と案の「入れるもの」が合っていない点、「ビルドより新しい」の判定が実物の更新日時では成り立たない点、Unity 6.3 で TreeView が非推奨（check_all が NG になる）点など、実装前に案を直すべき [必須] が 8 件ある。直せば再レビューなしで実装に進んでよい（実装後のコードレビューで確認する）。

---

## 1. T4 配布パッケージ

### Build_Unity6 の実際の中身（2026-12-02 時点、PC で確認）
```
Build_Unity6\
  CREDITS.txt                (mtime 1796141760…)   ← BuildTools.CopyCredits がコピー
  D3D12\D3D12Core.dll        (4.7 MB)              ← 案にも release.md にも無い
  EnergyChargeDuel.exe       (mtime 1796084013…)   ← 最初のビルドのまま（差分ビルドで更新されない）
  EnergyChargeDuel_Data\     (中身は 1796142050… = 最新ビルド)
     Managed\*.dll と *.pdb  ← 非開発ビルドでも .pdb が 40 個以上ある
  licenses\
  MonoBleedingEdge\
  UnityCrashHandler64.exe    ← 案の「exe」が何を指すか不明。release.md §5 には無い
  UnityPlayer.dll
```
（今は `UserDecks\` は無いが、README.md:16・DeckStore.cs:51 のとおり、ビルド版で遊べばここにできる。`*_BurstDebugInformation_DoNotShip` も今は無い。）
summary.txt の更新は 1796142151…、Data の更新は 1796142050… で、exe（1796084013…）だけ約 16 時間古い。

### [必須]
- **B-T4-1 入れるものを実物に合わせる。** `D3D12/`（D3D12Core.dll。DX12 で起動するのに要る）と `UnityCrashHandler64.exe` を入れるものに足す。「exe」は `EnergyChargeDuel.exe` と `UnityCrashHandler64.exe` の 2 つと明記する（`*.exe` にはしない）。release.md §5（27〜40 行）も同じ表に直す。check_docs.py の SKIP_NAMES（22〜23 行）に UnityCrashHandler64.exe があり、作者側はこれを知っていたはずなので、表の書き漏れと思われる。
- **B-T4-2 選別は「許可リスト＋除外リスト＋どちらにも当たらないものはエラー」にする（fail-closed）。** 案は「入れるもの」「外すもの」を両方書いているが、どちらにも当たらないファイル（例: 将来のビルドで増えるフォルダ、`crash_*.dmp`、ユーザーが置いたファイル）をどう扱うかが無い。ReleaseRules は `Include / Exclude / Unknown` の 3 値を返し、Unknown が 1 つでもあれば zip を作らずに一覧をダイアログに出す。あわせて規則を明記する:
  - **除外が許可より優先。** `EnergyChargeDuel_Data/**` を入れるとき、`EnergyChargeDuel_Data/Managed/*.pdb` は除外に当たるので外す（上の実物どおり、pdb は Data の中にある）。Mono のプレイヤーは .pdb が無くても動く（スタックトレースの行番号が出なくなるだけ）。
  - パスは `/` 区切りの相対パスで受け、**大文字小文字を区別しない**（`StringComparison.OrdinalIgnoreCase`。Windows のファイル名に合わせる）。
  - 除外の追加: `*.tmp`、`*.old`、`.probe`（DeckStore.cs:150 が作る）、`*_BackUpThisFolder_ButDontShipItWithYourGame/`（IL2CPP に変えたとき用）。
  - dotnet テスト: 上の実物の一覧（pdb 入り）を入力にしたケース、`UserDecks/decks.txt`・`UserDecks/.probe`・`settings.txt` が入らないケース、Unknown で止まるケース、大文字小文字違いのケース。
- **B-T4-3 「summary がビルドより新しい」を exe の更新日時で判定しない。** 上の実物のとおり差分ビルドでは exe の日時が変わらず（release.md:19 にも記載）、`CopyCredits` は `File.Copy`（BuildTools.cs:120〜126）なので CREDITS.txt にはコピー元（docs）の日時が残る。Build_Unity6 のどのファイルの日時も「ビルドした時刻」にならない。exe の日時と比べると、**T3 の後に Build Windows をやり直しても OK になる**（危険側に外れる）。対策:
  - `BuildScript.BuildWindowsCore`（BuildTools.cs:78〜111）で成功したとき（97 行の後）に `logs/last_build.txt` を書く: `report.summary.guid`・`report.summary.buildEndedAt`（UTC、"o" 形式）・GameVersion.Number。Build_Unity6 の中には書かない（配布物に紛れるため）。`BuildSummary.guid` と `buildEndedAt` は refs6 でコンパイルできることを確認した。
  - `PlayerAutoTest.Run` はビルド直後にこの guid を覚え、`Finish`（PlayerAutoTest.cs:237〜261）で summary.txt に `build: <guid>` の行を足す。
  - T4 は「summary の 1 行目が `Player AutoTest PASS`」「`version:` が GameVersion.Number」「`build:` の guid が last_build.txt と一致」の 3 つを見る。時刻の比較はしない（summary の `time:` はローカル時刻の文字列で、比較に向かない）。build.bat から作ったビルドも `BuildWindowsCore` を通るので、同じ仕組みで扱える。
- **B-T4-4 zip の中のパスは必ず `/` 区切りにする。** `ZipFileExtensions.CreateEntryFromFile(archive, file, entryName, CompressionLevel.Optimal)` の entryName に `Path.Combine` の結果を渡すと、Windows では `\` がそのまま入り、7-Zip などで `EnergyChargeDuel_v1.3.1\EnergyChargeDuel_Data\...` という 1 つのファイル名になってしまう。`"EnergyChargeDuel_v" + ver + "/" + rel.Replace('\\', '/')` で組み立てる。manifest の相対パスも同じ表記にし、読み直しの照合も同じ表記で行う。`ZipFile.CreateFromDirectory` は選別ができないので使わない。
- **B-T4-5 前提チェックの検証は `ProjectValidation.RunAndLog()`（DevTools.cs:43）を使う。** `ProjectValidator.Run` を直接呼ぶと BUNDLE_VERSION（DevTools.cs:46〜47）が抜ける。加えて「`Build_Unity6/CREDITS.txt` と `docs/CREDITS.txt` がバイト単位で同じ」と「`licenses/*` も同じ」を前提に足す。案は CREDITS を docs の正本から入れるとしているが、ゲーム内のクレジット（Resources/Credits.txt）はビルドした時点の内容で焼き込まれている。docs をビルドの後に直した場合、正本から入れると「同梱の CREDITS.txt とゲーム内の表示が違う」配布物ができる。違っていたら NG にして「ビルドからやり直し」と出す。そのうえで入れるのは Build_Unity6 側のファイル（＝docs と同じもの）。

### [推奨]
- **B-T4-6 System.IO.Compression がエディタで使えるか。** `ZipArchive`・`ZipArchiveMode`・`ZipFile.OpenRead`・`ZipFileExtensions.CreateEntryFromFile`・`SHA256.Create()` は **netstandard 2.1 の netstandard.dll だけでコンパイルできる**ことをコンテナで確認した。Unity 6 の既定の API 互換レベル（.NET Standard 2.1）なら asmdef の追加参照は要らない。ProjectSettings.asset がコンテナに無く、PC の設定は確かめられていない。もし .NET Framework にしているなら `Assets/csc.rsp` に `-r:System.IO.Compression.dll -r:System.IO.Compression.FileSystem.dll` が要る。実装の最初に PC で 1 回コンパイルを確かめる（E の作業項目に入れる）。
  - 注意: check_all の 2 段目（check_all.sh:42〜47 → check_unity6.sh）は **net8.0 の参照**でコンパイルしているので、.NET 5 以降にしか無い API（`Convert.ToHexString`、`SHA256.HashData`、`ZipFile.CreateFromDirectory(…, Stream)` など）を使っても OK になり、Unity では通らない。T4 では `BitConverter.ToString(h).Replace("-", "").ToLowerInvariant()` と `SHA256.Create()` を使う。できれば check_all の 2 段目に「Editor を netstandard2.1＋refs6 でもコンパイル」を足す（D の担当）。
- **B-T4-7 書き出しは一時ファイル → 検証 → 改名。** `releases/<名前>.zip.tmp` に `FileMode.CreateNew` で書き、閉じてから `ZipFile.OpenRead` で読み直して照合する（件数・パス・サイズ・各エントリを `entry.Open()` で読んだ SHA-256・外すものが無い）。一致したら `File.Move` で本名にし、manifest は最後に書く。失敗したら tmp を消す。こうしないと、検証に失敗した zip が本名で残る。`_2` の付番は zip と manifest の両方が無い番号を探す（片方だけ残っているときに別の番号どうしで組にならないように）。
- **B-T4-8 README_PLAYER.txt は Build_Unity6 に書かず、zip のエントリに直接書く**（`archive.CreateEntry(...)` → `StreamWriter`）。`{VERSION}` を置き換えた後のバイト列で SHA-256 を取る。文字コードは docs の正本のバイト列をそのまま使い、置き換えだけ行う（BOM や改行を勝手に変えない）。
- **B-T4-9 実行中のガード。** `PlayerAutoTest.Running`（PlayerAutoTest.cs:38）が true のとき、または `EditorApplication.isPlayingOrWillChangePlaymode` のときは実行しない。圧縮は同期で数秒かかる（Data＋UnityPlayer.dll＋MonoBleedingEdge で数十 MB）ので、`EditorUtility.DisplayCancelableProgressBar` を `try/finally { EditorUtility.ClearProgressBar(); }` で囲む（DevTools.cs の BalanceSimWindow と同じ書き方）。
- **B-T4-10 置き場所（ReleaseRules・CardCatalog）。** 実物で確かめたとおり、`EnergyCharge.Sim.dll` も `EnergyCharge.Core.dll` も**プレイヤーに入っている**（Managed\ にある。asmdef に includePlatforms が無いため）。開発ツールだけで使うコードを Core・Sim に置くと配布物に入る。第一案として `Assets/Scripts/DevTools/EnergyCharge.DevTools.asmdef`（`includePlatforms: ["Editor"]`、`noEngineReferences: true`、参照は Core だけ）を新しく作り、ReleaseRules と CardCatalog を置く。dotnet 側はソースを find で集めているので、build_tests.sh:7 の find に `$SRC/DevTools` を、check_all の 1 段目（32〜34 行）と 2 段目に DevTools を足すだけで済む。EditorTools.asmdef の references に `EnergyCharge.DevTools` を足す。sync の SCOPE（sync_common.py:16）は `EnergyChargeDuel/Assets` を含むので変更不要。新しい asmdef がどうしても嫌なら、**Sim ではなく Core の Validation.cs の隣**に置く（CardCatalog は CreditsGenerator.ParseManifest・CardDatabase・DeckDefinitions・CardText しか使わず、AI に依存する Sim に置く理由が無い）。

### [任意]
- B-T4-11 `-executeMethod EnergyCharge.EditorTools.ReleasePackager.PackageBatch` を用意し、`Application.isBatchMode` ならダイアログを出さず終了コードを返す（BuildTools.cs:74 と同じ形）。
- B-T4-12 `releases/` は SCOPE の外で正しい。check_docs.py の SKIP_PREFIX に `releases` を足しておく（release.md で `releases/…` を書くと「パスが無い」警告になるため）。

---

## 2. T1 カードカタログと docs/cards.csv

### [必須]
- **B-T1-1 Unity 6.3 では非ジェネリックの `TreeView`／`TreeViewItem`／`TreeViewState` が `[Obsolete]`。** refs6 でコンパイルすると `warning CS0618: 'TreeView' is obsolete … use TreeView<int>` が出る。check_all の `clean()`（check_all.sh:27）は警告 1 行で NG にする。表は `UnityEditor.IMGUI.Controls.TreeView<int>`＋`TreeViewItem<int>`＋`TreeViewState<int>`＋`MultiColumnHeader`（`sortingChanged` で並べ替え）で作る。`SearchField`・`MultiColumnHeaderState`・`EditorGUI.DrawRect`（赤い行）は警告なしでコンパイルできることを確認した。
- **B-T1-2 CSV のバイト列を Windows（Mono）と Linux（.NET 8）で同じにする。** check_all で `cmp` するので、次のことを案に明記する:
  - 改行は固定の `"\r\n"`（Excel 向け）か `"\n"`（SimReport.cs に合わせる）にし、`Environment.NewLine`・`StringBuilder.AppendLine` は使わない（OS で変わる）。
  - BOM は ToCsv の先頭の `"\uFEFF"` だけで付ける。書き出しは `File.WriteAllText(path, csv, new UTF8Encoding(false))`（DevTools.cs の BalanceSimWindow と同じ。`Encoding.UTF8` で書くと BOM が 2 つ付く）。
  - 数値は `CultureInfo.InvariantCulture` で書く。
  - 行の順は `CardDatabase.All` の順か ID の Ordinal 順に固定する。名前で並べるなら `StringComparer.Ordinal` を使う（カルチャ依存の比較は Mono と .NET 8 の ICU で日本語の順が変わる）。エディタの表の並べ替えは表示だけで、CSV には影響させない。
  - 効果文に `,`・`"`・改行があるとき、RFC 4180 どおり `"…"` で囲み、`"` は `""` にする。dotnet で「改行と引用符を含む効果文」のテストを足す。
- **B-T1-3 「問題のある行を赤く」には ValidationIssue にカード ID が要る。** 今の `ValidationIssue`（Validation.cs:9〜19）は IsError・Code・Message だけで、カードとの対応はメッセージ文字列の中にしか無い。メッセージを解析して ID を取り出すのは壊れやすい。`public string CardId;`（省略可）を足し、CheckCards（220〜239 行）と絵・manifest の検査（262〜288 行）で埋める。既存の ToString と dotnet の照合は変わらない。

### [推奨]
- **B-T1-4 CardCatalog の入力は ProjectValidator と同じく「中身を文字列・一覧で渡す」形にする。** `CardCatalog.Build(IList<CardDefinition>, IList<DeckDefinition>, string artManifestTsv, IList<string> cardArtFiles)` → 行の一覧、`ToCsv(rows)`。エディタは `ProjectValidation.CollectInput()`（DevTools.cs:23）と同じやり方で集める（`.meta` を除く、ファイル名だけ）。こうすると、コンテナと PC で「絵の有無」の判定が同じ材料からになる。
- **B-T1-5 PC で書き出したときの扱い。** docs/ は SCOPE に入っていて、コンテナ → PC の一方向で転送する。エディタの「CSV に書き出し」で PC の docs/cards.csv を書き換えると、次の verify_sync で不一致になるか、転送で上書きされる。書き出し先は既定を `logs/cards.csv` にし、docs/cards.csv の正本はコンテナの `Tests.dll --catalog` で作る、と DEVELOPMENT.md に書く。または、エディタのボタンは「docs/cards.csv と同じか」の表示だけにする。
- **B-T1-6 EditorWindow の作り。**
  - 集計（採用枚数・採用デッキ数・manifest・絵の有無）は `OnEnable` と「再読み込み」ボタンのときだけ行い、`OnGUI` では行わない。既存の BalanceSimWindow は `OnGUI` のたびに `Candidates()` → `DeckStore.PeekUserDecks()`（DevTools.cs:106・116）でディスクを読んでいる。これは真似しない（ついでに直してもよい）。
  - 「検証」は `EditorApplication.delayCall` で OnGUI の外から実行する（DevTools.cs の 135 行と同じ）。
  - 絵は `AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Resources/CardArt/<key>.png")` で読み、`GUI.DrawTexture(rect, tex, ScaleMode.ScaleToFit)` で出す。CardArtPostprocessor が最大 256 に縮めているので、「大きく表示」は 256px までにとどまる（拡大するとぼやける）。そのことを案に書いておく。
  - 状態（検索文字列・絞り込み・並べ替え）は `[SerializeField] TreeViewState<int>`・`MultiColumnHeaderState` に持たせ、ドメインリロード後も残るようにする。

---

## 5. AutoTest にクレジット画面のスクショ

### [必須]
- **B-AT-1 `CreditsPanel.Show` が何も返さない（Screens.cs:295 が `void`）ので、AutoTest から本文・ScrollRect・閉じる処理に届かない。** 戻り値を `CreditsPanel.Handle`（`Text Body`・`ScrollRect Scroll`・`GameObject Root`）にする。開き方はタイトルの「クレジット」ボタン（Screens.cs:234、名前 `Credits`）の `onClick.Invoke()` にして、実際の導線を通す。置き場所は `01_title`（Bootstrap.cs:178）の直後、StorageTests より前（タイトルが出ている間）。最後に閉じ、パネルが消えたことを Expect する。
- **B-AT-2 作者 5 人の名前を AutoTest に直書きしない。** ビルド版には docs/art_manifest.tsv が入っていないので、名前を書くなら AutoTest の中に定数で持つことになり、絵の作者が増えるたびに AutoTest も直す必要がある（直し忘れは T3 の NG として出るが、正本が 2 つになる）。manifest と CREDITS の一致はビルド前の ProjectValidator（CREDITS_MANIFEST）が保証しているので、AutoTest では表示されている本文について次を確かめる: `Icons made by` の行がある／`CC BY 3.0`・`M PLUS`・`Copyright 2016 The M+ Project Authors.` がある／アイコンの行（`   - 作者 / …`。今は 115 行）の作者が全員 `Icons made by` の行に出ている（自己整合）／本文が `Resources.Load<TextAsset>("Credits").text` と同じ。
- **B-AT-3 「末尾まで行ける」を測れる条件にする。** 案はやり方が書かれていない。`Canvas.ForceUpdateCanvases()`＋`LayoutRebuilder.ForceRebuildLayoutImmediate(content)` の後、1 フレーム待つ（ContentSizeFitter は次のレイアウトで効く）。そのうえで次を確かめる:
  - (a) `content.rect.height > viewport.rect.height`（スクロールが要る長さ）
  - (b) `Scroll.verticalNormalizedPosition = 0` → 1 フレーム後に `content.anchoredPosition.y ≈ content.rect.height − viewport.rect.height`（誤差 1px）
  - (c) `Body.cachedTextGenerator.characterCountVisible` が本文の文字数（改行と空白を除く）に足りている。uGUI の Text は 1 メッシュ 65000 頂点が上限で、超えた分は黙って描かれない。今は約 10 KB で余裕があるが、絵が増えると届く。
  - スクショは `23_credits_top` と `24_credits_end` の 2 枚にする（末尾が目で見えるように）。番号の 22 は既に 2 枚（22_injected_discard・22_setup_restore_fallback）で使われているので、新しい番号は重ねない。

### [推奨]
- B-AT-4 クレジットのモーダルは ModalStack に入っておらず、ESC で閉じない（HowTo も同じ）。v0.7b の範囲外でよいが、new_screen.md の「ESC」の項目の反例になるので、チェックリストに「既存の HowTo・Credits は未対応」と書くか、次の版の課題に回す。
- B-AT-5 release.md:25 の注記を外すのは、PC で T3 に合格し、24_credits_end.png を目で確認した後にする（CHANGELOG にその結果を書く）。

---

## その他（§4・§6、API の観点だけ）
- [必須] **B-S-1** PerPair の seed のハッシュで `string.GetHashCode()` を使わない。.NET Core（dotnet）では起動ごとにランダム化され、Mono とも値が違う。FNV-1a は `Encoding.UTF8.GetBytes(id)` のバイト列にかけ、`unchecked` の uint で計算し、区切り（例 0x00）を入れて `("ab","c")` と `("a","bc")` を区別する。テストに「既知の入力 → 既知の値」の固定値を 1 件入れ、Unity と dotnet で同じ値になることを保証する。
- [推奨] B-S-2 ConditionHash に SeedMode を含めるとき、Sequential の値は今のハッシュと変わらないようにする（既定のときは何も足さない）。こうしないと過去の balance_*.csv と比べられなくなる。
- [推奨] B-R-1 §6 の ProjectValidator の警告「README_PLAYER.txt がある」は足してよい（`ValidationInput.ReadmePlayer`（string）を足す。中身に `{VERSION}` があることも警告で見る）。T4 では、無ければエラーとして止める。

---

## 要約（[必須] の一覧）
| ID | 内容 |
|---|---|
| B-T4-1 | 入れるものに `D3D12/`・`UnityCrashHandler64.exe` を足す（実物にある）。release.md §5 も直す |
| B-T4-2 | 選別は Include/Exclude/Unknown の 3 値。Unknown なら止める。除外が優先（`_Data/Managed/*.pdb`）、大文字小文字を区別しない |
| B-T4-3 | 「ビルドより新しい」は日時で比べず、BuildSummary.guid を last_build.txt と summary.txt に書いて照合する |
| B-T4-4 | zip のエントリ名は `/` 区切り。CreateFromDirectory は使わない |
| B-T4-5 | 検証は RunAndLog を使う。Build の CREDITS・licenses が docs と同じことを前提に足す |
| B-T1-1 | TreeView は `TreeView<int>` 系を使う（6.3 で非ジェネリックは Obsolete → check_all NG） |
| B-T1-2 | CSV: 改行固定・BOM 1 つ・Invariant・Ordinal の順・RFC 4180 の引用 |
| B-T1-3 | ValidationIssue に CardId を足す |
| B-AT-1〜3 | CreditsPanel.Show が handle を返す／作者名を直書きしない／末尾の判定を数値で決め、スクショは 2 枚 |
| B-S-1 | seed のハッシュに string.GetHashCode を使わない。固定値のテストを入れる |
