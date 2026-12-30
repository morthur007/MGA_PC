from pathlib import Path
from math import inf,isfinite
import csv,sys,os
os.chdir(Path(__file__).resolve().parents[1])
R=Path('renew')
def lines(p):
 if not p.exists():return []
 text=p.read_text(encoding='utf16' if p.read_bytes().startswith(b'\xff\xfe') else 'utf8')
 return [x.lstrip('\ufeff?').split() for x in text.splitlines() if x.strip()]
def write(name,fields,rows):
 with (R/name).open('w',encoding='utf8',newline='') as file:
  w=csv.writer(file);w.writerow(fields.split());w.writerows(rows)
def num(x):return f'{x:.3f}' if isfinite(x) else '—'
def rank(j):
 return sorted(j,key=lambda n:(j[n],n))
def tab(header):
 print('\n| '+header+' |\n|'+'---|'*(header.count('|')+1))
def row(*args):print('| '+' | '.join(str(a) for a in args)+' |')
def put(j,n,v,src):
 if v<j.get(n,(inf,))[0]:j[n]=(v,src)
def getvals(lookup):return {n:x[0] for n,x in lookup.items()}
def compare(t,strict):
 base={};pre={};db={}
 names=(R/f'{t}.lst').read_text().splitlines()
 for x in lines(Path(f'reference/Jool {t}.txt')):
  if x[0] in ['G','B']:put(db,x[1],float(x[2]),'old/'+x[4])
 base=getvals(db)
 for x in lines(R/f'{t}.prior'):put(db,x[1],float(x[2]),'SharedGrid/'+x[0]+'/'+x[4])
 if t==0:
  for x in lines(Path('replay.txt')):
   if x[0]=='REPLAY':put(db,x[1],float(x[2]),'retry/'+x[3])
 pre=getvals(db)
 l={x[1]:float(x[2]) for x in lines(Path(f'grid-Jool-{t}.txt')) if x[0]=='L'}
 logs={};summary=[];attempts=[]
 for n in names:
  raw=lines(R/f'{t}-{n}.log')
  trials=sorted((x for x in raw if len(x)>9),key=lambda x:(int(x[1]),x[3]))
  logs[n]=trials
  if strict:
   assert len(trials)>=48 and len(trials)%16==0,(n,len(trials))
   assert [(int(x[1]),int(x[3])) for x in trials]==[(10001+i,g) for i in range(len(trials)//2) for g in (0,1)],n
  record=pre.get(n,inf)
  cold=hot=inf
  for i,x in enumerate(trials):
   v=float(x[9])
   put(db,n,v,('grid' if x[3]=='1' else 'cold')+'/'+x[1]+'/'+x[2])
   if x[3]=='0':cold=min(cold,v)
   else:hot=min(hot,v)
   record=min(record,v)
   if (i+1)%16==0:summary.append((n,(i+1)//2,cold,hot,record))
   attempts.append(x)
  if strict:
   anchor=base.get(n,inf)
   if not t:
    for r in lines(Path('replay.txt')):
     if r[0]=='REPLAY' and r[1]==n:anchor=min(anchor,float(r[2]))
   stale=0
   for end in range(16,len(trials)+1,16):
    current=min(anchor,min(float(x[9]) for x in trials[:end]))
    if isfinite(current) and current+.1<=anchor:anchor=current;stale=0
    else:stale+=1
   assert stale>=2,(n,record,stale)
 if strict:
  assert set(rank(base)[:30]+rank(l)[:30]+rank(pre)[:30])<=set(names)
  write(f'{t}-history.csv','route seeds_per_method cold grid record',summary)
  write(f'{t}-runs.csv','route seed m grid generations K candidates closed safe J moon raw residual launch duration x',[x if len(x)==16 else x[:10]+['']*6 for x in attempts])
 new=getvals(db)
 controls=lines(R/f'{t}.controls')
 depth={x[1] for x in controls if x[0]=='DEPTH'}
 results=[x[1:] for x in controls if x[0]=='PROBE']
 actual=lines(R/f'{t}.live')
 actualJ={x[1]:float(x[2]) for x in actual if x[0] in ['G','B']}
 if strict:
  queries=set()
  for n in set(rank(new)[:5]+rank(base)[:5]):
   rep=any(a==b for a,b in zip(n.split('-'),n.split('-')[1:]))
   gen,k=(64,12) if rep else (32,4)
   for seed in range(42,46):
    m=1+(seed-42)%2 if rep else 0
    for g,size in {(gen,k),(96,12)}:queries.add((n,seed,m,0,g,size))
   src=db[n][1].split('/')
   if src[0] in ['grid','cold','SharedGrid','old']:
    if src[0]=='SharedGrid':
     seed=int(src[2]);m=next(int(x[3]) for x in lines(R/f'{t}.prior') if x[1]==n and x[0]==src[1] and x[4]==src[2])
    elif src[0]=='old':
     if not rep:continue
     seed=int(src[1]);m=next(int(x[3]) for x in lines(Path(f'reference/Jool {t}.txt')) if x[1]==n)
    else:seed,m=int(src[1]),int(src[2])
    for grid in [0,1]:
     for g,size in {(gen,k),(gen,12),(96,12)}:queries.add((n,seed,m,grid,g,size))
  (R/f'{t}.probe').write_text(''.join(' '.join(map(str,r))+'\n' for r in sorted(queries)))
  before_controls=db.copy()
  if results:
   assert len(results)==len(queries)
   write(f'{t}-controls.csv','route seed ratio grid generations K pool closed accepted J cheapest_raw its_J winner_index safe moon raw residual launch duration x',[x if len(x)==20 else x[:14]+['']*6 for x in sorted(results)])
   for x in results:

    put(db,x[0],float(x[9]),'probe/'+'/'.join(x[1:6]))
  for x in lines(R/f'{t}.baseline'):
   if x[0]=='BASE':put(db,x[1],float(x[2]),'baseline/'+x[3])
  for x in actual:
   if x[0] in ('G','B'):put(db,x[1],float(x[2]),'live/'+x[4])
  new=getvals(db)
  write(f'{t}-best.csv','route baseline prior J source L rank violation in_cut sampled',
        [(n,base.get(n,''),pre.get(n,''),new[n],db[n][1],l[n],i+1,l[n]>new[n]+150,l[n]<=new[rank(new)[4]]+150,n in names) for i,n in enumerate(rank(new))])
 print(f'\n## Jool +{t} s')
 print(f'\n{len(names)} sequências selecionadas. {len(attempts)} execuções de DE em {len(attempts)//2} pares. {len(new)} sequências com J conhecido.')
 tab('Posição | Gabarito original | J antigo | Melhor acumulada | J novo | Ganho na posição | Método')
 for i,(a,b) in enumerate(zip(rank(base)[:5],rank(new))):
  row(i+1,a,num(base[a]),b,num(new[b]),num(base[a]-new[b]),db[b][1])
 tab('Referência | n | J5 | L ≤ J5 | L ≤ J5+150 | corte | inf | violações | no top 5')
 for label,j in [('Original',base),('Acervo',pre),('Renovada',new)]:
  cut=j[rank(j)[4]]
  kept=sum(v<=cut+150 for v in l.values())
  row(label,len(j),num(cut),sum(v<=cut for v in l.values()),kept,len(l)-kept,sum(not isfinite(x) for x in l.values()),sum(l[n]>j[n]+150 for n in j),sum(l[n]>j[n]+150 for n in rank(j)[:5]))
 finite=sorted(new[n]-l[n] for n in new if isfinite(l[n]))
 print('\nJ − L em m/s para os',len(finite),'pares finitos, com percentis por índice arredondado.')
 tab('mínimo | P10 | mediana | P90 | máximo')
 row(*(num(finite[round((len(finite)-1)*q)]) for q in [0,.1,.5,.9,1]))
 print('\nViolações por sequência')
 for n in rank(new):
  if l[n]>new[n]+150:print(f'\n- {n} • J {new[n]:.2f} • L {l[n]:.2f}')
 def best(xs):return min((float(x[9]) for x in xs),default=inf)
 def method(n,mode):return best(x for x in logs.get(n,[]) if x[3]==mode)
 print('\nComparação pareada nas sequências selecionadas')
 print('\n'+' • '.join(f'{title} {count}' for title,count in [(title,sum(pred(method(n,"0"),method(n,"1")) for n in names)) for title,pred in [
  ('sem grade melhor',lambda x,y:x+.1<y),('grade melhor',lambda x,y:y+.1<x),
  ('empate até 0,1',lambda x,y:isfinite(x) and abs(x-y)<=.1),('ambos sem solução',lambda x,y:not isfinite(x) and not isfinite(y))]]))
 print('\nPopulações por método de',min(len(x)//2 for x in logs.values()),'a',max(len(x)//2 for x in logs.values()))
 tab('Sequência | J antigo | J acumulado antes | sem grade | com grade | L | J final | ganho desde o original')
 for n in rank(new)[:10]:
  row(n,num(base.get(n,inf)),num(pre.get(n,inf)),num(method(n,'0')),num(method(n,'1')),num(l[n]),num(new[n]),num(base.get(n,inf)-new[n]))
 if results:
  tab('Sequência | DepthBudget | busca atual 10 s | 42–45 atual | 42–45 ampliada | semente pré-controle sem grade atual | com grade atual | sem grade 96 | com grade 96')
  for n in rank(new)[:5]:
   s=before_controls[n][1].split('/')
   win=int(s[1]) if s[0] in ('grid','cold','old') else int(s[2]) if s[0]=='SharedGrid' else -1
   rep=any(a==b for a,b in zip(n.split('-'),n.split('-')[1:]))
   gen,k=(64,12) if rep else (32,4)
   def bestp(seed,grid,g,size):
    return num(best(x for x in results if x[0]==n and (int(x[1])==seed if seed else int(x[1])<=45 and (not rep or int(x[2])==1+(int(x[1])-42)%2)) and int(x[3])==grid and int(x[4])==g and int(x[5])==size))
   row(n,'fila' if rep else 'sim' if n in depth else 'não',num(actualJ.get(n,inf)),bestp(None,0,gen,k),bestp(None,0,96,12),bestp(win,0,gen,k),bestp(win,1,gen,k),bestp(win,0,96,12),bestp(win,1,96,12))
if __name__=='__main__':
 for t in (0,2160000):
  if len(sys.argv)>1 and sys.argv[1] not in ('all',str(t)):continue
  strict=len(sys.argv)>1
  if strict:sys.stdout=open(R/f'{t}.md','w',encoding='utf8',newline='\n')
  compare(t,strict)
