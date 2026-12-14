# v0.6 レビュー B（Unity／C# 設計）— デッキ編集 & マイデッキ対戦

対象: docs/PROPOSAL_v0.6.md
読んだコード: View/Screens.cs, BattleScreen.cs, CardView.cs, UIFactory.cs, Bootstrap.cs、Core/GameEngine.cs, CardDatabase.cs, DeckDefinitions.cs, Rules.cs、Editor/BuildTools.cs、各 asmdef、dotnet/build_tests.sh, dotnet/Tests/Program.cs
（ソースは変更していません。行番号は現時点のファイルのものです。）

判定: **条件付き承認**（下の [必須] 10 点（実装 8 点＋テスト計画 2 点）を案に反映すれば着手してよい）

---

## 総評

- Core（DeckRules / UserDeck / Codec / DeckSpec）と View（DeckStore / 画面）の分け方は妥当。EnergyCharge.Core.asmdef は `noEngineReferences: true` で、dotnet の単体テスト（build_tests.sh）にもそのまま載せられる。ファイル I/O を View 側の DeckStore に置き、Codec を「文字列 ⇔ オブジェクト」の純関数にする方針もよい。
- 一番のリスクは保存まわり。具体的には「読めないファイルを空リストとして扱い、次の保存で上書きしてしまう」経路と、Mono/Windows での `File.Replace` の失敗時の扱い。次に危ないのは ESC と InputField の干渉（InputField は ESC で入力を巻き戻し、同じフレームで画面の「戻る」も動く）。
- ScreenRouter / BattleScreen のシグネチャ変更は、旧シグネチャをラッパとして残せば AutoTest（Bootstrap.cs 146・164 行目）はそのまま動く。ただし Restart（BattleScreen.cs 296–299 行目）と ResultPanel（Screens.cs 212 行目）も DeckSpec に合わせる必要がある。

---

## 1. Core と View の責務

### [必須] B-1 Codec の形式を「全フィールドをタブ区切り」にし、数値と重複の扱いを決める
根拠: PROPOSAL 30–31 行目 `deck <id>\t<name>\t<updatedMs>` / `card <cardId> <count>`。空白とタブが混ざっていて、パーサの書き方次第で結果が変わる。名前には全角スペース（U+3000）や半角スペースが入りうる。
案:
```
ECD-DECKS<TAB>1
deck<TAB><id><TAB><name><TAB><updatedMs>
card<TAB><cardId><TAB><count>
end
```
- 読むときは `line.TrimEnd('\r')` で CRLF に対応し、最初の行は `TrimStart('\uFEFF')` で BOM に対応する。
- 数値は `int.TryParse(s, NumberStyles.None, CultureInfo.InvariantCulture, out n)` で読み、書くときも `ToString(CultureInfo.InvariantCulture)` にする。
- **count は 1..Rules.DeckSize の範囲に丸める**。`card x 999999999` で List を確保して OOM になるのを防ぐ。作りかけの保存を許すので 4 枚以上は「読めるが Check でエラー」でよいが、上限は必要。
- 同じ cardId の行が重複したら合算する。deck id が重複したら新しい id を振り直す。`end` が無いまま EOF になったデッキは採用し、警告を返す。
- 知らない行種別（`meta` など、将来の拡張用）は無視する。ヘッダのバージョンが**今より新しい**ファイルは読み込み専用として扱い、保存を拒む（古いバージョンで上書きして情報を失わないため。B-4 と同じ仕組み）。

### [推奨] B-2 DeckRules.Check の結果にコード（enum）を持たせる
根拠: PROPOSAL 23 行目では `List<string> Errors/Warnings` だけ。テストが文言に依存して壊れやすく、UI で「対戦ボタンを無効にする理由」を選ぶのも文字列比較になる。
案: `enum DeckIssue { WrongSize, TooManyCopies, Token, UnknownCard, ManyColors }` と `List<DeckIssueItem>{ Code, CardId, Text }`。文言は既存の Rules.FailText と同じ流儀で Core に置いてよい（Rules.cs 60–82 行目と同様）。`CanAdd` の理由も同じ enum にし、**判定の優先順位**（トークン → 未知 → 40 枚 → 3 枚）を決めてテストで固定する。

### [推奨] B-3 DeckSpec は「スナップショット」にし、正規化した並びにする
根拠: GameEngine.StartGame（GameEngine.cs 45–71 行目）は受け取った順に CardInstance を作ってから Shuffle する。つまり同じ seed でも**カードの並び順が違えば別の対局**になる。ResultPanel には seed が表示されている（Screens.cs 225 行目）ので、再現性のためには並びを決めておく必要がある。また `DeckSpec.FromUser(UserDeck)` が `UserDeck.Cards` の参照をそのまま持つと、編集や複製で戦闘中や「もう一度」の内容が変わってしまう。
案:
```csharp
public static DeckSpec FromUser(UserDeck u) {
    var cards = new List<string>(u.Cards);
    cards.Sort(DeckRules.CanonicalOrder); // CardDatabase.All の定義順など、決まった順
    return new DeckSpec { Name = u.Name, Cards = cards, IsPreset = false, UserDeckId = u.Id, ... };
}
```
- `MainColorA/B` は表示専用なので DeckSpec の必須項目にせず、`DeckRules.Check(...).ColorCounts` の上位 2 色から View 側で求めてもよい（任意）。
- Id は `Guid.NewGuid().ToString("N")` で作る（Core で使える。UnityEngine.Random は使えない）。時刻は Codec の外から渡し（`long nowMs` 引数）、テストで固定できるようにする。

### [任意] B-3a DeckDefinitions.Validate と DeckRules の二重実装
DeckDefinitions.cs 67–89 行目は 40 枚・3 枚・トークン・未知 ID を自前で判定している。プリセット専用の「2 色縛り」（82 行目）だけ残し、残りは `DeckRules.Check` を呼ぶ形にすると、規則が 1 か所にまとまる。

---

## 2. 保存（DeckStore）

### [必須] B-4 読めなかったファイルを、次の保存で上書きして消さない
根拠: PROPOSAL 35 行目「ファイル全体が読めなければ空リスト＋エラー文字列」、44 行目「直前版を decks.bak に残す」。この組み合わせでは、①壊れた decks.txt を読む → 空リストになる → ②ユーザーが 1 デッキ保存する → ③`File.Replace` が壊れたファイルを decks.bak に移す（**それまでの正常な bak が消える**）→ 正常なデータがどこにも残らない。
案:
- 読み込みに失敗したら（ヘッダ不一致・UTF-8 として不正・新しいバージョン）、元のファイルを `decks.broken-yyyyMMdd-HHmmss.txt` に**コピーして退避**し、画面に「読み込めなかったため退避しました：<パス>」と出す。
- decks.txt が読めず decks.bak が読めるなら、bak から復元することを提案する（自動復元でもよい）。
- 起動時に `decks.txt.tmp` が残っていたら（書き込み途中で落ちた跡）、削除して警告ログを出す。
- UTF-8 の判定には `new UTF8Encoding(false, true)`（throwOnInvalidBytes）を使う。メモ帳で ANSI（Shift-JIS）として保存し直されたファイルを黙って文字化けさせず、上のエラー経路に乗せる。

### [必須] B-5 原子的な書き込みの具体手順（Mono / .NET Standard 2.1 で動く API に限る）
根拠: PROPOSAL 44 行目「File.Replace / Move」。`File.Move(src, dst, overwrite)` は .NET Core 3.0 以降の API で、Unity（.NET Standard 2.1 / Mono）には**無い**。dotnet 側（net8 の参照、build_tests.sh 3 行目）ではコンパイルが通ってしまうので、気づきにくい。また `File.Replace` は「置換先が存在しない」と例外を投げる。ウイルス対策ソフトやクラウド同期がファイルを掴んでいると、IOException（ERROR_UNABLE_TO_MOVE_REPLACEMENT など）でも失敗する。
案:
```csharp
static readonly Encoding Utf8NoBom = new UTF8Encoding(false);

public static void WriteAtomic(string path, string text) {
    string tmp = path + ".tmp", bak = Path.ChangeExtension(path, ".bak");
    using (var fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
    using (var sw = new StreamWriter(fs, Utf8NoBom)) { sw.Write(text); sw.Flush(); fs.Flush(true); }
    if (!File.Exists(path)) { File.Move(tmp, path); return; }
    try { File.Replace(tmp, path, bak, true); }
    catch (IOException) {           // 予備手順: コピーで bak を作ってから差し替え
        File.Copy(path, bak, true);
        File.Delete(path);
        File.Move(tmp, path);
    }
}
```
- 書き込みは **BOM なしの UTF-8**（`Encoding.UTF8` を StreamWriter に渡すと BOM が付く）。読み込み側は B-1 のとおり BOM があっても読めるようにする。
- 保存は同期処理でよい（30 デッキ × 40 枚で数 KB）。

### [必須] B-6 保存先の決め方を「起動時に 1 回、実際に書いて確かめる」にし、AutoTest 用の切り替えを最初に入れる
根拠: PROPOSAL 40–43 行目。「書けない場合」を何で判定するかが書かれていない（属性やアクセス許可の確認では、UAC の仮想化や OneDrive 配下で外れる）。また保存先が途中で切り替わると「デッキが消えた」ように見える。AutoTest 中の切り替え（PROPOSAL 87 行目）は、DeckStore が static 初期化で保存先を決めてしまうと間に合わない。
案:
- `DeckStore.Init(string overrideRoot)` を **Bootstrap.Awake の AutoTestRunner 判定の直後**（Bootstrap.cs 58–67 行目）で呼ぶ。`-autotest` のときは `Path.Combine(shotDir, "UserDecks")` を渡す（run_autotest.bat は -shotdir に logs\autotest を渡しているので、logs\autotest\UserDecks になる）。static readonly のフィールドでパスを決めないこと。
- 主保存先: ビルドでは `Path.GetDirectoryName(Application.dataPath)`（dataPath は `<exe>/EnergyChargeDuel_Data`）。エディタでは `Path.GetFullPath(Path.Combine(Application.dataPath, "..", ".."))`（BuildTools.cs 58–65 行目の Root と同じ式）に `UserDecks` を付ける。
- 判定: `Directory.CreateDirectory` のあと `UserDecks/.probe` を作って消す。失敗したら persistentDataPath 側を使う。**判定はセッション中に 1 回だけ**。
- フォールバックを使うときに主保存先の decks.txt が読めるなら、初回はそれを読み込む（読み取り専用の場所に置かれた既存デッキを失わないため）。
- 保存先のフルパスは一覧画面の下に常に表示する（PROPOSAL 43 行目の「画面下に表示」をフォールバック時に限らない）。

### [推奨] B-7 日本語を含むパスについて
- C# の System.IO（Mono も含む）は Windows の W 系 API を使うので、`D:\テスト\Build\UserDecks\` や、ユーザー名が日本語の `C:\Users\山田\AppData\LocalLow\CardGameWork\EnergyChargeDuel\` でも読み書き自体は問題ない。companyName と productName は ASCII（BuildTools.cs 29–30 行目）なので、persistentDataPath に日本語が入るのはユーザー名の部分だけ。
- 危ないのは**パスを表示したりログに出したりするところ**だけ: 画面表示は M PLUS 1p で足りる。Player.log は UTF-8。bat 経由で `-shotdir` に日本語パスを渡す場合は、bat ファイル自体が Shift-JIS で保存されていることが前提（tools/build.bat はすでにその形になっている）。
- 手動確認に「Build_Unity6 を `D:\CardGameWork\日本語テスト\` にコピーして起動・保存・再起動」を 1 項目加える（§6 参照）。
- パスの組み立ては必ず `Path.Combine` で行い、`"/"` を文字列で連結しない。

### [推奨] B-8 ビルド出力フォルダ変更時のデッキの扱い
BuildTools.cs 49 行目の OutputFolder は「Unity 6 移行の検証中は Build_Unity6」とされている。将来 `Build` に戻すと、デッキは Build_Unity6\UserDecks に置き去りになる。またエディタ（D:\CardGameWork\UserDecks）とビルド（Build_Unity6\UserDecks）で別のファイルになることも、ユーザーには分かりにくい。HANDOFF と SPEC に保存先を明記するか、両者を `<Root>\UserDecks` に統一する案（ビルドでは exe から 1 階層上がる）も検討してほしい。なお、BuildScript は出力先を削除しない（74–75 行目は CreateDirectory だけ）ので、現状の再ビルドでデッキが消えることはない。

### [任意] B-9 最大 30 デッキと名前
- 名前は Core 側でサニタイズする: 制御文字・`\t \r \n` を除き、前後の空白（U+3000 も含む）を削る。長さは `StringInfo` ではなく char 数で 16 に切る（InputField.characterLimit と数え方を揃えるため）。サロゲートペアの途中で切らないよう、`char.IsHighSurrogate` を確認してから切る。
- 空の名前に付ける「マイデッキN」の N は、使われていない最小の番号にする。

---

## 3. 画面（uGUI のコード構築）

### [必須] B-10 ESC の扱い: InputField にフォーカスがあるときと、ダイアログが出ているときは、画面の「戻る」を動かさない
根拠:
- 旧 InputField は ESC を押すと編集をキャンセルし、**入力内容をフォーカス時点の値に戻す**。DeckEditScreen.Update が `Input.GetKeyDown(KeyCode.Escape)` を見ていると、同じフレームで「戻る（確認）」も開く。IME の変換中に ESC で変換を取り消したときも、キーイベントが拾われることがある。
- 確認ダイアログを ESC で閉じる処理と、画面の ESC 処理が別々の Update にあると、同じフレームで「閉じる → また開く」が起きうる。
- BattleScreen.Update（BattleScreen.cs 884–894 行目）は自分の画面にしか効かず、ScreenRouter.ClearCurrent（Screens.cs 19–23 行目）で前の画面は破棄されるので、**EscMenu との直接の干渉は無い**。ただし Destroy はフレームの最後まで遅れるので、「ESC で遷移する」処理を作る場合は二重に処理されないよう注意すること。
案: ESC は画面ごとに 1 か所だけで受け、モーダルを積み上げて管理する。
```csharp
void Update() {
    if (!Input.GetKeyDown(KeyCode.Escape)) return;
    if (IsTextInputFocused()) return;                 // InputField に任せる
    if (modalStack.Count > 0) { modalStack.Peek().Cancel(); return; }  // 一番上のダイアログ = キャンセル
    RequestBack();                                    // 未保存なら確認を出す
}
static bool IsTextInputFocused() {
    var go = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
    var f = go != null ? go.GetComponent<InputField>() : null;
    return (f != null && f.isFocused) || !string.IsNullOrEmpty(Input.compositionString);
}
```
DeckListScreen の ESC（タイトルへ戻る）も同じ方式で仕様に書き加える。

### [必須] B-11 未保存チェックは「フラグ」ではなく「保存時のスナップショットとの比較」で行い、遷移はすべてこの関門を通す
根拠: PROPOSAL 61・73 行目。「操作したら dirty」にすると、1 枚足してすぐ減らしただけでも確認が出る。また、遷移の入口が「戻る」ボタン・ESC・（将来の）ショートカットなどに分かれると、どれかで確認が抜ける。
案:
- `bool IsDirty => name != saved.Name || !SameMultiset(cards, saved.Cards)`。
- 画面から出るのは `RequestLeave(Action proceed)` だけにする。その中で「保存して戻る / 破棄 / キャンセル」を出す。「保存して戻る」で**保存に失敗したら遷移しない**（エラーを表示して画面に留まる）。
- 編集は UserDeck の**作業用コピー**に対して行い、保存したときだけ一覧のデータへ反映する（破棄したら作業用コピーを捨てるだけで済む）。
- [推奨] ウィンドウの × や Alt+F4: `Application.wantsToQuit` に「dirty なら false を返して確認を出す」ハンドラを入れる。少なくとも、終了時に作業中の内容が失われることは仕様に明記する。

### [必須] B-12 ユーザーが入力した文字列はリッチテキストを無効にして表示する
根拠: UIFactory.Text（UIFactory.cs 164–180 行目）は `supportRichText = true` が既定。デッキ名に `<size=200>` や `<color=red>` と入れると、一覧・編集画面・（任意の）対戦画面の表示が崩れる。`<b>` を閉じ忘れた名前では、行の残りが太字になる。
案: デッキ名を表示する Text と、InputField の textComponent と placeholder では、すべて `supportRichText = false` にする（CreditsPanel もすでにこの設定にしている。Screens.cs 196 行目）。

### [推奨] B-13 コードで作る旧 InputField（日本語 IME 対応）
- Windows のスタンドアロンでは、旧 InputField で Microsoft IME の変換（下線つきの未確定文字列と候補ウィンドウ）が使える（`Input.imeCompositionMode` は Auto のままでよい。フォーカス中だけ IME が有効になる）。フォントは M PLUS 1p の動的フォントで、JIS 第 1・第 2 水準の漢字は表示できる。収録されていない字（絵文字やサロゲートペアの一部）は豆腐になるので、B-9 のサニタイズで落とすか、そのまま許すかを決める。
- 作成順と設定（UIFactory に追加する案）:
```csharp
public static InputField Input(Transform parent, string name, string placeholder, int size, int limit) {
    var bg = Image(parent, name, new Color(0.05f,0.06f,0.09f,1f), SpriteFactory.Rounded, true);
    var text = Text(bg.transform, "Text", "", size, Palette.Text, TextAnchor.MiddleLeft);
    text.supportRichText = false; text.horizontalOverflow = HorizontalWrapMode.Overflow;
    text.verticalOverflow = VerticalWrapMode.Truncate;
    Stretch(text.rectTransform, 12, 4, 12, 4);
    var ph = Text(bg.transform, "Placeholder", placeholder, size, Palette.TextDim, TextAnchor.MiddleLeft);
    ph.supportRichText = false; Stretch(ph.rectTransform, 12, 4, 12, 4);
    var f = bg.gameObject.AddComponent<InputField>();
    f.textComponent = text; f.placeholder = ph; f.targetGraphic = bg;
    f.characterLimit = limit; f.lineType = InputField.LineType.SingleLine;
    f.onValidateInput = (s, i, c) => (c < 0x20 || c == '\t') ? '\0' : c; // 制御文字を拒否
    return f;
}
```
- `characterLimit` は確定したときに効く（変換中の文字列は一時的に上限を超えて表示される）。保存時に Core 側でもう一度切る（B-9）。
- 名前検索の InputField は `onValueChanged` で絞り込む（変換中の文字列は text に入らないので、確定したときにだけ絞り込みが動く）。ひらがなとカタカナを同一視するかどうかは任意。
- 幅は「全角 16 文字＋余白」が入るよう、フォント 26 なら 460px 程度にする（上部バーのレイアウトで確保する）。

### [推奨] B-14 ScrollRect と 52 枚の CardView(Full) グリッドの性能
根拠: CardView(Full) 1 枚は GameObject が約 20 個（CardView.cs 56–175 行目）、Outline が最大 7 個（頂点数がそれぞれ 5 倍になる）、bestFit の Text が 2 個（110–112 行目と 131–133 行目）。52 枚で GameObject が約 1,100 個、bestFit の Text が 104 個になる。
- 構築は画面を開いたときに**1 回だけ**行う。フィルタの変更では作り直さず `SetActive` で出し入れする（並び順は固定でよい）。bestFit は再構築のたびに字形生成をやり直すので、作り直しを繰り返すと Mono で目立つ引っかかりが出る。
- グリッドの Content（または Viewport）に**入れ子の Canvas**（＋GraphicRaycaster）を付け、スクロールやバッジ更新の再バッチを MainCanvas 全体に広げない。Viewport には RectMask2D を使う（既存のログと同じ。BattleScreen.cs 212 行目）。画面外の要素はカリングされる。
- バッジ（n/3）や暗転の更新は、**変化したカードだけ**に行う。40 枚に到達したときと、40 枚から外れたときだけ全体を更新する。
- `scrollSensitivity` は既存の 30〜40 に合わせる（既定値の 1 ではホイールがほとんど効かない）。
- 受け入れ基準を決めておく: 「編集画面の構築にかかった ms を AutoTest のレポートに出す（目安 300ms 未満）」「スクロール中に 60fps を保つ（Profiler で確認）」。
- CardView.Create の instanceId には 0 ではなく通し番号（1..52）を渡す。GameObject 名が全部 `Card_0` になるのを避けるため（CardView.cs 35 行目）と、詳細表示の「ホバー中 ID 0 = なし」の慣習（BattleScreen.cs 586 行目と 872 行目）とぶつからないようにするため。

### [推奨] B-15 右クリックの判定
- StandaloneInputModule（Bootstrap.cs 45 行目）は左・右・中ボタンのどれでも `OnPointerClick` を送る。そのため CardView.OnPointerClick（CardView.cs 223 行目）で `e.button` を見て分ければよい（BattleScreen.cs 816 行目と同じ書き方）。
```csharp
v.Clicked = (cv, e) => {
    if (e.button == PointerEventData.InputButton.Left)  TryAdd(cv.Def.Id);
    else if (e.button == PointerEventData.InputButton.Right) TryRemove(cv.Def.Id);
};
```
- ScrollRect は左ボタン以外のドラッグを無視する。左ドラッグでスクロールしたときは `eligibleForClick` が false になるので、誤って追加されることはない。
- 追加できないときは CanAdd の理由をトーストで出し、Sfx.Error を鳴らす（BattleScreen の ShowToast と同じ体験にする）。右側リストの [−][＋] は Button（左クリックだけに反応）でよい。
- 「Button をクリックすると EventSystem で選択されたままになり、Space/Enter（Submit）で同じボタンがもう一度押される」という uGUI の性質がある。UIFactory.Button（UIFactory.cs 190–207 行目）はナビゲーションを設定していない。編集画面では「保存」「クリア」「削除」などが Enter で誤って押されうるので、`btn.navigation = new Navigation { mode = Navigation.Mode.None }` にするか、クリック後に `EventSystem.current.SetSelectedGameObject(null)` を呼ぶ。

### [推奨] B-16 再構築するリストでの UIFactory.Clear の遅延破棄
根拠: UIFactory.Clear（UIFactory.cs 248–251 行目）は `Destroy` を使うので、子はフレームの最後まで階層に残る。右側のデッキリストを「Clear してから作り直す」と、そのフレームでは VerticalLayoutGroup と ContentSizeFitter が古い行も数える。結果、高さが一瞬 2 倍になり、スクロール位置が飛ぶ。
案: Clear で `child.gameObject.SetActive(false); child.SetParent(null, false);` を先に行ってから Destroy する（または既存の行を再利用する）。作り直す前に `verticalNormalizedPosition` を保存し、作り直した後に戻す。

### [推奨] B-17 レイアウトの矛盾
- PROPOSAL 72 行目「ホバーで画面左下に大きいカード詳細」は、左側 x 20–1290 のカードプール（64–66 行目）と重なる。詳細を出す場所（例: 右側リストの上にオーバーレイする、あるいはカーソルの近くに出してプールの上にフロートさせる）を決めること。
- グリッドは 6 列 × 176 = 1056px。1270px の幅に、間隔・パディング・スクロールバーを含めて収まるかを数値で決める（例: spacing 20、padding 24、スクロールバー 16）。
- タイトルの下段は 3 ボタンになるので、Screens.cs 89–92 行目の x 座標を直す（例: 幅 380 × 3、間隔 40、x0 = 350）。

---

## 4. BattleScreen / ScreenRouter のシグネチャと AutoTest

### [必須] B-18 BattleScreen 内部をすべて DeckSpec に置き換え、Restart と ResultPanel も合わせる
根拠: BattleScreen.cs 40 行目（`playerDeckId, cpuDeckId`）、239–246 行目（`DeckDefinitions.Get(...).Cards` と `.Name`）、296–299 行目（Restart が `ScreenRouter.StartBattle(playerDeckId, cpuDeckId)`）、293 行目（ResultPanel が 2 ボタン）。
案:
```csharp
DeckSpec playerDeck, cpuDeck;
public static BattleScreen Create(RectTransform stage, DeckSpec player, DeckSpec cpu, bool autoPlay, int seed) { ... }
public static BattleScreen Create(RectTransform stage, string playerDeckId, string cpuDeckId, bool autoPlay, int seed)
    => Create(stage, DeckSpec.FromPreset(DeckDefinitions.Get(playerDeckId)), DeckSpec.FromPreset(DeckDefinitions.Get(cpuDeckId)), autoPlay, seed);
void Restart() { ScreenRouter.StartBattle(playerDeck, cpuDeck); }
```
- 入口で `DeckRules.Check(player.Cards).IsValid` を確かめ、無効なら `Debug.LogError` を出して作らない。CardDatabase.Get は未知の ID で例外を投げる（CardDatabase.cs 14–19 行目）ので、MainLoop のコルーチン内で落ちると画面が固まる。AutoTest のエラー数にも数えられるので、異常が見えやすくなる。
- `ResultPanel.Show(overlay, s, rematch, title, UnityAction deckList = null)` のように省略可能な引数を足し、null なら今と同じ 2 ボタン、あれば 3 ボタンにする（Screens.cs 228–231 行目の座標を 3 等分）。
- EscMenu の「タイトルへ戻る」（Screens.cs 255 行目）は、マイデッキから来た対戦では「デッキ一覧へ」にするかどうかを決める。戻り先は ScreenRouter に「戻り先コンテキスト」（`ReturnTo { Title, DeckList(selectedId) }`）として持たせ、ResultPanel と EscMenu の両方が参照するようにする。
- `ScreenRouter.LastPlayerDeck`（Screens.cs 15・34 行目）はどこからも読まれていない。消すか、`LastPlayerSpec` に置き換える。

### [推奨] B-19 ScreenRouter のオーバーロード
- `StartBattle(string, string = null)` と `StartBattle(DeckSpec, DeckSpec = null)` を並べると、`StartBattle(null)` が曖昧になる（今は呼び出し元が無いので実害はない）。旧版は `StartBattle(string presetId)` だけにし、中で DeckSpec に変換するのがよい。
- CPU のランダム選択（Screens.cs 35–40 行目）は `UnityEngine.Random` のままでよいが、「プレイヤーがプリセットならそれ以外」の判定は `player.IsPreset && d.Id == player.PresetId` で行う。
- StartAuto（45–51 行目）にも DeckSpec 版を足す（AutoTest でマイデッキを使った対戦に必要）。

### [推奨] B-20 AutoTest の時間予算とウォッチドッグ
根拠: Bootstrap.cs 107 行目のウォッチドッグは 900 秒。既存の 2 戦は各 300 秒が上限（152 行目）なので、最悪で 600 秒＋撮影時間。そこに PROPOSAL 87 行目の「マイデッキで 1 戦」（上限 300 秒）が加わると、最悪の場合に 900 秒を超えて終了コード 2 になる。
案: ウォッチドッグを 1200 秒に延ばすか、1 戦の上限を 240 秒にする。追加する手順（編集画面・一覧画面の撮影）は、対戦より前に置く（失敗したときに原因を切り分けやすくするため）。

---

## 5. 未保存確認・ダイアログ（補足）

### [推奨] B-21 ダイアログの共通化
HowToPanel.Modal（Screens.cs 166–175 行目）の Shade は raycast が true なので、背面のクリックは遮断される（この点はよい）。確認ダイアログは「タイトル・本文・ボタン 2〜3 個・ESC = キャンセル・Enter = 既定ボタン（任意）」の共通部品 `ConfirmDialog.Show(parent, title, body, params (string label, Color c, Action a)[])` にし、削除・クリア・戻る・プリセットから作成で使い回す。B-10 のモーダル管理と組み合わせる。

---

## 6. テスト計画で足りないもの

### [必須] B-22 Unity（.NET Standard 2.1 / Mono）でのコンパイル確認をテスト計画に入れる
根拠: dotnet/build_tests.sh は net8 の参照でコンパイルしている。Core に `File.Move(a, b, true)` や `Random.Shared` のような .NET Core 3.0／.NET 5 以降の API が混ざっても、テストは通ってしまう。
案: 既存の /home/claude/harness/check_unity6.sh（Unity 6 の参照 DLL を使う）によるコンパイル確認を、§7 の必須手順に入れる。

### [必須] B-23 保存（DeckStore）の実ファイルでのテストを AutoTest に入れる
根拠: Linux の dotnet テストでは、Mono/Windows の `File.Replace` と NTFS の挙動を確かめられない。いま案にあるのは Codec のテストだけ。
案（AutoTest 内、保存先は logs\autotest\UserDecks）:
1. 空の状態で保存する（File.Move の経路）→ 読み戻して一致を確認する。
2. もう一度保存する（File.Replace の経路）→ decks.bak ができていて、中身が 1 回目と一致することを確認する。
3. 壊れた decks.txt を置いて読み込む → 退避ファイルができ、元のファイルが上書きされていないことを確認する（B-4）。
4. 日本語名のデッキを保存・読み戻して一致することを確認する（UTF-8 / BOM なし）。
5. 実際に使った保存先のパスをレポートに出し、ユーザーの `D:\CardGameWork\UserDecks` と `Build_Unity6\UserDecks` の更新日時が**変わっていない**ことを確認する。

### [推奨] B-24 Core 単体テストの追加項目
- DeckRules: 0 枚、ちょうど 3 枚は OK、全部無属性のデッキ、2 色では警告なし・3 色で警告・4 色でも警告が 1 件だけ、CostCurve の 7+ の集計、Units + Spells = Count、CanAdd の理由の優先順位（40 枚かつ 3 枚到達など）。
- Codec: CRLF、BOM 付き、count が負・0・巨大・数字でない、同じカードの行の重複、deck id の重複、`end` 無しで EOF、知らない行種別、新しいバージョンのヘッダ、名前が空白だけ（→ 既定名）、全角スペースを含む名前、17 文字以上の名前、サロゲートペアの境界、31 デッキ目、保存 → 読み込み → 保存で**バイト単位で一致**すること（正規化の安定性）。
- DeckSpec: FromUser が作るのはコピーであること（元の UserDeck を変えても影響しない）、並びが正規化されていること（B-3）。
- シミュレーション: 既存の RunSimulation（Program.cs 501 行目〜）を流用し、**ランダムに作った有効な 3〜5 色デッキや無属性中心のデッキ**で CPU 同士を 100 戦させ、例外が出ず、ターン上限までに終わることを確認する。CpuPlayer（CpuPlayer.cs 243–262 行目）は手札の色を見て評価しているので、プリセット外の色構成で不正な行動が出ないかを確かめておきたい。AutoTest は autoHuman にマイデッキを使わせる（BattleScreen.cs 238 行目）。

### [推奨] B-25 手動確認の追加項目
- IME: 名前欄で変換中に ESC（変換だけ取り消され、画面は戻らない）、変換中に Enter（確定だけされる）、16 文字ちょうどで変換を確定、全角スペースの入力。
- ESC: 名前欄にフォーカスがあるとき、確認ダイアログが出ているとき、一覧画面、対戦中（EscMenu が今までどおり動くこと）。
- 未保存: 1 枚足して戻す → 確認が出ないこと、保存して戻る / 破棄 / キャンセルのそれぞれ、保存に失敗したとき（読み取り専用にした decks.txt）に画面に留まること。
- 右クリックで減らす、ホイールでスクロール、ドラッグでスクロールしたときに追加されないこと、Enter や Space で直前のボタンが押されないこと。
- 40 枚 / 3 枚の上限トースト、無効なデッキでは対戦ボタンが押せず理由が出ること。
- マイデッキで対戦 → リザルト → もう一度 → デッキ一覧へ → 同じデッキが選ばれていること。
- 1600x900 のウィンドウ（run_autotest.bat の解像度）でカード文字が読めること。読めない場合はホバー詳細で代わりになるか。
- 日本語を含むフォルダにビルドをコピーして、起動・保存・再起動（B-7）。

---

## 7. 個別メモ（任意）
- [任意] バージョン表記（Screens.cs 96 行目）が v0.5 で更新されず「Unity 2022.3」のまま。v0.6 で直すこと自体はよい。
- [任意] 対戦中にデッキ名を表示する件（PROPOSAL 79 行目）は、ログの先頭行（BattleScreen.cs 246 行目の `AddLog("あなた：「…」")`）に DeckSpec.Name を出すだけでほぼ足りる。ここでも B-12 のリッチテキスト対策が必要（ログの Text は supportRichText = true）。
- [任意] フォールバック先（persistentDataPath = C:\Users\…\AppData\LocalLow\CardGameWork\EnergyChargeDuel）は D:\CardGameWork の外になる。実行時の安全策としては妥当だが、「作業は D:\CardGameWork 内で完結」という運用ルールとの関係を HANDOFF に一言書いておくとよい。通常は D:\CardGameWork に書けるので、フォールバックは発動しない見込み。

---

## まとめ（必須項目）
| ID | 内容 |
|---|---|
| B-1 | Codec をタブ区切りに統一。CRLF / BOM / Invariant / count の上限 / 重複 / 新しいバージョンの扱い |
| B-4 | 読めないファイルを空として上書きしない（退避と bak からの復元） |
| B-5 | 原子的な書き込みの手順（.NET Standard 2.1 の API だけを使う、BOM なし UTF-8、Replace に失敗したときの予備手順） |
| B-6 | 保存先は起動時に 1 回、実際に書いて判定する。AutoTest 用の切り替えは Bootstrap で最初に行う |
| B-10 | ESC を 1 か所で受ける（InputField にフォーカスがあるときや IME の変換中は除外。モーダルを積み上げて管理） |
| B-11 | 未保存判定はスナップショットとの比較で行い、遷移はすべて 1 つの関門を通す。保存に失敗したら遷移しない |
| B-12 | ユーザーが入力した名前は supportRichText = false で表示する |
| B-18 | BattleScreen を DeckSpec 化（Restart・ResultPanel・EscMenu の戻り先、入口での検証） |
| B-22 | Unity 6 の参照 DLL でのコンパイル確認をテスト計画に入れる |
| B-23 | DeckStore の実ファイルでのテストを AutoTest に入れる |

（B-22 と B-23 はテスト計画の項目なので、必須は実装 8 点＋テスト 2 点。）

**判定: 条件付き承認** — 上の [必須] を PROPOSAL v0.6 に反映すれば、実装に入ってよい。[推奨] は実装中に対応し、対応しないものは理由を HANDOFF に記録すること。
