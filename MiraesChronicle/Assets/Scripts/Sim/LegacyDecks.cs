using System.Collections.Generic;
using MiraesChronicle.Core;

namespace MiraesChronicle.Sim
{
    /// <summary>
    /// v0.6 回帰用に凍結した旧 4 種のリスト（v0.7 の DeckDefinitions の 4 本をそのまま写したもの。PROPOSAL_v0.8 §9.4）。
    /// プリセットのリストを v0.8 以降で直しても、v06 回帰（baseline_v06.csv の sim・extreme）はこのリストで回す。
    /// **このファイルは書き換えない。** 中身はテスト（REG-01）で SHA-256 を照合している。
    /// </summary>
    public static class LegacyDecks
    {
        public static readonly List<SimDeck> V06 = new List<SimDeck>();

        static void Add(string id, string name, params object[] pairs)
        {
            var l = new List<string>();
            for (int i = 0; i < pairs.Length; i += 2) for (int k = 0; k < (int)pairs[i]; k++) l.Add((string)pairs[i + 1]);
            V06.Add(new SimDeck(id, name, l));
        }

        /// <summary>DeckSim の極端デッキ・ランダムデッキの相手にするための DeckDefinition（色は v0.7 と同じ）。</summary>
        public static List<DeckDefinition> V06Definitions()
        {
            var colors = new[] { new[] { CardColor.Fire, CardColor.Nature }, new[] { CardColor.Water, CardColor.Light }, new[] { CardColor.Fire, CardColor.Light }, new[] { CardColor.Water, CardColor.Nature } };
            var l = new List<DeckDefinition>();
            for (int i = 0; i < V06.Count; i++)
                l.Add(new DeckDefinition { Id = V06[i].Id, Name = V06[i].Name, ColorA = colors[i][0], ColorB = colors[i][1], Cards = new List<string>(V06[i].Cards) });
            return l;
        }

        static LegacyDecks()
        {
            Add("fire_nature", "灼熱の猛進",
                3, "fire_imp", 2, "squirrel", 2, "powder_boy", 3, "flame_bolt", 2, "sprout_sprite", 2, "giant_growth", 2, "berserker", 3, "horned_boar", 1, "harvest_spirit", 2, "mercenary", 2, "treant_guard", 2, "forest_bear", 2, "lava_giant", 1, "volcanos", 1, "elder_oak", 2, "ember_scout", 2, "root_keeper", 1, "squirrel", 1, "harvest_spirit", 1, "earth_pulse", 1, "furnace", 1, "inferno", 1, "volcanos");
            Add("water_light", "聖海の守り",
                3, "tide_scholar", 3, "squire", 1, "healing_prayer", 2, "whirlpool", 2, "knowledge_spring", 3, "ice_guard", 2, "light_caller", 2, "pilgrim_priest", 3, "judgment_light", 2, "white_knight", 2, "maelstrom", 1, "deep_sage", 1, "sea_dragon", 1, "abyss_beast", 2, "seraphina", 2, "tidal_cycle", 2, "guiding_light", 1, "healing_prayer", 1, "pilgrim_priest", 1, "deep_sage", 1, "sea_dragon", 1, "archive_keeper", 1, "energy_golem");
            Add("fire_light", "紅の軍勢",
                2, "fire_imp", 3, "ember_scout", 3, "flame_bolt", 2, "guiding_light", 2, "pilgrim_priest", 3, "berserker", 2, "light_caller", 2, "rally_call", 2, "mercenary", 2, "white_knight", 2, "judgment_light", 2, "guardian_angel", 2, "lava_giant", 1, "seraphina", 2, "powder_boy", 2, "flamethrower", 1, "inferno", 2, "merchant", 1, "archive_keeper", 1, "furnace", 1, "seraphina");
            Add("water_nature", "深緑の大潮",
                3, "sprout_sprite", 2, "harvest_prayer", 3, "tide_scholar", 2, "whirlpool", 2, "horned_boar", 2, "root_keeper", 2, "knowledge_spring", 2, "ice_guard", 2, "torrent_swordsman", 2, "treant_guard", 2, "forest_bear", 1, "deep_sage", 1, "maelstrom", 2, "sea_dragon", 1, "abyss_beast", 1, "elder_oak", 2, "earth_pulse", 2, "tidal_cycle", 2, "harvest_spirit", 1, "deep_sage", 1, "abyss_beast", 1, "elder_oak", 1, "mana_crystal");
        }
    }
}
