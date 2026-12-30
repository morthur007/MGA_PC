from controls import *
import shutil
Path("dynamic").mkdir(exist_ok=True)
if Path("scale/8.log").exists() and "END " in Path("scale/8.log").read_text(encoding="utf-8-sig"):
 shutil.copyfile("scale/8.log","dynamic/j0.log")
for n in cases:run("finalrun","dynamic",n,"dynamic/"+n+".log",WORKERS="8")
for w in [12,6]:run("finalrun","dynamic","j0",f"scale/{w}.log",WORKERS=str(w))
