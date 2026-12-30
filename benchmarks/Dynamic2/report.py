from pathlib import Path
import csv,json
d=Path("dynamic")
def read(name):
 with (d/(name+".csv")).open(encoding="utf8") as f:return list(csv.DictReader(f))
data={}
for s in read("results"):
 name=s['case']
 def subset(table):return [r for r in read(table) if r["case"]==name]
 data[name]=dict(info=s,phases=subset("phases"),events=subset("history"),control=[r for r in subset("rank") if r["seconds"]=="today"])
(d/"busca.html").write_text(Path("template.html").read_text(encoding="utf8").replace("/*DATA*/",json.dumps(data,ensure_ascii=False).replace("</","<\\/")),encoding="utf8")
