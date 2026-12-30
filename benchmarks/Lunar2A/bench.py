import os,sys,subprocess
from pathlib import Path
from run_config import scenarios
folder=Path(sys.argv[1]);folder.mkdir(exist_ok=True)
for n in sys.argv[2:] or scenarios:
 path=folder/(n+'.full')
 with path.open('wb') as out:
  subprocess.run([sys.executable,'mono.py',os.getenv('EXE','out/Flight.exe')],input=('full '+scenarios[n]+'\n').encode(),stdout=out,check=True)
 data=path.read_text(encoding='utf-8-sig').replace('\ufeff','')
 path.write_text(data,newline='\n')
 assert 'coveredMargin=True' in data
 print(n,*[s for s in data.splitlines() if s.startswith(('TIME total','CASCADE','END'))],sep='\n',flush=True)
