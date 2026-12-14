# v0.6 実装コードレビュー — B（Unity／C# 設計）

対象: Core/DeckRules.cs, Core/UserDeck.cs, Core/DeckSpec.cs, View/DeckStore.cs, View/ModalStack.cs, View/DeckListScreen.cs, View/DeckEditScreen.cs, View/Screens.cs, View/BattleScreen.cs（Create・MainLoop・Restart）, View/Bootstrap.cs（AutoTest）, View/UIFactory.cs（追加分）
確定仕様: docs/PROPOSAL_v0.6.md §9
（ソースは変更していません。dotnet/out/ はテスト実行のため build_tests.sh で再ビルドしました。）

判定: **条件付き承認**（[必須] 5 点を直せばマージ可。いずれも数行〜十数行の修正）

---

## 0. 確かめたこと

| 項目 | 結果 |
|---|---|
| dotnet 単体テスト（build_tests.sh → out/Tests.dll） | **80 件すべて成功**（v0.6 追加: DR-01〜10、CD-01〜09、NM-01〜03、UD-01、DS-01〜02） |
| 既存シミュレーション | 6,400 試合 / 9.6 秒、SIM PASS |
| 極端デッキ・ランダムデッキのシミュレーション | DECK SIM PASS（ランダム 200 デッキ × 5 戦: 平均 16.2 手番、最大 40、DeckOut 2） |
| **.NET Standard 2.1 の参照**で Core+AI をコンパイル | エラー 0（`File.Move(…, bool)` などの .NET Core 専用 API は使っていない） |
| **.NET Standard 2.1 ＋ Unity 6 の参照 DLL**で View をコンパイル（プレイヤー用と UNITY_EDITOR 定義の両方） | エラー 0・警告 0 |

補足: /home/claude/harness/check_unity6.sh は、中で **net8 の参照**を使っている（`NS=` は定義されているだけで使われていない）。そのため、B-22 の意図だった「.NET Standard 2.1 にない API の検出」はこのスクリプトではできない。今回は手元で netstandard2.1 の参照（`/usr/lib/dotnet/packs/NETStandard.Library.Ref/2.1.0/ref/netstandard2.1/*.dll` を全部）に差し替えて確認し、問題なかった。→ [推奨] R-1。

---

## 1. Round1 の必須項目（B-1〜B-23）の充足状況

| ID | 状態 | 根拠 |
|---|---|---|
| B-1 Codec | ✅ | UserDeck.cs 84–103 行目（Encode）、116–238 行目（Decode）。タブ区切り・BOM（121 行目）・CRLF（288 行目）・Invariant・枚数の規則（209–215 行目）・重複の合算と id の振り直し・知らない行の無視・新しい版の ReadOnly。テストは CD-01〜09。※ヘッダの欄数については [推奨] R-5 |
| B-2 enum の結果 | ✅ | DeckRules.cs 7・46 行目。判定順は 204–207 行目 |
| B-3 DeckSpec のスナップショットと正規化 | ✅ | DeckSpec.cs 43–55 行目（Make でコピーして CanonicalOrder で並べる）。DS-01・DS-02 |
| B-4 読めないファイルを上書きしない | ⚠️ **一部欠け** | 退避（DeckStore.cs 183 行目）と ReadOnly（188 行目）はある。ただし「bak から復元できる状態で、ユーザーが『あとで』を選んで保存する」と、**正常な bak が失われる** → [必須] M-1 |
| B-5 原子的な書き込み | ✅ | DeckStore.cs 260–293 行目。BOM なし・Flush(true)・Move／Replace・予備手順・リトライ（252–257 行目） |
| B-6 保存先の決定と AutoTest の切り替え | ✅（安全策を 1 点追加） | Probe（109–120 行目）、Bootstrap.cs 63–71 行目。※ -shotdir 次第でユーザーのフォルダを消すおそれ → [必須] M-2 |
| B-9 名前 | ✅ | UserDeck.cs 330–381 行目。NM-01〜03 |
| B-10 ESC | ✅ | ModalStack.cs 51–64 行目。1 フレームの猶予（55 行目）と、作られたフレームでは反応しない処理（56 行目）がある |
| B-11 未保存 | ✅ | DeckEditScreen.cs 66–73 行目（スナップショット比較）、573–580 行目（関門）、105–113 行目（wantsToQuit） |
| B-12 リッチテキスト | ✅ | 一覧 285・293 行目、詳細 185 行目、ログ BattleScreen.cs 258 行目（SafeText）、確認ダイアログ ModalStack.cs 109 行目、リザルト Screens.cs 302 行目 |
| B-13 InputField | ✅ | UIFactory.cs 276–292 行目（制御文字は onValidateInput で拒否。IME の確定や貼り付けも Append を通るので弾かれる） |
| B-14 グリッドの性能 | ✅（右側リストは未対応） | 生成は 1 回（DeckEditScreen.cs 160 行目）、出し入れは SetActive と手動配置（361–382 行目）、入れ子の Canvas（152 行目 → UIFactory.cs 307–312 行目）。右側リストはクリックごとに作り直している → [推奨] R-2 |
| B-15 右クリック・Navigation | ✅ | DeckEditScreen.cs 205–210 行目、UIFactory.cs 202 行目。Navigation.None にすると Selectable.OnPointerDown が選択しなくなるので、Enter／Space で同じボタンがもう一度押されることはない。InputField は自分で選択するので、入力には影響しない |
| B-16 Clear | ✅ | UIFactory.cs 248–257 行目（SetActive(false) → SetParent(null) → Destroy） |
| B-17 レイアウト | ⚠️ | 5 列＋固定パネルの配置は仕様どおり。ただし**文字のはみ出しによる重なりが 3 か所ある** → [必須] M-3・M-4 |
| B-18 BattleScreen の DeckSpec 化 | ✅ | BattleScreen.cs 77–96 行目（入口の検証で null を返す）、253 行目（コピー）、305–318 行目。Screens.cs 75–91 行目 |
| B-20 ウォッチドッグ | ✅ | Bootstrap.cs 123 行目（1200 秒）、1 戦の上限 240 秒（171・389 行目） |
| B-22 Unity でのコンパイル | ✅（手元で確認） | §0。スクリプト側の参照は [推奨] R-1 |
| B-23 実ファイルの保存テスト | ✅ | Bootstrap.cs 237–319 行目（S-0〜S-6、壊れたファイル、BOM、日本語名）、220–227 行目（ユーザーファイルが変わっていないことの確認） |

---

## 2. [必須]

### M-1 bak から復元できる状態で保存すると、正常な bak が失われる（データ消失）
**根拠**
- DeckStore.cs 178–190 行目: decks.txt が読めない場合、`Evacuate`（コピー）してから `Decks = 空`、`BakRestoreAvailable = true` にする。このとき `backupBeforeSave` は立たない（return が先に来る）。
- DeckListScreen.cs 345–354 行目: 復元を提案するダイアログで「あとで」を選べる。
- そのあと新規作成 → 保存すると、DeckStore.cs 276 行目の `File.Replace(tmp, path, bak)` で、**壊れた decks.txt が decks.bak に移り、元の正常な bak は上書きされる**。退避ファイル（decks.broken-*.txt）の中身は壊れたファイルなので、**正常なデータがどこにも残らない**。これは Round1 の B-4 で指摘した経路そのもの。予備手順（281 行目の `File.Copy(path, bak, true)`）でも同じことが起きる。
- 似た経路がもう 1 つある。decks.txt が無く bak だけがある状態で「あとで」→ 保存（Move なので bak は残る）→ もう一度一覧を開くと、`BakRestoreAvailable` がセッション中ずっと true のままなので、再び復元を提案する（Load でしかリセットされない。127 行目）。ここで「復元する」を選ぶと、新しく作ったデッキは bak 側へ押し出され、その次の保存で消える。

**修正案**（DeckStore.cs）
```csharp
// Save() の冒頭、backupBeforeSave の処理の直後に追加
if (BakRestoreAvailable) {
    string keep = PreserveBak();   // decks.bak を decks.bak-keep-yyyyMMdd-HHmmss.txt にコピー（失敗したら保存を中止して例外）
    BakRestoreAvailable = false;   // 一度保存したら、以後は復元を提案しない
    Notices.Add("以前のバックアップを " + keep + " に保存しました。");
}
```
- 「あとで」を選んだときも、そのセッションでは二度と提案しないようにする（DeckListScreen.cs 353 行目の「あとで」の Action で `DeckStore.DeclineBakRestore()` を呼ぶなど）。
- AutoTest に 1 ケース追加する: 壊れたファイル → 復元しない → Upsert →「bak-keep が存在し、その中身が元の bak と一致する」ことを確認する。

### M-2 AutoTest の起動時に、`-shotdir` の値によってはユーザーの UserDecks を削除してしまう
**根拠**: Bootstrap.cs 67–68 行目は `Path.Combine(ResolveShotDir(), "UserDecks")` を**無条件で `Directory.Delete(…, true)`** している。`-shotdir D:\CardGameWork\Build_Unity6`（exe の横）や `-shotdir D:\CardGameWork` のように渡し間違えると、**ユーザーの実際のデッキ（Build_Unity6\UserDecks や D:\CardGameWork\UserDecks）が消える**。run_autotest.bat は logs\autotest を渡すので、通常の運用では起きない。しかし、消したら戻らない操作なので、ガードを入れておくべき。
**修正案**:
```csharp
string full = Path.GetFullPath(deckDir).TrimEnd('\\', '/');
bool isUserDir = false;
foreach (var p in DeckStore.UserFileCandidates())
    if (string.Equals(Path.GetDirectoryName(Path.GetFullPath(p)).TrimEnd('\\','/'), full, StringComparison.OrdinalIgnoreCase)) isUserDir = true;
if (isUserDir) { Debug.LogError("[EnergyCharge] -shotdir がユーザーの保存先と同じです: " + full); Application.Quit(3); return; }
```
（併せて、テスト用の保存先を `<shotDir>/UserDecks_autotest` のような専用の名前にすると、なお安全。）

### M-3 編集画面で、文字が 2 行に折り返して下の要素に重なる（2 か所）
UIFactory.Text は `horizontalOverflow = Wrap`、`verticalOverflow = Overflow`（UIFactory.cs 174・176 行目）なので、幅を超えた文字は**下の行にはみ出して描かれる**。
1. **操作ガイド**（DeckEditScreen.cs 148–149 行目）: 約 62 文字 × 20pt ≒ 1,200px で、枠（幅 970・高さ 34）を超える。2 行目が y 256〜290 に描かれ、**プールの最上段のカード（y 260〜）に重なる**。
   → 文を「左クリック：追加　／　右クリック：1枚減らす（中央のボタンや右の［−］［＋］でも可）」程度（35 文字前後）に縮めるか、`resizeTextForBestFit`（最小 16）を付ける。
2. **枚数の見出し**（DeckEditScreen.cs 254–255・396 行目）: 40 枚のときの「40 / 40 枚　完成（対戦できます）」は 40pt で約 600〜660px あり、幅 550 を超えて 2 行目が countSub（y 60）と属性チップ（y 96〜）に重なる（推定。いちばん目にする状態で起きる）。
   → 文言を「40 / 40 枚　完成」にする（「対戦できます」は countSub か issueText に回す）か、フォントを 32 にする。

### M-4 統計パネルの集計行と、エラー・注意の文字が重なる（一覧と編集の両方）
**根拠**: DeckStatsPanel.Build（DeckListScreen.cs 22–61 行目）の集計行は `y + 56 + 120 + 38` から高さ 32。
- 編集画面: Build(rp, 20, 96, …) → 集計行は y 310〜342。issueText は y 330 から（DeckEditScreen.cs 262 行目）→ **12px 重なる**。
- 一覧画面: Build(…, 30, 126, …) → 集計行は y 340〜372。issueText は y 360 から（DeckListScreen.cs 192 行目）→ **12px 重なる**。
**修正案**: issueText の y を、編集画面では 346、一覧画面では 376 にする（下の要素の位置もそれに合わせて詰める）。あるいは DeckStatsPanel に `public float Bottom` を持たせ、呼び出し側でそれを基準に配置する（座標の二重管理をなくせる）。

### M-5 枚数バッジの文字が幅 120 で折り返す可能性
DeckEditScreen.cs 217・219・305 行目: 「デッキ 3 / 3」を 19pt で、幅 120・高さ 30 に入れている。全角 3 文字（約 57px）と半角 6 文字（約 60px）で約 117px になり、余白がほぼない。フォールバックフォントや Bold の字幅次第で 2 行目に落ち、高さ 30 の外（カードのルール文の上）に描かれる。→ 幅を 140 にするか、`bt.horizontalOverflow = HorizontalWrapMode.Overflow` にする（1 行で済む修正だが、M-3 と同じ種類の重なりなので必須に含めた）。

---

## 3. [推奨]

### R-1 check_unity6.sh の参照を netstandard2.1 にする
§0 のとおり、今のスクリプトは net8 の参照でコンパイルしているので、Unity に無い API を検出できない。`NS` のディレクトリの *.dll（mscorlib・netstandard の facade を含む）を `-r:` に入れ、net8 の参照は外す。手元ではこの構成で Core・AI・View（プレイヤー用と UNITY_EDITOR 定義の両方）が通ることを確認した。

### R-2 右側のデッキリストをクリックごとに作り直さない
DeckEditScreen.cs 406–430 行目: 追加・削除のたびに、最大 40 行 ×（Image・Button・Text×4・Outline×2 程度）を破棄して作り直している。名前の Text は bestFit（450 行目）。さらに `Canvas.ForceUpdateCanvases()`（428 行目）で、**全キャンバス**（52 枚のプールの入れ子 Canvas も含む）を強制的に更新している。Mono では連打したときに引っかかりと GC が出やすい。
- 行の配置は手動（Place）で、レイアウトグループを使っていない。content の sizeDelta を直接設定すれば `verticalNormalizedPosition` の setter が UpdateBounds するので、ForceUpdateCanvases は**不要**。消すだけで効果がある。
- できれば `Dictionary<string, Row>` で行を再利用し、枚数の Text だけ更新する。行が増減したときだけ、並び順に合わせて y を振り直す。
- スクロール位置は正規化値ではなく `listContent.anchoredPosition.y` を保存して戻す方が、行が増えたときに位置がずれない。

### R-3 wantsToQuit の確認ダイアログが重複する
DeckEditScreen.cs 105–113 行目: × を連打すると、そのたびに Confirm が積まれる。`if (quitDialog != null) return false;` で 1 つに抑える（Dialog を保存しておき、閉じたら null に戻す）。

### R-4 お知らせ（Notices）が消えずに毎回表示される
DeckStore.cs 39 行目のコメントには「画面に出したら ClearNotices」とあるが、どこからも呼ばれていない（grep で確認）。DeckListScreen.ShowLoadMessages（341–355 行目）は、一覧を開くたびに同じ「退避しました」などを出す。表示したら `ClearNotices()` を呼ぶか、残す方針なら「セッション中は常に表示する」とコメントを直す。

### R-5 ヘッダの欄数を `>= 2` で受け付ける（前方互換）
UserDeck.cs 136 行目は `head.Length != 2` を形式違いとしている。将来の版で `ECD-DECKS\t2\t<追加情報>` のように欄を足すと、「新しい版なので閲覧のみ（ReadOnly）」ではなく「壊れたファイル」と判定され、デッキが空の状態で表示される（退避はされるが、ユーザーには全部消えたように見える）。`head.Length < 2` だけをエラーにする。CD-07 にケースを 1 つ足す。

### R-6 30 個のときの「理由の表示」が無い（仕様 §9.3）
DeckListScreen.cs 264–266 行目は、ボタンを無効にするだけ（countText に「30 / 30 個」と出るだけ）。仕様の「30 個のときは作成を無効にし、理由を表示する」に合わせ、`battleReason` と同じ形式で「マイデッキは最大30個です。不要なデッキを削除してください」を新規作成ボタンの近く（または noticeText）に出す。ReadOnly のときも同様に理由を出す。

### R-7 AutoTest に未保存の確認と、未完成デッキの保存を足す
Round2 の条件 16 で必須にした C の手順 9（未保存のまま戻る → 3 択）と 10（39 枚で保存 → 一覧で「未完成」・対戦ボタン無効）が無い。§9.5 の文面では必須から外れているが、どちらも数行で書ける。
```csharp
edit.RequestLeave(() => {}); Expect(edit.Modals.Count == 1, "unsaved → confirm dialog");
edit.Modals.CloseAll();
edit.TrySave(); var l2 = ScreenRouter.ShowDeckList(deck.Id); Expect(!l2.BattleEnabled, "39-card deck: battle disabled");
```
（現状は Bootstrap.cs 372 行目の TryRemove の後に 39 枚の状態があるので、そこに入れられる。）

### R-8 ResultPanel の 2 ボタン版で、「もう一度」の文字が収まりきらない
Screens.cs 304・307 行目: 「もう一度（同じデッキ・同じ相手）」は全角 16 文字 × 24pt ≒ 384px で、幅 400（左右の余白を除くと 388）にぎりぎり。フォールバックフォントでは折り返す可能性がある。タイトルから始めたプリセット戦では従来どおり「もう一度（同じデッキ）」にするか、22pt にする。

---

## 4. [任意]

- **N-1** `DeckSpec.FromPreset` でカードを正規化して並べるので、プリセット戦でも同じ seed から v1.0 とは別の対局になる。また dotnet のシミュレーション（`decks[i].Cards` をそのまま渡している）とも並びが違う。再現性はゲーム内で一貫していれば足りるので実害はないが、Program.cs の RunSimulation も `DeckSpec.FromPreset(d).Cards` を使うようにすると、AutoTest とシミュレーションで seed の意味が揃う。
- **N-2** エディタの「Enter Play Mode Options」でドメインのリロードを無効にすると、`AutoTestRunner.Active`・`DeckStore.OverrideRoot`・`DeckStore.inited` が前回の再生から残る。その結果、通常のプレイでもテスト用の保存先に書き、終了確認も出なくなる。`[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]` で初期化しておくと安全（既存の `Bootstrap.created` も同じ問題を抱えているので、まとめて対応するとよい）。
- **N-3** DeckEditScreen.cs 535 行目は `DeckStore.Decks` を EnsureInit なしで参照している。画面は一覧からしか開かないので今は問題ないが、`DeckStore.Names()` を使えば null を気にしなくて済む。
- **N-4** DeckEditScreen.cs 538 行目は、ReadOnly や 30 個の判定（539–548 行目）より**前に** `nameBox.text` を書き換えている。保存に失敗しても名前欄が既定名に変わるので、判定の後に移す。
- **N-5** `ScreenRouter.StartBattle(string)` と旧 `BattleScreen.Create(…string…)` に未知の ID を渡すと、`DeckSpec.FromPreset(null)` が ArgumentNullException を投げる（Screens.cs 71 行目、BattleScreen.cs 73 行目）。従来も NRE だったので後退ではないが、`BattleBlockReason` の経路に乗せた方が一貫する。
- **N-6** コストカーブで、最大の棒（高さ 116）の上に出す数字が、属性チップの下端と約 8px 重なる（DeckListScreen.cs 54・89 行目）。目立たない程度だが、数字の位置を `Mathf.Min(…, top - 26)` などで上限を付けるとよい。
- **N-7** AutoTest の編集画面の構築時間の判定が「< 1500ms」（Bootstrap.cs 349 行目）で、Round1 の目安（300ms）より緩い。まずはレポートの実測値を見て、しきい値を締めること。
- **N-8** 名前検索の正規化（DeckEditScreen.cs 334–340 行目）は、カタカナからひらがなへの変換だけ。全角英数字と半角英数字は同一視しない（いまのカード名にはほぼ無いので、任意）。

---

## 5. バグの観点ごとのまとめ

- **null・例外**: DeckStore の公開 API は EnsureInit を通るので、Decks が null になる経路は ResetForTest の直後に限られる（N-3）。BattleScreen.Create は不正なデッキで null を返し、ScreenRouter.StartAuto もそれを扱える（Screens.cs 113 行目）。既存のプリセット AutoTest（Bootstrap.cs 165–166 行目）は bs が null になる前提が無いが、プリセットは常に有効なので問題ない。
- **二重の画面遷移**: 画面を出るのは RequestLeave（編集）と ScreenRouter だけ。ダイアログのボタンは `d.Close()` してから Action を呼ぶ（ModalStack.cs 114 行目）。「保存して戻る」で失敗したら遷移しない（DeckEditScreen.cs 577 行目）。同じフレームで 2 回遷移する経路は見つからなかった。
- **ESC の同じフレームでの処理**: ModalStack は作られたフレームでは反応しない（56 行目）ので、編集画面の ESC → 一覧画面の生成 → 一覧画面の ESC 処理が連鎖して進むことはない。InputField が ESC を処理したフレームは、1 フレームの猶予で吸収している（55 行目）。BattleScreen は従来の Update のまま（ModalStack を使っていない）だが、対戦画面に入るのはボタン経由だけなので干渉しない。
- **レイアウトの重なり**: M-3・M-4・M-5・N-6。そのほかの座標（フィルタ 2 段、x 20–990 / 1000–1296 / 1310–1900、上部バー、一覧の下端 1066）は重なりなし。
- **Mono/.NET Standard 2.1**: §0 のとおり、コンパイルは通る。File.Replace は 4 引数版（netstandard2.1 にある）。`Thread.Sleep` は保存失敗時のリトライだけ（最大で約 0.24 秒）。
- **性能**: プールは 1 回生成・手動配置・入れ子の Canvas で問題ない。右側リストの作り直しと ForceUpdateCanvases（R-2）が唯一の懸念。入れ子の Canvas は overrideSorting なしなので、RectMask2D のクリップとレイキャストのフィルタは有効のまま（MaskUtilities は overrideSorting の Canvas だけを境界として扱う）。

---

## 判定

**条件付き承認** — [必須] M-1（bak の消失）・M-2（-shotdir のガード）・M-3〜M-5（文字の重なり）を直せばマージしてよい。Round1 の B-1〜B-23 は、B-4 の 1 経路（M-1）を除いて満たされている。[推奨] R-1〜R-8 は今回のうちに対応し、やらないものは理由を HANDOFF に書くこと。
