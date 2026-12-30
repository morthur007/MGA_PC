from controls import *
import shutil
for n in cases:
 if n!="j200":
  for a,b in [("current","prior10"),("dynamic","old")]: shutil.copyfile("../Dynamic/"+a+"/"+n+".log",b+"/"+n+".log")
for n in cases: run("finalrun","dynamic",n,"dynamic/"+n+".log",WORKERS="8")
limit=int(next(l for l in open("dynamic/j0.log") if l.startswith("ENV ")).split()[2])
for w in (12,6,4,2,1,16,20,24,32):
 if w<=limit:run("finalrun","dynamic","j0",f"scale/{w}.log",WORKERS=str(w))
run("finalrun","dynamic","j0","scale/low.log",LOW="1")
