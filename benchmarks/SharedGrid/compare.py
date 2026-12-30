"""Compare serial Stock grid logs to the previous 430-path baseline."""
from pathlib import Path
import csv, sys

base = Path(__file__).resolve().parent
root = Path(sys.argv[1]) if len(sys.argv) > 1 else base.parents[1]/"dist"/"grid430"

def read(p):
    buf=p.read_bytes()
    return buf.decode("utf-16" if buf[:2] in (b'\xff\xfe',b'\xfe\xff') else "utf-8-sig").replace("\ufeff","").splitlines()

def rows(lines, mark):
    return [s.split()[1:] for s in lines if s.startswith(mark+' ')]

def solutions(lines, mark):
    return {a[0]:(float(a[1]),int(a[2]),int(a[3]),a[4] if len(a)>5 else '') for a in rows(lines,mark)}

def rank(d):
    return sorted(d,key=lambda k:d[k][0])

def same(a,b):
    return a and b and abs(a[0]-b[0])<.005 and a[1:]==b[1:]

def fmt(x):
    return str(round(x,2)).replace('.',',')

summary=[]
details=[]
for div in (32,64,96):
    for shift in (0,2160000):
        for name in ("Jool","Moho","Duna"):
            case=f"{name} {shift}"
            file=root/f"{case} {div}.txt"
            if not file.exists():continue
            log=read(file)
            if not rows(log,'END'):continue
            gold=read(base/'reference'/f"{case}.txt")
            normal=solutions(gold,'B')
            g=solutions(gold,'G')
            v=solutions(log,'V')
            ref=normal|g
            test=normal|v
            before,after=rank(ref),rank(test)
            grid,close,moon,peak,final=map(float,rows(log,"SUM")[0])
            _,calls,count,gridpeak,_,_,slots=rows(log,"GRID")[0]
            ws=int(rows(log,"END")[0][0])
            reached=[(q[0],int(q[1])) for q in rows(log,'R')]
            tried={(q[0],int(q[1])):tuple(map(int,q[2:])) for q in rows(log,'F')}
            key=before[0]
            delta=test[after[0]][0]-ref[key][0]
            top5=set(before[:5])&set(after[:5])
            topR=set(rank(g)[:5])&set(rank(v)[:5])
            summary.append([div,name,202+shift,len(reached),len(tried),len(v),key,round(ref[key][0],3),after[0],round(test[after[0]][0],3),round(delta,3),int(key==after[0]),int(key==after[0] and same(ref[key],test[key])),len(top5),sum(bool(same(ref[k],test[k])) for k in top5),len(topR),min(5,len(g)),grid,close,round(grid+close,4),moon,int(calls),round(float(gridpeak)/2**20,1),round(peak/2**20,1),round(ws/2**20,1),int(slots)])
            for k in rank(g|v):
                pair=(k,g.get(k,v.get(k))[1])
                if k not in g:why="nova"
                elif pair not in reached:why="ausente da grade"
                elif pair not in tried:why="fora das oito"
                elif not tried[pair][0]:why="sem fechamento"
                elif tried[pair][0]==tried[pair][1]:why="encontro com lua"
                elif k in v and pair[1]!=v[k][1]:why="outra razão"
                else:why="fechada"
                details.append([div,name,shift+202,k,*(g.get(k) or ('','','','')),*(v.get(k) or ('','','','')),before.index(k)+1 if k in before else '',after.index(k)+1 if k in after else '',reached.index(pair)+1 if pair in reached else '',*tried.get(pair,('','')),why])

def write(name,fields,records):
    with (root/name).open('w',encoding='utf-8-sig',newline='') as f:
        w=csv.writer(f,delimiter=';')
        w.writerow(fields.split())
        w.writerows(records)
write("resumo.csv","divisor destino UT pares_grade tentados fechadas melhor_ref dv_ref melhor_grade dv_grade diferenca top1_id top1_exato top5_ids top5_exatos top5_res_ids n_res_ref grade_s fechamento_s soma_s freio_s lambert pico_grade_MiB pico_gerenciado_MiB pico_processo_MiB celulas",summary)
write("rotas.csv","divisor destino UT rota dv_ref razao_ref semente_ref lua_ref dv_grade razao_grade semente_grade lua_grade ordem_ref ordem_grade pos_grade fechamentos luas_indesejadas etapa",details)
for r in summary:
    print(r[0],r[1],r[2],r[3:6],round(r[9],2),round(r[10],2),r[11:17],r[19],r[22:25])
