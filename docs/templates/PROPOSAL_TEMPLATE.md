# PROPOSAL vX.Y — <題名>
<!-- 保存先: docs/PROPOSAL_vX.Y.md。全体で 200 行以内。§1〜§8 はレビュー前の案、§9 はレビュー後の確定事項。 -->

## 0. 依頼（原文）
「<ユーザーの依頼をそのまま貼る>」
- ユーザーが選んだこと・決めたこと（あれば）:

## 1. 前提（現状）
- 関係するコードと資料（ファイル名と行。例: Core/GameEngine.cs L459）:
- 今の動き・今の手間:

## 2. 変更内容
### 2.1 Core（ルール・データ。noEngineReferences）
### 2.2 AI・Sim
### 2.3 View（画面・演出・AutoTest）
### 2.4 Editor・tools
### 2.5 資料（SPEC・CHANGELOG・HANDOFF・チェックリスト）

## 3. 対象外（今回やらないことと理由）
-

## 4. テスト（合否条件）
- `bash tools/dev/check_all.sh` がすべて OK
- 単体テスト: 足すテストの一覧
- シミュレーション: 試合数・seed・判定（例外 0、上限到達 0、総合勝率 35〜65%、先攻勝率 45〜55%）
- エディタ: `EnergyCharge/Run AutoTest (Play Mode)` が errors=0。必要なら `EnergyCharge/Build + Player AutoTest`
- 目で見る確認:

## 5. リスクと戻し方
-

## 6. 体制
- A（観点）／B（観点）／C（観点）がレビュー。実装は D（担当範囲）・メイン（担当範囲）、資料は E。
- コードレビューは B と C。

---

# 9. 確定事項（Round1・Round2 の反映。docs/reviews/vXY_round2.md）
以下は §1〜§8 より優先する。
## 9.0 範囲（今回／次回）
## 9.1 〜（確定した仕様。型名・メニュー名・ファイル名・合否条件を具体的に）
## 9.N 実装体制
