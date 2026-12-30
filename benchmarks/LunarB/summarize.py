from pathlib import Path
import hashlib,statistics,csv
from run_config import scenarios
def metrics(d,n):
 f=d/(n+'.full')
 if not f.exists():return
 data=f.read_text(encoding='utf-8-sig').splitlines()
 if not any(x.startswith('TIME total') for x in data):return
 best=[x for x in data if x.startswith('BEST ')]
 assert all(float(x.split()[11])<=float(y.split()[11]) for x,y in zip([best[-1]]+best[1:5],Path('frozen',n+'.top').read_text().splitlines()))
 r=[s.split() for s in data]
 def types(label):return [x for x in r if x and x[0]==label]
 stats=[x for x in types('METER') if x[1]!='replay']
 allcalls=[x for x in stats if x[2]=='ALL']
 cpu=sum(float(x[4]) for x in allcalls)/1000
 total=float(next(x[2] for x in types('TIME') if x[1]=='total'))
 lunar=float(types('LUNAR')[0][1])
 tries=sum(int(x[6]) for x in allcalls)
 sweeps=sum(int(x[3]) for x in stats if x[2]!='ALL')
 baseline=[x.split() for x in Path('../Lunar2A/base',n+'.full').read_text().splitlines() if x.startswith('METER ') and ' ALL ' in x and 'replay' not in x]
 eq=1000*cpu*sum(int(x[3]) for x in baseline)/sum(float(x[4]) for x in baseline)
 result=dict(mode='2A' if d.parent.name=='LunarAudit' else '2B',run=d.name[1:],case=n,wall=total,lunar=lunar,rest=total-lunar,cpu=cpu,eq=eq,local=float(next(x[2] for x in types('TIME') if x[1]=='local')),localCalls=sum(int(x[3]) for x in allcalls if x[1]=='local'),queueLunar=float(next(x[3].split('=')[1] for x in types('TIME') if x[1].startswith('queue='))),tries=tries,sweeps=sweeps)
 for moon in ('Laythe','Tylo','Vall','Thatmo'):
  result[moon]=sum(float(x[4]) for x in stats if x[2]==moon)/1000
 result['hash']=hashlib.sha256('\n'.join(x for x in data if x.startswith(('TRY ','TEST ','BEST '))).encode()).hexdigest()
 return result
allrows=[];med=[]
for letter in ['2A','2B']:
 for n in scenarios:
  a=[metrics(d,n) for d in sorted(Path('../LunarAudit' if letter=='2A' else '.').glob('E[1-5]'))]
  a=[x for x in a if x]
  if not a:continue
  assert len({x['hash'] for x in a})==1
  allrows.extend(a)
  row={k:round(statistics.median(x[k] for x in a),4) for k in list(a[0])[3:-1]}
  med.append(dict(mode=letter,case=n,count=len(a),**row))
  print(letter,n,len(a),*[round(row[k],2) for k in ('wall','lunar','rest','cpu','eq','Laythe','Thatmo','tries','sweeps')])
for name,rows in [('runs',allrows),('medians',med)]:
 if not rows:continue
 with open(name+'.csv','w',newline='') as f:
  w=csv.DictWriter(f,fieldnames=list(rows[0]));w.writeheader();w.writerows(rows)
