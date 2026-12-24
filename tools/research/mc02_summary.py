"""MC-20261217-02 測定専用。各候補のログと既存 CSV を照合し Markdown 表を出力。"""
import csv
from itertools import combinations
from math import sqrt
from pathlib import Path
from statistics import mean, median

root = Path(__file__).resolve().parents[2] / 'work'
cases = ['C0', 'C1', 'C2a', 'C2b', 'C3']
rates = {}
reference = None

def table(headers, rows):
    print('|', ' | '.join(headers), '|')
    print('|' + '---|' * len(headers))
    for row in rows:
        print('|', ' | '.join(f'{x:.2f}' if isinstance(x, float) else str(x) for x in row), '|')
    print()

def interval(w, n):
    p, z = w/n, 1.96
    center = (p + z*z/(2*n))/(1 + z*z/n)
    half = z*sqrt(p*(1-p)/n + z*z/(4*n*n))/(1 + z*z/n)
    return 100*(center-half), 100*(center+half)

def verdict(w, n, width):
    lo, hi = interval(w, n)
    if lo >= 50-width and hi <= 50+width:
        return '合'
    return '調' if hi < 50-width or lo > 50+width else '保'

overview, reactions, fusion, timing, counts = [], [], [], [], []
for case in cases:
    folder = root / (case + '-400')
    with next((folder/'dotnet/result').glob('*.csv')).open(encoding='utf-8-sig') as f:
        data = list(csv.reader(f))
    meta = {r[1]: r[2] for r in data if r[0]=='meta'}
    assert meta["ConditionHash"] == "bddc2a879b15d00d"
    assert all(int(meta[k]) == 0 for k in ("Exceptions","TurnLimitHits","ActionLimitHits","NotOver","Cancelled"))
    decks = {r[1]: int(r[4]) for r in data if r[0]=='deck' and r[1]!='id'}
    pairs = {(r[1],r[2]): int(r[4]) for r in data if r[0]=='pair' and r[1]!='a'}
    assert all(int(r[3])==400 and int(r[5])==0 for r in data if r[0]=='pair' and r[1]!='a')
    wins = {(a,b): pairs[a,b]+400-pairs[b,a] for a,b in combinations(decks,2)}
    rates[case] = {**decks, **wins}
    rows = [line.split(',') for line in (folder/"run.log").read_text().splitlines() if line.startswith('ROW,')]
    n = len(rows)
    order = [(r[1],r[2]) for r in rows]
    if reference is None:
        reference = order
    assert reference == order and n == 102400 and int(meta['Decided']) == n
    first = [r[2]==r[3] for r in rows]
    assert sum(first) == int(meta['FirstPlayerWins'])
    turns = [int(r[4]) for r in rows]
    assert sum(turns) == int(meta['TurnSum'])
    masks = [int(r[5]) for r in rows]
    gauge = [int(r[6]) for r in rows]
    ms = [float(r[7]) for r in rows]
    mono = [w for d,w in decks.items() if d.startswith('mono_')]
    outside = sum(abs(w-400)>40 for w in wins.values())
    overview.append([case,sum(first),100*mean(first),*interval(sum(first),n),
                     sum(abs(w-6000)>360 for w in mono),outside,
                     50*mean(m.bit_count() for m in masks),mean(turns)])
    for label, bits in [('全体',(1,2)),('先攻',(1,)),('後攻',(2,))]:
        groups = [[],[]]
        for m,won in zip(masks,first):
            for bit in bits:
                groups[bool(m & bit)].append(won == (bit==1))
        no, yes = groups
        reactions.append([case,label,len(yes),100*len(yes)/(len(bits)*n),
                          100*mean(yes) if yes else '—',100*mean(no),
                          100*(mean(yes)-mean(no)) if yes else '—'])
    fusion.append([case,mean(gauge),*[100*mean(x>=k for x in gauge) for k in (3,6,9,12)]])
    timing.append([case,mean(turns),mean((t+1)//2 for t in turns),mean(t//2 for t in turns),
                   mean(int(r[8]) for r in rows),mean(ms),median(ms),mean(turns)*40/60,600/mean(turns)])
    for name,values,total,width in [('単色',mono,12000,3),('ペア',wins.values(),800,5)]:
        marks = [verdict(w,total,width) for w in values]
        counts.append([case,name,*[marks.count(x) for x in '合調保']])

table('候補 先攻勝数 勝率 95%下限 上限 単色帯外 ペア帯外 初回反応率 平均ターン'.split(),overview)
table('候補 対象 合格 調整 保留'.split(),counts)
table('候補 対象 あり人数 反応率 あり勝率 なし勝率 差pt'.split(),reactions)
table('候補 平均融合度 接触 交錯 融合 特異点'.split(),fusion)
table('候補 手番 到達R 完了R CPU判断回数 平均ms 中央ms 40秒換算分 10分に必要な秒/手番'.split(),timing)
for keys,total in [(decks,12000),(wins,800)]:
    output = []
    for key in keys:
        width = 5 if total==800 else 3 if key.startswith('mono_') else 15
        values = [rates[c][key] for c in cases]
        outside = abs(values[0]-total//2)>total*width//100
        output.append([' / '.join(key) if isinstance(key,tuple) else key,
                       '×' if outside else '○',
                       *[f'{100*w/total:.3f} {verdict(w,total,width)}' for w in values]])
    table(['対象','C0機械判定',*cases],output)
