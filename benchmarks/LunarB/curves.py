import csv,math
from pathlib import Path
from run_config import scenarios
svg=['<svg xmlns="http://www.w3.org/2000/svg" width="890" height="600" style="font:14px Arial;background:white"><rect width="100%" height="100%" fill="white"/>']
for k,(n,title) in enumerate(zip(scenarios,["Jool","Jool +100 d","Neidon"])):
 a=[x for x in csv.DictReader(open("audit0/audit.csv")) if x["case"]==n]
 y=42+k*185
 cost=float(a[0]["before"])
 end=float(a[-1]["incumbent"])
 svg.append(f'<text x="25" y="{y-15}" font-weight="bold">{title}    {cost:.4f} → {end:.4f} m/s</text>')
 path=f'M 95 {y}'
 for v in (cost,end):
  h=y+110*(cost-v)/(cost-end)
  svg.append(f'<text x="18" y="{h+5}">{v:.2f}</text><path stroke="#d3dbe3" d="M95 {h} H850"/>')
 for i,r in enumerate(a,1):
  x=95+755*i/len(a)
  if i==1 or a[i-2]["level"]!=r["level"]:
   svg.append(f'<path stroke="#d3dbe3" d="M{x} {y} v110"/><text x="{x}" y="{y+131}">{i}</text>')
  path+=f' H{x:.2f} V{y+110*(cost-float(r["incumbent"]))/(cost-end):.2f}'
 svg.append(f'<path fill="none" stroke="#176d87" stroke-width="2.5" d="{path}"/><text x="840" y="{y+131}">{len(a)}</text>')
svg.append('<text x="370" y="591">Avaliação lunar na ordem original</text></svg>')
Path("convergencia.svg").write_text("".join(svg),encoding="utf8")
for n in scenarios:
 for folder in ("audit0","audit1","order","phase","dates","both"):
  f=Path(folder,n+".full")
  if not f.exists():continue
  lines=[x.split() for x in f.read_text(encoding="utf-8-sig").splitlines() if x.strip()]
  vals=[x for x in lines if x[0]=="TEST"]
  win=[x for x in lines if x[0]=="BEST"]
  if not win:continue
  root=[x.split() for x in Path("audit0",n+".full").read_text().splitlines() if x.startswith("TEST ")]
  threshold=float(next(x[11] for x in lines if x[0]=="REPLAY"))
  for x,y in zip(root,vals):
   assert x[14:]==y[14:] and x[:11]==y[:11]
   if y[11]!=x[11]:
    assert float(x[11])>float(win[-1][11]) and float(y[11])>float(win[-1][11])
  print(n,folder,sum(x[13]=="Success" for x in vals),win[-1][11],sum(int(x[7]) for x in lines if x[0]=="META"),len(vals))
