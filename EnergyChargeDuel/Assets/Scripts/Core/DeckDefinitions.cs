using System.Collections.Generic;

namespace EnergyCharge.Core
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

        /// <summary>単色（ColorA == ColorB）。</summary>
        public bool IsMono { get { return ColorA == ColorB; } }

        /// <summary>属性の表記。単色は「炎（単色）」、2 色は「炎 × 森」。</summary>
        public string ColorLabel
        {
            get { return IsMono ? Rules.ColorName(ColorA) + "（単色）" : Rules.ColorName(ColorA) + " × " + Rules.ColorName(ColorB); }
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
            Make("fire_nature", "灼熱の猛進", "炎×森。速攻と貫通で一気に押し切る攻撃型。", CardColor.Fire, CardColor.Nature,
                3, "fire_imp", 2, "squirrel", 2, "powder_boy", 3, "flame_bolt", 2, "sprout_sprite", 2, "giant_growth",
                2, "berserker", 3, "horned_boar", 1, "harvest_spirit", 2, "mercenary", 2, "treant_guard", 2, "forest_bear",
                2, "lava_giant", 1, "volcanos", 1, "elder_oak",
                2, "ember_scout", 2, "root_keeper", 1, "squirrel", 1, "harvest_spirit", 1, "earth_pulse", 1, "furnace", 1, "inferno", 1, "volcanos");

            Make("water_light", "聖海の守り", "水×光。守護と回復で耐え、大型で逆転する制御型。", CardColor.Water, CardColor.Light,
                3, "tide_scholar", 3, "squire", 1, "healing_prayer", 2, "whirlpool", 2, "knowledge_spring", 3, "ice_guard",
                2, "light_caller", 2, "pilgrim_priest", 3, "judgment_light", 2, "white_knight", 2, "maelstrom", 1, "deep_sage",
                1, "sea_dragon", 1, "abyss_beast", 2, "seraphina",
                2, "tidal_cycle", 2, "guiding_light", 1, "healing_prayer", 1, "pilgrim_priest", 1, "deep_sage", 1, "sea_dragon", 1, "archive_keeper", 1, "energy_golem");

            Make("fire_light", "紅の軍勢", "炎×光。速攻とトークンで攻め、ドローで息切れを防ぐ攻撃型。", CardColor.Fire, CardColor.Light,
                2, "fire_imp", 3, "ember_scout", 3, "flame_bolt", 2, "guiding_light", 2, "pilgrim_priest",
                3, "berserker", 2, "light_caller", 2, "rally_call", 2, "mercenary", 2, "white_knight",
                2, "judgment_light", 2, "guardian_angel", 2, "lava_giant", 1, "seraphina",
                2, "powder_boy", 2, "flamethrower", 1, "inferno", 2, "merchant", 1, "archive_keeper", 1, "furnace", 1, "seraphina");

            Make("water_nature", "深緑の大潮", "水×森。エネルギーを加速して大型を連打する。", CardColor.Water, CardColor.Nature,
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
            // 仮面の巨像 → 大森林の目覚め（鋼鉄の巨兵 1 と入れ替え。加速の先の大型）、鉄の城門 → 冥府の城塞（古の書庫番 2 と入れ替え。制御の壁）
            MakeEx("mono_fire", "烈火の突撃", "炎（単色）。速攻と火力で序盤から押し切る。", CardColor.Fire, CardColor.Fire, "blaze_knight", "速攻",
                3, "fire_imp", 3, "powder_boy", 3, "flame_bolt", 3, "ember_scout", 2, "furnace", 3, "berserker", 3, "flame_dancer", 2, "forge_smith", 2, "flamethrower", 2, "inferno", 3, "mercenary", 2, "fire_lance", 3, "blaze_knight", 2, "fire_roc", 2, "lava_giant", 1, "volcanos", 1, "merchant");
            MakeEx("mono_water", "蒼海の叡智", "水（単色）。ドローとバウンスで時間を稼ぎ、海竜で決める。", CardColor.Water, CardColor.Water, "leviathan", "制御",
                3, "wave_sprite", 3, "tide_scholar", 2, "whirlpool", 3, "tidal_cycle", 2, "knowledge_spring", 3, "ice_guard", 3, "frost_wave", 2, "mermaid_singer", 2, "torrent_swordsman", 3, "coral_keeper", 1, "wisdom_tide", 2, "maelstrom", 2, "deep_sage", 3, "sea_dragon", 2, "abyss_beast", 1, "leviathan", 1, "archive_keeper", 2, "watchdog");
            MakeEx("mono_nature", "大森林の目覚め", "森（単色）。エネルギーを加速し、大型の貫通で押し込む。", CardColor.Nature, CardColor.Nature, "elder_oak", "加速",
                3, "squirrel", 3, "sprout_sprite", 3, "harvest_prayer", 2, "giant_growth", 2, "seed_gnome", 3, "horned_boar", 1, "forest_breath", 2, "earth_pulse", 3, "root_keeper", 2, "treant_guard", 2, "harvest_spirit", 3, "forest_bear", 3, "jungle_serpent", 1, "bountiful_land", 2, "stag_king", 2, "elder_oak", 1, "steel_colossus", 1, "masked_colossus", 1, "energy_golem");
            MakeEx("mono_earth", "不動の岩盤", "土（単色）。堅牢と守護で耐え、追加チャージで大型を早く出す。", CardColor.Earth, CardColor.Earth, "gaia_mammoth", "中速",
                3, "clay_gnome", 2, "stone_skin", 3, "vein_digger", 2, "shell_tortoise", 3, "rockfall", 3, "stone_tower_guard", 2, "cave_miner", 2, "moving_wall", 1, "bedrock_blessing", 2, "earthquake", 3, "stoneaxe_brute", 3, "rock_ram", 2, "granite_armadillo", 3, "rock_crusher", 2, "mountain_giant", 2, "gaia_mammoth", 2, "wandering_bard");
            MakeEx("mono_light", "聖光の砦", "光（単色）。守護と回復で耐え、トークンと吸収で押し返す。", CardColor.Light, CardColor.Light, "seraphina", "制御",
                2, "blessing", 3, "guiding_light", 2, "temple_porter", 2, "healing_prayer", 3, "squire", 3, "light_caller", 2, "rally_call", 2, "pilgrim_priest", 3, "dawn_cleric", 2, "judgment_light", 3, "white_knight", 2, "light_archbishop", 2, "guardian_angel", 2, "paladin_commander", 2, "pegasus_knight", 2, "seraphina", 2, "merchant", 1, "steel_colossus");
            MakeEx("mono_dark", "深淵の呪い", "闇（単色）。破壊と吸命で盤面とライフを削り取る。", CardColor.Dark, CardColor.Dark, "necros", "制御",
                2, "shadow_familiar", 3, "grave_robber", 3, "curse", 3, "ambush", 3, "shadow_assassin", 2, "night_whisper", 2, "black_market_thief", 3, "ghoul", 1, "miasma", 3, "soul_reaper", 2, "dark_pact", 3, "vampire_noble", 2, "nether_knight", 2, "death_sentence", 1, "mind_eater", 1, "necros", 2, "merchant", 2, "old_golem");
            MakeEx("earth_dark", "冥府の城塞", "土×闇。堅い壁で受け止め、闇の除去と吸命で勝ち切る。", CardColor.Earth, CardColor.Dark, "granite_armadillo", "制御",
                3, "clay_gnome", 2, "vein_digger", 3, "rockfall", 2, "moving_wall", 3, "stone_tower_guard", 2, "stoneaxe_brute", 2, "granite_armadillo", 2, "mountain_giant", 1, "gaia_mammoth", 3, "curse", 2, "ambush", 2, "black_market_thief", 3, "soul_reaper", 2, "vampire_noble", 2, "death_sentence", 1, "mind_eater", 2, "grave_robber", 1, "necros", 2, "iron_gate");
            MakeEx("fire_earth", "溶岩の行進", "炎×土。堅牢のユニットを火力で援護する中速型。", CardColor.Fire, CardColor.Earth, "stoneaxe_brute", "中速",
                3, "fire_imp", 3, "flame_bolt", 3, "berserker", 2, "flame_dancer", 2, "mercenary", 2, "fire_lance", 2, "blaze_knight", 1, "lava_giant", 3, "clay_gnome", 3, "vein_digger", 3, "stone_tower_guard", 3, "rockfall", 3, "stoneaxe_brute", 2, "rock_ram", 2, "rock_crusher", 1, "gaia_mammoth", 2, "merchant");
            MakeEx("water_dark", "黒潮の囁き", "水×闇。ドローと手札破壊で相手の選択肢を奪う制御型。", CardColor.Water, CardColor.Dark, "mind_eater", "制御",
                3, "tide_scholar", 2, "whirlpool", 2, "tidal_cycle", 3, "ice_guard", 2, "frost_wave", 2, "coral_keeper", 2, "maelstrom", 2, "deep_sage", 2, "sea_dragon", 3, "curse", 2, "ambush", 2, "night_whisper", 3, "soul_reaper", 2, "vampire_noble", 2, "death_sentence", 1, "mind_eater", 3, "grave_robber", 2, "archive_keeper");
            MakeEx("nature_dark", "腐葉の巨獣", "森×闇。加速して大型を出し、闇の破壊で道を開く。", CardColor.Nature, CardColor.Dark, "necros", "加速",
                3, "sprout_sprite", 3, "harvest_prayer", 2, "seed_gnome", 2, "earth_pulse", 3, "root_keeper", 2, "horned_boar", 2, "forest_bear", 2, "harvest_spirit", 1, "elder_oak", 3, "ambush", 3, "shadow_assassin", 3, "soul_reaper", 2, "vampire_noble", 2, "death_sentence", 2, "nether_knight", 1, "necros", 2, "curse", 2, "steel_colossus");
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
                // 共通の構築規則（40 枚・3 枚まで・トークン・未知 ID）と警告は DeckRules に一本化する。
                // プリセットは警告 0 も条件にする（PROPOSAL_v0.6 §9.1）。
                var check = DeckRules.Check(d.Cards);
                foreach (var issue in check.Issues)
                    errors.Add(tag + ": " + (issue.IsError ? "" : "warning ") + issue.Code + (issue.CardId != null ? " " + issue.CardId : "") + " — " + issue.Text);
                // プリセット専用: 1〜2 色縛り（単色は ColorA == ColorB）
                foreach (var c in d.Cards)
                {
                    if (!CardDatabase.Exists(c)) continue;
                    var def = CardDatabase.Get(c);
                    if (def.Color != CardColor.Neutral && def.Color != d.ColorA && def.Color != d.ColorB) errors.Add(tag + ": off-color " + c);
                }
            }
            return errors;
        }
    }
}
