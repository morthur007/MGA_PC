from pathlib import Path
import csv,subprocess,sys
from run_config import scenarios
def rows(name):
 return [s.split() for s in Path(name).read_text(encoding='utf-8-sig').replace('\ufeff','').splitlines() if s.strip()]
def conv(name):
 a=name.split('-')
 return all(b!=c for b,c in zip(a,a[1:]))
summary=[]
for name,cmd in scenarios.items():
 target,t,system,_=cmd.split()
 old=Path('../Corredor')/(target+'-'+t+'.txt')
 ref=sorted(float(x[11]) for x in rows(old) if x[0]=='BEST')
 if target=='Jool':
  with open('../LegDP/renew/'+t+'-best.csv') as f:
   renew=sorted(float(x['J']) for x in csv.DictReader(f) if conv(x['route']))
 else:renew=sorted(float(x[2]) for x in rows('../Corredor/neidongold.txt') if x[0]=='B')
 bounds=[min(a,b) for a,b in zip(ref,renew)][:5]
 best=[x for x in rows(name+'.full') if x[0]=='BEST']
 first=best[:5]
 improved=best[-1]
 assert first[0][1]==improved[1] and float(improved[11])<=float(first[0][11])
 final=[improved]+first[1:]
 path=Path(name+'.top')
 path.write_text(''.join(' '.join(x)+'\n' for x in final))
 data=subprocess.run([sys.executable,'mono.py','out/Flight.exe'],input=f'repeat {target} {t} {system} {path}\n'.encode(),stdout=subprocess.PIPE,check=True).stdout.decode().replace('\ufeff','')
 Path(name+'.replay').write_text(data,newline='\n')
 checks=[x for x in rows(name+'.replay') if x[0]=='REPLAY']
 assert len(checks)==len(final)==len(bounds)==5
 for i,(orig,result,replay,bound) in enumerate(zip(first,final,checks,bounds)):
  j=float(result[11]);err=abs(float(replay[11])-j)
  assert err<=1e-5 and replay[1]==result[1]
  summary.append([name,i+1,result[1],bound,orig[11],j,j-bound,result[12],err,j<=bound+1e-5])
 print(name,[(round(x[-4],4),x[-2]) for x in summary[-5:]])
with open('ranking.csv','w',newline='') as f:
 w=csv.writer(f);w.writerow('case position sequence reference grid final delta moon replay_error passed'.split());w.writerows(summary)
