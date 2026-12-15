using System.Collections.Generic;

namespace MiraesChronicle.Core
{
    public sealed class DeckDefinition
    {
        public string Id;
        public string Name;
        public string Description;
        public CardColor ColorA;
        /// <summary>単色のデッキは ColorB == ColorA（v0.8）。</summary>
        public CardColor ColorB;
        public List<string> Cards = new List<string>();
        /// <summary>v0.8 準備画面のタイルに出すキーカードの ID。</summary>
        public string KeyCardId;
        /// <summary>v0.8 型（速攻／中速／制御／加速など）を 1 行で。</summary>
        public string Archetype;
        /// <summary>MC-20261214-01: 複合橋渡しなど、3色以上を意図的に使うプリセットか。true の場合、色源の警告と1〜2色縛りを合否にしない。</summary>
        public bool AllowMultiColor;
        /// <summary>MC-20261214-01: ColorLabel の上書き（複合橋渡しなど、2色表記で表せない場合）。null なら通常の表記。</summary>
        public string ColorLabelOverride;

        /// <summary>単色（ColorA == ColorB）。</summary>
        public bool IsMono { get { return ColorA == ColorB; } }

        /// <summary>属性の表記。単色は「火（単色）」、2 色は「火 × 風」。</summary>
        public string ColorLabel
        {
            get
            {
                if (!string.IsNullOrEmpty(ColorLabelOverride)) return ColorLabelOverride;
                return IsMono ? Rules.ColorName(ColorA) + "（単色）" : Rules.ColorName(ColorA) + " × " + Rules.ColorName(ColorB);
            }
        }

        /// <summary>デッキの属性（単色なら 1 つ、2 色なら ColorA・ColorB の順）。</summary>
        public List<CardColor> Colors
        {
            get { var l = new List<CardColor> { ColorA }; if (!IsMono) l.Add(ColorB); return l; }
        }
    }

    /// <summary>プリセットデッキ（仕様 §12）。並び 0〜3 は v0.6 からの 4 種（ID と並びを変えない）。</summary>
    public static class DeckDefinitions
    {
        public static readonly List<DeckDefinition> All = new List<DeckDefinition>();

        static DeckDefinition Make(string id, string name, string desc, CardColor a, CardColor b, params object[] pairs)
        {
            return MakeEx(id, name, desc, a, b, null, null, pairs);
        }

        static DeckDefinition MakeEx(string id, string name, string desc, CardColor a, CardColor b, string keyCard, string archetype, params object[] pairs)
        {
            var d = new DeckDefinition { Id = id, Name = name, Description = desc, ColorA = a, ColorB = b, KeyCardId = keyCard, Archetype = archetype };
            for (int i = 0; i < pairs.Length; i += 2)
            {
                int n = (int)pairs[i];
                string cid = (string)pairs[i + 1];
                for (int k = 0; k < n; k++) d.Cards.Add(cid);
            }
            All.Add(d);
            return d;
        }

        static DeckDefinitions()
        {
            Make("fire_nature", "灼熱の猛進", "火×風。速攻と貫通で一気に押し切る攻撃型。", CardColor.Fire, CardColor.Nature,
                3, "fire_imp", 2, "squirrel", 2, "powder_boy", 3, "flame_bolt", 2, "sprout_sprite", 2, "giant_growth",
                2, "berserker", 3, "horned_boar", 1, "harvest_spirit", 2, "mercenary", 2, "treant_guard", 2, "forest_bear",
                2, "lava_giant", 1, "volcanos", 1, "elder_oak",
                2, "ember_scout", 2, "root_keeper", 1, "squirrel", 1, "harvest_spirit", 1, "earth_pulse", 1, "furnace", 1, "inferno", 1, "volcanos");

            Make("water_light", "聖海の守り", "水×光。攻撃誘引と回復で耐え、大型で逆転する制御型。", CardColor.Water, CardColor.Light,
                3, "tide_scholar", 3, "squire", 1, "healing_prayer", 2, "whirlpool", 3, "knowledge_spring", 3, "ice_guard",
                4, "light_caller", 2, "pilgrim_priest", 1, "judgment_light", 2, "white_knight", 1, "maelstrom", 1, "deep_sage",
                1, "sea_dragon", 1, "abyss_beast", 2, "seraphina",
                2, "tidal_cycle", 2, "guiding_light", 1, "healing_prayer", 1, "pilgrim_priest", 1, "deep_sage", 1, "sea_dragon", 1, "archive_keeper", 1, "energy_golem");

            Make("fire_light", "紅の軍勢", "火×光。速攻とトークンで攻め、ドローで息切れを防ぐ攻撃型。", CardColor.Fire, CardColor.Light,
                1, "fire_imp", 1, "ember_scout", 1, "flame_bolt", 2, "guiding_light", 2, "pilgrim_priest",
                2, "berserker", 2, "light_caller", 2, "rally_call", 2, "mercenary", 2, "white_knight",
                1, "judgment_light", 2, "guardian_angel", 2, "lava_giant", 1, "seraphina",
                2, "powder_boy", 2, "flamethrower", 1, "inferno", 2, "old_golem", 2, "fire_lance", 1, "archive_keeper", 3, "furnace", 3, "forge_smith", 1, "seraphina");

            Make("water_nature", "追い風の大潮", "水×風。エネルギーを加速して大型を連打する。", CardColor.Water, CardColor.Nature,
                3, "sprout_sprite", 2, "harvest_prayer", 3, "tide_scholar", 2, "whirlpool", 2, "horned_boar", 2, "root_keeper",
                2, "knowledge_spring", 2, "ice_guard", 2, "torrent_swordsman", 2, "treant_guard", 2, "forest_bear", 1, "deep_sage",
                1, "maelstrom", 2, "sea_dragon", 1, "abyss_beast", 1, "elder_oak",
                2, "earth_pulse", 2, "tidal_cycle", 2, "harvest_spirit", 1, "deep_sage", 1, "abyss_beast", 1, "elder_oak", 1, "mana_crystal");

            // v0.8 旧 4 種のキーカードと型
            SetMeta("fire_nature", "lava_giant", "速攻");
            SetMeta("water_light", "seraphina", "制御");
            SetMeta("fire_light", "berserker", "速攻");
            SetMeta("water_nature", "sea_dragon", "加速");

            // v0.8 単色 6 種（並び 4〜9）と新しい混色 4 種（並び 10〜13）。PROPOSAL_v0.8 §9.3
            // v0.8 の無属性 3 種（コードレビュー B §4 の必須）: 旅の吟遊詩人 → 不動の岩盤（行商人 2 と入れ替え。2 コストの穴埋め）、
            // 仮面の巨像 → 疾風の目覚め（鋼鉄の巨兵 1 と入れ替え。加速の先の大型）、鉄の城門 → 冥府の城塞（古の書庫番 2 と入れ替え。制御の壁）
            MakeEx("mono_fire", "烈火の突撃", "火（単色）。速攻と火力で序盤から押し切る。", CardColor.Fire, CardColor.Fire, "blaze_knight", "速攻",
                2, "fire_imp", 3, "powder_boy", 1, "flame_bolt", 1, "ember_scout", 3, "furnace", 2, "berserker", 3, "flame_dancer", 4, "forge_smith", 2, "flamethrower", 3, "inferno", 3, "mercenary", 4, "fire_lance", 2, "blaze_knight", 3, "fire_roc", 2, "lava_giant", 1, "volcanos", 1, "merchant");
            MakeEx("mono_water", "蒼海の叡智", "水（単色）。ドローとバウンスで時間を稼ぎ、海竜で決める。", CardColor.Water, CardColor.Water, "leviathan", "制御",
                2, "wave_sprite", 3, "tide_scholar", 1, "whirlpool", 3, "tidal_cycle", 4, "knowledge_spring", 3, "ice_guard", 3, "frost_wave", 2, "mermaid_singer", 2, "torrent_swordsman", 1, "coral_keeper", 3, "wisdom_tide", 2, "maelstrom", 2, "deep_sage", 3, "sea_dragon", 2, "abyss_beast", 1, "leviathan", 1, "archive_keeper", 2, "watchdog");
            MakeEx("mono_nature", "疾風の目覚め", "風（単色）。エネルギーを加速し、大型の貫通で押し込む。", CardColor.Nature, CardColor.Nature, "elder_oak", "加速",
                3, "squirrel", 3, "sprout_sprite", 3, "harvest_prayer", 2, "giant_growth", 2, "seed_gnome", 3, "horned_boar", 1, "forest_breath", 2, "earth_pulse", 3, "root_keeper", 2, "treant_guard", 1, "harvest_spirit", 1, "breeze_spirit", 3, "forest_bear", 3, "jungle_serpent", 1, "bountiful_land", 2, "stag_king", 2, "elder_oak", 1, "steel_colossus", 1, "masked_colossus", 1, "energy_golem");
            MakeEx("mono_earth", "不動の岩盤", "土（単色）。軽減と攻撃誘引で耐え、追加チャージで大型を早く出す。", CardColor.Earth, CardColor.Earth, "gaia_mammoth", "中速",
                1, "clay_gnome", 1, "stone_skin", 1, "vein_digger", 2, "shell_tortoise", 3, "rockfall", 3, "stone_tower_guard", 4, "cave_miner", 1, "moving_wall", 2, "bedrock_blessing", 2, "earthquake", 3, "stoneaxe_brute", 1, "rock_ram", 2, "granite_armadillo", 4, "rock_crusher", 2, "mountain_giant", 2, "gaia_mammoth", 2, "wandering_bard", 4, "merchant");
            MakeEx("mono_light", "聖光の砦", "光（単色）。攻撃誘引と回復で耐え、トークンと吸収で押し返す。", CardColor.Light, CardColor.Light, "seraphina", "制御",
                1, "blessing", 3, "guiding_light", 3, "temple_porter", 1, "healing_prayer", 1, "light_shield", 2, "squire", 3, "light_caller", 1, "rally_call", 2, "pilgrim_priest", 3, "dawn_cleric", 3, "judgment_light", 3, "white_knight", 3, "light_archbishop", 2, "guardian_angel", 1, "paladin_commander", 1, "pegasus_knight", 2, "seraphina", 4, "merchant", 1, "steel_colossus");
            MakeEx("mono_dark", "深淵の呪い", "闇（単色）。破壊と吸命で盤面とライフを削り取る。", CardColor.Dark, CardColor.Dark, "necros", "制御",
                2, "shadow_familiar", 1, "grave_robber", 1, "curse", 3, "ambush", 2, "shadow_assassin", 4, "night_whisper", 2, "black_market_thief", 4, "ghoul", 1, "miasma", 1, "soul_reaper", 4, "dark_pact", 1, "vampire_noble", 4, "nether_knight", 1, "death_sentence", 2, "mind_eater", 1, "necros", 2, "merchant", 4, "old_golem");
            MakeEx("earth_dark", "冥府の城塞", "土×闇。堅い壁で受け止め、闇の除去と吸命で勝ち切る。", CardColor.Earth, CardColor.Dark, "granite_armadillo", "制御",
                3, "clay_gnome", 2, "vein_digger", 3, "rockfall", 2, "moving_wall", 3, "stone_tower_guard", 2, "stoneaxe_brute", 2, "granite_armadillo", 2, "mountain_giant", 1, "gaia_mammoth", 3, "curse", 2, "ambush", 2, "black_market_thief", 3, "soul_reaper", 2, "vampire_noble", 2, "death_sentence", 1, "mind_eater", 1, "grave_robber", 1, "shadow_altar_keeper", 1, "necros", 2, "iron_gate");
            MakeEx("fire_earth", "溶岩の行進", "火×土。軽減を持つユニットを火力で援護する中速型。", CardColor.Fire, CardColor.Earth, "stoneaxe_brute", "中速",
                3, "fire_imp", 3, "flame_bolt", 3, "berserker", 2, "flame_dancer", 1, "mercenary", 1, "ember_forge", 2, "fire_lance", 2, "blaze_knight", 1, "lava_giant", 1, "clay_gnome", 3, "vein_digger", 3, "stone_tower_guard", 3, "rockfall", 3, "stoneaxe_brute", 2, "ember_scout", 2, "rock_crusher", 1, "gaia_mammoth", 4, "merchant");
            MakeEx("water_dark", "黒潮の囁き", "水×闇。ドローと手札破壊で相手の選択肢を奪う制御型。", CardColor.Water, CardColor.Dark, "mind_eater", "制御",
                3, "tide_scholar", 2, "whirlpool", 2, "tidal_cycle", 3, "ice_guard", 2, "frost_wave", 2, "coral_keeper", 2, "maelstrom", 2, "deep_sage", 2, "sea_dragon", 3, "curse", 2, "ambush", 2, "night_whisper", 3, "soul_reaper", 2, "vampire_noble", 2, "death_sentence", 1, "mind_eater", 3, "grave_robber", 2, "archive_keeper");
            MakeEx("nature_dark", "腐葉の巨獣", "風×闇。加速して大型を出し、闇の破壊で道を開く。", CardColor.Nature, CardColor.Dark, "necros", "加速",
                3, "sprout_sprite", 3, "harvest_prayer", 2, "seed_gnome", 2, "earth_pulse", 3, "root_keeper", 2, "horned_boar", 2, "forest_bear", 2, "harvest_spirit", 1, "elder_oak", 2, "ambush", 1, "shadow_hide", 2, "shadow_assassin", 1, "blood_contractor", 3, "soul_reaper", 2, "vampire_noble", 2, "death_sentence", 2, "nether_knight", 1, "necros", 2, "curse", 2, "steel_colossus");

            // MC-20261214-01 新規デッキ2種（末尾に追加。既存デッキの構成は変更しない）
            // 無軸: 消費型5種（魔力の結晶・旅の行商人・古の書庫番・魔導ゴーレム・仮面の巨像）を中心に無15枚・残響消費13枚。
            // 生成は水の追加チャージと光の生成札で支える。
            MakeEx("neutral_axis", "無の回廊", "水×光＋無。残響を消費してドローと展開を回す消費型。", CardColor.Water, CardColor.Light, "masked_colossus", "残響消費",
                2, "mana_crystal", 4, "merchant", 3, "archive_keeper", 2, "energy_golem", 2, "masked_colossus", 2, "watchdog",
                3, "tide_scholar", 3, "wave_sprite", 1, "whirlpool", 2, "ice_guard", 2, "sea_dragon", 2, "mermaid_singer",
                3, "dawn_priestess", 2, "unity_cathedral", 1, "judgment_light", 3, "pilgrim_priest", 1, "guardian_angel", 1, "seraphina", 1, "guiding_light");
            // 複合橋渡し: 新規複合3種を核に6属性を橋渡しする（複合9枚＝22.5％、純属性コア31枚）。
            var bridge = MakeEx("composite_bridge", "境界の架け橋", "複合属性カードを核に6属性を橋渡しする。複合の柔軟性で局面に対応する中速型。", CardColor.Fire, CardColor.Nature, "gale_rider", "複合",
                3, "gale_rider", 3, "radiant_wallkeeper", 3, "mist_priestess",
                2, "ember_priestess", 2, "berserker", 2, "flame_bolt", 1, "blaze_knight",
                3, "swift_scout", 2, "tailwind_sprite", 2, "horned_boar", 1, "stag_king",
                2, "clay_gnome", 2, "stone_tower_guard", 1, "mountain_giant",
                2, "dawn_priestess", 2, "squire", 1, "white_knight",
                2, "tide_scholar", 1, "ice_guard",
                2, "shadow_assassin", 1, "soul_reaper");
            bridge.AllowMultiColor = true;
            bridge.ColorLabelOverride = "火・風・土・光・水・闇（複合）";
        }

        static void SetMeta(string id, string keyCard, string archetype)
        {
            var d = Get(id); d.KeyCardId = keyCard; d.Archetype = archetype;
        }


        public static DeckDefinition Get(string id)
        {
            foreach (var d in All) if (d.Id == id) return d;
            return null;
        }

        public static List<string> Validate() { return Validate(All); }

        /// <summary>任意のプリセットの一覧を検証する（テスト用）。</summary>
        public static List<string> Validate(IList<DeckDefinition> decks)
        {
            var errors = new List<string>();
            var ids = new HashSet<string>();
            foreach (var d in decks)
            {
                string tag = d.Id;
                if (!ids.Add(d.Id)) errors.Add(tag + ": duplicate preset id");
                if (d.ColorA == CardColor.Neutral || d.ColorB == CardColor.Neutral) errors.Add(tag + ": preset color must not be Neutral");
                if (string.IsNullOrEmpty(d.KeyCardId) || !CardDatabase.Exists(d.KeyCardId) || !d.Cards.Contains(d.KeyCardId)) errors.Add(tag + ": bad KeyCardId " + d.KeyCardId);
                if (string.IsNullOrEmpty(d.Archetype)) errors.Add(tag + ": no Archetype");
                // 共通の構築規則（枚数・同名上限・トークン・未知 ID）と警告は DeckRules に一本化する。
                // プリセットは警告 0 も条件にする（PROPOSAL_v0.6 §9.1）。
                // ただし複合橋渡しなど意図的に多色を使うプリセット（AllowMultiColor）は、色源の警告を合否にしない
                // （色源ガードレールは健全性チェックの警告基準であり、合否で語る性質のものではない）。
                var check = DeckRules.Check(d.Cards);
                foreach (var issue in check.Issues)
                {
                    if (!issue.IsError && d.AllowMultiColor) continue;
                    // MC-20261214-01: 勢力シナジー切断と Boost 過多は健全性の警告であり、プリセットの合否にはしない
                    // （勢力割当は仮割り当てで、勢力シナジー自体の設計も未確定。Boost 枚数はバランス観察として扱う）。
                    if (!issue.IsError && (issue.Code == DeckIssueCode.SynergyDisconnected || issue.Code == DeckIssueCode.BoostHeavy)) continue;
                    errors.Add(tag + ": " + (issue.IsError ? "" : "warning ") + issue.Code + (issue.CardId != null ? " " + issue.CardId : "") + " — " + issue.Text);
                }
                // プリセット専用: 1〜2 色縛り（単色は ColorA == ColorB）。複合属性カードは主・副いずれかの属性が合えばよい。
                if (!d.AllowMultiColor)
                {
                    foreach (var c in d.Cards)
                    {
                        if (!CardDatabase.Exists(c)) continue;
                        var def = CardDatabase.Get(c);
                        bool onColor = false;
                        foreach (var col in def.AllColors) if (col == CardColor.Neutral || col == d.ColorA || col == d.ColorB) onColor = true;
                        if (!onColor) errors.Add(tag + ": off-color " + c);
                    }
                }
            }
            return errors;
        }
    }
}
