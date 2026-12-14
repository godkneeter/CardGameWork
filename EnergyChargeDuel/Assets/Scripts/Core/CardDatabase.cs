using System;
using System.Collections.Generic;

namespace EnergyCharge.Core
{
    /// <summary>全カード定義（仕様 §11 / レビュー A のカードリスト）。</summary>
    public static class CardDatabase
    {
        static readonly Dictionary<string, CardDefinition> byId = new Dictionary<string, CardDefinition>();
        static readonly List<CardDefinition> all = new List<CardDefinition>();

        public static IReadOnlyList<CardDefinition> All { get { return all; } }

        /// <summary>隠匿情報の伏せ用（相手手札の定義を置き換える）。カード一覧には含めない。</summary>
        public static readonly CardDefinition UnknownDef = new CardDefinition
        {
            Id = "__unknown__", Name = "？？？", Cost = 0, Color = CardColor.Neutral, Type = CardType.Spell, ArtKey = "card_back",
        };

        public static CardDefinition Get(string id)
        {
            CardDefinition d;
            if (!byId.TryGetValue(id, out d)) throw new ArgumentException("Unknown card id: " + id);
            return d;
        }

        public static bool Exists(string id) { return byId.ContainsKey(id); }

        static CardDefinition Unit(string id, string name, int cost, CardColor c, int atk, int hp, Keyword kw = Keyword.None, params EffectSpec[] effects)
        {
            var d = new CardDefinition { Id = id, Name = name, Cost = cost, Color = c, Type = CardType.Unit, Atk = atk, Hp = hp, Keywords = kw, ArtKey = id };
            d.Effects.AddRange(effects);
            Add(d);
            return d;
        }

        static CardDefinition Spell(string id, string name, int cost, CardColor c, params EffectSpec[] effects)
        {
            var d = new CardDefinition { Id = id, Name = name, Cost = cost, Color = c, Type = CardType.Spell, ArtKey = id };
            d.Effects.AddRange(effects);
            Add(d);
            return d;
        }

        static void Add(CardDefinition d)
        {
            if (byId.ContainsKey(d.Id)) throw new InvalidOperationException("Duplicate card id " + d.Id);
            byId[d.Id] = d; all.Add(d);
        }

        static EffectSpec P(EffectKind k, int amount, TargetRule t, int amount2 = 0, string token = null) { return new EffectSpec(Trigger.OnPlay, k, amount, t, amount2, token); }
        static EffectSpec E(EffectKind k, int amount, TargetRule t, int amount2 = 0, string token = null) { return new EffectSpec(Trigger.OnEnter, k, amount, t, amount2, token); }
        static EffectSpec D(EffectKind k, int amount, TargetRule t) { return new EffectSpec(Trigger.OnDestroy, k, amount, t); }

        public const string SoldierToken = "soldier";
        /// <summary>v0.8 データの上限（PROPOSAL_v0.8 §9.2）。</summary>
        public const int MaxSturdyCards = 5, MaxDrainCards = 4, MaxDiscardCards = 3;
        /// <summary>
        /// v0.8 のデザイン規則: これらの効果は DarkOnlyColor（闇）のカードにだけ置く（PROPOSAL_v0.8 §9.2）。
        /// エンジンの不変条件ではない。上限（MaxDrainCards・MaxDiscardCards は「闇に n 種まで」）の数え方がこの規則を前提にしている。
        /// v0.9 で無属性の吸命などを入れるときは、この一覧から外し、上限の数え方も見直す。
        /// </summary>
        public static readonly IReadOnlyList<EffectKind> DarkOnlyEffects = Array.AsReadOnly(new[] { EffectKind.Drain, EffectKind.Discard });
        public const CardColor DarkOnlyColor = CardColor.Dark;

        /// <summary>DarkOnlyEffects に入っている効果か。</summary>
        public static bool IsDarkOnlyEffect(EffectKind k)
        {
            foreach (var x in DarkOnlyEffects) if (x == k) return true;
            return false;
        }

        static CardDatabase()
        {
            const CardColor F = CardColor.Fire, W = CardColor.Water, G = CardColor.Nature, L = CardColor.Light, N = CardColor.Neutral;

            // 炎 — 速攻・ダメージ
            Unit("fire_imp", "火花の小鬼", 1, F, 2, 1, Keyword.Haste);
            Unit("powder_boy", "火薬小僧", 2, F, 2, 1, Keyword.None, D(EffectKind.Damage, 2, TargetRule.EnemyPlayer));
            Spell("flame_bolt", "フレイムボルト", 2, F, P(EffectKind.Damage, 3, TargetRule.EnemyUnitOrPlayer));
            Unit("flamethrower", "火炎放射兵", 3, F, 3, 3, Keyword.None, E(EffectKind.Damage, 1, TargetRule.EnemyUnit));
            Unit("berserker", "爆炎の狂戦士", 3, F, 3, 2, Keyword.Haste);
            Spell("inferno", "炎上", 4, F, P(EffectKind.Damage, 2, TargetRule.AllEnemyUnits));
            Unit("mercenary", "炎の傭兵隊長", 4, F, 4, 3, Keyword.Pierce);
            Unit("lava_giant", "溶岩の巨人", 6, F, 6, 5, Keyword.Pierce);
            Unit("volcanos", "紅蓮竜ヴォルカノス", 8, F, 7, 6, Keyword.Haste, E(EffectKind.Damage, 2, TargetRule.AllEnemyUnits));

            // 水 — ドロー・バウンス・守り
            Unit("wave_sprite", "小波の精", 1, W, 1, 3);
            Unit("tide_scholar", "潮読みの学者", 2, W, 1, 3, Keyword.None, E(EffectKind.Draw, 1, TargetRule.Self));
            Spell("whirlpool", "渦潮", 2, W, P(EffectKind.Bounce, 0, TargetRule.AnyUnit));
            Spell("knowledge_spring", "知識の泉", 3, W, P(EffectKind.Draw, 2, TargetRule.Self));
            Unit("ice_guard", "氷壁の守り手", 3, W, 2, 5, Keyword.Guard);
            Unit("torrent_swordsman", "激流の剣士", 4, W, 3, 3, Keyword.None, E(EffectKind.Bounce, 0, TargetRule.AnyOtherUnit));
            Spell("maelstrom", "大渦", 5, W, P(EffectKind.Damage, 3, TargetRule.AllUnits));
            Unit("sea_dragon", "叡智の海竜", 6, W, 5, 5, Keyword.None, E(EffectKind.Draw, 2, TargetRule.Self));
            Unit("abyss_beast", "深淵の大海獣", 7, W, 5, 8, Keyword.Guard);

            // 森 — 加速・強化・大型
            Unit("squirrel", "森の子リス", 1, G, 2, 1);
            Unit("sprout_sprite", "芽吹きの精", 2, G, 1, 2, Keyword.None, E(EffectKind.Boost, 1, TargetRule.Self));
            Spell("harvest_prayer", "豊穣の祈り", 2, G, P(EffectKind.Boost, 1, TargetRule.Self), P(EffectKind.Draw, 1, TargetRule.Self));
            Unit("horned_boar", "角イノシシ", 3, G, 3, 3, Keyword.Pierce);
            Spell("giant_growth", "巨大化", 2, G, P(EffectKind.Buff, 3, TargetRule.FriendlyUnit, 3));
            Spell("forest_breath", "森の息吹", 3, G, P(EffectKind.Buff, 1, TargetRule.AllFriendlyUnits, 1));
            Unit("treant_guard", "大樹の番人", 4, G, 3, 6, Keyword.Guard);
            Unit("forest_bear", "森林の大熊", 5, G, 5, 5, Keyword.None, E(EffectKind.Boost, 1, TargetRule.Self));
            Unit("elder_oak", "古代樹エルダーオーク", 8, G, 8, 8, Keyword.Pierce);

            // 光 — 守護・回復・吸収・トークン
            Spell("blessing", "祝福", 1, L, P(EffectKind.Buff, 1, TargetRule.FriendlyUnit, 1), P(EffectKind.Draw, 1, TargetRule.Self));
            Spell("healing_prayer", "癒しの祈り", 2, L, P(EffectKind.Heal, 4, TargetRule.Self), P(EffectKind.Draw, 1, TargetRule.Self));
            Unit("squire", "聖騎士見習い", 2, L, 2, 2, Keyword.Guard);
            Unit("light_caller", "光の呼び手", 3, L, 2, 3, Keyword.None, E(EffectKind.Summon, 1, TargetRule.Self, 0, SoldierToken));
            Spell("judgment_light", "裁きの光", 4, L, P(EffectKind.DestroyAtkLE, 4, TargetRule.AnyUnit));
            Spell("rally_call", "援軍の号令", 3, L, P(EffectKind.Summon, 3, TargetRule.Self, 0, SoldierToken));
            Unit("white_knight", "白翼の騎士", 4, L, 3, 4, Keyword.Lifesteal);
            Unit("guardian_angel", "守護天使", 5, L, 4, 5, Keyword.Guard, D(EffectKind.Heal, 4, TargetRule.Self));
            Unit("seraphina", "天使長セラフィナ", 7, L, 6, 7, Keyword.Lifesteal | Keyword.Guard);

            // 無属性
            Unit("watchdog", "見張りの番犬", 2, N, 2, 2, Keyword.Guard);
            Unit("old_golem", "古びたゴーレム", 3, N, 3, 3);
            Unit("merchant", "旅の行商人", 3, N, 2, 3, Keyword.None, E(EffectKind.Draw, 1, TargetRule.Self));
            Unit("steel_colossus", "鋼鉄の巨兵", 5, N, 5, 5);

            // v0.3 追加: エナジー・ドロー系
            Unit("ember_scout", "燃え尽きの斥候", 2, F, 2, 1, Keyword.Haste, D(EffectKind.Draw, 1, TargetRule.Self));
            Spell("furnace", "灼熱の炉", 1, F, P(EffectKind.UntapEnergy, 2, TargetRule.Self));
            Spell("tidal_cycle", "潮の巡り", 2, W, P(EffectKind.Draw, 1, TargetRule.Self), P(EffectKind.ExtraCharge, 1, TargetRule.Self));
            Unit("deep_sage", "深海の賢者", 5, W, 3, 5, Keyword.None, E(EffectKind.Draw, 1, TargetRule.Self), E(EffectKind.ExtraCharge, 1, TargetRule.Self));
            Spell("earth_pulse", "大地の脈動", 3, G, P(EffectKind.Boost, 2, TargetRule.Self));
            Unit("root_keeper", "根の守り手", 3, G, 2, 4, Keyword.Guard, E(EffectKind.ExtraCharge, 1, TargetRule.Self));
            Unit("harvest_spirit", "実りの精霊", 4, G, 3, 3, Keyword.None, E(EffectKind.Boost, 1, TargetRule.Self), E(EffectKind.Draw, 1, TargetRule.Self));
            Spell("guiding_light", "導きの光", 1, L, P(EffectKind.Draw, 1, TargetRule.Self), P(EffectKind.Heal, 2, TargetRule.Self));
            Unit("pilgrim_priest", "巡礼の司祭", 3, L, 2, 3, Keyword.Guard, D(EffectKind.Draw, 1, TargetRule.Self));
            Spell("mana_crystal", "魔力の結晶", 1, N, P(EffectKind.ExtraCharge, 1, TargetRule.Self));
            Unit("archive_keeper", "古の書庫番", 4, N, 2, 5, Keyword.None, E(EffectKind.Draw, 1, TargetRule.Self));
            Unit("energy_golem", "魔導ゴーレム", 6, N, 5, 5, Keyword.None, E(EffectKind.UntapEnergy, 2, TargetRule.Self));

            // トークン
            var t = Unit(SoldierToken, "兵士", 0, N, 1, 1);
            t.IsToken = true;

            // v0.8 追加 54 枚（docs/v08_cards.tsv から。ID は既存と重ならない）
            const CardColor R = CardColor.Earth, K = CardColor.Dark;
            // v0.8 Fire
            Spell("fire_lance", "炎槍", 4, F, P(EffectKind.Damage, 4, TargetRule.EnemyUnit));
            Unit("flame_dancer", "炎舞の踊り子", 3, F, 2, 2, Keyword.Haste, E(EffectKind.Damage, 1, TargetRule.EnemyUnitOrPlayer));
            Unit("forge_smith", "炉の鍛冶師", 3, F, 2, 2, Keyword.None, E(EffectKind.UntapEnergy, 1, TargetRule.Self));
            Unit("blaze_knight", "業火の騎士", 5, F, 5, 3, Keyword.Haste);
            Unit("fire_roc", "炎爪の怪鳥", 5, F, 4, 4, Keyword.None, D(EffectKind.Damage, 2, TargetRule.AllEnemyUnits));
            // v0.8 Water
            Spell("frost_wave", "凍てつく波", 3, W, P(EffectKind.Damage, 2, TargetRule.EnemyUnit), P(EffectKind.Draw, 1, TargetRule.Self));
            Unit("mermaid_singer", "人魚の歌い手", 3, W, 2, 2, Keyword.None, E(EffectKind.Bounce, 0, TargetRule.EnemyUnit));
            Unit("coral_keeper", "珊瑚礁の守り手", 4, W, 2, 4, Keyword.Guard, E(EffectKind.Draw, 1, TargetRule.Self));
            Spell("wisdom_tide", "知恵の大潮", 4, W, P(EffectKind.Draw, 3, TargetRule.Self));
            Unit("leviathan", "海王リヴァイア", 8, W, 7, 7, Keyword.None, E(EffectKind.Bounce, 0, TargetRule.EnemyUnit));
            // v0.8 Nature
            Unit("seed_gnome", "種まきの小人", 2, G, 1, 2, Keyword.None, D(EffectKind.Boost, 1, TargetRule.Self));
            Unit("jungle_serpent", "密林の大蛇", 5, G, 5, 4, Keyword.Pierce);
            Spell("bountiful_land", "豊穣の大地", 5, G, P(EffectKind.Boost, 1, TargetRule.Self), P(EffectKind.Draw, 2, TargetRule.Self));
            Unit("stag_king", "森の鹿王", 6, G, 5, 6, Keyword.None, E(EffectKind.Buff, 1, TargetRule.AllFriendlyUnits, 1));
            // v0.8 Earth
            Unit("clay_gnome", "土くれの小人", 1, R, 1, 2, Keyword.Sturdy);
            Spell("stone_skin", "岩の鎧", 1, R, P(EffectKind.Buff, 0, TargetRule.FriendlyUnit, 3), P(EffectKind.Draw, 1, TargetRule.Self));
            Unit("vein_digger", "地脈の掘り手", 2, R, 2, 2, Keyword.None, E(EffectKind.ExtraCharge, 1, TargetRule.Self));
            Unit("shell_tortoise", "岩殻の大亀", 2, R, 1, 4, Keyword.Guard);
            Spell("rockfall", "落石", 2, R, P(EffectKind.Damage, 3, TargetRule.EnemyUnit));
            Unit("stone_tower_guard", "石塔の衛兵", 3, R, 3, 3, Keyword.Sturdy);
            Unit("cave_miner", "洞窟の採掘者", 3, R, 2, 4, Keyword.None, E(EffectKind.Boost, 1, TargetRule.Self));
            Unit("moving_wall", "動く石壁", 3, R, 1, 6, Keyword.Guard);
            Spell("bedrock_blessing", "岩盤の加護", 3, R, P(EffectKind.Buff, 0, TargetRule.AllFriendlyUnits, 2), P(EffectKind.Draw, 1, TargetRule.Self));
            Spell("earthquake", "大地震", 4, R, P(EffectKind.Damage, 2, TargetRule.AllUnits));
            Unit("stoneaxe_brute", "石斧の闘士", 4, R, 4, 4, Keyword.Sturdy);
            Unit("rock_ram", "岩角の大羊", 4, R, 3, 4, Keyword.Pierce);
            Unit("granite_armadillo", "岩甲獣", 5, R, 3, 6, Keyword.Guard | Keyword.Sturdy);
            Unit("rock_crusher", "岩砕きの巨漢", 5, R, 4, 5, Keyword.None, E(EffectKind.Damage, 2, TargetRule.EnemyUnit));
            Unit("mountain_giant", "山の巨人", 6, R, 5, 7, Keyword.Guard);
            Unit("gaia_mammoth", "古代獣ガイアロス", 7, R, 6, 7, Keyword.Sturdy | Keyword.Pierce, E(EffectKind.ExtraCharge, 1, TargetRule.Self));
            // v0.8 Dark
            Unit("shadow_familiar", "影の使い魔", 1, K, 1, 2, Keyword.None, D(EffectKind.Drain, 1, TargetRule.EnemyPlayer));
            Unit("grave_robber", "墓荒らし", 1, K, 1, 2, Keyword.None, D(EffectKind.Draw, 1, TargetRule.Self));
            Spell("curse", "呪詛", 2, K, P(EffectKind.Drain, 2, TargetRule.EnemyPlayer));
            Spell("ambush", "闇討ち", 2, K, P(EffectKind.DestroyAtkLE, 2, TargetRule.EnemyUnit));
            Unit("shadow_assassin", "影の刺客", 2, K, 3, 2, Keyword.None);
            Spell("night_whisper", "夜の囁き", 3, K, P(EffectKind.Discard, 1, TargetRule.EnemyPlayer), P(EffectKind.Draw, 1, TargetRule.Self));
            Unit("black_market_thief", "闇市の盗賊", 3, K, 2, 3, Keyword.None, E(EffectKind.Discard, 1, TargetRule.EnemyPlayer));
            Unit("ghoul", "屍鬼", 3, K, 3, 4, Keyword.None);
            Spell("miasma", "瘴気", 2, K, P(EffectKind.Damage, 1, TargetRule.AllEnemyUnits), P(EffectKind.Draw, 1, TargetRule.Self));
            Unit("soul_reaper", "魂狩り", 4, K, 3, 3, Keyword.None, E(EffectKind.DestroyAtkLE, 3, TargetRule.EnemyUnit));
            Spell("dark_pact", "闇の契約", 4, K, P(EffectKind.Draw, 2, TargetRule.Self), P(EffectKind.Damage, 1, TargetRule.EnemyUnitOrPlayer));
            Unit("vampire_noble", "吸血の貴族", 5, K, 4, 5, Keyword.None, E(EffectKind.Drain, 2, TargetRule.EnemyPlayer));
            Unit("nether_knight", "冥府の騎士", 5, K, 5, 4, Keyword.None, D(EffectKind.Draw, 1, TargetRule.Self));
            Spell("death_sentence", "死の宣告", 6, K, P(EffectKind.DestroyAtkLE, 6, TargetRule.EnemyUnit));
            Unit("mind_eater", "心喰らい", 7, K, 5, 5, Keyword.None, E(EffectKind.Discard, 2, TargetRule.EnemyPlayer));
            Unit("necros", "冥王ネクロス", 8, K, 6, 7, Keyword.None, E(EffectKind.Drain, 3, TargetRule.EnemyPlayer));
            // v0.8 Light
            Unit("temple_porter", "聖堂の門番", 1, L, 1, 2, Keyword.Guard);
            Unit("dawn_cleric", "暁の僧侶", 3, L, 2, 4, Keyword.Lifesteal);
            Unit("light_archbishop", "光の大司教", 4, L, 3, 4, Keyword.None, E(EffectKind.Heal, 3, TargetRule.Self), E(EffectKind.Draw, 1, TargetRule.Self));
            Unit("paladin_commander", "聖騎士団長", 5, L, 4, 5, Keyword.Guard, E(EffectKind.Summon, 1, TargetRule.Self, 0, SoldierToken));
            Unit("pegasus_knight", "天馬の騎士", 6, L, 5, 6, Keyword.Lifesteal);
            // v0.8 Neutral
            Unit("wandering_bard", "旅の吟遊詩人", 2, N, 1, 2, Keyword.None, D(EffectKind.Draw, 1, TargetRule.Self));
            Unit("iron_gate", "鉄の城門", 4, N, 1, 6, Keyword.Guard);
            Unit("masked_colossus", "仮面の巨像", 7, N, 6, 7, Keyword.None);
        }

        /// <summary>データ検証。問題点の一覧を返す（空なら OK）。</summary>
        public static List<string> Validate() { return Validate(all); }

        /// <summary>任意のカードの一覧を検証する（テスト用。トークンの参照は CardDatabase と cards の両方から探す）。</summary>
        public static List<string> Validate(IList<CardDefinition> cards)
        {
            var errors = new List<string>();
            var ids = new HashSet<string>();
            foreach (var d in cards) ids.Add(d.Id);
            foreach (var d in cards)
            {
                if (d.Cost < 0 || d.Cost > 10) errors.Add(d.Id + ": cost out of range");
                if (d.Type == CardType.Unit && d.Hp < 1) errors.Add(d.Id + ": hp < 1");
                if (d.Atk < 0) errors.Add(d.Id + ": atk < 0");
                if (d.Has(Keyword.Lifesteal) && d.Has(Keyword.Pierce)) errors.Add(d.Id + ": lifesteal+pierce not allowed in v1");
                int targeted = 0;
                foreach (var e in d.Effects)
                {
                    if (e.IsTargeted && e.Trigger != Trigger.OnDestroy) targeted++;
                    if (e.Trigger == Trigger.OnDestroy && e.IsTargeted) errors.Add(d.Id + ": OnDestroy must not target");
                    if (d.Type == CardType.Spell && e.Trigger != Trigger.OnPlay) errors.Add(d.Id + ": spell effect must be OnPlay");
                    if (d.Type == CardType.Unit && e.Trigger == Trigger.OnPlay) errors.Add(d.Id + ": unit effect must not be OnPlay");
                    if (e.Kind == EffectKind.Summon && (e.TokenId == null || !(byId.ContainsKey(e.TokenId) || ids.Contains(e.TokenId)))) errors.Add(d.Id + ": bad token");
                    if (e.Kind == EffectKind.Summon && d.IsToken) errors.Add(d.Id + ": token must not summon");
                    if (e.Kind == EffectKind.ExtraCharge && e.Trigger == Trigger.OnDestroy) errors.Add(d.Id + ": ExtraCharge must not be OnDestroy");
                    // v0.8 吸命・手札破壊（PROPOSAL_v0.8 §9.2）
                    if ((e.Kind == EffectKind.Drain || e.Kind == EffectKind.Discard) && e.Target != TargetRule.EnemyPlayer) errors.Add(d.Id + ": " + e.Kind + " target must be EnemyPlayer");
                    if ((e.Kind == EffectKind.Drain || e.Kind == EffectKind.Discard) && e.Amount < 1) errors.Add(d.Id + ": " + e.Kind + " amount < 1");
                    if (e.Kind == EffectKind.Discard)
                    {
                        if (e.Trigger == Trigger.OnDestroy) errors.Add(d.Id + ": Discard must not be OnDestroy");
                        if (e.Amount > 2) errors.Add(d.Id + ": Discard amount > 2");
                        if (d.Cost < 3) errors.Add(d.Id + ": Discard needs cost >= 3");
                        if (e.Amount >= 2 && d.Cost < 7) errors.Add(d.Id + ": Discard 2 needs cost >= 7");
                    }
                }
                if (targeted > 1) errors.Add(d.Id + ": more than one targeted effect");
                if (d.Type == CardType.Spell && d.Effects.Count == 0) errors.Add(d.Id + ": spell without effect");
                if (d.Type == CardType.Spell && d.Keywords != Keyword.None) errors.Add(d.Id + ": spell with keyword");
                if ((int)d.Color < 0 || (int)d.Color >= Rules.ColorCount) errors.Add(d.Id + ": bad color");
            }
            // v0.8 全体の上限（PROPOSAL_v0.8 §9.2）
            int sturdy = 0, guardSturdy = 0, drain = 0, discard = 0, discard2 = 0;
            foreach (var d in cards)
            {
                if (d.Has(Keyword.Sturdy)) sturdy++;
                if (d.Has(Keyword.Sturdy) && d.Has(Keyword.Guard))
                {
                    guardSturdy++;
                    if (d.Cost < 5) errors.Add(d.Id + ": guard+sturdy needs cost >= 5");
                }
                bool hasDrain = false, hasDiscard = false, hasDiscard2 = false;
                foreach (var e in d.Effects)
                {
                    if (e.Kind == EffectKind.Drain) hasDrain = true;
                    if (e.Kind == EffectKind.Discard) { hasDiscard = true; if (e.Amount >= 2) hasDiscard2 = true; }
                    if (IsDarkOnlyEffect(e.Kind) && d.Color != DarkOnlyColor) errors.Add(d.Id + ": " + e.Kind + " only in " + DarkOnlyColor + " (DarkOnlyEffects)");
                }
                if (hasDrain) drain++;
                if (hasDiscard) discard++;
                if (hasDiscard2) discard2++;
            }
            if (sturdy > MaxSturdyCards) errors.Add("sturdy cards " + sturdy + " > " + MaxSturdyCards);
            if (guardSturdy > 1) errors.Add("guard+sturdy cards " + guardSturdy + " > 1");
            if (drain > MaxDrainCards) errors.Add("drain cards " + drain + " > " + MaxDrainCards);
            if (discard > MaxDiscardCards) errors.Add("discard cards " + discard + " > " + MaxDiscardCards);
            if (discard2 > 1) errors.Add("discard-2 cards " + discard2 + " > 1");
            return errors;
        }
    }
}
