from compare import *
audit=[]
for n in report:
 a,b=[read(x+'/'+n+'.log') for x in ['dynamic','prelead/dynamic']]
 orig={l[1]:l[2:] for l in lines(b,"FINAL")}
 new={l[1]:l[2:] for l in lines(a,"FINAL")}
 assert len(orig)==len(new)
 diff=[k for k in orig if orig[k]!=new.get(k)]
 prior={}
 for l in lines(a,"WORK"):
  v=int(l[3],16)
  assert v|prior.get(l[2],0)==v
  prior[l[2]]=v
  if l[1]=='A':assert v in (15,2**32-1)
 for log,kind in [(b,'controle'),(a,'final')]:
  win=min(lines(log,'H'),key=lambda e:float(e[4]))
  audit.append([n,kind,len(lines(log,'ADVANCE')),len(diff),win[1],win[2],win[3],win[4],win[5]])
save("audit","case revision advanced differentFinalVersions bestTime phase path dv version",audit)
