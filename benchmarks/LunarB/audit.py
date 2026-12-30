import csv,math,sys
from pathlib import Path
from collections import Counter
from run_config import scenarios
folder=Path(sys.argv[1]);out=[]
for n,count in zip(scenarios,[373,366,2501]):
 def rows(f):return [x.split() for x in Path(f,n+".full").read_text(encoding="utf-8-sig").splitlines() if x.strip()]
 result=rows(folder)
 base=[x for x in rows("../Lunar2A/base") if x[0]=="TEST"]
 tests=[x for x in result if x[0]=="TEST"]
 assert tests==base,(n,len(tests),len(base))
 idx=0;level=None;trials=0;stats=Counter()
 for x in result:
  if x[0]=="CENTER":inter=float(x[1])
  if x[0]=="REPLAY":best=float(x[11]);win=x;prevraw=float(x[10])
  if x[0]=="META":
   if level!=x[1]:level=x[1];origin=win;cost=best;prefix=inter
   meta=x
  if x[0]!="TEST":continue
  trials+=1
  if x[13]!="Success":continue
  idx+=1
  dims=[str(i) for i,(a,b) in enumerate(zip(origin[14].split(","),x[14].split(","))) if a!=b]
  j=float(x[11]);p=float(meta[3]);di=p-prefix;dj=j-cost;dl=dj-di
  prev=best;beforeRaw=prevraw
  if j<best:
   best=j;win=x;inter=p;last=idx
   stats["improved"]+=1;stats["dims"+str(len(dims))]+=1
   stats["rawWorse"]+=float(x[10])>=float(origin[10])
   stats["pointWorse"]+=float(x[9])>=float(origin[9])
   stats["prefixWorse"]+=di>0
   stats["reversed"]+=float(x[10])>=float(prevraw)
  else:pass
  if j<prev:prevraw=float(x[10])
  stats["I"+("+" if di>0 else "-")+"A"+("+" if dl>0 else "-")]+=1
  out.append(dict(case=n,order=idx,trial=trials,route=x[1],center=origin[14],level=level,id=meta[2],dims="|".join(dims),seed=x[14],originJ=cost,point=x[9],soi=x[10],prefix=p,moon=x[12],J=j,deltaInter=di,capture=j-p,deltaSOI=float(x[10])-float(origin[10]),deltaSaving=(float(x[10])-j)-(float(origin[10])-cost),deltaArrival=dl,deltaJ=dj,before=prev,incumbent=best,top5gain=prev-best,rawInversion=int(j<prev and float(x[10])>=beforeRaw),preMs=meta[4],pointMs=meta[5],moonMs=meta[6],pointLambert=meta[7],soiLambert=int(meta[8])-int(meta[7]),moonLambert=meta[9],lambertMs=meta[10]))
 assert idx==count
 print(n,idx,last,idx-last,best,stats)
with (folder/"audit.csv").open("w",newline="") as f:
 w=csv.DictWriter(f,fieldnames=list(out[0]));w.writeheader();w.writerows(out)
