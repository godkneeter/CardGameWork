# 依頼文のひな形（サブエージェント用）

`<…>` を埋めて使う。どの依頼にも「共通の約束」を必ず入れる。

## 共通の約束（すべての依頼の末尾に貼る）
```
## 約束
- 日本語で書くこと。
- ソースコード（.cs、.bat、.asmdef など）は変更しないこと。
- レビュー記録はコンテナの /home/claude/work/docs/reviews/<ファイル名> に書くこと（PC には書かない）。
- 書式は docs/templates/REVIEW_TEMPLATE.md に従うこと（重要度 [必須]/[推奨]/[任意]、判定 承認/条件付き承認/差し戻し、根拠はファイル名と行）。
- 行数の上限: <Round1 150 行／Round2 60 行／コード 150 行>。
- 返答は要点を <10> 行以内で。全文はファイルに書く。
```

## 役割
| 担当 | 観点 |
|---|---|
| A | ゲームデザイン・進め方・プロダクト（ルール、バランス、ユーザーの依頼に合っているか、範囲） |
| B | Unity・C#・ビルド（アセンブリ、API、エディタ拡張、性能、コンパイル） |
| C | QA・UX・ライセンス・資料・運用（テスト、合否条件、画面、CC BY 3.0 と OFL、転送の事故） |
| D | 実装担当（Core・Sim・dotnet のテスト・tools/dev など、§9 で決めた範囲） |
| E | 資料担当（DEVELOPMENT、チェックリスト、テンプレート、CHANGELOG、HANDOFF、SPEC の現状化） |

---

## Round1（A・B・C に個別に依頼）
```
あなたはレビュアー <A|B|C>（<観点>）です。Unity 6.3 製カードゲーム「エナジーチャージ・デュエル」の
変更案 /home/claude/work/docs/PROPOSAL_v<X.Y>.md をレビューしてください。

## 背景
- ユーザーの依頼（原文）: 「<依頼>」
- 資料: docs/HANDOFF.md（今の状態）、docs/DEVELOPMENT.md（構成と手順）、docs/SPEC.md（今のルール）
- 関係するコード: <ファイル一覧>

## 見てほしいこと
1. <観点ごとの問い。例: この案でユーザーの依頼を満たせるか>
2. <例: 合否条件は機械で判定できるか>
3. 抜けている作業・リスク

## 出力
- /home/claude/work/docs/reviews/v<XY>_review_<A|B|C>.md
<共通の約束>
```

## Round2（相互レビュー。A・B・C に依頼）
```
あなたはレビュアー <A|B|C>（<観点>）です。v<X.Y> の Round1 で、ほかの 2 人が書いたレビューを読み、
相互レビューをしてください。

## 読むもの
- 変更案: docs/PROPOSAL_v<X.Y>.md
- 自分の Round1: docs/reviews/v<XY>_review_<自分>.md
- 相手の Round1: docs/reviews/v<XY>_review_<相手1>.md、v<XY>_review_<相手2>.md

## 書くこと
1. 相手の各 [必須] への賛否（同意／一部同意／反対）と理由。ID で参照する。
2. 意見が分かれている点への自分の決着案。
3. 3 人とも触れていない抜け。
4. 自分の指摘の取り下げ・格下げ。
5. この条件なら承認する、という最終条件の一覧。

## 出力
- /home/claude/work/docs/reviews/v<XY>_round2_<自分>.md
<共通の約束>
```
- 3 人の Round2 が揃ったら、メインが `v<XY>_round2.md`（まとめ）を書き、PROPOSAL の §9 に確定事項として反映する。

## 実装の依頼（D）
```
あなたは実装担当 D です。v<X.Y> のうち <範囲> を実装してください。仕様は
/home/claude/work/docs/PROPOSAL_v<X.Y>.md の §9（確定事項）が正です。

## 読むもの
- docs/DEVELOPMENT.md（構成・規約）、関係するチェックリスト（docs/checklists/）
- 関係するコード: <ファイル一覧>

## 作るもの
1. <型名・ファイル名・メニュー名を §9 のとおりに>

## 制約
- Core・AI・Sim は C# 9 / netstandard2.1、UnityEngine に依存しない。
- 変更してよいのは <範囲> だけ。ほかの担当（<メイン／E>）のファイルは触らない。
- 完了条件: bash tools/dev/check_all.sh がすべて OK（dotnet のテストは failed 0）。

## 報告
- 変更したファイル、追加したテスト、テスト結果（件数）を <15> 行以内で。PC への転送はしない。
```

## 資料の依頼（E）
```
あなたは資料担当 E です。日本語で書いてください。v<X.Y> の資料 <C1〜C5 など> を作ります。仕様は
/home/claude/work/docs/PROPOSAL_v<X.Y>.md の §9 が正です。ほかの担当が並行して作っているツールは、
§9 に書かれた名前（メニュー名、ファイル名、スクリプト名）で書いてください。

## 読むもの
- docs/: SPEC.md、HANDOFF.md、DEVELOPMENT.md、CHANGELOG.md、PROPOSAL_v<X.Y>.md、reviews/
- コード構成: EnergyChargeDuel/Assets/Scripts/、Assets/Editor/、tools/

## 作るもの
1. <ファイル名と、書く内容>

## 制約
- ソースコード（.cs）は変更しない。
- 数値は手で二重に書かない（テスト件数などは CHANGELOG と HANDOFF の最新の行だけ）。
- 行数の上限: DEVELOPMENT.md 250 行、各チェックリスト 80 行。

## 報告
- 作成・変更したファイルと要点を <15> 行以内で。PC への転送はしない。
```

## コードレビューの依頼（B・C）
```
あなたはレビュアー <B|C>（<観点>）です。v<X.Y> の実装をコードレビューしてください。
確定仕様は docs/PROPOSAL_v<X.Y>.md の §9 です。

## 対象
- <変更されたファイルの一覧>

## 見てほしいこと
1. §9 のとおりに実装されているか（合否条件を 1 つずつ）
2. <B: コンパイル・API・性能／C: テストの抜け・UX・ライセンス・資料との差分（release.md と DEVELOPMENT.md）>
3. 確かめたコマンドと結果（例: cd dotnet && bash build_tests.sh && dotnet out/Tests.dll）

## 出力
- /home/claude/work/docs/reviews/v<XY>_code_<B|C>.md（[必須] は「直さないとマージできない」もの）
<共通の約束>
```
- テストの実行のために `dotnet/out/` を作り直すのはよい（ソースは変えない）。
