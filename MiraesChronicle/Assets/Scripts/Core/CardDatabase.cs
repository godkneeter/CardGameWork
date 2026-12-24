using System;
using System.Collections.Generic;

namespace MiraesChronicle.Core
{
    /// <summary>全カード定義（仕様 §11 / レビュー A のカードリスト）。MC-20261214-01 で変換表21・勢力種族仮割り当て表22を反映。</summary>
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

        // MC-20261214-01: 勢力・種族・副属性を渡せる拡張（既存の Unit()/Spell() 形式は維持する）。
        static Faction[] Fac(params Faction[] f) { return f; }
        static readonly Faction[] NoFac = new Faction[0];
        static CardColor[] Extra(params CardColor[] c) { return c; }

        static CardDefinition Unit(string id, string name, int cost, CardColor c, int atk, int hp, Keyword kw, Race race, Faction[] factions, params EffectSpec[] effects)
        {
            var d = Unit(id, name, cost, c, atk, hp, kw, effects);
            d.Race = race;
            if (factions != null) d.Factions.AddRange(factions);
            return d;
        }

        static CardDefinition Unit(string id, string name, int cost, CardColor c, int atk, int hp, Keyword kw, Race race, Faction[] factions, CardColor[] extraColors, params EffectSpec[] effects)
        {
            var d = Unit(id, name, cost, c, atk, hp, kw, race, factions, effects);
            if (extraColors != null) d.ExtraColors.AddRange(extraColors);
            return d;
        }

        static CardDefinition Spell(string id, string name, int cost, CardColor c, Race race, Faction[] factions, params EffectSpec[] effects)
        {
            var d = Spell(id, name, cost, c, effects);
            d.Race = race;
            if (factions != null) d.Factions.AddRange(factions);
            return d;
        }

        static CardDefinition Spell(string id, string name, int cost, CardColor c, Race race, Faction[] factions, CardColor[] extraColors, params EffectSpec[] effects)
        {
            var d = Spell(id, name, cost, c, race, factions, effects);
            if (extraColors != null) d.ExtraColors.AddRange(extraColors);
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

        // MC-20261214-01: 新 EffectSpec フィールドの修飾ヘルパ（P/E/D の結果に重ねて使う）。
        static EffectSpec Dur(EffectSpec e, DurationKind d) { e.Duration = d; return e; }
        static EffectSpec Cond(EffectSpec e, EffectCondition c, int amount = 0) { e.Condition = c; e.ConditionAmount = amount; return e; }
        static EffectSpec Consume(EffectSpec e, int n, bool optional) { e.ResonanceConsume = n; e.ConsumeOptional = optional; return e; }
        static EffectSpec Grant(EffectSpec e, Keyword k) { e.GrantedKeyword = k; return e; }
        static EffectSpec Second(EffectSpec e, TargetRule t2, EffectKind k2, int amount2nd, int amount2nd2 = 0) { e.Target2 = t2; e.Kind2 = k2; e.Amount2nd = amount2nd; e.Amount2nd2 = amount2nd2; return e; }
        static EffectSpec Mode(EffectSpec e, DiscardMode m) { e.DiscardMode = m; return e; }

        public const string SoldierToken = "soldier";
        /// <summary>v0.8 データの上限（PROPOSAL_v0.8 §9.2）。MC-20261214-01: Sturdy は表示名「軽減1（恒常）」として上限を維持する。</summary>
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

            // 火 — 疾風・ダメージ（旧: 炎。表示名のみ変更し Color 値は Fire のまま）
            Unit("fire_imp", "火花の小鬼", 1, F, 1, 1, Keyword.Haste, Race.Fairy, Fac(Faction.Blaze));
            Unit("powder_boy", "火薬小僧", 2, F, 2, 1, Keyword.None, Race.Human, Fac(Faction.Blaze), D(EffectKind.Damage, 2, TargetRule.EnemyPlayer));
            Spell("flame_bolt", "フレイムボルト", 2, F, Race.None, Fac(Faction.Blaze), P(EffectKind.Damage, 3, TargetRule.EnemyUnitOrPlayer));
            Unit("flamethrower", "火炎放射兵", 3, F, 3, 3, Keyword.None, Race.Human, Fac(Faction.Blaze), E(EffectKind.Damage, 1, TargetRule.EnemyUnit));
            Unit("berserker", "爆炎の狂戦士", 3, F, 3, 2, Keyword.Haste, Race.Human, Fac(Faction.Blaze));
            Spell("inferno", "炎上", 4, F, Race.None, NoFac, P(EffectKind.Damage, 2, TargetRule.AllEnemyUnits));
            Unit("mercenary", "炎の傭兵隊長", 4, F, 4, 3, Keyword.Pierce, Race.Human, Fac(Faction.Blaze, Faction.Nomad));
            Unit("lava_giant", "溶岩の巨人", 6, F, 7, 6, Keyword.Pierce, Race.Giant, Fac(Faction.Blaze));
            Unit("volcanos", "紅蓮竜ヴォルカノス", 8, F, 7, 6, Keyword.Haste, Race.Dragon, Fac(Faction.Blaze, Faction.Gaia), E(EffectKind.Damage, 2, TargetRule.AllEnemyUnits));

            // 水 — ドロー・バウンス・守り
            Unit("wave_sprite", "小波の精", 1, W, 1, 2, Keyword.None, Race.Spirit, Fac(Faction.Abyss));
            Unit("tide_scholar", "潮読みの学者", 2, W, 1, 3, Keyword.None, Race.Human, Fac(Faction.Abyss), E(EffectKind.Draw, 1, TargetRule.Self));
            Spell("whirlpool", "渦潮", 2, W, Race.None, Fac(Faction.Abyss), P(EffectKind.Bounce, 0, TargetRule.AnyUnit));
            Spell("knowledge_spring", "知識の泉", 3, W, Race.None, Fac(Faction.Abyss), P(EffectKind.Draw, 2, TargetRule.Self));
            Unit("ice_guard", "氷壁の守り手", 3, W, 2, 5, Keyword.Guard, Race.Human, Fac(Faction.Abyss));
            Unit("torrent_swordsman", "激流の剣士", 4, W, 3, 3, Keyword.None, Race.Human, Fac(Faction.Abyss), E(EffectKind.Bounce, 0, TargetRule.AnyOtherUnit));
            Spell("maelstrom", "大渦", 5, W, Race.None, NoFac, P(EffectKind.Damage, 3, TargetRule.AllUnits));
            Unit("sea_dragon", "叡智の海竜", 6, W, 5, 5, Keyword.None, Race.Dragon, Fac(Faction.Abyss), E(EffectKind.Draw, 2, TargetRule.Self));
            Unit("abyss_beast", "深淵の大海獣", 7, W, 6, 9, Keyword.Guard, Race.SeaBeast, Fac(Faction.Abyss, Faction.Gate));

            // 風 — 加速・強化・大型（旧: 森。表示名のみ変更し Color 値は Nature のまま）
            Unit("squirrel", "森の子リス", 1, G, 2, 1, Keyword.None, Race.Beast, Fac(Faction.Gaia));
            Unit("sprout_sprite", "芽吹きの精", 2, G, 1, 2, Keyword.None, Race.Spirit, Fac(Faction.Gaia), E(EffectKind.Boost, 1, TargetRule.Self));
            Spell("harvest_prayer", "豊穣の祈り", 2, G, Race.None, Fac(Faction.Gaia), P(EffectKind.Boost, 1, TargetRule.Self), P(EffectKind.Draw, 1, TargetRule.Self));
            Unit("horned_boar", "角イノシシ", 3, G, 3, 3, Keyword.Pierce, Race.Beast, Fac(Faction.Gaia));
            // 効果差替: そのターン中+3/+0し、そのユニットを追加行動させる（同一対象の2効果）。
            Spell("giant_growth", "巨大化", 2, G, Race.None, Fac(Faction.Gaia),
                Dur(P(EffectKind.Buff, 3, TargetRule.FriendlyUnit, 0), DurationKind.UntilTurnEnd),
                P(EffectKind.ExtraAction, 1, TargetRule.FriendlyUnit));
            // 効果差替: コスト2。そのターン中全体+1/+1。味方3体以上で1枚引く。
            Spell("forest_breath", "森の息吹", 2, G, Race.None, Fac(Faction.Gaia),
                Dur(P(EffectKind.Buff, 1, TargetRule.AllFriendlyUnits, 1), DurationKind.UntilTurnEnd),
                Cond(P(EffectKind.Draw, 1, TargetRule.Self), EffectCondition.FriendlyUnitsAtLeast, 3));
            Unit("treant_guard", "大樹の番人", 4, G, 3, 6, Keyword.Guard, Race.Plant, Fac(Faction.Gaia));
            Unit("forest_bear", "森林の大熊", 5, G, 5, 5, Keyword.None, Race.Beast, Fac(Faction.Gaia), E(EffectKind.Boost, 1, TargetRule.Self));
            Unit("elder_oak", "古代樹エルダーオーク", 8, G, 9, 9, Keyword.Pierce, Race.Plant, Fac(Faction.Gaia, Faction.Gate));

            // 光 — 攻撃誘引・回復・吸収・トークン
            // 効果差替: 永続+1/+1と保護（次の自ターン開始まで）。ドロー付帯を保護付与へ差替（同一対象の2効果）。
            Spell("blessing", "祝福", 1, L, Race.None, Fac(Faction.Paladin),
                P(EffectKind.Buff, 1, TargetRule.FriendlyUnit, 1),
                Dur(Grant(P(EffectKind.GrantKeyword, 0, TargetRule.FriendlyUnit), Keyword.Protection), DurationKind.UntilNextTurnStart));
            Spell("healing_prayer", "癒しの祈り", 2, L, Race.None, Fac(Faction.Paladin), P(EffectKind.Heal, 4, TargetRule.Self), P(EffectKind.Draw, 1, TargetRule.Self));
            Unit("squire", "聖騎士見習い", 2, L, 2, 2, Keyword.Guard, Race.Human, Fac(Faction.Paladin));
            Unit("light_caller", "光の呼び手", 3, L, 2, 3, Keyword.None, Race.Human, Fac(Faction.Paladin), E(EffectKind.Summon, 1, TargetRule.Self, 0, SoldierToken));
            // 効果差替: 攻撃力5以下を破壊し、味方1体に永続+1/+1（副次スロット Target2/Kind2）。
            Spell("judgment_light", "裁きの光", 4, L, Race.None, Fac(Faction.Paladin),
                Second(P(EffectKind.DestroyAtkLE, 5, TargetRule.AnyUnit), TargetRule.FriendlyUnit, EffectKind.Buff, 1, 1));
            Spell("rally_call", "援軍の号令", 3, L, Race.None, Fac(Faction.Paladin), P(EffectKind.Summon, 3, TargetRule.Self, 0, SoldierToken));
            Unit("white_knight", "白翼の騎士", 4, L, 3, 4, Keyword.Lifesteal, Race.Human, Fac(Faction.Paladin));
            Unit("guardian_angel", "守護天使", 5, L, 4, 5, Keyword.Guard, Race.Angel, Fac(Faction.Paladin), D(EffectKind.Heal, 4, TargetRule.Self));
            Unit("seraphina", "天使長セラフィナ", 7, L, 6, 7, Keyword.Lifesteal | Keyword.Guard, Race.Angel, Fac(Faction.Paladin, Faction.Gate));

            // 無属性
            Unit("watchdog", "見張りの番犬", 2, N, 2, 2, Keyword.Guard, Race.Beast, Fac(Faction.Nomad));
            Unit("old_golem", "古びたゴーレム", 3, N, 3, 4, Keyword.None, Race.Golem, Fac(Faction.Gate));
            // 効果差替: 1枚引く。残響1個を消費してもよい。そうした場合さらに1枚引く。
            Unit("merchant", "旅の行商人", 3, N, 2, 2, Keyword.None, Race.Human, Fac(Faction.Nomad, Faction.Gate),
                E(EffectKind.Draw, 1, TargetRule.Self),
                Consume(E(EffectKind.Draw, 1, TargetRule.Self), 1, true));
            Unit("steel_colossus", "鋼鉄の巨兵", 5, N, 6, 6, Keyword.None, Race.Golem, Fac(Faction.Blaze));

            // v0.3 追加: エナジー・ドロー系
            Unit("ember_scout", "燃え尽きの斥候", 2, F, 2, 1, Keyword.Haste, Race.Human, Fac(Faction.Blaze), D(EffectKind.Draw, 1, TargetRule.Self));
            Spell("furnace", "灼熱の炉", 1, F, Race.None, Fac(Faction.Blaze), P(EffectKind.UntapEnergy, 2, TargetRule.Self));
            Spell("tidal_cycle", "潮の巡り", 2, W, Race.None, Fac(Faction.Abyss), P(EffectKind.Draw, 1, TargetRule.Self), P(EffectKind.ExtraCharge, 1, TargetRule.Self));
            Unit("deep_sage", "深海の賢者", 5, W, 3, 5, Keyword.None, Race.Human, Fac(Faction.Abyss, Faction.Gate), E(EffectKind.Draw, 1, TargetRule.Self), E(EffectKind.ExtraCharge, 1, TargetRule.Self));
            // 効果差替: Boost2にドロー1を付帯。
            Spell("earth_pulse", "大地の脈動", 3, G, Race.None, NoFac, P(EffectKind.Boost, 2, TargetRule.Self), P(EffectKind.Draw, 1, TargetRule.Self));
            Unit("root_keeper", "根の守り手", 3, G, 2, 3, Keyword.Guard, Race.Plant, Fac(Faction.Gaia), E(EffectKind.ExtraCharge, 1, TargetRule.Self));
            Unit("harvest_spirit", "実りの精霊", 4, G, 3, 3, Keyword.None, Race.Spirit, Fac(Faction.Gaia), E(EffectKind.Boost, 1, TargetRule.Self), E(EffectKind.Draw, 1, TargetRule.Self));
            Spell("guiding_light", "導きの光", 1, L, Race.None, Fac(Faction.Paladin), P(EffectKind.Draw, 1, TargetRule.Self), P(EffectKind.Heal, 2, TargetRule.Self));
            Unit("pilgrim_priest", "巡礼の司祭", 3, L, 2, 3, Keyword.Guard, Race.Human, Fac(Faction.Paladin), D(EffectKind.Draw, 1, TargetRule.Self));
            // 効果差替: 残響1個を消費する（任意でない）。1枚引く。ExtraCharge は外した。
            Spell("mana_crystal", "魔力の結晶", 1, N, Race.None, Fac(Faction.Gate),
                Consume(P(EffectKind.Draw, 1, TargetRule.Self), 1, false));
            // 効果差替: 1枚引く。残響1個を消費してもよい。そうした場合さらに1枚引く。
            Unit("archive_keeper", "古の書庫番", 4, N, 2, 4, Keyword.None, Race.Human, Fac(Faction.Abyss, Faction.Gate),
                E(EffectKind.Draw, 1, TargetRule.Self),
                Consume(E(EffectKind.Draw, 1, TargetRule.Self), 1, true));
            // 効果差替: エネルギーを2枚アンタップする。残響1個を消費してもよい。そうした場合さらに1枚アンタップする。
            Unit("energy_golem", "魔導ゴーレム", 6, N, 6, 6, Keyword.None, Race.Golem, Fac(Faction.Gate, Faction.Nomad),
                E(EffectKind.UntapEnergy, 2, TargetRule.Self),
                Consume(E(EffectKind.UntapEnergy, 1, TargetRule.Self), 1, true));

            // トークン
            var t = Unit(SoldierToken, "兵士", 0, N, 1, 1, Keyword.None, Race.Human, Fac(Faction.Paladin));
            t.IsToken = true;

            // v0.8 追加 54 枚（docs/v08_cards.tsv から。ID は既存と重ならない）
            const CardColor R = CardColor.Earth, K = CardColor.Dark;
            // v0.8 Fire（火）
            Spell("fire_lance", "炎槍", 4, F, Race.None, Fac(Faction.Blaze), P(EffectKind.Damage, 4, TargetRule.EnemyUnit));
            Unit("flame_dancer", "炎舞の踊り子", 3, F, 2, 2, Keyword.Haste, Race.Human, Fac(Faction.Nomad), E(EffectKind.Damage, 1, TargetRule.EnemyUnitOrPlayer));
            Unit("forge_smith", "炉の鍛冶師", 3, F, 3, 3, Keyword.None, Race.Human, Fac(Faction.Blaze), E(EffectKind.UntapEnergy, 1, TargetRule.Self));
            Unit("blaze_knight", "業火の騎士", 5, F, 6, 4, Keyword.Haste, Race.Human, Fac(Faction.Blaze));
            Unit("fire_roc", "炎爪の怪鳥", 5, F, 4, 4, Keyword.None, Race.Bird, Fac(Faction.Blaze), D(EffectKind.Damage, 2, TargetRule.AllEnemyUnits));
            // v0.8 Water（水）
            Spell("frost_wave", "凍てつく波", 3, W, Race.None, Fac(Faction.Abyss), P(EffectKind.Damage, 2, TargetRule.EnemyUnit), P(EffectKind.Draw, 1, TargetRule.Self));
            Unit("mermaid_singer", "人魚の歌い手", 3, W, 2, 2, Keyword.None, Race.Mermaid, Fac(Faction.Abyss), E(EffectKind.Bounce, 0, TargetRule.EnemyUnit));
            Unit("coral_keeper", "珊瑚礁の守り手", 4, W, 2, 4, Keyword.Guard, Race.Spirit, Fac(Faction.Abyss), E(EffectKind.Draw, 1, TargetRule.Self));
            // 効果差替: 手札1枚を捨てる。捨てた場合3枚引く。
            Spell("wisdom_tide", "知恵の大潮", 4, W, Race.None, Fac(Faction.Abyss),
                Mode(P(EffectKind.DiscardSelf, 1, TargetRule.Self), DiscardMode.SelfChoice),
                Cond(P(EffectKind.Draw, 3, TargetRule.Self), EffectCondition.IfPreviousDiscarded));
            Unit("leviathan", "海王リヴァイア", 8, W, 8, 9, Keyword.None, Race.SeaBeast, Fac(Faction.Abyss), E(EffectKind.Bounce, 0, TargetRule.EnemyUnit));
            // v0.8 Nature（風）
            Unit("seed_gnome", "種まきの小人", 2, G, 1, 2, Keyword.None, Race.Gnome, Fac(Faction.Gaia), D(EffectKind.Boost, 1, TargetRule.Self));
            Unit("jungle_serpent", "密林の大蛇", 5, G, 5, 6, Keyword.Pierce, Race.Reptile, Fac(Faction.Gaia));
            Spell("bountiful_land", "豊穣の大地", 5, G, Race.None, Fac(Faction.Gaia), P(EffectKind.Boost, 1, TargetRule.Self), P(EffectKind.Draw, 2, TargetRule.Self));
            // 効果差替: そのターン中全体+1/+0。味方4体以上で味方最大2体を追加行動させる。
            Unit("stag_king", "森の鹿王", 6, G, 5, 6, Keyword.None, Race.Beast, Fac(Faction.Gaia),
                Dur(E(EffectKind.Buff, 1, TargetRule.AllFriendlyUnits, 0), DurationKind.UntilTurnEnd),
                Cond(E(EffectKind.ExtraAction, 1, TargetRule.FriendlyUnitsUpTo, 2), EffectCondition.FriendlyUnitsAtLeast, 4));
            // v0.8 Earth（土）
            Unit("clay_gnome", "土くれの小人", 1, R, 1, 1, Keyword.Sturdy, Race.Gnome, Fac(Faction.Gaia));
            // 効果差替: 味方1体に永続+0/+3のみ（ドロー付帯を外した）。
            Spell("stone_skin", "岩の鎧", 1, R, Race.None, Fac(Faction.Gaia), P(EffectKind.Buff, 0, TargetRule.FriendlyUnit, 3));
            Unit("vein_digger", "地脈の掘り手", 2, R, 2, 2, Keyword.None, Race.Human, Fac(Faction.Gaia), E(EffectKind.ExtraCharge, 1, TargetRule.Self));
            Unit("shell_tortoise", "岩殻の大亀", 2, R, 1, 4, Keyword.Guard, Race.Beast, Fac(Faction.Gaia));
            Spell("rockfall", "落石", 2, R, Race.None, NoFac, P(EffectKind.Damage, 3, TargetRule.EnemyUnit));
            Unit("stone_tower_guard", "石塔の衛兵", 3, R, 3, 3, Keyword.Sturdy, Race.Human, Fac(Faction.Paladin));
            Unit("cave_miner", "洞窟の採掘者", 3, R, 2, 4, Keyword.None, Race.Human, Fac(Faction.Gaia), E(EffectKind.Boost, 1, TargetRule.Self));
            Unit("moving_wall", "動く石壁", 3, R, 1, 6, Keyword.Guard, Race.Golem, Fac(Faction.Gaia));
            Spell("bedrock_blessing", "岩盤の加護", 3, R, Race.None, Fac(Faction.Gaia), P(EffectKind.Buff, 0, TargetRule.AllFriendlyUnits, 2), P(EffectKind.Draw, 1, TargetRule.Self));
            Spell("earthquake", "大地震", 4, R, Race.None, NoFac, P(EffectKind.Damage, 2, TargetRule.AllUnits));
            Unit("stoneaxe_brute", "石斧の闘士", 4, R, 4, 4, Keyword.Sturdy, Race.Human, Fac(Faction.Blaze));
            Unit("rock_ram", "岩角の大羊", 4, R, 3, 4, Keyword.Pierce, Race.Beast, Fac(Faction.Gaia));
            Unit("granite_armadillo", "岩甲獣", 5, R, 3, 6, Keyword.Guard | Keyword.Sturdy, Race.Beast, Fac(Faction.Gaia));
            Unit("rock_crusher", "岩砕きの巨漢", 5, R, 4, 5, Keyword.None, Race.Human, Fac(Faction.Blaze), E(EffectKind.Damage, 2, TargetRule.EnemyUnit));
            Unit("mountain_giant", "山の巨人", 6, R, 5, 7, Keyword.Guard, Race.Giant, Fac(Faction.Gaia));
            Unit("gaia_mammoth", "古代獣ガイアロス", 7, R, 6, 7, Keyword.Sturdy | Keyword.Pierce, Race.Beast, Fac(Faction.Gaia), E(EffectKind.ExtraCharge, 1, TargetRule.Self));
            // v0.8 Dark（闇）
            Unit("shadow_familiar", "影の使い魔", 1, K, 1, 1, Keyword.None, Race.Familiar, Fac(Faction.Charon), D(EffectKind.Drain, 1, TargetRule.EnemyPlayer));
            Unit("grave_robber", "墓荒らし", 1, K, 1, 1, Keyword.None, Race.Human, Fac(Faction.Charon), D(EffectKind.Draw, 1, TargetRule.Self));
            Spell("curse", "呪詛", 2, K, Race.None, Fac(Faction.Charon), P(EffectKind.Drain, 2, TargetRule.EnemyPlayer));
            Spell("ambush", "闇討ち", 2, K, Race.None, Fac(Faction.Charon), P(EffectKind.DestroyAtkLE, 2, TargetRule.EnemyUnit));
            Unit("shadow_assassin", "影の刺客", 2, K, 3, 2, Keyword.None, Race.Human, Fac(Faction.Charon));
            // 手札破壊の選択方式はランダムを明示する（カード別指定の初期値）。
            Spell("night_whisper", "夜の囁き", 3, K, Race.None, Fac(Faction.Charon), Mode(P(EffectKind.Discard, 1, TargetRule.EnemyPlayer), DiscardMode.Random), P(EffectKind.Draw, 1, TargetRule.Self));
            Unit("black_market_thief", "闇市の盗賊", 3, K, 2, 3, Keyword.None, Race.Human, Fac(Faction.Nomad), Mode(E(EffectKind.Discard, 1, TargetRule.EnemyPlayer), DiscardMode.Random));
            Unit("ghoul", "屍鬼", 3, K, 3, 4, Keyword.None, Race.Ghoul, Fac(Faction.Charon));
            Spell("miasma", "瘴気", 2, K, Race.None, Fac(Faction.Charon), P(EffectKind.Damage, 1, TargetRule.AllEnemyUnits), P(EffectKind.Draw, 1, TargetRule.Self));
            Unit("soul_reaper", "魂狩り", 4, K, 3, 3, Keyword.None, Race.Idea, Fac(Faction.Charon), E(EffectKind.DestroyAtkLE, 3, TargetRule.EnemyUnit));
            Spell("dark_pact", "闇の契約", 4, K, Race.None, Fac(Faction.Charon), P(EffectKind.Draw, 2, TargetRule.Self), P(EffectKind.Damage, 1, TargetRule.EnemyUnitOrPlayer));
            Unit("vampire_noble", "吸血の貴族", 5, K, 4, 5, Keyword.None, Race.Vampire, Fac(Faction.Charon, Faction.Paladin), E(EffectKind.Drain, 2, TargetRule.EnemyPlayer));
            Unit("nether_knight", "冥府の騎士", 5, K, 5, 4, Keyword.None, Race.Ghoul, Fac(Faction.Charon), D(EffectKind.Draw, 1, TargetRule.Self));
            // 効果差替: コスト5。相手ユニット1体を破壊する。自分は1ダメージを受ける。1枚引く。
            Spell("death_sentence", "死の宣告", 5, K, Race.None, Fac(Faction.Charon),
                P(EffectKind.DestroyUnit, 0, TargetRule.EnemyUnit),
                P(EffectKind.SelfDamage, 1, TargetRule.Self),
                P(EffectKind.Draw, 1, TargetRule.Self));
            Unit("mind_eater", "心喰らい", 7, K, 6, 7, Keyword.None, Race.Idea, Fac(Faction.Charon, Faction.Gate), Mode(E(EffectKind.Discard, 2, TargetRule.EnemyPlayer), DiscardMode.Random));
            Unit("necros", "冥王ネクロス", 8, K, 6, 7, Keyword.None, Race.Divine, Fac(Faction.Charon, Faction.Gate), E(EffectKind.Drain, 3, TargetRule.EnemyPlayer));
            // v0.8 Light（光）
            Unit("temple_porter", "聖堂の門番", 1, L, 1, 1, Keyword.Guard, Race.Human, Fac(Faction.Paladin));
            Unit("dawn_cleric", "暁の僧侶", 3, L, 2, 4, Keyword.Lifesteal, Race.Human, Fac(Faction.Paladin));
            Unit("light_archbishop", "光の大司教", 4, L, 3, 4, Keyword.None, Race.Human, Fac(Faction.Paladin), E(EffectKind.Heal, 3, TargetRule.Self), E(EffectKind.Draw, 1, TargetRule.Self));
            Unit("paladin_commander", "聖騎士団長", 5, L, 4, 5, Keyword.Guard, Race.Human, Fac(Faction.Paladin), E(EffectKind.Summon, 1, TargetRule.Self, 0, SoldierToken));
            Unit("pegasus_knight", "天馬の騎士", 6, L, 5, 6, Keyword.Lifesteal, Race.Human, Fac(Faction.Paladin));
            // v0.8 Neutral（無）
            Unit("wandering_bard", "旅の吟遊詩人", 2, N, 1, 2, Keyword.None, Race.Human, Fac(Faction.Nomad), D(EffectKind.Draw, 1, TargetRule.Self));
            Unit("iron_gate", "鉄の城門", 4, N, 1, 6, Keyword.Guard, Race.Golem, Fac(Faction.Paladin));
            // 効果差替: 残響2個を消費してもよい。そうした場合永続+2/+2を得る。
            // TargetRule.None は自ユニット対象として記述する（エンジン側で発生源ユニットへ適用する前提）。
            Unit("masked_colossus", "仮面の巨像", 7, N, 7, 8, Keyword.None, Race.Idea, Fac(Faction.Gate, Faction.Charon),
                Consume(E(EffectKind.Buff, 2, TargetRule.None, 2), 2, true));

            // MC-20261214-01 新規14種（変換表21 第9章。既存107枚の後ろに追加する）
            // 生成札の不足補充（火・光・闇・風）
            Unit("ember_priestess", "残り火の巫女", 3, F, 3, 3, Keyword.None, Race.Human, Fac(Faction.Blaze), E(EffectKind.GenerateResonance, 1, TargetRule.Self));
            Unit("ember_forge", "熾火の鍛冶場", 4, F, 3, 4, Keyword.None, Race.Human, Fac(Faction.Blaze),
                E(EffectKind.GenerateResonance, 1, TargetRule.Self),
                Dur(E(EffectKind.Buff, 1, TargetRule.FriendlyUnit, 0), DurationKind.UntilTurnEnd));
            Unit("dawn_priestess", "暁光の巫女", 3, L, 2, 4, Keyword.None, Race.Human, Fac(Faction.Paladin), E(EffectKind.GenerateResonance, 1, TargetRule.Self));
            Unit("unity_cathedral", "結束の聖堂", 5, L, 4, 5, Keyword.None, Race.Human, Fac(Faction.Paladin),
                E(EffectKind.GenerateResonance, 1, TargetRule.Self),
                Dur(Grant(E(EffectKind.GrantKeyword, 0, TargetRule.FriendlyUnit), Keyword.Protection), DurationKind.UntilNextTurnStart));
            Unit("shadow_altar_keeper", "影の祭壇守", 2, K, 2, 2, Keyword.None, Race.Human, Fac(Faction.Charon), D(EffectKind.GenerateResonance, 1, TargetRule.Self));
            Unit("blood_contractor", "血の契約者", 3, K, 3, 3, Keyword.None, Race.Human, Fac(Faction.Charon, Faction.Gate),
                E(EffectKind.GenerateResonance, 1, TargetRule.Self),
                E(EffectKind.SelfDamage, 1, TargetRule.Self));
            // TargetRule.None は自ユニット対象として記述する（エンジン側で発生源ユニットへ適用する前提）。
            Unit("breeze_spirit", "巡り風の精", 4, G, 3, 4, Keyword.None, Race.Spirit, Fac(Faction.Gaia, Faction.Gate),
                E(EffectKind.GenerateResonance, 1, TargetRule.Self),
                Dur(Grant(E(EffectKind.GrantKeyword, 0, TargetRule.None), Keyword.Evasion), DurationKind.UntilNextTurnStart));
            // 風・光・闇の動詞補充
            Unit("swift_scout", "疾風の斥候", 2, G, 2, 2, Keyword.Haste, Race.Human, Fac(Faction.Blaze));
            Unit("tailwind_sprite", "追い風の精", 1, G, 1, 1, Keyword.Haste, Race.Spirit, Fac(Faction.Gaia));
            Spell("light_shield", "光の盾", 2, L, Race.None, Fac(Faction.Paladin),
                P(EffectKind.Buff, 0, TargetRule.FriendlyUnit, 2),
                Dur(Grant(P(EffectKind.GrantKeyword, 0, TargetRule.FriendlyUnit), Keyword.Protection), DurationKind.UntilNextTurnStart));
            Spell("shadow_hide", "影隠れ", 1, K, Race.None, Fac(Faction.Charon),
                Dur(P(EffectKind.Buff, 1, TargetRule.FriendlyUnit, 0), DurationKind.UntilTurnEnd),
                Dur(Grant(P(EffectKind.GrantKeyword, 0, TargetRule.FriendlyUnit), Keyword.Stealth), DurationKind.UntilNextTurnStart));
            // 複合属性の新規3種（ExtraColors に副属性を設定する）
            Unit("gale_rider", "烈風の騎手", 3, F, 3, 2, Keyword.Haste, Race.Human, Fac(Faction.Blaze, Faction.Gaia), Extra(G),
                Dur(E(EffectKind.Buff, 1, TargetRule.FriendlyUnit, 0), DurationKind.UntilTurnEnd));
            Unit("radiant_wallkeeper", "顕光の壁守", 4, R, 2, 5, Keyword.Guard, Race.Human, Fac(Faction.Paladin, Faction.Gaia), Extra(L),
                Dur(Grant(E(EffectKind.GrantKeyword, 0, TargetRule.FriendlyUnit), Keyword.Protection), DurationKind.UntilNextTurnStart));
            // MC-20261224-02: 2/3 → 1/1（税込みの予算6点に合わせる。コストと効果は変えない）
            Unit("mist_priestess", "霧渡りの巫女", 3, W, 1, 1, Keyword.None, Race.Human, Fac(Faction.Abyss, Faction.Charon), Extra(K),
                E(EffectKind.DelayUnit, 1, TargetRule.EnemyUnit),
                E(EffectKind.Draw, 1, TargetRule.Self));

            // 交錯専用。種族は仮置き。
            // MC-20261223-09: 固有効果は効果点0.5（砂丘の衛兵の永続+0/+1だけ0.75）。残響を生成する効果は持たせない。能力値は変えない。
            Unit("fusion_steam_runner", "蒸気の早使い", 3, F, 3, 1, Keyword.None, Race.Human, Fac(Faction.Blaze, Faction.Abyss), Extra(W),
                Dur(E(EffectKind.Buff, 1, TargetRule.FriendlyUnit, 0), DurationKind.UntilTurnEnd)).IsFusionCard = true;
            Unit("fusion_dune_sentinel", "砂丘の衛兵", 3, G, 1, 3, Keyword.None, Race.Human, Fac(Faction.Nomad, Faction.Gaia), Extra(R),
                E(EffectKind.Buff, 0, TargetRule.FriendlyUnit, 1)).IsFusionCard = true;
            Unit("fusion_twilight_watcher", "薄明の見張り", 4, L, 3, 4, Keyword.None, Race.Human, Fac(Faction.Paladin, Faction.Charon), Extra(K),
                E(EffectKind.Heal, 1, TargetRule.Self)).IsFusionCard = true;
            Unit("fusion_ember_shadow_beast", "燻影の獣", 4, F, 4, 3, Keyword.None, Race.Beast, Fac(Faction.Blaze, Faction.Gate), Extra(K),
                E(EffectKind.Damage, 1, TargetRule.EnemyUnit),
                E(EffectKind.SelfDamage, 1, TargetRule.Self)).IsFusionCard = true;
            Unit("fusion_tide_rock_giant", "潮岩の巨人", 5, W, 3, 6, Keyword.None, Race.Giant, Fac(Faction.Abyss, Faction.Gaia), Extra(R),
                E(EffectKind.Heal, 1, TargetRule.Self)).IsFusionCard = true;
            Unit("fusion_sun_wing", "日輪の渡り翼", 5, G, 6, 3, Keyword.None, Race.Bird, Fac(Faction.Nomad, Faction.Paladin), Extra(L),
                Dur(E(EffectKind.Buff, 1, TargetRule.FriendlyUnit, 0), DurationKind.UntilTurnEnd)).IsFusionCard = true;

            // MC-20261224-02 複合属性30種（無を除く15ペアに2種ずつ。必ず末尾に足す）。柔軟性の税は仕様書13 第7.2章
            // 火・水／火・風
            Unit("steam_mermaid", "湯煙の人魚", 3, F, 2, 2, Keyword.None, Race.Mermaid, Fac(Faction.Abyss), Extra(W),
                E(EffectKind.Damage, 1, TargetRule.EnemyUnit),
                E(EffectKind.Heal, 2, TargetRule.Self));
            Spell("scalding_jet", "熱水の噴流", 4, F, Race.None, Fac(Faction.Blaze, Faction.Abyss), Extra(W),
                P(EffectKind.Damage, 3, TargetRule.EnemyUnit),
                P(EffectKind.Draw, 1, TargetRule.Self));
            Unit("firetrail_lynx", "火走りの山猫", 2, F, 2, 1, Keyword.Haste, Race.Beast, Fac(Faction.Nomad), Extra(G));
            Unit("hotwind_eagle", "熱風の大鷲", 5, G, 4, 4, Keyword.Pierce, Race.Bird, Fac(Faction.Blaze, Faction.Nomad), Extra(F),
                Dur(E(EffectKind.Buff, 2, TargetRule.FriendlyUnit, 0), DurationKind.UntilTurnEnd));
            // 火・土／火・光／火・闇
            Unit("kiln_golem", "窯焼きのゴーレム", 4, F, 3, 4, Keyword.None, Race.Golem, Fac(Faction.Blaze), Extra(R),
                E(EffectKind.Damage, 1, TargetRule.EnemyUnit));
            Unit("ash_giant", "火山灰の巨人", 6, R, 5, 6, Keyword.Guard | Keyword.Pierce, Race.Giant, Fac(Faction.Blaze, Faction.Gaia), Extra(F));
            Unit("bonfire_bannerman", "篝火の旗手", 3, F, 2, 3, Keyword.None, Race.Human, Fac(Faction.Paladin), Extra(L),
                E(EffectKind.Buff, 1, TargetRule.FriendlyUnit, 0));
            Unit("flamewing_angel", "炎翼の天使", 5, L, 4, 4, Keyword.None, Race.Angel, Fac(Faction.Paladin, Faction.Blaze), Extra(F),
                E(EffectKind.Damage, 2, TargetRule.EnemyUnit));
            Spell("searing_hex", "身焦がしの呪火", 2, F, Race.None, Fac(Faction.Charon), Extra(K),
                P(EffectKind.Damage, 3, TargetRule.EnemyUnitOrPlayer),
                P(EffectKind.SelfDamage, 1, TargetRule.Self));
            Unit("cinder_ghoul", "燃え殻の屍", 4, K, 4, 3, Keyword.None, Race.Ghoul, Fac(Faction.Charon, Faction.Blaze), Extra(F),
                D(EffectKind.Damage, 1, TargetRule.EnemyPlayer));
            // 水・風／水・土／水・光／水・闇
            Unit("seabreeze_mermaid", "潮風の人魚", 3, W, 2, 2, Keyword.None, Race.Mermaid, Fac(Faction.Abyss, Faction.Gaia), Extra(G),
                E(EffectKind.Boost, 1, TargetRule.Self));
            Unit("migrant_seabird", "渡りの海鳥", 5, G, 3, 4, Keyword.None, Race.Bird, Fac(Faction.Nomad), Extra(W),
                E(EffectKind.Draw, 1, TargetRule.Self));
            Unit("marsh_crocodile", "湿地の大鰐", 4, R, 2, 5, Keyword.Guard, Race.Reptile, Fac(Faction.Gaia), Extra(W),
                E(EffectKind.Heal, 2, TargetRule.Self));
            Unit("reef_whale", "岩礁の大鯨", 6, W, 4, 5, Keyword.None, Race.SeaBeast, Fac(Faction.Abyss, Faction.Gaia), Extra(R),
                E(EffectKind.Draw, 1, TargetRule.Self));
            Spell("purifying_drop", "清めの雫", 2, W, Race.None, Fac(Faction.Paladin), Extra(L),
                P(EffectKind.Heal, 3, TargetRule.Self),
                P(EffectKind.Draw, 1, TargetRule.Self));
            Unit("water_mirror_angel", "水鏡の天使", 4, L, 2, 4, Keyword.Guard, Race.Angel, Fac(Faction.Abyss, Faction.Paladin), Extra(W),
                Dur(Grant(E(EffectKind.GrantKeyword, 0, TargetRule.FriendlyUnit), Keyword.Protection), DurationKind.UntilNextTurnStart));
            Unit("night_mist_spirit", "夜霧の精", 4, K, 3, 3, Keyword.None, Race.Spirit, Fac(Faction.Charon), Extra(W),
                E(EffectKind.DelayUnit, 1, TargetRule.EnemyUnit));
            Spell("dark_ebb", "暗い引き潮", 4, W, Race.None, Fac(Faction.Abyss, Faction.Gate), Extra(K),
                P(EffectKind.Bounce, 0, TargetRule.EnemyUnit),
                P(EffectKind.Draw, 1, TargetRule.Self));
            // 風・土／風・光／風・闇
            Unit("terrace_gnome", "段丘の小人", 3, R, 2, 3, Keyword.None, Race.Gnome, Fac(Faction.Gaia), Extra(G),
                E(EffectKind.Buff, 0, TargetRule.FriendlyUnit, 1));
            Unit("mountain_treant", "山背負いの大樹", 7, G, 6, 7, Keyword.Pierce, Race.Plant, Fac(Faction.Gaia, Faction.Nomad), Extra(R),
                E(EffectKind.Boost, 1, TargetRule.Self));
            Spell("tailwind_march", "追い風の進軍", 3, L, Race.None, Fac(Faction.Paladin), Extra(G),
                P(EffectKind.Summon, 2, TargetRule.Self, 0, SoldierToken),
                Dur(P(EffectKind.Buff, 1, TargetRule.AllFriendlyUnits, 0), DurationKind.UntilTurnEnd));
            Unit("dawnwind_bird", "暁風の大鳥", 5, G, 4, 4, Keyword.None, Race.Bird, Fac(Faction.Nomad, Faction.Paladin), Extra(L),
                E(EffectKind.ExtraAction, 1, TargetRule.FriendlyUnit));
            // TargetRule.None は自ユニット対象（巡り風の精と同じ書き方）。
            Unit("duskwind_familiar", "宵風の使い魔", 3, G, 3, 1, Keyword.None, Race.Familiar, Fac(Faction.Nomad), Extra(K),
                Dur(Grant(E(EffectKind.GrantKeyword, 0, TargetRule.None), Keyword.Stealth), DurationKind.UntilNextTurnStart));
            Unit("darkwood_panther", "闇森の黒豹", 5, K, 4, 3, Keyword.None, Race.Beast, Fac(Faction.Charon, Faction.Gaia), Extra(G),
                E(EffectKind.DestroyAtkLE, 2, TargetRule.EnemyUnit));
            // 土・光／土・闇／光・闇
            Unit("whitestone_sentry", "白石の番兵", 2, R, 1, 3, Keyword.Guard, Race.Golem, Fac(Faction.Paladin), Extra(L));
            Unit("rampart_giant", "聖壁の巨人", 6, L, 4, 6, Keyword.Guard, Race.Giant, Fac(Faction.Paladin, Faction.Gate), Extra(R),
                E(EffectKind.Buff, 0, TargetRule.AllFriendlyUnits, 1));
            Unit("gravestone_warden", "墓石の番人", 3, K, 1, 4, Keyword.Guard, Race.Ghoul, Fac(Faction.Charon), Extra(R),
                D(EffectKind.Damage, 1, TargetRule.EnemyPlayer));
            Unit("netherstone_golem", "冥石のゴーレム", 6, R, 4, 5, Keyword.None, Race.Golem, Fac(Faction.Charon, Faction.Gate), Extra(K),
                E(EffectKind.DestroyAtkLE, 3, TargetRule.EnemyUnit));
            Spell("twilight_verdict", "薄暮の裁き", 3, K, Race.None, Fac(Faction.Charon), Extra(L),
                P(EffectKind.DestroyAtkLE, 3, TargetRule.EnemyUnit),
                P(EffectKind.Heal, 1, TargetRule.Self));
            Unit("dusk_vampire_knight", "黄昏の吸血騎士", 4, L, 3, 3, Keyword.Lifesteal, Race.Vampire, Fac(Faction.Paladin, Faction.Charon), Extra(K));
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
                // MC-20261214-01: 複合属性・勢力の整合性。
                var seenColors = new HashSet<CardColor>();
                foreach (var c in d.ExtraColors)
                {
                    if (c == d.Color) errors.Add(d.Id + ": ExtraColors contains main color");
                    if (!seenColors.Add(c)) errors.Add(d.Id + ": ExtraColors duplicated");
                }
                foreach (var f in d.Factions) if (f == Faction.None) errors.Add(d.Id + ": Factions contains None");
                // 対象スロット: 主対象は1種類まで（同一 TargetRule の複数効果は同一対象の束として許す）。
                // 2つ目の対象は副次スロット（Target2）で表す。スロット合計は2まで。
                var primaryRules = new HashSet<TargetRule>();
                bool hasTarget2 = false;
                foreach (var e in d.Effects)
                {
                    if (e.IsTargeted && e.Trigger != Trigger.OnDestroy) primaryRules.Add(e.Target);
                    if (e.Trigger == Trigger.OnDestroy && e.IsTargeted) errors.Add(d.Id + ": OnDestroy must not target");
                    if (e.Trigger == Trigger.OnDestroy && e.IsTargeted2) errors.Add(d.Id + ": OnDestroy must not target (Target2)");
                    if (e.IsTargeted2) hasTarget2 = true;
                    if (d.Type == CardType.Spell && e.Trigger != Trigger.OnPlay) errors.Add(d.Id + ": spell effect must be OnPlay");
                    if (d.Type == CardType.Unit && e.Trigger == Trigger.OnPlay) errors.Add(d.Id + ": unit effect must not be OnPlay");
                    if (e.Kind == EffectKind.Summon && (e.TokenId == null || !(byId.ContainsKey(e.TokenId) || ids.Contains(e.TokenId)))) errors.Add(d.Id + ": bad token");
                    if (e.Kind == EffectKind.Summon && d.IsToken) errors.Add(d.Id + ": token must not summon");
                    if (e.Kind == EffectKind.ExtraCharge && e.Trigger == Trigger.OnDestroy) errors.Add(d.Id + ": ExtraCharge must not be OnDestroy");
                    // MC-20261214-01: 新効果の整合性。
                    if (e.Kind == EffectKind.GenerateResonance && e.Amount < 1) errors.Add(d.Id + ": GenerateResonance amount < 1");
                    if (e.Kind == EffectKind.GrantKeyword && e.GrantedKeyword == Keyword.None) errors.Add(d.Id + ": GrantKeyword without keyword");
                    if (e.ResonanceConsume < 0) errors.Add(d.Id + ": ResonanceConsume < 0");
                    if (e.ConsumeOptional && e.ResonanceConsume == 0) errors.Add(d.Id + ": ConsumeOptional without ResonanceConsume");
                    if (e.Condition == EffectCondition.FriendlyUnitsAtLeast && e.ConditionAmount < 1) errors.Add(d.Id + ": FriendlyUnitsAtLeast needs ConditionAmount >= 1");
                    // v0.8 吸命・手札破壊（PROPOSAL_v0.8 §9.2）
                    if ((e.Kind == EffectKind.Drain || e.Kind == EffectKind.Discard) && e.Target != TargetRule.EnemyPlayer) errors.Add(d.Id + ": " + e.Kind + " target must be EnemyPlayer");
                    if ((e.Kind == EffectKind.Drain || e.Kind == EffectKind.Discard) && e.Amount < 1) errors.Add(d.Id + ": " + e.Kind + " amount < 1");
                    if (e.Kind == EffectKind.Discard)
                    {
                        if (e.Trigger == Trigger.OnDestroy) errors.Add(d.Id + ": Discard must not be OnDestroy");
                        if (e.Amount > 2) errors.Add(d.Id + ": Discard amount > 2");
                        // MC-20261214-01: 手札破壊のコスト下限（3以上・2枚は7以上）は2026-12-15の裁定で不採用。
                        // 強さの管理は実効点審査（監査表）で行うため、ここでは枚数上限のみを見る。
                    }
                }
                int slots = primaryRules.Count + (hasTarget2 ? 1 : 0);
                if (primaryRules.Count > 1) errors.Add(d.Id + ": more than one primary targeted rule (use Target2 for the second target)");
                if (slots > 2) errors.Add(d.Id + ": more than two target slots");
                if (d.Type == CardType.Spell && d.Effects.Count == 0) errors.Add(d.Id + ": spell without effect");
                if (d.Type == CardType.Spell && d.Keywords != Keyword.None) errors.Add(d.Id + ": spell with keyword");
                if ((int)d.Color < 0 || (int)d.Color >= Rules.ColorCount) errors.Add(d.Id + ": bad color");
                if ((int)d.Rarity < (int)Rarity.N || (int)d.Rarity > (int)Rarity.UR) errors.Add(d.Id + ": bad rarity");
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
                    // MC-20261214-01: 複合属性対応。闇を含むカードなら可。
                    if (IsDarkOnlyEffect(e.Kind) && !d.HasColor(DarkOnlyColor)) errors.Add(d.Id + ": " + e.Kind + " only in " + DarkOnlyColor + " (DarkOnlyEffects)");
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
