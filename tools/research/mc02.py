"""MC-20261217-02 測定専用。通常対戦への組み込み禁止。"""
import argparse
from pathlib import Path
import shutil
import subprocess

cli = argparse.ArgumentParser()
cli.add_argument('--experiment', required=True, choices=['C0','C1','C2a','C2b','C3'])
cli.add_argument('--games', type=int, default=400)
args = cli.parse_args()
if args.games < 1 or args.games > 65535:
    cli.error("試合数は1〜65535を指定してください")
root = Path(__file__).resolve().parents[2]
work = root / 'work' / (args.experiment + '-' + str(args.games))
work.mkdir(parents=True)
src = Path('MiraesChronicle/Assets/Scripts')
for folder in [src/'Core', src/'AI', src/'Sim', Path('dev_tests/foundation/Tests'), Path('dotnet/Tests')]:
    shutil.copytree(root/folder, work/folder)
shutil.copy(root/'dotnet/build_tests.sh', work/'dotnet')

def inject(file, marker, code):
    path = work/src/file
    data = path.read_text()
    assert data.count(marker) == 1, marker
    path.write_text(data.replace(marker, code))

sim = 'Sim/SimGame.cs'
inject(sim, 'var g = new GameEngine();', '''
    var timer = System.Diagnostics.Stopwatch.StartNew();
    int reactions = 0, peak = 0;
    var g = new GameEngine();''')
inject(sim, 'var r = g.Apply(a);', '''
    int turn = s.TurnNumber;
    var r = g.Apply(a);
    foreach (var ev in r.Events)
        if (ev.Type == EventType.ReactionDeclared && turn <= 2)
            reactions |= ev.Player == s.FirstPlayer ? 1 : 2;
    peak = Math.Max(peak, s.FusionGauge);''')
inject(sim, 'return g.State;', '''
    timer.Stop();
    var end = g.State;
    Console.WriteLine($"ROW,{seed},{end.FirstPlayer},{end.Winner},{end.TurnNumber},{reactions},{peak},{timer.Elapsed.TotalMilliseconds},{guard}");
    return end;''')
engine = 'Core/GameEngine.cs'
if args.experiment == 'C1':
    inject(engine, '// 交錯の選択\n            if (s.Stage', '''
            if (s.TurnNumber == 2) DrawCard(p.Index, true);
            if (s.Stage''')
elif args.experiment == 'C2a':
    inject(engine, 'void DoMulligan(int player, int[] ids)', '''
        bool extraUsed;
        void DoMulligan(int player, int[] ids)''')
    inject(engine, 'p.MulliganDone = true;', '''
            if (!extraUsed && player != State.FirstPlayer && returned > 0 &&
                p.Hand.Exists(card => card.Def.Cost >= 6))
            {
                extraUsed = true;
                return;
            }
            p.MulliganDone = true;''')
elif args.experiment == 'C2b':
    inject(engine, 'p.MulliganDone = true;', '''
            if (player != State.FirstPlayer && returned > 0)
            {
                DrawCard(player, false);
                var back = p.Hand[0];
                foreach (var card in p.Hand)
                    if (card.Def.Cost >= back.Def.Cost) back = card;
                p.Hand.Remove(back);
                back.Zone = Zone.Deck;
                p.Deck.Add(back);
                Emit(new GameEvent { Type = EventType.CardToDeckBottom, Player = player,
                    CardId = back.Id, DefId = back.Def.Id });
            }
            p.MulliganDone = true;''')
elif args.experiment == 'C3':
    inject(engine, 'if (State.Config.MulliganEnabled)', '''
            int second = 1 - State.FirstPlayer;
            var main = MiraesChronicle.Core.Presentation.BattleField.MainColor(second == 0 ? deck0 : deck1);
            GenerateResonanceRaw(second, main.Value, 1);
            if (State.Config.MulliganEnabled)''')

subprocess.run(['bash','build_tests.sh'], cwd=work/'dotnet', check=True)
with (work/'run.log').open('w') as log:
    run = subprocess.run(['dotnet','out/Tests.dll','--balance','result',str(args.games),
                          '--per-pair-seed'], cwd=work/'dotnet', stdout=log)
rows = [line for line in (work/'run.log').read_text().splitlines() if line.startswith('ROW,')]
# CRITERIA94 不合格でも測定結果を残す
assert len(rows) == 256 * args.games and run.returncode in (0,1)
