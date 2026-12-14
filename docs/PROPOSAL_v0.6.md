# PROPOSAL v0.6 — デッキ編集 & マイデッキ対戦

## 0. ユーザー依頼（原文）
「実装されているカードから自分のデッキを作成してそれをもとに戦える機能を実施したいです。
デッキ編集画面と作成したデッキを呼び出して戦える機能を実装してください」

## 1. 前提（現状のコード）
- Unity 6.3 / uGUI をコードで全構築（Legacy Text, M PLUS 1p）。画面は ScreenRouter（Title / Battle）。基準解像度 1920x1080。
- Core: CardDatabase.All（53 種、うちトークン soldier 1 種）、DeckDefinitions.All（プリセット 4 種、各 40 枚）。
  Rules.DeckSize=40, Rules.MaxCopies=3。GameEngine.StartGame(seed, IList<string> deck0, IList<string> deck1, first)。
- BattleScreen.Create(stage, playerDeckId, cpuDeckId, autoPlay, seed) は内部で DeckDefinitions.Get(id).Cards を使う。
- リザルトの「もう一度（同じデッキ）」は ScreenRouter.StartBattle(playerDeckId, cpuDeckId)。

## 2. ルール（デッキ構築規則）
- ちょうど 40 枚（Rules.DeckSize）。
- 同名カードは 3 枚まで（Rules.MaxCopies）。
- トークン（IsToken）は入れられない。未知の ID は無効。
- 属性の制限は**設けない**（3 色以上も可）。ただし非無属性が 3 色以上なら「属性条件を満たしにくくなります」と注意表示（警告であってエラーではない）。
- 不正なデッキ（40 枚でない等）は**保存はできる**（作りかけ保存）が、**対戦には使えない**（対戦ボタン無効＋理由表示）。

## 3. Core 追加（UnityEngine 非依存・単体テスト対象）
- `Core/DeckRules.cs`
  - `DeckCheck Check(IList<string> cards)` → { bool IsValid; int Count; List<string> Errors; List<string> Warnings; Dictionary<CardColor,int> ColorCounts; int[] CostCurve(0..7+); int Units; int Spells }
  - `bool CanAdd(IList<string> cards, string id, out string reason)`（40 枚到達 / 3 枚到達 / トークン）
- `Core/UserDeck.cs`
  - `class UserDeck { string Id; string Name; List<string> Cards; long UpdatedUnixMs; }`
  - `UserDeckCodec`：自前の簡易テキスト形式（Unity 非依存にするため JSON ライブラリは使わない）
    ```
    ECD-DECKS 1
    deck <id>\t<name(タブ・改行は除去)>\t<updatedMs>
    card <cardId> <count>
    end
    ```
    - 未知カード ID は読み込み時に捨て、警告を返す（将来カードが消えても落ちない）。
    - 壊れた行は無視。ファイル全体が読めなければ空リスト＋エラー文字列。
- `DeckSource`（対戦用の抽象）：`class DeckSpec { string Name; List<string> Cards; CardColor? MainColorA/B（表示用）; bool IsPreset; string PresetId; string UserDeckId; }`
  - `DeckSpec.FromPreset(DeckDefinition)`, `DeckSpec.FromUser(UserDeck)`。

## 4. 保存（View/DeckStore.cs）
- 保存先: 実行ファイルと同じ場所の `UserDecks/decks.txt`
  - ビルド: `<exeフォルダ>/UserDecks/decks.txt`（= D:\CardGameWork\Build_Unity6\UserDecks\）
  - エディタ: `<プロジェクト>/../UserDecks/decks.txt`（= D:\CardGameWork\UserDecks\）
  - 書けない場合は `Application.persistentDataPath/UserDecks/` にフォールバック（画面下に保存先を表示）。
- 書き込みは一時ファイル→置換（File.Replace / Move）で破損防止。直前版を `decks.bak` に残す。
- 最大 30 デッキ。名前は 1〜16 文字（空なら「マイデッキN」）。

## 5. 画面
### 5.1 タイトル
- 既存のプリセット 4 枚は維持。下段ボタンを「遊び方 / **マイデッキ** / クレジット」にする。
- 文言「デッキ（各40枚）を選んで対戦開始…」→「プリセットデッキを選んで対戦／マイデッキで自作デッキを編集・対戦」。
- バージョン表記を「v1.1 ／ Unity 6.3」に更新。

### 5.2 マイデッキ一覧（DeckListScreen）
- 左: デッキ一覧（スクロール、1 行 = 名前 / 枚数 N/40 / 属性アイコン / 有効・無効バッジ / 更新日時）。選択式。
- 右: 選択中デッキの概要（属性内訳、コストカーブ、エラー/警告）と操作ボタン:
  「このデッキで対戦」(無効デッキは押せない) / 「編集」 / 「複製」 / 「削除」(確認ダイアログ)
- 上部: 「新規作成（空から）」「プリセットから作成」（4 種から選ぶ小ダイアログ）、「戻る」。
- 対戦相手（CPU）: プリセット 4 種＋「ランダム」から選択（ドロップダウン代わりのトグルボタン列）。既定はランダム。

### 5.3 デッキ編集（DeckEditScreen）— 1920x1080
- 上部バー: 「デッキ編集」 / 名前入力（InputField, 16 文字） / 「保存」 / 「戻る」（未保存なら確認: 保存して戻る / 破棄 / キャンセル）。
- 左 (x 20–1290): カードプール
  - フィルタ行: 属性（全・炎・水・森・光・無）、コスト（全・0-1・2・3・4・5・6+）、種類（全・ユニット・スペル）、名前検索（InputField）。
  - グリッド: CardView(Full) を 176x246 で 6 列、ScrollRect。並びはコスト→属性→ID。トークンは表示しない。
  - 各カード右上に「デッキ内枚数 n/3」バッジ。3 枚 or 40 枚到達なら暗く。
  - 左クリック = 1 枚追加、右クリック = 1 枚減らす。
- 右 (x 1310–1900): デッキ内容
  - ヘッダ: 「N / 40」（40 なら緑、超過不可）＋ユニット/スペル数。
  - コストカーブ棒グラフ（0..7+）と属性内訳（色付きチップ）。
  - リスト: コスト順の行（コスト丸 / 属性色帯 / 名前 / ×n / [−][＋]）。スクロール。
  - 下: エラー・警告の文字列、「クリア」ボタン（確認）。
- ホバーで画面左下に大きいカード詳細（既存の詳細パネル相当）を表示。
- キーボード: ESC = 戻る（確認つき）。

## 6. 対戦への受け渡し
- `BattleScreen.Create(stage, DeckSpec player, DeckSpec cpu, bool autoPlay, int seed)` に変更。旧シグネチャ（ID）はプリセット経由のラッパとして残す（AutoTest 互換）。
- `ScreenRouter.StartBattle(DeckSpec player, DeckSpec cpu = null)`：cpu null ならプリセットからランダム（プレイヤーがプリセットならそれ以外）。
- リザルト「もう一度（同じデッキ）」は同じ DeckSpec を再利用。マイデッキから来た場合は「デッキ一覧へ」ボタンも出す（タイトルへ の代わりに 3 ボタン）。
- 対戦中の名前表示: 左上パネル等に「あなた（デッキ名）」は今回は入れない（任意）。

## 7. テスト
- dotnet 単体テスト追加:
  - DeckRules: 40 枚 OK / 39・41 枚 NG / 4 枚目 NG / トークン NG / 未知 ID NG / 3 色で警告。
  - CanAdd の各理由。
  - Codec: 往復一致、名前にタブ/改行、未知 ID 捨て、壊れた行、空ファイル、ヘッダ不一致。
  - 全プリセットが DeckRules.Check で有効。
- AutoTest（エディタ/ビルド）: 起動時に一時保存先へテストデッキ（プリセット 1 を複製）を書き込み → DeckEditScreen を開いてスクショ → DeckListScreen のスクショ → そのマイデッキで CPU 同士 1 戦。ユーザーの decks.txt は触らない（-autotest 時は保存先を logs/autotest*/UserDecks に切り替え）。
- 手動確認（画面操作）: 新規作成→40 枚→保存→一覧→対戦→リザルト→もう一度。

## 8. 対象外（今回やらない）
- デッキコードの共有（コピー＆ペースト）、CPU にマイデッキを使わせること、カードの所持制限。

---

# 9. 確定事項（Round1・Round2 の反映。docs/reviews/v06_round2.md）
以下は本文の §2〜§7 より優先する。

## 9.1 Core API（EnergyCharge.Core、UnityEngine 非依存）
- Rules 定数: `DeckWarnMinCards = 30`、`ManyColorsMinPerColor = 6`、`LowColorMax = 5`、`NeutralHeavyMin = 16`、`MaxUserDecks = 30`、`DeckNameMax = 16`。
- `enum DeckIssueCode { WrongSize, TooManyCopies, Token, UnknownCard, ManyColors, LowColorCount, NeutralHeavy }`（前の 4 つ＝エラー、後ろの 3 つ＝警告）
- `class DeckIssueItem { DeckIssueCode Code; bool IsError; string CardId; CardColor Color; int Value; string Text; }`（Text は「エラー：」「注意：」付き。対処のヒントを入れる）
- `class DeckCheck { bool IsValid; int Count; List<DeckIssueItem> Issues; int[] ColorCounts(長さ5, CardColor 順); int[] CostCurve(長さ7: コスト1..6, 7+。コスト0 は 1 に入れる); int Units; int Spells; double AvgCost; IEnumerable Errors/Warnings }`
- 警告は Count ≥ 30 のときだけ出す。
  - W1 ManyColors: 6 枚以上の非無属性が 3 色以上（1 件だけ）。
  - W2 LowColorCount: 非無属性で 1〜5 枚の色（色ごとに 1 件）。
  - W3 NeutralHeavy: 無属性 16 枚以上。
  - 全プリセットで警告 0。
- `enum AddBlock { None, Token, UnknownCard, DeckFull, MaxCopies }`。`DeckRules.CanAdd(cards, id)` の判定順は Token → Unknown → DeckFull → MaxCopies。`DeckRules.AddBlockText(AddBlock)` は「デッキは40枚までです」「同じカードは3枚までです」「トークンはデッキに入れられません」「存在しないカードです」を返す。
- `DeckRules.TopColors(cards)`: 非無属性を枚数の多い順に並べる（同数なら CardColor 順）。
- `DeckRules.CanonicalOrder`: CardDatabase.All の定義順で比較する Comparison<string>。
- `class UserDeck { string Id; string Name; List<string> Cards; long UpdatedMs; UserDeck Clone(); }`
- `UserDeckCodec`
  - `string Encode(IList<UserDeck>)`: 改行は LF、タブ区切り、カードは CanonicalOrder の順で 1 行ずつ（`card\t<id>\t<count>`）。
  - `DecodeResult Decode(string text)`: { List<UserDeck> Decks; bool HeaderOk; bool ReadOnly(新しいバージョン); int SkippedLines; int DroppedUnknown; List<string> Notes }
    - BOM と CRLF を許容する。
    - count は「0 以下・数字でない＝行ごと無視、41 以上＝40 に切り詰め」。
    - 同じカードの行は合算する。deck id が重複したら新しく振る（Guid "N"）。
    - `end` 無しで EOF になったデッキは採用する。知らない行種別は無視する。
    - デッキは最大 30 個（それ以上は捨てて Notes に記録）。
  - `string SanitizeName(string)`: 制御文字・タブ・改行を除き、前後の空白（U+3000 も含む）を削る。16 char で切るとき、サロゲートペアを壊さない。
  - `string DefaultName(IEnumerable<string> existing)`: 「マイデッキN」。N は使われていない最小の番号。
  - `string CopyName(string name, existing)`: 「名前（コピー）」。16 文字に収める。
- `class DeckSpec { string Name; List<string> Cards（コピー・CanonicalOrder の順）; bool IsPreset; string PresetId; string UserDeckId; }`。`FromPreset(DeckDefinition)`、`FromUser(UserDeck)`、`FromCards(name, cards)`。

## 9.2 保存（View/DeckStore）
- 主保存先:
  - ビルド: `<exe フォルダ>/UserDecks`
  - エディタ: `<Root>/UserDecks`（Root = D:\CardGameWork）
- 起動時に 1 回だけ、`.probe` ファイルの作成と削除で書けるかを判定する。書けなければ persistentDataPath/UserDecks に切り替える。このとき、主保存先の decks.txt が読めれば初回はそれを読み込む。保存先のパスは一覧画面に常に表示する。
- AutoTest（引数 `-autotest` と EditorPrefs のどちらでも）: Bootstrap.Awake で、ほかより先に `DeckStore.OverrideRoot = <shotDir>/UserDecks` を設定し、中身を空にする。テストの前後で、ユーザーの decks.txt 2 か所のサイズと更新日時が変わっていないことを確認する。
- 書き込み: BOM なし UTF-8 で tmp に書き、Flush(true) する。decks.txt が無ければ Move、あれば Replace(tmp, path, bak)。IOException なら予備手順（Copy で bak を作る → Delete → Move）に切り替える。リトライは 3 回まで。どの例外も呼び出し元に返す。
- 起動時の復旧:
  - txt あり＋tmp あり: tmp を .tmp.old に名前を変える。
  - txt なし＋tmp あり: tmp が読めれば txt に戻す。読めなければ bak を使う。
  - txt なし＋bak あり: 確認ダイアログを出して bak から復元する。
- 読み込みは厳密な UTF-8 で行う。ヘッダが不一致、UTF-8 として不正、一部の行を捨てた（SkippedLines または DroppedUnknown が 1 以上）のいずれかなら、最初の保存の前に `decks.broken-yyyyMMdd-HHmmss.txt` へ退避し、一覧に通知する。新しいバージョンのファイルは閲覧のみとし、新規作成・編集・複製・削除を無効にする（対戦はできる）。

## 9.3 画面
- タイトル: 下段を「遊び方 / マイデッキ / クレジット」の 3 ボタンにする。表記を「v1.1 ／ Unity 6.3」にする。クレジット 3 か所の「Unity 2022.3」を 6.3 に直す。
- 一覧（DeckListScreen）:
  - 行には名前、「N / 40」、「対戦可」または「未完成」、属性の文字（「炎 × 森」「炎」「属性なし」）、注意の件数を出す。
  - 概要パネルには属性内訳（文字＋数）、コストカーブ（数字付き）、エラーと警告の全文、操作ボタンを置く。
  - 上部に「新規作成」「プリセットから作成」「戻る」を置く。CPU の相手は「ランダム」とプリセット 4 種のトグルで選ぶ。
  - 0 個のときは案内を出す。30 個のときは作成を無効にし、理由を表示する。
- 編集（DeckEditScreen）:
  - グリッド: 5 列（176x246、x 20–990）。作るのは 1 回だけで、フィルタは SetActive の出し入れで行う。入れ子の Canvas と RectMask2D を付ける。
  - 固定の詳細パネル（x 1000–1290）: 最後にホバーしたカードを出し続け、「追加」「1枚減らす」のボタンを置く。
  - フィルタは 2 段: 1 段目は属性と種類、2 段目はコスト（全・1・2・3・4・5・6+）と検索（名前と効果文）。選択中のトグルは枠線と文字でも示す。
  - 操作ガイドを常に 1 行表示する。
  - 右側のリストに [−][＋] を置く（44x44、行の高さ 48）。
  - 追加できないときは、理由のトーストと Sfx.Error で知らせる。
  - 暗くしたカードには「3枚まで」「40枚」の文字を出す。
  - ボタンの Navigation は None にする。
- ESC:
  - 画面ごとに 1 か所だけで受ける。
  - InputField にフォーカスがあるとき（このフレームか前のフレーム）と、IME の変換中は無視する。
  - ダイアログが出ていれば、一番上のダイアログの「キャンセル」と同じ動作にする。
  - 削除・破棄・クリアのダイアログは、既定のボタンを「キャンセル」にする。
- 未保存:
  - 判定は、作業用コピーとスナップショット（サニタイズ後の名前と多重集合）の比較で行う。
  - 画面を出るときは必ず RequestLeave を通す。「保存して戻る」で保存に失敗したら、画面を移らない。
  - wantsToQuit で確認を出す（エディタでは無視される）。AutoTest 中は止めない。
- ユーザーが入力した名前は表示時に `<` を「＜」に置き換え、入力欄では supportRichText = false にする。

## 9.4 対戦
- `ScreenRouter.StartBattle(DeckSpec player, DeckSpec cpu = null, ReturnTo ret)` と `BattleScreen.Create(stage, DeckSpec, DeckSpec, auto, seed)` に変更する。
- 上の両方の入口で DeckRules.Check を行う。無効なら理由を出して一覧に戻す。
- 旧シグネチャ（ID）はラッパとして残す。
- Restart は同じ DeckSpec（CPU の相手も同じ）で行う。
- ResultPanel はマイデッキから来た対戦なら 2 段の 3 ボタン（もう一度／デッキ一覧へ／タイトルへ）にする。EscMenu の戻り先も ReturnTo に従う。
- ログの 1 行目に、自分のデッキ名と CPU のデッキ名を出す。

## 9.5 テスト（合否条件）
- check_unity6.sh で Unity 6 の参照 DLL に対してコンパイルし、エラー 0・警告 0 にする。
- dotnet の単体テスト: DeckRules・Codec・名前・DeckSpec の境界値、全プリセットが有効で警告 0、保存 → 読み込み → 保存でバイト単位で一致。
- シミュレーション: 極端デッキ 7 種 × プリセット 4 × 先後 × 50 戦と、ランダムな有効デッキ 200 個 × 5 戦。例外 0・全試合決着・TurnLimit と ActionLimit の到達 0 を合否条件とし、失敗したらデッキと seed を出力する。
- AutoTest:
  - 保存の実ファイルテスト S-1〜S-6（初回の Move、2 回目の Replace と bak、ロック、読み取り専用、壊れたファイル、tmp の復旧）と、日本語名・BOM。
  - 一覧（0 個 / 1 個）と編集画面（既定・39 枚・満杯で拒否）を撮影し、公開プロパティで値を確かめる。
  - マイデッキで CPU 同士を 1 戦する。
  - ユーザーのファイルが変わっていないことを確認する。ウォッチドッグは 1200 秒にする。
- 手動テスト: v06_round2_C.md のチェックリストに従う。書き込み禁止フォルダは icacls で D:\CardGameWork 内に作る。フォールバック先（AppData）への書き込みは、ユーザーの了解を得てから行う。
