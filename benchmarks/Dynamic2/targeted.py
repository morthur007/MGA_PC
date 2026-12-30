from pathlib import Path
import csv,shutil,subprocess
from controls import cases,run
m=Path("targeted");m.mkdir(exist_ok=True)
for d in ["MGA_PC.Core","MGA_PC.KSP"]:
 shutil.copytree(d,m/d,dirs_exist_ok=True,ignore=shutil.ignore_patterns("bin","obj"))
for f in ["BenchMain.cs","Program.cs","BenchStress.cs","Bench.csproj"]:
 (m/f).write_text(Path(f).read_text().replace('../LegDP','../../LegDP'),encoding="utf8")
n=m/'MGA_PC.KSP/Dynamic.cs'
s=n.read_text()
s=s[:s.index("        public void Run(CancellationToken token)")] + """
 public void Run(CancellationToken token){
  clock.Start();
  foreach(var line in System.IO.File.ReadAllLines("targeted/"+Environment.GetEnvironmentVariable("CASE")+".txt")){
   var a=line.Split(' ');var seq=a[0].Split('-').Select(n=>job.Catalog.Single(b=>b.Name==n)).ToArray();
   var p=new Path(seq,seq.Zip(seq.Skip(1),(x,y)=>x.Name==y.Name).Any(v=>v));
   var v=a[1].Split('.');phase=v[0];int attempt=int.Parse(v[1]);
   int generations=phase=="D"&&(!p.pair||attempt>=32)?96:p.pair?64:phase=="B"?16:phase=="C"?48:32;
   Log("TARGET "+line);
   Evaluate(p,attempt,generations,token);
   Log("RESULT "+a[0]+" "+p.best?.Cost.ToString("R")+" "+p.best?.Version);
  }
 }
 }
 }
}
"""
s=s.replace("if(!Reproducible(job,e,token,out var reason)){","long t=Stopwatch.GetTimestamp();bool valid=Reproducible(job,e,token,out var reason);Detail($\"VERIFY {e.Version} {valid} {(Stopwatch.GetTimestamp()-t)*1000.0/Stopwatch.Frequency:F4}\");if(!valid){")
n.write_text(s)
subprocess.run(["dotnet","build","targeted/Bench.csproj","-c","Release","-p:NuGetAudit=false","-v:q","-o","targeted/binrun"],check=True)
for c in cases:
 d={r['sequence']:r for r in csv.DictReader(open('dynamic/history.csv')) if r['case']==c}
 paths=sorted(d,key=lambda k:float(d[k]['cost']))
 picks=paths[:5]
 for pair in [False,True]:
  for moon in [False,True]:
   pick=next((k for k in paths if (d[k]['moon']!='-')==moon and any(a==b for a,b in zip(k.split('-'),k.split('-')[1:]))==pair),None)
   if pick and pick not in picks:picks.append(pick)
 (m/(c+'.txt')).write_text('\n'.join(' '.join([k,d[k]['version'],d[k]['cost'],d[k]['moon']]) for k in picks))
 run('targeted/binrun','dynamic',c,'validation/'+c+'.log',CASE=c)
