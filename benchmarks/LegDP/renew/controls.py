from pathlib import Path
import subprocess,sys,os
os.chdir(Path(__file__).resolve().parents[1])
for arg in sys.argv[1:]:
 t,mode=arg.split('/')
 def call(*args):
  subprocess.run([sys.executable,*args],check=True)
 call("renew/report.py",t)
 out=Path('renew')/(t+('.live' if mode=='current' else '.baseline' if mode=='baseline' else '.controls'))
 with out.open('w') as f:
  subprocess.run([sys.executable,'mono.py','bin/Release/net472/Flight.exe'],input=f'{mode} Jool {t} stock\n',text=True,stdout=f,check=True)
 call("renew/report.py",t)
 print(out,flush=True)
