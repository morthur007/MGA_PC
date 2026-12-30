import csv,statistics as st
from pathlib import Path
from run_config import scenarios
for n in scenarios:
 for d in ["audit0","audit1"]:
  a=[r for r in csv.DictReader(open(d+"/audit.csv")) if r["case"]==n]
  print(n,d,[(k,round(sum(float(r[k]) for r in a),2)) for k in ["pointLambert","soiLambert","moonLambert","pointMs","preMs","moonMs"]])
  if d=="audit0":
   print([(r["order"],r["level"],r["dims"],round(float(r["top5gain"]),4)) for r in a if float(r["top5gain"])>0])
 for d in ["phase","dates","both"]:
  z=[l.split() for l in Path(d,n+".full").read_text().splitlines() if l.startswith("BEST ")][0]
  old=Path("frozen",n+".top").read_text().splitlines()[0].split()
  print(d,n,z[11],[round(float(x)-float(y),4) for x,y in zip(z[14].split(","),old[14].split(","))])
