import subprocess,sys,os
from pathlib import Path
os.chdir(Path(__file__).parent)
def check(cmd):
 out=subprocess.check_output([sys.executable,'mono.py','bin/Release/net472/Flight.exe'],input=cmd+'\n',text=True,encoding='utf8')
 print(cmd,flush=True)
 for line in out.splitlines():
  if line.lstrip('\ufeff').startswith(('L ','ORIGINAL')):print(line.lstrip('\ufeff'),flush=True)
for epoch in [0,2160000]:
 check(f"original Duna {epoch} stock Kerbin-Jool-Eeloo-Jool-Duna")
check("original Jool 0 stock Kerbin-Duna-Eeloo-Dres-Jool")
for name,system,route,horizons in [
 ('Jool','stock','Kerbin-Duna-Eeloo-Dres-Jool',[120,240,480]),
 ('Duna','stock','Kerbin-Jool-Eeloo-Jool-Duna',[120]),
 ('Duna','stock','Kerbin-Jool-Jool-Duna',[120,240]),
 ('Jool','opm','Kerbin-Neidon-Sarnus-Sarnus-Jool',[960,1920]),
 ('Jool','opm','Kerbin-Sarnus-Sarnus-Plock-Sarnus-Jool',[960,1920])]:
 for h in horizons:
  for deg in (1,5,180):
   check(f'inspect {name} 0 {system} {h*1000000} {route} {deg}')
