# v0.7b コードレビュー B（Unity・C#・エディタ API・zip）

対象: Editor/ReleasePackager.cs・CardCatalogWindow.cs・BuildTools.cs・PlayerAutoTest.cs・DevTools.cs、Sim/Tools/ReleaseRules.cs・CardCatalog.cs、Sim/BalanceSim.cs（PairSeed）、Core/Validation.cs（CardId）、View/Screens.cs（CreditsPanel）・Bootstrap.cs（CreditsTests）、dotnet/Tests/V07bTests.cs、tools/dev/check_all.sh
基準: PROPOSAL_v0.7b.md §9、docs/reviews/v07b_review_B.md、docs/reviews/v07b_impl.md
レビュアー: B　日付: 2026-12-02　ソースは変更していない。

## 確かめたこと
- `bash tools/dev/check_all.sh` を自分でも回した → **CHECK_ALL OK**（1・2 段の警告 0、単体テスト 160/0、cards.csv 一致、baseline v06 9200・v08 34600 試合が全行一致、6 段 OK）。
- PairSeed の固定値 6 件（V07bTests.cs:445〜450）を **Python で別に実装して検算** → 6 件とも一致（1468600111／1890997443／590504625／86262451／683807445／1866675425）。範囲: `1 + 0x7FFEFFFF + 65534 = 0x7FFFFFFE` で、int.MaxValue を越えない。
- docs/cards.csv: 先頭が BOM（EF BB BF）1 つ、108 行すべて CRLF、`art=no` は 0 行。

## 判定: **条件付き承認（[必須] 1 件）**
レビュー B の指摘はほぼすべて満たされている。残るのは、ビルドが失敗したときに `logs/last_build.txt` の古い GUID が残り、T4 の照合が**危険側**に通ってしまう穴が 1 つだけ（B2-1）。数行で直せる。直したら再レビューは不要で、PC での確認に進んでよい。

---

## [必須]

### B2-1 ビルドを始める前に last_build.txt を消す（BuildTools.cs `BuildWindowsCore`）
今は、成功したときに `WriteLastBuild(sum)` で上書きするだけで、失敗したときは**前のビルドの GUID がそのまま残る**。T3 合格（GUID A）の後に次のどれかが起きると、`last_build.txt`＝A、`summary.txt`＝PASS/A のままなので、T4 の前提（ReleaseRules.CheckPreconditions、ReleaseRules.cs:298〜317）を通ってしまい、**T3 で確かめていない Build_Unity6 の中身を zip にする**:
1. `BuildPipeline.BuildPlayer` が途中で失敗し、`_Data` の一部だけが書き換わった（Build Windows を単独で実行した場合）。
2. BuildPlayer は成功したが、`WriteLastBuild` が失敗した（`code = 1` で返るが、Build_Unity6 はすでに新しいビルド B）。B-T4-3 の想定（ビルドし直したら必ず不一致になる）が崩れるのはこの場合がいちばんはっきりしている。
3. BuildPlayer は成功し、CopyCredits が途中で失敗した（CREDITS はコピー済みで licenses だけ失敗、など。LicensesMatch で止まることが多いが、保証はない）。

修正: `BuildWindowsCore` の `try` の先頭（`ProjectSetup.Setup()` の前）で `LastBuildGuid = null;` とし、`File.Delete(LastBuildPath)`（あれば）を行う。消せなかったらビルドしない（`error = "logs/last_build.txt を消せません"` で false を返す）。こうすると「last_build.txt がある ⇔ 最後のビルドが最後まで成功した」が成り立つ。PlayerAutoTest.cs:74 で `KeyGuid` を先に消しているのと同じ考え方。dotnet のテストは不要（純粋関数の側は変わらない）。PC の確認項目 5（§9.7「前提 NG」）に「Build Windows を失敗させた後（例: 検証エラーを 1 つ入れる）も T4 が止まる」を足すとよい。

---

## [推奨]

- **B2-2 どの深さにも当てる除外のうち、`crash*`・`logs`・`*.old` を許可フォルダの中にまで当てない。** ReleaseRules.cs:128・130 の `crash*`（フォルダにもファイルにも）・`logs`・`*.old`・`*.tmp` は、`EnergyChargeDuel_Data/`・`MonoBleedingEdge/`・`D3D12/` の中にも当たる。今の実物（fixture 139 件）には当たるものが無い。しかし将来の Unity が `MonoBleedingEdge/.../crash…` のような名前の**必要なファイル**を出すと、黙って外れた（ダイアログに出るのは先頭 8 件だけ、ReleasePackager.cs:264）zip ができる。fail-closed の方針に合わせ、次のどちらかにする: (a) `*.pdb`・`*_DoNotShip`・`*_BackUpThisFolder…` 以外の除外は直下と `UserDecks*` の下だけに当てる。(b) 許可フォルダの中で `*.pdb` 以外の除外に当たったら Unknown 扱いにして止める。dotnet に「`MonoBleedingEdge/x/crashreport.dll` は除外されない（または止まる）」のテストを足す。
- **B2-3 Unity の互換プロファイルでのコンパイルは PC が正本。** check_all の 2 段は net8.0 の参照のままで、netstandard2.1 だけのコンパイルは実装者のスタブでしか確かめていない（impl.md「結果」）。私も Editor 全体を netstandard2.1＋refs6 でコンパイルしようとしたが、refs6 が mscorlib を参照しているので組めなかった。ReleasePackager.cs が使っている API（ZipArchive・ZipArchiveMode・CreateEntry(name, CompressionLevel)・LastWriteTime・SHA256.Create・TransformBlock/TransformFinalBlock・BitConverter・File.Move）はどれも netstandard2.0 にある。それでも、PC で最初に **Console のコンパイルエラー 0** を確かめ、出たら `Assets/csc.rsp` で対処する、と HANDOFF に書いておく。
- **B2-4 `CreditsTests` で `CreditsPanel.Last` を開く前に捨てる。** Bootstrap.cs の `credBtn.onClick.Invoke()` の直前に `CreditsPanel.Last` を null にできるようにする（例: `CreditsPanel.ResetLast()`）。今のままでも、古い Handle は Root が破棄済み（Unity の null 判定で `IsOpen` が false）なので誤って合格することは無い。ただ、エディタで Enter Play Mode Options（ドメインリロードなし）を使うと static が残るので、明示的に捨てた方が読みやすい。
- **B2-5 BalanceSimWindow の OnGUI がたびたびマイデッキを読む件**（DevTools.cs の `Candidates()` → `DeckStore.PeekUserDecks()`）は、impl.md のとおり今回は未対応。次の版の課題として HANDOFF に残す。

## [任意]
- B2-6 名前の重複: タイトルのボタンも、モーダルのパネル（`HowToPanel.Modal(parent, "Credits", …)`）も `Credits` という名前。CreditsTests の最後の `FindInCurrent("Credits") != null` は、パネルが閉じた後なのでボタンに当たって正しく動く。ただ、検索の順に頼っているので、ボタンを `CreditsButton` にするか、パネル名を `CreditsPanel` にすると読み違いが無くなる。
- B2-7 `font.HasCharacter(c)` を `char` ごとに呼んでいるため、サロゲートペア（絵文字など）があると失敗扱いになる。今の Credits.txt には無い。入れることになったら `char.IsSurrogate` を飛ばすか、コードポイント単位に直す。
- B2-8 ReleasePackager.cs:171 `entry.LastWriteTime` の setter は、1980〜2107 年の外の日時で ArgumentOutOfRangeException になる（外側の catch で「失敗」として止まるので安全側）。気になるなら範囲に収めてから代入する。
- B2-9 `CardCatalogWindow.BuildRoot` の `all.IndexOf(r)`（O(n²)、107 枚で問題なし）。カードが数百枚を超えたら、行の添字を CardCatalogRow に持たせる。

---

## レビュー B の指摘への対応の確認
| 指摘 | 結果 | 根拠 |
|---|---|---|
| B-T4-1 D3D12・UnityCrashHandler64.exe | OK | ReleaseRules.cs:125〜126（許可）・221（必須）。`*.exe` の規則は無い |
| B-T4-2 3 値・除外優先・大文字小文字・fail-closed | OK（B2-2 は改善案） | Classify（145〜168）、ExcludeRuleOf（179〜189）、Glob は ToUpperInvariant、ReleasePackager.cs:121〜126 で Unknown なら止める。fixture は実物の 139 件 |
| B-T4-3 GUID で照合・時刻は比べない | **一部 NG → B2-1** | WriteLastBuild・PlayerAutoTest の `build:` 行・CheckPreconditions は正しい。失敗したビルドの後に古い GUID が残る |
| B-T4-4 `/` 区切り・CreateFromDirectory を使わない | OK | EntryName（330〜335）、読み直しで `\` とトップフォルダの外を検出（ReleasePackager.cs:193〜194） |
| B-T4-5 RunAndLog・CREDITS/licenses のバイト一致 | OK | ReleasePackager.cs:93・102〜103、読み直しで正本の SHA-256 とも照合（215〜219） |
| B-T4-6 netstandard2.1 | OK（PC での確認待ち → B2-3） | 使っている API はどれも netstandard2.0 にある。Hex は BitConverter、SHA256.Create |
| B-T4-7 tmp → 検証 → 改名・`_2` | OK | 151〜155（CreateNew）・232（Move）・287（失敗したら zip・manifest も消す）、UniqueBaseName は zip と manifest の両方を見る |
| B-T4-8 README は zip に直接書く、バイト列はそのまま | OK | 137〜143・176〜178。UTF8Encoding(false).GetString は BOM を U+FEFF として残すので、GetBytes で元のバイト列に戻る |
| B-T4-9 実行中ガード・キャンセル可能な進捗・ClearProgressBar | OK | 82〜83・166〜167・285 |
| B-T4-10 置き場所 | 採らない判断を了承 | §9.1（Sim/Tools）。プレイヤーに入るが呼ばれない |
| B-T1-1 TreeView\<int\> | OK | CardCatalogWindow.cs:23・211〜323、MultiColumnHeaderState の Overwrite パターン（51〜53）。check_all の 2 段で警告 0 |
| B-T1-2 CSV のバイト列 | OK | CardCatalog.cs:55〜56（BOM・CRLF 固定）、Invariant（153〜156）、CsvCell（183〜190）、行は CardDatabase.All の順。書き込みは UTF8Encoding(false)（窓 116、Tests 29） |
| B-T1-3 CardId | OK | Validation.cs:15・194〜195・274〜。窓は CardId で赤くする（RunValidation） |
| B-T1-4 入力を文字列・一覧で | OK | Build(cards, decks, tsv, files)。窓は CollectInput を使い、dotnet も同じく .meta を除く |
| B-T1-5 書き出し先 | OK | logs/cards.csv、docs と一致するかを表示（窓 110〜130） |
| B-T1-6 集計は OnEnable・再読み込みだけ、検証は delayCall、256px まで | OK | 48〜77・167・192〜196 |
| B-AT-1 Handle・タイトルのボタンから開く | OK | Screens.cs の CreditsPanel.Handle/Last、Bootstrap の `onClick.Invoke()`（01_title の直後） |
| B-AT-2 作者名を直書きしない | OK | アイコンの行の作者 ⊂ `Icons made by` の行（自己整合）、本文 == Resources/Credits.txt、CC BY 3.0・M PLUS・OFL・M+ の著作権の行 |
| B-AT-3 末尾の判定・スクショ 2 枚 | OK | ForceRebuildLayoutImmediate＋1 フレーム、content > viewport、`verticalNormalizedPosition = 0` の後に anchoredPosition.y ≈ content − viewport（±1px）、最後の行が Viewport の内側（TextGenerator.lines の topY を pixelsPerUnit で割ってローカル座標にする計算は正しい）、characterCountVisible、HasCharacter。23_credits_top・24_credits_end、22 番の重複を 25 に直した |
| B-S-1 string.GetHashCode を使わない・固定値 | OK | BalanceSim.cs:109〜135、検算一致 |

## 要約
- [必須] 1 件: **B2-1** ビルドを始める前に `logs/last_build.txt` を消す（失敗したビルドや、ビルドの記録の書き込みに失敗した後に、古い GUID で T4 が通ってしまう）。
- [推奨] 4 件: B2-2 許可フォルダの中に除外を広く当てない／B2-3 PC で最初にコンパイルエラー 0 を確かめる／B2-4 CreditsPanel.Last を開く前に捨てる／B2-5 BalanceSimWindow の OnGUI の I/O（持ち越し）。
- [任意] 4 件（B2-6〜9）。
