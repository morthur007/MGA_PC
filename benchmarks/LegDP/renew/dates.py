from pathlib import Path
import subprocess,sys,os
os.chdir(Path(__file__).resolve().parents[1])
for t in [0,2160000]:
 def read(h,s=''):
  raw=subprocess.check_output([sys.executable,'mono.py','bin/Release/net472/Flight.exe'],input=f'dates Jool {t} stock {h}{s}\n',text=True,encoding='utf8')
  return [r for r in raw.splitlines() if r.startswith('SEED ')]
 seeds=read(120000000)
 original={x.split()[1]:float(x.split()[2]) for x in Path(f'grid-Jool-{t}.txt').read_text().splitlines() if x.startswith('L ')}
 assert all(float(x.split()[3])>=original[x.split()[1]] for x in seeds)
 for n in Path(f'renew/{t}.lst').read_text().splitlines():
  if n not in {r.split()[1] for r in seeds}:seeds.extend(read(240000000,' '+n))
  assert any(r.split()[1]==n for r in seeds),n
 Path(f'renew/{t}.seeds').write_text('\n'.join(seeds)+'\n')
 print(t,len(seeds),flush=True)
