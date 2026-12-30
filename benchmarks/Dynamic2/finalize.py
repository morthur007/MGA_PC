import csv,statistics,zipfile
from pathlib import Path
def rows(p):
 with open(p+'.csv',encoding='utf8') as f:return list(csv.DictReader(f))
scale=[r for r in rows("scale") if r["belowNormal"]=="False"]
assert all(r['identical']=='True' for r in rows("scale"))
assert len(scale)==6
m,b=statistics.linear_regression([int(r['workers']) for r in scale],[float(r['peakMiB']) for r in scale])
out=["# Resumo das medições finais","",f"Em Jool a regressão linear do pico incremental nos seis níveis de concorrência estima {b:.2f} MiB de custo fixo e {m:.3f} MiB por trabalhador. É uma estimativa do processo com ruído de GC e runtime. Não é uma atribuição exata de buffers.","","|Trabalhadores|Tempo (s)|Ganho|Eficiência|CPU média|Pico incremental MiB|Primeira (s)|Top 5 do produto (s)|","|---|---|---|---|---|---|---|---|"]
for r in scale:
 out.append("|"+r["workers"]+"|"+"|".join(f"{float(r[k])*factor:.2f}" for k,factor in [("seconds",1),("speedup",1),("efficiency",100),("CPU_pct",1),("peakMiB",1),("first",1),("productTop5",1)])+"|")
out+=["","|Cenário|Fim A em s|Final em s|Pico MiB|Top 5 aos 10 s em m/s|Top 5 final em m/s|","|---|---|---|---|---|---|"]
for r in rows("comparison"):
 if r["variant"]!="dynamic":continue
 n=r["case"]
 assert r["passA"]==r["passPriorA"]==r["passFinal"]=="True"
 peak=next(x['peakMiB'] for x in rows("dynamic/results") if x['case']==n)
 def top(mark):return " / ".join("%.2f"%float(x["cost"]) for x in rows("cuts") if x["case"]==n and x["variant"]=="dynamic" and x["mark"]==mark)
 out.append(f"|{n}|{float(r['A']):.2f}|{float(r['total']):.2f}|{float(peak):.2f}|{top('10')}|{top('final')}|")
Path("RESULTADOS.md").write_text(chr(10).join(out)+chr(10),encoding="utf8")
with zipfile.ZipFile("Dados-Dynamic2.zip","w",zipfile.ZIP_DEFLATED) as z:
 for pattern in ['*.md','*.csv','comparison.html','dynamic/*.csv','dynamic/*.log','current/*.log','old/*.log','prior10/*.log','stress/*.log','scale/*.log','prelead/dynamic/*.log']:
  for file in Path('.').glob(pattern):z.write(file)
