using MGA_PC.Search;
using static System.Math;
using System.Diagnostics;
using System.Runtime.InteropServices;
namespace MGA_PC;
static partial class Study
{
    const double Inf=double.PositiveInfinity;
    static readonly ParallelOptions parallel=new ParallelOptions{MaxDegreeOfParallelism=8};
    static string[] targetRoute;
    static double slack=PI/180;
    static BodySnapshot[] bodies;
    static int start,goal,N;
    static int[] samples;
    static double[] step,rmin;
    static StateVector[][] states;
    static Block[,] blocks;
    static long baseline,peak,rowsBytes,baseLegs,more,overflow;
    static double horizon,safe;
    static ParkingEstimate parking;
    static BodySnapshot[] moons;
    static void Peak()
    {
        long size=GC.GetTotalMemory(false);
        lock(parallel) peak=Max(peak,size);
    }
    [DllImport("kernel32.dll")] static extern IntPtr GetCurrentProcess();
    [DllImport("psapi.dll")] static extern bool GetProcessMemoryInfo(IntPtr proc, [Out] ulong[] data,int size);
    static long Resident(){var data=new ulong[10];return GetProcessMemoryInfo(GetCurrentProcess(),data,80)?(long)data[1]:0;}
    static void Report(string phase,Stopwatch clock){
        Peak();
        Console.WriteLine($"MEM {phase} {clock.Elapsed.TotalSeconds:F4} {peak-baseline} {Resident()} {GC.GetTotalMemory(false)-baseline}");
        Console.Out.Flush();
    }
    [StructLayout(LayoutKind.Sequential,Pack=2)]
    struct Packed
    {
        public short x,y,z;
        public Packed(Vec3d v){x=(short)Round(v.X);y=(short)Round(v.Y);z=(short)Round(v.Z);}
        public Vec3d V=>new Vec3d(x,y,z);
        public static bool Fits(Vec3d v)=>Max(Abs(v.X),Max(Abs(v.Y),Abs(v.Z)))<=32767;
    }
    struct Leg {public Packed q,p;}
    struct Exact {public Vec3d q,p;}
    // Each row stores all departures reaching one arrival. The transposed
    // view indexes the same data by departure and a bounded arrival range.
    class Row {
        public int first;
        public Leg[] legs;
        public Dictionary<int,Exact> wide;
        public int[] index;
        public Packed[] points;
        public Vec3d Sub(int k)=>points[k].x==short.MinValue?wide[~k].p:points[k].V;
        public Vec3d In(int i)=>legs[i].p.x==short.MinValue?wide[i].p:legs[i].p.V;
        public Vec3d Out(int i)=>legs[i].q.x==short.MinValue?wide[i].q:legs[i].q.V;
    }
    class Block {
        public int a,b;
        public double lower,normal,upper;
        public Row[] rows;
        public Block(int a,int b){
            this.a=a;this.b=b;
            var h=MgaProblem.TransferScale(bodies[a],bodies[b]);
            lower=MgaProblem.MinTime(bodies[a],bodies[b],h);
            normal=1.85*h;
            upper=b==goal ? normal : Max(normal,1.95*Arrival.Period(bodies[b]));
            rows=new Row[states[b].Length];
        }
        public void Build(int j){
            double t=j*step[b];
            int lo=Max(0,(int)Ceiling((t-upper)/step[a])),hi=(int)Floor((t-lower)/step[a]);
            if(hi<lo)return;
            var row=rows[j]=new Row{first=lo,legs=new Leg[hi-lo+1]};
            var end=states[b][j];
            bool Solve(StateVector s,double dt,out Exact e){
                if(LambertIzzo.Single(s.R,end.R,bodies[a].CentralMu,dt,out var arc)!=SolverStatus.Success){e=default;return false;}
                e=new Exact{q=arc.V0-s.V,p=arc.V1-end.V};return true;
            }
            for(int i=lo;i<=hi;i++){
                if(!Solve(states[a][i],t-i*step[a],out var e))continue;
                if(Packed.Fits(e.p)&&Packed.Fits(e.q))row.legs[i-lo]=new Leg{p=new Packed(e.p),q=new Packed(e.q)};
                else{
                    (row.wide??=new Dictionary<int,Exact>())[i-lo]=e;
                    row.legs[i-lo].p.x=row.legs[i-lo].q.x=short.MinValue;
                }
            }
            List<Packed> extra=null;
            for(int i=0;i<hi-lo;i++){
                if(extra!=null)row.index[i]=extra.Count;
                double err=Error(row,i);
                if(err<=100)continue;
                var points=new List<Vec3d>();
                void Split(double x,double y,Vec3d p,Vec3d q,int depth){
                    double mid=(x+y)*.5;
                    if(!Solve(bodies[a].At(job.Start+mid*step[a]),t-mid*step[a],out var e))return;
                    bool refine=depth<3 && (p+q-2*e.p).Norm/8>100;
                    if(refine)Split(x,mid,p,e.p,depth+1);
                    points.Add(e.p);
                    if(refine)Split(mid,y,e.p,q,depth+1);
                }
                Split(i+lo,i+lo+1,row.In(i),row.In(i+1),1);
                if(points.Count>0){
                    row.index??=new int[hi-lo+1];
                    extra??=new List<Packed>();
                    foreach(var pt in points){
                        if(Packed.Fits(pt))extra.Add(new Packed(pt));
                        else{
                            (row.wide??=new Dictionary<int,Exact>())[~extra.Count]=new Exact{p=pt};
                            extra.Add(new Packed{x=short.MinValue});
                        }
                    }
                }
            }
            if(extra!=null){row.index[hi-lo]=extra.Count;row.points=extra.ToArray();}
            Interlocked.Add(ref baseLegs,hi-lo+1);
            Interlocked.Add(ref more,extra?.Count??0);
            Interlocked.Add(ref overflow,row.wide?.Count??0);
            Interlocked.Add(ref rowsBytes,12L*(hi-lo+1)+6L*(extra?.Count??0)+4L*(row.index?.Length??0)+48*(row.wide?.Count??0));
        }
    }
    static double Error(Row row,int i){
        var p=row.In(i);var q=row.In(i+1);
        return Max(i>0?(row.In(i-1)+q-2*p).Norm:0,i+2<row.legs.Length?(row.In(i+2)+p-2*q).Norm:0)/8;
    }
    static double Capture(double u)
    {
        double mu=job.To.Mu,pe=rmin[goal],energy=u*u/2,loss=0;
        double direct=Sqrt(2*(energy+mu/pe))-Sqrt(mu/pe);
        foreach(var m in moons){
            double vm=Sqrt(mu/m.Axis),vs=Sqrt(u*u+2*vm*vm);
            double rp=MoonBrake.SafeRadius(m,Arrival.Margin(m));
            double w=Max(Abs(vs-vm),Min(vs+vm,Sqrt(m.Mu/rp)));
            loss=Max(loss,2*vm*w/(1+rp*w*w/m.Mu));
        }
        double after=energy-loss;
        if(after<=-mu/(2*pe))return 0;
        return Min(direct,(after+mu/(2*pe))/Sqrt(2*(after+mu/safe)));
    }
    static partial void Grid(string[] args)
    {
        baseline=peak=GC.GetTotalMemory(true);
        var clock=Stopwatch.StartNew();
        bodies=job.Catalog.Where(b=>Hierarchy.Useful(b)||b==job.To||b==job.From).OrderBy(b=>b.Axis).ToArray();
        N=bodies.Length; start=Array.IndexOf(bodies,job.From);goal=Array.IndexOf(bodies,job.To);
        moons=job.Tree.Children(job.To.Name).Where(LunarPolicy.Massive).ToArray();
        rmin=bodies.Select(b=>b.Radius+Height(b)).ToArray();
        safe=PeriapsisSafety.ComputeSafePeriapsisRadius(job.To);
        parking=new ParkingEstimate(job.Vessel.Value,job.From,rmin[start]);
        horizon=args.Length>4?double.Parse(args[4]):120000000;
        samples=bodies.Select(b=>(int)Ceiling(2*PI*Sqrt(Sqrt(b.CentralMu/b.Axis)/160))).ToArray();
        step=bodies.Select((b,i)=>Arrival.Period(b)/samples[i]).ToArray();
        states=bodies.Select((b,i)=>Enumerable.Range(0,1+(int)((job.Width+horizon)/step[i])).Select(j=>b.At(job.Start+j*step[i])).ToArray()).ToArray();
        if(states.Where((s,i)=>targetRoute==null || targetRoute.Contains(bodies[i].Name)).Any(s=>s.Length>ushort.MaxValue))throw new ArgumentOutOfRangeException("horizon");
        Console.WriteLine("AXES "+string.Join(" ",bodies.Select((b,i)=>b.Name+":"+samples[i]+":"+states[i].Length)));
        blocks=new Block[N,N];
        for(int a=0;a<N;a++)for(int b=0;b<N;b++)if(a!=b&&a!=goal){
            if(targetRoute!=null && !Enumerable.Range(0,targetRoute.Length-1)
                .Any(k=>targetRoute[k]==bodies[a].Name && targetRoute[k+1]==bodies[b].Name))continue;
            var block=blocks[a,b]=new Block(a,b);
            Parallel.For(0,block.rows.Length,parallel,block.Build);Peak();
        }
        Console.WriteLine($"TABLE {baseLegs} {more} {overflow} {rowsBytes}");
        Report("table",clock);
        peak=GC.GetTotalMemory(true);
        clock.Restart();
        Search();
        Report("join",clock);
    }
    static partial void Search();
}
