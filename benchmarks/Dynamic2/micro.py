from pathlib import Path
import shutil,subprocess
from controls import run
m=Path("micro")
m.mkdir(exist_ok=True)
for d in ["MGA_PC.Core","MGA_PC.KSP"]:
 shutil.copytree(d,m/d,dirs_exist_ok=True,ignore=shutil.ignore_patterns("bin","obj"))
for f in ["BenchMain.cs","Program.cs","BenchStress.cs","Bench.csproj"]:
 (m/f).write_text(Path(f).read_text().replace('../LegDP','../../LegDP'),encoding="utf8")
def edit(f,mark,extra,brace=True):
 p=next(m.rglob(f+".cs"))
 s=p.read_text(encoding="utf-8-sig")
 i=s.index(mark)
 if brace:i=s.index("{",i)+1
 p.write_text(s[:i]+extra+s[i:],encoding="utf8")
(m/"MGA_PC.Core"/"Audit.cs").write_text("""
namespace MGA_PC {
 public static class Audit {
  public static System.Collections.Concurrent.ConcurrentBag<long[]> All=new System.Collections.Concurrent.ConcurrentBag<long[]>();
  [System.ThreadStatic] static long[] a;
  public static void Inc(int i){if(a==null){a=new long[9];All.Add(a);} a[i]++;}
 }
}""")
for i,(file,mark) in enumerate([("LambertIzzo","static SolverStatus Run("),("KeplerPropagator","static SolverStatus Propagate("),("ResonantReturn","static Trajectory Close("),("MoonBrake","static BrakePlan Solve("),("Dynamic","void Evaluate(Path"),("Dynamic","void Finish(Path")]):
 edit(file,mark,"Audit.Inc(%d);"%i)
for line in ["pop[i] = new Candidate(x, p.Evaluate","var score = p.Evaluate(trial"]:
 edit("DifferentialEvolution",line,"Audit.Inc(6); ",False)
edit("DifferentialEvolution","for (int g = 0; g <= generations; g++)","if(g>0)Audit.Inc(7);")
edit("Dynamic","Thread.Sleep(2);continue;","Audit.Inc(8);",False)
edit("BenchMain","var proc=Process",'job.Via=job.Via.Where(b=>b==job.From||b.Name=="Eve"||b.Name=="Duna").ToArray();job.Legs=3;',False)
edit("BenchMain",'Console.WriteLine($"READ','Console.WriteLine("COUNTS "+string.Join(" ",Enumerable.Range(0,9).Select(i=>Audit.All.Sum(a=>a[i]))));',False)
subprocess.run(["dotnet","build","micro/Bench.csproj","-c","Release","-p:NuGetAudit=false","-v:q","-o","micro/binrun"],check=True)
for j,i in enumerate([1,12,4,8,12,1]):run("micro/binrun","dynamic","j0",f"short/{i}-{j}.log",WORKERS=str(i))
