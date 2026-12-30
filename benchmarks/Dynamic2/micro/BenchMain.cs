using MGA_PC.KSP;
using System.Diagnostics;
namespace MGA_PC;
static partial class Study {
 static partial void Run(string[] args){
    int available=WorkerPolicy.Available;
    job.Workers=WorkerPolicy.Count(5,int.Parse(Environment.GetEnvironmentVariable("WORKERS")??"8"),available);
    job.BackgroundPriority=Environment.GetEnvironmentVariable("LOW")=="1";
    ThreadPool.SetMinThreads(available+2,10);
    Console.WriteLine($"ENV {WorkerPolicy.Logical} {available} {WorkerPolicy.Quota} {job.Workers} {job.BackgroundPriority}");
    long before=GC.GetTotalMemory(true);
    if(args[0]=="stress"){Stress();return;}
    job.Via=job.Via.Where(b=>b==job.From||b.Name=="Eve"||b.Name=="Duna").ToArray();job.Legs=3;var proc=Process.GetCurrentProcess();
    var start=proc.TotalProcessorTime;
    var stream=new PlanningJob.Stream(job){Log=Console.WriteLine,Detail=Console.WriteLine};
    var sw=Stopwatch.StartNew();
    var task=Task.Run(()=>stream.Run(default));
    int frames=0;double read=0,sum=0,max=0;bool stopped=false;
    while(!task.Wait(16)){
        var tick=Stopwatch.GetTimestamp();
        var view=stream.Current;read=Math.Max(read,(Stopwatch.GetTimestamp()-tick)*1000.0/Stopwatch.Frequency);var message=stream.Status(false);
        double ms=(Stopwatch.GetTimestamp()-tick)*1000.0/Stopwatch.Frequency;
        sum+=ms;max=Math.Max(max,ms);frames++;
        if(args[0]=="stop"&&view.Rows.Length>=1&&!stopped){
            tick=Stopwatch.GetTimestamp();stream.Halt(true);task.Wait();
            Console.WriteLine($"STOP {(Stopwatch.GetTimestamp()-tick)*1000.0/Stopwatch.Frequency:F4}");
            stopped=true;
        }
    }
    task.GetAwaiter().GetResult();
    Console.WriteLine($"TOTAL {sw.Elapsed.TotalSeconds:F5} {(proc.TotalProcessorTime-start).TotalSeconds:F4} {frames} {sum/Math.Max(1,frames):F5} {max:F4} {stream.Current.Rows.Length}");
    Console.WriteLine("COUNTS "+string.Join(" ",Enumerable.Range(0,9).Select(i=>Audit.All.Sum(a=>a[i]))));Console.WriteLine($"READ {read:F6} {before} {GC.GetTotalMemory(true)}");
    Console.WriteLine("TIMES "+string.Join(" ",new[]{9,10}.Select(i=>Audit.All.Sum(a=>a[i])*1.0/Stopwatch.Frequency))+" "+GC.CollectionCount(0));
    if(job.Workers==12)stream.Measure();
    foreach(var row in stream.Current.Rows.Take(7))Console.WriteLine($"FINAL {row.Key} {row.Cost:R} {row.Version}");
 }
}
