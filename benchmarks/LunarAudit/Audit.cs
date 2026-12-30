using System.Diagnostics;
using MGA_PC.Search;
using static System.Math;
namespace MGA_PC;
static class Audit {
    public static double lunar;
    public static bool detailed=Environment.GetEnvironmentVariable("DETAIL")=="1";
    public enum Section {Geometry,Lambert,Propagation,Ephemeris,After,Turn,Capture,Validate,Save}
    public enum Reject {Before,Lambert,Impact,After,Periapsis,Turn,Capture,Cost,Validate,Error,Success}
    public sealed class Stats {
        public long tries,lambert,steps,fail,fall,prop,ephem,competitive,compcalls,visits;
        public long[] ticks=new long[9],why=new long[11],hist=new long[33],byReason=new long[11];
        public long last,begin;public Section section;
        public void Mark(Section s){long t=Stopwatch.GetTimestamp();ticks[(int)section]+=t-last;section=s;last=t;}
        public void Begin(){tries++;begin=lambert;section=Section.Geometry;last=Stopwatch.GetTimestamp();}
        public void End(Reject r){Mark(Section.Geometry);why[(int)r]++;byReason[(int)r]+=lambert-begin;}
        public void Candidate(){competitive++;compcalls+=lambert-begin;}
    }
    static readonly ThreadLocal<Dictionary<string,Stats>> local=new(()=>new Dictionary<string,Stats>(),true);
    [ThreadStatic]public static Stats S;
    [ThreadStatic]static string moon;
    public static void Set(string name){moon=name;Phase("seed");}
    public static void Phase(string phase){
        var map=local.Value;string key=moon+" "+phase;
        if(!map.TryGetValue(key,out S))map[key]=S=new Stats();
        S.visits++;
    }
    public static SolverStatus Solve(Vec3d a,Vec3d b,double mu,double dt,out LambertArc arc,bool cw){
        var s=S;s.Mark(Section.Lambert);s.lambert++;long step=s.steps;
        var status=AuditLambert.Single(a,b,mu,dt,out arc,cw);
        s.hist[Min(32,s.steps-step)]++;if(status!=SolverStatus.Success)s.fail++;
        s.Mark(Section.Geometry);return status;
    }
    public static StateVector At(BodySnapshot m,double t){
        var old=S.section;S.Mark(Section.Ephemeris);S.ephem++;
        try{return m.At(t);}finally{S.Mark(old);}
    }
    public static StateVector Go(StateVector v,double mu,double t){
        var old=S.section;S.Mark(Section.Propagation);S.prop++;
        try{
            if(KeplerPropagator.Propagate(v,mu,t,out var r)!=SolverStatus.Success)throw new ArithmeticException();
            return r;
        }finally{S.Mark(old);}
    }
    public static void Dump(){
        Console.WriteLine($"LUNAR {lunar:F6}");
        if(!detailed)return;
        Console.WriteLine("SECTIONS "+string.Join(",",Enum.GetNames(typeof(Section))));
        Console.WriteLine("REASONS "+string.Join(",",Enum.GetNames(typeof(Reject))));
        foreach(var group in local.Values.SelectMany(x=>x).GroupBy(x=>x.Key)){
            var ss=group.Select(x=>x.Value).ToArray();
            string Data(Func<Stats,long[]> f)=>string.Join(",",Enumerable.Range(0,f(ss[0]).Length).Select(i=>ss.Sum(s=>f(s)[i])));
            Console.WriteLine($"DETAIL {group.Key} {ss.Sum(s=>s.tries)} {ss.Sum(s=>s.lambert)} {ss.Sum(s=>s.steps)} {ss.Sum(s=>s.fail)} {ss.Sum(s=>s.fall)} {ss.Sum(s=>s.prop)} {ss.Sum(s=>s.ephem)} {ss.Sum(s=>s.competitive)} {ss.Sum(s=>s.compcalls)} {Data(s=>s.ticks)} {Data(s=>s.why)} {Data(s=>s.byReason)} {Data(s=>s.hist)} {Stopwatch.Frequency}");
        }
    }
}
