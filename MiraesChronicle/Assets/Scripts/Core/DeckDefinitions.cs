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
                3, "fire_imp", 2, "squirrel", 1, "powder_boy", 3, "flame_bolt", 2, "sprout_sprite", 2, "giant_growth",
                2, "berserker", 3, "horned_boar", 1, "harvest_spirit", 2, "mercenary", 2, "treant_guard",
                2, "lava_giant", 1, "volcanos", 1, "elder_oak",
                2, "root_keeper", 1, "squirrel", 1, "earth_pulse", 1, "furnace", 1, "inferno", 1, "volcanos",
                3, "firetrail_lynx", 3, "hotwind_eagle"); // MC-20261224-02: 複合

            Make("water_light", "聖海の守り", "水×光。攻撃誘引と回復で耐え、大型で逆転する制御型。", CardColor.Water, CardColor.Light,
                3, "tide_scholar", 3, "squire", 1, "healing_prayer", 1, "whirlpool", 3, "knowledge_spring", 3, "ice_guard",
                3, "light_caller", 2, "pilgrim_priest", 1, "judgment_light", 1, "white_knight", 1, "maelstrom", 1, "deep_sage",
                1, "sea_dragon", 1, "abyss_beast", 2, "seraphina",
                1, "tidal_cycle", 2, "guiding_light", 1, "pilgrim_priest", 1, "deep_sage", 1, "sea_dragon", 1, "energy_golem",
                3, "purifying_drop", 3, "water_mirror_angel"); // MC-20261224-02: 複合

            Make("fire_light", "紅の軍勢", "火×光。速攻とトークンで攻め、ドローで息切れを防ぐ攻撃型。", CardColor.Fire, CardColor.Light,
                1, "fire_imp", 1, "ember_scout", 1, "flame_bolt", 2, "guiding_light", 2, "pilgrim_priest",
                1, "berserker", 2, "light_caller", 2, "rally_call", 1, "mercenary", 1, "white_knight",
                1, "judgment_light", 1, "guardian_angel", 2, "lava_giant", 1, "seraphina",
                2, "flamethrower", 1, "inferno", 2, "old_golem", 2, "fire_lance", 1, "archive_keeper", 3, "furnace", 3, "forge_smith", 1, "seraphina",
                3, "bonfire_bannerman", 3, "flamewing_angel"); // MC-20261224-02: 複合

            Make("water_nature", "追い風の大潮", "水×風。エネルギーを加速して大型を連打する。", CardColor.Water, CardColor.Nature,
                3, "sprout_sprite", 2, "harvest_prayer", 3, "tide_scholar", 2, "whirlpool", 1, "horned_boar", 2, "root_keeper",
                1, "knowledge_spring", 1, "ice_guard", 2, "torrent_swordsman", 2, "treant_guard", 1, "forest_bear", 1, "deep_sage",
                1, "maelstrom", 2, "sea_dragon", 1, "abyss_beast", 1, "elder_oak",
                2, "earth_pulse", 2, "tidal_cycle", 1, "harvest_spirit", 1, "abyss_beast", 1, "elder_oak", 1, "mana_crystal",
                3, "seabreeze_mermaid", 3, "migrant_seabird"); // MC-20261224-02: 複合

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
                1, "clay_gnome", 1, "stone_skin", 1, "vein_digger", 4, "shell_tortoise", 3, "rockfall", 3, "stone_tower_guard", 4, "cave_miner", 1, "moving_wall", 1, "bedrock_blessing", 1, "earthquake", 3, "stoneaxe_brute", 1, "rock_ram", 3, "granite_armadillo", 4, "rock_crusher", 3, "mountain_giant", 2, "gaia_mammoth", 1, "wandering_bard", 3, "merchant");
            MakeEx("mono_light", "聖光の砦", "光（単色）。攻撃誘引と回復で耐え、トークンと吸収で押し返す。", CardColor.Light, CardColor.Light, "seraphina", "制御",
                1, "blessing", 3, "guiding_light", 3, "temple_porter", 1, "healing_prayer", 1, "light_shield", 2, "squire", 3, "light_caller", 1, "rally_call", 2, "pilgrim_priest", 3, "dawn_cleric", 3, "judgment_light", 3, "white_knight", 3, "light_archbishop", 2, "guardian_angel", 1, "paladin_commander", 1, "pegasus_knight", 2, "seraphina", 4, "merchant", 1, "steel_colossus");
            MakeEx("mono_dark", "深淵の呪い", "闇（単色）。破壊と吸命で盤面とライフを削り取る。", CardColor.Dark, CardColor.Dark, "necros", "制御",
                1, "shadow_familiar", 2, "curse", 4, "ambush", 2, "shadow_assassin", 4, "night_whisper", 2, "black_market_thief", 4, "ghoul", 1, "miasma", 1, "soul_reaper", 4, "dark_pact", 1, "vampire_noble", 4, "nether_knight", 2, "death_sentence", 1, "mind_eater", 1, "necros", 2, "merchant", 4, "old_golem");
            MakeEx("earth_dark", "冥府の城塞", "土×闇。堅い壁で受け止め、闇の除去と吸命で勝ち切る。", CardColor.Earth, CardColor.Dark, "granite_armadillo", "制御",
                3, "clay_gnome", 2, "vein_digger", 3, "rockfall", 1, "moving_wall", 2, "stone_tower_guard", 2, "stoneaxe_brute", 2, "granite_armadillo", 1, "mountain_giant", 1, "gaia_mammoth", 3, "curse", 2, "ambush", 1, "black_market_thief", 2, "soul_reaper", 1, "vampire_noble", 2, "death_sentence", 1, "mind_eater", 1, "grave_robber", 1, "shadow_altar_keeper", 1, "necros", 2, "iron_gate",
                3, "gravestone_warden", 3, "netherstone_golem"); // MC-20261224-02: 複合
            MakeEx("fire_earth", "溶岩の行進", "火×土。軽減を持つユニットを火力で援護する中速型。", CardColor.Fire, CardColor.Earth, "stoneaxe_brute", "中速",
                3, "fire_imp", 3, "flame_bolt", 3, "berserker", 2, "flame_dancer", 1, "ember_forge", 1, "fire_lance", 1, "blaze_knight", 1, "clay_gnome", 3, "vein_digger", 3, "stone_tower_guard", 3, "rockfall", 3, "stoneaxe_brute", 2, "ember_scout", 1, "rock_crusher", 1, "gaia_mammoth", 3, "merchant",
                3, "kiln_golem", 3, "ash_giant"); // MC-20261224-02: 複合
            MakeEx("water_dark", "黒潮の囁き", "水×闇。ドローと手札破壊で相手の選択肢を奪う制御型。", CardColor.Water, CardColor.Dark, "mind_eater", "制御",
                3, "tide_scholar", 2, "whirlpool", 2, "tidal_cycle", 2, "ice_guard", 2, "frost_wave", 1, "coral_keeper", 1, "maelstrom", 1, "deep_sage", 2, "sea_dragon", 2, "curse", 2, "ambush", 2, "night_whisper", 2, "soul_reaper", 2, "vampire_noble", 2, "death_sentence", 1, "mind_eater", 3, "grave_robber",
                3, "night_mist_spirit", 3, "dark_ebb", 2, "mist_priestess"); // MC-20261224-02: 複合
            MakeEx("nature_dark", "腐葉の巨獣", "風×闇。加速して大型を出し、闇の破壊で道を開く。", CardColor.Nature, CardColor.Dark, "necros", "加速",
                3, "sprout_sprite", 3, "harvest_prayer", 2, "seed_gnome", 1, "earth_pulse", 2, "root_keeper", 1, "horned_boar", 1, "forest_bear", 2, "harvest_spirit", 1, "elder_oak", 2, "ambush", 1, "shadow_hide", 2, "shadow_assassin", 1, "blood_contractor", 3, "soul_reaper", 1, "vampire_noble", 2, "death_sentence", 1, "nether_knight", 1, "necros", 2, "curse", 2, "steel_colossus",
                3, "duskwind_familiar", 3, "darkwood_panther"); // MC-20261224-02: 複合

            // MC-20261214-01 新規デッキ2種（末尾に追加。既存デッキの構成は変更しない）
            // 無軸: 消費型5種（魔力の結晶・旅の行商人・古の書庫番・魔導ゴーレム・仮面の巨像）を中心に無15枚・残響消費13枚。
            // 生成は水の追加チャージと光の生成札で支える。
            MakeEx("neutral_axis", "無の回廊", "水×光＋無。残響を消費してドローと展開を回す消費型。", CardColor.Water, CardColor.Light, "masked_colossus", "残響消費",
                2, "mana_crystal", 4, "merchant", 3, "archive_keeper", 2, "energy_golem", 2, "masked_colossus", 2, "watchdog",
                3, "tide_scholar", 3, "wave_sprite", 1, "whirlpool", 2, "ice_guard", 2, "sea_dragon", 2, "mermaid_singer",
                3, "dawn_priestess", 2, "unity_cathedral", 1, "judgment_light", 3, "pilgrim_priest", 1, "guardian_angel", 1, "seraphina", 1, "guiding_light");
            // 複合橋渡し: MC-20261231-01 で6属性から火・風・土の3色へ作り直した（複合10枚＝25％。色源は火17・風16・土17）。
            var bridge = MakeEx("composite_bridge", "境界の架け橋", "火×風×土。複合属性カードを核に3属性を橋渡しし、軽いユニットと火力で攻める中速型。", CardColor.Fire, CardColor.Nature, "gale_rider", "複合",
                3, "gale_rider", 3, "kiln_golem", 2, "firetrail_lynx", 2, "hotwind_eagle",
                2, "ember_priestess", 2, "berserker", 2, "flame_bolt", 1, "blaze_knight",
                3, "swift_scout", 2, "tailwind_sprite", 2, "horned_boar", 1, "stag_king", 1, "jungle_serpent",
                2, "clay_gnome", 2, "stone_tower_guard", 1, "mountain_giant", 3, "rockfall", 2, "vein_digger", 2, "stoneaxe_brute", 2, "rock_crusher");
            bridge.AllowMultiColor = true;
            bridge.ColorLabelOverride = "火・風・土（3色）";

            // MC-20261224-02 新規デッキ5種（必ず末尾に足す）。既存デッキの無かった7ペアの複合14種を使う。
            MakeEx("fire_water", "湯煙の波濤", "火×水。火力と補充で盤面を取り続け、海竜で押し切る中速型。", CardColor.Fire, CardColor.Water, "sea_dragon", "中速",
                4, "steam_mermaid", 4, "scalding_jet", 2, "fire_imp", 3, "flame_bolt", 3, "flame_dancer", 3, "flamethrower", 2, "fire_lance", 2, "blaze_knight", 2, "lava_giant", 3, "tide_scholar", 3, "frost_wave", 2, "ice_guard", 2, "mermaid_singer", 2, "torrent_swordsman", 1, "deep_sage", 2, "sea_dragon");
            MakeEx("fire_dark", "燃え殻の葬列", "火×闇。火力と闇の除去で数を減らし、重い一手で焼き切る制御型。", CardColor.Fire, CardColor.Dark, "volcanos", "制御",
                3, "searing_hex", 4, "cinder_ghoul", 3, "inferno", 2, "fire_lance", 3, "furnace", 2, "flamethrower", 2, "fire_roc", 2, "lava_giant", 1, "volcanos", 2, "night_whisper", 3, "miasma", 3, "dark_pact", 2, "ghoul", 1, "mind_eater", 1, "necros", 2, "death_sentence", 2, "vampire_noble", 2, "grave_robber");
            MakeEx("water_earth", "泥濘の大河", "水×土。手札に戻す効果で攻めを遅らせ、土の壁と大型で押し流す中速型。", CardColor.Water, CardColor.Earth, "rock_crusher", "中速",
                3, "marsh_crocodile", 3, "reef_whale", 4, "tide_scholar", 4, "frost_wave", 4, "mermaid_singer", 4, "torrent_swordsman", 2, "whirlpool", 1, "sea_dragon", 2, "leviathan", 4, "rockfall", 2, "clay_gnome", 3, "stone_tower_guard", 4, "rock_crusher");
            MakeEx("light_dark", "黄昏の誓約", "光×闇。破壊と吸収でライフ差を広げる中速型。", CardColor.Light, CardColor.Dark, "vampire_noble", "中速",
                3, "twilight_verdict", 4, "dusk_vampire_knight", 2, "guiding_light", 3, "light_caller", 3, "white_knight", 2, "judgment_light", 2, "light_archbishop", 1, "guardian_angel", 1, "seraphina", 3, "curse", 2, "ambush", 4, "night_whisper", 3, "ghoul", 3, "soul_reaper", 2, "vampire_noble", 1, "death_sentence", 1, "mind_eater");
            var tri = MakeEx("nature_earth_light", "三界の辺境", "風×土×光。3属性の複合を橋渡しに、軽いユニットから大蛇へつなぐ中速型。", CardColor.Nature, CardColor.Earth, "jungle_serpent", "3色複合",
                1, "terrace_gnome", 1, "mountain_treant", 1, "tailwind_march", 3, "dawnwind_bird", 1, "whitestone_sentry", 1, "rampart_giant", 3, "squirrel", 3, "sprout_sprite", 3, "swift_scout", 3, "jungle_serpent", 2, "vein_digger", 4, "rockfall", 4, "rock_crusher", 3, "squire", 2, "dawn_cleric", 2, "white_knight", 1, "light_archbishop", 2, "radiant_wallkeeper");
            tri.AllowMultiColor = true;
            tri.ColorLabelOverride = "風・土・光（3色）";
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

namespace MiraesChronicle.Core.Tutorial
{
    using System;
    using System.Globalization;
    using MiraesChronicle.Core.Interaction;
    using MiraesChronicle.Core.Presentation;

    // ==================================================================== MC-20261223-07: チュートリアル（設計 PR #38）
    // ルール本体（GameEngine）は変えない。局面は GameEngine.FromState、初戦は GameConfig.MaxFusionGauge で作る。

    public enum TutorialStepStatus { None, Done, Skipped }

    /// <summary>チュートリアルの 1 ステップ（目次の 1 行）。</summary>
    public sealed class TutorialStep
    {
        public int Number;          // 1〜6
        public string Title;        // 目次の見出し
        public string Learn;        // 覚えること
        public string Minutes;      // 想定時間
        public string Goal;         // 目標の帯の文
        public bool IsMatch;        // S6（通常ルールの対戦）
        public string Key { get { return "s" + Number.ToString(CultureInfo.InvariantCulture); } }
    }

    public static class TutorialSteps
    {
        public const int Count = 6;
        /// <summary>チュートリアルの境界融合の上限（接触）。</summary>
        public const int FusionCap = (int)FusionStage.Contact;
        public const string MatchPlayerDeck = "fire_light", MatchCpuDeck = "water_light";
        /// <summary>初戦の CPU。最もやさしい段階をそのまま使い、チュートリアルだけの隠れた補正は入れない。</summary>
        public const CpuLevel MatchLevel = CpuLevel.Weak;

        public static readonly IReadOnlyList<TutorialStep> All = Array.AsReadOnly(new[]
        {
            new TutorialStep { Number = 1, Title = "出して、攻撃する", Learn = "カードを使う・攻撃・ターン終了", Minutes = "2〜3分", Goal = "目標：相手のライフを0にする" },
            new TutorialStep { Number = 2, Title = "チャージする", Learn = "チャージ・属性の条件・疾風", Minutes = "2分", Goal = "目標：このターンに相手のライフを0にする" },
            new TutorialStep { Number = 3, Title = "局面A：残響と反応", Learn = "残響・反応の単独発動・攻撃誘引", Minutes = "3分", Goal = "目標：このターンに相手のライフを0にする" },
            new TutorialStep { Number = 4, Title = "局面B：カードと連動する反応", Learn = "カード連動・反応が先、カードの効果が後", Minutes = "3分", Goal = "目標：相手のユニットを0体にする" },
            new TutorialStep { Number = 5, Title = "局面C：反応を選ぶ", Learn = "効果の読み比べ・続く時間・接触", Minutes = "3〜4分", Goal = "目標：業火の騎士を倒し、森の鹿王を残す" },
            new TutorialStep { Number = 6, Title = "初戦：練習CPUと対戦", Learn = "ここまでの全部を通しで使う", Minutes = "10〜12分", Goal = "勝利条件：相手のライフを0にする", IsMatch = true },
        });

        public static TutorialStep Get(int number) { return number >= 1 && number <= Count ? All[number - 1] : null; }

        public static GameConfig MatchConfig() { return new GameConfig { MaxFusionGauge = FusionCap }; }

        /// <summary>初戦の CPU の方針。画面にそのまま出す（CpuPlayer の「弱い」の動きと一致させる）。</summary>
        public static readonly IReadOnlyList<string> CpuPolicy = Array.AsReadOnly(new[]
        {
            "1手先だけを見て決め、ときどき最善でない手を選びます",
            "反応は、あなたのユニットを1体倒せるときだけ使います",
            "カード連動の反応と、手札の引き直しをしません",
            "手札・エネルギー・ライフ・山札はあなたと同じルールです",
        });
    }

    /// <summary>進行状況（settings.txt の tutorial.* のキー）。読み書きは純粋関数で、ファイルには触れない。</summary>
    public sealed class TutorialProgress
    {
        public const string Prefix = "tutorial.";
        public const string KeyVersion = Prefix + "version", KeyCurrent = Prefix + "current", KeyHintsSeen = Prefix + "hints_seen",
            KeyHintsEnabled = Prefix + "hints_enabled", KeyFirstPrompt = Prefix + "first_prompt_done";
        public const int FormatVersion = 1;

        readonly TutorialStepStatus[] steps = new TutorialStepStatus[TutorialSteps.Count];
        readonly List<string> hintsSeen = new List<string>();

        /// <summary>始めたがまだ終えていないステップ（1〜6。無ければ 0）。</summary>
        public int Current { get; private set; }
        public bool HintsEnabled = true;
        public bool FirstPromptDone;

        public TutorialStepStatus StatusOf(int number) { return number >= 1 && number <= steps.Length ? steps[number - 1] : TutorialStepStatus.None; }
        public bool IsFinished(int number) { return StatusOf(number) != TutorialStepStatus.None; }

        public bool Complete { get { foreach (var s in steps) if (s == TutorialStepStatus.None) return false; return true; } }
        public bool Untouched { get { foreach (var s in steps) if (s != TutorialStepStatus.None) return false; return Current == 0; } }

        /// <summary>「続きから」で始めるステップ（途中のもの、無ければ最初の未完了。全部終わっていれば 0）。</summary>
        public int Next
        {
            get
            {
                if (Current > 0) return Current;
                for (int i = 0; i < steps.Length; i++) if (steps[i] == TutorialStepStatus.None) return i + 1;
                return 0;
            }
        }

        /// <summary>始める（終えたステップの練習では「続きから」を動かさない）。</summary>
        public void Start(int number)
        {
            if (TutorialSteps.Get(number) != null && !IsFinished(number)) Current = number;
        }

        public void Finish(int number)
        {
            if (TutorialSteps.Get(number) == null) return;
            steps[number - 1] = TutorialStepStatus.Done;
            if (Current == number) Current = 0;
        }

        /// <summary>飛ばす（完了済みのステップは完了のまま）。</summary>
        public void Skip(int number)
        {
            if (TutorialSteps.Get(number) == null) return;
            if (steps[number - 1] == TutorialStepStatus.None) steps[number - 1] = TutorialStepStatus.Skipped;
            if (Current == number) Current = 0;
        }

        public void SkipAll() { for (int i = 1; i <= TutorialSteps.Count; i++) Skip(i); Current = 0; }

        public bool HintSeen(string id) { return hintsSeen.Contains(id); }
        public void MarkHint(string id) { if (!hintsSeen.Contains(id)) hintsSeen.Add(id); }
        /// <summary>出す前に場面が過ぎた解説を、次の機会にまた出せるようにする。</summary>
        public void Unmark(string id) { hintsSeen.Remove(id); }
        public void ClearHints() { hintsSeen.Clear(); }
        public int HintsSeenCount { get { return hintsSeen.Count; } }

        public static TutorialProgress Read(SettingsDoc doc)
        {
            var p = new TutorialProgress();
            if (doc == null) return p;
            for (int i = 0; i < TutorialSteps.Count; i++)
            {
                string v = doc.Get(Prefix + TutorialSteps.All[i].Key);
                p.steps[i] = v == "done" ? TutorialStepStatus.Done : v == "skipped" ? TutorialStepStatus.Skipped : TutorialStepStatus.None;
                if (doc.Get(KeyCurrent) == TutorialSteps.All[i].Key) p.Current = i + 1;
            }
            foreach (var id in (doc.Get(KeyHintsSeen) ?? "").Split(','))
                if (TutorialHints.Get(id.Trim()) != null) p.MarkHint(id.Trim());
            p.HintsEnabled = doc.Get(KeyHintsEnabled) != "0";
            p.FirstPromptDone = doc.Get(KeyFirstPrompt) == "1";
            return p;
        }

        /// <summary>文書に書き込む（既定のままの項目は行を足さない。ほかのキーには触れない）。</summary>
        public void Write(SettingsDoc doc)
        {
            doc.Set(KeyVersion, FormatVersion.ToString(CultureInfo.InvariantCulture));
            for (int i = 0; i < steps.Length; i++)
                doc.Set(Prefix + TutorialSteps.All[i].Key, steps[i] == TutorialStepStatus.Done ? "done" : steps[i] == TutorialStepStatus.Skipped ? "skipped" : null);
            doc.Set(KeyCurrent, Current > 0 ? TutorialSteps.Get(Current).Key : null);
            doc.Set(KeyHintsSeen, hintsSeen.Count > 0 ? string.Join(",", hintsSeen.ToArray()) : null);
            doc.Set(KeyHintsEnabled, HintsEnabled ? null : "0");
            doc.Set(KeyFirstPrompt, FirstPromptDone ? "1" : null);
        }

        /// <summary>初回の「チュートリアルがおすすめです」を出すか（既に対戦したことのある保存データでは出さない）。</summary>
        public bool ShouldPromptFirst(SettingsDoc doc)
        {
            return !FirstPromptDone && Untouched && (doc == null || !doc.Has(SettingsCodec.KeyPlayer));
        }
    }

    // ==================================================================== 固定局面

    /// <summary>局面に置くユニット。</summary>
    public sealed class TutorialUnit
    {
        public string DefId;
        public int Damage;
        public TutorialUnit(string defId, int damage = 0) { DefId = defId; Damage = damage; }
    }

    public sealed class TutorialSide
    {
        public int Life = Rules.StartingLife;
        public string[] Hand = new string[0];
        public string[] Energy = new string[0];
        public TutorialUnit[] Board = new TutorialUnit[0];
        public CardColor[] Resonance = new CardColor[0];
    }

    public sealed class TutorialScenario
    {
        public int Step;
        public TutorialSide Me, Opponent;
        public int Fusion;
        public bool Charged;
        /// <summary>自分のターンの数の上限（S1 は 2、ほかは 1）。</summary>
        public int Turns = 1;
        /// <summary>相手の直前の行動（ログに出す文と、見せるカード。無ければ null）。</summary>
        public string PreviousText, PreviousCard;
        /// <summary>最初の何操作を案内付き（光っている所だけ押せる）にするか。</summary>
        public int GuidedActions;
    }

    /// <summary>S1〜S5 の盤面。既存のカードだけで作る。</summary>
    public static class TutorialScenarios
    {
        /// <summary>山札に積む普通のユニット（引く効果と相手のドローで山札切れにならない枚数）。</summary>
        public const string DeckCard = "old_golem";
        public const int DeckCount = 8;
        /// <summary>局面の通算ターン（先攻＝あなたの 3 ターン目。先攻・後攻の最初のターンの決まりに触れない）。</summary>
        public const int StartTurn = 5;

        public static readonly IReadOnlyList<TutorialScenario> All = Array.AsReadOnly(new[]
        {
            new TutorialScenario
            {
                Step = 1, Turns = 2, GuidedActions = 2,
                Me = new TutorialSide { Hand = new[] { "old_golem" }, Energy = new[] { "fire_imp", "fire_imp", "fire_imp" }, Board = new[] { new TutorialUnit("steel_colossus") } },
                Opponent = new TutorialSide { Life = 9 },
            },
            new TutorialScenario
            {
                Step = 2,
                Me = new TutorialSide { Hand = new[] { "berserker", "watchdog" }, Energy = new[] { "fire_imp", "fire_imp" } },
                Opponent = new TutorialSide { Life = 3 },
            },
            new TutorialScenario
            {
                Step = 3,
                Me = new TutorialSide { Life = 12, Hand = new[] { "fire_imp" }, Energy = new[] { "squire", "squire" }, Board = new[] { new TutorialUnit("berserker") }, Resonance = new[] { CardColor.Light } },
                Opponent = new TutorialSide { Life = 4, Hand = new[] { DeckCard, DeckCard }, Board = new[] { new TutorialUnit("squire"), new TutorialUnit("wave_sprite") } },
                PreviousText = "前のターン：CPUは聖騎士見習い（攻撃誘引）を出して守りを固めた", PreviousCard = "squire",
            },
            new TutorialScenario
            {
                Step = 4, Fusion = 1, Charged = true,
                Me = new TutorialSide { Life = 14, Hand = new[] { "tide_scholar" }, Energy = new[] { "wave_sprite", "wave_sprite" }, Board = new[] { new TutorialUnit("horned_boar", 2) }, Resonance = new[] { CardColor.Fire } },
                Opponent = new TutorialSide { Life = 10, Hand = new[] { DeckCard, DeckCard, DeckCard }, Board = new[] { new TutorialUnit(CardDatabase.SoldierToken), new TutorialUnit(CardDatabase.SoldierToken), new TutorialUnit(CardDatabase.SoldierToken) } },
                PreviousText = "前のターン：CPUは援軍の号令で兵士を3体出した", PreviousCard = "rally_call",
            },
            new TutorialScenario
            {
                Step = 5, Fusion = 2, Charged = true,
                Me = new TutorialSide { Life = 6, Energy = new[] { "fire_imp", "horned_boar", "clay_gnome", "clay_gnome" }, Board = new[] { new TutorialUnit("stag_king") }, Resonance = new[] { CardColor.Fire, CardColor.Nature, CardColor.Earth } },
                Opponent = new TutorialSide { Hand = new[] { DeckCard, DeckCard, DeckCard }, Board = new[] { new TutorialUnit("blaze_knight") } },
                PreviousText = "前のターン：CPUは業火の騎士を出し、疾風で攻撃した（あなたのライフ 12→6）", PreviousCard = "blaze_knight",
            },
        });

        public static TutorialScenario Get(int step) { foreach (var s in All) if (s.Step == step) return s; return null; }

        public static GameState Build(TutorialScenario sc)
        {
            var s = new GameState { Active = 0, FirstPlayer = 0, TurnNumber = StartTurn, FusionGauge = sc.Fusion, Config = TutorialSteps.MatchConfig() };
            // 局面は乱数を使わないが、山札切れや乱数の既定値（0）に依存しないよう固定の種を入れる
            s.Seed = sc.Step; s.RngState = GameState.InitialRngState(sc.Step);
            for (int p = 0; p < 2; p++)
            {
                var side = p == 0 ? sc.Me : sc.Opponent;
                var ps = new PlayerState { Index = p, Life = side.Life, MulliganDone = true };
                s.Players[p] = ps;
                for (int i = 0; i < DeckCount; i++) Add(s, ps.Deck, p, DeckCard, Zone.Deck);
                foreach (var id in side.Hand) Add(s, ps.Hand, p, id, Zone.Hand);
                foreach (var id in side.Energy) { var e = Add(s, ps.Energy, p, id, Zone.Energy); e.ChargeColor = e.Def.Color; }
                foreach (var u in side.Board)
                {
                    var c = Add(s, ps.Battle, p, u.DefId, Zone.Battle);
                    c.Damage = u.Damage; c.EnterOrder = ++s.EnterCounter;
                }
                foreach (var c in side.Resonance) ps.Resonance[(int)c]++;
                if (p == 0 && sc.Charged) ps.ChargesUsed = 1;
            }
            return s;
        }

        static CardInstance Add(GameState s, List<CardInstance> list, int owner, string id, Zone zone)
        {
            var c = new CardInstance { Id = s.NextInstanceId++, Def = CardDatabase.Get(id), Owner = owner, Zone = zone };
            list.Add(c);
            return c;
        }
    }

    public enum TutorialOutcome { Playing, Cleared, Missed }

    /// <summary>固定局面の 1 回分。エンジンに適用した行動を Record で受け取り、目標の判定と結果の解説を決める。</summary>
    public sealed class TutorialSession
    {
        public const int Human = 0, Cpu = 1;
        public readonly TutorialScenario Scenario;
        public readonly GameEngine Engine;
        public TutorialOutcome Outcome { get; private set; }
        public string ResultId { get; private set; }
        public string ResultText { get { return ResultId != null ? TutorialResults.Text(ResultId) : ""; } }
        /// <summary>これまでの自分の行動の数。</summary>
        public int HumanActions { get; private set; }

        int turnsEnded;
        bool charged, reacted, linked, playedCard, attacked, attackedLeader, attackedAfterReaction;
        string chargedDef, reactionId;
        int reactionEnemy;

        public TutorialSession(int step)
        {
            Scenario = TutorialScenarios.Get(step);
            if (Scenario == null) throw new ArgumentOutOfRangeException(nameof(step));
            Engine = GameEngine.FromState(TutorialScenarios.Build(Scenario));
            Engine.PlayerNames = new[] { "あなた", "CPU" };
        }

        /// <summary>案内付きの操作がまだ残っているか（S1 の最初の 2 操作）。</summary>
        public bool Forced { get { return Outcome == TutorialOutcome.Playing && HumanActions < Scenario.GuidedActions; } }

        /// <summary>行動を適用する（局面の CPU は何もしないので、CPU の番はターン終了だけ）。失敗した行動は数えない。</summary>
        public ActionResult Apply(GameAction a)
        {
            string def = null;
            var c = Engine.State.Find(a.CardId);
            if (c != null) def = c.Def.Id;
            var res = Engine.Apply(a);
            if (!res.Ok || Outcome != TutorialOutcome.Playing || a.Player != Human || a.Type == ActionType.Concede) return res;
            HumanActions++;
            switch (a.Type)
            {
                case ActionType.Charge: charged = true; chargedDef = def; break;
                case ActionType.Play: playedCard = true; linked |= a.LinkedA >= 0; break;
                case ActionType.React:
                    reacted = true;
                    reactionId = Reactions.Get((CardColor)a.ReactionA, (CardColor)a.ReactionB).Id;
                    reactionEnemy = a.Targets != null && a.Targets.Count > 0 && a.Targets[0].Player == Cpu ? a.Targets[0].UnitId : 0;
                    break;
                case ActionType.Attack:
                    attacked = true; attackedAfterReaction |= reacted;
                    attackedLeader |= a.Target.Kind == TargetKind.Player;
                    break;
                case ActionType.EndTurn: turnsEnded++; break;
            }
            Judge();
            return res;
        }

        void Judge()
        {
            var s = Engine.State;
            bool over = turnsEnded >= Scenario.Turns;
            bool ok;
            if (Scenario.Step == 4) ok = s.Players[Cpu].Battle.Count == 0;
            else if (Scenario.Step == 5) ok = over && !HasUnit(Cpu, "blaze_knight") && HasUnit(Human, "stag_king");
            else ok = s.IsOver && s.Winner == Human;
            if (ok) { Outcome = TutorialOutcome.Cleared; ResultId = ClearId(); }
            else if (over || s.IsOver) { Outcome = TutorialOutcome.Missed; ResultId = MissId(); }
        }

        bool HasUnit(int player, string defId)
        {
            foreach (var u in Engine.State.Players[player].Battle) if (u.Def.Id == defId) return true;
            return false;
        }

        string ClearId()
        {
            if (Scenario.Step == 5) return reactionId == "fire_earth" ? "s5_ok_lava" : "s5_ok_dust";
            return "s" + Scenario.Step + "_ok";
        }

        string MissId()
        {
            switch (Scenario.Step)
            {
                case 1: return "s1_miss";
                case 2: return !charged ? "s2_no_charge" : chargedDef == "berserker" ? "s2_charged_berserker" : "s2_no_attack";
                case 3:
                    if (reacted)
                    {
                        var hit = Engine.State.Find(reactionEnemy);
                        // 倒れたユニットは墓地にいる（Find は全領域を探す）
                        if (hit != null && hit.Def.Id == "wave_sprite") return "s3_wrong_target";
                        return "s3_no_attack";
                    }
                    return attacked ? "s3_traded" : charged ? "s3_no_react" : "s3_no_charge";
                case 4:
                    return playedCard && !linked ? "s4_not_linked" : attacked ? "s4_attacked" : "s4_nothing";
                default:
                    if (!reacted) return attacked && !attackedLeader ? "s5_traded" : "s5_no_react";
                    if (!attackedAfterReaction) return "s5_no_attack";
                    if (attackedLeader) return "s5_face";
                    return reactionId == "fire_wind" ? "s5_gale" : "s5_no_attack";
            }
        }

        // ---------------------------------------------------------------- 正解の手順（案内用）

        /// <summary>今の盤面で次に行う正解の行動。目標に届かなくなっていれば null。</summary>
        public GameAction? NextStep()
        {
            var e = Engine; var s = e.State;
            if (Outcome != TutorialOutcome.Playing || s.Active != Human) return null;
            var me = s.Players[Human]; var op = s.Players[Cpu];
            switch (Scenario.Step)
            {
                case 1:
                    {
                        var atk = LeaderAttack();
                        if (atk.HasValue) return atk;
                        foreach (var c in me.Hand) if (e.CheckPlay(Human, c.Id) == FailReason.None) return GameAction.Play(Human, c.Id, Target.None);
                        return GameAction.EndTurn(Human);
                    }
                case 2:
                    {
                        var dog = InHand("watchdog"); var bers = InHand("berserker");
                        if (bers != null && e.CheckPlay(Human, bers.Id) == FailReason.None) return GameAction.Play(Human, bers.Id, Target.None);
                        if (bers != null && dog != null && e.CheckCharge(Human, dog.Id) == FailReason.None) return LegalCharge(dog.Id);
                        return LeaderAttack();
                    }
                case 3:
                    {
                        var atk = LeaderAttack();
                        if (atk.HasValue && me.Battle[0].Atk >= op.Life) return atk;
                        CardInstance squire = null, bers = null;
                        foreach (var u in op.Battle) if (u.Def.Id == "squire") squire = u;
                        foreach (var u in me.Battle) if (u.Def.Id == "berserker") bers = u;
                        if (squire == null || bers == null || e.CheckAttacker(Human, bers.Id) != FailReason.None) return null;
                        if (e.CheckReact(Human, CardColor.Fire, CardColor.Light) == FailReason.None)
                            return React(CardColor.Fire, CardColor.Light, Target.ToUnit(squire.Id, Cpu), Target.ToUnit(bers.Id, Human));
                        var imp = InHand("fire_imp");
                        return imp != null && e.CheckCharge(Human, imp.Id) == FailReason.None ? LegalCharge(imp.Id) : null;
                    }
                case 4:
                    {
                        var sch = InHand("tide_scholar");
                        if (sch == null) return null;
                        foreach (var a in e.GetLegalActions(Human))
                            if (a.Type == ActionType.Play && a.CardId == sch.Id && a.LinkedA == (int)CardColor.Water && a.LinkedB == (int)CardColor.Fire) return a;
                        return null;
                    }
                default:
                    {
                        CardInstance stag = null, knight = null;
                        foreach (var u in me.Battle) if (u.Def.Id == "stag_king") stag = u;
                        foreach (var u in op.Battle) if (u.Def.Id == "blaze_knight") knight = u;
                        if (stag == null) return null;
                        if (knight == null) return GameAction.EndTurn(Human);
                        if (e.CheckAttacker(Human, stag.Id) != FailReason.None) return null;
                        if (reactionId == "wind_earth" || reactionId == "fire_earth") return GameAction.Attack(Human, stag.Id, Target.ToUnit(knight.Id, Cpu));
                        var t = Target.ToUnit(stag.Id, Human);
                        if (e.CheckReact(Human, CardColor.Nature, CardColor.Earth) == FailReason.None) return React(CardColor.Nature, CardColor.Earth, t, t);
                        return null;
                    }
            }
        }

        CardInstance InHand(string defId) { foreach (var c in Engine.State.Players[Human].Hand) if (c.Def.Id == defId) return c; return null; }

        GameAction? LegalCharge(int cardId)
        {
            foreach (var a in Engine.GetLegalActions(Human)) if (a.Type == ActionType.Charge && a.CardId == cardId) return a;
            return null;
        }

        GameAction? LeaderAttack()
        {
            var t = Target.ToPlayer(Cpu);
            foreach (var u in Engine.State.Players[Human].Battle) if (Engine.CheckAttack(Human, u.Id, t) == FailReason.None) return GameAction.Attack(Human, u.Id, t);
            return null;
        }

        static GameAction React(CardColor a, CardColor b, Target first, Target second)
        {
            var r = GameAction.React(Human, a, b);
            r.Targets = new List<Target> { first }; r.Targets2 = new List<Target> { second };
            r.ReactTargetsExplicit = true;
            return r;
        }
    }

    /// <summary>局面の結果に出す解説。</summary>
    public static class TutorialResults
    {
        static readonly Dictionary<string, string> texts = new Dictionary<string, string>
        {
            { "s1_ok", "成功！ カードを出し、攻撃して、相手のライフを0にしました。" },
            { "s1_miss", "攻撃できるユニットが残っていました。光っているユニットで、毎ターン相手本体を攻撃しましょう。" },
            { "s2_ok", "成功！ 使わないカードをチャージして、使いたいカードのエネルギーを用意できました。" },
            { "s2_charged_berserker", "使いたいカードは手札に残し、今は使わないカードをチャージしましょう。" },
            { "s2_no_charge", "エネルギーが1枚足りません。見張りの番犬をチャージすると、爆炎の狂戦士を使えます。" },
            { "s2_no_attack", "爆炎の狂戦士は疾風を持つので、出たターンから攻撃できます。出したら本体を攻撃しましょう。" },
            { "s3_ok", "成功！ 反応で壁を倒し、強くなった狂戦士でとどめを刺しました。" },
            { "s3_traded", "相打ちになり、本体まで届きませんでした。反応「炎光の顕現」で先に見習いを倒し、狂戦士を強くすると、本体を攻撃できます。" },
            { "s3_wrong_target", "攻撃誘引の見習いが残っているので、本体を攻撃できません。反応の対象は、じゃまなユニットを選びましょう。" },
            { "s3_no_charge", "火のカードをチャージすると、火の残響が生まれます。光の残響と合わせると、反応を起こせます。" },
            { "s3_no_react", "残響が2個そろっています。「反応を宣言」から「炎光の顕現」を起こしてみましょう。" },
            { "s3_no_attack", "反応の強化はこのターンの終わりまでです。強化したら、そのターンのうちに攻撃しましょう。" },
            { "s4_ok", "成功！ 学者の水と火の残響で「霧爆」が起き、兵士をまとめて倒しました。" },
            { "s4_not_linked", "学者は出ましたが、兵士は残りました。カードを使うときに「反応と連動して使う」を選ぶと、「霧爆」で兵士をまとめて倒せます。" },
            { "s4_attacked", "兵士は1体倒せましたが、角イノシシも倒れました（残りの体力が1でした）。連動の反応なら、3体を一度に倒せます。" },
            { "s4_nothing", "残響が1個でも、カードと組み合わせれば反応できます。学者をクリックして「反応と連動して使う」を試しましょう。" },
            { "s5_ok_lava", "成功！ 鹿王は体力1で残りました。「砂塵の陣」なら、回避で騎士の攻撃を無効にして無傷で倒せます。" },
            { "s5_ok_dust", "成功！ 回避で騎士の攻撃を無効にし、無傷で倒しました。回避と軽減は、次の自分のターンの開始まで続きます。" },
            { "s5_traded", "騎士は倒せましたが、鹿王も倒れました。反応で守りを固めてから攻撃すると、倒して生き残れます。" },
            { "s5_no_react", "業火の騎士が残りました。残響を2個使って反応を起こし、守りを固めてから騎士を攻撃しましょう。" },
            { "s5_gale", "攻撃力は上がりましたが、体力が足りず鹿王も倒れました。候補の下の効果文を読み比べてみましょう。" },
            { "s5_face", "相手のライフは残り、騎士も残りました。次の相手のターンに6ダメージを受けてしまいます。" },
            { "s5_no_attack", "強化はターン終了で消えます。反応で強くしたら、そのターンのうちに業火の騎士を攻撃しましょう。" },
        };
        public static string Text(string id) { return texts[id]; }
        public static IEnumerable<KeyValuePair<string, string>> All { get { return texts; } }
    }

    // ==================================================================== 光で示す案内

    public enum TutorialCueKind { None, HandCard, Unit, Leader, UseButton, ChargeButton, LinkButton, ReactButton, Option, Confirm, EndTurn, Cancel }

    /// <summary>次に押す所。</summary>
    public struct TutorialCue
    {
        public TutorialCueKind Kind;
        /// <summary>カード・ユニットの個体 ID、本体のプレイヤー番号、選択肢の添字。</summary>
        public int Id;
        public TutorialCue(TutorialCueKind kind, int id = 0) { Kind = kind; Id = id; }
        public bool Is(TutorialCueKind kind, int id) { return Kind == kind && Id == id; }

        /// <summary>行動 a を画面で行うために、今の操作の状態で次に押す所。</summary>
        public static TutorialCue For(InteractionStateMachine ism, GameAction? action)
        {
            if (ism == null || !action.HasValue) return default(TutorialCue);
            var a = action.Value;
            bool linked = a.Type == ActionType.Play && a.LinkedA >= 0;
            switch (ism.State)
            {
                case UiState.Idle:
                    if (a.Type == ActionType.Charge || a.Type == ActionType.Play) return new TutorialCue(TutorialCueKind.HandCard, a.CardId);
                    if (a.Type == ActionType.Attack) return new TutorialCue(TutorialCueKind.Unit, a.CardId);
                    if (a.Type == ActionType.React) return new TutorialCue(TutorialCueKind.ReactButton);
                    return a.Type == ActionType.EndTurn ? new TutorialCue(TutorialCueKind.EndTurn) : default(TutorialCue);
                case UiState.CardMenu:
                    if (ism.SelectedCard == a.CardId && a.Type == ActionType.Charge) return new TutorialCue(TutorialCueKind.ChargeButton);
                    if (ism.SelectedCard == a.CardId && a.Type == ActionType.Play) return new TutorialCue(linked ? TutorialCueKind.LinkButton : TutorialCueKind.UseButton);
                    break;
                case UiState.AttackSelect:
                    if (a.Type == ActionType.Attack && ism.SelectedAttacker == a.CardId)
                        return a.Target.Kind == TargetKind.Player ? new TutorialCue(TutorialCueKind.Leader, a.Target.Player) : new TutorialCue(TutorialCueKind.Unit, a.Target.UnitId);
                    break;
                case UiState.ChargeColor:
                    if (a.Type == ActionType.Charge && ism.SelectedCard == a.CardId)
                        for (int i = 0; i < ism.Options.Count; i++) if ((int)ism.Options[i].Color == a.ColorChoice) return new TutorialCue(TutorialCueKind.Option, i);
                    break;
                case UiState.Targeting:
                    if (a.Type == ActionType.Play && ism.SelectedCard == a.CardId && ism.ReactLinked == linked && ism.IsHighlighted(a.Target))
                        return a.Target.Kind == TargetKind.Player ? new TutorialCue(TutorialCueKind.Leader, a.Target.Player) : new TutorialCue(TutorialCueKind.Unit, a.Target.UnitId);
                    break;
                case UiState.Contact:
                    if (a.Type == ActionType.ChooseContact)
                        for (int i = 0; i < ism.Options.Count; i++)
                            if (ism.Options[i].Action.ContactFaction == a.ContactFaction) return ism.SelectedOption == i ? new TutorialCue(TutorialCueKind.Confirm) : new TutorialCue(TutorialCueKind.Option, i);
                    break;
                case UiState.ReactMenu:
                case UiState.LinkMenu:
                    {
                        var want = a.Type == ActionType.React ? Reactions.Get((CardColor)a.ReactionA, (CardColor)a.ReactionB)
                            : linked ? Reactions.Get((CardColor)a.LinkedA, (CardColor)a.LinkedB) : null;
                        for (int i = 0; i < ism.Options.Count; i++) if (want != null && ism.Options[i].Reaction == want && ism.Options[i].Enabled) return new TutorialCue(TutorialCueKind.Option, i);
                        break;
                    }
                case UiState.ReactTarget:
                    {
                        var want = linked ? Reactions.Get((CardColor)a.LinkedA, (CardColor)a.LinkedB)
                            : a.Type == ActionType.React ? Reactions.Get((CardColor)a.ReactionA, (CardColor)a.ReactionB) : null;
                        if (want == null || ism.ActiveReaction != want) break;
                        var targets = ism.ReactSlot == 0 ? (linked ? a.LinkedTargets : a.Targets) : a.Targets2;
                        if (targets != null)
                            foreach (var t in targets)
                                if (ism.IsHighlighted(t) && !ism.IsReactPicked(t) && want.Slots[ism.ReactSlot].Rule == TargetRule.GraveyardUnit)
                                {
                                    // 墓地のユニットは盤面に無いので、選択肢の行を示す
                                    for (int i = 0; i < ism.Options.Count; i++) if (ism.Options[i].Target.SameAs(t)) return new TutorialCue(TutorialCueKind.Option, i);
                                }
                                else if (ism.IsHighlighted(t) && !ism.IsReactPicked(t))
                                    return t.Kind == TargetKind.Player ? new TutorialCue(TutorialCueKind.Leader, t.Player) : new TutorialCue(TutorialCueKind.Unit, t.UnitId);
                        if (ism.CanConfirm) return new TutorialCue(TutorialCueKind.Confirm);
                        break;
                    }
            }
            // 別の操作の途中：取り消してから
            return ism.CanCancel ? new TutorialCue(TutorialCueKind.Cancel) : default(TutorialCue);
        }
    }

    // ==================================================================== その場の解説

    /// <summary>解説が指す場所。</summary>
    public enum TutorialAnchor { Goal, Hand, CardMenu, Energy, MyBattle, EndTurn, MyResonance, React, Choice, Center, Fusion, OppBattle }

    public sealed class TutorialHint
    {
        public string Id, Title, Body;
        /// <summary>止める型（閉じるか、光っている所を操作するまで他の操作を受け付けない）。</summary>
        public bool Blocking;
        public TutorialAnchor Anchor;
        /// <summary>1 回の対戦で出してよい回数（既定 1。記録があれば次からは出さない）。</summary>
        public int Max = 1;
    }

    public static class TutorialHints
    {
        public const int MaxBody = 90, MaxTitle = 12;
        static readonly List<TutorialHint> all = Build();
        public static IReadOnlyList<TutorialHint> All { get { return all; } }
        public static TutorialHint Get(string id) { foreach (var h in all) if (h.Id == id) return h; return null; }

        static List<TutorialHint> Build()
        {
            var l = new List<TutorialHint>();
            void Stop(string id, TutorialAnchor at, string title, string body) { l.Add(new TutorialHint { Id = id, Anchor = at, Title = title, Body = body, Blocking = true }); }
            void Note(string id, TutorialAnchor at, string title, string body, int max = 1) { l.Add(new TutorialHint { Id = id, Anchor = at, Title = title, Body = body, Max = max }); }
            Stop("H01", TutorialAnchor.Goal, "目標", "相手のライフを0にすれば勝ちです。目標はいつも右上に出ています。");
            Stop("H02", TutorialAnchor.CardMenu, "カードを使う", "カードをクリックして「使う」を選びます。カードの数字（コスト）の数だけエネルギーを使います。");
            Note("H03", TutorialAnchor.Energy, "エネルギー", "使ったエネルギーは暗くなります。エネルギーは毎ターン使い直せます。");
            Note("H04", TutorialAnchor.CardMenu, "属性の条件", "{属性}のカードを使うには、{属性}のエネルギーが1枚以上必要です。");
            Note("H05", TutorialAnchor.MyBattle, "出たばかり", "出たばかりのユニットは、次の自分のターンから攻撃できます。");
            Stop("H06", TutorialAnchor.MyBattle, "攻撃", "自分のユニットをクリックし、攻撃する相手（ユニットか本体）をクリックします。");
            Note("H07", TutorialAnchor.EndTurn, "ターン終了", "することが終わったら「ターン終了」を押します。");
            Stop("H10", TutorialAnchor.CardMenu, "チャージ", "「チャージ」を選ぶと、そのカードがエネルギーになります。チャージは1ターンに1回です。");
            Note("H11", TutorialAnchor.Energy, "チャージのコツ", "使いたいカードは手札に残し、今は使わないカードをチャージしましょう。");
            Stop("H20", TutorialAnchor.MyResonance, "残響", "{属性}のカードをチャージしたので、{属性}の「残響」が1個生まれました。残響は反応に使います。");
            Note("H21", TutorialAnchor.MyResonance, "無属性", "無属性のカードをチャージしても、残響は生まれません。");
            Stop("H22", TutorialAnchor.React, "反応", "残響が{数}個あります。「反応を宣言」で、残響2個を組み合わせて反応を起こせます。");
            Note("H23", TutorialAnchor.Choice, "組み合わせ", "反応は残響の属性の組み合わせで決まります。火と光なら「炎光の顕現」です。");
            Note("H24", TutorialAnchor.Center, "反応は何度でも", "反応は自分のターンなら何回でも起こせます（残響があれば）。使わずにためておくこともできます。");
            Stop("H25", TutorialAnchor.Choice, "残響の上限", "残響は6個までです。あふれるときは、消す残響を選びます。");
            Note("H26", TutorialAnchor.MyResonance, "残響は消えない", "残響はターンをまたいでも消えません。相手に消されることもありません。");
            Note("H27", TutorialAnchor.Choice, "対象を選ぶ", "光っているユニットをクリックします。「この対象で決定」が押せるときは、押すと決まります。1つに決まる対象は自動で選ばれます。");
            Stop("H30", TutorialAnchor.CardMenu, "カード連動", "「反応と連動して使う」なら、カードの属性1つと残響1個で反応を起こせます。");
            Note("H31", TutorialAnchor.Center, "順番", "連動した反応が先に起き、そのあとカードの効果が起きます。連動できるのは1回の使用につき1つです。");
            Note("H40", TutorialAnchor.Choice, "読み比べる", "候補の下に効果が書かれています。目的に合うものを選びましょう。");
            Note("H41", TutorialAnchor.MyBattle, "続く時間", "強化はターン終了まで。回避や軽減は、次の自分のターンの開始まで続きます。");
            Note("H50", TutorialAnchor.Fusion, "境界融合", "反応が起きると、境界融合の融合度が1上がります。2人で共通のゲージで、1人1ターンに1までです。");
            Stop("H51", TutorialAnchor.Fusion, "接触", "融合度3で「接触」に到達しました。複数の勢力を持つカードは、毎ターン最初の1枚だけコストが1少なくなります（最低1）。");
            Stop("H52", TutorialAnchor.Fusion, "ここで止まります", "この対戦では、境界融合は「接触」で止まります。反応はこのあとも使えます。");
            Note("H53", TutorialAnchor.Fusion, "上限", "上限（接触）のため、融合度は上がりません。");
            Note("H60", TutorialAnchor.Center, "相手のターン", "相手のターン中は反応できません。相手も、あなたの反応に割り込むことはできません。");
            Note("H61", TutorialAnchor.OppBattle, "攻撃誘引", "攻撃誘引を持つユニットがいる間は、本体を攻撃できません。先にそのユニットを攻撃します。");
            Note("H62", TutorialAnchor.MyBattle, "疾風", "疾風のユニットは、出たターンから攻撃できます。");
            Stop("H63", TutorialAnchor.Choice, "引き直し", "最初の手札を1回だけ引き直せます。戻したいカードをクリックして「○枚引き直す」を押します。そのままなら「このまま始める」です。");
            Note("H64", TutorialAnchor.Center, "先攻と後攻", "先攻は最初のターンにカードを引きません。後攻は最初のターンに1枚多く引きます。");
            Stop("H70", TutorialAnchor.Choice, "勢力の代用", "「接触」の効果で、足りない勢力の条件を1つ代わりに満たせます（1ターン1回）。使わないなら「使わない」を選びます。");
            Note("H90", TutorialAnchor.React, "反応のすすめ", "残響が{数}個あります。反応で一気に形勢を変えられるかもしれません。", 2);
            return l;
        }
    }

    /// <summary>出すと決まった解説（文の中の属性・数を埋めたもの）。</summary>
    public sealed class TutorialHintShown
    {
        public TutorialHint Hint;
        public string Body;
    }

    /// <summary>
    /// 解説を出す場面の判断と、初戦の記録。画面はイベントの束と操作の状態を渡し、返った解説を順に出す。
    /// 同じ解説は 2 回出さない（progress に記録。H90 だけ 1 対戦で 2 回まで）。
    /// </summary>
    public sealed class TutorialCoach
    {
        const int Human = 0, Cpu = 1;
        readonly GameEngine engine;
        readonly TutorialProgress progress;
        readonly int step;
        readonly Dictionary<string, int> shown = new Dictionary<string, int>();
        List<TutorialHintShown> found;
        bool reactedThisTurn;

        /// <summary>自分が起こした反応の回数。</summary>
        public int ReactionCount { get; private set; }
        /// <summary>残響が 2 個以上あるまま、反応せずに終えた自分のターンの数。</summary>
        public int IdleReactionTurns { get; private set; }

        public TutorialCoach(GameEngine engine, TutorialProgress progress, int step)
        {
            this.engine = engine; this.progress = progress; this.step = step;
        }

        /// <summary>負けたときの振り返り（1 つだけ）。</summary>
        public string Review
        {
            get
            {
                return IdleReactionTurns >= 3 ? "残響がたまったら、反応で一気に形勢を変えられます。"
                    : "相手の攻撃誘引は、反応で先に倒すと、本体まで攻撃が届きやすくなります。";
            }
        }

        void Show(string id, CardColor color = CardColor.Neutral)
        {
            var h = TutorialHints.Get(id);
            int n;
            shown.TryGetValue(id, out n);
            if (!progress.HintsEnabled || n >= h.Max || (n == 0 && progress.HintSeen(id))) return;
            shown[id] = n + 1;
            progress.MarkHint(id);
            found.Add(new TutorialHintShown { Hint = h, Body = h.Body.Replace("{属性}", Rules.ColorName(color))
                .Replace("{数}", engine.State.Players[Human].ResonanceTotal.ToString(CultureInfo.InvariantCulture)) });
        }

        /// <summary>局面・対戦の開始。</summary>
        public List<TutorialHintShown> OnStart() { found = new List<TutorialHintShown>(); Show("H01"); return found; }

        /// <summary>攻撃誘引がいるのに本体を攻撃しようとした。</summary>
        public List<TutorialHintShown> OnGuardBlocked() { found = new List<TutorialHintShown>(); Show("H61"); return found; }

        /// <summary>行動 1 回分のイベントを表示し終えた。</summary>
        public List<TutorialHintShown> OnEvents(IList<GameEvent> events)
        {
            found = new List<TutorialHintShown>();
            var me = engine.State.Players[Human];
            // カード連動は、反応の宣言のあとに同じ束の中で自分のカードの使用が続く
            bool linked = false;
            for (int i = 0; i < events.Count; i++)
                if (events[i].Type == EventType.ReactionDeclared && events[i].Player == Human && PresentationCues.LinkedCardIndex(events, i) >= 0) linked = true;
            bool roseToCap = false, rose = false;
            foreach (var e in events)
            {
                bool mine = e.Player == Human;
                var def = e.DefId != null && CardDatabase.Exists(e.DefId) ? CardDatabase.Get(e.DefId) : null;
                if (e.Type == EventType.FusionStageChanged) { roseToCap = true; }
                switch (e.Type)
                {
                    case EventType.CardPlayed:
                        if (mine) Show("H03");
                        break;
                    case EventType.UnitEntered:
                        if (mine && def != null) Show(def.Has(Keyword.Haste) ? "H62" : "H05");
                        break;
                    case EventType.Charged:
                        if (!mine) break;
                        Show("H11");
                        var energy = engine.State.Find(e.CardId);
                        if (step >= 3 && energy != null && energy.EffectiveChargeColor == CardColor.Neutral) Show("H21");
                        break;
                    case EventType.ResonanceGenerated:
                        if (mine && e.Amount > 0 && ChargedIn(events)) Show("H20", (CardColor)e.Value);
                        break;
                    case EventType.ReactionResolved:
                        if (mine) { ReactionCount++; reactedThisTurn = true; Show("H24"); if (linked) Show("H31"); }
                        rose = true;
                        if (roseToCap && step >= 5) { Show("H50"); Show("H51"); if (step == 6) Show("H52"); }
                        else if (step == 6 && mine && engine.State.FusionGauge >= engine.State.Config.MaxFusionGauge) Show("H53");
                        break;
                    case EventType.TurnStarted:
                        if (step != 6) break;
                        if (mine) { reactedThisTurn = false; Show("H64"); }
                        else Show("H60");
                        break;
                    case EventType.TurnEnded:
                        if (!mine || step != 6) break;
                        if (me.ResonanceTotal > 0) Show("H26");
                        if (me.ResonanceTotal >= 2 && !reactedThisTurn) IdleReactionTurns++;
                        break;
                }
            }
            if (rose && step >= 5) Show("H50");
            foreach (var u in me.Battle)
                if (u.EvasionCharges > 0 || u.GrantedReduction > 0 || u.GrantedProtection || u.GrantedStealth || u.DelayedUntilTurn == engine.State.TurnNumber) Show("H41");
            return found;
        }

        static bool ChargedIn(IList<GameEvent> events) { foreach (var e in events) if (e.Type == EventType.Charged && e.Player == Human) return true; return false; }

        /// <summary>自分の操作の状態が変わった（入力待ちになった・カードを選んだ・一覧を開いた）。</summary>
        public List<TutorialHintShown> OnUi(InteractionStateMachine ism)
        {
            found = new List<TutorialHintShown>();
            var s = engine.State; var me = s.Players[Human];
            switch (ism.State)
            {
                case UiState.Idle:
                    {
                        bool attacker = false, playable = false, react = false;
                        foreach (var u in me.Battle) if (engine.CheckAttacker(Human, u.Id) == FailReason.None) attacker = true;
                        foreach (var c in me.Hand) if (engine.CheckPlay(Human, c.Id) == FailReason.None) playable = true;
                        if (me.ResonanceTotal >= 2)
                            foreach (var a in engine.GetLegalActions(Human)) if (a.Type == ActionType.React) { react = true; break; }
                        bool charge = step >= 2 && me.Hand.Count > 0 && me.ChargesLeft() > 0;
                        if (attacker) Show("H06");
                        if (react && step >= 3) Show("H22");
                        if (react && step == 6 && IdleReactionTurns >= 2 && !reactedThisTurn && IdleShown()) Show("H90");
                        if (!attacker && !playable && !react && !charge) Show("H07");
                        break;
                    }
                case UiState.CardMenu:
                    {
                        var c = s.Find(ism.SelectedCard);
                        if (step >= 4 && ism.HasLinkCandidates()) { Show("H30"); break; }
                        if (step >= 2 && ism.ChargeBlockReason() == null) Show("H10");
                        else if (ism.UseBlockReason() == null) Show("H02");
                        if (c != null && engine.CheckPlay(Human, c.Id) == FailReason.NeedColor) Show("H04", MissingColor(me, c.Def));
                        break;
                    }
                case UiState.ReactMenu:
                    Show("H23");
                    if (ism.Options.Count >= 2) Show("H40");
                    break;
                case UiState.ReactTarget: Show("H27"); break;
                case UiState.Mulligan: Show("H63"); break;
                case UiState.ChargeErase:
                case UiState.PendingErase: Show("H25"); break;
                case UiState.Contact: Show("H70"); break;
            }
            return found;
        }

        int lastIdleShown;
        /// <summary>H90 は同じターンに 2 回出さない。</summary>
        bool IdleShown()
        {
            if (lastIdleShown == engine.State.TurnNumber) return false;
            lastIdleShown = engine.State.TurnNumber;
            return true;
        }

        static CardColor MissingColor(PlayerState p, CardDefinition d)
        {
            foreach (var c in d.AllColors) if (c != CardColor.Neutral && p.UntappedEnergyOf(c) == 0) return c;
            return d.Color;
        }
    }

    static class TutorialPlayerExtensions
    {
        public static int ChargesLeft(this PlayerState p) { return p.ChargeAllowance - p.ChargesUsed; }
    }

    // ==================================================================== 配置

    public static class TutorialLayout
    {
        /// <summary>目標の帯（ターン表示のすぐ下）。</summary>
        public static readonly LayoutBox Goal = new LayoutBox(1510, 58, 400, 40);
        /// <summary>目標の帯を出すときのカード詳細（縦横比は通常と同じ）。</summary>
        public static readonly LayoutBox Detail = new LayoutBox(1574, 102, 271, 380);
        public const float HintW = 600, Gap = 24, Margin = 12;

        /// <summary>吹き出しの高さ（本文 24px・1 行 22 字で見積もる）。</summary>
        public static float HintHeight(string body, bool blocking)
        {
            int lines = (body.Length + 21) / 22;
            return 62 + lines * 34 + (blocking ? 66 : 14);
        }

        /// <summary>吹き出しを対象の横（左の列なら右、右パネルなら左、それ以外は上 → 下）に、重ならないように置く。</summary>
        public static LayoutBox Place(LayoutBox t, float w, float h)
        {
            float cx = Clamp(t.CenterX - w / 2, Margin, BattleLayout.ScreenW - Margin - w);
            float cy = Clamp(t.CenterY - h / 2, Margin, BattleLayout.ScreenH - Margin - h);
            var right = new LayoutBox(t.Right + Gap, cy, w, h);
            var left = new LayoutBox(t.X - Gap - w, cy, w, h);
            var above = new LayoutBox(cx, t.Y - Gap - h, w, h);
            var below = new LayoutBox(cx, t.Bottom + Gap, w, h);
            var order = t.Right <= BattleLayout.LaneX ? new[] { right, below, above, left }
                : t.X >= BattleLayout.BoardRight ? new[] { left, below, above, right }
                : new[] { above, below, right, left };
            foreach (var b in order) if (Screen.Contains(b)) return b;
            return new LayoutBox(cx, cy, w, h);
        }

        static readonly LayoutBox Screen = new LayoutBox(0, 0, BattleLayout.ScreenW, BattleLayout.ScreenH);
        static float Clamp(float v, float min, float max) { return v < min ? min : v > max ? max : v; }
    }
}

namespace MiraesChronicle.Core.Puzzle
{
    using System;
    using System.Globalization;
    using System.Text;

    // ==================================================================== MC-20261231-02: 固定局面（パズル）（設計 MC-20261224-03）
    // ルール本体（GameEngine）は使うだけ。局面は GameEngine.FromState で作る。公開後は ID（保存に使う）を変えない。

    public enum PuzzleGoal
    {
        /// <summary>とどめ：このターンのうちに相手のライフを 0 にする。</summary>
        LifeZero,
        /// <summary>制圧：ターン終了の処理のあと、相手のユニットが 0 体で、最初からいた味方が全員残っている。</summary>
        WipeKeepAll,
    }

    public sealed class PuzzleSide
    {
        public int Life = Rules.StartingLife;
        public string[] Hand = new string[0];
        public CardColor[] Energy = new CardColor[0];
        public string[] Board = new string[0];
        public CardColor[] Resonance = new CardColor[0];
        public string[] Graveyard = new string[0];
    }

    public enum PuzzleMoveKind { Charge, Play, React, Attack, Contact, EndTurn }

    /// <summary>
    /// 想定解の 1 手。カードは定義 ID で書く。対象は「自分のユニット（場に無ければ自分の墓地）」、先頭に ! を付けると「相手のユニット」、! だけなら「相手本体」。
    /// </summary>
    public sealed class PuzzleMove
    {
        public PuzzleMoveKind Kind;
        public string Card;
        public string Target;
        public CardColor Color = CardColor.Neutral;
        /// <summary>反応・連動の属性の組（連動では A がカードの属性、B が残響の属性）。反応を使わなければどちらも無。</summary>
        public CardColor A = CardColor.Neutral, B = CardColor.Neutral;
        /// <summary>反応の 1 つ目・2 つ目の対象。</summary>
        public string[] First = new string[0], Second = new string[0];
        public Faction Faction;

        public bool HasReaction { get { return A != CardColor.Neutral; } }

        public static PuzzleMove Charge(string card, CardColor color) { return new PuzzleMove { Kind = PuzzleMoveKind.Charge, Card = card, Color = color }; }
        public static PuzzleMove Play(string card, string target = null) { return new PuzzleMove { Kind = PuzzleMoveKind.Play, Card = card, Target = target }; }
        public static PuzzleMove Attack(string unit, string target) { return new PuzzleMove { Kind = PuzzleMoveKind.Attack, Card = unit, Target = target }; }
        public static PuzzleMove React(CardColor a, CardColor b, string[] first, params string[] second) { return new PuzzleMove { Kind = PuzzleMoveKind.React, A = a, B = b, First = first, Second = second }; }
        public static PuzzleMove Contact(Faction f) { return new PuzzleMove { Kind = PuzzleMoveKind.Contact, Faction = f }; }
        public static PuzzleMove End() { return new PuzzleMove { Kind = PuzzleMoveKind.EndTurn }; }
        /// <summary>カードの使用に反応を連動させる。</summary>
        public PuzzleMove Link(CardColor card, CardColor resonance, string[] first, params string[] second) { A = card; B = resonance; First = first; Second = second; return this; }

        /// <summary>今の盤面での行動。カードや対象が見つからなければ null。</summary>
        public GameAction? ToAction(GameState s, int player)
        {
            var me = s.Players[player];
            switch (Kind)
            {
                case PuzzleMoveKind.EndTurn: return GameAction.EndTurn(player);
                case PuzzleMoveKind.Contact: return new GameAction { Player = player, Type = ActionType.ChooseContact, ContactFaction = Faction };
                case PuzzleMoveKind.React:
                    {
                        var r = GameAction.React(player, A, B);
                        r.ReactTargetsExplicit = true;
                        return Resolve(s, player, First, out r.Targets) && Resolve(s, player, Second, out r.Targets2) ? r : (GameAction?)null;
                    }
                case PuzzleMoveKind.Attack:
                    {
                        var u = FindDef(me.Battle, Card);
                        Target t;
                        return u != null && Resolve(s, player, Target, out t) ? GameAction.Attack(player, u.Id, t) : (GameAction?)null;
                    }
                default:
                    {
                        var c = FindDef(me.Hand, Card);
                        if (c == null) return null;
                        if (Kind == PuzzleMoveKind.Charge) { var a = GameAction.Charge(player, c.Id); a.ColorChoice = (int)Color; return a; }
                        var t = Core.Target.None;
                        if (Target != null && !Resolve(s, player, Target, out t)) return null;
                        var p = GameAction.Play(player, c.Id, t);
                        if (!HasReaction) return p;
                        p.LinkedA = (int)A; p.LinkedB = (int)B; p.ColorChoice = (int)A;
                        p.ReactTargetsExplicit = true;
                        return Resolve(s, player, First, out p.LinkedTargets) && Resolve(s, player, Second, out p.Targets2) ? p : (GameAction?)null;
                    }
            }
        }

        static CardInstance FindDef(List<CardInstance> list, string id) { foreach (var c in list) if (c.Def.Id == id) return c; return null; }

        static bool Resolve(GameState s, int player, string name, out Target t)
        {
            t = Core.Target.None;
            bool enemy = name[0] == '!';
            if (enemy && name.Length == 1) { t = Core.Target.ToPlayer(1 - player); return true; }
            var side = s.Players[enemy ? 1 - player : player];
            var u = FindDef(side.Battle, enemy ? name.Substring(1) : name) ?? (enemy ? null : FindDef(side.Graveyard, name));
            if (u == null) return false;
            t = Core.Target.ToUnit(u.Id, u.Owner);
            return true;
        }

        static bool Resolve(GameState s, int player, string[] names, out List<Target> list)
        {
            list = new List<Target>();
            foreach (var n in names) { Target t; if (!Resolve(s, player, n, out t)) return false; list.Add(t); }
            return true;
        }

        /// <summary>行われた行動 a がこの手に当たるか。使用・反応の対象の違いは問わない（この先も解けるかは PuzzleSession が確かめる）。</summary>
        internal bool Matches(GameAction a, GameState before)
        {
            var c = before.Find(a.CardId);
            switch (Kind)
            {
                case PuzzleMoveKind.EndTurn: return a.Type == ActionType.EndTurn;
                case PuzzleMoveKind.Contact: return a.Type == ActionType.ChooseContact;
                case PuzzleMoveKind.Charge: return a.Type == ActionType.Charge && c.Def.Id == Card;
                case PuzzleMoveKind.React: return a.Type == ActionType.React && Reactions.Get((CardColor)a.ReactionA, (CardColor)a.ReactionB) == Reactions.Get(A, B);
                case PuzzleMoveKind.Play:
                    return a.Type == ActionType.Play && c.Def.Id == Card && (a.LinkedA >= 0) == HasReaction
                        && (!HasReaction || Reactions.Get((CardColor)a.LinkedA, (CardColor)a.LinkedB) == Reactions.Get(A, B));
                default:
                    if (a.Type != ActionType.Attack || c.Def.Id != Card) return false;
                    if (a.Target.Kind == TargetKind.Player) return Target == "!";
                    return "!" + before.Find(a.Target.UnitId).Def.Id == Target;
            }
        }

        static string NameOf(string target) { return target == "!" ? "相手本体" : CardDatabase.Get(target.TrimStart('!')).Name; }
        static string NamesOf(string[] targets) { var l = new List<string>(); foreach (var t in targets) l.Add(NameOf(t)); return string.Join("と", l.ToArray()); }

        /// <summary>ヒント③に出す文。</summary>
        public string Text
        {
            get
            {
                string react = "";
                if (HasReaction)
                {
                    var r = Reactions.Get(A, B);
                    // 2 つ目の対象は、1 つ目と同じなら書かない
                    string targets = NamesOf(First), second = NamesOf(Second);
                    if (second.Length > 0 && second != targets) targets += "。続けて" + second;
                    react = "反応「" + r.Name + "」（対象：" + targets + "）";
                }
                switch (Kind)
                {
                    case PuzzleMoveKind.Charge: return NameOf(Card) + "を" + (CardDatabase.Get(Card).IsMultiColor ? Rules.ColorName(Color) + "として" : "") + "チャージする";
                    case PuzzleMoveKind.Play: return NameOf(Card) + "を" + (Target != null ? NameOf(Target) + "に" : "") + "使う" + (react.Length > 0 ? "。連動は" + react : "");
                    case PuzzleMoveKind.React: return react + "を起こす";
                    case PuzzleMoveKind.Attack: return NameOf(Card) + "で" + NameOf(Target) + "を攻撃する";
                    case PuzzleMoveKind.Contact: return "「接触」の代用で" + Rules.FactionName(Faction) + "を選ぶ";
                    default: return "ターンを終了する";
                }
            }
        }
    }

    public sealed class PuzzleScenario
    {
        public string Id, Title;
        /// <summary>段階（1〜4）。</summary>
        public int Level;
        public PuzzleGoal Goal;
        public PuzzleSide Me, Opponent;
        public int Fusion;
        /// <summary>始める前に出す短い説明（P303 の「融合」。無ければ null）。</summary>
        public string Intro;
        /// <summary>ヒント①着眼点・②使う反応（③は Solution を 1 手ずつ出す）。</summary>
        public string Hint1, Hint2;
        /// <summary>解けたあとの解説。</summary>
        public string Note;
        public PuzzleMove[] Solution;

        /// <summary>画面に出す番号（P101 など）。</summary>
        public string Label { get { return Id.ToUpperInvariant(); } }
        public string GoalText
        {
            get { return Goal == PuzzleGoal.LifeZero ? "とどめ：このターンに相手のライフを0にする" : "制圧：相手を全滅させ、最初からいる味方を全員残す"; }
        }
    }

    /// <summary>12 問の定義。カードはすべて既存のもの。局面と想定解は提案書 MC-20261224-03 の第 3 章。</summary>
    public static class Puzzles
    {
        public const int LevelCount = 4, PerLevel = 3, NeededToUnlock = 2;
        /// <summary>山札は古びたゴーレム 8 枚に固定する（中身を変えると P202・P401・P403 に別解が出る）。</summary>
        public const string DeckCard = "old_golem";
        public const int DeckCount = 8;
        /// <summary>局面の通算ターン（先攻＝あなたの 3 ターン目）。</summary>
        public const int StartTurn = 5;
        /// <summary>境界融合の上限（通常の対戦と同じ）。</summary>
        public const int MaxFusion = 12;
        public const int MyLife = 10;

        const CardColor F = CardColor.Fire, W = CardColor.Water, G = CardColor.Nature, E = CardColor.Earth, L = CardColor.Light, D = CardColor.Dark, N = CardColor.Neutral;

        static string[] U(params string[] names) { return names; }
        static CardColor[] C(params CardColor[] colors) { return colors; }

        static PuzzleSide Mine(string[] board, string[] hand, CardColor[] energy, CardColor[] resonance, params string[] graveyard)
        {
            return new PuzzleSide { Life = MyLife, Board = board, Hand = hand, Energy = energy, Resonance = resonance, Graveyard = graveyard };
        }

        static PuzzleSide Foe(int life, params string[] board) { return new PuzzleSide { Life = life, Board = board, Hand = new[] { DeckCard, DeckCard } }; }

        public static string LevelName(int level)
        {
            switch (level) { case 1: return "初級"; case 2: return "中級"; case 3: return "上級"; case 4: return "特級"; default: return ""; }
        }

        public static readonly IReadOnlyList<PuzzleScenario> All = Array.AsReadOnly(new[]
        {
            // ---------------------------------------------------------------- 初級
            new PuzzleScenario
            {
                Id = "p101", Level = 1, Title = "もう一歩", Goal = PuzzleGoal.LifeZero,
                Me = Mine(U("old_golem"), U("tailwind_sprite", "fire_imp"), C(N, N), C(G)),
                Opponent = Foe(5, "squire"),
                Hint1 = "どちらのカードをチャージするかで、起こせる反応が変わります。壁を倒したあと、もう一度攻撃できれば本体に届きます。",
                Hint2 = "反応「疾風連舞」（風＋風）を使います。",
                Note = "チャージする属性で、起こせる反応が変わります。火をチャージした「烈風連撃」では攻撃力が4になり、1足りません。",
                Solution = new[]
                {
                    PuzzleMove.Charge("tailwind_sprite", G), PuzzleMove.Attack("old_golem", "!squire"), PuzzleMove.React(G, G, U("old_golem")), PuzzleMove.Attack("old_golem", "!"),
                },
            },
            new PuzzleScenario
            {
                Id = "p102", Level = 1, Title = "貫く牙", Goal = PuzzleGoal.LifeZero,
                Me = Mine(U("horned_boar"), U("fire_imp", "clay_gnome"), C(E, E), C(F)),
                Opponent = Foe(5, "squire"),
                Hint1 = "角イノシシは貫通を持ちます。壁を攻撃しても、余ったダメージは本体に届きます。",
                Hint2 = "反応「炎上連撃」（火＋火）を使います。",
                Note = "壁を先に倒さなくても、貫通なら越えられます。「溶岩要塞」では強化が+2なので、本体に届きません。",
                Solution = new[] { PuzzleMove.Charge("fire_imp", F), PuzzleMove.React(F, F, U("horned_boar")), PuzzleMove.Attack("horned_boar", "!squire") },
            },
            new PuzzleScenario
            {
                Id = "p103", Level = 1, Title = "霧が晴れたら", Goal = PuzzleGoal.WipeKeepAll,
                Me = Mine(U("old_golem"), U("wave_sprite", "clay_gnome"), C(N, N), C(F)),
                Opponent = Foe(Rules.StartingLife, "shadow_assassin", "soldier", "soldier"),
                Hint1 = "攻撃は1回だけです。1体を攻撃で倒し、残りをまとめて倒す方法を探しましょう。",
                Hint2 = "反応「霧爆」（火＋水）を使います。",
                Note = "大きい相手は戦闘で、小さい相手は反応でまとめて倒します。兵士を攻撃すると、影の刺客が残ってしまいます。",
                Solution = new[]
                {
                    PuzzleMove.Charge("wave_sprite", W), PuzzleMove.Attack("old_golem", "!shadow_assassin"), PuzzleMove.React(F, W, U("old_golem")), PuzzleMove.End(),
                },
            },
            // ---------------------------------------------------------------- 中級
            new PuzzleScenario
            {
                Id = "p201", Level = 2, Title = "二つの顔", Goal = PuzzleGoal.LifeZero,
                Me = Mine(U("horned_boar"), U("terrace_gnome", "tailwind_sprite"), C(F, G), C(L)),
                Opponent = Foe(7, "shell_tortoise", "ghoul"),
                Hint1 = "段丘の小人は土と風のカードです。どちらの属性でチャージするかを選べます。",
                Hint2 = "追い風の精に、反応「疾風連舞」（風＋風）を連動させます。",
                Note = "複合属性のカードは、必要な残響に合わせて属性を選べます。最初からある光の残響を使う「光翼の顕現」では、1足りません。",
                Solution = new[]
                {
                    PuzzleMove.Charge("terrace_gnome", G), PuzzleMove.Play("tailwind_sprite").Link(G, G, U("horned_boar")),
                    PuzzleMove.Attack("horned_boar", "!shell_tortoise"), PuzzleMove.Attack("horned_boar", "!"), PuzzleMove.Attack("tailwind_sprite", "!"),
                },
            },
            new PuzzleScenario
            {
                Id = "p202", Level = 2, Title = "帰ってきた一枚", Goal = PuzzleGoal.LifeZero,
                Me = Mine(U("horned_boar"), U("swift_scout", "whirlpool"), C(F, W, W, W), C(W, W)),
                Opponent = Foe(7, "old_golem", "wave_sprite"),
                Hint1 = "渦潮は、自分のユニットも手札に戻せます。攻撃を終えたユニットに、まだ使い道はないでしょうか。",
                Hint2 = "反応「清風の巡り」（水＋風）を、疾風の斥候に使います。",
                Note = "攻撃し終えたユニットも資源になります。手札に戻した角イノシシが、風のエネルギーと残響になりました。",
                Solution = new[]
                {
                    PuzzleMove.Attack("horned_boar", "!"), PuzzleMove.Play("whirlpool", "horned_boar"), PuzzleMove.Charge("horned_boar", G), PuzzleMove.Play("swift_scout"),
                    PuzzleMove.Attack("swift_scout", "!"), PuzzleMove.React(W, G, U("swift_scout")), PuzzleMove.Attack("swift_scout", "!"),
                },
            },
            new PuzzleScenario
            {
                Id = "p203", Level = 2, Title = "倒れない牙", Goal = PuzzleGoal.WipeKeepAll,
                Me = Mine(U("mercenary", "horned_boar"), U("stone_skin", "clay_gnome"), C(W, L), C(W)),
                Opponent = Foe(Rules.StartingLife, "blaze_knight", "shell_tortoise"),
                Hint1 = "反応の強化はターン終了で切れますが、岩の鎧の強化は残ります。切れたあとの体力まで数えましょう。",
                Hint2 = "岩の鎧に、反応「大地の守護」（土＋土）を連動させます。",
                Note = "反応の強化はターン終了で切れ、カードの永続の強化は残ります。「深淵の壁」では攻撃力が3のままで、業火の騎士を倒せません。",
                Solution = new[]
                {
                    PuzzleMove.Charge("clay_gnome", E), PuzzleMove.Play("stone_skin", "horned_boar").Link(E, E, U("horned_boar")),
                    PuzzleMove.Attack("mercenary", "!shell_tortoise"), PuzzleMove.Attack("horned_boar", "!blaze_knight"), PuzzleMove.End(),
                },
            },
            // ---------------------------------------------------------------- 上級
            new PuzzleScenario
            {
                Id = "p301", Level = 3, Title = "仲間の火種", Goal = PuzzleGoal.LifeZero,
                Me = Mine(U("old_golem"), U("stone_skin", "swift_scout", "flame_bolt"), C(F, G, G, G), C(G)),
                Opponent = Foe(15, "ghoul", "ice_guard"),
                Hint1 = "疾風の斥候とフレイムボルトは、どちらもブレイズのカードです。同じ勢力の2枚目を使うと、何かが起こります。",
                Hint2 = "疾風の斥候に「疾風連舞」（風＋風）、フレイムボルトに「溶岩要塞」（火＋土）を連動させます。",
                Note = "2つの連動でゴーレムを育て、ブレイズの2枚目の使用で起きるシナジーが、最後の1ダメージになります。",
                Solution = new[]
                {
                    PuzzleMove.Charge("stone_skin", E), PuzzleMove.Play("swift_scout").Link(G, G, U("old_golem")),
                    PuzzleMove.Play("flame_bolt", "!ice_guard").Link(F, E, U("old_golem")), PuzzleMove.Attack("swift_scout", "!ice_guard"),
                    PuzzleMove.Attack("old_golem", "!"), PuzzleMove.Attack("old_golem", "!"),
                },
            },
            new PuzzleScenario
            {
                Id = "p302", Level = 3, Title = "境界が触れるとき", Goal = PuzzleGoal.LifeZero, Fusion = 2,
                Me = Mine(U("white_knight"), U("flamewing_angel", "squirrel"), C(F, F, G, L), C(F, G)),
                Opponent = Foe(13, "whitestone_sentry"),
                Hint1 = "融合度は2です。反応を1回起こすと3になり、「接触」に到達します。炎翼の天使は2つの勢力を持っています。",
                Hint2 = "炎翼の天使に「炎光の顕現」（火＋光）を連動させ、そのあと「疾風連舞」（風＋風）を起こします。",
                Note = "反応で段階が進み、その場で接触の代用が使えるようになります。ブレイズの1ダメージが決め手です。",
                Solution = new[]
                {
                    PuzzleMove.Charge("squirrel", G), PuzzleMove.Play("flamewing_angel", "!whitestone_sentry").Link(L, F, U("!whitestone_sentry"), "white_knight"),
                    PuzzleMove.Contact(Faction.Blaze), PuzzleMove.React(G, G, U("white_knight")), PuzzleMove.Attack("white_knight", "!"), PuzzleMove.Attack("white_knight", "!"),
                },
            },
            new PuzzleScenario
            {
                Id = "p303", Level = 3, Title = "融合の一押し", Goal = PuzzleGoal.LifeZero, Fusion = 8,
                Me = Mine(U("old_golem", "gale_rider"), U("clay_gnome", "gale_rider"), C(L, L), C(L, L, L)),
                Opponent = Foe(11, "ghoul", "moving_wall"),
                Intro = "融合度が9になると、境界融合の段階「融合」に到達します。\n「融合」の間、複数の勢力を持つユニットは+1/+1されます。\n反応を起こすと融合度が1上がります（1人1ターンに1まで）。今は8です。",
                Hint1 = "反応を1回起こすと「融合」に到達します。どちらのユニットが複数の勢力を持っているかを確かめましょう。",
                Hint2 = "「結束の光」（光＋光）と「光翼の顕現」（風＋光）を使います。",
                Note = "「融合」に到達すると、2つの勢力を持つ烈風の騎手だけがさらに強くなります。だから、2回攻撃するのは騎手です。",
                Solution = new[]
                {
                    PuzzleMove.Charge("gale_rider", G), PuzzleMove.React(L, L, U("old_golem", "gale_rider"), "old_golem"),
                    PuzzleMove.React(G, L, U("old_golem", "gale_rider"), "gale_rider"), PuzzleMove.Attack("gale_rider", "!moving_wall"),
                    PuzzleMove.Attack("old_golem", "!"), PuzzleMove.Attack("gale_rider", "!"),
                },
            },
            // ---------------------------------------------------------------- 特級
            new PuzzleScenario
            {
                Id = "p401", Level = 4, Title = "墓地からの火", Goal = PuzzleGoal.LifeZero,
                Me = Mine(U("ghoul"), U("rockfall", "shadow_hide", "fire_imp"), C(F, F, D), C(F, E), "berserker", "blaze_knight"),
                Opponent = Foe(8, "ice_guard", "whitestone_sentry"),
                Hint1 = "墓地の爆炎の狂戦士を手札に戻すと、このターンのコストが1少なくなります。壁を倒す役と、とどめの役を分けましょう。",
                Hint2 = "火花の小鬼に「溶岩要塞」、影隠れに「記憶の継承」、爆炎の狂戦士に「炎上連撃」を連動させます。",
                Note = "3つの連動の対象を、壁を倒す屍鬼と、とどめの小鬼に分けました。ブレイズの2枚目の1ダメージと、炎上連撃の1ダメージも効いています。",
                Solution = new[]
                {
                    PuzzleMove.Charge("rockfall", E), PuzzleMove.Play("fire_imp").Link(F, E, U("ghoul")), PuzzleMove.Play("shadow_hide", "fire_imp").Link(D, E, U("berserker")),
                    PuzzleMove.Play("berserker").Link(F, F, U("fire_imp")), PuzzleMove.Attack("ghoul", "!ice_guard"), PuzzleMove.Attack("berserker", "!whitestone_sentry"),
                    PuzzleMove.Attack("fire_imp", "!"),
                },
            },
            new PuzzleScenario
            {
                Id = "p402", Level = 4, Title = "二度のチャージ", Goal = PuzzleGoal.LifeZero,
                Me = Mine(U("old_golem"), U("fire_imp", "squirrel", "vein_digger", "tailwind_sprite"), C(G, E), C(F)),
                Opponent = Foe(11, "ice_guard"),
                Hint1 = "地脈の掘り手を使うと、もう1回チャージできます。使える反応を見送って、残響をためるのも手です。",
                Hint2 = "追い風の精に「疾風連舞」（風＋風）を連動させ、あとから「炎上連撃」（火＋火）を起こします。",
                Note = "使える反応をあえて見送り、火の残響を2個ためるのが鍵です。掘り手に「溶岩要塞」を連動させると、残響が足りなくなります。",
                Solution = new[]
                {
                    PuzzleMove.Charge("fire_imp", F), PuzzleMove.Play("vein_digger"), PuzzleMove.Charge("squirrel", G), PuzzleMove.Play("tailwind_sprite").Link(G, G, U("old_golem")),
                    PuzzleMove.Attack("old_golem", "!ice_guard"), PuzzleMove.Attack("old_golem", "!"), PuzzleMove.React(F, F, U("tailwind_sprite")), PuzzleMove.Attack("tailwind_sprite", "!"),
                },
            },
            new PuzzleScenario
            {
                Id = "p403", Level = 4, Title = "誰も欠けずに", Goal = PuzzleGoal.WipeKeepAll,
                Me = Mine(U("berserker", "rock_ram"), U("wave_sprite", "stone_skin", "furnace"), C(W, E, E), C(G)),
                Opponent = Foe(Rules.StartingLife, "wave_sprite", "ice_guard", "shadow_assassin"),
                Hint1 = "2体で3体を倒すので、どちらかが2回攻撃します。ターン終了で強化が切れても倒れないように割り当てましょう。",
                Hint2 = "岩の鎧に「溶岩要塞」（火＋土）、小波の精に「清風の巡り」（水＋風）を連動させます。",
                Note = "だれが2回攻撃し、だれが強化を受けるかの役割分担です。強化の割り当て方は1つではなく、ほかの解き方もあります。",
                Solution = new[]
                {
                    PuzzleMove.Charge("furnace", F), PuzzleMove.Play("stone_skin", "berserker").Link(E, F, U("berserker")), PuzzleMove.Play("wave_sprite").Link(W, G, U("berserker")),
                    PuzzleMove.Attack("berserker", "!ice_guard"), PuzzleMove.Attack("berserker", "!wave_sprite"), PuzzleMove.Attack("rock_ram", "!shadow_assassin"), PuzzleMove.End(),
                },
            },
        });

        public static PuzzleScenario Get(string id) { foreach (var p in All) if (p.Id == id) return p; return null; }

        public static List<PuzzleScenario> OfLevel(int level) { var l = new List<PuzzleScenario>(); foreach (var p in All) if (p.Level == level) l.Add(p); return l; }

        /// <summary>並び順の次の問題（最後なら null）。</summary>
        public static PuzzleScenario After(PuzzleScenario p) { for (int i = 0; i + 1 < All.Count; i++) if (All[i] == p) return All[i + 1]; return null; }

        /// <summary>局面のエネルギーに置くカード（属性ごとに 1 種）。</summary>
        static string EnergyCard(CardColor c)
        {
            switch (c)
            {
                case CardColor.Fire: return "fire_imp";
                case CardColor.Water: return "wave_sprite";
                case CardColor.Nature: return "tailwind_sprite";
                case CardColor.Earth: return "clay_gnome";
                case CardColor.Light: return "squire";
                case CardColor.Dark: return "shadow_familiar";
                default: return DeckCard;
            }
        }

        public static GameState Build(PuzzleScenario sc)
        {
            // 融合度 9 以上で始めるなら、段階の +1/+1 と特異点の開始ターンを自分で用意する必要がある（12 問には無い）
            if (sc.Fusion >= (int)FusionStage.Fusion) throw new NotSupportedException(sc.Id + ": Fusion " + sc.Fusion);
            var s = new GameState { Active = 0, FirstPlayer = 0, TurnNumber = StartTurn, FusionGauge = sc.Fusion, Config = new GameConfig { MaxFusionGauge = MaxFusion } };
            // 乱数は使わない問題だけだが、既定値（0）に依存しないよう固定の種を入れる
            s.Seed = 1; s.RngState = GameState.InitialRngState(1);
            for (int p = 0; p < 2; p++)
            {
                var side = p == 0 ? sc.Me : sc.Opponent;
                var ps = new PlayerState { Index = p, Life = side.Life, MulliganDone = true };
                s.Players[p] = ps;
                for (int i = 0; i < DeckCount; i++) Add(s, ps.Deck, p, DeckCard, Zone.Deck);
                foreach (var id in side.Hand) Add(s, ps.Hand, p, id, Zone.Hand);
                foreach (var c in side.Energy) Add(s, ps.Energy, p, EnergyCard(c), Zone.Energy).ChargeColor = c;
                foreach (var id in side.Board) Add(s, ps.Battle, p, id, Zone.Battle).EnterOrder = ++s.EnterCounter;
                foreach (var id in side.Graveyard) Add(s, ps.Graveyard, p, id, Zone.Graveyard);
                foreach (var c in side.Resonance) ps.Resonance[(int)c]++;
            }
            return s;
        }

        static CardInstance Add(GameState s, List<CardInstance> list, int owner, string id, Zone zone)
        {
            var c = new CardInstance { Id = s.NextInstanceId++, Def = CardDatabase.Get(id), Owner = owner, Zone = zone };
            list.Add(c);
            return c;
        }
    }

    // ==================================================================== 進行の保存

    public enum PuzzleStatus { None, Clear, ClearNoHint }

    /// <summary>
    /// パズルの記録（settings.txt の puzzle.* のキー）。読み書きは純粋関数で、ファイルには触れない。
    /// 段階の解放は、クリアの記録と「すべて開く」から決まる（クリアの記録は消えないので、開いた段階が閉じることは無い）。
    /// </summary>
    public sealed class PuzzleProgress
    {
        public const string Prefix = "puzzle.";
        public const string KeyVersion = Prefix + "version", KeyUnlockAll = Prefix + "unlock_all";
        public const string ValueClear = "clear", ValueNoHint = "clear_nohint";
        public const int FormatVersion = 1;

        readonly Dictionary<string, PuzzleStatus> status = new Dictionary<string, PuzzleStatus>();
        /// <summary>設定の「すべて開く」。</summary>
        public bool UnlockAll;

        public PuzzleStatus StatusOf(string id) { PuzzleStatus s; return id != null && status.TryGetValue(id, out s) ? s : PuzzleStatus.None; }

        /// <summary>解けた。「ヒントなしでクリア」は、あとからヒントありで解いても消えない。</summary>
        public void Clear(string id, bool usedHint)
        {
            if (Puzzles.Get(id) == null || StatusOf(id) == PuzzleStatus.ClearNoHint) return;
            status[id] = usedHint ? PuzzleStatus.Clear : PuzzleStatus.ClearNoHint;
        }

        public int ClearedIn(int level) { int n = 0; foreach (var p in Puzzles.OfLevel(level)) if (StatusOf(p.Id) != PuzzleStatus.None) n++; return n; }
        public int ClearedCount { get { return status.Count; } }

        /// <summary>初級は最初から。次の段階は、前の段階を 3 問中 2 問解くと開く。</summary>
        public bool IsOpen(int level) { return level <= 1 || UnlockAll || ClearedIn(level - 1) >= Puzzles.NeededToUnlock; }

        public static PuzzleProgress Read(SettingsDoc doc)
        {
            var p = new PuzzleProgress();
            if (doc == null) return p;
            foreach (var sc in Puzzles.All)
            {
                string v = doc.Get(Prefix + sc.Id);
                if (v == ValueClear) p.status[sc.Id] = PuzzleStatus.Clear;
                else if (v == ValueNoHint) p.status[sc.Id] = PuzzleStatus.ClearNoHint;
            }
            p.UnlockAll = doc.Get(KeyUnlockAll) == "1";
            return p;
        }

        /// <summary>文書に書き込む（未クリアの問題は行を作らない。ほかのキーには触れない）。</summary>
        public void Write(SettingsDoc doc)
        {
            doc.Set(KeyVersion, FormatVersion.ToString(CultureInfo.InvariantCulture));
            foreach (var sc in Puzzles.All)
            {
                var s = StatusOf(sc.Id);
                doc.Set(Prefix + sc.Id, s == PuzzleStatus.Clear ? ValueClear : s == PuzzleStatus.ClearNoHint ? ValueNoHint : null);
            }
            doc.Set(KeyUnlockAll, UnlockAll ? "1" : null);
        }
    }

    // ==================================================================== 1 回分の出題

    public enum PuzzleOutcome { Playing, Cleared, Missed }

    /// <summary>1 問を 1 回解く間の状態。行動を Apply で受け取り、目標の判定と、想定解の次の手を決める。</summary>
    public sealed class PuzzleSession
    {
        public const int Human = 0, Cpu = 1, HintLevels = 3;
        public readonly PuzzleScenario Scenario;
        public readonly GameEngine Engine;
        public PuzzleOutcome Outcome { get; private set; }
        /// <summary>これまでに開いたヒントの段階（0〜3）。1 以上なら「ヒントなし」にはならない。</summary>
        public int HintLevel { get; private set; }

        readonly List<int> allies = new List<int>();
        readonly List<GameAction> applied = new List<GameAction>();
        readonly List<PuzzleMove> remaining;
        PuzzleMove next;
        int nextAt = -1;

        /// <summary>hintLevel は、同じ問題を「最初から」やり直すときに引き継ぐヒントの段階。</summary>
        public PuzzleSession(PuzzleScenario scenario, int hintLevel = 0)
        {
            Scenario = scenario ?? throw new ArgumentNullException(nameof(scenario));
            Engine = GameEngine.FromState(Puzzles.Build(scenario));
            Engine.PlayerNames = new[] { "あなた", "相手" };
            HintLevel = Math.Max(0, Math.Min(HintLevels, hintLevel));
            foreach (var u in Engine.State.Players[Human].Battle) allies.Add(u.Id);
            remaining = new List<PuzzleMove>(scenario.Solution);
        }

        public ActionResult Apply(GameAction a)
        {
            bool mine = Outcome == PuzzleOutcome.Playing && a.Player == Human && a.Type != ActionType.Concede;
            // 照合は適用前の盤面で行う（適用後はカードの居場所が変わる）
            int match = mine ? remaining.FindIndex(m => MatchesSafely(m, a)) : -1;
            var res = Engine.Apply(a);
            if (!res.Ok || !mine) return res;
            applied.Add(a);
            if (match >= 0) remaining.RemoveAt(match);
            Outcome = Judge(Scenario, Engine.State, allies);
            return res;
        }

        bool MatchesSafely(PuzzleMove m, GameAction a)
        {
            bool needsCard = a.Type == ActionType.Charge || a.Type == ActionType.Play || a.Type == ActionType.Attack;
            if (needsCard && Engine.State.Find(a.CardId) == null) return false;
            if (a.Type == ActionType.Attack && a.Target.Kind != TargetKind.Player && Engine.State.Find(a.Target.UnitId) == null) return false;
            return m.Matches(a, Engine.State);
        }

        /// <summary>目標の判定。「とどめ」は相手のライフが 0 になった瞬間、「制圧」はターン終了の処理が終わったあと。</summary>
        public static PuzzleOutcome Judge(PuzzleScenario sc, GameState s, IList<int> allies)
        {
            bool over = s.IsOver || s.TurnNumber != Puzzles.StartTurn;
            if (!over) return PuzzleOutcome.Playing;
            if (sc.Goal == PuzzleGoal.LifeZero) return s.IsOver && s.Winner == Human && s.Players[Cpu].Life <= 0 ? PuzzleOutcome.Cleared : PuzzleOutcome.Missed;
            if (s.IsOver || s.Players[Cpu].Battle.Count > 0) return PuzzleOutcome.Missed;
            foreach (var id in allies) if (!s.Players[Human].Battle.Exists(u => u.Id == id)) return PuzzleOutcome.Missed;
            return PuzzleOutcome.Cleared;
        }

        /// <summary>次の段階のヒントを開く（3 段階目まで）。</summary>
        public void OpenHint() { if (HintLevel < HintLevels) HintLevel++; }

        /// <summary>
        /// 想定解の次の 1 手。順番を入れ替えていても、残りの手で目標に届くなら案内する。届かなければ null（最初からやり直すように出す）。
        /// </summary>
        public PuzzleMove NextMove()
        {
            if (Outcome != PuzzleOutcome.Playing) return null;
            if (nextAt == applied.Count) return next;
            nextAt = applied.Count;
            next = null;
            // 選択待ちの途中は盤面を複製できないので、最初から同じ行動を適用し直して試す
            var trial = GameEngine.FromState(Puzzles.Build(Scenario));
            foreach (var a in applied) if (!trial.Apply(a).Ok) return null;
            foreach (var m in remaining)
            {
                var a = m.ToAction(trial.State, Human);
                if (!a.HasValue || !trial.Apply(a.Value).Ok) return null;
                var o = Judge(Scenario, trial.State, allies);
                if (o == PuzzleOutcome.Missed) return null;
                if (o == PuzzleOutcome.Cleared) return next = remaining[0];
            }
            return null;
        }

        /// <summary>光の案内に使う、次の 1 手の行動。</summary>
        public GameAction? NextStep()
        {
            var m = NextMove();
            return m != null ? m.ToAction(Engine.State, Human) : null;
        }

        /// <summary>ヒントの文（level は 1〜3）。</summary>
        public string HintText(int level)
        {
            if (level == 1) return Scenario.Hint1;
            if (level == 2) return Scenario.Hint2;
            var m = NextMove();
            return m != null ? "次の手：" + m.Text : "今の盤面からは、想定した手順に戻れません。「最初から」を押すと、1手目から案内します。";
        }

        /// <summary>目標の帯に出す今の状況。</summary>
        public static string ProgressText(PuzzleGoal goal, int foeLife, int foeUnits)
        {
            return goal == PuzzleGoal.LifeZero ? "相手のライフ " + Math.Max(0, foeLife) + "　／　このターンのうちに" : "相手のユニット 残り" + foeUnits + "体　／　ターン終了のあとで判定";
        }

        /// <summary>結果の文（解けたら解説、届かなければ足りなかった所）。</summary>
        public string ResultText
        {
            get
            {
                if (Outcome == PuzzleOutcome.Cleared) return Scenario.Note;
                if (Outcome != PuzzleOutcome.Missed) return "";
                var foe = Engine.State.Players[Cpu];
                if (Scenario.Goal == PuzzleGoal.LifeZero) return "相手のライフが" + Math.Max(0, foe.Life) + "残りました。";
                var sb = new StringBuilder();
                if (foe.Battle.Count > 0) sb.Append("相手のユニットが").Append(foe.Battle.Count).Append("体残りました。");
                foreach (var id in allies)
                    if (!Engine.State.Players[Human].Battle.Exists(u => u.Id == id)) sb.Append("味方の").Append(Engine.State.Find(id).Def.Name).Append("が場に残りませんでした。");
                return sb.ToString();
            }
        }
    }
}
