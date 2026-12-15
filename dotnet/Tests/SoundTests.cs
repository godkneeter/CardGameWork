using System.Collections.Generic;
using System.IO;
using MiraesChronicle.Core;
using MiraesChronicle.Core.Presentation;

namespace MiraesChronicle.Tests
{
    static partial class Program
    {
        static void RunSoundTests()
        {
            var board = new BoardMirror(0, 0);
            var player = DeckSpec.FromPreset(DeckDefinitions.All[0]);
            var cpu = DeckSpec.FromPreset(DeckDefinitions.All[1]);
            var calls = new List<string>();
            void ExpectSound(GameEvent e, string expected)
            {
                calls.Clear();
                BattleSounds.OnEvent(e, board, 0, player, cpu, calls.Add);
                Eq(expected == null ? 0 : 1, calls.Count, e.Type.ToString());
                if (expected == null) return;
                Eq(expected, calls[0], e.Type.ToString());
                Check(File.Exists(Path.Combine(ProjectRoot, "MiraesChronicle/Assets/Resources/Audio/SE/se_" + expected + ".wav")), expected);
            }

            T("SE 自ターンのみ", () =>
            {
                ExpectSound(new GameEvent { Type = EventType.TurnStarted, Player = 0 }, "turn");
                ExpectSound(new GameEvent { Type = EventType.TurnStarted, Player = 1 }, null);
            });
            T("SE 操作拒否のみ", () =>
            {
                calls.Clear();
                BattleSounds.OnAction(new ActionResult { Ok = true }, calls.Add);
                Eq(0, calls.Count, "成功");
                BattleSounds.OnAction(new ActionResult { Ok = false }, calls.Add);
                Eq("error", string.Join(",", calls), "失敗");
            });
            T("SE 強化と解除", () =>
            {
                board.P[0].Battle.Add(new MirrorCard { Id = 1, MaxHp = 3 });
                ExpectSound(new GameEvent { Type = EventType.UnitBuffed, CardId = 1, Amount = 1 }, "buff");
                ExpectSound(new GameEvent { Type = EventType.UnitBuffed, CardId = 1, Extra = 4 }, "buff");
                ExpectSound(new GameEvent { Type = EventType.UnitBuffed, CardId = 1, Amount = -1, Extra = 3 }, null);
            });
            T("SE 融合上昇のみ", () =>
            {
                var e = new GameEvent { Type = EventType.FusionStageChanged, Value = (int)FusionStage.Contact, Value2 = 3 };
                ExpectSound(e, "fusion");
                board.Apply(e);
                ExpectSound(e, null);
            });
            T("SE 使用者の切札", () =>
            {
                var e = new GameEvent { Type = EventType.CardPlayed, Player = 0, DefId = DeckDefinitions.All[0].KeyCardId };
                ExpectSound(e, "trump");
                e.Player = 1;
                ExpectSound(e, null);
                e.DefId = DeckDefinitions.All[1].KeyCardId;
                ExpectSound(e, "trump");
            });
            foreach (var color in Rules.ColorOrder)
                T("SE 反応 " + color, () =>
                {
                    string key = color == CardColor.Neutral ? "none" : color == CardColor.Nature ? "wind" : color.ToString().ToLowerInvariant();
                    ExpectSound(new GameEvent { Type = EventType.ReactionDeclared, Value = (int)color, Value2 = 1 }, "reaction_" + key);
                });
            T("SE 反応の属性不明", () =>
            {
                ExpectSound(new GameEvent { Type = EventType.ReactionDeclared, Value = -1, Value2 = (int)CardColor.Dark }, "reaction_dark");
                ExpectSound(new GameEvent { Type = EventType.ReactionDeclared, Value = -1, Value2 = -1 }, "reaction");
            });
        }
    }
}
