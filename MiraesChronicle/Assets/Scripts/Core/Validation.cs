using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;

namespace MiraesChronicle.Core
{
    /// <summary>検証の結果 1 件。</summary>
    public sealed class ValidationIssue
    {
        public bool IsError;
        public string Code;
        public string Message;
        /// <summary>関係するカードの ID（省略可。カードに結び付かない問題は null）。T1 カードカタログで行を赤くするのに使う（v0.7b）。ToString には出さない。</summary>
        public string CardId;

        public ValidationIssue() { }
        public ValidationIssue(bool isError, string code, string message) { IsError = isError; Code = code; Message = message; }

        public override string ToString() { return (IsError ? "エラー " : "警告 ") + Code + ": " + Message; }
    }

    /// <summary>
    /// ProjectValidator の入力。ファイルの中身や一覧を文字列で渡す（ファイル I/O は呼び出し側が行う）。
    /// null の項目は「無い」として扱う（CardArtFiles・Licenses は空の一覧と同じ）。
    /// </summary>
    public sealed class ValidationInput
    {
        /// <summary>Assets/Resources/CardArt のファイル名（例 "fire_imp.png"）。</summary>
        public List<string> CardArtFiles = new List<string>();
        /// <summary>docs/art_manifest.tsv の本文。</summary>
        public string ArtManifest;
        /// <summary>docs/credits_header.txt の本文。渡すと、生成した CREDITS と正本（CreditsTxt）を比べる。</summary>
        public string CreditsHeader;
        /// <summary>docs/CREDITS.txt（正本）。</summary>
        public string CreditsTxt;
        /// <summary>docs/CREDITS.md。</summary>
        public string CreditsMd;
        /// <summary>Assets/Resources/Credits.txt。</summary>
        public string CreditsResources;
        /// <summary>ProjectSettings/ProjectVersion.txt の本文。</summary>
        public string ProjectVersion;
        public string GameVersionNumber = GameVersion.Number;
        public string GameVersionLabel = GameVersion.Label;
        /// <summary>docs/CHANGELOG.md の本文。</summary>
        public string Changelog;
        /// <summary>Assets/Resources/Fonts/MPLUS1p-Bold.ttf があるか。</summary>
        public bool FontExists;
        /// <summary>docs/licenses のファイル名（例 "OFL.txt"）。</summary>
        public List<string> Licenses = new List<string>();

        /// <summary>検証するカード（null なら CardDatabase.All）。</summary>
        public IList<CardDefinition> Cards;
        /// <summary>検証するプリセット（null なら DeckDefinitions.All）。</summary>
        public IList<DeckDefinition> Presets;
        /// <summary>効果文を作る関数（null なら CardText.Describe）。テストで差し替える。</summary>
        public Func<CardDefinition, string> Describe;
        /// <summary>カード以外で必要な絵（View が使う）。</summary>
        public List<string> RequiredExtraArt = DefaultExtraArt();

        /// <summary>card_back と、Rules.ColorOrder の全属性のアイコン（v0.8 で icon_earth・icon_dark が加わる）。</summary>
        public static List<string> DefaultExtraArt()
        {
            var l = new List<string> { "card_back" };
            foreach (var c in Rules.ColorOrder) l.Add(Rules.ColorIconKey(c));
            return l;
        }
    }

    /// <summary>art_manifest.tsv の 1 行。</summary>
    public sealed class ArtManifestRow
    {
        public string Key, Author, Icon, Source;
        /// <summary>ライセンスと備考（用途・改変・指定の表記など）。列が無ければ null。</summary>
        public string License, Note;
        /// <summary>CREDITS に書くファイル名（icon が Resources からのパスでなければカード絵）。</summary>
        public string FileName => Icon.Contains("/") ? Icon : "CardArt/" + Key + ".png";
        // 未入稿の予約行は素材の照合に使い、作者・出典が決まるまでクレジットに含めない。
        public bool IsGameIcon => Uri.TryCreate(Source, UriKind.Absolute, out var uri)
            && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps)
            && uri.Host.Equals("game-icons.net", StringComparison.OrdinalIgnoreCase);
        public bool IsPending => Author == "pending" && Source == "pending" && Icon == Key;
        public int Line;
    }

    /// <summary>art_manifest.tsv と credits_header.txt から CREDITS を作る（tools/dev/gen_credits.py と同じ規則）。</summary>
    public static class CreditsGenerator
    {
        public const string AuthorsPlaceholder = "{{AUTHORS}}";
        public const string IconsPlaceholder = "{{ICONS}}";
        /// <summary>ヘッダの中で、この接頭辞で始まる行は説明として捨てる。</summary>
        public const string CommentPrefix = "#!";

        /// <summary>manifest を読む。見出し行（key で始まる）と空行は飛ばす。列は key・author・icon・source と、省略できる license・note（MC-20261223-01）。
        /// 列が 4〜6 個でない行と、game-icons.net 以外で license の無い行は errors に入れる。</summary>
        public static List<ArtManifestRow> ParseManifest(string tsv, List<string> errors = null)
        {
            var rows = new List<ArtManifestRow>();
            if (string.IsNullOrEmpty(tsv)) return rows;
            var lines = Normalize(tsv).Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                var l = lines[i];
                if (l.Trim().Length == 0) continue;
                var f = l.Split('\t');
                if (i == 0 && f[0] == "key") continue;
                if (f.Length < 4 || f.Length > 6 || Array.Exists(f, x => x.Length == 0))
                {
                    if (errors != null) errors.Add((i + 1) + " 行目: 列が 4〜6 個でないか、空の列がある");
                    continue;
                }
                var row = new ArtManifestRow
                {
                    Key = f[0], Author = f[1], Icon = f[2], Source = f[3],
                    License = f.Length > 4 ? f[4] : null, Note = f.Length > 5 ? f[5] : null, Line = i + 1,
                };
                if (row.License == null && !row.IsGameIcon && !row.IsPending && errors != null)
                    errors.Add((i + 1) + " 行目: ライセンスの列がない: " + row.Key);
                rows.Add(row);
            }
            return rows;
        }

        /// <summary>作者名の表記（先頭を大文字にする。例 lorc → Lorc）。game-icons.net での表記が違う作者は対応表で直す
        /// （tools/dev/gen_credits.py の AUTHOR_DISPLAY と同じ内容にすること）。</summary>
        public static string AuthorName(string a)
        {
            if (string.IsNullOrEmpty(a)) return a;
            if (a == "darkzaitzev") return "DarkZaitzev";
            return char.ToUpperInvariant(a[0]) + a.Substring(1);
        }

        /// <summary>CREDITS の 1 素材分。game-icons.net は 1 行（例 "   - Lorc / imp  https://…  CC BY 3.0"）、
        /// それ以外はファイルごとに出典・作者・ライセンス・備考を 1 行ずつ書く（MC-20261223-01。license の無い古い 4 列の行は 1 行のまま）。</summary>
        public static string IconLine(ArtManifestRow r)
        {
            if (r.IsGameIcon || r.License == null) return "   - " + AuthorName(r.Author) + " / " + r.Icon + "  " + r.Source + (r.License != null ? "  " + r.License : "");
            return "   - " + r.FileName + "\n       出典: " + r.Source + "\n       作者: " + AuthorName(r.Author)
                + "\n       ライセンス: " + r.License + (r.Note != null ? "\n       備考: " + r.Note : "");
        }

        /// <summary>CREDITS の本文を作る。改行は LF。</summary>
        public static string Generate(string header, string manifestTsv)
        {
            var rows = ParseManifest(manifestTsv);
            rows.RemoveAll(r => r.IsPending);
            var other = string.Join("\n", rows.FindAll(r => !r.IsGameIcon).ConvertAll(IconLine));
            rows.RemoveAll(r => !r.IsGameIcon);
            var authors = new List<string>();
            foreach (var r in rows) { var a = AuthorName(r.Author); if (!authors.Contains(a)) authors.Add(a); }
            authors.Sort(string.CompareOrdinal);
            var icons = new StringBuilder();
            for (int i = 0; i < rows.Count; i++) { if (i > 0) icons.Append('\n'); icons.Append(IconLine(rows[i])); }
            var sb = new StringBuilder();
            foreach (var line in Normalize(header ?? "").Split('\n'))
            {
                if (line.StartsWith(CommentPrefix, StringComparison.Ordinal)) continue;
                if (sb.Length > 0) sb.Append('\n');
                if (line.Trim() == IconsPlaceholder) sb.Append(icons);
                else if (line.Trim() == "{{OTHER}}") sb.Append(other);
                else sb.Append(line.Replace(AuthorsPlaceholder, string.Join(", ", authors)));
            }
            return sb.ToString();
        }

        /// <summary>BOM を除き、改行を LF にそろえる。</summary>
        public static string Normalize(string s)
        {
            if (s == null) return null;
            if (s.Length > 0 && s[0] == '﻿') s = s.Substring(1);
            return s.Replace("\r\n", "\n").Replace('\r', '\n');
        }
    }

    /// <summary>プロジェクトの検証（PROPOSAL_v0.7 §9.2）。Unity にもファイル I/O にも依存しない。</summary>
    public static class ProjectValidator
    {
        // エラーのコード
        public const string ArtMissing = "ART_MISSING";
        public const string ArtUnused = "ART_UNUSED";                 // 警告
        public const string ManifestMissing = "MANIFEST_MISSING";
        public const string ManifestFormat = "MANIFEST_FORMAT";
        public const string ManifestDuplicate = "MANIFEST_DUPLICATE";
        public const string ManifestOrphan = "MANIFEST_ORPHAN";         // 警告
        public const string CreditsMissingFile = "CREDITS_FILE_MISSING";
        public const string CreditsManifest = "CREDITS_MANIFEST";       // manifest と CREDITS の行が一致しない
        public const string CreditsAuthors = "CREDITS_AUTHORS";
        public const string CreditsMismatch = "CREDITS_MISMATCH";       // 3 か所が一致しない
        public const string CreditsNotGenerated = "CREDITS_NOT_GENERATED"; // 正本が生成物と違う
        public const string EngineVersion = "ENGINE_VERSION";
        public const string ChangelogMissing = "CHANGELOG_MISSING";
        public const string ChangelogVersion = "CHANGELOG_VERSION";
        public const string GameVersionFormat = "GAMEVERSION_FORMAT";
        public const string LicenseCcBy = "LICENSE_CCBY";
        public const string LicenseOfl = "LICENSE_OFL";
        public const string FontMissing = "FONT_MISSING";
        public const string PresetInvalid = "PRESET_INVALID";
        public const string CardDuplicate = "CARD_DUPLICATE";
        public const string CardData = "CARD_DATA";
        public const string TextEmpty = "TEXT_EMPTY";
        public const string TextEnumName = "TEXT_ENUM";
        public const string TextAscii = "TEXT_ASCII";                 // 警告
        public const string FailTextEnumName = "FAILTEXT_ENUM";

        public const string FontFile = "MPLUS1p-Bold.ttf";
        public const string OflFile = "OFL.txt";
        public const string CcByFile = "CC-BY-3.0.txt";

        public static bool HasErrors(List<ValidationIssue> issues)
        {
            foreach (var i in issues) if (i.IsError) return true;
            return false;
        }

        public static List<ValidationIssue> Run(ValidationInput input)
        {
            if (input == null) throw new ArgumentNullException("input");
            var issues = new List<ValidationIssue>();
            Action<string, string> err = (c, m) => issues.Add(new ValidationIssue(true, c, m));
            Action<string, string> warn = (c, m) => issues.Add(new ValidationIssue(false, c, m));
            // カードに結び付く問題（CardId を埋める。v0.7b）
            Action<bool, string, string, string> at = (e, c, m, id) => issues.Add(new ValidationIssue(e, c, m) { CardId = id });
            IList<CardDefinition> cards = input.Cards ?? new List<CardDefinition>(CardDatabase.All);

            CheckCards(input, cards, err, warn, at);
            CheckPresets(input, err);
            var manifest = CheckArtAndManifest(input, cards, err, warn, at);
            CheckCredits(input, manifest, err);
            CheckVersions(input, err);
            CheckLicensesAndFont(input, err);
            return issues;
        }

        // ------------------------------------------------------------ カードとプリセット
        static readonly Type[] EnumTypes = { typeof(EffectKind), typeof(TargetRule), typeof(Trigger), typeof(Keyword), typeof(CardColor), typeof(CardType), typeof(FailReason), typeof(Zone) };
        static HashSet<string> enumNames;

        static HashSet<string> EnumNames()
        {
            if (enumNames != null) return enumNames;
            var s = new HashSet<string>();
            foreach (var t in EnumTypes) foreach (var n in Enum.GetNames(t)) if (n != "None") s.Add(n);
            enumNames = s;
            return s;
        }

        static readonly Regex AsciiWord = new Regex("[A-Za-z]{2,}");

        static void CheckCards(ValidationInput input, IList<CardDefinition> cards, Action<string, string> err, Action<string, string> warn, Action<bool, string, string, string> at)
        {
            var seen = new HashSet<string>();
            var describe = input.Describe ?? CardText.Describe;
            foreach (var c in cards)
            {
                if (c == null) continue;
                if (!seen.Add(c.Id)) at(true, CardDuplicate, "カード ID が重複しています: " + c.Id, c.Id);
                string text;
                try { text = describe(c) ?? ""; }
                catch (Exception ex) { at(true, TextEmpty, c.Id + "（" + c.Name + "）の効果文を作れません: " + ex.Message, c.Id); continue; }
                bool needsText = c.Type == CardType.Spell || c.Effects.Count > 0 || c.Keywords != Keyword.None;
                if (needsText && text.Trim().Length == 0) at(true, TextEmpty, c.Id + "（" + c.Name + "）の効果文が空です", c.Id);
                foreach (Match m in AsciiWord.Matches(text))
                {
                    if (EnumNames().Contains(m.Value)) at(true, TextEnumName, c.Id + "（" + c.Name + "）の効果文に英字の enum 名「" + m.Value + "」が出ています（Rules.Describe の書き忘れ）", c.Id);
                    else at(false, TextAscii, c.Id + "（" + c.Name + "）の効果文に英字「" + m.Value + "」があります", c.Id);
                }
            }
            if (input.Cards == null)
                foreach (var e in CardDatabase.Validate()) err(CardData, "カード定義: " + e);
            foreach (FailReason r in Enum.GetValues(typeof(FailReason)))
            {
                if (r == FailReason.None) continue;
                var t = Rules.FailText(r);
                if (t == r.ToString()) err(FailTextEnumName, "Rules.FailText に「" + r + "」の文言がありません");
            }
        }

        static void CheckPresets(ValidationInput input, Action<string, string> err)
        {
            if (input.Presets == null)
            {
                foreach (var e in DeckDefinitions.Validate()) err(PresetInvalid, "プリセット: " + e);
                return;
            }
            foreach (var d in input.Presets)
            {
                var chk = DeckRules.Check(d.Cards);
                foreach (var i in chk.Issues) err(PresetInvalid, "プリセット " + d.Id + ": " + i.Text);
            }
        }

        // ------------------------------------------------------------ 絵と manifest
        static List<ArtManifestRow> CheckArtAndManifest(ValidationInput input, IList<CardDefinition> cards, Action<string, string> err, Action<string, string> warn, Action<bool, string, string, string> at)
        {
            var files = new HashSet<string>();
            foreach (var f in input.CardArtFiles ?? new List<string>())
                if (f != null && f.EndsWith(".png", StringComparison.OrdinalIgnoreCase)) files.Add(f.Substring(0, f.Length - 4));
            var required = new List<string>();
            foreach (var c in cards) if (c != null && !string.IsNullOrEmpty(c.ArtKey) && !required.Contains(c.ArtKey)) required.Add(c.ArtKey);
            foreach (var k in input.RequiredExtraArt ?? new List<string>()) if (!required.Contains(k)) required.Add(k);
            // 絵のキー → 最初にそのキーを使うカードの ID（CardId を埋めるため）
            var cardOfArt = new Dictionary<string, string>();
            foreach (var c in cards) if (c != null && !string.IsNullOrEmpty(c.ArtKey) && !cardOfArt.ContainsKey(c.ArtKey)) cardOfArt[c.ArtKey] = c.Id;
            Func<string, string> cardOf = k => { string id; return cardOfArt.TryGetValue(k, out id) ? id : null; };

            // 未入稿の複合属性カード（交錯専用札を含む）に限り、予約中は属性色で代用できる。
            var formatErrors = new List<string>();
            var rows = CreditsGenerator.ParseManifest(input.ArtManifest, formatErrors);
            var pending = new HashSet<string>();
            foreach (var r in rows) if (r.IsPending) pending.Add(r.Key);
            var optional = new HashSet<string>();
            foreach (var c in cards)
                if (c != null && (c.IsFusionCard || c.IsMultiColor) && pending.Contains(c.ArtKey)) optional.Add(c.ArtKey);
            foreach (var k in required) if (!files.Contains(k) && !optional.Contains(k))
                at(true, ArtMissing, "絵がありません: Resources/CardArt/" + k + ".png", cardOf(k));
            var used = new HashSet<string>(required);
            foreach (var c in Rules.ColorOrder)
                used.Add("frame_" + Rules.ColorIconKey(c).Substring("icon_".Length));
            var unused = new List<string>();
            foreach (var f in files) if (!used.Contains(f)) unused.Add(f);
            unused.Sort(string.CompareOrdinal);
            foreach (var f in unused) warn(ArtUnused, "使われていない絵があります: Resources/CardArt/" + f + ".png");

            if (input.ArtManifest == null) { err(ManifestMissing, "art_manifest.tsv がありません"); return new List<ArtManifestRow>(); }
            foreach (var e in formatErrors) err(ManifestFormat, "art_manifest.tsv " + e);
            var keys = new HashSet<string>();
            foreach (var r in rows) if (!keys.Add(r.Key)) err(ManifestDuplicate, "art_manifest.tsv に同じキーが 2 行あります: " + r.Key);
            foreach (var f in files) if (!keys.Contains(f)) at(true, ManifestMissing, "art_manifest.tsv に行がありません: " + f + "（絵 " + f + ".png の作者と出典）", cardOf(f));
            foreach (var r in rows)
            {
                if (r.IsPending)
                {
                    if (files.Contains(r.Key)) warn(ManifestMissing, "入稿済みの絵の作者と出典を登録してください: " + r.Key);
                }
                else if (!files.Contains(r.Key)) warn(ManifestOrphan, "art_manifest.tsv の行に対応する絵がありません: " + r.Key);
            }
            rows.RemoveAll(r => r.IsPending);
            return rows;
        }

        // ------------------------------------------------------------ CREDITS
        static void CheckCredits(ValidationInput input, List<ArtManifestRow> manifest, Action<string, string> err)
        {
            if (input.CreditsTxt == null) { err(CreditsMissingFile, "docs/CREDITS.txt（正本）がありません"); return; }
            string canon = CreditsGenerator.Normalize(input.CreditsTxt);
            if (input.CreditsMd == null) err(CreditsMissingFile, "docs/CREDITS.md がありません");
            else if (CreditsGenerator.Normalize(input.CreditsMd) != canon) err(CreditsMismatch, "docs/CREDITS.md が正本（docs/CREDITS.txt）と違います" + FirstDiff(canon, CreditsGenerator.Normalize(input.CreditsMd)));
            if (input.CreditsResources == null) err(CreditsMissingFile, "Assets/Resources/Credits.txt がありません");
            else if (CreditsGenerator.Normalize(input.CreditsResources) != canon) err(CreditsMismatch, "Assets/Resources/Credits.txt が正本（docs/CREDITS.txt）と違います" + FirstDiff(canon, CreditsGenerator.Normalize(input.CreditsResources)));

            if (input.CreditsHeader != null && input.ArtManifest != null)
            {
                var gen = CreditsGenerator.Generate(input.CreditsHeader, input.ArtManifest);
                if (gen != canon) err(CreditsNotGenerated, "docs/CREDITS.txt が生成物（art_manifest.tsv と credits_header.txt から作ったもの）と違います。tools/dev/gen_credits.py で作り直してください" + FirstDiff(gen, canon));
            }

            string padded = "\n" + canon + "\n"; // 1 素材が複数行のこともあるので、行の並びごと探す
            var expected = new HashSet<string>();
            foreach (var r in manifest)
            {
                var l = CreditsGenerator.IconLine(r);
                expected.Add(l);
                if (!padded.Contains("\n" + l + "\n")) err(CreditsManifest, "CREDITS に manifest の行がありません: " + r.Key + "（" + l.Trim() + "）");
            }
            foreach (var l in canon.Split('\n'))
                if (l.StartsWith("   - ", StringComparison.Ordinal) && l.Contains("game-icons.net") && !expected.Contains(l))
                    err(CreditsManifest, "CREDITS のアイコンの行が manifest にありません: " + l.Trim());

            string madeBy = null;
            foreach (var l in canon.Split('\n')) if (l.Contains("Icons made by")) { madeBy = l; break; }
            var authors = new List<string>();
            foreach (var r in manifest) { if (!r.IsGameIcon) continue; var a = CreditsGenerator.AuthorName(r.Author); if (!authors.Contains(a)) authors.Add(a); }
            if (madeBy == null) { if (authors.Count > 0) err(CreditsAuthors, "CREDITS に「Icons made by …」の行がありません"); }
            else foreach (var a in authors) if (!Regex.IsMatch(madeBy, "\\b" + Regex.Escape(a) + "\\b")) err(CreditsAuthors, "CREDITS の「Icons made by」に作者 " + a + " がありません");

            // CC BY 3.0 の 3 点（ライセンス名と URL、改変の明記、推奨・承認でないことの注記）
            if (manifest.Exists(r => r.IsGameIcon))
            {
                if (!canon.Contains("CC BY 3.0") || !canon.Contains("creativecommons.org/licenses/by/3.0")) err(LicenseCcBy, "CREDITS に CC BY 3.0 のライセンス名と URL がありません");
                if (!canon.Contains("改変")) err(LicenseCcBy, "CREDITS に改変したことの明記がありません");
                if (!canon.Contains("推奨・承認")) err(LicenseCcBy, "CREDITS に「作者は推奨・承認するものではない」の注記がありません");
            }
            if (!canon.Contains("SIL Open Font License") || !canon.Contains("OFL.txt")) err(LicenseOfl, "CREDITS にフォントのライセンス（SIL Open Font License、licenses/OFL.txt）の表記がありません");

            // エンジンの版
            var pv = ProjectEditorVersion(input.ProjectVersion);
            if (pv == null) err(EngineVersion, "ProjectVersion.txt から m_EditorVersion を読めません");
            else
            {
                string engine = null;
                foreach (var l in canon.Split('\n')) if (l.Contains("エンジン:") || l.Contains("エンジン：")) { engine = l; break; }
                if (engine == null) err(EngineVersion, "CREDITS に「エンジン:」の行がありません");
                else if (!Regex.IsMatch(engine, "(?<![0-9A-Za-z.])" + Regex.Escape(pv) + "(?![0-9A-Za-z.])")) err(EngineVersion, "CREDITS のエンジン表記「" + engine.Trim() + "」が ProjectVersion.txt の " + pv + " と一致しません");
            }
        }

        static string FirstDiff(string a, string b)
        {
            var la = a.Split('\n'); var lb = b.Split('\n');
            int n = Math.Min(la.Length, lb.Length);
            for (int i = 0; i < n; i++) if (la[i] != lb[i]) return "（" + (i + 1) + " 行目: 「" + la[i].Trim() + "」と「" + lb[i].Trim() + "」）";
            return "（行数が違う: " + la.Length + " と " + lb.Length + "）";
        }

        /// <summary>ProjectVersion.txt の m_EditorVersion（例 6000.3.29f1）。読めなければ null。</summary>
        public static string ProjectEditorVersion(string projectVersionTxt)
        {
            if (string.IsNullOrEmpty(projectVersionTxt)) return null;
            var m = Regex.Match(CreditsGenerator.Normalize(projectVersionTxt), "^m_EditorVersion:\\s*(\\S+)\\s*$", RegexOptions.Multiline);
            return m.Success ? m.Groups[1].Value : null;
        }

        // ------------------------------------------------------------ 版
        static readonly Regex VersionHeading = new Regex("^##\\s+v?(\\d+\\.\\d+\\.\\d+)(?![0-9.])", RegexOptions.Multiline);

        /// <summary>CHANGELOG の最新の節（先頭の「## v1.2.0 …」）の版。無ければ null。</summary>
        public static string LatestChangelogVersion(string changelog)
        {
            if (string.IsNullOrEmpty(changelog)) return null;
            var m = VersionHeading.Match(CreditsGenerator.Normalize(changelog));
            return m.Success ? m.Groups[1].Value : null;
        }

        static void CheckVersions(ValidationInput input, Action<string, string> err)
        {
            var num = input.GameVersionNumber ?? "";
            var mm = Regex.Match(num, "^(\\d+)\\.(\\d+)\\.(\\d+)$");
            if (!mm.Success) err(GameVersionFormat, "GameVersion.Number「" + num + "」が x.y.z の形ではありません");
            else if (input.GameVersionLabel != "v" + mm.Groups[1].Value + "." + mm.Groups[2].Value)
                err(GameVersionFormat, "GameVersion.Label「" + input.GameVersionLabel + "」が Number「" + num + "」と合いません（v" + mm.Groups[1].Value + "." + mm.Groups[2].Value + " のはず）");

            if (input.Changelog == null) { err(ChangelogMissing, "docs/CHANGELOG.md がありません"); return; }
            var latest = LatestChangelogVersion(input.Changelog);
            if (latest == null) err(ChangelogVersion, "CHANGELOG に版の節（「## v" + num + " …」）がありません");
            else if (latest != num) err(ChangelogVersion, "CHANGELOG の最新の節が v" + latest + " で、GameVersion " + num + " と違います（先頭に「## v" + num + " …」の節を足してください）");
        }

        static void CheckLicensesAndFont(ValidationInput input, Action<string, string> err)
        {
            var lic = input.Licenses ?? new List<string>();
            if (!lic.Contains(OflFile)) err(LicenseOfl, "docs/licenses/" + OflFile + " がありません");
            if (!lic.Contains(CcByFile)) err(LicenseCcBy, "docs/licenses/" + CcByFile + " がありません");
            if (!input.FontExists) err(FontMissing, "フォントがありません: Assets/Resources/Fonts/" + FontFile);
        }
    }
}
