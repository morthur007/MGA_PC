import os
from pathlib import Path
os.chdir(Path(__file__).resolve().parents[1])
for t in (0,2160000):
 j=sorted((float(x.split()[2]),x.split()[1]) for x in Path(f'reference/Jool {t}.txt').read_text().splitlines() if x.startswith(('G ','B ')))
 l=[x.split()[1] for x in Path(f'grid-Jool-{t}.txt').read_text().splitlines() if x.startswith('L ')]
 old=dict((n,v) for v,n in j)
 for x in Path(f'renew/{t}.prior').read_text().splitlines():
  f=x.split()
  old[f[1]]=min(old.get(f[1],1e10),float(f[2]))
 names=sorted({n for _,n in j[:30]}|set(l[:30])|set(sorted(old,key=old.get)[:30]))
 Path(f'renew/{t}.lst').write_text(''.join(n+'\n' for n in names))
