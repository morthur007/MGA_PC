import sys,os,subprocess
from pathlib import Path
from run_config import scenarios
for n,args in scenarios.items():
 r=subprocess.run([sys.executable,'mono.py',sys.argv[1]],input=f'full {args}\n'.encode(),env=dict(os.environ,ALLOC='1',CASCADE='A'),stdout=subprocess.PIPE,check=True)
 lines=r.stdout.decode().replace('\ufeff','').splitlines()
 best=[x for x in lines if x.startswith('BEST ')]
 assert [best[-1]]+best[1:5]==Path('frozen',n+'.top').read_text().splitlines()
 Path(n+'.alloc').write_text('\n'.join(x for x in lines if x.startswith(('ALLOC','MOONTAG','METER','FRONT','HEAP')))+'\n',newline='\n')
 print(n,len(lines),flush=True)
