using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace MiraesChronicle.Core
{
    /// <summary>ユーザーが作ったデッキ（作りかけも含む）。</summary>
    public sealed class UserDeck
    {
        public string Id;
        public string Name;
        public List<string> Cards = new List<string>();
        public long UpdatedMs;   // Unix 時刻（ミリ秒、UTC）

        public UserDeck Clone()
        {
            return new UserDeck { Id = Id, Name = Name, Cards = Cards != null ? new List<string>(Cards) : new List<string>(), UpdatedMs = UpdatedMs };
        }

        /// <summary>新しい Id（Guid の "N" 形式）。</summary>
        public static string NewId() { return Guid.NewGuid().ToString("N"); }

        /// <summary>現在時刻（Unix ミリ秒、UTC）。</summary>
        public static long NowMs() { return DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(); }

        /// <summary>新しいデッキを作る。newId と clock はテストで差し替える用（null なら Guid と現在時刻）。</summary>
        public static UserDeck Create(string name, IEnumerable<string> cards, Func<string> newId = null, Func<long> clock = null)
        {
            var d = new UserDeck
            {
                Id = newId != null ? newId() : NewId(),
                Name = UserDeckCodec.SanitizeName(name),
                Cards = cards != null ? new List<string>(cards) : new List<string>(),
                UpdatedMs = clock != null ? clock() : NowMs(),
            };
            d.Cards.Sort(DeckRules.CanonicalOrder);
            return d;
        }
    }

    /// <summary>UserDeckCodec.Decode の結果。</summary>
    public sealed class DecodeResult
    {
        public List<UserDeck> Decks = new List<UserDeck>();
        /// <summary>1 行目が「ECD-DECKS &lt;版&gt;」で、版が 1 以上なら true（空のファイルも true）。</summary>
        public bool HeaderOk;
        /// <summary>今より新しい版のファイル。閲覧のみ（保存しないこと）。</summary>
        public bool ReadOnly;
        /// <summary>読めずに捨てた行（壊れた card 行、デッキの外の card 行、31 個目以降のデッキの行）。</summary>
        public int SkippedLines;
        /// <summary>存在しないカード ID として捨てた枚数。</summary>
        public int DroppedUnknown;
        /// <summary>上限（Rules.DeckSizeMax）を超えた枚数を切り詰めた card 行の数（合算後の切り詰めも含む）。</summary>
        public int ClampedCounts;
        /// <summary>上限（Rules.MaxUserDecks）を超えて捨てたデッキの数。</summary>
        public int DroppedDecks;
        /// <summary>ヘッダの版（読めなければ 0）。</summary>
        public int Version;
        /// <summary>利用者向けの説明（日本語）。</summary>
        public List<string> Notes = new List<string>();

        /// <summary>読み込みで何かを捨てた・変えた（最初の保存の前に退避すべき）。</summary>
        public bool NeedsBackup { get { return !HeaderOk || SkippedLines > 0 || DroppedUnknown > 0 || ClampedCounts > 0 || DroppedDecks > 0; } }
    }

    /// <summary>
    /// decks.txt の読み書き（文字列 ⇔ オブジェクトの純関数）。形式:
    /// <code>
    /// ECD-DECKS\t1
    /// deck\t&lt;id&gt;\t&lt;name&gt;\t&lt;updatedMs&gt;
    /// card\t&lt;cardId&gt;\t&lt;count&gt;
    /// end
    /// </code>
    /// </summary>
    public static class UserDeckCodec
    {
        public const string Magic = "ECD-DECKS";
        public const int Version = 1;
        public const string DefaultNameBase = "マイデッキ";
        public const string CopySuffix = "（コピー）";

        // ---------------------------------------------------------------- Encode
        public static string Encode(IList<UserDeck> decks)
        {
            var sb = new StringBuilder();
            sb.Append(Magic).Append('\t').Append(Version.ToString(CultureInfo.InvariantCulture)).Append('\n');
            if (decks != null)
                foreach (var d in decks)
                {
                    if (d == null) continue;
                    sb.Append("deck\t").Append(Field(d.Id)).Append('\t').Append(SanitizeName(d.Name)).Append('\t')
                      .Append(d.UpdatedMs.ToString(CultureInfo.InvariantCulture)).Append('\n');
                    foreach (var kv in DeckRules.Tally(d.Cards))
                    {
                        string id = Field(kv.Key);
                        if (id.Length == 0) continue;
                        sb.Append("card\t").Append(id).Append('\t').Append(kv.Value.ToString(CultureInfo.InvariantCulture)).Append('\n');
                    }
                    sb.Append("end\n");
                }
            return sb.ToString();
        }

        /// <summary>id 欄に書けない文字（制御文字・空白）を除く。</summary>
        static string Field(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            var sb = new StringBuilder(s.Length);
            foreach (char c in s) if (!char.IsControl(c) && !char.IsWhiteSpace(c)) sb.Append(c);
            return sb.ToString();
        }

        // ---------------------------------------------------------------- Decode
        /// <summary>文字列を読む。newId は重複・欠けた deck id に振る新しい id（null なら Guid "N"）。</summary>
        public static DecodeResult Decode(string text, Func<string> newId = null)
        {
            var r = new DecodeResult();
            if (newId == null) newId = UserDeck.NewId;
            if (text == null) text = "";
            if (text.Length > 0 && text[0] == (char)0xFEFF) text = text.Substring(1);

            var lines = text.Split('\n');
            int last = lines.Length;
            while (last > 0 && lines[last - 1].Trim().Length == 0) last--;
            if (last == 0)
            {
                r.HeaderOk = true; r.Version = Version;
                r.Notes.Add("ファイルが空です");
                return r;
            }

            // ヘッダ
            var head = SplitFields(StripCr(lines[0]));
            int ver;
            if (head.Length != 2 || head[0] != Magic || !TryParseUInt(head[1], out ver) || ver < 1)
            {
                r.HeaderOk = false;
                r.Notes.Add("デッキファイルの形式が違うため読み込めませんでした（1行目が「" + Magic + " " + Version + "」ではありません）");
                return r;
            }
            r.HeaderOk = true; r.Version = ver;
            if (ver > Version)
            {
                r.ReadOnly = true;
                r.Notes.Add("新しいバージョン（" + ver + "）のデッキファイルです。閲覧のみで、保存・編集はできません");
            }

            var ids = new HashSet<string>(StringComparer.Ordinal);
            var names = new List<string>();
            DeckBuilder cur = null;
            bool discarding = false;       // 上限を超えたデッキの行を読み飛ばしている
            int clampNotes = 0, skipNotes = 0;

            for (int li = 1; li < last; li++)
            {
                string line = StripCr(lines[li]);
                if (line.Trim().Length == 0) continue;
                var f = SplitFields(line);
                string kind = f[0];

                if (kind == "deck")
                {
                    if (cur != null) { Finish(cur, r, ids, names, newId); cur = null; r.Notes.Add("デッキ「" + LastName(r) + "」の end がありません（次の deck 行まで読み込みました）"); }
                    if (r.Decks.Count >= Rules.MaxUserDecks)
                    {
                            discarding = true;
                        r.DroppedDecks++; r.SkippedLines++;
                        continue;
                    }
                    discarding = false;
                    cur = new DeckBuilder(li + 1);
                    if (f.Length >= 2) cur.Id = Field(f[1]);
                    long ms;
                    if (line.IndexOf('\t') >= 0)
                    {
                        if (f.Length >= 3) cur.Name = f[2];
                        if (f.Length >= 4 && TryParseMs(f[3], out ms)) cur.UpdatedMs = ms;
                    }
                    else if (f.Length >= 3)
                    {
                        // 半角スペース区切り（手で編集した場合）: 最後の欄が数字なら更新時刻、間は名前
                        int end = f.Length;
                        if (f.Length >= 4 && TryParseMs(f[f.Length - 1], out ms)) { cur.UpdatedMs = ms; end--; }
                        cur.Name = string.Join(" ", f, 2, end - 2);
                    }
                    continue;
                }
                if (discarding)
                {
                    r.SkippedLines++;
                    if (kind == "end") discarding = false;
                    continue;
                }
                if (kind == "end")
                {
                    if (cur != null) { Finish(cur, r, ids, names, newId); cur = null; }
                    continue;
                }
                if (kind == "card")
                {
                    string why = null;
                    int n = 0;
                    if (cur == null) why = "デッキの外にある card 行";
                    else if (f.Length < 3 || Field(f[1]).Length == 0) why = "項目が足りない card 行";
                    else
                    {
                        bool huge;
                        if (!TryParseCount(f[2], out n, out huge)) why = "枚数が数字でない card 行";
                        else if (!huge && n <= 0) why = "枚数が0以下の card 行";
                        else if (huge || n > Rules.DeckSizeMax)
                        {
                            n = Rules.DeckSizeMax; r.ClampedCounts++;
                            if (clampNotes++ < 5) r.Notes.Add((li + 1) + "行目: 枚数が多すぎるため" + Rules.DeckSizeMax + "枚にしました");
                        }
                    }
                    if (why != null)
                    {
                        r.SkippedLines++;
                        if (skipNotes++ < 5) r.Notes.Add((li + 1) + "行目: " + why + "を読み飛ばしました");
                        continue;
                    }
                    cur.Add(Field(f[1]), n, r);
                    continue;
                }
                // 知らない行種別（将来の拡張用）は黙って無視する
            }
            if (cur != null)
            {
                Finish(cur, r, ids, names, newId);
                r.Notes.Add("デッキ「" + LastName(r) + "」の end がありません（ファイルの最後まで読み込みました）");
            }
            if (clampNotes > 5) r.Notes.Add("ほかに枚数を切り詰めた行が" + (clampNotes - 5) + "行あります");
            if (skipNotes > 5) r.Notes.Add("ほかに読み飛ばした行が" + (skipNotes - 5) + "行あります");
            if (r.DroppedDecks > 0) r.Notes.Add("デッキは最大" + Rules.MaxUserDecks + "個のため、" + (Rules.MaxUserDecks + 1) + "個目以降の" + r.DroppedDecks + "個を読み込みませんでした");
            if (r.DroppedUnknown > 0) r.Notes.Add("存在しないカード" + r.DroppedUnknown + "枚を除外しました");
            return r;
        }

        sealed class DeckBuilder
        {
            public readonly int LineNo;
            public string Id = "";
            public string Name = "";
            public long UpdatedMs;
            public readonly Dictionary<string, int> Counts = new Dictionary<string, int>(StringComparer.Ordinal);
            public readonly List<string> Order = new List<string>();
            public DeckBuilder(int lineNo) { LineNo = lineNo; }

            public void Add(string id, int n, DecodeResult r)
            {
                if (!CardDatabase.Exists(id))
                {
                    r.DroppedUnknown += n;
                    return;
                }
                int have;
                if (!Counts.TryGetValue(id, out have)) Order.Add(id);
                int sum = have + n;
                if (sum > Rules.DeckSizeMax) { sum = Rules.DeckSizeMax; r.ClampedCounts++; }
                Counts[id] = sum;
            }
        }

        static void Finish(DeckBuilder b, DecodeResult r, HashSet<string> ids, List<string> names, Func<string> newId)
        {
            string id = b.Id;
            if (id.Length == 0 || ids.Contains(id))
            {
                bool dup = id.Length > 0;
                int guard = 0;
                do { id = Field(newId()); } while ((id.Length == 0 || ids.Contains(id)) && ++guard < 100);
                if (id.Length == 0 || ids.Contains(id)) id = UserDeck.NewId();
                if (dup) r.Notes.Add(b.LineNo + "行目: デッキの id が重複していたため、新しい id を振りました");
            }
            ids.Add(id);
            string name = SanitizeName(b.Name);
            if (name.Length == 0) name = DefaultName(names);
            names.Add(name);
            var cards = new List<string>();
            b.Order.Sort(DeckRules.CanonicalOrder);
            foreach (var cid in b.Order) for (int k = 0; k < b.Counts[cid]; k++) cards.Add(cid);
            r.Decks.Add(new UserDeck { Id = id, Name = name, Cards = cards, UpdatedMs = b.UpdatedMs });
        }

        static string LastName(DecodeResult r) { return r.Decks.Count > 0 ? r.Decks[r.Decks.Count - 1].Name : ""; }

        static string StripCr(string s) { return s.Length > 0 && s[s.Length - 1] == '\r' ? s.Substring(0, s.Length - 1) : s; }

        /// <summary>タブで分ける。タブが無い行は半角スペースで分ける（手で編集した場合の救済）。</summary>
        static string[] SplitFields(string line)
        {
            if (line.IndexOf('\t') >= 0) return line.Split('\t');
            return line.Trim().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
        }

        static bool AllDigits(string s)
        {
            if (s.Length == 0) return false;
            foreach (char c in s) if (c < '0' || c > '9') return false;
            return true;
        }

        static bool TryParseMs(string s, out long v)
        {
            return long.TryParse(s.Trim(), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out v);
        }

        static bool TryParseUInt(string s, out int v)
        {
            v = 0;
            s = s.Trim();
            return AllDigits(s) && int.TryParse(s, NumberStyles.None, CultureInfo.InvariantCulture, out v);
        }

        /// <summary>ASCII 数字だけを受け付ける。int に収まらない桁数は huge=true。</summary>
        static bool TryParseCount(string s, out int v, out bool huge)
        {
            v = 0; huge = false;
            s = s.Trim();
            if (!AllDigits(s)) return false;
            if (int.TryParse(s, NumberStyles.None, CultureInfo.InvariantCulture, out v)) return true;
            huge = true; v = int.MaxValue;
            return true;
        }

        // ---------------------------------------------------------------- 名前
        /// <summary>制御文字・タブ・改行・行区切り・対になっていないサロゲートを除き、前後の空白（U+3000 も含む）を削る。
        /// Rules.DeckNameMax（char 数）で切るとき、サロゲートペアを壊さない。</summary>
        public static string SanitizeName(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            var sb = new StringBuilder(s.Length);
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (char.IsHighSurrogate(c))
                {
                    if (i + 1 < s.Length && char.IsLowSurrogate(s[i + 1])) { sb.Append(c).Append(s[i + 1]); i++; }
                    continue;
                }
                if (char.IsLowSurrogate(c)) continue;
                if (char.IsControl(c) || c == (char)0x2028 || c == (char)0x2029 || c == (char)0xFEFF) continue;
                sb.Append(c);
            }
            return Cut(sb.ToString().Trim(), Rules.DeckNameMax);
        }

        /// <summary>max char 以下に切る（サロゲートペアの途中では切らない）。後ろの空白も削る。</summary>
        static string Cut(string s, int max)
        {
            if (s.Length <= max) return s;
            int n = max;
            if (n > 0 && char.IsHighSurrogate(s[n - 1])) n--;
            return s.Substring(0, n).TrimEnd();
        }

        /// <summary>「マイデッキN」。N は既存の名前で使われていない最小の番号（1 から）。</summary>
        public static string DefaultName(IEnumerable<string> existing)
        {
            var used = NameSet(existing);
            for (int n = 1; ; n++)
            {
                string s = DefaultNameBase + n.ToString(CultureInfo.InvariantCulture);
                if (!used.Contains(s)) return s;
            }
        }

        /// <summary>「名前（コピー）」。16 文字に収まるよう元の名前を切る。同じ名前があれば「（コピー2）」…にする。</summary>
        public static string CopyName(string name, IEnumerable<string> existing)
        {
            var used = NameSet(existing);
            string baseName = SanitizeName(name);
            if (baseName.Length == 0) baseName = DefaultNameBase;
            for (int n = 1; ; n++)
            {
                string suffix = n == 1 ? CopySuffix : "（コピー" + n.ToString(CultureInfo.InvariantCulture) + "）";
                string s = Cut(baseName, Rules.DeckNameMax - suffix.Length) + suffix;
                if (!used.Contains(s) || n >= 1000) return s;
            }
        }

        static HashSet<string> NameSet(IEnumerable<string> existing)
        {
            var set = new HashSet<string>(StringComparer.Ordinal);
            if (existing != null) foreach (var e in existing) set.Add(SanitizeName(e));
            return set;
        }
    }
}
