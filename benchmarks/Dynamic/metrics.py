import csv,re,statistics,sys
from pathlib import Path
from collections import defaultdict
mode=sys.argv[1] if len(sys.argv)>1 else "dynamic"
dest=Path(mode)
def read(f):return [x.split() for x in f.read_text(encoding="utf-8-sig").splitlines() if x.strip()]
def save(name,keys,rows):
 with (dest/name).open("w",newline="",encoding="utf-8") as f:
  w=csv.writer(f);w.writerow(keys.split());w.writerows(rows)
stats=[];trace=[];ranked=[];times=[];proof=[]
for f in sorted(dest.glob("*.log")):
 n=f.stem;raw=read(f)
 if not raw or raw[-1][0]!="END":continue
 baseline=read(Path("current",f.name))
 initial={x[1]:float(x[2]) for x in baseline if x[0]=="B"}
 old={x[1]:float(x[2]) for x in baseline if x[0] in ("B","G")}
 total=float(next(x for x in baseline[1] if x.startswith("total=")).split("=")[1])/1000
 events=[x for x in raw if x[0]=="H"]
 best={};versions={};first={};marks={};at={}
 def rank(d):return sorted(d,key=lambda x:(d[x],x))[:5]
 def meets(d,ref):
  return len(d)>=5 and all(d[x]<=ref[y]+1e-8 for x,y in zip(rank(d),rank(ref)))
 def record(name,values):
  for i,key in enumerate(rank(values),1):ranked.append([n,name,i,key,values[key]])
 record("today",old)
 phases=[x for x in raw if x[0]=="P"]
 result=next(x for x in raw if x[0]=="TOTAL")
 duration,cpu,frames,mean,peak,count=map(float,result[1:])
 for i,(_,start,label,size,returns) in enumerate(phases):
  end=float(phases[i+1][1]) if i+1<len(phases) else duration
  times.append([n,label,start,end,float(end)-float(start),size,returns])
 for i,(_,t,phase,key,cost,v,moon) in enumerate(events):
  t=float(t);cost=float(cost)
  assert best.get(key,float("inf"))>=cost
  prev=best.get(key);best[key]=cost;versions[key]=v
  first.setdefault(key,t)
  trace.append([n,t,phase,key,v,moon,prev,cost,min(best.values())])
  if len(best)>=5:marks.setdefault("five",t)
  if "conventional" not in marks and all(best.get(k,float("inf"))<=c+1e-8 for k,c in initial.items()):marks["conventional"]=t
  if "conv5" not in marks and meets(best,initial):marks["conv5"]=t
  if "top" not in marks and meets(best,old):marks["top"]=t
  if "all" not in marks and all(best.get(k,float("inf"))<=c+1e-8 for k,c in old.items()):marks["all"]=t
  if i==len(events)-1 or events[i+1][2]!=phase:
   record("end"+phase,best)
 assert len(best)==count
 winner=rank(best)[0];final=best[winner]
 for k in (100,50,20,10,1,0):
  marks[k]=next(float(e[1]) for e in events if float(e[4])<=final+k)
 for t in (10,30,60,120,300):
  d={e[3]:float(e[4]) for e in events if float(e[1])<=t}
  record(t,d)
 record("final",best)
 missed=[k for k in old if old[k]+1e-8<best.get(k,float("inf"))]
 for k in sorted(old):proof.append([n,k,old[k],best.get(k),versions.get(k),k in missed])
 peakMB=(int(raw[-1][1])-int(raw[0][2]))/2**20
 stats.append([n,total,duration,int(count),events[0][1],marks.get("five"),marks.get("conv5"),marks.get("conventional"),marks.get("top"),marks.get("all"),winner,first[winner],*[marks[x] for x in (100,50,20,10,1,0)],final,meets(best,old),len(missed),peakMB,cpu,cpu/duration,mean,peak])
 print(n,round(duration,1),winner,round(final,3),marks.get("top"),len(missed))
save("results.csv","case stockSeconds total routes first five conventionalTop5 allConventional productTop5 allProduct winner firstWinner within100 within50 within20 within10 within1 optimal best pass5 missed peakMiB cpuSeconds cores pollMeanMs pollMaxMs",stats)
save("history.csv","case seconds phase sequence version moon previous cost globalBest",trace)
save("rank.csv","case seconds rank sequence dv",ranked)
save("phases.csv","case phase start end seconds sequences resonant",times)
save("compare.csv","case sequence old new version worse",proof)
