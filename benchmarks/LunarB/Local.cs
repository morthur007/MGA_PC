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
            Console.WriteLine($"CENTER {best.inter:R}");Console.WriteLine("REPLAY "+best.line);
            if(Abs(best.final-double.Parse(f[11]))>1e-5)throw new Exception("Replay mismatch");
            if(args[0]=="repeat")continue;
            var scale=seq.Select(b=>Arrival.Period(b)/Ceiling(2*PI*Sqrt(Sqrt(b.CentralMu/b.Axis)/160))).ToArray();
            // Tensor product of dyadic neighbours. Seed from the grid winner only.
            // A trial uses actual SOI refinement; never use an interpolated score.
            using var workers=new System.Threading.ThreadLocal<MgaProblem>(()=>{
                var model=new MgaProblem(seq,job.Budget,altitudeMeters:seq.Select(Height).ToArray(),
                    vessel:job.Vessel,t0:job.Start,launchWindow:job.Width);
                model.Incremental();
                return model;
            });
            string variant=Environment.GetEnvironmentVariable("LOCAL_VARIANT")??"order";
            bool extra=variant!="order";
            for(int level=4;level<=(extra?11:10);level++){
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
                if(level<=10)Split(new double[center.Length],0);
                else {
                    // Independent, additive probes about the final winner. Never feed back into the seven levels.
                    void Shift(int i,double delta){
                        var x=(double[])center.Clone();
                        x[i]+=delta;
                        if(i+1<x.Length)x[i+1]-=delta;
                        if(x.Skip(1).Sum()>job.Budget || x.Where((v,k)=>v<p.Lower[k]||v>p.Upper[k]).Any())return;
                        if(!list.Any(y=>x.SequenceEqual(y))&&!x.SequenceEqual(center))list.Add(x);
                    }
                    for(int k=4;k<=10;k++)foreach(int sign in new[]{-1,1}){
                        if(variant=="dates"||variant=="both")
                            for(int i=0;i<center.Length;i++)Shift(i,sign*scale[i]/(1<<k));
                        if(variant=="phase"||variant=="both")
                            foreach(var m in job.Tree.Children(job.To.Name).Where(LunarPolicy.Massive))
                                Shift(center.Length-1,sign*Arrival.Period(m)/(1<<k));
                    }
                }
                upper=Environment.GetEnvironmentVariable("ALL_LOCAL")=="1"?Inf:best.final;
                var checks=new Check[list.Count];
                Parallel.For(0,list.Count,parallel,i=>{
                    checks[i]=Replay(new PathSeed{seq=seq,x=list[i]},args,workers.Value);
                    checks[i].upper=upper;
                });
                var wall=Stopwatch.StartNew();
                // Frozen centre and original indices define the tie break. Estimates never reject.
                var axes=new Dictionary<(int,int),double>();
                var ids=Enumerable.Range(0,list.Count).ToArray();
                int Dimension(int i)=>list[i].Where((v,k)=>v!=center[k]).Count();
                double Estimate(int i){
                    double estimate=checks[i].rawCost;
                    for(int j=0;j<center.Length;j++)
                        if(axes.TryGetValue((j,Sign(list[i][j]-center[j])),out double delta))estimate+=delta;
                    return estimate;
                }
                void Batch(int[] indices,int start,int end){
                    double limit=upper;
                    Parallel.For(start,end,parallel,j=>{
                        var c=checks[indices[j]];c.upper=limit;c.Finish();c.Finish=null;
                    });
                    for(int j=start;j<end;j++)upper=Min(upper,checks[indices[j]].final);
                }
                var singles=ids.Where(i=>Dimension(i)==1).ToArray();
                Batch(singles,0,singles.Length);
                foreach(int i in singles)if(checks[i].final<Inf){
                    int j;
                    for(j=0;j<center.Length;j++)if(list[i][j]!=center[j])break;
                    axes[(j,Sign(list[i][j]-center[j]))]=checks[i].final-best.final;
                }
                var rest=ids.Where(i=>Dimension(i)!=1).OrderBy(Estimate).ThenBy(i=>i).ToArray();
                for(int start=0;start<rest.Length;start+=64)Batch(rest,start,Min(rest.Length,start+64));
                Audit.lunar+=wall.Elapsed.TotalSeconds;
                for(int i=0;i<checks.Length;i++){
                    checks[i].cascade?.Publish(checks[i].chosen);
                    if(checks[i].trace!=null)Console.WriteLine("TRACE "+checks[i].trace);
                    var z=checks[i];
#if PROFILE
                    Console.WriteLine($"META {level} {i} {z.inter:R} {z.elapsed:R} {z.pointMs:R} {z.moonMs:R} {z.pointCalls} {z.calls} {z.moonCalls} {z.lambertMs:R}");
#endif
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
