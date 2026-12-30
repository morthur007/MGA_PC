import csv,statistics as st
from pathlib import Path
from run_config import scenarios
for n in scenarios:
 for parent in [Path("../LunarAudit"), Path(".")]:
  a=[]
  for d in sorted(parent.glob("E[1-5]")):
   f=d/(n+".full")
   if not f.exists():continue
   lines=f.read_text().splitlines()
   if not any(s.startswith("TIME total") for s in lines):continue
   def val(prefix):return float(next(s for s in lines if s.startswith(prefix)).split()[-1].split("=")[-1])
   lunar=val("LUNAR ")-val("TIME queue=")
   a.append([lunar,val("TIME local"),val("TIME total")-val("TIME local"),val("TIME total")])
  if a:print(n,parent,len(a),*[round(st.median(x),3) for x in zip(*a)],"worst",max(x[-1] for x in a))
