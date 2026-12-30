from pathlib import Path
from collections import defaultdict
import csv
from run_config import scenarios
def read(n,folder='detail'):
 return [x.split() for x in Path(folder,n+'.full').read_text(encoding='utf-8-sig').splitlines() if x.strip()]
out=[]
for n in scenarios:
 rows=read(n)
 keys=next(x[1].split(',') for x in rows if x[0]=='SECTIONS')
 reasons=next(x[1].split(',') for x in rows if x[0]=='REASONS')
 for x in rows:
  if x[0]!='DETAIL' or int(x[3])==0:continue
  info=dict(zip('case moon phase tryCount lambertCalls iterations lambertFailures fallback propagation ephemeris competitive competitiveLambert'.split(),[n,x[1],x[2]]+list(map(int,x[3:12]))))
  ticks,why,by,hist=([int(i) for i in z.split(',')] for z in x[12:16])
  assert sum(why)==info['tryCount'] and sum(by)==sum(hist)==info['lambertCalls']
  info.update({k+'Seconds':v/int(x[16]) for k,v in zip(keys,ticks)})
  info.update(dict(zip(reasons,why)))
  info.update(dict(zip(['lambert'+k for k in reasons],by)))
  info.update(dict(zip(['iter'+str(k) for k in range(33)],hist)))
  out.append(info)
 for m in sorted({x['moon'] for x in out if x['case']==n}):
  a=[x for x in out if x['case']==n and x['moon']==m]
  def total(k):return sum(x[k] for x in a)
  elapsed=sum(float(x[5]) for x in rows if x[0]=='METER' and x[2]==m)/1000
  cpu=sum(float(x[4]) for x in rows if x[0]=='METER' and x[2]==m)/1000
  cost=[total(k+'Seconds') for k in keys]
  print(n,m,'tries',total('tryCount'),'L',total('lambertCalls'),'iterations',round(total('iterations')/total('lambertCalls'),3),'fallback',total('fallback'),'competitive',total('competitiveLambert'),'won',total('lambertSuccess'),'cpu',round(cpu,2),'accounted',round(sum(cost)/elapsed,4),'timing',[round(x,3) for x in cost], 'phases',[(x['phase'],round(sum(x[k+'Seconds'] for k in keys),2)) for x in a])
with open('profile.csv','w',newline='') as f:
 write=csv.DictWriter(f,fieldnames=list(out[0]));write.writeheader();write.writerows(out)
