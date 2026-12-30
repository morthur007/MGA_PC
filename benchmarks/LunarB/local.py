import os,subprocess,sys
from pathlib import Path
from run_config import scenarios
folder=Path(sys.argv[1]);folder.mkdir(exist_ok=True)
for n,args in scenarios.items():
 src=Path("../LunarAudit/E1",n+".full")
 cmd="local "+args.rsplit(" ",1)[0]+" "+str(src)
 with (folder/(n+".full")).open("wb") as f:
  subprocess.run([sys.executable,"mono.py",sys.argv[2]],input=(cmd+"\n").encode(),stdout=f,check=True)
 print(n,[x for x in (folder/(n+".full")).read_text().splitlines() if x.startswith(("TIME","BEST"))][-2:][0][:90],flush=True)
