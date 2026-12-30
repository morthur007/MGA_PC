from pathlib import Path
from collections import Counter
for f in sorted(Path(".").glob("*.alloc")):
 a=Counter();names={}
 for l in f.read_text(encoding="utf-8-sig").splitlines():
  x=l.split()
  if not x:continue
  if x[0]=="ALLOC":a[int(x[1]),x[2]]+=int(x[-1])
  if x[0]=="MOONTAG":names[int(x[1])]=x[2]
 for k,n in names.items():
  calls=sum(int(l.split()[3]) for l in Path("C1",f.stem+".full").read_text().splitlines() if l.startswith("METER ") and l.split()[2]==n and "replay" not in l)
  total=sum(v for (t,b),v in a.items() if t==k)
  print(f,n,total,calls,round(total/calls,1))
 if f.stem=="neidon":
  for t in range(1,5):
   print(t,round(sum(v for (tag,b),v in a.items() if tag==t)/2**20,2),[(b,round(v/2**20,2)) for (tag,b),v in a.most_common() if tag==t and v>1e6])
