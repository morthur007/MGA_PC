import os,subprocess,sys,pathlib
from pathlib import Path
jobs=[]
for case,cat in [('Jool','stock'),('Neidon','opm')]:
 mode=sys.argv[1]
 f=open(f'mix/{mode}-{case}.log','wb')
 p=subprocess.Popen([sys.executable,'mono.py',f'mix/bin{int(mode)}/Flight.exe'],stdin=subprocess.PIPE,stdout=f,stderr=subprocess.STDOUT)
 p.stdin.write(f'mix {case} 0 {cat} 6 {mode} 300\n'.encode());p.stdin.close()
 jobs.append(p)
for p in jobs:print(p.wait(),flush=True)
