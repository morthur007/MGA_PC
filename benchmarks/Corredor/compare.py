from pathlib import Path
import csv,os
from collections import defaultdict
os.chdir(Path(__file__).parent)

def rows(path):
    return [s.split() for s in Path(path).read_text(encoding='utf-8-sig').replace('\ufeff','').splitlines() if s.strip()]
def conventional(route):
    b=route.split('-')
    return all(x!=y for x,y in zip(b,b[1:]))
def report(name):
    t=name.split('-')[1]
    if 'Jool' in name:
        with open('../LegDP/renew/'+t+'-best.csv') as stream:
            ref={x['route']:float(x['J']) for x in csv.DictReader(stream) if conventional(x['route'])}
    else:
        ref={x[1]:float(x[2]) for x in rows('neidongold.txt') if x[0]=='B'}
    data=rows(name+'.txt')
    costs={x[1]:float(x[11]) for x in data if x[0]=='BEST'}
    trials=defaultdict(list)
    times=defaultdict(float)
    for x in data:
        if x[0]=='ROUTE':trials[x[1]].append(x)
        if x[0]=='TIME':times[x[1]]+=float(x[2])
        if x[0]=='START':base=int(x[2])
        if x[0]=='END':peak=int(x[1])
    for route,attempts in trials.items():
        assert len(attempts)<=3 and len(set(a[14].split(',')[0] for a in attempts))==len(attempts)
        assert min(float(x[11]) for x in attempts)==costs.get(route,float('inf'))
    winners=sorted(costs,key=costs.get)
    old=sorted(ref,key=ref.get)
    assert [x[1] for x in rows(name+'.replay') if x[0]=='REPLAY']==winners[:5]
    print(name,dict(times),round(peak/2**20,2),round((peak-base)/2**20,2))
    print('candidate counts',sum(map(len,trials.values())),len(trials),len(costs))
    for a,b in zip(old[:5],winners[:5]):
        print(a,round(ref[a],2),b,round(costs[b],2),round(costs[b]-ref[a],2),len(trials.get(a,[])),round(costs.get(a,0),2))
    print('outside', [x for x in old if x not in trials])
    with open(name+'-compare.csv','w',newline='') as f:
        w=csv.writer(f)
        w.writerow(['route','reference','corridor','trials','status','J','reference_rank','rank'])
        for n in old+[n for n in winners if n not in ref]+[n for n in trials if n not in ref and n not in costs]:
            a=trials.get(n,[])
            w.writerow([n,ref.get(n,''),bool(a),len(a),' '.join(x[13] for x in a),costs.get(n,''),old.index(n)+1 if n in old else '',winners.index(n)+1 if n in costs else ''])
for n in ['Jool-0','Jool-2160000','Neidon-0']:
    if Path(n+'.replay').exists(): report(n)
