using MGA_PC.Search;
using static System.Math;
using System.Diagnostics;
namespace MGA_PC;
static partial class Study {
    static void Local(string[] args,string winner=null){
        var sw=Stopwatch.StartNew();
        IEnumerable<string> initial=winner!=null?new[]{winner}:File.ReadLines(args[4]).Where(l=>l.StartsWith("BEST ")).Take(args[0]=="repeat"?5:1);
        foreach(var line in initial){
            var f=line.Split(' ');
            var seq=f[1].Split('-').Select(n=>job.Catalog.Single(b=>b.Name==n)).ToArray();
            var p=new MgaProblem(seq,job.Budget,altitudeMeters:seq.Select(Height).ToArray(),
                vessel:job.Vessel,t0:job.Start,launchWindow:job.Width);
            var center=f[15].Split(',').Select(double.Parse).ToArray();
            double upper=Inf;
            Check Evaluate(double[] x){
                var r=Replay(new PathSeed{seq=seq,x=x},args);
                r.upper=upper;r.Finish();r.Finish=null;
                return r;
            }
            Meter.Phase="replay";Cascade.Exhaustive=true;var best=Evaluate(center);
            Meter.Phase="local";Cascade.Exhaustive=false;
            Console.WriteLine("REPLAY "+best.line);
            if(Abs(best.final-double.Parse(f[11]))>1e-5)throw new Exception("Replay mismatch");
            if(args[0]=="repeat")continue;
            var scale=seq.Select(b=>Arrival.Period(b)/Ceiling(2*PI*Sqrt(Sqrt(b.CentralMu/b.Axis)/160))).ToArray();
            // Tensor product of dyadic neighbours. Seed from the grid winner only.
            // A trial uses actual SOI refinement; never use an interpolated score.
            for(int level=4;level<=10;level++){
                Meter.Batch=level;var list=new List<double[]>();
                void Split(double[] x,int i){
                    if(i==x.Length){
                        if(!x.SequenceEqual(center)&&x.Skip(1).Sum()<=job.Budget)list.Add((double[])x.Clone());
                        return;
                    }
                    for(int k=-1;k<=1;k++){
                        x[i]=center[i]+k*scale[i]/(1<<level);
                        if(x[i]>=p.Lower[i]&&x[i]<=p.Upper[i])Split(x,i+1);
                    }
                }
                Split(new double[center.Length],0);
                upper=best.final;
                var checks=new Check[list.Count];
                Parallel.For(0,list.Count,parallel,i=>{
                    checks[i]=Replay(new PathSeed{seq=seq,x=list[i]},args);
                    checks[i].upper=upper;
                });
                var wall=Stopwatch.StartNew();
                Parallel.ForEach(checks,parallel,c=>{c.Finish();c.Finish=null;});
                Audit.lunar+=wall.Elapsed.TotalSeconds;
                for(int i=0;i<checks.Length;i++){
                    checks[i].cascade?.Publish(checks[i].chosen);
                    if(checks[i].trace!=null)Console.WriteLine("TRACE "+checks[i].trace);
                    Console.WriteLine("TEST "+checks[i].line);
                    if(checks[i].final<best.final){best=checks[i];center=list[i];}
                }
                Console.WriteLine($"STEP {level} best={best.final:R} attempts={list.Count} safe={checks.Count(c=>c.final<Inf)}");
                Console.Out.Flush();
            }
            Console.WriteLine("BEST "+best.line);
        }
        Console.WriteLine($"TIME local {sw.Elapsed.TotalSeconds:F4}");
    }
}
