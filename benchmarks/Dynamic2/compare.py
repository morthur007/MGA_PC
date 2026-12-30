from controls import cases
import csv,json,hashlib
from pathlib import Path
def save(n,keys,data):
 with open(n+".csv","w",encoding="utf8",newline="") as f:
  w=csv.writer(f);w.writerow(keys.split());w.writerows(data)
def read(p):return [l.split() for l in Path(p).read_text(encoding="utf-8-sig").splitlines() if l]
def top(d):return sorted(d.values())[:5]
def meets(a,b):return len(a)>=len(b) and all(x<=y+1e-8 for x,y in zip(a,b))
def lines(raw,name):return [l for l in raw if l[0]==name]
def curve(raw,goal):
 d={};prev=[];points=[];hit=None
 for _,t,p,k,j,v,m in lines(raw,"H"):
  assert d.get(k,float('inf'))>=float(j)
  d[k]=float(j);r=top(d)
  if r!=prev:points.append([float(t),r]);prev=r
  if hit is None and meets(r,goal):hit=float(t)
 end=float(lines(raw,'TOTAL')[0][1])
 points.append([end,prev])
 return points,hit
def at(data,t):return next((r for u,r in reversed(data) if u<=t),[])
def fingerprint(raw):
 return hashlib.sha256(str(lines(raw,"FINAL")).encode()).hexdigest()
report={};summary=[];cuts=[];first=[];perf=[];scales=[]
for n in cases:
 path=Path("dynamic",n+".log")
 if not path.exists():continue
 a=read(path)
 if not a or a[-1][0]!="END":continue
 item={};report[n]=item
 for folder in ("current","prior10"):
  r=read(folder+"/"+n+".log")
  item[folder]=[float(next(x[6:] for x in r[1] if x.startswith("total=")))/1000,sorted(float(l[2]) for l in r if l[0] in ("B","G"))[:5]]
 goal=item["current"][1]
 for folder in ("old","dynamic"):
  r=a if folder=="dynamic" else read("old/"+n+".log")
  item[folder],hit=curve(r,goal)
  item[folder+"Hit"]=hit
  A=float(lines(r,"P")[1][1]);item[folder+"A"]=A
  z=item[folder][-1][1];initial=at(item[folder],A)
  summary.append([n,folder,A,hit,item[folder][-1][0],meets(initial,goal),meets(initial,item["prior10"][1]),meets(z,goal),*z])
 for folder in ("current","prior10","old","dynamic"):
  data=item[folder] if folder in ("old","dynamic") else [item[folder]]
  for label,t in [("final",data[-1][0])]+([("A",item[folder+"A"])]+[(str(t),t) for t in (10,30,60,120,300)] if len(data)>1 else []):
   for pos,j in enumerate(at(data,t)):cuts.append([n,folder,label,t,pos+1,j,j-z[pos]])
 assert len(lines(a,"FIRST"))<=16
 for i,l in enumerate(lines(a,'FIRST')):first.append([n,i+1,l[1],lines(a,'WORK')[0][1]])
 perf.append([n,*lines(a,'TOTAL')[0][1:],*lines(a,'READ')[0][1:],fingerprint(a)])
 if n!='j0':continue
 for p in [path]+sorted(Path('scale').glob('*.log')):
  r=read(p)
  if not r or r[-1][0]!='END' or p.stem=='8':continue
  env=lines(r,'ENV')[0];elapsed,cpu=map(float,lines(r,'TOTAL')[0][1:3]);events=lines(r,'H')
  scales.append([int(env[4]),env[5],elapsed,cpu,cpu/elapsed,100*cpu/elapsed/int(env[2]),(int(r[-1][1])-int(r[0][2]))/2**20,events[0][1],curve(r,goal)[1],fingerprint(r)==fingerprint(a),*lines(r,'READ')[0][2:]])
one=next((r[2] for r in scales if r[0]==1),None)
save("scale","workers belowNormal seconds CPU_s cores CPU_pct peakMiB first productTop5 identical managedStart managedEnd speedup efficiency", [r+([one/r[2],one/r[2]/r[0]] if one else [None,None]) for r in sorted(scales)])
save("comparison","case variant A productTop5 total passA passPriorA passFinal J1 J2 J3 J4 J5",summary)
save("cuts","case variant mark seconds position cost deltaToRevisedFinal",cuts)
save("first16","case rank path phase",first)
save("poll","case total cpu samples avgMs worstMs routes readWorstMs managedStart managedEnd hash",perf)
Path("comparison.html").write_text(Path("plot.html").read_text(encoding="utf8").replace("INJECT_JSON",json.dumps(report)),encoding="utf8")
