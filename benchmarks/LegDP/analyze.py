"""Summaries for Mono replay logs, UTF-8, interpolated percentiles."""
from pathlib import Path
import csv,math,os,sys
os.chdir(Path(__file__).parent)
sys.stdout=open('RESULTS.md','w',encoding='utf-8',newline='\n')
M=1048576
def lines(p):
 return [s.lstrip("\ufeff?").split() for s in p.read_text(encoding="utf-8-sig").splitlines() if s.strip()]
def pct(seq,q):
 v=sorted(x for x in seq if math.isfinite(x))
 if not v:return math.nan
 i=(len(v)-1)*q/100
 return v[int(i)]+(v[math.ceil(i)]-v[int(i)])*(i-int(i))
def quant(seq,ps):
 return " | ".join(f"{pct(seq,q):.2f}" for q in ps)
def table(title,header):
 print("\n## "+title+"\n\n| "+header+" |")
 print("|"+"---|"*(header.count("|")+1))
def row(*vals):
 print("| "+" | ".join(map(str,vals))+" |")
def write(name,header,data):
 with open(name+".csv","w",encoding="utf8",newline="") as f:
  w=csv.writer(f);w.writerow(header.split());w.writerows(data)
cases={};phi=[];pairs=[];summary=[]
for path in sorted(Path('.').glob('grid-*.txt')):
 _,dest,t=path.stem.split('-')
 key=dest+' '+t
 ref=Path("reference")/("Opm.txt" if dest=="Opm" else key+".txt")
 g=sorted((float(y[2]),y[1]) for y in lines(ref) if y[0] in ('B','G'))
 rows=lines(path)
 if not g or not rows or rows[-1][0]!='END': continue
 tab={y[0]:y[1:] for y in rows if y[0]!='L'}
 mem={y[1]:list(map(float,y[2:])) for y in rows if y[0]=='MEM'}
 grid={y[1]:float(y[2]) for y in rows if y[0]=='L'}
 times={y[1]:float(y[3]) for y in rows if y[0]=='L'}
 assert len(grid)==int(tab['PREFIX'][3])==(6353 if dest=="Opm" else 1211)
 assert sum(any(a==b for a,b in zip(n.split('-'),n.split('-')[1:])) for n in grid)==(1672 if dest=="Opm" else 430)
 assert len(g)==len(set(n for j,n in g)) and all(n in grid for j,n in g)
 assert all(not math.isnan(v) and v>=0 for v in grid.values())
 z=lines(Path('phi-'+dest+'-'+t+'.txt'))
 roots=[y[1:] for y in z if y[0]=='G']
 assert len(roots)==sum(y[0]=='G' for y in lines(ref))
 assert all(abs(float(x[2]))<.005 for x in roots)
 phi.extend([[key]+x for x in roots])
 cases[key]=(g,grid,tab,mem,times)
 for i,(j,n) in enumerate(g):
  pairs.append([key,i+1,n,j,grid[n],j-grid[n],grid[n]>j+150,times[n]])
write('phi','case route ratio deltaJ body phi error nearestRaw violationDeg roots admissible G coneDiffDeg c cosActual u flight start width errorActualCone drift',phi)
write('bounds','case rank route J L gap violation duration',pairs)
assert len(cases)==7 and len(phi)==71 and len(pairs)==302
assert all(max(ts[n] for n in sorted(l,key=l.get)[:5])<=.9*(960e6 if k.startswith("Opm") else 120e6) for k,(g,l,tab,mem,ts) in cases.items())
print("# Portões experimentais • resultados")
table("1 • erro angular em graus","Amostra | n | <5° | sem raiz | P50 | P90 | P95 | P99 | máx.")
for title,grp in [('Todos',phi),('Jool destino Stock',[v for v in phi if v[0].startswith('Jool')]),('Stock',[v for v in phi if 'Opm' not in v[0]])]+[(k,[v for v in phi if v[0]==k]) for k in cases]+[(k+':1',[v for v in phi if v[2]==k]) for k in ['1','2']]+[('Par em Jool',[v for v in phi if v[4]=='Jool'])]:
 e=[float(v[6]) for v in grp]
 row(title,len(e),sum(x<5 for x in e),sum(not math.isfinite(x) for x in e),quant(e,[50,90,95,99,100]))
table("Casos fora do portão","Caso | Sequência | m | erro | raiz bruta | excesso de curva¹ | Δcone | erro cone real | Δr angular")
for v in phi:
 if float(v[6])>=5:row(*v[:3],*v[6:9],v[12],*v[-2:])
print("\n¹ Positivo indica violação de algum extremo de curva. Percentis consideram somente valores finitos. Ausências entram no denominador do portão.")
table("2 • poder de corte por sequência","Caso | n | J5 | ≤J5 | ≤J5+150 | descartáveis | deles L infinito | violações top 5 | violações gerais | máx. voo top 5 de L (Ms)")
for key,(g,l,tab,mem,times) in cases.items():
 a=g[4][0];n=len(l);k=sum(v<=a+150 for v in l.values())
 row(key,n,f'{a:.2f}',sum(v<=a for v in l.values()),k,n-k,sum(not math.isfinite(v) for v in l.values()),sum(l[s]>j+150 for j,s in g[:5]),sum(l[s]>j+150 for j,s in g),round(max(times[n] for n in sorted(l,key=l.get)[:5])/1e6,2))
for title,subset in [('Stock',[c for c in cases if not c.startswith('Opm')]),('Geral',list(cases))]:
 n=surv=surv0=miss=viol=top=0
 for c in subset:
  g,l,_,_,_=cases[c];a=g[4][0]
  n+=len(l);surv+=sum(v<=a+150 for v in l.values());surv0+=sum(v<=a for v in l.values())
  miss+=sum(not math.isfinite(v) for v in l.values())
  viol+=sum(l[k]>j+150 for j,k in g);top+=sum(l[k]>j+150 for j,k in g[:5])
 row(title,n,'—',surv0,surv,n-surv,miss,top,viol,'—')
table("J − L em m/s","Caso | n | sem L | mín. | P5 | P25 | P50 | P75 | P95 | máx.")
for key in list(cases)+['Stock','Total']:
 e=[v[5] for v in pairs if key=='Total' or key=='Stock' and not v[0].startswith('Opm') or v[0]==key]
 row(key,len(e),sum(not math.isfinite(x) for x in e),quant(e,[0,5,25,50,75,95,100]))
table("Violações","Caso | rank | sequência | J | L | J − L")
for v in pairs:
 if v[6]:row(*v[:3],*[round(x,2) for x in v[3:6]])
table("Mono • segundos e MiB","Caso | pernas | extras | tabela s | junção s | heap tabela | heap total | RSS tabela | RSS total | base RSS | DFS | todos | esparso¹ | projeção²")
for key,(g,l,tab,mem,times) in cases.items():
 a,b=mem['table'],mem['join'];count,extra,wide,payload=map(int,tab['TABLE'])
 dfs,allbytes,active,n,maxlive=map(int,tab['PREFIX'])
 sparse=active*10
 projection=payload+sparse+16*count
 row(key,count,extra,round(a[0],2),round(b[0],2),*[round(v/M,2) for v in (a[1],max(a[1],b[1]),a[2],b[2],int(tab['START'][1]),dfs,allbytes,sparse,projection)])
print("\n¹ Todos os rótulos vivos com 8 bytes de estado + 2 de índice. ² Carga da tabela compactada + esparso + quatro H float32, antes de metadados e fila. Sem implementar H.")

table("Ampliações OPM • segundos e MiB","Horizonte (Ms) | maior voo no top 5 de L (Ms) | tabela s | junção s | pico incremental RSS | pico de heap | prefixos DFS | todos | sobrevivem ≤J5+150")
for path in sorted(Path('.').glob('grid-Opm-0.*.log'),key=lambda p:int(p.name.split('.')[1]))+[Path('grid-Opm-0.txt')]:
 a=lines(path); m={x[1]:list(map(float,x[2:])) for x in a if x[0]=='MEM'}
 pre=next(x for x in a if x[0]=='PREFIX')
 l=[x for x in a if x[0]=='L']
 h=int(path.name.split('.')[1]) if path.suffix=='.log' else 120000000*2**len(list(Path('.').glob('grid-Opm-0.*.log')))
 row(h//1000000,round(max(float(x[3]) for x in l[:5])/1e6,2),round(m['table'][0],2),round(m['join'][0],2),round((m['join'][2]-int(a[0][1]))/M,2),round(max(y[1] for y in m.values())/M,2),round(int(pre[1])/M,2),round(int(pre[2])/M,2),sum(float(x[2])<=cases['Opm 0'][0][4][0]+150 for x in l))
table("Replays independentes • Jool 0 em m/s","Sequência | L | J | replay | ganho | replay − L | semente | residual")
for v in lines(Path('replay.txt')):
 if v[0]!='REPLAY':continue
 _,n,new,seed,res,*_=v
 _,_,_,j,l,*_=next(r for r in pairs if r[0]=='Jool 0' and r[2]==n)
 new=float(new)
 row(n,*[round(x,2) for x in (l,j,new,j-new,new-l)],seed,f'{float(res):.3g}')

table("Top 5 do gabarito por cenário • m/s","Caso | posição | sequência | J | L | J − L | posição por L")
for key,(g,l,_,_,_) in cases.items():
 for i,(j,n) in enumerate(g[:5]):
  row(key,i+1,n,round(j,2),round(l[n],2),round(j-l[n],2),1+sum(c<l[n] for c in l.values()))
table("Descarte e falhas por família","Caso | tipo | total | ≤J5 | ≤J5+150 | acima finito | sem L | gabarito | falhas J+150")
for key,(g,l,_,_,_) in cases.items():
 a=g[4][0]
 for isreturn in [False,True]:
  group={n:v for n,v in l.items() if any(x==y for x,y in zip(n.split('-'),n.split('-')[1:]))==isreturn}
  vs=group.values()
  row(key,"ressonante" if isreturn else "convencional",len(group),sum(x<=a for x in vs),sum(x<=a+150 for x in vs),sum(a+150<x<math.inf for x in vs),sum(x==math.inf for x in vs),sum(n in group for j,n in g),sum(n in group and l[n]>j+150 for j,n in g))
