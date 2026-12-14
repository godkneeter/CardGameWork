# v0.4 レビュー B（Unity/C#）

判定: 方針は妥当で、下の修正を入れれば採用してよい。直す場所は次のとおり。
- Rules.cs:8-9 … `DeckSize = 40` にして `DeckSizeLong` を削除する。`DeckSizeLong` を参照している 5 か所（DeckDefinitions:19/87、Screens:86/89、Bootstrap:135、Tests:58）は同じコミットで消さないとビルドが通らない。
- DeckDefinitions.cs … `Extra40`、`CardsFor`、48/54/60/66 行の Extra40 代入を削除し、Make の pairs に統合する（4 デッキとも Cards が 40 枚になる）。Validate:87 のループは `Rules.DeckSize` の 1 回だけにする。
- GameState.cs:109-110 … `DeckMode` を削除する。GameEngine.cs:45/48/54 … `deckMode` 引数と、開始ログの「山札N枚モード」を削除する。
- BattleScreen.cs:42/70/80/243/245/248 … `deckMode` フィールドと引数を削除し、`CardsFor` を `.Cards` にする。ログの表示も外す。:244 の BoardMirror は `pc.Count` を使っているので変更しなくてよい。
- Screens.cs:16-17/44/47/50 … `ScreenRouter.DeckMode` と `StartAuto` の引数を削除する。:84-89 のモードボタンを削除する。:153 の「山札の枚数」段落を削除する。:235 のリザルトのモード表示を外す。タイトルの説明文に「山札40枚」を足す。
- Bootstrap.cs:135-136 … `mode` を削除して `StartAuto(a, b, seed)` にする。
- Tests/Program.cs … SET-01:75 の `30 - StartingHand` は `Rules.DeckSize - StartingHand` にする（34 をそのまま書くより変更に強い）。V3-04（455-461）を削除する。:54 の 250 を 400 に、:58 は `RunSimulation(simGames)` の 1 回にする。:508/526 の `CardsFor` と `deckMode` を削除する。
- 上記ですべて。BoardMirror.cs は変更しなくてよい（コンストラクタは枚数を受け取るだけ）。

リスク:
1. 【要修正】CheckInvariants:636 は `s.DeckMode * 2` でカード総数を見ている。DeckMode を消すと比べる値がなくなる。テスト側で `deck0.Count + deck1.Count` を引数として渡すか、GameState に `InitialDeckCount[2]`（StartGame で設定）を持たせる。提案の「両デッキの合計」をどこに持つかを明記してほしい。後者なら Fingerprint に含めなくてよい。
2. Fingerprint:606 は DeckMode を使っていないので影響しない。拒否時に状態が変わらないかの比較もそのまま使える。
3. Sim:527 の `new BoardMirror(deckMode, deckMode)` は、`decks[i].Cards.Count` と `decks[j].Cards.Count` に変える。忘れるとコンパイルエラーになる。
4. `Rules.DeckSize` を使っている所は意味が変わる（30→40）。デフォルト引数（GameEngine/Screens/BattleScreen）は引数ごと削除するので問題ない。SET-01 は直書きの 30 なので必ず直す。
5. Screens.cs:143（デッキ説明に 6 コスト以上のカードを並べる処理）は、Extra40 のカード（inferno や seraphina など）が Cards に入るので表示が変わる。文言を確認すること。
6. Cards が 40 枚になると、SET-02、:381 の Fuzz、:84 などの既存テストも 40 枚で動く。seed に依存した期待値（手札やドローの具体的なカード）があれば値が変わる可能性があるので、全テストを流して確認する。
7. 7 の勝率は 250 戦/組での値。400 戦/組で計り直してから SPEC と README に書くこと。
