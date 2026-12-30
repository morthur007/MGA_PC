import csv,html,math,re,collections
from pathlib import Path
out=Path(__file__).parent
times=[1,5,10,15,30,60,120,300]
rows=[]; milestones=[]; curves={}; ledgers=[];hist=[]
def write(name,items):
 if not items:return
 with (out/(name+'.csv')).open('w',encoding='utf-8-sig',newline='') as f:
  w=csv.DictWriter(f,items[0]);w.writeheader();w.writerows(items)
def title(k):
 s=[]
 while k:
  a,v=k.split('#',1);n=int(a);s.append(v[:n]);k=v[n:]
 return ' → '.join(s)
for case in ['Jool','Neidon']:
 for mode,label in enumerate(['A','B','C']):
  file=out/f'{mode}-{case}.log'
  if not file.exists():continue
  raw=[l.split() for l in file.read_text(errors='replace').splitlines() if l.strip()]
  events=sorted([t for t in raw if t[0][0].isdigit() and len(t)>1],key=lambda t:float(t[0]))
  published={};marks={};costs=[math.inf,math.inf];count=collections.Counter();spent=collections.Counter();work=set();seeds=set()
  prefix=dict(case=case,mode=label)
  index=0;prev=();curves[case,label]=curve=[];cpu=0;mem=0;mem0=None
  peak=next(((int(t[1])-int(raw[0][1]))/1048576 for t in raw if t[0]=='END'),None)
  stopped=next((float(t[1]) for t in raw if t[0]=='STOP'),None)
  for cut in times:
   if float(events[-1][0])<cut:break
   while index<len(events) and float(events[index][0])<=cut:
    t=events[index];index+=1
    stamp=float(t[0]);kind=t[1]
    if kind=='S':
     cpu=float(t[2]);mem=int(t[4]);mem0=mem0 or mem
    elif kind=='P':
     if t[2] in ['B','M']:marks['end_A']=stamp
    elif kind=='F':
     if t[2] in ['A','B']:count['covered']+=1
    elif kind=='T':count['valid_E']+=1
    elif kind=='EXTRA':count['extra']+=1;marks.setdefault('start_extra',stamp)
    elif kind=='SEED':
     key=tuple(t[2:-1]);count['duplicate_E']+=int(key in seeds);seeds.add(key);count[t[-1]]+=1
    elif kind=='I':marks.setdefault('start_'+t[2],stamp)
    elif kind=='Q':count['Q'+t[2]]+=1;spent[t[2]]+=float(t[3])
    elif kind=='W':
     key=tuple(t[4:]);count['repeat']+=int(key in work);work.add(key)
     if t[2]!='A' and mode==0:spent[t[2]]+=float(t[3]);count['Q'+t[2]]+=1;marks.setdefault('start_'+t[2],stamp-float(t[3]))
    elif kind=='R':
     key,ver,cost,has=t[2],t[3],float(t[4]),int(t[5])
     old=published.get(key)
     if old:assert old[0]>=cost
     costs[has]=min(costs[has],cost)
     if has:
      marks.setdefault('first_dsm',stamp)
      if old and cost<old[0]:marks.setdefault('dsm_improvement',stamp)
     if ver.startswith('X.'):marks.setdefault('extra_win',stamp)
     if ver.startswith('E.') and has:marks.setdefault('resonant_dsm_win',stamp)
     published[key]=(cost,ver,has)
     hist.append(dict(**prefix,seconds=stamp,route=title(key),version=ver,dsm=has,cost=cost,prior=old[0] if old else ''))
     head=sorted((v[0],k,v[1]) for k,v in published.items())[:5]
     vals=tuple(x[0] for x in head)
     if vals!=prev:curve.append((stamp,vals));prev=vals
     marks.setdefault('first',stamp)
     if len(head)==5:marks.setdefault('five',stamp)
   vals=dict(**prefix,seconds=cut)
   for j in range(5):
    if len(head)>j:c,k,v=head[j];r=title(k)
    else:c=r=v=''
    vals.update({f'dv{j+1}':c,f'route{j+1}':r,f'version{j+1}':v})
   vals.update(ballistic=costs[0],dsm=costs[1] if math.isfinite(costs[1]) else '',coverage=count['covered'],deep=count['QC'],retries=count['QD'],DSM_units=count['QE'],DSM_closed_E=count['valid_E'],extra=count['extra'],cpu_s=cpu,managed_delta_MiB=(mem-mem0)/1048576)
   for k in 'BCDE':vals['work_'+k]=spent[k]/max(1e-10,sum(spent.values()))
   rows.append(vals)
  m=dict(**prefix)
  for k in ['first','five','end_A','start_C','start_D','start_E','start_extra','first_dsm','dsm_improvement','resonant_dsm_win','extra_win']:m[k]=marks.get(k,'')
  m.update(stop_ms=stopped,peak_delta_MiB=peak,unique_work=len(work),duplicate_work=count['repeat'],duplicate_E=count['duplicate_E'],advanced=count['advanced'],regular=count['regular'])
  milestones.append(m)
  print(case,label,len(work),count['repeat'],count['duplicate_E'],[round(float(v),2) if v else '-' for v in list(m.values())[2:13]],prev)
write('comparison',rows);write('events',hist);write('milestones',milestones)
