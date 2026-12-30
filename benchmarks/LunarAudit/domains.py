import subprocess,sys
from pathlib import Path
out=[]
for key in ['all','short','no-repeat','3','omit-Plock','omit-Urlum','once-Plock','first-Plock','omit-Sarnus','omit-Jool']:
 data=subprocess.check_output([sys.executable,'mono.py',sys.argv[1]],input=f'count Neidon 0 opm {key}\n'.encode()).decode()
 r=key+' '+' '.join(x for x in data.splitlines() if x.startswith(('DOMAINS','LIVE')))
 print(r,flush=True)
 out.append(r)
Path('domains.txt').write_text('\n'.join(out)+'\n')
