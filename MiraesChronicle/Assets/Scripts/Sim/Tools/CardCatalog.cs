using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using MiraesChronicle.Core;

namespace MiraesChronicle.Sim
{
    /// <summary>カードカタログの 1 行（T1 の表と docs/cards.csv の 1 行）。</summary>
    public sealed class CardCatalogRow
    {
        public string Id;
        public string Name;
        public CardColor Color;
        /// <summary>属性の日本語名（炎・水…）。</summary>
        public string ColorName;
        public int Cost;
        public CardType Type;
        /// <summary>種類の表示名（ユニット・スペル・トークン）。トークンは type 列で区別する（§9.3）。</summary>
        public string TypeName;
        /// <summary>ユニット（トークンを含む）なら true。攻撃・体力の列はユニットだけ値を持ち、スペルは空欄。</summary>
        public bool IsUnit;
        public int Atk;
        public int Hp;
        /// <summary>キーワードの日本語名を " / " でつないだもの（無ければ空）。</summary>
        public string Keywords;
        /// <summary>効果文（改行は " / " に置き換え済み）。</summary>
        public string Text;
        public bool IsToken;
        public string ArtKey;
        /// <summary>Resources/CardArt/&lt;ArtKey&gt;.png がある。</summary>
        public bool HasArt;
        /// <summary>art_manifest.tsv の作者（表示名。行が無ければ空）。</summary>
        public string Author;
        /// <summary>art_manifest.tsv のアイコン名（行が無ければ空）。</summary>
        public string Icon;
        /// <summary>全プリセット（DeckDefinitions）での採用枚数の合計。LegacyDecks は数えない。</summary>
        public int Copies;
        /// <summary>採用しているプリセットの数。</summary>
        public int Decks;
        /// <summary>この行の問題（絵が無い・manifest に無い・効果文が空。エディタは ProjectValidator の CardId 付きの問題も足す）。表示用で CSV には入れない。</summary>
        public List<string> Problems = new List<string>();
        public bool HasProblem { get { return Problems.Count > 0; } }
    }

    /// <summary>
    /// T1 カードカタログ（PROPOSAL_v0.7b §9.3）。ファイルは読み書きしない純粋関数。
    /// docs/cards.csv の正本はコンテナの `dotnet out/Tests.dll --root . --catalog docs/cards.csv` で作る（エディタの「CSV に書き出し」は logs/cards.csv）。
    /// CSV: UTF-8 の BOM 1 つ（文字列の先頭）、改行は CRLF 固定（Environment.NewLine・AppendLine は使わない）、RFC 4180 の引用、数値は InvariantCulture、
    /// 行は渡したカードの順（既定は CardDatabase.All の順）、先頭が = + - @ のセルは ' を付ける。日時や検証結果は入れない（毎回同じ中身）。
    /// 書き出すときは new UTF8Encoding(false) を使う（Encoding.UTF8 だと BOM が 2 つになる）。
    /// </summary>
    public static class CardCatalog
    {
        public const string Bom = "\uFEFF";
        public const string NewLine = "\r\n";
        /// <summary>キーワードと効果文の改行をつなぐ文字列。</summary>
        public const string Joiner = " / ";
        /// <summary>CSV の見出し（列の順。§9.3）。</summary>
        public static readonly string[] Columns =
        {
            "id", "name", "color", "cost", "type", "attack", "health", "keywords", "text", "art", "art_author", "art_icon", "preset_copies", "preset_decks",
        };

        public const string TypeUnit = "ユニット";
        public const string TypeSpell = "スペル";
        public const string TypeToken = "トークン";

        public const string ProblemNoArt = "絵がありません";
        public const string ProblemNoManifest = "art_manifest.tsv に行がありません";
        public const string ProblemEmptyText = "効果文が空です";

        /// <summary>
        /// 行を作る（B-T1-4）。cards・decks が null なら CardDatabase.All・DeckDefinitions.All（LegacyDecks は数えない）。
        /// artManifestTsv は docs/art_manifest.tsv の本文（無ければ null）、cardArtFiles は Resources/CardArt のファイル名（"fire_imp.png" など。パスや .meta が混じってもよい）。
        /// 行は cards の順。describe は効果文を作る関数（null なら CardText.Describe。テストで差し替える）。
        /// </summary>
        public static List<CardCatalogRow> Build(IEnumerable<CardDefinition> cards, IEnumerable<DeckDefinition> decks, string artManifestTsv, IEnumerable<string> cardArtFiles,
            Func<CardDefinition, string> describe = null)
        {
            if (cards == null) cards = CardDatabase.All;
            if (decks == null) decks = DeckDefinitions.All;
            if (describe == null) describe = CardText.Describe;

            var art = new HashSet<string>(StringComparer.Ordinal);
            if (cardArtFiles != null)
                foreach (var f in cardArtFiles)
                {
                    if (f == null) continue;
                    int k = Math.Max(f.LastIndexOf('/'), f.LastIndexOf('\\'));
                    string name = k >= 0 ? f.Substring(k + 1) : f;
                    if (name.EndsWith(".png", StringComparison.OrdinalIgnoreCase)) art.Add(name.Substring(0, name.Length - 4));
                }
            var manifest = new Dictionary<string, ArtManifestRow>(StringComparer.Ordinal);
            foreach (var r in CreditsGenerator.ParseManifest(artManifestTsv)) if (!manifest.ContainsKey(r.Key)) manifest[r.Key] = r;

            // 採用枚数（Dictionary は引くだけで列挙しない。行の順は cards の順）
            var copies = new Dictionary<string, int>(StringComparer.Ordinal);
            var deckCount = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var d in decks)
            {
                if (d == null || d.Cards == null) continue;
                var inDeck = new HashSet<string>(StringComparer.Ordinal);
                foreach (var id in d.Cards)
                {
                    if (id == null) continue;
                    int c; copies.TryGetValue(id, out c); copies[id] = c + 1;
                    if (inDeck.Add(id)) { int n; deckCount.TryGetValue(id, out n); deckCount[id] = n + 1; }
                }
            }

            var rows = new List<CardCatalogRow>();
            foreach (var c in cards)
            {
                if (c == null) continue;
                bool unit = c.Type == CardType.Unit;
                var row = new CardCatalogRow
                {
                    Id = c.Id ?? "", Name = c.Name ?? "", Color = c.Color, ColorName = Rules.ColorName(c.Color), Cost = c.Cost, Type = c.Type,
                    TypeName = c.IsToken ? TypeToken : unit ? TypeUnit : TypeSpell, IsUnit = unit,
                    Atk = c.Atk, Hp = c.Hp, Keywords = KeywordText(c.Keywords), IsToken = c.IsToken, ArtKey = c.ArtKey ?? "",
                };
                string text;
                try { text = describe(c) ?? ""; }
                catch (Exception) { text = ""; }
                row.Text = OneLine(text);
                bool needsText = c.Type == CardType.Spell || (c.Effects != null && c.Effects.Count > 0) || c.Keywords != Keyword.None;
                row.HasArt = row.ArtKey.Length > 0 && art.Contains(row.ArtKey);
                ArtManifestRow m;
                if (row.ArtKey.Length > 0 && manifest.TryGetValue(row.ArtKey, out m)) { row.Author = CreditsGenerator.AuthorName(m.Author) ?? ""; row.Icon = m.Icon ?? ""; }
                else { row.Author = ""; row.Icon = ""; }
                int cp; copies.TryGetValue(row.Id, out cp); row.Copies = cp;
                int dc; deckCount.TryGetValue(row.Id, out dc); row.Decks = dc;
                if (!row.HasArt) row.Problems.Add(ProblemNoArt);
                if (row.Author.Length == 0) row.Problems.Add(ProblemNoManifest);
                if (needsText && row.Text.Trim().Length == 0) row.Problems.Add(ProblemEmptyText);
                rows.Add(row);
            }
            return rows;
        }

        /// <summary>CSV の本文（BOM 付き、CRLF）。</summary>
        public static string ToCsv(IList<CardCatalogRow> rows)
        {
            var inv = CultureInfo.InvariantCulture;
            var sb = new StringBuilder();
            sb.Append(Bom);
            Line(sb, Columns);
            if (rows != null)
                foreach (var r in rows)
                    Line(sb, new[]
                    {
                        r.Id, r.Name, r.ColorName, r.Cost.ToString(inv), r.TypeName,
                        r.IsUnit ? r.Atk.ToString(inv) : "", r.IsUnit ? r.Hp.ToString(inv) : "",
                        r.Keywords, r.Text, r.HasArt ? "yes" : "no", r.Author, r.Icon,
                        r.Copies.ToString(inv), r.Decks.ToString(inv),
                    });
            return sb.ToString();
        }

        /// <summary>今のカード・プリセットで Build と ToCsv をまとめて行う（dotnet の --catalog とエディタの「CSV に書き出し」はこれを呼ぶ）。</summary>
        public static string ToCsv(string artManifestTsv, IEnumerable<string> cardArtFiles)
        {
            return ToCsv(Build(null, null, artManifestTsv, cardArtFiles));
        }

        /// <summary>キーワードの日本語名を " / " でつなぐ（Rules.KeywordNames の順）。</summary>
        public static string KeywordText(Keyword k)
        {
            string s = Rules.KeywordNames(k);
            if (string.IsNullOrEmpty(s)) return "";
            return string.Join(Joiner, s.Split('・'));
        }

        /// <summary>効果文を 1 行にする（CRLF・CR・LF を " / " に）。</summary>
        public static string OneLine(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return s.Replace("\r\n", "\n").Replace('\r', '\n').Replace("\n", Joiner);
        }

        /// <summary>CSV の 1 セル: 先頭が = + - @ なら ' を付け、, " CR LF を含めば " で囲む（" は "" に）。</summary>
        public static string CsvCell(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            char c0 = s[0];
            if (c0 == '=' || c0 == '+' || c0 == '-' || c0 == '@') s = "'" + s;
            if (s.IndexOfAny(new[] { ',', '"', '\r', '\n' }) >= 0) s = "\"" + s.Replace("\"", "\"\"") + "\"";
            return s;
        }

        static void Line(StringBuilder sb, string[] cells)
        {
            for (int i = 0; i < cells.Length; i++) { if (i > 0) sb.Append(','); sb.Append(CsvCell(cells[i])); }
            sb.Append(NewLine);
        }
    }
}
