from pathlib import Path
import sys,os,subprocess
os.chdir(Path(__file__).parent)
for mode in sys.argv[1:]:
 for name in ['Opm','Jool','Moho','Duna']:
  for dt in ([0] if name=='Opm' else [0,2160000]):
   path=Path(f'{mode}-{name}-{dt}.txt')
   print(path,flush=True)
   line=f"{mode} {'Jool' if name=='Opm' else name} {dt} {'opm' if name=='Opm' else 'stock'}"
   horizon=120000000
   while True:
    with path.open('w') as file:
     subprocess.run([sys.executable,'mono.py','bin/Release/net472/Flight.exe'],input=line+' '+str(horizon)+'\n',text=True,stdout=file,check=True)
    if mode!='grid': break
    top=[float(x.split()[3]) for x in path.read_text().splitlines() if x.startswith('L ')][:5]
    assert len(top)==5
    if max(top)<=.9*horizon:break
    path.with_suffix('.'+str(horizon)+'.log').write_bytes(path.read_bytes())
    horizon*=2
    print('Doubling horizon',horizon,flush=True)
