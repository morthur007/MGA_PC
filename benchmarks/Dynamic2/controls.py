import sys,os,subprocess
from pathlib import Path
cases=dict(j0="Jool 0 stock",j100="Jool 2160000 stock",moho="Moho 0 stock",duna="Duna 0 stock",opm="Neidon 0 opm",j200="Jool 4320000 stock")
def run(exe,action,case,path,**kwargs):
 p=Path(path);p.parent.mkdir(exist_ok=True,parents=True)
 if p.exists() and "END " in p.read_text(encoding="utf-8-sig"):return
 with p.open("wb") as f:subprocess.run([sys.executable,"mono.py",exe+"/Flight.exe"],input=(action+" "+cases[case]+"\n").encode(),stdout=f,env=dict(os.environ,**kwargs),check=True)
 print(p,flush=True)
if __name__=="__main__":
 for n in cases:run("baseline","current",n,"current/"+n+".log")
 run("baseline","current","j200","prior10/j200.log")
 run("../Dynamic/build","dynamic","j200","old/j200.log")
