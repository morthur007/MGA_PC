from pathlib import Path
import hashlib,subprocess,sys,os,csv,math
from run_config import scenarios
frozen=Path('frozen')
for l in (frozen/'SHA256').read_text().splitlines():
 digest,name=l.split()
 assert hashlib.sha256((frozen/name).read_bytes()).hexdigest()==digest
def read(folder,name,ext='.full'):
 return [s.split() for s in (Path(folder)/(name+ext)).read_text(encoding='utf-8-sig').splitlines() if s.strip()]
def selected(rows):
 best=[x for x in rows if x[0]=='BEST']
 assert len(best)>5 and best[0][1]==best[-1][1]
 return [best[-1]]+best[1:5]
def trials(rows):
 return [x for x in rows if x[0] in ['TRY','TEST']]
def audit(a,b):
 # Independent replay of the original batch thresholds, checking every divergent candidate.
 last=None;best={};different=0;cut=0
 for x,y in zip(a,b):
  if x[0]=='REPLAY':best[x[1]]=float(x[11]);continue
  if x[0]!='TRACE':continue
  if last!=x[1:3]:
   start=best.copy();last=x[1:3]
  upper=start.get(x[3],math.inf)
  if x[1]=='queue' and len(start)>=5:upper=min(upper,sorted(start.values())[4])
  j=float(x[6]);best[x[3]]=min(j,best.get(x[3],math.inf))
  assert y[1]==x[3]
  if abs(j-float(y[11]))>1e-5:
   different+=1
   if y[13]=='Bound':cut+=1
   assert j>upper and float(y[11])>upper,(x,y,upper)
 return different,cut
out=[]
for n,cmd in scenarios.items():
 base=read('../Lunar2A/base',n);data=read('E1',n)
 a=trials(base);b=trials(data)
 assert len(a)<=len(b)
 for x,y in zip(a,b):assert x[1]==y[1] and x[14:]==y[14:]
 filtered=[x for x in base if x[0] in ('TRACE','REPLAY')]
 it=iter(y for x,y in zip(a,b) if x[13]=='Success')
 aligned=[next(it) if x[0]=='TRACE' else x for x in filtered]
 print(n,'dominated, skipped',audit(filtered,aligned))
 if '--partial' in sys.argv:continue
 again=read('E2',n)

 assert trials(again)==b and selected(again)==selected(data)
 top=selected(data)
 path=Path('E1')/(n+'.top')
 path.write_text(''.join(' '.join(x)+'\n' for x in top))
 assert all(float(x[11])<=float(y[11]) for x,y in zip(top,read('frozen',n,'.top')))
 raw=subprocess.run([sys.executable,'mono.py','../LunarAudit/finalbin/Flight.exe'],input=('repeat '+cmd.rsplit(' ',1)[0]+' '+str(path)+'\n').encode(),env=dict(os.environ,CASCADE='base'),stdout=subprocess.PIPE,check=True).stdout.decode().replace('\ufeff','')
 path.with_suffix('.replay').write_text(raw,newline='\n')
 replay=[x for x in read('E1',n,'.replay') if x[0]=='REPLAY']
 assert len(replay)==5
 for idx,(r,t) in enumerate(zip(replay,top)):
  assert r[1]==t[1] and abs(float(r[11])-float(t[11]))<=1e-5
  out.append([n,idx+1,r[1],t[11],r[11],r[12]])
 fixture=read('lazy',n,'.fixture')
 assert any(x[0]=='BRUTE' and x[-2]=='0' for x in fixture)
 print('verified',hashlib.sha256(path.read_bytes()).hexdigest())
if out:
 unknown=0
 for t in ('0','2160000'):
  fn=t+'-coverage.csv'
  assert (frozen/fn).read_bytes()==(Path('lazy')/fn).read_bytes()
  unknown+=sum(x['old_L']=='Infinity' and x['status']=='Unknown' and float(x['continuous_lower'])==0 for x in csv.DictReader(open(frozen/fn)))
 assert unknown==649
 print('unknown',unknown)
 with open('validation.csv','w',newline='') as f:
  w=csv.writer(f);w.writerow('case rank sequence final replay moon'.split());w.writerows(out)
