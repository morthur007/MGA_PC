import subprocess,sys
from pathlib import Path
for n,cmd in [('incident','incident Jool 2160000 stock'),('j0','zero Jool 0 stock 120000000 2620.1494223112495'),('j100','zero Jool 2160000 stock 120000000 2673.7722170083312'),('neidon','zero Neidon 0 opm 500000000 2964.8450377891413')]:
    r=subprocess.run([sys.executable,'mono.py','out/Flight.exe'],input=(cmd+'\n').encode(),stdout=subprocess.PIPE,check=True)
    data=r.stdout.decode().replace('\ufeff','')
    Path(n+'.zero').write_text(data,newline='\n')
    print(data,flush=True)
