from pathlib import Path
import os,sys,subprocess
from run_config import scenarios
for mode in sys.argv[1:]:
 detail=mode=='detail'
 folder=Path(mode);folder.mkdir(exist_ok=True)
 for n,args in scenarios.items():
  path=folder/(n+'.full')
  if path.exists() and "TIME total" in path.read_text(encoding="utf-8-sig"):continue
  with path.open('wb') as out:
   subprocess.run([sys.executable,'mono.py',os.getenv('EXE','out/Flight.exe')],input=f'full {args}\n'.encode(),env=dict(os.environ,CASCADE='A' if detail else mode[0],DETAIL=str(int(detail))),stdout=out,check=True)
  lines=path.read_text(encoding='utf-8-sig').replace('\ufeff','').splitlines()
  best=[x for x in lines if x.startswith('BEST ')]
  assert all(float(a.split()[11])<=float(b.split()[11]) for a,b in zip([best[-1]]+best[1:5],Path('frozen',n+'.top').read_text().splitlines())),(mode,n)
  print(mode,n,[x for x in lines if x.startswith(('TIME total','LUNAR'))],flush=True)
