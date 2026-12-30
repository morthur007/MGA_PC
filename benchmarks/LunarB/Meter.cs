using System.Diagnostics;
using System.Runtime.InteropServices;
using MGA_PC.Search;
using static System.Math;
namespace MGA_PC;
static class Meter {
    [DllImport("kernel32.dll")] static extern IntPtr GetCurrentThread();
    [DllImport("kernel32.dll")] static extern bool GetThreadTimes(IntPtr h,out long start,out long end,out long kernel,out long user);
    static long Cpu(){
        if(!GetThreadTimes(GetCurrentThread(),out _,out _,out long k,out long u))throw new Exception("Thread time");
        return k+u;
    }
    [ThreadStatic] static int tries;
    public static void Attempt(int n=1)=>tries+=n;
    [DllImport("allocation.dll")] public static extern void scope(int value);
    public static readonly bool Alloc=Environment.GetEnvironmentVariable("ALLOC")=="1";
    static Dictionary<string,int> tags=new();
    static int active,peak;
    public static string Phase="queue";
    public static int Batch;
    public static Timer Measure(string body)=>new Timer(body);
    public sealed class Timer:IDisposable {
        readonly long t,c;readonly int count;readonly string body;
        public Timer(string b){
            body=b;count=tries;
            if(b=="ALL"){lock(sync){peak=Max(peak,++active);}}
            if(Alloc&&b!="ALL"){
                int k;
                lock(sync){if(!tags.TryGetValue(b,out k)){k=tags.Count+10;tags[b]=k;Console.WriteLine($"MOONTAG {k} {b}");}}
                scope(k);
            }
            c=Cpu();t=Stopwatch.GetTimestamp();
        }
        public void Dispose(){
            if(Alloc&&body!="ALL")scope(0);
            double wall=(Stopwatch.GetTimestamp()-t)*1000.0/Stopwatch.Frequency,cpu=(Cpu()-c)/10000.0;
            lock(sync){
                if(body=="ALL")active--;
                var key=Phase+" "+body;
                if(!stats.TryGetValue(key,out var v))stats[key]=v=new Stat();
                v.wall+=wall;v.cpu+=cpu;v.count++;v.attempts+=tries-count;
            }
        }
    }
    sealed class Stat {public double wall,cpu;public int count;public long attempts;}
    static Dictionary<string,Stat> stats=new();
    static object sync=new();
    public static void Summary(){
        foreach(var p in stats.OrderBy(x=>x.Key)){
            var v=p.Value;
            Console.WriteLine($"METER {p.Key} {v.count} {v.cpu:F4} {v.wall:F4} {v.attempts}");
        }
        Audit.Dump();Cascade.Summary();
        Console.WriteLine($"PEAK {peak}");
    }
    public static string Key(FlightPlan p){
        var b=p.boundaries.Last();
        return string.Join(",",b.localR.Concat(b.localV).Concat(new[]{b.ut,p.departure.epochs.Last(),p.encounters.Last().pe,
            p.captureApo,p.arrivalMu,p.parkingRadius}).Select(x=>BitConverter.DoubleToInt64Bits(x).ToString("X16")));
    }
    public static double Prefix(FlightPlan p)=>p.nodes.Where(n=>n.kind!="Capture"&&n.kind!="Circularize").Sum(n=>EjectionPlan.Read(n.burn).Norm);
}
