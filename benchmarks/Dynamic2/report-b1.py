from pathlib import Path
import csv,collections,json,difflib
from zipfile import ZipFile,ZIP_DEFLATED
base=Path("b1")
cases=["j0","j100","j200","moho","opm","Probe","Karen","EveSync"]
rows=[]
metrics={}
for line in (base/"profile.log").read_text(encoding="utf16" if (base/"profile.log").read_bytes()[:2]==bytes([255,254]) else "utf8").splitlines():
 if line.startswith("RESULT "):
  _,name,method,count,passed,best,ms,alloc,rss,*reasons=line.split()
  metrics[name,method]=[count,passed,ms,alloc,rss," ".join(reasons)]
allB=[]
for name in cases:
 data=list(csv.DictReader((base/(name+".csv")).open()))
 sub={k:[x for x in data if x["method"]==k and x["feedbackStatus"]=="ok"] for k in ["base","extra","A","B","C"]}
 assert all(sub.values())
 chosen={k:min(a,key=lambda x:float(x["total"])) for k,a in sub.items()}
 allB+=sub["B"]
 cost={k:float(a["total"]) for k,a in chosen.items()}
 print(name,[round(v,3) for v in cost.values()],metrics[name,"B"][:3])
 for k,r in chosen.items():
  vals=metrics[name,k]
  rows.append(dict(case=name,**r,net_vs_parent=cost["base"]-cost[k],net_vs_extra=cost["extra"]-cost[k],closes=vals[0],passed=len(sub[k]),phase_ms=vals[2],bytes=vals[3],working_set_delta=vals[4],rejects=vals[5]))
with (base/"summary.csv").open("w",newline="") as f:
 w=csv.DictWriter(f,list(rows[0]))
 w.writeheader()
 w.writerows(rows)
print("B",len(allB),sum(int(metrics[n,"B"][0]) for n in cases),collections.Counter(r["rank"] for r in allB))
for k in ["cond","feedbackMaxEntryM","feedbackMaxPeM","splitMaxM","feedbackMaxDt","feedbackMaxDv"]:
 print(k,max(float(r[k]) for r in allB))
print("reject",collections.Counter(r["reason"] for f in base.glob("reject*.csv") for r in csv.DictReader(f.open())))
print("branch",collections.Counter((r["cw"],r["revs"])for r in allB))
print("opm",[(k,v)for r in rows if r['case']=='opm' and r['method']=='B' for k,v in r.items() if k in ('dv','feedbackMaxEntryM','feedbackMaxPeM','period1','period2','u','v','delta','dE')])
# Cumulative patch against dev. The experimental directory itself is untracked.
patch=[]
for folder in ("MGA_PC.Core","MGA_PC.KSP","MGA_PC.Tests"):
 for p in sorted(Path(folder).rglob("*")):
  if p.suffix not in (".cs",".csproj") or set(p.parts)&{"bin","obj"}:continue
  ref=Path("../..")/p
  old=ref.read_text(encoding="utf8").splitlines(True) if ref.exists() else []
  new=p.read_text(encoding="utf8").splitlines(True)
  for l in difflib.unified_diff(old,new,"a/"+p.as_posix() if ref.exists() else "/dev/null","b/"+p.as_posix()):
   patch.append(l if l.endswith("\n") else l+"\n\\ No newline at end of file\n")
(base/"dev.diff").write_bytes("".join(patch).encode())
with ZipFile(base/"B1-evidencias.zip","w",ZIP_DEFLATED) as z:
 for p in [*base.glob("*.csv"),*base.glob("*.json"),*base.glob("*.log"),base/"dev.diff",Path("B1-TESTE.md"),Path("B1.md"),Path("report-b1.py"),Path("pack-b1.py")]:
  if p.exists():z.write(p)
