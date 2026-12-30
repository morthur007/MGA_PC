from pathlib import Path
import os,subprocess,sys
cases=dict(j0="Jool 0 stock",j100="Jool 2160000 stock",moho="Moho 0 stock",duna="Duna 0 stock",opm="Neidon 0 opm")
for mode in sys.argv[1:]:
 d=Path(mode);d.mkdir(exist_ok=True)
 for name,case in cases.items():
  p=d/(name+".log")
  if p.exists() and "END " in p.read_text(encoding="utf-8-sig"):continue
  with p.open("wb") as f:
   subprocess.run([sys.executable,"mono.py",("original" if mode=="current" else "build")+"/Flight.exe"],input=(mode+" "+case+"\n").encode(),stdout=f,check=True)
  print(mode,name,p.read_text().splitlines()[-1],flush=True)
