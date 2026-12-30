from pathlib import Path
import sys
core=Path("../../MGA_PC.Core")
for src in ["Astrodynamics/LambertIzzo.cs","Optimization/MgaProblem.cs"]:
 s=(core/src).read_text(encoding="utf-8-sig")
 if "Lambert" in src and "profile" in sys.argv:
  i=s.index("        static SolverStatus Run(")
  j=s.index("{",i)
  s=s[:i]+"""        [System.ThreadStatic] public static long count,ticks;
"""+s[i:j]+"""{
            long begin=System.Diagnostics.Stopwatch.GetTimestamp();
            count++;
            try{return Timed(a,b,mu,tof,cw,max,result,out first);}
            finally{ticks+=System.Diagnostics.Stopwatch.GetTimestamp()-begin;}
        }
"""+s[i:].replace("Status Run(","Status Timed(",1)
 if "MgaProblem" in src and "reuse" in sys.argv:
  from reuse import patch
  s=patch(s)
 (Path("Probe")/Path(src).name).write_text(s,encoding="utf8")
