from pathlib import Path
from math import inf
from collections import Counter
for f in sorted(Path('base').glob('*.full')):
 lines=f.read_text(encoding='utf-8-sig').splitlines()
 r=[x.split() for x in lines if x.startswith('TRACE ')]
 print(f)
 d={};last=None
 for phase in ['queue','local']:
  rows=[x for x in r if x[1]==phase]
  if not rows:continue
  counts=Counter()
  for _,ph,b,n,p,l,j,m,k in rows:
   if (phase,b)!=last:
    last=phase,b
    start=d.copy()
    fifth=sorted(start.values())[4] if len(start)>=5 else inf
   u=min(fifth,d.get(n,inf))
   ub=min(fifth,start.get(n,inf))
   p,l,j=map(float,(p,l,j))
   counts['bad']+=j+1e-6<l
   counts['serial_seq']+=l>d.get(n,inf)
   counts['serial']+=l>u
   counts['batch_seq']+=l>start.get(n,inf)
   counts['batch']+=l>ub
   counts['prefix']+=p>ub
   d[n]=min(j,d.get(n,inf))
  print(phase,len(rows),len(set(x[-1] for x in rows)),counts,Counter(x[-2] for x in rows))
 for x in lines:
  if x.startswith(('BREAKDOWN','MEMORY','HEAP','METER local','METER queue')):print(x)
