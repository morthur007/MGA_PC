from pathlib import Path
import subprocess,sys
from run_config import scenarios
for n,args in scenarios.items():
 path=Path(n+'.full')
 with path.open('wb') as out:
  subprocess.run([sys.executable,'mono.py','out/Flight.exe'],input=('full '+args+'\n').encode(),stdout=out,check=True)
 data=path.read_text(encoding='utf-8-sig').replace('\ufeff','')
 path.write_text(data,newline='\n')
 assert 'coveredMargin=True' in data
 print(n,*[s for s in data.splitlines() if s.startswith(('TIME','END','QUEUE'))],sep='\n',flush=True)
