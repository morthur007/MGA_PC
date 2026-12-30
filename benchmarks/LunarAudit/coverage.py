from pathlib import Path
import subprocess,sys,csv,collections
for t in (0,2160000):
 raw=subprocess.run([sys.executable,'mono.py',sys.argv[1]],input=f'coverage Jool {t} stock\n'.encode(),stdout=subprocess.PIPE,check=True)
 rows=[x.split()[1:] for x in raw.stdout.decode().replace('\ufeff','').splitlines() if x.startswith('CLASS ')]
 old=[x for x in rows if x[2]=='Infinity']
 assert len(rows)==1211 and len(old)==(320 if t else 330)
 assert all(x[8]!='Feasible' or float(x[10])<float('inf') for x in rows)
 print(t,collections.Counter((x[3],x[9]) for x in old))
 with open(f'lazy/{t}-coverage.csv','w',newline='') as f:
  w=csv.writer(f);w.writerow('date sequence old_L type min_duration max_duration old_mask new_mask status evidence continuous_lower'.split());w.writerows(rows)
