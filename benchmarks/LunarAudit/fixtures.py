from pathlib import Path
import subprocess,sys
from run_config import scenarios
for n,args in scenarios.items():
 target,t,system,_=args.split()
 cmd=f'tiny {target} {t} {system} Infinity 1 ../Corredor/{target}-{t}.txt'
 r=subprocess.run([sys.executable,'mono.py',sys.argv[1]],input=(cmd+'\n').encode(),stdout=subprocess.PIPE,check=True)
 data=r.stdout.decode().replace('\ufeff','')
 Path('lazy',n+'.fixture').write_text(data,newline='\n')
 print(n,*[x for x in data.splitlines() if x.startswith(('FIXTURE','BRUTE','GridSearch','QUEUE'))],sep='\n',flush=True)
